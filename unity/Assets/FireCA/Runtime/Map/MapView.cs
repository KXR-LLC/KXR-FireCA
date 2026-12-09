using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace FireCA
{
    /// <summary>The values at one point of the Map View, from the CPU copies of Elevation and Fuel.</summary>
    public struct MapReadout
    {
        public bool Inside;
        public float XM, ZM, ElevationM, SlopePct;
        public int FuelCode;
        public string FuelName;
        /// <summary>True when the Scenario has a georeference. Then LatitudeDeg and LongitudeDeg hold the place of the pointer.</summary>
        public bool HasLatLon;
        public double LatitudeDeg, LongitudeDeg;
    }

    /// <summary>
    /// The Map View: the top-down map of the Scenario, drawn by the Map Shader (docs/06-instruction-tools.md).
    /// This component owns the exchange of the Main View and the Inset, the zoom and the pan of the Map View, and
    /// the coordinate readout. North is at the top of the Map View.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public sealed class MapView : MonoBehaviour
    {
        /// <summary>The side of the Inset, as a share of the screen height.</summary>
        public const float InsetHeightShare = 0.28f;
        /// <summary>The distance from the Inset to the right edge and to the bottom edge of the screen, in panel units.</summary>
        public const float InsetMargin = 16f;
        /// <summary>The spacing of the wind arrows at the default zoom, m.</summary>
        public const float ArrowSpacingM = 256f;
        public const float DefaultOverlayOpacity = 0.7f;
        public const float MinPresentationScale = 1f, MaxPresentationScale = 2f;

        [SerializeField] Material mapMaterial;
        public Material MapMaterial { get => mapMaterial; set => mapMaterial = value; }

        static readonly int MapViewId = Shader.PropertyToID("_MapView");
        static readonly int MapSizeId = Shader.PropertyToID("_MapSize");
        static readonly int MapLayersId = Shader.PropertyToID("_MapLayers");
        static readonly int MapBaseId = Shader.PropertyToID("_MapBase");
        static readonly int MapScoreId = Shader.PropertyToID("_MapScore");
        static readonly int MapBackgroundId = Shader.PropertyToID("_MapBackground");
        static readonly int MapFireColorId = Shader.PropertyToID("_MapFireColor");
        static readonly int MapWindColorId = Shader.PropertyToID("_MapWindColor");
        static readonly int MapTeamColorId = Shader.PropertyToID("_MapTeamColor");
        static readonly int MapGhostOnId = Shader.PropertyToID("_MapGhostOn");
        static readonly int MapTreatmentId = Shader.PropertyToID("_MapTreatment");
        static readonly int MapFirelineColorId = Shader.PropertyToID("_MapFirelineColor");
        static readonly int MapRetardantColorId = Shader.PropertyToID("_MapRetardantColor");
        static readonly int MapWaterColorId = Shader.PropertyToID("_MapWaterColor");
        static readonly int MapAlertColorId = Shader.PropertyToID("_MapAlertColor");

        /// <summary>The ends of the color scale of the fire perimeter, m/s: 1 chain/h and 160 chains/h (decision D48).</summary>
        public const float EdgeRateMinMps = 0.0055880f, EdgeRateMaxMps = 0.8940800f;

        /// <summary>
        /// The color of the fire perimeter for a rate of spread, as the Map Shader computes it: black for an edge
        /// that does not move, then red, yellow, and white for the fastest edge. The color is linear.
        /// </summary>
        public static Color PerimeterColor(float rateMps)
        {
            float t = Mathf.Clamp01(Mathf.Log(Mathf.Max(rateMps, 1e-6f) / EdgeRateMinMps) / Mathf.Log(EdgeRateMaxMps / EdgeRateMinMps));
            var red = new Color(0.80f, 0.03f, 0.02f);
            var yellow = new Color(1f, 0.80f, 0.05f);
            if (t < 1f / 3f) return Color.Lerp(Color.black, red, t * 3f);
            if (t < 2f / 3f) return Color.Lerp(red, yellow, t * 3f - 1f);
            return Color.Lerp(yellow, Color.white, t * 3f - 2f);
        }

        /// <summary>The rate of spread at a share of the color scale of the fire perimeter, m/s.</summary>
        public static float EdgeRateAt(float share) => EdgeRateMinMps * Mathf.Pow(EdgeRateMaxMps / EdgeRateMinMps, share);
        static readonly int MapGhostColorId = Shader.PropertyToID("_MapGhostColor");
        static readonly int MapRecordId = Shader.PropertyToID("_MapRecord");
        static readonly int MapRecordOnId = Shader.PropertyToID("_MapRecordOn");
        static readonly int[] GhostIds = { Shader.PropertyToID("_MapGhost0"), Shader.PropertyToID("_MapGhost1"), Shader.PropertyToID("_MapGhost2") };
        Snapshots _snapshots;

        FireCAApp _app;
        CameraRig _rig;
        Camera _camera;
        UIDocument _document;
        PanelSettings _panelSettings;
        AnnotationTools _tools;
        RenderTexture _mainTexture, _insetTexture;
        VisualElement _root, _mainLayer, _inset, _furniture;
        readonly Image[] _mainParts = new Image[4];
        Image _insetImage;
        MapCanvas _mainCanvas, _insetCanvas;
        Label _insetCaption, _readoutLabel, _scaleLabel;
        VisualElement _scaleBar;
        float _lastClickTime = -10f;
        Vector2 _lastClickPosition;
        bool _panning;
        float _presentationScale = 1f;
        Vector2Int _referenceResolution = new Vector2Int(1920, 1080);

        /// <summary>True when the Map View is the Main View. False when the 3D view is the Main View.</summary>
        public bool MapIsMain { get; private set; }
        /// <summary>True when the Inset is on show.</summary>
        public bool InsetVisible { get; private set; } = true;
        /// <summary>The world position (X, Z) at the center of the Map View as the Main View, m.</summary>
        public Vector2 Center { get; private set; }
        /// <summary>The zoom of the Map View as the Main View: meters per screen pixel.</summary>
        public float MetersPerPixel { get; private set; } = 4f;
        /// <summary>Raised after an exchange of the views and after a change of the Inset toggle.</summary>
        public event Action Changed;

        // ---- layers ----

        /// <summary>Layer 4: the contour lines.</summary>
        public bool ContoursVisible { get; set; } = true;
        /// <summary>Layer 8: the Ghost Run. Milestone M12 builds the layer.</summary>
        public bool GhostVisible { get; set; } = true;
        /// <summary>The perimeters of the Record (decision D54). The layer shows only for a Scenario with a Record.</summary>
        public bool RecordVisible { get; set; } = true;
        /// <summary>Layer 10: the arrows of the Surface Wind.</summary>
        public bool WindArrowsVisible { get; set; } = true;
        /// <summary>Layer 12: the north arrow, the scale bar, the coordinate readout, and the footprint of the 3D camera.</summary>
        public bool FurnitureVisible { get; set; } = true;
        /// <summary>The Map Overlay, or null for none. The Map Overlay is independent of the Overlay of the 3D view.</summary>
        public OverlayInfo MapOverlay { get; set; }
        public float MapOverlayOpacity { get; set; } = DefaultOverlayOpacity;

        // The fills of a Prediction on the Map View while the Score Card is open.
        public bool ScoreFillOn { get; set; }
        public Color ScoreFillColor { get; set; } = Color.white;
        public double ScoreFillCreatedS { get; set; }
        public double ScoreFillTargetS { get; set; }

        /// <summary>The scale of every UI element, from 1.0 to 2.0 (docs/06-instruction-tools.md, "Presentation Rules").</summary>
        public float PresentationScale
        {
            get => _presentationScale;
            set
            {
                _presentationScale = Mathf.Clamp(value, MinPresentationScale, MaxPresentationScale);
                if (_panelSettings != null)
                    _panelSettings.referenceResolution = new Vector2Int(
                        Mathf.RoundToInt(_referenceResolution.x / _presentationScale), Mathf.RoundToInt(_referenceResolution.y / _presentationScale));
            }
        }

        /// <summary>The values at the pointer, or a readout with Inside false.</summary>
        public MapReadout Readout { get; private set; }
        /// <summary>The text of the coordinate readout.</summary>
        public string ReadoutText => _readoutLabel != null ? _readoutLabel.text : "";
        /// <summary>The texture of the Map View as the Main View. The size is the size of the screen.</summary>
        public RenderTexture MainTexture => _mainTexture;
        public Camera ViewCamera => _camera;

        void Awake()
        {
            // The UI gets its own copy of the panel settings, so the Presentation scale does not change the asset.
            _document = FindFirstObjectByType<UIDocument>();
            if (_document != null && _document.panelSettings != null)
            {
                _referenceResolution = _document.panelSettings.referenceResolution;
                _panelSettings = Instantiate(_document.panelSettings);
                _panelSettings.name = _document.panelSettings.name;
                _document.panelSettings = _panelSettings;
            }
        }

        void Start()
        {
            _app = FireCAApp.Instance;
            _rig = FindFirstObjectByType<CameraRig>();
            _camera = _rig != null ? _rig.GetComponent<Camera>() : Camera.main;
            _tools = FindFirstObjectByType<AnnotationTools>();
            _snapshots = FindFirstObjectByType<Snapshots>();
            if (_app != null)
            {
                _app.PickTerrain = PickTerrain;
                _app.ScenarioChanged += OnScenarioChanged;
            }
            BuildUi();
            OnScenarioChanged();
        }

        void OnDestroy()
        {
            if (_app != null) _app.ScenarioChanged -= OnScenarioChanged;
            if (_camera != null) _camera.rect = new Rect(0f, 0f, 1f, 1f);
            Release(ref _mainTexture);
            Release(ref _insetTexture);
            if (_panelSettings != null) Destroy(_panelSettings);
        }

        static void Release(ref RenderTexture texture)
        {
            if (texture == null) return;
            texture.Release();
            Destroy(texture);
            texture = null;
        }

        void OnScenarioChanged()
        {
            if (_app == null || _app.Scenario == null) return;
            float extent = _app.Scenario.Grid.ExtentM;
            Center = new Vector2(extent * 0.5f, extent * 0.5f);
            MetersPerPixel = WholeMetersPerPixel;
        }

        // ---- the view ----

        float Extent => _app != null && _app.Scenario != null ? _app.Scenario.Grid.ExtentM : 0f;
        /// <summary>The zoom at which the whole Scenario fits the screen height: the smallest zoom.</summary>
        public float WholeMetersPerPixel => Extent > 0f ? Extent / Mathf.Max(Screen.height, 1) : 4f;
        /// <summary>The largest zoom: 1 screen pixel per Fire Grid cell.</summary>
        public float FinestMetersPerPixel => Mathf.Min(GridSpec.FireCellSizeM, WholeMetersPerPixel);

        /// <summary>Sets the center and the zoom of the Map View as the Main View.</summary>
        public void SetView(Vector2 center, float metersPerPixel)
        {
            float extent = Extent;
            MetersPerPixel = Mathf.Clamp(metersPerPixel, FinestMetersPerPixel, WholeMetersPerPixel);
            Center = new Vector2(Mathf.Clamp(center.x, 0f, extent), Mathf.Clamp(center.y, 0f, extent));
        }

        /// <summary>The zoom as a value from 0 (the whole Scenario) to 1 (1 pixel per cell).</summary>
        public void SetZoom01(float t) =>
            SetView(Center, WholeMetersPerPixel * Mathf.Pow(FinestMetersPerPixel / WholeMetersPerPixel, Mathf.Clamp01(t)));

        /// <summary>The screen position (pixels, origin at the bottom left) of a world position (X, Z) on the Map View as the Main View.</summary>
        public Vector2 WorldToScreen(Vector2 world) =>
            new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) + (world - Center) / MetersPerPixel;

        public Vector2 ScreenToWorld(Vector2 screen) =>
            Center + (screen - new Vector2(Screen.width * 0.5f, Screen.height * 0.5f)) * MetersPerPixel;

        public bool InsideScenario(Vector2 world)
        {
            float extent = Extent;
            return world.x >= 0f && world.y >= 0f && world.x < extent && world.y < extent;
        }

        /// <summary>Exchanges the Main View and the Inset.</summary>
        public void Swap() => SetMapIsMain(!MapIsMain);

        public void SetMapIsMain(bool mapIsMain)
        {
            if (mapIsMain == MapIsMain) return;
            MapIsMain = mapIsMain;
            _panning = false;
            if (_rig != null) _rig.InputEnabled = !MapIsMain;
            ApplyLayout();
            Changed?.Invoke();
        }

        public void SetInsetVisible(bool visible)
        {
            if (visible == InsetVisible) return;
            InsetVisible = visible;
            ApplyLayout();
            Changed?.Invoke();
        }

        /// <summary>The rectangle of the Inset on the screen, in pixels with the origin at the bottom left.</summary>
        public Rect InsetScreenRect
        {
            get
            {
                float side = Mathf.Round(Screen.height * InsetHeightShare);
                float margin = InsetMargin * PixelsPerPanelUnit;
                return new Rect(Screen.width - margin - side, margin, side, side);
            }
        }

        /// <summary>Screen pixels per unit of the UI panel.</summary>
        public float PixelsPerPanelUnit
        {
            get
            {
                float height = _root != null ? _root.resolvedStyle.height : float.NaN;
                return float.IsNaN(height) || height < 1f ? 1f : Screen.height / height;
            }
        }

        /// <summary>The panel position of a screen position (pixels, origin at the bottom left).</summary>
        public Vector2 ScreenToPanel(Vector2 screen)
        {
            float s = PixelsPerPanelUnit;
            return new Vector2(screen.x / s, (Screen.height - screen.y) / s);
        }

        /// <summary>
        /// Finds the terrain point under a screen position in the Main View. Returns false over the Inset and
        /// outside the Scenario.
        /// </summary>
        public bool PickTerrain(Vector2 screen, out Vector3 hit)
        {
            hit = default;
            if (_app == null || _app.Scenario == null) return false;
            if (InsetVisible && InsetScreenRect.Contains(screen)) return false;
            if (MapIsMain)
            {
                Vector2 world = ScreenToWorld(screen);
                if (!InsideScenario(world)) return false;
                hit = new Vector3(world.x, _app.SampleElevation(world.x, world.y), world.y);
                return true;
            }
            return _camera != null && _app.RaycastTerrain(_camera.ScreenPointToRay(screen), out hit);
        }

        /// <summary>The values at a world position (X, Z), from the CPU copies of Elevation and Fuel.</summary>
        public MapReadout ReadoutAt(Vector2 world)
        {
            var readout = new MapReadout { XM = world.x, ZM = world.y };
            if (_app == null || _app.Scenario == null || !InsideScenario(world)) return readout;
            ScenarioFiles s = _app.Scenario;
            int n = s.Grid.FireCells;
            float cell = GridSpec.FireCellSizeM;
            int i = Mathf.Clamp((int)(world.x / cell), 0, n - 1), j = Mathf.Clamp((int)(world.y / cell), 0, n - 1);
            int i0 = Mathf.Max(i - 1, 0), i1 = Mathf.Min(i + 1, n - 1), j0 = Mathf.Max(j - 1, 0), j1 = Mathf.Min(j + 1, n - 1);
            float dx = (s.Elevation[j * n + i1] - s.Elevation[j * n + i0]) / ((i1 - i0) * cell);
            float dz = (s.Elevation[j1 * n + i] - s.Elevation[j0 * n + i]) / ((j1 - j0) * cell);
            readout.Inside = true;
            readout.ElevationM = _app.SampleElevation(world.x, world.y);
            readout.SlopePct = Mathf.Sqrt(dx * dx + dz * dz) * 100f;
            readout.FuelCode = s.Fuel[j * n + i];
            readout.FuelName = FuelCodes.NameOf(readout.FuelCode);
            readout.HasLatLon = s.Data != null && s.Data.TryLatLon(world.x, world.y, out readout.LatitudeDeg, out readout.LongitudeDeg);
            return readout;
        }

        /// <summary>
        /// The text of the pointer readout. A Scenario with a georeference gives the latitude and the longitude
        /// (decision D50). Another Scenario gives the distance east and north of its corner.
        /// </summary>
        public static string ReadoutLine(in MapReadout r) => r.Inside
            ? $"{(r.HasLatLon ? Geo.Format(r.LatitudeDeg, r.LongitudeDeg) : $"East {r.XM:F0} m   North {r.ZM:F0} m")}   elevation {Units.Elevation(r.ElevationM)}   slope {r.SlopePct:F0} %   fuel {r.FuelName}"
            : "";

        // ---- the Map Shader ----

        /// <summary>The spacing of the wind arrows at a zoom: 256 m at the default zoom, and a power of 2 times 256 m at another zoom.</summary>
        public float ArrowSpacingFor(float metersPerPixel)
        {
            float ratio = metersPerPixel / Mathf.Max(WholeMetersPerPixel, 1e-3f);
            // The spacing does not fall under the spacing on the screen at the default zoom.
            return Mathf.Max(GridSpec.WindCellSizeM, ArrowSpacingM * GridSpec.CellScale * Mathf.Pow(2f, Mathf.Ceil(Mathf.Log(ratio, 2f) - 0.01f)));
        }

        /// <summary>Draws the Map View into a texture, with a center (world X, Z) and a zoom (meters per pixel).</summary>
        public void RenderMap(RenderTexture target, Vector2 center, float metersPerPixel)
        {
            if (mapMaterial == null || target == null || _app == null || _app.Scenario == null) return;
            mapMaterial.SetVector(MapViewId, new Vector4(center.x, center.y, metersPerPixel, 0f));
            mapMaterial.SetVector(MapSizeId, new Vector4(target.width, target.height, 0f, 0f));
            mapMaterial.SetVector(MapLayersId, new Vector4(ContoursVisible ? 1f : 0f, WindArrowsVisible ? ArrowSpacingFor(metersPerPixel) : 0f,
                MapOverlay != null ? MapOverlay.Id : 0, MapOverlayOpacity));
            mapMaterial.SetVector(MapBaseId, new Vector4(_app.Overlays.GroundImage != null ? 1f : 0f, 0f, 0f, 0f));
            mapMaterial.SetVector(MapScoreId, new Vector4(ScoreFillOn ? 1f : 0f, (float)ScoreFillCreatedS, (float)ScoreFillTargetS, 0f));
            mapMaterial.SetColor(MapBackgroundId, UiStyle.Night.linear);
            mapMaterial.SetColor(MapFireColorId, UiStyle.Fire.linear);
            mapMaterial.SetColor(MapWindColorId, UiStyle.Wind.linear);
            mapMaterial.SetColor(MapTeamColorId, ScoreFillColor.linear);
            // Layer 9: the Treatment.
            mapMaterial.SetVector(MapTreatmentId, new Vector4(_app.Spread != null && _app.Spread.TreatmentOn ? 1f : 0f, 0f, 0f, 0f));
            mapMaterial.SetColor(MapFirelineColorId, SuppressionUi.FirelineColor.linear);
            mapMaterial.SetColor(MapRetardantColorId, SuppressionUi.RetardantColor.linear);
            mapMaterial.SetColor(MapWaterColorId, SuppressionUi.WaterColor.linear);
            mapMaterial.SetColor(MapAlertColorId, UiStyle.Alert.linear);
            // Layer 8: the Ghost Runs.
            Vector4 ghostOn = Vector4.zero;
            for (int k = 0; k < Snapshots.MaxGhostRuns; k++)
            {
                GhostRun ghost = _snapshots != null && k < _snapshots.Ghosts.Count ? _snapshots.Ghosts[k] : null;
                bool on = GhostVisible && ghost != null && ghost.Visible && ghost.Arrival != null;
                mapMaterial.SetTexture(GhostIds[k], on ? (Texture)ghost.Arrival : Texture2D.blackTexture);
                ghostOn[k] = on ? 1f : 0f;
            }
            mapMaterial.SetVector(MapGhostOnId, ghostOn);
            FireRecord record = _app != null ? _app.FireRecord : null;
            bool recordOn = RecordVisible && record != null && record.Texture != null;
            mapMaterial.SetTexture(MapRecordId, recordOn ? (Texture)record.Texture : Texture2D.blackTexture);
            mapMaterial.SetFloat(MapRecordOnId, recordOn ? 1f : 0f);
            mapMaterial.SetColor(MapGhostColorId, UiStyle.DimText.linear);

            RenderTexture before = RenderTexture.active;
            Graphics.SetRenderTarget(target);
            mapMaterial.SetPass(0);
            Graphics.DrawProceduralNow(MeshTopology.Triangles, 3);
            RenderTexture.active = before;
        }

        static void Ensure(ref RenderTexture texture, int width, int height, string label)
        {
            width = Mathf.Max(width, 16);
            height = Mathf.Max(height, 16);
            if (texture != null && texture.width == width && texture.height == height) return;
            Release(ref texture);
            texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = label, filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            texture.Create();
        }

        // ---- UI ----

        void BuildUi()
        {
            if (_document == null) return;
            _root = _document.rootVisualElement;

            _mainLayer = UiStyle.Box("fc-map-main");
            _mainLayer.name = "map-main";
            _mainLayer.pickingMode = PickingMode.Ignore;
            for (int k = 0; k < _mainParts.Length; k++)
            {
                _mainParts[k] = new Image { scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
                _mainParts[k].style.position = Position.Absolute;
                _mainLayer.Add(_mainParts[k]);
            }
            _mainCanvas = new MapCanvas(this, false) { name = "map-canvas" };
            _mainLayer.Add(_mainCanvas);
            _root.Insert(0, _mainLayer);

            // Layer 12: the map furniture.
            _furniture = UiStyle.Box("fc-card", "fc-map-furniture");
            _furniture.name = "map-furniture";
            _furniture.pickingMode = PickingMode.Ignore;
            var scaleRow = UiStyle.Row();
            _scaleBar = UiStyle.Box("fc-scale-bar");
            scaleRow.Add(_scaleBar);
            _scaleLabel = UiStyle.Text_("", "fc-mono", "fc-small");
            _scaleLabel.style.marginLeft = 8;
            scaleRow.Add(_scaleLabel);
            _furniture.Add(scaleRow);
            _readoutLabel = UiStyle.Text_("", "fc-mono", "fc-small");
            _readoutLabel.name = "map-readout";
            _readoutLabel.style.marginTop = 6;
            _furniture.Add(_readoutLabel);
            foreach (VisualElement child in _furniture.Query<VisualElement>().Build()) child.pickingMode = PickingMode.Ignore;
            _root.Insert(1, _furniture);

            _inset = UiStyle.Box("fc-inset");
            _inset.name = "map-inset";
            _insetImage = new Image { scaleMode = ScaleMode.StretchToFill, pickingMode = PickingMode.Ignore };
            _insetImage.AddToClassList("fc-inset-fill");
            _inset.Add(_insetImage);
            _insetCanvas = new MapCanvas(this, true) { name = "inset-canvas" };
            _inset.Add(_insetCanvas);
            _insetCaption = UiStyle.Text_("MAP", "fc-caps", "fc-inset-caption");
            _insetCaption.pickingMode = PickingMode.Ignore;
            _inset.Add(_insetCaption);
            // A click on the Inset exchanges the Main View and the Inset.
            _inset.AddManipulator(new Clickable(Swap));
            _root.Insert(2, _inset);

            _root.RegisterCallback<GeometryChangedEvent>(e => ApplyLayout());
            ApplyLayout();
        }

        // Places the Inset and the parts of the Map View around it, and sets the rectangle of the 3D camera.
        void ApplyLayout()
        {
            if (_root == null) return;
            float width = _root.resolvedStyle.width, height = _root.resolvedStyle.height;
            if (float.IsNaN(width) || float.IsNaN(height) || height < 1f) return;
            float s = PixelsPerPanelUnit;
            Rect insetPx = InsetScreenRect;
            float side = insetPx.width / s;
            float left = width - InsetMargin - side, top = height - InsetMargin - side;
            float right = left + side, bottom = top + side;

            _inset.style.display = InsetVisible ? DisplayStyle.Flex : DisplayStyle.None;
            _inset.style.left = left;
            _inset.style.top = top;
            _inset.style.width = side;
            _inset.style.height = side;
            _insetImage.style.display = MapIsMain ? DisplayStyle.None : DisplayStyle.Flex;
            _insetCanvas.style.display = MapIsMain ? DisplayStyle.None : DisplayStyle.Flex;
            _insetCaption.text = MapIsMain ? "3D VIEW" : "MAP";
            _mainLayer.style.display = MapIsMain ? DisplayStyle.Flex : DisplayStyle.None;

            // With the Inset on show, the Map View has a hole where the 3D camera draws.
            bool hole = MapIsMain && InsetVisible;
            Place(_mainParts[0], 0f, 0f, hole ? left : width, height, width, height);
            _mainParts[1].style.display = _mainParts[2].style.display = _mainParts[3].style.display = hole ? DisplayStyle.Flex : DisplayStyle.None;
            if (hole)
            {
                Place(_mainParts[1], right, 0f, width, height, width, height);
                Place(_mainParts[2], left, 0f, right, top, width, height);
                Place(_mainParts[3], left, bottom, right, height, width, height);
            }

            if (_camera != null)
            {
                if (!MapIsMain) _camera.rect = new Rect(0f, 0f, 1f, 1f);
                else
                {
                    // With the Inset hidden, the 3D camera draws a small square under the Map View.
                    Rect r = InsetVisible ? insetPx : new Rect(Screen.width - 64f, 0f, 64f, 64f);
                    _camera.rect = new Rect(r.x / Screen.width, r.y / Screen.height, r.width / Screen.width, r.height / Screen.height);
                }
            }
        }

        static void Place(Image part, float x0, float y0, float x1, float y1, float width, float height)
        {
            part.style.left = x0;
            part.style.top = y0;
            part.style.width = Mathf.Max(x1 - x0, 0f);
            part.style.height = Mathf.Max(y1 - y0, 0f);
            part.uv = new Rect(x0 / width, 1f - y1 / height, (x1 - x0) / width, (y1 - y0) / height);
        }

        // ---- input ----

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.tabKey.wasPressedThisFrame) Swap();
            if (!MapIsMain || _app == null || _app.Scenario == null) return;
            var mouse = Mouse.current;
            if (mouse == null) return;

            Vector2 pointer = mouse.position.ReadValue();
            bool blocked = _app.PointerBlocked != null && _app.PointerBlocked(pointer);

            float rawScroll = mouse.scroll.ReadValue().y;
            if (!blocked && rawScroll != 0f)
            {
                // The zoom keeps the world point under the pointer in place.
                float notches = Mathf.Sign(rawScroll) * Mathf.Clamp(Mathf.Abs(rawScroll) / 120f, 1f, 3f);
                Vector2 before = ScreenToWorld(pointer);
                SetView(Center, MetersPerPixel * Mathf.Exp(-notches * 0.2f));
                SetView(Center + before - ScreenToWorld(pointer), MetersPerPixel);
            }

            if (mouse.rightButton.wasPressedThisFrame && !blocked) _panning = true;
            if (!mouse.rightButton.isPressed) _panning = false;
            if (_panning) SetView(Center - mouse.delta.ReadValue() * MetersPerPixel, MetersPerPixel);

            // A double click with no active tool moves the look-at point of the 3D camera.
            if (mouse.leftButton.wasPressedThisFrame && !blocked)
            {
                bool toolActive = _app.IgniteToolOn || (_tools != null && _tools.ActiveTool != AnnotationTool.None);
                bool second = Time.unscaledTime - _lastClickTime < 0.35f && Vector2.Distance(pointer, _lastClickPosition) < 8f;
                if (second && !toolActive && PickTerrain(pointer, out Vector3 hit) && _rig != null) _rig.SetLookAt(hit.x, hit.z);
                _lastClickTime = second ? -10f : Time.unscaledTime;
                _lastClickPosition = pointer;
            }

            Readout = blocked ? default : ReadoutAt(ScreenToWorld(pointer));
        }

        void LateUpdate()
        {
            if (_root == null || _app == null || _app.Scenario == null || mapMaterial == null) return;
            ApplyLayout();
            float extent = Extent;
            if (MapIsMain)
            {
                Ensure(ref _mainTexture, Screen.width, Screen.height, "Map View");
                // A change of the screen size changes the zoom range.
                SetView(Center, MetersPerPixel);
                RenderMap(_mainTexture, Center, MetersPerPixel);
                foreach (Image part in _mainParts) part.image = _mainTexture;
                _mainCanvas.Refresh();
            }
            else if (InsetVisible)
            {
                int side = Mathf.RoundToInt(InsetScreenRect.width);
                Ensure(ref _insetTexture, side, side, "Map View (Inset)");
                // In the Inset, the Map View shows the whole Scenario.
                RenderMap(_insetTexture, new Vector2(extent * 0.5f, extent * 0.5f), extent / side);
                _insetImage.image = _insetTexture;
                _insetCanvas.Refresh();
            }
            RefreshFurniture();
        }

        void RefreshFurniture()
        {
            bool show = MapIsMain && FurnitureVisible;
            _furniture.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show) return;
            // The scale bar is a round length in the Unit System, at most 220 panel units long.
            float metersPerUnit = MetersPerPixel * PixelsPerPanelUnit;
            double meters = Units.RoundLength(220.0 * metersPerUnit, out string text);
            _scaleBar.style.width = (float)(meters / metersPerUnit);
            _scaleLabel.text = text;
            MapReadout readout = Readout;
            _readoutLabel.text = readout.Inside ? ReadoutLine(readout) : "Move the pointer over the map.";
        }

        // ---- helpers of the canvas ----

        internal AnnotationTools Tools => _tools;
        Suppression _suppression;
        internal Suppression SuppressionRef => _suppression != null ? _suppression : _suppression = FindFirstObjectByType<Suppression>();
        internal FireCAApp App => _app;
        internal float ExtentM => Extent;

        /// <summary>The position in the main canvas (panel units) of a world position (X, Z).</summary>
        internal Vector2 WorldToMainPanel(Vector2 world) => ScreenToPanel(WorldToScreen(world));

        /// <summary>The position in the Inset (panel units from its top left corner) of a world position (X, Z).</summary>
        internal Vector2 WorldToInsetPanel(Vector2 world)
        {
            float extent = Mathf.Max(Extent, 1f);
            float side = InsetScreenRect.width / PixelsPerPanelUnit;
            return new Vector2(world.x / extent * side, (1f - world.y / extent) * side);
        }
    }
}
