using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using Debug = UnityEngine.Debug;

namespace FireCA
{
    /// <summary>Reads values from the command line of the player.</summary>
    public static class CommandLine
    {
        public static string Value(string flag)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }
    }

    /// <summary>
    /// The root component of KXR-FireCA. Owns the texture registry and the simulation systems, loads a Scenario,
    /// builds the Terrain Mesh, and runs the Step Scheduler in each frame.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class FireCAApp : MonoBehaviour
    {
        public static FireCAApp Instance { get; private set; }

        [SerializeField] ComputeShader derivedLayersCompute;
        [SerializeField] ComputeShader weatherCompute;
        [SerializeField] ComputeShader spreadCompute;
        [SerializeField] ComputeShader windCompute;
        [SerializeField] Material terrainMaterial;
        [SerializeField] Light sunLight;
        [SerializeField] string startupScenario = "south-canyon";
        /// <summary>The Scenario that the scene loads when the startup Scenario has no elevation file.</summary>
        public const string FallbackScenario = "synthetic-canyon-01";

        public TextureRegistry Registry { get; } = new TextureRegistry();
        public Overlays Overlays { get; private set; }
        public TerrainMesh Terrain { get; } = new TerrainMesh();
        public SimClock Clock { get; } = new SimClock();
        public WeatherModel Weather { get; private set; }
        public SpreadSolver Spread { get; private set; }
        /// <summary>The Enclosed Mask of the loaded Scenario (decision D48).</summary>
        public EnclosedMask Enclosed { get; private set; }
        public WindSolver Wind { get; private set; }
        /// <summary>
        /// When false, the next Scenario load turns the Wind Solver off, and the Weather Model fills the Surface Wind
        /// with the background wind. The PlayMode fire tests and weather tests set false.
        /// </summary>
        public bool WindSolverEnabled { get; set; } = true;
        public StepScheduler Scheduler { get; private set; }

        /// <summary>The loaded Scenario, or null.</summary>
        public ScenarioFiles Scenario { get; private set; }
        /// <summary>The CPU copy of Ground Height. Row-major, row 0 is the south edge.</summary>
        public float[] GroundHeight { get; private set; }
        /// <summary>The time of the last Scenario load, in seconds.</summary>
        public float LastLoadSeconds { get; private set; }
        /// <summary>The text of the last load failure, or null.</summary>
        public string LastError { get; private set; }
        /// <summary>The validation check that rejected the last load, or null.</summary>
        public ScenarioCheck? LastFailedCheck { get; private set; }

        /// <summary>The Smoke Pass draws the smoke while true.</summary>
        public bool SmokeVisible { get; set; } = true;
        /// <summary>Multiplier on the smoke density in the Smoke Pass.</summary>
        public float SmokeDensity { get; set; } = 1f;
        public const float MaxSmokeDensity = 16f;
        /// <summary>The share of the light that the smoke absorbs, from 0 (white smoke) to 1 (black smoke).</summary>
        public float SmokeDarkness { get; set; } = 0.3f;
        /// <summary>The strength of the billows in the Smoke Pass, from 0 to 1.</summary>
        public float SmokeBillows { get; set; } = 0.5f;
        /// <summary>The fire coupling gain that the Control Panel sets, from 0 to 2. The value applies to each loaded Scenario.</summary>
        public const float MaxTurbulenceGain = 3f;
        /// <summary>
        /// Multiplier on the turbulence speed in the Wind Particles and the Smoke Pass (decision D31). The value 0
        /// turns the turbulence of the display off. The value does not change the Wind Solver or the fire.
        /// </summary>
        public float TurbulenceGain { get => _turbulenceGain; set => _turbulenceGain = Mathf.Clamp(value, 0f, MaxTurbulenceGain); }
        float _turbulenceGain = 1f;

        /// <summary>The share of the MacCormack correction in the advection of the Wind Solver, from 0 to 1 (decision D31).</summary>
        public float AdvectionSharpness
        {
            get => _advectionSharpness;
            set { _advectionSharpness = Mathf.Clamp01(value); if (Wind != null) Wind.AdvectionSharpness = _advectionSharpness; }
        }
        float _advectionSharpness = WindSolver.DefaultAdvectionSharpness;

        /// <summary>
        /// The GPU time that the solver steps of one frame can take, ms (decision D44). A lower value gives a higher
        /// frame rate and a lower time scale on a GPU that cannot hold the requested time scale.
        /// </summary>
        public float SimBudgetMs
        {
            get => _simBudgetMs;
            set
            {
                _simBudgetMs = Mathf.Clamp(value, StepScheduler.MinSimBudgetMs, StepScheduler.MaxSimBudgetMs);
                if (Scheduler != null) Scheduler.SimBudgetMs = _simBudgetMs;
            }
        }
        float _simBudgetMs = StepScheduler.DefaultSimBudgetMs;

        /// <summary>The vorticity confinement factor of the Wind Solver (decision D31). The value 0 turns the force off.</summary>
        public float VorticityConfinement
        {
            get => _vorticityConfinement;
            set { _vorticityConfinement = Mathf.Clamp(value, 0f, WindSolver.MaxVorticityConfinement); if (Wind != null) Wind.VorticityConfinement = _vorticityConfinement; }
        }
        float _vorticityConfinement = WindSolver.DefaultVorticityConfinement;

        /// <summary>The Wind Nest of the loaded Scenario (docs/decisions.md, decision D32). Not placed until a fire starts or the user places it.</summary>
        public WindNest Nest { get; private set; }

        /// <summary>When false, the app does not place the Wind Nest, and a placed Wind Nest is removed.</summary>
        public bool WindNestEnabled
        {
            get => _windNestEnabled;
            set
            {
                if (value != _windNestEnabled) Record(LessonAction.WindNestEnabled, value ? 1f : 0f);
                _windNestEnabled = value;
                if (!value && Nest != null && Nest.Active) Nest.Remove();
            }
        }
        bool _windNestEnabled = true;

        /// <summary>The cell size of the Wind Nest, m. A change takes effect at the next placement.</summary>
        public float WindNestCellSizeM { get => _windNestCellSizeM; set => _windNestCellSizeM = WindNest.SnapCellSize(value); }
        float _windNestCellSizeM = WindNest.DefaultCellSizeM;

        /// <summary>
        /// Places the Wind Nest around a center (world X, Z), or moves it there. Returns false when the Wind Nest is
        /// off or the Wind Solver has not finished the spin-up.
        /// </summary>
        public bool PlaceWindNest(Vector2 centerXZ)
        {
            if (!PlaceWindNestNoLog(centerXZ, _windNestCellSizeM)) return false;
            Record(LessonAction.WindNest, centerXZ.x, centerXZ.y, _windNestCellSizeM);
            return true;
        }

        bool PlaceWindNestNoLog(Vector2 centerXZ, float cellSizeM)
        {
            if (!WindNestEnabled || !WindNest.Available || Nest == null || Wind == null || !Wind.Enabled || !Wind.SpunUp) return false;
            Nest.Place(centerXZ, cellSizeM);
            return true;
        }

        // The Wind Nest goes around the first ignition.
        void PlaceWindNestAtIgnition()
        {
            if (WindNestEnabled && WindNest.Available && Nest != null && !Nest.Active && Spread != null && Spread.LastIgnitionXZ.HasValue)
                PlaceWindNestNoLog(Spread.LastIgnitionXZ.Value, _windNestCellSizeM);
        }

        public float CouplingGain
        {
            get => _couplingGain;
            set
            {
                float gain = Mathf.Clamp(value, 0f, 2f);
                if (!Mathf.Approximately(gain, _couplingGain)) Record(LessonAction.CouplingGain, gain);
                _couplingGain = gain;
                if (Wind != null) Wind.CouplingGain = _couplingGain;
            }
        }

        // ---- Lesson Mode (docs/06-instruction-tools.md) ----

        /// <summary>The Lesson Mode setting at the start of the scene. Lesson Mode is off at startup (decision D53).</summary>
        /// <summary>The Unit System at the start of the scene. The tests set SI.</summary>
        public static UnitSystem StartupUnitSystem = Units.Default;
        public static bool StartupLessonMode = false;

        /// <summary>
        /// When true, the Step Scheduler runs the fixed schedule, so that a run is repeatable. A change of the
        /// value resets the Scenario.
        /// </summary>
        public bool LessonMode
        {
            get => _lessonMode;
            set
            {
                if (value == _lessonMode) return;
                _lessonMode = value;
                if (Scenario != null) ResetScenario();
            }
        }
        bool _lessonMode;

        /// <summary>The seed of every random value of the simulation.</summary>
        public int LessonSeed { get; set; } = 1;

        // ---- Firebrands (docs/07-suppression-spotting.md) ----

        /// <summary>The Firebrands switch at the start of the scene. The tests of M1 to M13 set false.</summary>
        public static bool StartupFirebrands = true;
        public const float MaxFirebrandRate = 4f;

        /// <summary>The Firebrands switch. The Firebrands work with Lesson Mode on and off (decision D55).</summary>
        public bool FirebrandsEnabled
        {
            get => _firebrands;
            set
            {
                if (value != _firebrands) Record(LessonAction.Firebrands, value ? 1f : 0f);
                _firebrands = value;
            }
        }

        /// <summary>The "Firebrand rate" slider: a multiplier on brandRate, from 0 to 4.</summary>
        public float FirebrandRate
        {
            get => _firebrandRate;
            set
            {
                float rate = Mathf.Clamp(value, 0f, MaxFirebrandRate);
                if (!Mathf.Approximately(rate, _firebrandRate)) Record(LessonAction.FirebrandRate, rate);
                _firebrandRate = rate;
            }
        }

        /// <summary>Takes the Firebrand settings of a Snapshot. The call adds nothing to the Action Log.</summary>
        public void RestoreFirebrandSettings(bool enabled, float rate)
        {
            _firebrands = enabled;
            _firebrandRate = rate;
        }

        bool _firebrands, _startFirebrands = true;
        float _firebrandRate = 1f, _startFirebrandRate = 1f;
        /// <summary>The Action Log of the run.</summary>
        public ActionLog Actions { get; } = new ActionLog();
        /// <summary>True while the app applies the actions of a replay.</summary>
        public bool Replaying => _replay != null && _replayNext < _replay.Count;
        /// <summary>The path of the Action Log file of the last save, or null.</summary>
        public string LastActionLogPath { get; private set; }
        /// <summary>Raised after a restore of a Snapshot changed the state of the simulation.</summary>
        public event Action StateRestored;
        public void NotifyStateRestored() => StateRestored?.Invoke();

        /// <summary>Takes the settings of a Snapshot. The call adds nothing to the Action Log.</summary>
        public void RestoreSettings(float couplingGain, bool windNestEnabled, float windNestCellSizeM)
        {
            _couplingGain = couplingGain;
            if (Wind != null) Wind.CouplingGain = couplingGain;
            _windNestEnabled = windNestEnabled;
            _windNestCellSizeM = windNestCellSizeM;
        }

        List<LessonAction> _replay;
        int _replayNext;
        bool _applying;

        // Adds a user action to the Action Log, with the number of the next Tick.
        void Record(string kind, float a = 0f, float b = 0f, float c = 0f, float d = 0f, float e = 0f)
        {
            if (!_lessonMode || _applying || Scheduler == null || Scenario == null) return;
            Actions.Add(new LessonAction { tick = Scheduler.TickNumber, kind = kind, a = a, b = b, c = c, d = d, e = e });
        }

        // Applies one action of a replay. The action goes to the Action Log of this run with its Tick.
        void Apply(LessonAction action)
        {
            _applying = true;
            try
            {
                switch (action.kind)
                {
                    case LessonAction.Ignite: Spread.Ignite(new Vector2(action.a, action.b), action.c, Clock.Seconds); break;
                    case LessonAction.ClearFire: ClearFire(); break;
                    case LessonAction.ManualWeather: SetManualWeather(action.a, action.b, action.c, action.d, action.e); break;
                    case LessonAction.ScenarioWeather: UseScenarioWeather(); break;
                    case LessonAction.LiveMoisture: SetLiveMoisture(action.a); break;
                    case LessonAction.CouplingGain: CouplingGain = action.a; break;
                    case LessonAction.WindNest: PlaceWindNestNoLog(new Vector2(action.a, action.b), action.c); break;
                    case LessonAction.WindNestEnabled: WindNestEnabled = action.a > 0.5f; break;
                    case LessonAction.Firebrands: FirebrandsEnabled = action.a > 0.5f; break;
                    case LessonAction.FirebrandRate: FirebrandRate = action.a; break;
                    default:
                        if (ApplyOtherAction == null || !ApplyOtherAction(action))
                            Debug.LogWarning($"[FireCA] The Action Log holds an action of an unknown kind: {action.kind}.");
                        break;
                }
            }
            finally { _applying = false; }
            Actions.Add(action);
        }

        /// <summary>Applies an action that the app does not know. The Resources set the function for the Orders.</summary>
        public Func<LessonAction, bool> ApplyOtherAction;

        /// <summary>Adds an action of another component to the Action Log, with the number of the next Tick.</summary>
        public void RecordAction(string kind, float a = 0f, float b = 0f, float c = 0f, float d = 0f, float e = 0f) => Record(kind, a, b, c, d, e);

        /// <summary>Adds an Order to the Action Log, with the number of the next Tick.</summary>
        public void RecordAction(string kind, int resource, float[] points, float a = 0f)
        {
            if (!_lessonMode || _applying || Scheduler == null || Scenario == null) return;
            Actions.Add(new LessonAction { tick = Scheduler.TickNumber, kind = kind, r = resource, p = points, a = a });
        }

        // The start of a Tick: the actions of a replay with the number of the Tick, then the Wind Nest.
        void OnTickStart(long tick)
        {
            while (_replay != null && _replayNext < _replay.Count && _replay[_replayNext].tick <= tick)
                Apply(_replay[_replayNext++]);
            PlaceWindNestAtIgnition();
        }

        /// <summary>The Action Log of the run as a file, with the settings at Tick 0.</summary>
        public ActionLogFile BuildActionLogFile()
        {
            var file = new ActionLogFile
            {
                scenario = Scenario != null ? Scenario.Id : "", seed = LessonSeed,
                lessonFireSteps = Scheduler != null ? Scheduler.LessonFireSteps : StepScheduler.DefaultLessonFireSteps,
                couplingGain = _startCouplingGain, windNestEnabled = _startWindNestEnabled, windNestCellSizeM = _startWindNestCellSizeM,
                advectionSharpness = _advectionSharpness, vorticityConfinement = _vorticityConfinement,
                firebrands = _startFirebrands, firebrandRate = _startFirebrandRate,
                startDay = Scenario != null && Scenario.Data.dayOfYear != _scenarioStartDay ? Scenario.Data.dayOfYear : 0,
                startHour = Scenario != null && Mathf.Abs(Scenario.Data.startSolarHour - _scenarioStartHour) > 1e-3f ? Scenario.Data.startSolarHour : -1f,
            };
            file.actions.AddRange(Actions.Actions);
            return file;
        }

        float _startCouplingGain = 1f, _startWindNestCellSizeM = WindNest.DefaultCellSizeM;
        bool _startWindNestEnabled = true;

        /// <summary>Saves the Action Log to a JSON file in the ActionLogs folder. Returns the path.</summary>
        public string SaveActionLog(string path = null)
        {
            if (Scenario == null) return null;
            path ??= Path.Combine(ActionLog.Folder, $"{Scenario.Id}-{DateTime.Now:yyyyMMdd-HHmmss}.json");
            ActionLog.Save(BuildActionLogFile(), path);
            LastActionLogPath = path;
            return path;
        }

        /// <summary>Resets the Scenario in Lesson Mode and replays an Action Log from Tick 0.</summary>
        public bool ReplayActionLog(ActionLogFile file)
        {
            if (file == null || Scenario == null) return false;
            _applying = true;
            LessonSeed = file.seed;
            _couplingGain = file.couplingGain;
            _windNestEnabled = file.windNestEnabled;
            _windNestCellSizeM = WindNest.SnapCellSize(file.windNestCellSizeM);
            _advectionSharpness = file.advectionSharpness;
            _vorticityConfinement = file.vorticityConfinement;
            _firebrands = file.firebrands;
            _firebrandRate = Mathf.Clamp(file.firebrandRate, 0f, MaxFirebrandRate);
            _lessonMode = true;
            _applying = false;
            bool otherScenario = !string.IsNullOrEmpty(file.scenario) && file.scenario != Scenario.Id && Scenario.Folder != null;
            // The run of the Action Log has its own start. Another Scenario clears the start at its first load, so that load runs two times.
            if (otherScenario && (file.startDay > 0 || file.startHour >= 0f) && !LoadScenario(file.scenario)) return false;
            SetStart(file.startDay > 0 ? file.startDay : (int?)null, file.startHour >= 0f ? file.startHour : (float?)null);
            bool loaded = !string.IsNullOrEmpty(file.scenario) && file.scenario != Scenario.Id && Scenario.Folder != null
                ? LoadScenario(file.scenario)
                : ResetScenario();
            if (!loaded) return false;
            Scheduler.LessonFireSteps = Mathf.Max(1, file.lessonFireSteps);
            _replay = new List<LessonAction>(file.actions);
            _replay.Sort((x, y) => x.tick.CompareTo(y.tick));
            _replayNext = 0;
            return true;
        }

        public bool ReplayActionLog(string path) => File.Exists(path) && ReplayActionLog(ActionLog.Load(path));

        // ---- weather controls ----

        /// <summary>Sets the manual weather values. A manual value overrides the Scenario value.</summary>
        public void SetManualWeather(float windSpeedMps, float windFromDeg, float tempMaxC, float tempMinC, float rhMinPct)
        {
            if (Weather == null) return;
            Weather.SetManualWind(windSpeedMps, windFromDeg);
            Weather.SetManualTemperature(tempMaxC, tempMinC);
            Weather.SetManualRhMin(rhMinPct);
            Record(LessonAction.ManualWeather, windSpeedMps, windFromDeg, tempMaxC, tempMinC, rhMinPct);
            UpdateWeatherNow();
        }

        /// <summary>Removes every manual weather value.</summary>
        public void UseScenarioWeather()
        {
            if (Weather == null) return;
            Weather.RestoreScenarioWeather();
            Record(LessonAction.ScenarioWeather);
            UpdateWeatherNow();
        }

        public void SetLiveMoisture(float fraction)
        {
            if (Weather == null) return;
            if (!Mathf.Approximately(fraction, Weather.MLive)) Record(LessonAction.LiveMoisture, fraction);
            Weather.SetLiveMoisture(fraction);
        }

        // In Lesson Mode the Weather Model runs in a Tick only, so a manual change runs the update at once. The
        // update is between two Ticks in the run and at the start of the same Tick in a replay.
        void UpdateWeatherNow()
        {
            if (!_lessonMode || Spread == null) return;
            if (Weather.Update(Clock.Seconds)) Spread.RunBehavior(true);
        }
        float _couplingGain = 1f;

        /// <summary>While true, a click on the terrain ignites the cells at the hit point.</summary>
        public bool IgniteToolOn { get; set; }
        /// <summary>When false, Update does not run the Step Scheduler. The PlayMode fire tests drive the solver directly.</summary>
        public bool SchedulerEnabled { get; set; } = true;
        /// <summary>Finds the terrain point under a screen position in the Main View. The Map View sets the function.</summary>
        public delegate bool TerrainPicker(Vector2 screenPosition, out Vector3 hit);
        public TerrainPicker PickTerrain;

        /// <summary>Returns true when the pointer is over the UI.</summary>
        public Func<Vector2, bool> PointerBlocked;

        /// <summary>Raised after a Scenario load succeeds or fails.</summary>
        public event Action ScenarioChanged;

        public ComputeShader DerivedLayersCompute { get => derivedLayersCompute; set => derivedLayersCompute = value; }
        public ComputeShader WeatherCompute { get => weatherCompute; set => weatherCompute = value; }
        public ComputeShader SpreadCompute { get => spreadCompute; set => spreadCompute = value; }
        public ComputeShader WindCompute { get => windCompute; set => windCompute = value; }
        public Material TerrainMaterial { get => terrainMaterial; set => terrainMaterial = value; }
        public Light SunLight { get => sunLight; set => sunLight = value; }
        public string StartupScenario { get => startupScenario; set => startupScenario = value; }

        void Awake()
        {
            Instance = this;
            // The benchmark of decision D25 measures the normal frame loop, so the benchmark starts with Lesson Mode
            // off. The argument "-lessonMode 0" does the same for a normal start.
            // Lesson Mode is off at a normal start, and the argument "-lessonMode 1" turns it on (decision D53).
            string lessonArgument = CommandLine.Value("-lessonMode");
            _lessonMode = CommandLine.Value("-firecaBench") == null && lessonArgument != "0" && (StartupLessonMode || lessonArgument == "1");
            _firebrands = StartupFirebrands && CommandLine.Value("-firebrands") != "0";
            // The default Unit System is the US fire units at each start of the scene (decision D47).
            Units.Set(StartupUnitSystem);
            // The simulation keeps running when the window does not have the focus.
            Application.runInBackground = true;
            StartupDiagnostics.ApplyAtAwake(this);
            if (float.TryParse(CommandLine.Value("-simBudgetMs"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float simBudget)) SimBudgetMs = simBudget;
            Overlays = new Overlays();
            if (sunLight == null) sunLight = RenderSettings.sun;
            if (sunLight != null) _sunBaseIntensity = sunLight.intensity;
        }

        float _sunBaseIntensity = 100000f;

        void Start()
        {
            StartupDiagnostics.ApplyAtStart();
            string id = CommandLine.Value("-scenario") ?? startupScenario;
            if (string.IsNullOrEmpty(id)) return;
            // The elevation file of south-canyon is not in the repository, so a clone can lack it (decision D35).
            bool present = File.Exists(Path.Combine(ScenarioLoader.ScenariosRoot, id, "elevation.r32"));
            if (!present && id != FallbackScenario)
            {
                Debug.LogWarning($"[FireCA] The Scenario {id} has no elevation file. The scene loads {FallbackScenario}.");
                id = FallbackScenario;
            }
            LoadScenario(id);
        }

        void OnDestroy()
        {
            Enclosed?.Dispose();
            Spread?.Dispose();
            Nest?.Dispose();
            Wind?.Dispose();
            Terrain.Clear();
            Registry.Dispose();
            Overlays?.Dispose();
            StartupDiagnostics.Dispose();
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (Scenario == null || Spread == null) return;
            if (SchedulerEnabled)
            {
                Scheduler.Tick(Time.unscaledDeltaTime);
                StartupDiagnostics.AfterSchedulerTick(this);
                UpdateIgniteTool();
                // The Wind Nest goes around the first ignition. The user moves it from the Control Panel. In Lesson
                // Mode, the placement runs at the start of a Tick.
                if (!_lessonMode) PlaceWindNestAtIgnition();
            }
            // The light of the display follows the Sim Clock in each frame (decision D42).
            Weather?.UpdateDisplaySun(Clock.Seconds);
            Overlays.BindFire(Registry, (float)Clock.Seconds, Spread.SourceHoldS, Spread.FirstIgnitionTime);
            Enclosed?.Update(Spread, Registry, Clock.Seconds, Spread.FireSerial);
            Overlays.BindWeather(Registry, Weather);
            Overlays.BindWind(Registry, Nest);
        }

        // Lesson Mode: the GPU finishes the compute passes of the frame before the frame draws. With no wait, two runs
        // with the same Ticks in different frames give different wind fields (docs/decisions.md, decision D38).
        void LateUpdate()
        {
            if (_lessonMode && Scenario != null && Spread != null) Spread.WaitForGpu();
        }

        void UpdateIgniteTool()
        {
            if (!IgniteToolOn) return;
            var mouse = Mouse.current;
            var camera = Camera.main;
            if (mouse == null || camera == null || !mouse.leftButton.wasPressedThisFrame) return;
            Vector2 pointer = mouse.position.ReadValue();
            if (PointerBlocked != null && PointerBlocked(pointer)) return;
            Vector3 hit;
            bool found = PickTerrain != null ? PickTerrain(pointer, out hit) : RaycastTerrain(camera.ScreenPointToRay(pointer), out hit);
            if (found) IgniteAt(hit.x, hit.z);
        }

        /// <summary>Ignites the burnable cells within 6 m of a world position, at the Sim Clock value.</summary>
        public void IgniteAt(float xM, float zM)
        {
            if (Spread == null) return;
            Spread.Ignite(new Vector2(xM, zM), SpreadSolver.IgniteToolRadiusM, Clock.Seconds);
            Record(LessonAction.Ignite, xM, zM, SpreadSolver.IgniteToolRadiusM);
        }

        /// <summary>Sets every cell to "not ignited".</summary>
        public void ClearFire()
        {
            Spread?.ClearFire();
            if (Wind != null && Wind.Enabled) Wind.ClearSmoke();
            Record(LessonAction.ClearFire);
        }

        /// <summary>Loads the Scenario with the given identifier from StreamingAssets/Scenarios.</summary>
        public bool LoadScenario(string id) => LoadScenarioFolder(Path.Combine(ScenarioLoader.ScenariosRoot, id));

        // ---- the start of a run (docs/decisions.md, decision D50) ----

        ScenarioFiles _startSource;
        int _scenarioStartDay = 1;
        float _scenarioStartHour;

        /// <summary>The day of the year at which the next run starts, 1 to 365, or null for the day of the Scenario.</summary>
        public int? StartDay { get; private set; }
        /// <summary>The solar hour at which the next run starts, 0 to 24, or null for the hour of the Scenario.</summary>
        public float? StartHour { get; private set; }
        /// <summary>The day of the year that the file of the Scenario gives.</summary>
        public int ScenarioStartDay => _scenarioStartDay;
        /// <summary>The start solar hour that the file of the Scenario gives.</summary>
        public float ScenarioStartHour => _scenarioStartHour;
        /// <summary>True when the present run does not have the start day and the start hour that the user set.</summary>
        public bool StartIsPending => Scenario != null && Scenario.Data != null
            && ((StartDay ?? _scenarioStartDay) != Scenario.Data.dayOfYear || Mathf.Abs((StartHour ?? _scenarioStartHour) - Scenario.Data.startSolarHour) > 1e-3f);

        /// <summary>
        /// Sets the day and the solar hour at which a run starts. The values take effect at the next reset of the
        /// Scenario. A null value gives the value of the Scenario. The load of another Scenario clears both values.
        /// </summary>
        public void SetStart(int? dayOfYear, float? solarHour)
        {
            StartDay = dayOfYear.HasValue ? Mathf.Clamp(dayOfYear.Value, 1, 365) : (int?)null;
            StartHour = solarHour.HasValue ? Mathf.Clamp(solarHour.Value, 0f, 23.99f) : (float?)null;
        }

        // Keeps the start values of the file, and gives the Scenario the start values of the user.
        void ApplyStart(ScenarioFiles files)
        {
            if (!ReferenceEquals(files, _startSource))
            {
                bool sameScenario = Scenario != null && files.Id == Scenario.Id;
                if (!sameScenario) { StartDay = null; StartHour = null; }
                _startSource = files;
                _scenarioStartDay = files.Data.dayOfYear;
                _scenarioStartHour = files.Data.startSolarHour;
            }
            files.Data.dayOfYear = StartDay ?? _scenarioStartDay;
            files.Data.startSolarHour = StartHour ?? _scenarioStartHour;
        }

        /// <summary>When false, the 3D view keeps the light of the day through the night (decision D50). The simulation does not change.</summary>
        public bool NightDarkening
        {
            get => _nightDarkening;
            set { _nightDarkening = value; if (Weather != null) Weather.NightDarkening = value; }
        }
        bool _nightDarkening = true;

        /// <summary>The Record of the Scenario: the observed perimeters of a real fire. Null for a Scenario with no Record.</summary>
        public FireRecord FireRecord { get; private set; }
        /// <summary>The newest comparison of the model with the Record. CompareWithRecord fills the list.</summary>
        public IReadOnlyList<RecordScore> RecordScores { get; private set; } = new List<RecordScore>();

        /// <summary>
        /// Compares the Arrival Time of the model with each perimeter of the Record up to the Sim Clock time. The call
        /// waits for a readback of the Arrival Time.
        /// </summary>
        public IReadOnlyList<RecordScore> CompareWithRecord()
        {
            if (FireRecord == null || Registry == null) return RecordScores;
            var request = AsyncGPUReadback.Request(Registry.Get(SimTextures.ArrivalTime));
            request.WaitForCompletion();
            if (request.hasError) return RecordScores;
            RecordScores = FireRecord.Compare(request.GetData<float>().ToArray(), Clock.Seconds);
            return RecordScores;
        }

        /// <summary>Reloads the current Scenario and sets the Sim Clock to zero.</summary>
        public bool ResetScenario()
        {
            if (Scenario == null) return false;
            return Scenario.Folder != null ? LoadScenarioFolder(Scenario.Folder) : LoadScenarioFiles(Scenario);
        }

        public bool LoadScenarioFolder(string folder)
        {
            var watch = Stopwatch.StartNew();
            ScenarioFiles files;
            try
            {
                files = ScenarioLoader.Load(folder);
            }
            catch (ScenarioException e)
            {
                LastError = e.DisplayText;
                LastFailedCheck = e.Check;
                Debug.LogWarning($"[FireCA] {e.DisplayText}");
                ScenarioChanged?.Invoke();
                return false;
            }
            return LoadScenarioFiles(files, watch);
        }

        /// <summary>Loads a Scenario that is already in memory. The caller must have validated the Scenario.</summary>
        public bool LoadScenarioFiles(ScenarioFiles files, Stopwatch watch = null)
        {
            watch ??= Stopwatch.StartNew();
            // Every part reads the cell size of the loaded Scenario from GridSpec (decision D54).
            GridSpec.SetFireCellSize(files.Grid.CellSizeM);
            ApplyStart(files);
            Spread?.Dispose();
            Spread = null;
            Enclosed?.Dispose();
            Enclosed = null;
            Nest?.Dispose();
            Nest = null;
            Wind?.Dispose();
            Wind = null;

            Registry.Create(files.Grid);

            var elevation = (Texture2D)Registry.Get(SimTextures.Elevation);
            elevation.SetPixelData(files.Elevation, 0);
            elevation.Apply(false, true);
            var fuel = (Texture2D)Registry.Get(SimTextures.Fuel);
            fuel.SetPixelData(files.Fuel, 0);
            fuel.Apply(false, true);

            DerivedLayers.Run(derivedLayersCompute, Registry);

            Clock.Reset(files.Data.startSolarHour);
            Clock.Playing = false;
            Weather = new WeatherModel(weatherCompute, Registry)
            {
                SunLight = sunLight, SunBaseIntensity = _sunBaseIntensity, FillsSurfaceWind = !WindSolverEnabled,
                NightDarkening = _nightDarkening,
            };
            Weather.Initialize(files);
            // The Wind Solver fills the velocity with the background wind. The spin-up runs in the Step Scheduler.
            Wind = new WindSolver(windCompute, Registry, Weather, files.Data) { Enabled = WindSolverEnabled, CouplingGain = _couplingGain, AdvectionSharpness = _advectionSharpness, VorticityConfinement = _vorticityConfinement };
            if (Wind.Enabled)
            {
                Wind.Initialize();
                Nest = new WindNest(windCompute, derivedLayersCompute, Registry, Weather, files, Wind);
                Wind.Nest = Nest;
            }
            Spread = new SpreadSolver(spreadCompute, Registry, Weather);
            Spread.Reset();
            Enclosed = new EnclosedMask(spreadCompute, files.Fuel, files.Grid.FireCells);
            Scheduler = new StepScheduler(Clock, Weather, Wind, Spread, files.Data, files.Grid)
            {
                LessonMode = _lessonMode, TickStart = OnTickStart, IgnitionApplied = PlaceWindNestAtIgnition,
            };
            Scheduler.SimBudgetMs = _simBudgetMs;
            StartupDiagnostics.Configure(Scheduler);
            // A Scenario load starts a new run: the Action Log is empty, and no replay runs.
            Actions.Clear();
            _replay = null;
            _replayNext = 0;
            _startCouplingGain = _couplingGain;
            _startWindNestEnabled = _windNestEnabled;
            _startWindNestCellSizeM = _windNestCellSizeM;
            _startFirebrands = _firebrands;
            _startFirebrandRate = _firebrandRate;

            // The readback waits for the GPU, so the load time includes the compute passes.
            var request = AsyncGPUReadback.Request(Registry.Get(SimTextures.GroundHeight));
            request.WaitForCompletion();
            GroundHeight = request.hasError ? null : request.GetData<float>().ToArray();

            FireRecord?.Dispose();
            FireRecord = files.Record != null ? new FireRecord(files.Record, files.Grid.FireCells, files.Grid.CellSizeM) : null;
            RecordScores = new List<RecordScore>();

            Scenario = files;
            Terrain.Build(files, terrainMaterial, transform);
            Overlays.Bind(Registry);
            Overlays.SetGroundImage(LoadGroundImage(files));
            Overlays.BindFire(Registry, 0f, Spread.SourceHoldS);
            Overlays.BindWeather(Registry, Weather);
            Overlays.BindWind(Registry, Nest);

            watch.Stop();
            LastLoadSeconds = (float)watch.Elapsed.TotalSeconds;
            LastError = null;
            LastFailedCheck = null;
            Debug.Log($"[FireCA] Loaded Scenario '{files.Id}' ({files.Grid.FireCells} cells per side) in {LastLoadSeconds:F2} s.");
            ScenarioChanged?.Invoke();
            return true;
        }

        /// <summary>
        /// Reads the Ground Image of a Scenario. Returns null when the Scenario has none or the file is not an image.
        /// The top row of the image is the north edge. Unity puts the bottom row of an image at v = 0, the south edge.
        /// </summary>
        static Texture2D LoadGroundImage(ScenarioFiles files)
        {
            if (string.IsNullOrEmpty(files.GroundImagePath)) return null;
            var image = new Texture2D(2, 2, TextureFormat.RGB24, true, false)
            {
                name = "Ground Image", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8,
                hideFlags = HideFlags.HideAndDontSave,
            };
            if (!image.LoadImage(System.IO.File.ReadAllBytes(files.GroundImagePath), true))
            {
                Debug.LogWarning($"[FireCA] The Ground Image '{files.Data.groundImageFile}' is not a JPEG or PNG image.");
                Destroy(image);
                return null;
            }
            return image;
        }

        /// <summary>The ground elevation at a world position, from the CPU copy of Elevation. Bilinear.</summary>
        public float SampleElevation(float xM, float zM)
        {
            if (Scenario == null) return 0f;
            int n = Scenario.Grid.FireCells;
            float fx = Mathf.Clamp(xM / GridSpec.FireCellSizeM - 0.5f, 0f, n - 1);
            float fz = Mathf.Clamp(zM / GridSpec.FireCellSizeM - 0.5f, 0f, n - 1);
            int x0 = (int)fx, z0 = (int)fz;
            int x1 = Mathf.Min(x0 + 1, n - 1), z1 = Mathf.Min(z0 + 1, n - 1);
            float tx = fx - x0, tz = fz - z0;
            float[] e = Scenario.Elevation;
            float a = Mathf.Lerp(e[z0 * n + x0], e[z0 * n + x1], tx);
            float b = Mathf.Lerp(e[z1 * n + x0], e[z1 * n + x1], tx);
            return Mathf.Lerp(a, b, tz);
        }

        /// <summary>Finds the point where a ray meets the terrain, from the CPU copy of Elevation.</summary>
        public bool RaycastTerrain(Ray ray, out Vector3 hit)
        {
            hit = default;
            if (Scenario == null) return false;
            float extent = Scenario.Grid.ExtentM;
            float step = GridSpec.FireCellSizeM;
            float maxDistance = extent * 4f;
            bool wasAbove = false;
            float previous = 0f;
            for (float t = 0f; t < maxDistance; t += step)
            {
                Vector3 p = ray.GetPoint(t);
                bool inside = p.x >= 0f && p.x <= extent && p.z >= 0f && p.z <= extent;
                if (!inside)
                {
                    wasAbove = false;
                    if (p.y < Scenario.MinElevation && ray.direction.y <= 0f) return false;
                    continue;
                }
                bool above = p.y > SampleElevation(p.x, p.z);
                if (!above && wasAbove)
                {
                    float lo = previous, hi = t;
                    for (int i = 0; i < 10; i++)
                    {
                        float mid = 0.5f * (lo + hi);
                        Vector3 q = ray.GetPoint(mid);
                        if (q.y > SampleElevation(q.x, q.z)) lo = mid; else hi = mid;
                    }
                    hit = ray.GetPoint(hi);
                    hit.y = SampleElevation(hit.x, hit.z);
                    return true;
                }
                wasAbove = above;
                previous = t;
            }
            return false;
        }
    }
}
