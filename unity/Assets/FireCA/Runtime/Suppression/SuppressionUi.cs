using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace FireCA
{
    public enum OrderTool { None, Place, Move, Fireline, BurnOut, Drop, FuelBreak }

    /// <summary>
    /// The Order tools, the Resource Panel, the plan Score Card, and the display of the Resources
    /// (docs/07-suppression-spotting.md, "Orders and the Resource Panel"). The user gives Orders on the Map View as
    /// the Main View.
    /// </summary>
    public sealed class SuppressionUi
    {
        public static readonly Color FirelineColor = UiStyle.Hex(0xA0703C);
        public static readonly Color RetardantColor = UiStyle.Hex(0xD8453A);
        public static readonly Color WaterColor = UiStyle.Hex(0x3F8FD8);
        /// <summary>The red of the symbol "Hot Spot - Spot Fire" of NWCG PMS 936 (decision D52).</summary>
        public static readonly Color SpotFireColor = UiStyle.Hex(0xFF2A1F);

        readonly Suppression _suppression;
        readonly FireCAApp _app;
        readonly MapView _view;
        readonly AnnotationTools _tools;
        readonly Probes _probes;
        Camera _camera;
        VisualElement _root, _panel, _rows, _options, _scoreCard, _scoreRows, _pinLayer;
        Label _panelNote, _scoreTitle;
        UiButton _scoreButton;
        readonly List<VisualElement> _mainPins = new List<VisualElement>(), _insetPins = new List<VisualElement>();
        readonly Dictionary<int, Label> _stateLabels = new Dictionary<int, Label>();
        readonly Dictionary<int, Label> _orderLabels = new Dictionary<int, Label>();
        readonly List<LineRenderer> _streaks = new List<LineRenderer>();
        Material _retardantMaterial, _waterMaterial;
        float _sinceRefresh;
        float _lastClickTime = -10f;
        Vector2 _lastClickPosition;
        bool _armed, _structureDirty = true;

        public OrderTool Tool { get; private set; }
        /// <summary>The Resource that takes the next Order.</summary>
        public Resource Selected { get; private set; }
        /// <summary>The points of the Order that the user draws now, as world positions (X, Z).</summary>
        public List<Vector2> Draft { get; } = new List<Vector2>();
        public Vector2 PointerWorld { get; private set; }
        /// <summary>The coverage level of the next Drop.</summary>
        public int CoverageLevel { get; set; } = 4;
        public string HelpText { get; private set; } = "";
        /// <summary>True while the Resource Panel is on show. The panel is on show in Lesson Mode only (decision D41).</summary>
        public bool PanelVisible => _panel != null && _panel.style.display != DisplayStyle.None;
        public bool ScoreCardOpen => _scoreCard != null && _scoreCard.style.display == DisplayStyle.Flex;
        /// <summary>The values of the last plan Score Card.</summary>
        public PlanScore LastScore { get; private set; }
        public bool HasScore { get; private set; }
        /// <summary>The estimate of the line that the user draws now.</summary>
        public OrderEstimate DraftEstimate { get; private set; }

        public SuppressionUi(Suppression suppression, FireCAApp app)
        {
            _suppression = suppression;
            _app = app;
            _view = UnityEngine.Object.FindFirstObjectByType<MapView>();
            _tools = UnityEngine.Object.FindFirstObjectByType<AnnotationTools>();
            _probes = UnityEngine.Object.FindFirstObjectByType<Probes>();
            var rig = UnityEngine.Object.FindFirstObjectByType<CameraRig>();
            _camera = rig != null ? rig.GetComponent<Camera>() : Camera.main;
            suppression.Changed += () => _structureDirty = true;
            if (_view != null) _view.Changed += () => { if (!_view.MapIsMain) SetTool(OrderTool.None); };
            Build();
        }

        public void OnScenarioChanged()
        {
            Selected = null;
            Draft.Clear();
            Tool = OrderTool.None;
            HasScore = false;
            _armed = false;
            CloseScoreCard();
            _structureDirty = true;
        }

        public void OnRestored()
        {
            // The Resources of a restore are new objects.
            int index = Selected != null ? Selected.Index : -1;
            Selected = index >= 0 && index < _suppression.Resources.Count ? _suppression.Resources[index] : null;
            Draft.Clear();
            _structureDirty = true;
        }

        // ---- tools ----

        public void SetTool(OrderTool tool)
        {
            if (tool != OrderTool.None && (_view == null || !_view.MapIsMain)) tool = OrderTool.None;
            if (tool == Tool) return;
            Tool = tool;
            Draft.Clear();
            if (tool != OrderTool.None)
            {
                if (_tools != null) _tools.SetTool(AnnotationTool.None);
                if (_probes != null) _probes.SetToolOn(false);
                if (_app != null) _app.IgniteToolOn = false;
            }
            if (_options != null) _options.style.display = tool == OrderTool.Drop ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public void Select(Resource r)
        {
            Selected = r;
            Draft.Clear();
            _structureDirty = true;
        }

        static OrderKind KindOf(OrderTool tool) =>
            tool == OrderTool.Move ? OrderKind.Move : tool == OrderTool.Fireline ? OrderKind.BuildFireline : tool == OrderTool.BurnOut ? OrderKind.BurnOut : OrderKind.Drop;

        /// <summary>Gives the Order of the draft to the selected Resource.</summary>
        public Order CommitDraft()
        {
            if (Tool == OrderTool.FuelBreak)
            {
                if (Draft.Count >= 2)
                {
                    double length = _suppression.BuildFuelBreak(new List<Vector2>(Draft));
                    if (length > 0.0)
                        Say($"Fuel break of {Units.Distance(length)} is in place at {Annotation.ClockTime(_app.Clock, _app.Clock.Seconds)}. Reset or \"Clear Treatment\" removes it.");
                }
                Draft.Clear();
                return null;
            }
            if (Selected == null || Draft.Count < 2 || Tool == OrderTool.None || Tool == OrderTool.Place) { Draft.Clear(); return null; }
            OrderEstimate estimate = Tool == OrderTool.Drop ? default : _suppression.Estimate(Selected, KindOf(Tool), Draft);
            Order order = _suppression.AddOrder(Selected, KindOf(Tool), new List<Vector2>(Draft), Tool == OrderTool.Drop ? CoverageLevel : 0);
            // The app says what happens to the Order (decision D53).
            if (order == null) Say($"{Selected.Name} did not take the Order.");
            else if (Tool == OrderTool.Drop)
                Say($"{Selected.Name} has the Drop. The state \"Inbound\" in the Resource Panel shows the flight. The color on the map appears when the Drop lands.");
            else if (!estimate.Possible)
                Say($"{Selected.Name} has the Order and cannot finish it. {_suppression.ImpossibleReason(Selected)} Cancel the Order in the Resource Panel.");
            else
                Say($"{Selected.Name} has the Order: {ToolName(Tool)} of {Units.Distance(estimate.SurfaceM)}, complete at {Annotation.ClockTime(_app.Clock, estimate.CompleteS)}. The line appears on the map as the work goes on.");
            Draft.Clear();
            return order;
        }

        static string Duration(double seconds)
        {
            int minutes = (int)Math.Round(seconds / 60.0);
            return minutes >= 60 ? $"{minutes / 60} h {minutes % 60:00} min" : $"{minutes} min";
        }

        /// <summary>The time for which a message about an Order stays in the help text, s.</summary>
        public const float MessageSeconds = 12f;
        /// <summary>The last message about an Order or a fuel break, or "".</summary>
        public string Message { get; private set; } = "";
        float _messageUntil;

        // The horizontal length of the draft line to the pointer, m.
        double DraftLength()
        {
            double length = 0.0;
            for (int k = 0; k + 1 < Draft.Count; k++) length += Vector2.Distance(Draft[k], Draft[k + 1]);
            if (Draft.Count > 0) length += Vector2.Distance(Draft[Draft.Count - 1], PointerWorld);
            return length;
        }

        void Say(string message)
        {
            Message = message;
            _messageUntil = Time.unscaledTime + MessageSeconds;
        }

        void RefreshHelp()
        {
            string text = "";
            if (Message.Length > 0 && Time.unscaledTime > _messageUntil) Message = "";
            if (Message.Length > 0 && Draft.Count == 0) text = Message;
            else if (Tool == OrderTool.FuelBreak)
                text = Draft.Count == 0
                    ? "Fuel break: click each point of the line. A double click ends the line. The break is in place at once, with no Resource. Esc stops the tool."
                    : $"Fuel break of {Units.Distance(DraftLength())}. A double click ends the line. Esc stops the tool.";
            else if (Tool != OrderTool.None)
            {
                if (!_app.LessonMode) text = "The Resources work in Lesson Mode only.";
                else if (Selected == null) text = "Select a Resource in the Resource Panel first.";
                else if (Tool == OrderTool.Place)
                    text = Selected.IsAircraft ? "An aircraft has no place on the ground."
                        : Selected.Placed ? $"{Selected.Name} is placed. It moves only by travel." : $"Place: click the map to place {Selected.Name}.";
                else if (!Suppression.CanDo(Selected.Type, KindOf(Tool))) text = $"{Selected.Name} cannot do this Order.";
                else if (Selected.IsGround && !Selected.Placed) text = $"Place {Selected.Name} on the map first.";
                else if (Tool == OrderTool.Drop)
                {
                    Vector2 size = _suppression.SwathSize(Selected.Type, CoverageLevel);
                    int fuel = _view != null ? _view.ReadoutAt(Draft.Count > 0 ? Draft[0] : PointerWorld).FuelCode : 0;
                    int needed = SuppressionTables.RequiredCoverage(fuel);
                    text = $"Drop at coverage level {CoverageLevel}: a swath of {Units.Distance(size.x)} by {Units.Distance(size.y)}. " +
                        (needed > 0 ? $"The fuel here needs level {needed}. " : "") + "Click the start point, then a point in the direction." +
                        (Selected.Type == ResourceType.Helicopter ? " Water dries: half of it is gone after about 20 minutes." : "");
                }
                else if (Draft.Count == 0) text = $"{ToolName(Tool)}: click each point of the line for {Selected.Name}. A double click ends the line.";
                else
                {
                    // The tool shows the times from the tables. It shows no value from the future of the simulation.
                    var points = new List<Vector2>(Draft) { PointerWorld };
                    OrderEstimate e = _suppression.Estimate(Selected, KindOf(Tool), points);
                    DraftEstimate = e;
                    // The instruction stays on show during the drawing (decision D47).
                    const string end = " A double click ends the line. Esc stops the tool.";
                    text = !e.Possible
                        ? $"{ToolName(Tool)}: {Selected.Name} cannot finish this line. {_suppression.ImpossibleReason(Selected)}" + end
                        : $"{ToolName(Tool)} of {Units.Distance(e.SurfaceM)}: travel {Duration(e.QueueS + e.TravelS)}, work {Duration(e.WorkS)}, " +
                          $"complete at {Annotation.ClockTime(_app.Clock, e.CompleteS)}." + end;
                }
            }
            HelpText = text;
        }

        static string ToolName(OrderTool tool) =>
            tool == OrderTool.Fireline ? "Build Fireline" : tool == OrderTool.BurnOut ? "Burn out" : tool.ToString();

        // ---- frame ----

        public void Update()
        {
            if (_app == null || _app.Scenario == null || _view == null) return;
            UpdatePlanEnd();
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.enterKey.wasPressedThisFrame && Tool != OrderTool.None) CommitDraft();
            RefreshHelp();

            var mouse = Mouse.current;
            if (!_view.MapIsMain || mouse == null) return;
            Vector2 pointer = mouse.position.ReadValue();
            bool blocked = (_app.PointerBlocked != null && _app.PointerBlocked(pointer)) || (_view.InsetVisible && _view.InsetScreenRect.Contains(pointer));
            float extent = _app.Scenario.Grid.ExtentM;
            Vector2 world = _view.ScreenToWorld(pointer);
            PointerWorld = new Vector2(Mathf.Clamp(world.x, 0f, extent - 0.01f), Mathf.Clamp(world.y, 0f, extent - 0.01f));
            if (!mouse.leftButton.wasPressedThisFrame || blocked) return;

            bool doubleClick = Time.unscaledTime - _lastClickTime < 0.35f && Vector2.Distance(pointer, _lastClickPosition) < 8f;
            _lastClickTime = doubleClick ? -10f : Time.unscaledTime;
            _lastClickPosition = pointer;

            // A click on the icon of a Resource selects the Resource.
            if (Tool == OrderTool.None || Draft.Count == 0)
            {
                foreach (Resource r in _suppression.Resources)
                {
                    if (!r.IsGround || !r.Placed || Vector2.Distance(_view.WorldToScreen(r.Position), pointer) > 14f) continue;
                    Select(r);
                    return;
                }
            }
            if (Tool == OrderTool.FuelBreak)
            {
                if (doubleClick && Draft.Count >= 2) CommitDraft();
                else if (!doubleClick) { Message = ""; Draft.Add(PointerWorld); }
                return;
            }
            if (Tool == OrderTool.None || Selected == null) return;
            if (Tool == OrderTool.Place)
            {
                _suppression.Place(Selected, PointerWorld);
                return;
            }
            if (!Suppression.CanDo(Selected.Type, KindOf(Tool)) || !Selected.Placed) return;
            if (Tool == OrderTool.Drop)
            {
                Draft.Add(PointerWorld);
                if (Draft.Count == 2) CommitDraft();
                return;
            }
            if (doubleClick && Draft.Count >= 2) CommitDraft();
            else if (!doubleClick) Draft.Add(PointerWorld);
        }

        // When the Sim Clock reaches the end time of the Baseline Run, the Sim Clock pauses and the Score Card opens.
        void UpdatePlanEnd()
        {
            Snapshots snapshots = _suppression.SnapshotsRef;
            GhostRun baseline = snapshots != null ? snapshots.Baseline : null;
            if (baseline == null || !_app.LessonMode || snapshots.BaselineRunning || _app.Scheduler == null) { _armed = false; return; }
            double end = baseline.EndClockS;
            if (_app.Clock.Seconds < end - 1.0e-6)
            {
                _app.Scheduler.StopAtSeconds = Math.Min(_app.Scheduler.StopAtSeconds, end);
                _armed = true;
            }
            else if (_armed && Math.Abs(_app.Clock.Seconds - end) < 1.0e-6)
            {
                _armed = false;
                OpenScoreCard();
            }
        }

        public void LateUpdate()
        {
            if (_root == null || _app == null || _app.Scenario == null) return;
            // The Resources work in Lesson Mode only, so the Resource Panel closes with Lesson Mode off.
            DisplayStyle display = _app.LessonMode ? DisplayStyle.Flex : DisplayStyle.None;
            if (_panel.style.display != display) _panel.style.display = display;
            _sinceRefresh += Time.unscaledDeltaTime;
            if (_structureDirty) RebuildRows();
            else if (_sinceRefresh >= 0.25f) RefreshRows();
            PlacePanel();
            PlacePins();
            UpdateStreaks();
        }

        // ---- UI ----

        void Build()
        {
            var document = UnityEngine.Object.FindFirstObjectByType<UIDocument>();
            if (document == null) return;
            _root = document.rootVisualElement;

            _pinLayer = UiStyle.Box("fc-map-canvas");
            _pinLayer.name = "resource-pins";
            _pinLayer.pickingMode = PickingMode.Ignore;
            _root.Add(_pinLayer);

            // The Resource Panel, at the right edge of the screen, under the Stats HUD.
            _panel = UiStyle.Box("fc-card", "fc-resource-panel");
            _panel.name = "resource-panel";
            UiSlide.Attach(_panel, true);
            var head = UiStyle.Row("fc-between", "fc-probe-head");
            head.Add(UiStyle.Text_("RESOURCES", "fc-caps"));
            _scoreButton = new UiButton("Score Card", () => { if (HasScore) OpenScoreCard(false); }) { name = "plan-score-open" };
            _scoreButton.AddToClassList("fc-button--small");
            head.Add(_scoreButton);
            _panel.Add(head);
            _rows = UiStyle.Box("fc-resource-rows");
            _panel.Add(_rows);
            var foot = UiStyle.Box("fc-resource-foot");
            _panelNote = UiStyle.Text_("", "fc-help");
            foot.Add(_panelNote);
            var clear = new UiButton("Clear Treatment", () => _suppression.ClearTreatment()) { name = "clear-treatment" };
            clear.AddToClassList("fc-button--small");
            foot.Add(UiButton.RowOf(clear));
            _panel.Add(foot);
            _root.Add(_panel);

            // The coverage level of a Drop.
            _options = UiStyle.Box("fc-card", "fc-tool-options");
            _options.name = "order-options";
            _options.Add(UiStyle.Caption("Drop"));
            var levels = new List<string>();
            foreach (int level in SuppressionTables.CoverageLevels) levels.Add($"Coverage level {level}");
            _options.Add(new UiSelect(levels, Array.IndexOf(SuppressionTables.CoverageLevels, CoverageLevel),
                index => CoverageLevel = SuppressionTables.CoverageLevels[index]) { name = "drop-coverage" });
            _options.Add(UiStyle.Text_("The level is the gallons of retardant per 100 square feet. A higher level gives a shorter swath.", "fc-help"));
            _options.style.display = DisplayStyle.None;
            _root.Add(_options);

            // The plan Score Card.
            _scoreCard = UiStyle.Box("fc-card", "fc-score-card");
            _scoreCard.name = "plan-score-card";
            var scoreHead = UiStyle.Box("fc-panel-head");
            _scoreTitle = UiStyle.Text_("Plan Score Card", "fc-bold", "fc-panel-title");
            scoreHead.Add(_scoreTitle);
            var close = UiStyle.Box("fc-close");
            close.Add(new UiIcon(UiIcon.Close, 20f, UiStyle.DimText));
            close.AddManipulator(new Clickable(CloseScoreCard));
            scoreHead.Add(close);
            _scoreCard.Add(scoreHead);
            _scoreRows = UiStyle.Box("fc-score-rows");
            _scoreRows.style.paddingBottom = 16;
            _scoreCard.Add(_scoreRows);
            _scoreCard.style.display = DisplayStyle.None;
            _root.Add(_scoreCard);
        }

        void RebuildRows()
        {
            _structureDirty = false;
            _sinceRefresh = 0f;
            _rows.Clear();
            _stateLabels.Clear();
            _orderLabels.Clear();
            foreach (Resource item in _suppression.Resources)
            {
                Resource r = item;
                var row = UiStyle.Box("fc-resource-row");
                row.name = "resource-row";
                row.EnableInClassList("fc-resource-row--on", r == Selected);
                var line = UiStyle.Row("fc-between");
                var left = UiStyle.Row();
                var chip = UiStyle.Box("fc-resource-chip");
                var code = UiStyle.Text_(r.Code, "fc-bold");
                code.pickingMode = PickingMode.Ignore;
                chip.Add(code);
                left.Add(chip);
                left.Add(UiStyle.Text_(r.Name));
                line.Add(left);
                var state = UiStyle.Text_("", "fc-mono", "fc-small");
                _stateLabels[r.Index] = state;
                line.Add(state);
                row.Add(line);
                foreach (Order item2 in r.Queue)
                {
                    Order o = item2;
                    var orderLine = UiStyle.Row("fc-between", "fc-resource-order");
                    var text = UiStyle.Text_("", "fc-small", "fc-dim");
                    _orderLabels[o.Id] = text;
                    orderLine.Add(text);
                    var cancel = UiStyle.Box("fc-order-cancel");
                    cancel.name = "order-cancel";
                    cancel.Add(new UiIcon(UiIcon.Close, 14f, UiStyle.DimText));
                    cancel.AddManipulator(new Clickable(() => _suppression.Cancel(r, o.Id)));
                    orderLine.Add(cancel);
                    row.Add(orderLine);
                }
                row.AddManipulator(new Clickable(() => Select(r)));
                foreach (VisualElement child in row.Query<Label>().Build()) child.pickingMode = PickingMode.Ignore;
                _rows.Add(row);
            }
            RefreshRows();
        }

        public static string OrderName(OrderKind kind) =>
            kind == OrderKind.BuildFireline ? "Build Fireline" : kind == OrderKind.BurnOut ? "Burn out" : kind.ToString();

        void RefreshRows()
        {
            _sinceRefresh = 0f;
            foreach (Resource r in _suppression.Resources)
            {
                if (_stateLabels.TryGetValue(r.Index, out Label state))
                {
                    string text = Resource.StateName(r.State) + (r.Note.Length > 0 ? $" ({r.Note})" : "");
                    if (state.text != text) state.text = text;
                    state.style.color = r.State == ResourceState.Overrun || r.State == ResourceState.TooSteep || r.State == ResourceState.StoppedFireClose
                        ? UiStyle.Alert : r.State == ResourceState.Idle || r.State == ResourceState.NotPlaced ? UiStyle.DimText : UiStyle.Wind;
                }
                foreach (Order o in r.Queue)
                {
                    if (!_orderLabels.TryGetValue(o.Id, out Label label)) continue;
                    string text;
                    if (o.Kind == OrderKind.Drop)
                        text = double.IsNaN(o.LandS) ? $"Drop at level {o.CoverageLevel}" : $"Drop at level {o.CoverageLevel}, lands at {Annotation.ClockTime(_app.Clock, o.LandS)}";
                    else
                        // The progress of a line: finished length over total length.
                        text = $"{OrderName(o.Kind)}: {Units.Distance(o.DoneM)} of {Units.Distance(o.TotalM)}";
                    if (label.text != text) label.text = text;
                }
            }
            string note = !_app.LessonMode ? "The Resources work in Lesson Mode only."
                : _suppression.Off ? "The Resources are off during the Baseline Run." : "";
            if (_panelNote.text != note) _panelNote.text = note;
            _scoreButton.SetEnabled(HasScore);
        }

        // The Resource Panel sits under the Stats HUD.
        void PlacePanel()
        {
            VisualElement hud = _root.Q("stats-hud");
            float top = hud != null && !float.IsNaN(hud.worldBound.yMax) ? Mathf.Round(hud.worldBound.yMax + 8f) : 400f;
            if (_panel.style.top.value.value != top) _panel.style.top = top;
            float left = _probes != null && _probes.PanelVisible ? 372f : 16f;
            if (_options.style.left.value.value != left) _options.style.left = left;
        }

        VisualElement MakePin(Resource r)
        {
            var pin = UiStyle.Box("fc-resource-pin");
            pin.pickingMode = PickingMode.Ignore;
            var code = UiStyle.Text_(r.Code, "fc-bold");
            code.pickingMode = PickingMode.Ignore;
            pin.Add(code);
            _pinLayer.Add(pin);
            return pin;
        }

        // Each ground Resource is an icon on the Map View and a marker with a label in the 3D view.
        void PlacePins()
        {
            if (_view == null) return;
            IReadOnlyList<Resource> resources = _suppression.Resources;
            while (_mainPins.Count < resources.Count) { _mainPins.Add(MakePin(resources[_mainPins.Count])); _insetPins.Add(MakePin(resources[_insetPins.Count])); }
            Rect inset = _view.InsetScreenRect;
            float extent = _app.Scenario.Grid.ExtentM;
            for (int k = 0; k < _mainPins.Count; k++)
            {
                Resource r = k < resources.Count ? resources[k] : null;
                bool onGround = r != null && r.IsGround && r.Placed;
                bool showMain = false, showInset = false;
                Vector2 main = default, small = default;
                if (onGround)
                {
                    var ground = new Vector3((float)r.X, _app.SampleElevation((float)r.X, (float)r.Z) + 3f, (float)r.Z);
                    if (_view.MapIsMain)
                    {
                        main = _view.WorldToScreen(r.Position);
                        showMain = main.x >= 0f && main.y >= 0f && main.x <= Screen.width && main.y <= Screen.height;
                        if (_view.InsetVisible && _camera != null)
                        {
                            Vector3 s = _camera.WorldToScreenPoint(ground);
                            small = new Vector2(s.x, s.y);
                            showInset = s.z > 0f && _camera.pixelRect.Contains(small);
                        }
                    }
                    else
                    {
                        if (_camera != null)
                        {
                            Vector3 s = _camera.WorldToScreenPoint(ground);
                            main = new Vector2(s.x, s.y);
                            showMain = s.z > 0f && _camera.pixelRect.Contains(main);
                        }
                        if (_view.InsetVisible)
                        {
                            small = new Vector2(inset.x + (float)r.X / extent * inset.width, inset.y + (float)r.Z / extent * inset.height);
                            showInset = true;
                        }
                    }
                    if (showMain && _view.InsetVisible && inset.Contains(main)) showMain = false;
                }
                Show(_mainPins[k], showMain, main, r);
                Show(_insetPins[k], showInset, small, r);
            }
        }

        void Show(VisualElement pin, bool show, Vector2 screen, Resource r)
        {
            DisplayStyle display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (pin.style.display != display) pin.style.display = display;
            if (!show) return;
            Vector2 at = _view.ScreenToPanel(screen);
            float left = Mathf.Round(at.x - 13f), top = Mathf.Round(at.y - 10f);
            if (pin.style.left.value.value != left) pin.style.left = left;
            if (pin.style.top.value.value != top) pin.style.top = top;
            pin.EnableInClassList("fc-resource-pin--on", r == Selected);
            pin.EnableInClassList("fc-resource-pin--alert", r.State == ResourceState.Overrun || r.State == ResourceState.StoppedFireClose);
        }

        /// <summary>Draws the Orders on the Map View: each Order is a dashed line, and the swath of a Drop is a frame.</summary>
        public void DrawOnMap(Painter2D painter, Func<Vector2, Vector2> toPanel, bool inset)
        {
            // A ring at each new Spot Fire, for 5 minutes of the Sim Clock.
            Firebrands brands = _suppression.Firebrands;
            if (brands != null && _app.FirebrandsEnabled)
            {
                double now = _app.Clock.Seconds;
                // The symbol "Hot Spot - Spot Fire" of NWCG PMS 936: a red ring with a red dot at its center.
                painter.strokeColor = SpotFireColor;
                painter.fillColor = SpotFireColor;
                painter.lineWidth = 2f;
                foreach (Vector3 spot in brands.SpotFires)
                {
                    double age = now - spot.z;
                    if (age < 0.0 || age > Firebrands.RingSeconds) continue;
                    Vector2 at = toPanel(new Vector2(spot.x, spot.y));
                    painter.BeginPath();
                    painter.Arc(at, inset ? 5f : 9f, 0f, 360f);
                    painter.Stroke();
                    painter.BeginPath();
                    painter.Arc(at, inset ? 1.5f : 3f, 0f, 360f);
                    painter.Fill();
                }
            }
            foreach (Resource r in _suppression.Resources)
            {
                Vector2 from = r.Position;
                bool hasFrom = r.IsGround && r.Placed;
                foreach (Order o in r.Queue)
                {
                    if (o.Kind == OrderKind.Drop)
                    {
                        DrawSwath(painter, toPanel, o.Points[0], o.Points[1] - o.Points[0], _suppression.SwathSize(r.Type, o.CoverageLevel),
                            r.Type == ResourceType.Helicopter ? WaterColor : RetardantColor);
                        continue;
                    }
                    Color color = o.Kind == OrderKind.BuildFireline ? FirelineColor : o.Kind == OrderKind.BurnOut ? UiStyle.Fire : UiStyle.Text;
                    // The travel to the first point, then the line from the point that the Resource moves to.
                    if (hasFrom && !o.ReachedStart) Dashed(painter, toPanel(from), toPanel(o.Points[0]), UiStyle.DimText, 1.5f);
                    Vector2 a = o.ReachedStart && hasFrom && r.Queue[0] == o ? from : o.Points[Mathf.Max(o.Next - 1, 0)];
                    for (int k = Mathf.Max(o.Next, 1); k < o.Points.Count; k++)
                    {
                        Dashed(painter, toPanel(a), toPanel(o.Points[k]), color, 2.5f);
                        a = o.Points[k];
                    }
                    from = o.Points[o.Points.Count - 1];
                    hasFrom = true;
                }
            }
            if (inset || Tool == OrderTool.None || Draft.Count == 0 || (Selected == null && Tool != OrderTool.FuelBreak)) return;
            // The Order that the user draws now.
            if (Tool == OrderTool.Drop)
            {
                DrawSwath(painter, toPanel, Draft[0], PointerWorld - Draft[0], _suppression.SwathSize(Selected.Type, CoverageLevel),
                    Selected.Type == ResourceType.Helicopter ? WaterColor : RetardantColor);
                return;
            }
            Color draft = Tool == OrderTool.Fireline || Tool == OrderTool.FuelBreak ? FirelineColor : Tool == OrderTool.BurnOut ? UiStyle.Fire : UiStyle.Text;
            Vector2 last = Draft[0];
            for (int k = 1; k < Draft.Count; k++) { Dashed(painter, toPanel(last), toPanel(Draft[k]), draft, 2.5f); last = Draft[k]; }
            Dashed(painter, toPanel(last), toPanel(PointerWorld), draft, 2.5f);
        }

        // The swath of a Drop at its true length and width.
        static void DrawSwath(Painter2D painter, Func<Vector2, Vector2> toPanel, Vector2 start, Vector2 toward, Vector2 size, Color color)
        {
            Vector2 d = toward.sqrMagnitude > 1e-6f ? toward.normalized : Vector2.right;
            Vector2 side = new Vector2(-d.y, d.x) * (size.y * 0.5f);
            Vector2 end = start + d * size.x;
            painter.strokeColor = color;
            painter.fillColor = new Color(color.r, color.g, color.b, 0.25f);
            painter.lineWidth = 2f;
            painter.BeginPath();
            painter.MoveTo(toPanel(start + side));
            painter.LineTo(toPanel(end + side));
            painter.LineTo(toPanel(end - side));
            painter.LineTo(toPanel(start - side));
            painter.ClosePath();
            painter.Fill();
            painter.Stroke();
        }

        static void Dashed(Painter2D painter, Vector2 a, Vector2 b, Color color, float width)
        {
            float length = Vector2.Distance(a, b);
            if (length < 0.5f) return;
            Vector2 d = (b - a) / length;
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.BeginPath();
            for (float t = 0f; t < length; t += 14f)
            {
                painter.MoveTo(a + d * t);
                painter.LineTo(a + d * Mathf.Min(t + 8f, length));
            }
            painter.Stroke();
        }

        // ---- the Drops in the 3D view ----

        // A Drop is a colored streak that falls on the swath, for 10 seconds of real time.
        void UpdateStreaks()
        {
            IReadOnlyList<DropEffect> effects = _suppression.DropEffects;
            Material source = _tools != null ? _tools.LineMaterial : null;
            if (source == null) return;
            while (_streaks.Count < effects.Count)
            {
                var child = new GameObject("Drop") { hideFlags = HideFlags.DontSave };
                child.transform.SetParent(_suppression.transform, false);
                var line = child.AddComponent<LineRenderer>();
                line.useWorldSpace = true;
                line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _streaks.Add(line);
            }
            if (_retardantMaterial == null)
            {
                _retardantMaterial = new Material(source) { hideFlags = HideFlags.DontSave };
                _retardantMaterial.SetColor("_UnlitColor", RetardantColor);
                _waterMaterial = new Material(source) { hideFlags = HideFlags.DontSave };
                _waterMaterial.SetColor("_UnlitColor", WaterColor);
            }
            for (int k = 0; k < _streaks.Count; k++)
            {
                bool on = k < effects.Count;
                _streaks[k].gameObject.SetActive(on);
                if (!on) continue;
                DropEffect e = effects[k];
                float age = Time.realtimeSinceStartup - e.RealTime;
                // The load falls from 120 m in 3 seconds and stays on the ground.
                float height = Mathf.Lerp(120f, 2f, Mathf.Clamp01(age / 3f));
                int count = Mathf.Clamp(Mathf.CeilToInt(e.LengthM / 8f) + 1, 2, 256);
                var positions = new Vector3[count];
                for (int p = 0; p < count; p++)
                {
                    Vector2 at = e.Start + e.Direction * (e.LengthM * p / (count - 1));
                    positions[p] = new Vector3(at.x, _app.SampleElevation(at.x, at.y) + height, at.y);
                }
                _streaks[k].sharedMaterial = e.Water ? _waterMaterial : _retardantMaterial;
                _streaks[k].positionCount = count;
                _streaks[k].SetPositions(positions);
                _streaks[k].widthMultiplier = e.WidthM;
            }
        }

        // ---- plan Score Card ----

        /// <summary>Computes the plan Score Card at the Sim Clock value and opens it.</summary>
        public void OpenScoreCard(bool compute = true)
        {
            if (compute || !HasScore)
            {
                LastScore = _suppression.ComputeScore();
                HasScore = true;
            }
            // The Map View draws the outline of the Baseline Run while the Score Card is open.
            Snapshots snapshots = _suppression.SnapshotsRef;
            if (snapshots != null && snapshots.Baseline != null && !snapshots.Baseline.Visible) snapshots.SetGhostVisible(snapshots.Baseline, true);
            RefreshScoreCard();
            if (_scoreCard != null) _scoreCard.style.display = DisplayStyle.Flex;
        }

        public void CloseScoreCard()
        {
            if (_scoreCard != null) _scoreCard.style.display = DisplayStyle.None;
        }

        /// <summary>The rows of the plan Score Card: the name of the row and the text of the value.</summary>
        public List<(string name, string value)> ScoreRows(in PlanScore s)
        {
            return new List<(string, string)>
            {
                ("Burned area with the plan", Units.Area(s.BurnedHa)),
                ("Burned area of the Baseline Run", s.HasBaseline ? Units.Area(s.BaselineHa) : "no Baseline Run"),
                ("Area saved", s.HasBaseline ? $"{Units.Area(s.SavedHa)}, {s.SavedPct:F0} %" : "--"),
                ("Fireline built", $"{Units.Distance(s.HandLineM)} hand line, {Units.Distance(s.DozerLineM)} dozer line"),
                ("Fireline breached", Units.Distance(s.BreachedM)),
                ("Drops", $"{s.RetardantDrops} retardant, {s.WaterDrops} water"),
                ("Spot Fires", s.SpotFires.ToString()),
                ("Resources overrun", s.Overrun.ToString()),
            };
        }

        void RefreshScoreCard()
        {
            if (_scoreRows == null || !HasScore) return;
            _scoreTitle.text = $"Plan Score Card, {Annotation.ClockTime(_app.Clock, LastScore.EndClockS)}";
            _scoreRows.Clear();
            foreach ((string name, string value) in ScoreRows(LastScore))
            {
                var row = UiStyle.Box("fc-readout");
                row.Add(UiStyle.Text_(name, "fc-dim"));
                row.Add(UiStyle.Text_(value, "fc-mono"));
                _scoreRows.Add(row);
            }
            // The values of each Ghost Run stand next to the values of the present run.
            Snapshots snapshots = _suppression.SnapshotsRef;
            if (snapshots == null) return;
            foreach (GhostRun ghost in snapshots.Ghosts)
            {
                if (ghost.IsBaseline) continue;
                _scoreRows.Add(UiStyle.Box("fc-rule"));
                _scoreRows.Add(UiStyle.Text_(ghost.Name, "fc-bold"));
                foreach (KeyValuePair<string, double> value in ghost.ScoreValues)
                {
                    var row = UiStyle.Box("fc-readout");
                    row.Add(UiStyle.Text_(value.Key, "fc-dim"));
                    row.Add(UiStyle.Text_(value.Key.Contains("(ha)") ? Units.Area(value.Value) : value.Key.Contains("(m)") ? Units.Distance(value.Value) : value.Value.ToString("F0"), "fc-mono"));
                    _scoreRows.Add(row);
                }
            }
        }
    }
}
