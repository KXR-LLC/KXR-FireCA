using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FireCA
{
    /// <summary>The counts of the Firebrands since the Scenario load.</summary>
    public struct FirebrandStats
    {
        /// <summary>Launches, with the launches that found no free slot.</summary>
        public uint Launched;
        /// <summary>Launches that found no free slot in the Firebrand buffer.</summary>
        public uint Skipped;
        public uint Landed, SpotFires;
        /// <summary>Firebrands in flight after the newest firebrand update.</summary>
        public uint InFlight;
        /// <summary>Firebrands that burned out in the air.</summary>
        public uint Expired;
        /// <summary>Firebrands that left the Wind Grid.</summary>
        public uint Left;
        public uint SpotLogCount, LandLogCount;
    }

    /// <summary>One landing of a Firebrand, from the landing log.</summary>
    public struct FirebrandLanding
    {
        public Vector2 Launch, Land;
        public float DistanceM => Vector2.Distance(Launch, Land);
    }

    /// <summary>
    /// The probability of ignition of docs/07-suppression-spotting.md, "Landing and ignition". Firebrands.hlsl holds
    /// the same equations for the GPU.
    /// </summary>
    public static class FirebrandModel
    {
        /// <summary>The fuel temperature of a cell, deg C. A sunlit cell has an insolation above 200 W/m2.</summary>
        public static double FuelTempC(double airTempC, double insolationWm2) => airTempC + (insolationWm2 > 200.0 ? 14.0 : 3.0);

        /// <summary>The probability that a Firebrand ignites the fuel where it lands. m is the 1-h moisture as a fraction.</summary>
        public static double IgnitionProbability(double fuelTempC, double m)
        {
            double q = 144.51 - 0.266 * fuelTempC - 0.00058 * fuelTempC * fuelTempC - fuelTempC * m
                + 18.54 * (1.0 - Math.Exp(-15.1 * m)) + 640.0 * m;
            if (q >= 400.0) return 0.0;
            return Math.Min(1.0, Math.Max(0.0, 0.000048 * Math.Pow(0.1 * (400.0 - q), 4.3) / 50.0));
        }
    }

    /// <summary>
    /// The Firebrands (docs/07-suppression-spotting.md, "Firebrands", and docs/decisions.md, decision D40). The
    /// firebrand update runs at the end of each Tick of Lesson Mode, after the Resource update: the flight and the
    /// landings of the Firebrands in the buffer, then the launches of the Tick. With Lesson Mode off, the Step
    /// Scheduler runs one firebrand update for each dtWind of the Sim Clock (decision D55).
    /// </summary>
    public sealed class Firebrands : MonoBehaviour
    {
        [SerializeField] ComputeShader firebrandCompute;
        [SerializeField] Material brandMaterial;
        [SerializeField] SuppressionSettings settings;

        public ComputeShader FirebrandCompute { get => firebrandCompute; set => firebrandCompute = value; }
        public Material BrandMaterial { get => brandMaterial; set => brandMaterial = value; }
        public SuppressionSettings Settings
        {
            get { if (settings == null) settings = ScriptableObject.CreateInstance<SuppressionSettings>(); return settings; }
            set => settings = value;
        }

        public const int StatCount = 16;
        public const int SpotLogCapacity = 4096;
        public const int LandLogCapacity = 262144;
        /// <summary>Firebrand steps per Tick, and the size of one step, s.</summary>
        public const int BrandSteps = 4;
        public const float DtBrand = 0.5f;
        /// <summary>The Map View draws a ring at a Spot Fire for this time of the Sim Clock, s.</summary>
        public const double RingSeconds = 300.0;
        const int Stride = 12 * sizeof(float);

        /// <summary>When true, the update writes each landing to the landing log. The tests and the report use the log.</summary>
        public bool LogLandings;
        /// <summary>False hides the streaks of the 3D view.</summary>
        public bool Visible { get; set; } = true;
        /// <summary>The newest counts that the GPU has reported. The value is up to a few frames old.</summary>
        public FirebrandStats Stats { get; private set; }
        /// <summary>The Spot Fires of the run: X, Z (m), and the Sim Clock value (s). The list is up to a few frames old.</summary>
        public IReadOnlyList<Vector3> SpotFires => _spotFires;
        /// <summary>The slots of the Firebrand buffer.</summary>
        public int Capacity => _brands != null ? _brands.count : Mathf.Max(64, Settings.brandCapacity);
        /// <summary>The GPU memory of the Firebrand buffers, bytes.</summary>
        public long MemoryBytes => _brands == null ? 0 : (long)_brands.count * Stride + SpotLogCapacity * 16L + LandLogCapacity * 16L;

        FireCAApp _app;
        Snapshots _snapshots;
        ComputeBuffer _brands, _stats, _spotLog, _landLog, _claims;
        const int ClaimCapacity = 16384;
        int _clearClaims, _resolve;
        Material _material;
        int _begin, _update, _launch, _probability;
        bool _hasBrands;
        int _forcedTicks;
        readonly List<Vector3> _spotFires = new List<Vector3>();
        readonly Vector4[] _fuelFactor = new Vector4[16];
        bool _statsPending, _spotPending;
        float _lastRequest;

        void Start()
        {
            _app = FireCAApp.Instance;
            _snapshots = FindFirstObjectByType<Snapshots>();
            if (firebrandCompute != null)
            {
                _begin = firebrandCompute.FindKernel("BeginKernel");
                _update = firebrandCompute.FindKernel("UpdateKernel");
                _clearClaims = firebrandCompute.FindKernel("ClearClaimsKernel");
                _resolve = firebrandCompute.FindKernel("ResolveKernel");
                _launch = firebrandCompute.FindKernel("LaunchKernel");
                _probability = firebrandCompute.FindKernel("ProbabilityKernel");
            }
            if (brandMaterial != null) _material = new Material(brandMaterial) { hideFlags = HideFlags.HideAndDontSave };
            if (_app != null) _app.ScenarioChanged += OnScenarioChanged;
            if (_snapshots != null)
            {
                _snapshots.Capturing += OnCapture;
                _snapshots.Restoring += OnRestore;
            }
            OnScenarioChanged();
        }

        void OnDestroy()
        {
            if (_app != null) _app.ScenarioChanged -= OnScenarioChanged;
            if (_snapshots != null)
            {
                _snapshots.Capturing -= OnCapture;
                _snapshots.Restoring -= OnRestore;
            }
            ReleaseBuffers();
            if (_material != null) Destroy(_material);
        }

        void ReleaseBuffers()
        {
            _brands?.Release();
            _stats?.Release();
            _spotLog?.Release();
            _landLog?.Release();
            _claims?.Release();
            _brands = _stats = _spotLog = _landLog = _claims = null;
        }

        void EnsureBuffers()
        {
            int capacity = Mathf.Max(64, Settings.brandCapacity);
            if (_brands != null && _brands.count == capacity) return;
            ReleaseBuffers();
            _brands = new ComputeBuffer(capacity, Stride, ComputeBufferType.Structured);
            _stats = new ComputeBuffer(StatCount, sizeof(uint), ComputeBufferType.Structured);
            _spotLog = new ComputeBuffer(SpotLogCapacity, 4 * sizeof(float), ComputeBufferType.Structured);
            _landLog = new ComputeBuffer(LandLogCapacity, 4 * sizeof(float), ComputeBufferType.Structured);
            _claims = new ComputeBuffer(ClaimCapacity, sizeof(uint), ComputeBufferType.Structured);
            ClearAll();
        }

        // A Scenario load removes every Firebrand and sets every count to 0.
        void OnScenarioChanged()
        {
            if (firebrandCompute == null) return;
            EnsureBuffers();
            ClearAll();
        }

        void ClearAll()
        {
            ClearBrands();
            _stats.SetData(new uint[StatCount]);
            Stats = default;
            _spotFires.Clear();
            _forcedTicks = 0;
        }

        // Frees every slot of the Firebrand buffer.
        void ClearBrands()
        {
            if (_brands == null) return;
            _brands.SetData(new float[_brands.count * 12]);
            _hasBrands = false;
        }

        /// <summary>Removes every Firebrand in flight. The counts stay.</summary>
        public void RemoveBrands() => ClearBrands();

        // ---- the firebrand update ----

        /// <summary>The firebrand update of one Tick. The Step Scheduler calls this at the end of the Tick.</summary>
        public void OnTickEnd(long tick)
        {
            if (firebrandCompute == null || _app == null || _app.Scenario == null || _app.Spread == null) return;
            bool run = _app.FirebrandsEnabled && (_app.Spread.HasFire || _forcedTicks > 0);
            if (!run)
            {
                // With the switch off, or with no fire, the Firebrands in flight go out.
                if (_hasBrands) ClearBrands();
                return;
            }
            EnsureBuffers();
            if (_forcedTicks > 0)
            {
                _forcedTicks--;
                _app.Spread.NoteIgnition();
            }
            RunUpdate(tick, true);
            _hasBrands = true;
        }

        /// <summary>Runs the kernels of one firebrand update. With launch false, no cell launches a Firebrand.</summary>
        public void RunUpdate(long tick, bool launch)
        {
            ComputeShader cs = firebrandCompute;
            SuppressionSettings s = Settings;
            GridSpec grid = _app.Scenario.Grid;
            TextureRegistry registry = _app.Registry;
            double dt = _app.Scheduler != null ? _app.Scheduler.TickSeconds : 2.0;

            cs.SetInt("_FireGridSize", grid.FireCells);
            cs.SetFloat("_FireCellSize", GridSpec.FireCellSizeM);
            cs.SetInt("_BlockSize", GridSpec.BlockSize);
            cs.SetInt("_FootprintSizeX", grid.WindCellsX);
            cs.SetInt("_FootprintSizeZ", grid.WindCellsZ);
            cs.SetInt("_WindGridSizeX", grid.WindCellsX);
            cs.SetInt("_WindGridSizeY", GridSpec.WindCellsY);
            cs.SetInt("_WindGridSizeZ", grid.WindCellsZ);
            cs.SetFloat("_WindCellSize", GridSpec.WindCellSizeM);
            cs.SetFloat("_WindBottomY", grid.WindBottomY);
            cs.SetInt("_Seed", _app.LessonSeed);
            cs.SetInt("_Tick", (int)tick);
            cs.SetFloat("_Now", (float)((tick + 1) * dt));
            cs.SetFloat("_DtWind", (float)dt);
            cs.SetInt("_Capacity", _brands.count);
            cs.SetInt("_SpotLogCapacity", SpotLogCapacity);
            cs.SetInt("_LandLogCapacity", LandLogCapacity);
            cs.SetInt("_LogLandings", LogLandings ? 1 : 0);

            cs.SetFloat("_BrandRate", s.brandRate * _app.FirebrandRate);
            cs.SetFloat("_BrandMinFlameM", s.brandMinFlameM);
            cs.SetFloat("_LoftMin", s.loftMin);
            cs.SetFloat("_LoftMax", s.loftMax);
            cs.SetFloat("_LifeMinS", s.lifeMinS);
            cs.SetFloat("_LifeMaxS", s.lifeMaxS);
            for (int code = 0; code < 16; code++)
                _fuelFactor[code] = new Vector4(code >= 1 && code <= s.fuelBrandFactor.Length ? s.fuelBrandFactor[code - 1] : 0f, 0f, 0f, 0f);
            cs.SetVectorArray("_FuelBrandFactor", _fuelFactor);

            bool windOn = _app.Wind != null && _app.Wind.Enabled;
            cs.SetFloat("_FallSpeed", s.fallSpeed);
            cs.SetFloat("_BrandTurbulenceGain", s.brandTurbulenceGain);
            cs.SetInt("_WindOn", windOn ? 1 : 0);
            cs.SetFloat("_ProfileZ0", _app.Wind != null ? _app.Wind.Z0 : 0.5f);
            cs.SetFloat("_ProfileCapM", _app.Wind != null ? _app.Wind.ProfileCapM : 600f);
            cs.SetInt("_BrandSteps", BrandSteps);
            cs.SetFloat("_DtBrand", DtBrand);

            cs.SetVector("_WeatherA", _app.Weather.WeatherA);
            cs.SetVector("_WeatherB", _app.Weather.WeatherB);
            cs.SetInt("_TreatmentOn", _app.Spread.TreatmentOn ? 1 : 0);
            cs.SetFloat("_RetardantStrength", _app.Spread.RetardantStrength);
            cs.SetFloat("_WaterStrength", _app.Spread.WaterStrength);

            cs.SetBuffer(_begin, "_Stats", _stats);
            cs.Dispatch(_begin, 1, 1, 1);
            cs.SetInt("_ClaimCapacity", ClaimCapacity);
            cs.SetBuffer(_clearClaims, "_Claims", _claims);
            cs.Dispatch(_clearClaims, (ClaimCapacity + 63) / 64, 1, 1);

            WindNest nest = _app.Nest;
            bool nested = windOn && nest != null && nest.Active;
            cs.SetVector("_NestGrid", nested ? new Vector4(nest.Domain.Nx, nest.Domain.Ny, nest.Domain.Nz, nest.Domain.CellSize) : Vector4.zero);
            cs.SetVector("_NestOrigin", nested ? new Vector4(nest.Domain.OriginXZ.x, nest.Domain.BottomY, nest.Domain.OriginXZ.y, nest.RampM) : Vector4.zero);
            cs.SetTexture(_update, "_NestVelocity", nested ? nest.Velocity : registry.Get(SimTextures.Velocity));
            cs.SetTexture(_update, "_NestTurbulence", nested ? nest.Turbulence : registry.Get(SimTextures.Turbulence));
            cs.SetTexture(_update, "_VelocityRead", registry.Get(SimTextures.Velocity));
            cs.SetTexture(_update, "_TurbulenceRead", registry.Get(SimTextures.Turbulence));
            cs.SetTexture(_update, "_SurfaceWind", registry.Get(SimTextures.SurfaceWind));
            cs.SetTexture(_update, "_Fuel", registry.Get(SimTextures.Fuel));
            cs.SetTexture(_update, "_Elevation", registry.Get(SimTextures.Elevation));
            cs.SetTexture(_update, "_Moisture1h", registry.Get(SimTextures.Moisture1h));
            cs.SetTexture(_update, "_Insolation", registry.Get(SimTextures.Insolation));
            cs.SetTexture(_update, "_Treatment", registry.Get(SimTextures.Treatment));
            cs.SetTexture(_update, "_ArrivalOut", registry.Get(SimTextures.ArrivalTime));
            cs.SetTexture(_update, "_ArrivalOutB", registry.GetWrite(SimTextures.ArrivalTime));
            cs.SetTexture(_update, "_ActiveMaskOut", registry.Get(SimTextures.ActiveMask));
            cs.SetBuffer(_update, "_FuelTable", _app.Spread.FuelBuffer);
            cs.SetBuffer(_update, "_Brands", _brands);
            cs.SetBuffer(_update, "_Stats", _stats);
            cs.SetBuffer(_update, "_SpotLog", _spotLog);
            cs.SetBuffer(_update, "_LandLog", _landLog);
            cs.SetBuffer(_update, "_Claims", _claims);
            cs.Dispatch(_update, (_brands.count + 63) / 64, 1, 1);

            cs.SetBuffer(_resolve, "_Brands", _brands);
            cs.SetBuffer(_resolve, "_Stats", _stats);
            cs.SetBuffer(_resolve, "_SpotLog", _spotLog);
            cs.SetBuffer(_resolve, "_Claims", _claims);
            cs.Dispatch(_resolve, (_brands.count + 63) / 64, 1, 1);

            if (!launch || s.brandRate * _app.FirebrandRate <= 0f) return;
            cs.SetTexture(_launch, "_ActiveMaskRead", registry.Get(SimTextures.ActiveMask));
            cs.SetTexture(_launch, "_ArrivalRead", registry.Get(SimTextures.ArrivalTime));
            cs.SetTexture(_launch, "_SpreadBRead", registry.Get(SimTextures.SpreadB));
            cs.SetTexture(_launch, "_Fuel", registry.Get(SimTextures.Fuel));
            cs.SetTexture(_launch, "_Elevation", registry.Get(SimTextures.Elevation));
            cs.SetBuffer(_launch, "_Brands", _brands);
            cs.SetBuffer(_launch, "_Stats", _stats);
            int groups = grid.FireCells / GridSpec.BlockSize;
            cs.Dispatch(_launch, groups, groups, 1);
        }

        /// <summary>
        /// Puts Firebrands into the first slots of the buffer. The tests use this. Each entry is a world position
        /// (m) and a life (s). The firebrand update then runs for the next 64 Ticks with no fire.
        /// </summary>
        public void Inject(IReadOnlyList<Vector4> positionsAndLife)
        {
            if (firebrandCompute == null || positionsAndLife == null) return;
            EnsureBuffers();
            int count = Mathf.Min(positionsAndLife.Count, _brands.count);
            var data = new float[count * 12];
            var ids = new uint[1];
            var bits = new float[1];
            for (int i = 0; i < count; i++)
            {
                Vector4 v = positionsAndLife[i];
                int o = i * 12;
                data[o] = v.x; data[o + 1] = v.y; data[o + 2] = v.z;
                data[o + 3] = 0f;
                data[o + 7] = v.w;
                data[o + 8] = v.x; data[o + 9] = v.z;
                // The id of an injected Firebrand is its index, as the bits of the uint field.
                ids[0] = (uint)(i + 1) * 2654435761u;
                Buffer.BlockCopy(ids, 0, bits, 0, 4);
                data[o + 10] = bits[0];
            }
            _brands.SetData(data, 0, 0, data.Length);
            _hasBrands = true;
            _forcedTicks = 64;
        }

        // ---- counts and logs ----

        static FirebrandStats ToStats(uint[] v) => new FirebrandStats
        {
            Launched = v[0], Skipped = v[1], Landed = v[2], SpotFires = v[3], InFlight = v[4], Expired = v[5], Left = v[6],
            SpotLogCount = v[7], LandLogCount = v[8],
        };

        /// <summary>Reads the counts from the GPU and waits for the result.</summary>
        public FirebrandStats ReadStats()
        {
            if (_stats == null) return default;
            var values = new uint[StatCount];
            _stats.GetData(values);
            Stats = ToStats(values);
            return Stats;
        }

        /// <summary>Reads the Spot Fires from the GPU and waits for the result: X, Z (m), and the Sim Clock value (s).</summary>
        public List<Vector3> ReadSpotFires()
        {
            var list = new List<Vector3>();
            if (_spotLog == null) return list;
            int count = (int)Math.Min(ReadStats().SpotLogCount, SpotLogCapacity);
            if (count == 0) return list;
            var data = new Vector4[count];
            _spotLog.GetData(data, 0, 0, count);
            foreach (Vector4 v in data) list.Add(new Vector3(v.x, v.y, v.z));
            _spotFires.Clear();
            _spotFires.AddRange(list);
            return list;
        }

        /// <summary>Reads the landing log from the GPU and waits for the result.</summary>
        public List<FirebrandLanding> ReadLandings()
        {
            var list = new List<FirebrandLanding>();
            if (_landLog == null) return list;
            int count = (int)Math.Min(ReadStats().LandLogCount, LandLogCapacity);
            if (count == 0) return list;
            var data = new Vector4[count];
            _landLog.GetData(data, 0, 0, count);
            foreach (Vector4 v in data) list.Add(new FirebrandLanding { Launch = new Vector2(v.x, v.y), Land = new Vector2(v.z, v.w) });
            return list;
        }

        /// <summary>The count of slots that hold a value that is not finite. The test of the full buffer uses this.</summary>
        public int CountNonFinite()
        {
            if (_brands == null) return 0;
            var data = new float[_brands.count * 12];
            _brands.GetData(data);
            int bad = 0;
            for (int i = 0; i < _brands.count; i++)
            {
                int o = i * 12;
                // The id field holds the bits of a uint, so the check leaves it out.
                for (int k = 0; k < 10; k++)
                    if (float.IsNaN(data[o + k]) || float.IsInfinity(data[o + k])) { bad++; break; }
            }
            return bad;
        }

        /// <summary>The probability of ignition from the GPU for a list of inputs: air temperature (deg C), insolation (W/m2), and 1-h moisture (fraction).</summary>
        public float[] ProbabilityOnGpu(Vector4[] inputs)
        {
            var result = new float[inputs.Length];
            if (firebrandCompute == null || inputs.Length == 0) return result;
            using var input = new ComputeBuffer(inputs.Length, 4 * sizeof(float), ComputeBufferType.Structured);
            using var output = new ComputeBuffer(inputs.Length, sizeof(float), ComputeBufferType.Structured);
            input.SetData(inputs);
            firebrandCompute.SetInt("_ProbabilityCount", inputs.Length);
            firebrandCompute.SetBuffer(_probability, "_ProbabilityIn", input);
            firebrandCompute.SetBuffer(_probability, "_ProbabilityOut", output);
            firebrandCompute.Dispatch(_probability, (inputs.Length + 63) / 64, 1, 1);
            output.GetData(result);
            return result;
        }

        // The Stats HUD and the rings of the Map View read the counts and the Spot Fires four times per second.
        void Update()
        {
            if (_stats == null || _app == null || !_app.FirebrandsEnabled) return;
            if (Time.unscaledTime - _lastRequest < 0.25f) return;
            _lastRequest = Time.unscaledTime;
            if (!_statsPending)
            {
                _statsPending = true;
                ComputeBuffer stats = _stats;
                AsyncGPUReadback.Request(_stats, request =>
                {
                    _statsPending = false;
                    if (request.hasError || stats != _stats) return;
                    Stats = ToStats(request.GetData<uint>().ToArray());
                });
            }
            if (!_spotPending && Stats.SpotLogCount != _spotFires.Count)
            {
                _spotPending = true;
                ComputeBuffer log = _spotLog;
                int count = (int)Math.Min(Stats.SpotLogCount, SpotLogCapacity);
                AsyncGPUReadback.Request(_spotLog, request =>
                {
                    _spotPending = false;
                    if (request.hasError || log != _spotLog) return;
                    var data = request.GetData<Vector4>();
                    _spotFires.Clear();
                    for (int i = 0; i < count && i < data.Length; i++) _spotFires.Add(new Vector3(data[i].x, data[i].y, data[i].z));
                });
            }
        }

        // The 3D view draws each Firebrand as a bright streak.
        void LateUpdate()
        {
            if (!Visible || !_hasBrands || _material == null || _brands == null || _app == null || _app.Scenario == null) return;
            if (!_app.FirebrandsEnabled || Stats.InFlight == 0) return;
            GridSpec grid = _app.Scenario.Grid;
            _material.SetBuffer("_Brands", _brands);
            float extent = grid.ExtentM;
            var bounds = new Bounds(new Vector3(extent * 0.5f, grid.WindBottomY + 0.5f * GridSpec.WindCellsY * GridSpec.WindCellSizeM, extent * 0.5f), new Vector3(extent, GridSpec.WindCellsY * GridSpec.WindCellSizeM, extent) * 1.2f);
            var parameters = new RenderParams(_material)
            {
                worldBounds = bounds,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderPrimitives(parameters, MeshTopology.Triangles, _brands.count * 6);
        }

        // ---- Snapshots ----

        sealed class SavedState
        {
            public float[] Brands;
            public uint[] Stats;
            public Vector4[] SpotLog;
            public bool Enabled, HasBrands;
            public float Rate;
        }

        void OnCapture(Snapshot s)
        {
            if (_brands == null) return;
            var state = new SavedState
            {
                Brands = new float[_brands.count * 12], Stats = new uint[StatCount], SpotLog = new Vector4[SpotLogCapacity],
                Enabled = _app.FirebrandsEnabled, Rate = _app.FirebrandRate, HasBrands = _hasBrands,
            };
            _brands.GetData(state.Brands);
            _stats.GetData(state.Stats);
            _spotLog.GetData(state.SpotLog);
            s.Extra["firebrands"] = state;
        }

        void OnRestore(Snapshot s)
        {
            if (_brands == null || !s.Extra.TryGetValue("firebrands", out object saved) || !(saved is SavedState state)) return;
            if (state.Brands.Length != _brands.count * 12) return;
            _brands.SetData(state.Brands);
            _stats.SetData(state.Stats);
            _spotLog.SetData(state.SpotLog);
            _hasBrands = state.HasBrands;
            _forcedTicks = 0;
            _app.RestoreFirebrandSettings(state.Enabled, state.Rate);
            Stats = ToStats(state.Stats);
            _spotFires.Clear();
            for (int i = 0; i < Math.Min(Stats.SpotLogCount, SpotLogCapacity); i++)
                _spotFires.Add(new Vector3(state.SpotLog[i].x, state.SpotLog[i].y, state.SpotLog[i].z));
        }
    }
}
