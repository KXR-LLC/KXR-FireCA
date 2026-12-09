using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Unity.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.UIElements;

namespace FireCA
{
    /// <summary>One sample of a Probe. A Probe records one sample each 60 seconds of the Sim Clock.</summary>
    public struct ProbeSample
    {
        public double TimeS;
        public float AirTempC, RhPct, M1Pct, InsolationWm2, WindSpeedMps, WindFromDeg, HeadRosMps, FlameLengthM;
    }

    /// <summary>The variables of a sample that a strip chart of the Graph Panel can show.</summary>
    public enum ProbeVariable { AirTemperature, RelativeHumidity, Moisture1h, Insolation, WindSpeed, WindDirection, HeadRateOfSpread, FlameLength }

    /// <summary>A pin at one Fire Grid cell (docs/06-instruction-tools.md, "Probe").</summary>
    public sealed class Probe
    {
        public int Index;
        public string Letter => "ABCD".Substring(Index, 1);
        public Color Color => Probes.Colors[Index];
        public int CellI, CellJ;
        /// <summary>The world position (X, Z) of the center of the cell, m.</summary>
        public Vector2 World;
        public double PlacedS;
        /// <summary>The newest values of the cell, or null before the first readback.</summary>
        public ProbeReading Reading;
        public readonly List<ProbeSample> Samples = new List<ProbeSample>();
        internal double NextSampleS;
    }

    /// <summary>
    /// The Probes: the Probe tool, the readback of the cell values, the sample recorder, the pins, and the CSV
    /// export. This component builds the Probe Panel and the Graph Panel.
    /// </summary>
    [DefaultExecutionOrder(-30)]
    public sealed class Probes : MonoBehaviour
    {
        public const int MaxProbes = 4;
        public const double SampleIntervalS = 60.0;
        public const int MaxSamples = 2880;
        /// <summary>The Probe Panel updates four times per second.</summary>
        public const float UpdateIntervalS = 0.25f;
        public static readonly Color[] Colors = { UiStyle.Hex(0x5CC8EA), UiStyle.Hex(0xF6A63A), UiStyle.Hex(0x7BE07B), UiStyle.Hex(0xC77DFF) };
        public static readonly string[] VariableNames =
        {
            "Air temperature", "Relative humidity", "1-h fuel moisture", "Insolation", "Surface Wind speed", "Surface Wind direction",
            "Head rate of spread", "Flame length",
        };

        [SerializeField] ComputeShader probeCompute;
        public ComputeShader ProbeCompute { get => probeCompute; set => probeCompute = value; }

        FireCAApp _app;
        MapView _view;
        AnnotationTools _tools;
        Camera _camera;
        ComputeBuffer _buffer;
        int _kernel;
        readonly Probe[] _slots = new Probe[MaxProbes];
        readonly Vector4[] _cells = new Vector4[MaxProbes];
        float _sinceRequest = 10f;
        bool _requestPending;
        int _placementSerial;
        ProbePanelUi _panel;
        GraphPanelUi _graph;
        VisualElement _pinLayer;
        readonly VisualElement[] _mainPins = new VisualElement[MaxProbes], _insetPins = new VisualElement[MaxProbes];
        readonly Stopwatch _watch = new Stopwatch();
        double _costWindowMs;
        int _costFrames;

        /// <summary>The four Probe slots A, B, C, and D. A free slot is null.</summary>
        public IReadOnlyList<Probe> Slots => _slots;
        public Probe Selected { get; private set; }
        /// <summary>While true, a click on the terrain places a Probe.</summary>
        public bool ToolOn { get; private set; }
        public bool GraphOpen => _graph != null && _graph.Open;
        public bool PanelVisible => _panel != null && _panel.Visible;
        /// <summary>True after the user closed the Probe Panel with its close button.</summary>
        public bool PanelClosed => _panel != null && _panel.Closed;

        /// <summary>
        /// Opens the Probe Panel, or closes it until the user opens it again (decision D41). A click on a pin, a
        /// click on the Probe toggle, and a new Probe open the panel.
        /// </summary>
        public void SetPanelOpen(bool open) => _panel?.SetOpen(open);
        /// <summary>The folder of the CSV files.</summary>
        public static string ExportFolder => Path.Combine(Application.persistentDataPath, "Exports");
        /// <summary>The mean CPU time of the Probes, the Probe Panel, and the Graph Panel per frame, ms.</summary>
        public float CostMsPerFrame { get; private set; }
        /// <summary>Raised after a Probe is placed, moved, removed, or selected.</summary>
        public event Action Changed;

        public int Count
        {
            get
            {
                int count = 0;
                foreach (Probe p in _slots) if (p != null) count++;
                return count;
            }
        }

        void Start()
        {
            _app = FireCAApp.Instance;
            _view = FindFirstObjectByType<MapView>();
            _tools = FindFirstObjectByType<AnnotationTools>();
            var rig = FindFirstObjectByType<CameraRig>();
            _camera = rig != null ? rig.GetComponent<Camera>() : Camera.main;
            if (probeCompute != null)
            {
                _buffer = new ComputeBuffer(MaxProbes * 5, 4 * sizeof(float), ComputeBufferType.Structured);
                _kernel = probeCompute.FindKernel("ProbeKernel");
            }
            if (_app != null)
            {
                _app.ScenarioChanged += OnScenarioChanged;
                _app.StateRestored += OnStateRestored;
            }
            Units.Changed += OnUnitsChanged;
            BuildUi();
        }

        void OnDestroy()
        {
            if (_app != null)
            {
                _app.ScenarioChanged -= OnScenarioChanged;
                _app.StateRestored -= OnStateRestored;
            }
            Units.Changed -= OnUnitsChanged;
            AsyncGPUReadback.WaitAllRequests();
            _buffer?.Release();
            _buffer = null;
        }

        void OnUnitsChanged()
        {
            _panel?.Refresh(Selected);
            _graph?.MarkChanged();
        }

        // A restore of a Snapshot keeps the Probes and removes the samples that are later than the Snapshot.
        void OnStateRestored()
        {
            double now = _app.Clock.Seconds;
            foreach (Probe p in _slots)
            {
                if (p == null) continue;
                p.Samples.RemoveAll(s => s.TimeS > now + 1e-6);
                if (p.PlacedS > now) p.PlacedS = now;
                p.NextSampleS = p.Samples.Count > 0 ? p.Samples[p.Samples.Count - 1].TimeS + SampleIntervalS : p.PlacedS;
                p.Reading = null;
            }
            _placementSerial++;
            _sinceRequest = 10f;
            NotifyChanged();
        }

        // A Scenario load removes every Probe.
        void OnScenarioChanged()
        {
            for (int k = 0; k < MaxProbes; k++) _slots[k] = null;
            Selected = null;
            _placementSerial++;
            NotifyChanged();
        }

        void NotifyChanged()
        {
            _panel?.Refresh(Selected);
            _graph?.MarkChanged();
            Changed?.Invoke();
        }

        // ---- placement ----

        public void SetToolOn(bool on)
        {
            if (on == ToolOn) return;
            ToolOn = on;
            if (on)
            {
                if (_tools != null) _tools.SetTool(AnnotationTool.None);
                if (_app != null) _app.IgniteToolOn = false;
            }
        }

        /// <summary>
        /// Places the next free Probe at a world position (X, Z), in the order A, B, C, D. When four Probes exist,
        /// the selected Probe moves to the position.
        /// </summary>
        public Probe Place(Vector2 world)
        {
            for (int k = 0; k < MaxProbes; k++)
                if (_slots[k] == null) return PlaceAt(k, world);
            return PlaceAt(Selected != null ? Selected.Index : 0, world);
        }

        /// <summary>Places or moves the Probe of a slot. A move clears the samples of the Probe.</summary>
        public Probe PlaceAt(int index, Vector2 world)
        {
            if (_app == null || _app.Scenario == null || index < 0 || index >= MaxProbes) return null;
            int n = _app.Scenario.Grid.FireCells;
            float cell = GridSpec.FireCellSizeM;
            Probe p = _slots[index] ?? new Probe { Index = index };
            p.CellI = Mathf.Clamp(Mathf.FloorToInt(world.x / cell), 0, n - 1);
            p.CellJ = Mathf.Clamp(Mathf.FloorToInt(world.y / cell), 0, n - 1);
            p.World = new Vector2((p.CellI + 0.5f) * cell, (p.CellJ + 0.5f) * cell);
            p.PlacedS = _app.Clock.Seconds;
            p.NextSampleS = p.PlacedS;
            p.Samples.Clear();
            p.Reading = null;
            _slots[index] = p;
            Selected = p;
            _placementSerial++;
            _sinceRequest = 10f;
            _panel?.SetOpen(true);
            NotifyChanged();
            return p;
        }

        public void Remove(Probe probe)
        {
            if (probe == null || _slots[probe.Index] != probe) return;
            _slots[probe.Index] = null;
            if (Selected == probe)
            {
                Selected = null;
                foreach (Probe p in _slots) if (p != null) { Selected = p; break; }
            }
            _placementSerial++;
            NotifyChanged();
        }

        public void Select(Probe probe)
        {
            if (probe == null || _slots[probe.Index] != probe || Selected == probe) return;
            Selected = probe;
            NotifyChanged();
        }

        // ---- readback ----

        void Dispatch()
        {
            GridSpec grid = _app.Scenario.Grid;
            TextureRegistry registry = _app.Registry;
            for (int k = 0; k < MaxProbes; k++)
                _cells[k] = _slots[k] != null ? new Vector4(_slots[k].CellI, _slots[k].CellJ, 1f, 0f) : Vector4.zero;
            probeCompute.SetInt("_FireGridSize", grid.FireCells);
            probeCompute.SetFloat("_FireCellSize", GridSpec.FireCellSizeM);
            probeCompute.SetVectorArray("_ProbeCells", _cells);
            probeCompute.SetTexture(_kernel, "_Fuel", registry.Get(SimTextures.Fuel));
            probeCompute.SetTexture(_kernel, "_Moisture1h", registry.Get(SimTextures.Moisture1h));
            probeCompute.SetTexture(_kernel, "_Insolation", registry.Get(SimTextures.Insolation));
            probeCompute.SetTexture(_kernel, "_ArrivalRead", registry.Get(SimTextures.ArrivalTime));
            probeCompute.SetTexture(_kernel, "_Slope", registry.Get(SimTextures.Slope));
            probeCompute.SetTexture(_kernel, "_SurfaceWind", registry.Get(SimTextures.SurfaceWind));
            probeCompute.SetTexture(_kernel, "_SpreadARead", registry.Get(SimTextures.SpreadA));
            probeCompute.SetTexture(_kernel, "_SpreadBRead", registry.Get(SimTextures.SpreadB));
            probeCompute.SetTexture(_kernel, "_Treatment", registry.Get(SimTextures.Treatment));
            probeCompute.SetBuffer(_kernel, "_ProbeOut", _buffer);
            probeCompute.Dispatch(_kernel, 1, 1, 1);
        }

        // The values of the Weather Model at the time of a readback.
        struct Frame
        {
            public double ClockS;
            public float M10, M100, MLive, SourceHoldS;
            public Vector4 WeatherA, WeatherB;
            public int Serial;
            public bool TreatmentOn;
            public float RetardantStrength, WaterStrength;
        }

        Frame CaptureFrame()
        {
            WeatherModel w = _app.Weather;
            return new Frame
            {
                ClockS = _app.Clock.Seconds, M10 = w.M10, M100 = w.M100, MLive = w.MLive, SourceHoldS = _app.Spread.SourceHoldS,
                WeatherA = w.WeatherA, WeatherB = w.WeatherB, Serial = _placementSerial,
                TreatmentOn = _app.Spread.TreatmentOn, RetardantStrength = _app.Spread.RetardantStrength, WaterStrength = _app.Spread.WaterStrength,
            };
        }

        void Apply(NativeArray<Vector4> data, in Frame frame)
        {
            // A Probe that moved after the request keeps its old values until the next readback.
            if (frame.Serial != _placementSerial) return;
            for (int k = 0; k < MaxProbes; k++)
            {
                Probe p = _slots[k];
                if (p == null) continue;
                Vector4 a = data[k * 5], b = data[k * 5 + 1];
                float elevation = _app.SampleElevation(p.World.x, p.World.y);
                // The air temperature and the relative humidity of the cell, from the equations of the Weather Model.
                double solarHour = WeatherEquations.SolarHour(frame.WeatherA.x, frame.WeatherA.y);
                double reference = WeatherEquations.ReferenceTempC(frame.WeatherA.z, frame.WeatherA.w, solarHour);
                double air = WeatherEquations.AirTempC(reference, frame.WeatherB.y, elevation, frame.WeatherB.z);
                double rh = WeatherEquations.RelativeHumidityPct(WeatherEquations.VaporPressure(frame.WeatherB.x, frame.WeatherA.z), air);
                var values = new ProbeValues
                {
                    M1 = a.x, InsolationWm2 = a.y, Gradient = new Vector2(a.z, a.w),
                    Wind = new Vector2(b.x, b.y), ArrivalS = b.z, FuelCode = Mathf.RoundToInt(b.w),
                    SpreadA = data[k * 5 + 2], SpreadB = data[k * 5 + 3],
                    Treatment = frame.TreatmentOn ? data[k * 5 + 4] : Vector4.zero,
                    RetardantStrength = frame.RetardantStrength, WaterStrength = frame.WaterStrength,
                    M10 = frame.M10, M100 = frame.M100, MLive = frame.MLive,
                    AirTempC = (float)air, RhPct = (float)rh, ElevationM = elevation,
                    ClockS = frame.ClockS, SourceHoldS = frame.SourceHoldS,
                };
                p.Reading = ProbeModel.Compute(values);
            }
            _panel?.Refresh(Selected);
        }

        /// <summary>Reads the values of every Probe now and waits for the result. The tests call this.</summary>
        public void RefreshNow()
        {
            if (probeCompute == null || _app == null || _app.Scenario == null || Count == 0) return;
            Dispatch();
            Frame frame = CaptureFrame();
            var request = AsyncGPUReadback.Request(_buffer);
            request.WaitForCompletion();
            if (!request.hasError) Apply(request.GetData<Vector4>(), frame);
            RecordSamples();
        }

        void RequestAsync()
        {
            Dispatch();
            Frame frame = CaptureFrame();
            _requestPending = true;
            AsyncGPUReadback.Request(_buffer, request =>
            {
                _requestPending = false;
                if (_buffer == null || request.hasError || _app == null || _app.Scenario == null) return;
                Apply(request.GetData<Vector4>(), frame);
            });
        }

        // ---- samples ----

        // One sample per Probe each 60 seconds of the Sim Clock, from the time of placement.
        void RecordSamples()
        {
            double now = _app.Clock.Seconds;
            bool added = false;
            foreach (Probe p in _slots)
            {
                if (p == null || p.Reading == null) continue;
                // A Scenario reset puts the Sim Clock back.
                if (now < p.PlacedS) { p.PlacedS = now; p.NextSampleS = now; p.Samples.Clear(); }
                while (now >= p.NextSampleS - 1e-6)
                {
                    ProbeReading r = p.Reading;
                    p.Samples.Add(new ProbeSample
                    {
                        TimeS = p.NextSampleS, AirTempC = r.Values.AirTempC, RhPct = r.Values.RhPct, M1Pct = r.Values.M1 * 100f,
                        InsolationWm2 = r.Values.InsolationWm2, WindSpeedMps = (float)r.WindSpeedMps, WindFromDeg = (float)r.WindFromDeg,
                        HeadRosMps = (float)r.HeadRosMps, FlameLengthM = (float)r.FlameLengthM,
                    });
                    // The app keeps at most 2880 samples per Probe and drops the oldest sample first.
                    if (p.Samples.Count > MaxSamples) p.Samples.RemoveAt(0);
                    p.NextSampleS += SampleIntervalS;
                    added = true;
                }
            }
            if (added) _graph?.MarkChanged();
        }

        public static float SampleValue(in ProbeSample s, ProbeVariable variable)
        {
            switch (variable)
            {
                case ProbeVariable.AirTemperature: return s.AirTempC;
                case ProbeVariable.RelativeHumidity: return s.RhPct;
                case ProbeVariable.Moisture1h: return s.M1Pct;
                case ProbeVariable.Insolation: return s.InsolationWm2;
                case ProbeVariable.WindSpeed: return s.WindSpeedMps;
                case ProbeVariable.WindDirection: return s.WindFromDeg;
                case ProbeVariable.HeadRateOfSpread: return s.HeadRosMps;
                default: return s.FlameLengthM;
            }
        }

        /// <summary>The text of a sample value in the Unit System.</summary>
        public static string FormatValue(ProbeVariable variable, double value)
        {
            switch (variable)
            {
                case ProbeVariable.AirTemperature: return Units.Temperature(value);
                case ProbeVariable.RelativeHumidity: return $"{value:F0} %";
                case ProbeVariable.Moisture1h: return $"{value:F1} %";
                case ProbeVariable.Insolation: return $"{value:F0} W/m2";
                case ProbeVariable.WindSpeed: return Units.WindSpeed(value);
                case ProbeVariable.WindDirection: return $"{value:F0} deg";
                case ProbeVariable.HeadRateOfSpread: return Units.RateOfSpread(value);
                default: return Units.FlameLength(value);
            }
        }

        // ---- CSV export ----

        public const string CsvHeader = "time_s,clock,air_temp_c,rh_pct,m1_pct,insolation_w_m2,wind_speed_m_s,wind_from_deg,head_ros_m_s,flame_length_m";

        /// <summary>The CSV text of a Probe: one header line and one line per sample, in SI units.</summary>
        public string CsvText(Probe probe)
        {
            var text = new StringBuilder(CsvHeader + "\n");
            CultureInfo c = CultureInfo.InvariantCulture;
            foreach (ProbeSample s in probe.Samples)
                text.Append(string.Format(c, "{0:F1},{1},{2:F3},{3:F3},{4:F3},{5:F2},{6:F3},{7:F2},{8:F5},{9:F3}\n",
                    s.TimeS, Annotation.ClockTime(_app.Clock, s.TimeS), s.AirTempC, s.RhPct, s.M1Pct, s.InsolationWm2,
                    s.WindSpeedMps, s.WindFromDeg, s.HeadRosMps, s.FlameLengthM));
            return text.ToString();
        }

        /// <summary>Writes one CSV file per Probe to the Exports folder. Returns the paths of the files.</summary>
        public List<string> ExportCsv()
        {
            var paths = new List<string>();
            if (_app == null || _app.Scenario == null) return paths;
            Directory.CreateDirectory(ExportFolder);
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            foreach (Probe p in _slots)
            {
                if (p == null) continue;
                string path = Path.Combine(ExportFolder, $"probe-{p.Letter}-{_app.Scenario.Id}-{stamp}.csv");
                File.WriteAllText(path, CsvText(p));
                paths.Add(path);
            }
            return paths;
        }

        // ---- UI ----

        public void SetGraphOpen(bool open)
        {
            _graph?.SetOpen(open);
        }

        void BuildUi()
        {
            var document = FindFirstObjectByType<UIDocument>();
            if (document == null) return;
            VisualElement root = document.rootVisualElement;

            _pinLayer = UiStyle.Box("fc-map-canvas");
            _pinLayer.name = "probe-pins";
            _pinLayer.pickingMode = PickingMode.Ignore;
            for (int k = 0; k < MaxProbes; k++)
            {
                _mainPins[k] = MakePin(k);
                _insetPins[k] = MakePin(k);
                _pinLayer.Add(_mainPins[k]);
                _pinLayer.Add(_insetPins[k]);
            }
            root.Add(_pinLayer);

            _panel = new ProbePanelUi(this);
            root.Add(_panel.Root);
            _graph = new GraphPanelUi(this, _app);
            root.Add(_graph.Root);
        }

        static VisualElement MakePin(int index)
        {
            var pin = UiStyle.Box("fc-pin");
            pin.pickingMode = PickingMode.Ignore;
            pin.style.borderLeftColor = pin.style.borderRightColor = pin.style.borderTopColor = pin.style.borderBottomColor = Colors[index];
            var letter = UiStyle.Text_("ABCD".Substring(index, 1), "fc-bold");
            letter.pickingMode = PickingMode.Ignore;
            letter.style.color = Colors[index];
            pin.Add(letter);
            pin.style.display = DisplayStyle.None;
            return pin;
        }

        /// <summary>The screen position (pixels, origin at the bottom left) of a Probe in the Main View, or false when it is not in view.</summary>
        public bool MainScreenPosition(Probe p, out Vector2 screen)
        {
            screen = default;
            if (_view != null && _view.MapIsMain)
            {
                screen = _view.WorldToScreen(p.World);
                return screen.x >= 0f && screen.y >= 0f && screen.x <= Screen.width && screen.y <= Screen.height;
            }
            return CameraScreenPosition(p, out screen);
        }

        bool CameraScreenPosition(Probe p, out Vector2 screen)
        {
            screen = default;
            if (_camera == null) return false;
            var world = new Vector3(p.World.x, _app.SampleElevation(p.World.x, p.World.y) + 2f, p.World.y);
            Vector3 s = _camera.WorldToScreenPoint(world);
            screen = new Vector2(s.x, s.y);
            if (s.z <= 0f || !_camera.pixelRect.Contains(screen)) return false;
            // A ridge between the camera and the Probe hides the pin. The test runs four times per second.
            if (_occlusionDue)
            {
                Vector3 from = _camera.transform.position;
                float distance = Vector3.Distance(from, world);
                _occluded[p.Index] = _app.RaycastTerrain(new Ray(from, (world - from) / Mathf.Max(distance, 1e-3f)), out Vector3 hit)
                    && Vector3.Distance(from, hit) < distance - Mathf.Max(8f, distance * 0.02f);
            }
            return !_occluded[p.Index];
        }

        readonly bool[] _occluded = new bool[MaxProbes];
        bool _occlusionDue;
        float _sinceOcclusion = 10f;

        void PlacePins()
        {
            if (_pinLayer == null || _view == null) return;
            _sinceOcclusion += Time.unscaledDeltaTime;
            _occlusionDue = _sinceOcclusion >= UpdateIntervalS;
            if (_occlusionDue) _sinceOcclusion = 0f;
            bool mapIsMain = _view.MapIsMain;
            Rect inset = _view.InsetScreenRect;
            for (int k = 0; k < MaxProbes; k++)
            {
                Probe p = _slots[k];
                bool showMain = false, showInset = false;
                Vector2 main = default, small = default;
                if (p != null)
                {
                    showMain = MainScreenPosition(p, out main);
                    // The pin of a Probe that the user drags follows the pointer.
                    if (Dragging && p == _dragProbe) { main = _dragPointer; showMain = true; }
                    if (_view.InsetVisible)
                    {
                        if (mapIsMain) showInset = CameraScreenPosition(p, out small);
                        else
                        {
                            float extent = _app.Scenario.Grid.ExtentM;
                            small = new Vector2(inset.x + p.World.x / extent * inset.width, inset.y + p.World.y / extent * inset.height);
                            showInset = true;
                        }
                        // The pin of the Main View does not cover the Inset.
                        if (showMain && inset.Contains(main)) showMain = false;
                    }
                }
                Show(_mainPins[k], showMain, main, p == Selected);
                Show(_insetPins[k], showInset, small, false);
            }
            _occlusionDue = false;
        }

        void Show(VisualElement pin, bool show, Vector2 screen, bool selected)
        {
            DisplayStyle display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (pin.style.display != display) pin.style.display = display;
            if (!show) return;
            // A style changes only when its value changes, so a still pin costs no layout.
            Vector2 at = _view.ScreenToPanel(screen);
            float left = Mathf.Round(at.x - 11f), top = Mathf.Round(at.y - 11f);
            if (pin.style.left.value.value != left) pin.style.left = left;
            if (pin.style.top.value.value != top) pin.style.top = top;
            pin.EnableInClassList("fc-pin--on", selected);
        }

        // ---- frame ----

        void Update()
        {
            if (_app == null || _app.Scenario == null) return;
            _watch.Restart();
            var mouse = Mouse.current;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.deleteKey.wasPressedThisFrame && Selected != null && (_tools == null || _tools.Selected == null))
                Remove(Selected);

            if (mouse != null)
                HandlePointer(mouse.position.ReadValue(), mouse.leftButton.wasPressedThisFrame, mouse.leftButton.isPressed, mouse.leftButton.wasReleasedThisFrame);
            _costWindowMs += _watch.Elapsed.TotalMilliseconds;
        }

        // ---- the pointer: select, place, and drag (docs/decisions.md, decision D51) ----

        /// <summary>The distance that the pointer moves with the button down before a press on a pin is a drag, pixels.</summary>
        public const float DragThresholdPx = 6f;

        Probe _dragProbe;
        Vector2 _dragStart, _dragPointer;

        /// <summary>The Probe that the user drags, or null.</summary>
        public Probe Dragged => Dragging ? _dragProbe : null;
        /// <summary>True while the user drags a pin.</summary>
        public bool Dragging { get; private set; }

        /// <summary>
        /// Takes the state of the pointer in one frame. A press on a pin selects the Probe. A drag of the pin and a
        /// release over the terrain move the Probe to that place, which clears its samples. With the Probe tool on,
        /// a press on the terrain places a Probe. The positions are screen pixels with the origin at the bottom left.
        /// </summary>
        public void HandlePointer(Vector2 pointer, bool pressed, bool held, bool released)
        {
            if (pressed)
            {
                Dragging = false;
                _dragProbe = null;
                bool blocked = _app.PointerBlocked != null && _app.PointerBlocked(pointer);
                if (!blocked)
                {
                    Probe hit = null;
                    foreach (Probe p in _slots)
                        if (p != null && MainScreenPosition(p, out Vector2 at) && Vector2.Distance(at, pointer) < 14f) hit = p;
                    if (hit != null)
                    {
                        Select(hit);
                        SetPanelOpen(true);
                        _dragProbe = hit;
                        _dragStart = pointer;
                    }
                    else if (ToolOn && _app.PickTerrain != null && _app.PickTerrain(pointer, out Vector3 world))
                        Place(new Vector2(world.x, world.z));
                }
            }
            if (_dragProbe == null) return;
            if (_slots[_dragProbe.Index] != _dragProbe) { _dragProbe = null; Dragging = false; return; }
            _dragPointer = pointer;
            if (held && !Dragging && Vector2.Distance(pointer, _dragStart) > DragThresholdPx) Dragging = true;
            if (released || !held)
            {
                // A release over a panel or outside the terrain leaves the Probe at its place.
                bool blocked = _app.PointerBlocked != null && _app.PointerBlocked(pointer);
                if (Dragging && !blocked && _app.PickTerrain != null && _app.PickTerrain(pointer, out Vector3 world))
                    PlaceAt(_dragProbe.Index, new Vector2(world.x, world.z));
                _dragProbe = null;
                Dragging = false;
            }
        }

        void LateUpdate()
        {
            if (_app == null || _app.Scenario == null) return;
            _watch.Restart();
            StepScheduler scheduler = _app.Scheduler;
            int count = Count;
            // With a Probe, the behavior pass runs on the full Fire Grid four times per second, so the values of a
            // cell outside the active blocks are as new as the Probe Panel (docs/decisions.md, decision D37).
            if (scheduler != null) scheduler.FullBehaviorIntervalS = count > 0 ? UpdateIntervalS : StepScheduler.DefaultFullBehaviorIntervalS;

            _sinceRequest += Time.unscaledDeltaTime;
            if (count > 0 && probeCompute != null && !_requestPending && _sinceRequest >= UpdateIntervalS)
            {
                // The readback follows a behavior pass on the full Fire Grid, so Spread A matches the Surface Wind.
                bool fresh = scheduler == null || !_app.SchedulerEnabled || scheduler.FullBehaviorRanThisFrame || _sinceRequest >= 4f * UpdateIntervalS;
                if (fresh)
                {
                    _sinceRequest = 0f;
                    RequestAsync();
                }
            }
            if (count > 0) RecordSamples();
            PlacePins();
            _graph?.Tick();
            _costWindowMs += _watch.Elapsed.TotalMilliseconds;

            _costFrames++;
            if (_costFrames >= 60)
            {
                CostMsPerFrame = (float)((_costWindowMs + (_graph != null ? _graph.TakeDrawMs() : 0.0)) / _costFrames);
                _costWindowMs = 0.0;
                _costFrames = 0;
            }
        }

        internal void AddCost(double ms) => _costWindowMs += ms;
        internal FireCAApp App => _app;
    }
}
