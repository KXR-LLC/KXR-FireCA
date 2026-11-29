using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace FireCA
{
    /// <summary>A stored copy of the full simulation state at one Tick (docs/06-instruction-tools.md, "Snapshots").</summary>
    public sealed class Snapshot
    {
        public string Name;
        public long Tick;
        public double ClockS;
        /// <summary>The GPU memory of the Snapshot, bytes.</summary>
        public long Bytes;

        internal readonly Dictionary<string, RenderTexture> Textures = new Dictionary<string, RenderTexture>();
        internal readonly Dictionary<string, RenderTexture> NestTextures = new Dictionary<string, RenderTexture>();
        internal WeatherModel.State Weather;
        internal SpreadSolver.State Spread;
        internal StepScheduler.State Scheduler;
        internal double WindTime, NestWindTime;
        internal long WindSteps, NestWindSteps;
        internal bool NestActive, WindNestEnabled;
        internal Vector2 NestCenter;
        internal float NestCellSize, WindNestCellSize, CouplingGain;
        internal int ActionCount;
        /// <summary>The state of other components, by name. The Resources and the Firebrands add their state.</summary>
        internal readonly Dictionary<string, object> Extra = new Dictionary<string, object>();

        internal void Release()
        {
            foreach (RenderTexture t in Textures.Values) Snapshots.Release(t);
            foreach (RenderTexture t in NestTextures.Values) Snapshots.Release(t);
            Textures.Clear();
            NestTextures.Clear();
        }
    }

    /// <summary>The stored Arrival Time of an earlier run from a Snapshot, drawn as an outline for comparison.</summary>
    public sealed class GhostRun
    {
        public string Name;
        public RenderTexture Arrival;
        public bool Visible = true;
        /// <summary>True for the Baseline Run: the Ghost Run of a run with no suppression actions.</summary>
        public bool IsBaseline;
        /// <summary>The Sim Clock value at the end of the run, s, and the burned area at that time, ha.</summary>
        public double EndClockS, BurnedHa;
        public long Bytes;
        /// <summary>The Score Card values of the run, by row name. Milestone M13 fills the values of a plan.</summary>
        public readonly Dictionary<string, double> ScoreValues = new Dictionary<string, double>();
    }

    /// <summary>
    /// The Snapshots, the Ghost Runs, and the Baseline Run of Lesson Mode (docs/06-instruction-tools.md). A Snapshot
    /// holds every value that the next Tick reads, in GPU memory. A restore returns the simulation to that Tick.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public sealed class Snapshots : MonoBehaviour
    {
        public const int MaxSnapshots = 4;
        public const int MaxGhostRuns = 3;
        /// <summary>The Baseline Run renders one frame per this many Ticks.</summary>
        public const int BaselineTicksPerFrame = 30;

        // The state textures of the texture registry. Spread A, Spread B, and Turbulence are not state: a restore
        // computes them again from the restored textures.
        static readonly string[] StateTextures =
        {
            SimTextures.ArrivalTime, SimTextures.HeatFlux, SimTextures.Moisture1h, SimTextures.Insolation,
            SimTextures.HeatFluxCoarse, SimTextures.SurfaceHeating, SimTextures.SurfaceWind, SimTextures.ActiveMask, SimTextures.BlockStats,
            SimTextures.Velocity, SimTextures.Smoke, SimTextures.Pressure,
        };
        static readonly string[] TwoCopyTextures = { SimTextures.ArrivalTime, SimTextures.Velocity, SimTextures.Smoke, SimTextures.Pressure };
        static readonly string[] NestStateTextures = { SimTextures.Velocity, SimTextures.Smoke, SimTextures.Pressure, SimTextures.SurfaceWind };
        static readonly string[] NestTwoCopyTextures = { SimTextures.Velocity, SimTextures.Smoke };

        [SerializeField] ComputeShader lessonCompute;
        public ComputeShader LessonCompute { get => lessonCompute; set => lessonCompute = value; }

        FireCAApp _app;
        readonly List<Snapshot> _items = new List<Snapshot>();
        readonly List<GhostRun> _ghosts = new List<GhostRun>();
        /// <summary>More state textures of the texture registry, by name. Milestone M13 adds the Treatment.</summary>
        public readonly List<string> ExtraTextures = new List<string>();
        int _nameCount, _ghostCount;

        public IReadOnlyList<Snapshot> Items => _items;
        public IReadOnlyList<GhostRun> Ghosts => _ghosts;
        /// <summary>The Baseline Run, or null.</summary>
        public GhostRun Baseline => _ghosts.Find(g => g.IsBaseline);
        public bool BaselineRunning { get; private set; }
        /// <summary>The progress of the Baseline Run, from 0 to 1.</summary>
        public float BaselineProgress { get; private set; }
        /// <summary>The text of the last refusal, for example when the Sim Clock runs. Empty when the last call worked.</summary>
        public string Message { get; private set; } = "";
        /// <summary>The GPU memory of every Snapshot and every Ghost Run, bytes.</summary>
        public long TotalBytes
        {
            get
            {
                long sum = 0;
                foreach (Snapshot s in _items) sum += s.Bytes;
                foreach (GhostRun g in _ghosts) sum += g.Bytes;
                return sum;
            }
        }
        /// <summary>Raised after a change of the Snapshot list or of the Ghost Run list.</summary>
        public event Action Changed;
        /// <summary>Called when a component must add its state to a Snapshot, and when it must take the state back.</summary>
        public event Action<Snapshot> Capturing, Restoring;
        /// <summary>Called at the start of a Baseline Run, after the restore. The Resources turn every Resource off.</summary>
        public event Action BaselineStarting;
        /// <summary>Called after the app keeps a Ghost Run. The Resources add the Score Card values of the run.</summary>
        public event Action<GhostRun> GhostKept;
        /// <summary>The seconds of real time that the last restore took.</summary>
        public float LastRestoreSeconds { get; private set; }

        void Start()
        {
            _app = FireCAApp.Instance;
            if (_app != null) _app.ScenarioChanged += OnScenarioChanged;
        }

        void OnDestroy()
        {
            if (_app != null) _app.ScenarioChanged -= OnScenarioChanged;
            Clear();
        }

        // A Scenario load removes every Snapshot and every Ghost Run.
        void OnScenarioChanged()
        {
            if (_restoring) return;
            Clear();
            Changed?.Invoke();
        }

        void Clear()
        {
            foreach (Snapshot s in _items) s.Release();
            _items.Clear();
            foreach (GhostRun g in _ghosts) Release(g.Arrival);
            _ghosts.Clear();
            BaselineRunning = false;
            ReportMemory();
        }

        internal static void Release(RenderTexture texture)
        {
            if (texture == null) return;
            texture.Release();
            if (Application.isPlaying) Destroy(texture); else DestroyImmediate(texture);
        }

        void ReportMemory()
        {
            if (_app != null) _app.Registry.SnapshotBytes = TotalBytes;
        }

        static RenderTexture Copy(Texture source, string label, ref long bytes)
        {
            var from = (RenderTexture)source;
            var copy = new RenderTexture(from.descriptor) { name = label, filterMode = from.filterMode, wrapMode = from.wrapMode, hideFlags = HideFlags.HideAndDontSave };
            copy.Create();
            Graphics.CopyTexture(from, copy);
            bytes += (long)from.width * from.height * Mathf.Max(from.volumeDepth, 1) * GraphicsFormatUtility.GetBlockSize(from.graphicsFormat);
            return copy;
        }

        bool Ready(bool mustBePaused)
        {
            if (_app == null || _app.Scenario == null || _app.Scheduler == null) { Message = "No Scenario is loaded."; return false; }
            if (!_app.LessonMode) { Message = "A Snapshot needs Lesson Mode."; return false; }
            if (_app.Scheduler.SpinningUp) { Message = "The spin-up of the Wind Solver runs."; return false; }
            if (BaselineRunning) { Message = "The Baseline Run computes."; return false; }
            if (mustBePaused && _app.Clock.Playing) { Message = "Pause the Sim Clock first."; return false; }
            Message = "";
            return true;
        }

        /// <summary>Takes a Snapshot. The Sim Clock must be paused. Returns null when the app cannot take one.</summary>
        public Snapshot Take(string name = null)
        {
            if (!Ready(true)) return null;
            if (_items.Count >= MaxSnapshots) { Message = $"The app holds at most {MaxSnapshots} Snapshots. Delete one first."; return null; }

            var s = new Snapshot
            {
                Name = name ?? $"Snapshot {++_nameCount}", Tick = _app.Scheduler.TickNumber, ClockS = _app.Clock.Seconds,
            };
            TextureRegistry registry = _app.Registry;
            foreach (string texture in StateTextures) s.Textures[texture] = Copy(registry.Get(texture), $"{s.Name}: {texture}", ref s.Bytes);
            foreach (string texture in ExtraTextures) s.Textures[texture] = Copy(registry.Get(texture), $"{s.Name}: {texture}", ref s.Bytes);

            s.Weather = _app.Weather.CaptureState();
            s.Spread = _app.Spread.CaptureState();
            s.Scheduler = _app.Scheduler.CaptureState();
            s.WindTime = _app.Wind.WindTime;
            s.WindSteps = _app.Wind.StepCount;
            s.CouplingGain = _app.CouplingGain;
            s.WindNestEnabled = _app.WindNestEnabled;
            s.WindNestCellSize = _app.WindNestCellSizeM;
            s.ActionCount = _app.Actions.Count;

            WindNest nest = _app.Nest;
            s.NestActive = nest != null && nest.Active;
            if (s.NestActive)
            {
                s.NestCenter = nest.PlacedCenterXZ;
                s.NestCellSize = nest.PlacedCellSizeM;
                s.NestWindTime = nest.Solver.WindTime;
                s.NestWindSteps = nest.Solver.StepCount;
                foreach (string texture in NestStateTextures)
                    s.NestTextures[texture] = Copy(nest.GetTexture(texture), $"{s.Name}: Wind Nest {texture}", ref s.Bytes);
            }
            Capturing?.Invoke(s);
            _items.Add(s);
            ReportMemory();
            Changed?.Invoke();
            return s;
        }

        bool _restoring;

        /// <summary>
        /// Returns the simulation to the Tick of a Snapshot. With keepGhost, the present run stays as a Ghost Run.
        /// The Probes, the Measurements, and the Predictions stay.
        /// </summary>
        public bool Restore(Snapshot s, bool keepGhost = false)
        {
            if (s == null || !_items.Contains(s)) return false;
            if (!BaselineRunning && !Ready(false)) return false;
            float start = Time.realtimeSinceStartup;
            if (keepGhost) KeepGhost();
            _app.Clock.Playing = false;
            RestoreState(s);
            LastRestoreSeconds = Time.realtimeSinceStartup - start;
            Changed?.Invoke();
            return true;
        }

        void RestoreState(Snapshot s)
        {
            _restoring = true;
            TextureRegistry registry = _app.Registry;
            foreach (KeyValuePair<string, RenderTexture> pair in s.Textures)
            {
                Graphics.CopyTexture(pair.Value, registry.Get(pair.Key));
                if (Array.IndexOf(TwoCopyTextures, pair.Key) >= 0) Graphics.CopyTexture(pair.Value, registry.GetWrite(pair.Key));
            }
            _app.RestoreSettings(s.CouplingGain, s.WindNestEnabled, s.WindNestCellSize);
            _app.Weather.RestoreState(s.Weather);

            WindNest nest = _app.Nest;
            if (nest != null)
            {
                if (s.NestActive)
                {
                    // The same center and the same cell size give the same box.
                    if (!nest.Active || nest.PlacedCenterXZ != s.NestCenter || !Mathf.Approximately(nest.PlacedCellSizeM, s.NestCellSize))
                        nest.Place(s.NestCenter, s.NestCellSize);
                    foreach (KeyValuePair<string, RenderTexture> pair in s.NestTextures)
                    {
                        Graphics.CopyTexture(pair.Value, nest.GetTexture(pair.Key));
                        if (Array.IndexOf(NestTwoCopyTextures, pair.Key) >= 0) Graphics.CopyTexture(pair.Value, nest.GetWriteTexture(pair.Key));
                    }
                    nest.Solver.RestoreState(s.NestWindTime, s.NestWindSteps);
                }
                else if (nest.Active) nest.Remove();
            }
            if (_app.Wind.Enabled) _app.Wind.RestoreState(s.WindTime, s.WindSteps);
            _app.Scheduler.RestoreState(s.Scheduler);
            _app.Spread.RestoreState(s.Spread);
            _app.Actions.Truncate(s.ActionCount);
            Restoring?.Invoke(s);
            _restoring = false;
            _app.NotifyStateRestored();
        }

        public void Delete(Snapshot s)
        {
            if (s == null || !_items.Remove(s)) return;
            s.Release();
            ReportMemory();
            Changed?.Invoke();
        }

        // ---- Ghost Runs ----

        /// <summary>Keeps the Arrival Time of the present run as a Ghost Run. The app holds at most 3 Ghost Runs.</summary>
        public GhostRun KeepGhost(string name = null, bool baseline = false)
        {
            if (_app == null || _app.Scenario == null) return null;
            if (baseline) DeleteGhost(Baseline);
            while (_ghosts.Count >= MaxGhostRuns)
            {
                // The oldest Ghost Run that is not the Baseline Run goes first.
                GhostRun oldest = _ghosts.Find(g => !g.IsBaseline) ?? _ghosts[0];
                DeleteGhost(oldest);
            }
            // The burned area of a Ghost Run is the value at this Tick, so the statistics come from a readback that waits.
            _app.Spread.RefreshStatsNow();
            var ghost = new GhostRun
            {
                Name = name ?? (baseline ? "Baseline Run" : $"Ghost Run {++_ghostCount}, {Annotation.ClockTime(_app.Clock, _app.Clock.Seconds)}"),
                IsBaseline = baseline, EndClockS = _app.Clock.Seconds, BurnedHa = _app.Spread.BurnedAreaHa,
            };
            ghost.Arrival = Copy(_app.Registry.Get(SimTextures.ArrivalTime), ghost.Name, ref ghost.Bytes);
            ghost.Arrival.filterMode = FilterMode.Point;
            ghost.ScoreValues["Burned area (ha)"] = ghost.BurnedHa;
            GhostKept?.Invoke(ghost);
            _ghosts.Add(ghost);
            ReportMemory();
            Changed?.Invoke();
            return ghost;
        }

        public void DeleteGhost(GhostRun ghost)
        {
            if (ghost == null || !_ghosts.Remove(ghost)) return;
            Release(ghost.Arrival);
            ReportMemory();
            Changed?.Invoke();
        }

        public void SetGhostVisible(GhostRun ghost, bool visible)
        {
            if (ghost == null) return;
            ghost.Visible = visible;
            Changed?.Invoke();
        }

        // ---- Baseline Run ----

        /// <summary>
        /// Restores a Snapshot, turns every Resource off, runs the simulation to the end time, stores the result as
        /// the Baseline Run, and restores the Snapshot again. The run computes over several frames.
        /// </summary>
        public bool RunBaseline(Snapshot s, double endClockS)
        {
            if (s == null || !_items.Contains(s) || !Ready(true)) return false;
            if (endClockS <= s.ClockS) { Message = "The end time must be after the Snapshot."; return false; }
            StartCoroutine(BaselineRoutine(s, endClockS));
            return true;
        }

        IEnumerator BaselineRoutine(Snapshot s, double endClockS)
        {
            BaselineRunning = true;
            BaselineProgress = 0f;
            Changed?.Invoke();
            StepScheduler scheduler = _app.Scheduler;
            _app.Clock.Playing = false;
            RestoreState(s);
            BaselineStarting?.Invoke();
            long endTick = (long)Math.Ceiling(endClockS / scheduler.TickSeconds - 1e-9);
            long total = Math.Max(1, endTick - s.Tick);
            // Ticks with no frame budget, and one frame per 30 Ticks.
            while (_app.Scheduler == scheduler && BaselineRunning && scheduler.TickNumber < endTick)
            {
                for (int k = 0; k < BaselineTicksPerFrame && scheduler.TickNumber < endTick; k++) scheduler.RunTick();
                BaselineProgress = Mathf.Clamp01((scheduler.TickNumber - s.Tick) / (float)total);
                yield return null;
            }
            if (_app.Scheduler == scheduler && BaselineRunning && _items.Contains(s))
            {
                KeepGhost(null, true);
                RestoreState(s);
            }
            BaselineRunning = false;
            BaselineProgress = 1f;
            Changed?.Invoke();
        }

        // ---- the seeded random function on the GPU ----

        /// <summary>The values of the GPU random function for the indices 0 to count - 1. A test compares them with LessonRandom.</summary>
        public float[] GpuRandom(uint seed, uint tick, uint stream, int count)
        {
            var values = new float[count];
            if (lessonCompute == null) return values;
            var buffer = new ComputeBuffer(count, sizeof(float), ComputeBufferType.Structured);
            int kernel = lessonCompute.FindKernel("RandomKernel");
            lessonCompute.SetInt("_Seed", unchecked((int)seed));
            lessonCompute.SetInt("_Tick", unchecked((int)tick));
            lessonCompute.SetInt("_Stream", unchecked((int)stream));
            lessonCompute.SetInt("_RandomCount", count);
            lessonCompute.SetBuffer(kernel, "_RandomOut", buffer);
            lessonCompute.Dispatch(kernel, (count + 63) / 64, 1, 1);
            buffer.GetData(values);
            buffer.Release();
            return values;
        }
    }
}
