using UnityEngine;
using UnityEngine.Rendering;

namespace FireCA
{
    /// <summary>
    /// Wind Particles: GPU particles that trace the wind field (docs/04-visualization.md).
    /// A compute kernel moves the particles with the Velocity of the Wind Grid and keeps a trail of each particle.
    /// A procedural draw renders each particle as a ribbon along its trail (docs/decisions.md, decision D45).
    /// See decision D21 for the reason that the effect is not a VFX Graph asset.
    /// </summary>
    public sealed class WindParticles : MonoBehaviour
    {
        public const int DefaultCount = 5000;
        public const int MinCount = 1000;
        public const int MaxCount = 100000;
        const int Stride = 8 * sizeof(float);
        /// <summary>The count of entries in the trail of one particle. A ribbon has this many segments.</summary>
        public const int TrailPoints = 16;
        /// <summary>The real time between two entries of a trail, s. A trail holds TrailPoints times this value.</summary>
        public const float TrailIntervalS = 0.1f;
        /// <summary>With a Wind Nest, this share of the particles spawn over the box of the Wind Nest.</summary>
        public const float NestShare = 0.25f;

        [SerializeField] ComputeShader particleCompute;
        [SerializeField] Material particleMaterial;

        /// <summary>Multiplier on the particle motion. The Sim Clock time scale does not change the particle speed.</summary>
        public float ParticleSpeedScale = 30f;
        /// <summary>A particle is removed after this many seconds.</summary>
        public float LifeS = 14f;
        public float MinHeightM = 10f;
        public float MaxHeightM = 400f;
        /// <summary>
        /// Brightness of the color of a ribbon by day and at night. The value by day must stand out over sunlit
        /// terrain. The value at night is lower, so the ribbons do not hide the dark terrain.
        /// </summary>
        public float DayBrightness = 4f;
        public float NightBrightness = 1f;
        /// <summary>The brightness of the last frame.</summary>
        public float Brightness { get; private set; } = 4f;
        /// <summary>The opacity of the head of a ribbon, from 0 to 1.</summary>
        public float Opacity { get; set; } = 0.85f;
        public const float DefaultSizeM = 10f;
        public const float MaxSizeM = 40f;
        /// <summary>The width of the head of a ribbon, m. A ribbon is at least 5 pixels wide at the head.</summary>
        public float SizeM { get; private set; } = DefaultSizeM;
        /// <summary>The color of a ribbon: the wind speed, or the vertical wind.</summary>
        public enum ColorMode { Speed = 0, Vertical = 1 }
        public ColorMode Color { get; set; } = ColorMode.Speed;
        /// <summary>The vertical wind with the full color in the Vertical mode, m/s.</summary>
        public float VerticalRangeMps = 3f;

        /// <summary>The multiplier on the particle speed: 1 up to an extent of 8192 m, and half the extent divided by 8192 m above.</summary>
        public static float ScenarioScale(float extentM) => Mathf.Max(1f, 0.5f * extentM / 8192f);

        public void SetSize(float meters) => SizeM = Mathf.Clamp(meters, 0f, MaxSizeM);

        /// <summary>The GPU memory of the particle buffer and the trail buffer, bytes.</summary>
        public long BufferBytes => (long)Count * (Stride + TrailPoints * 4 * sizeof(float));

        public bool Visible { get; set; } = true;
        public int Count { get; private set; } = DefaultCount;

        public ComputeShader ParticleCompute { get => particleCompute; set => particleCompute = value; }
        public Material ParticleMaterial { get => particleMaterial; set => particleMaterial = value; }

        FireCAApp _app;
        ComputeBuffer _particles, _trail;
        int _trailHead;
        float _sinceTrail;
        Material _material;
        int _kernel;
        uint _frame;

        void Start()
        {
            _app = FireCAApp.Instance;
            if (particleMaterial != null) _material = new Material(particleMaterial) { hideFlags = HideFlags.HideAndDontSave };
            if (particleCompute != null) _kernel = particleCompute.FindKernel("UpdateKernel");
        }

        void OnDestroy()
        {
            _particles?.Release();
            _particles = null;
            _trail?.Release();
            _trail = null;
            if (_material != null) Destroy(_material);
        }

        public void SetCount(int count)
        {
            Count = Mathf.Clamp(count, MinCount, MaxCount);
        }

        void EnsureBuffer()
        {
            if (_particles != null && _particles.count == Count) return;
            _particles?.Release();
            _particles = new ComputeBuffer(Count, Stride, ComputeBufferType.Structured);
            // A zero particle has never spawned. The update kernel spawns the particle.
            _particles.SetData(new float[Count * 8]);
            _trail?.Release();
            _trail = new ComputeBuffer(Count * TrailPoints, 4 * sizeof(float), ComputeBufferType.Structured);
            _trail.SetData(new float[Count * TrailPoints * 4]);
        }

        /// <summary>Removes every particle. The next update spawns each particle again.</summary>
        public void Respawn()
        {
            _particles?.Release();
            _particles = null;
        }

        /// <summary>Reads the particles from the GPU and waits for the result: 8 values per particle. For the tests.</summary>
        public float[] ReadParticles()
        {
            if (_particles == null) return null;
            var data = new float[Count * 8];
            _particles.GetData(data);
            return data;
        }

        /// <summary>
        /// Reads the trails from the GPU and waits for the result: for each particle, TrailPoints entries of 4
        /// values, from the newest entry to the oldest. For the tests.
        /// </summary>
        public float[] ReadTrails()
        {
            if (_trail == null) return null;
            var raw = new float[Count * TrailPoints * 4];
            _trail.GetData(raw);
            var ordered = new float[raw.Length];
            for (int i = 0; i < Count; i++)
                for (int k = 0; k < TrailPoints; k++)
                {
                    int from = (i * TrailPoints + (_trailHead - k + 2 * TrailPoints) % TrailPoints) * 4, to = (i * TrailPoints + k) * 4;
                    for (int c = 0; c < 4; c++) ordered[to + c] = raw[from + c];
                }
            return ordered;
        }

        void LateUpdate()
        {
            if (!Visible || _app == null || _app.Scenario == null || _app.Wind == null || !_app.Wind.Enabled) return;
            if (particleCompute == null || _material == null) return;
            EnsureBuffer();

            GridSpec grid = _app.Scenario.Grid;
            TextureRegistry registry = _app.Registry;
            ComputeShader cs = particleCompute;
            float deltaTime = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            // The trail takes one entry per TrailIntervalS of real time.
            _sinceTrail += deltaTime;
            bool record = _sinceTrail >= TrailIntervalS;
            if (record)
            {
                _sinceTrail = Mathf.Min(_sinceTrail - TrailIntervalS, TrailIntervalS);
                _trailHead = (_trailHead + 1) % TrailPoints;
            }
            cs.SetInt("_ParticleCount", Count);
            cs.SetFloat("_DeltaTime", deltaTime);
            cs.SetInt("_TrailPoints", TrailPoints);
            cs.SetInt("_TrailHead", _trailHead);
            cs.SetInt("_RecordTrail", record ? 1 : 0);
            cs.SetFloat("_NestShare", NestShare);
            cs.SetBuffer(_kernel, "_Trail", _trail);
            // The speed is sized for a Scenario of 8192 m. A larger Scenario scales it, so a trail has a length on the
            // screen (docs/decisions.md, decision D54). With a Wind Grid cell above 32 m, the particles fly from the
            // center of the first cell to the center of the second cell, where the wind sample is not mixed with the ground.
            float scenarioScale = ScenarioScale(grid.ExtentM);
            bool largeCell = GridSpec.WindCellSizeM > 32f;
            cs.SetFloat("_SpeedScale", ParticleSpeedScale * scenarioScale);
            cs.SetFloat("_LifeS", LifeS);
            cs.SetFloat("_MinHeightM", largeCell ? 0.5f * GridSpec.WindCellSizeM : MinHeightM);
            cs.SetFloat("_MaxHeightM", largeCell ? 1.5f * GridSpec.WindCellSizeM : MaxHeightM);
            cs.SetInt("_Seed", (int)(++_frame * 747796405u));
            cs.SetFloat("_TurbulenceGain", _app.TurbulenceGain);
            cs.SetFloat("_TurbulenceTime", Time.unscaledTime);
            cs.SetTexture(_kernel, "_TurbulenceRead", registry.Get(SimTextures.Turbulence));
            WindNest nest = _app.Nest;
            bool nested = nest != null && nest.Active;
            cs.SetTexture(_kernel, "_NestVelocity", nested ? nest.Velocity : registry.Get(SimTextures.Velocity));
            cs.SetTexture(_kernel, "_NestTurbulence", nested ? nest.Turbulence : registry.Get(SimTextures.Turbulence));
            cs.SetVector("_NestGrid", nested ? new Vector4(nest.Domain.Nx, nest.Domain.Ny, nest.Domain.Nz, nest.Domain.CellSize) : Vector4.zero);
            cs.SetVector("_NestOrigin", nested ? new Vector4(nest.Domain.OriginXZ.x, nest.Domain.BottomY, nest.Domain.OriginXZ.y, nest.RampM) : Vector4.zero);
            cs.SetInt("_WindGridSizeX", grid.WindCellsX);
            cs.SetInt("_WindGridSizeY", GridSpec.WindCellsY);
            cs.SetInt("_WindGridSizeZ", grid.WindCellsZ);
            cs.SetFloat("_WindCellSize", GridSpec.WindCellSizeM);
            cs.SetFloat("_WindBottomY", grid.WindBottomY);
            cs.SetTexture(_kernel, "_VelocityRead", registry.Get(SimTextures.Velocity));
            cs.SetTexture(_kernel, "_SolidMask", registry.Get(SimTextures.SolidMask));
            cs.SetTexture(_kernel, "_GroundHeight", registry.Get(SimTextures.GroundHeight));
            cs.SetBuffer(_kernel, "_Particles", _particles);
            cs.Dispatch(_kernel, (Count + 255) / 256, 1, 1);

            _material.SetBuffer("_Particles", _particles);
            _material.SetBuffer("_Trail", _trail);
            _material.SetInt("_TrailPoints", TrailPoints);
            _material.SetInt("_TrailHead", _trailHead);
            _material.SetFloat("_TrailFraction", _sinceTrail / TrailIntervalS);
            _material.SetFloat("_LifeS", LifeS);
            // The share of the day: 1 with the sun 14 degrees or more above the horizon, 0 at night.
            WeatherModel weather = _app.Weather;
            float day = weather != null ? Mathf.Clamp01(weather.DisplaySunDirection.y * 4f) * weather.Twilight : 1f;
            Brightness = Mathf.Lerp(NightBrightness, DayBrightness, day);
            _material.SetFloat("_Brightness", Brightness);
            _material.SetFloat("_Opacity", Mathf.Clamp01(Opacity));
            _material.SetFloat("_SizeM", SizeM);
            _material.SetInt("_ColorMode", (int)Color);
            _material.SetFloat("_VerticalRange", VerticalRangeMps);
            float extent = grid.ExtentM;
            var bounds = new Bounds(new Vector3(extent * 0.5f, grid.WindBottomY + 0.5f * GridSpec.WindCellsY * GridSpec.WindCellSizeM, extent * 0.5f), new Vector3(extent, GridSpec.WindCellsY * GridSpec.WindCellSizeM, extent) * 1.2f);
            var parameters = new RenderParams(_material)
            {
                worldBounds = bounds,
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
            };
            Graphics.RenderPrimitives(parameters, MeshTopology.Triangles, Count * 6 * TrailPoints);
        }
    }
}
