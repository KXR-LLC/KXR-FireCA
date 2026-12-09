using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FireCA
{
    /// <summary>
    /// The Control Panel: the runtime UI for Scenario, time, weather, ignition, and display controls
    /// (docs/decisions.md, decision D35). The gear button of the Tool Bar opens the Control Panel, which has three
    /// tabs. This component builds the Tool Bar, the Control Panel, and the legend of the selected Overlay.
    /// </summary>
    [RequireComponent(typeof(UIDocument))]
    public sealed class ControlPanel : MonoBehaviour
    {
        /// <summary>The time scales that the two step buttons of the Tool Bar select.</summary>
        public static readonly float[] TimeScaleSteps = { 1f, 2f, 5f, 10f, 30f, 60f, 120f, 300f, 600f, 1000f };

        FireCAApp _app;
        CameraRig _camera;
        UIDocument _document;
        MapView _map;
        AnnotationTools _tools;
        Probes _probes;
        UiToolToggle _probeTool;

        VisualElement _panel, _legend;
        UiToolToggle _gear, _igniteTool, _orbitTool;
        VisualElement _playButton;
        UiIcon _playIcon;
        Label _barTimeScale, _barDay, _barClock, _slowGpuNotice;
        /// <summary>The text of the slow GPU notice for a step time, ms.</summary>
        public static string SlowGpuText(float stepMs) =>
            $"The GPU is slow: one step of the simulation needs {stepMs:F0} ms. The simulation runs below the requested time scale. On a laptop, connect the power adapter of the computer.";
        Label _scenarioStatus;
        UiSelect _scenarioList, _overlayList;
        UiButton _modeButton;
        string _legendOverlay;
        Label _arrivalEnd;

        /// <summary>The text at the right end of the color map of the Arrival time Overlay: the time from the first ignition to now.</summary>
        public string ArrivalEndText()
        {
            double start = _app != null && _app.Spread != null ? _app.Spread.FirstIgnitionTime : double.PositiveInfinity;
            if (double.IsInfinity(start)) return "now";
            double hours = Math.Max(_app.Clock.Seconds - start, 0.0) / 3600.0;
            return "now, " + hours.ToString("F1", System.Globalization.CultureInfo.InvariantCulture) + " h";
        }

        /// <summary>The text of the Scenario status line. A failed validation check shows here.</summary>
        public string StatusText => _scenarioStatus != null ? _scenarioStatus.text : "";
        /// <summary>True while the Control Panel is open.</summary>
        public bool PanelOpen => _panel != null && _panel.style.display == DisplayStyle.Flex;

        void Start()
        {
            _app = FireCAApp.Instance;
            _camera = FindFirstObjectByType<CameraRig>();
            _document = GetComponent<UIDocument>();
            _map = FindFirstObjectByType<MapView>();
            _tools = FindFirstObjectByType<AnnotationTools>();
            _probes = FindFirstObjectByType<Probes>();
            _snapshots = FindFirstObjectByType<Snapshots>();
            Build();
            if (_snapshots != null) _snapshots.Changed += RefreshSnapshots;
            RefreshSnapshots();
            if (_tools != null) _tools.Changed += RefreshAnnotations;
            if (_map != null) _map.Changed += RefreshView;
            RefreshAnnotations();
            RefreshView();
            if (_app != null)
            {
                _app.ScenarioChanged += RefreshScenario;
                _app.PointerBlocked = IsPointerOverUi;
            }
            if (_camera != null)
            {
                _camera.PointerBlocked = IsPointerOverUi;
                _camera.ModeChanged += RefreshMode;
            }
            RefreshScenario();
            RefreshLegend();
            RefreshMode();
        }

        void OnDestroy()
        {
            if (_app != null) _app.ScenarioChanged -= RefreshScenario;
            if (_camera != null) _camera.ModeChanged -= RefreshMode;
            if (_tools != null) _tools.Changed -= RefreshAnnotations;
            if (_snapshots != null) _snapshots.Changed -= RefreshSnapshots;
            if (_map != null) _map.Changed -= RefreshView;
        }

        /// <summary>True when the screen position (origin at the bottom left) is over a UI element.</summary>
        public bool IsPointerOverUi(Vector2 screenPosition)
        {
            var root = _document != null ? _document.rootVisualElement : null;
            if (root == null || root.panel == null) return false;
            Vector2 p = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(screenPosition.x, Screen.height - screenPosition.y));
            return root.panel.Pick(p) != null;
        }

        /// <summary>The names of the three tabs of the Control Panel.</summary>
        public static readonly string[] TabNames = { "Tools", "Weather, Wind, Fire", "Display" };
        /// <summary>The index of the tab on show in the Control Panel.</summary>
        public int SelectedTab => _tabs != null ? _tabs.Selected : 0;
        public void SelectTab(int index) => _tabs?.Select(index);
        UiTabs _tabs;

        /// <summary>Opens or closes the Control Panel.</summary>
        public void SetPanelOpen(bool open)
        {
            // The Control Panel and the Help Panel use the same place, so one closes the other.
            if (open) SetHelpOpen(false);
            // The gear button brings a panel that is off the screen back (decision D51).
            if (open) UiSlide.Set(_panel, false);
            _panel.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            _gear.SetValueWithoutNotify(open);
        }

        // ---- Help Panel (docs/decisions.md, decision D41) ----

        HelpPanelUi _help;
        UiToolToggle _helpTool;

        /// <summary>True while the Help Panel is open.</summary>
        public bool HelpOpen => _help != null && _help.Open;
        /// <summary>The count of topics of the help document.</summary>
        public int HelpTopicCount => _help != null ? _help.Topics.Count : 0;
        /// <summary>The index of the topic on show in the Help Panel.</summary>
        public int SelectedHelpTopic => _help != null ? _help.Selected : -1;
        /// <summary>The count of icon cells of the help document that name no icon, in the topics shown so far.</summary>
        public int HelpMissingIcons => _help != null ? _help.MissingIcons : 0;
        public void SelectHelpTopic(int index) => _help?.Select(index);
        /// <summary>The scroll distance of the topic on show, in panel units.</summary>
        public float HelpScrollOffset => _help != null ? _help.ScrollOffset : 0f;
        /// <summary>Scrolls the topic on show by a part of the page height (1 is one page down).</summary>
        public void ScrollHelpPages(float pages) => _help?.ScrollPages(pages);

        /// <summary>Opens or closes the Help Panel.</summary>
        public void SetHelpOpen(bool open)
        {
            if (_help == null) return;
            if (open && PanelOpen) SetPanelOpen(false);
            _help.SetOpen(open);
        }

        void Build()
        {
            var root = _document.rootVisualElement;
            UiStyle.PrepareRoot(root);

            BuildLegend(root);
            BuildPanel(root);
            BuildBar(root);
            _help = new HelpPanelUi(open => _helpTool?.SetValueWithoutNotify(open));
            root.Add(_help.Root);
        }

        // ---- Tool Bar ----

        void BuildBar(VisualElement root)
        {
            var bar = UiStyle.Row();
            bar.name = "tool-bar";
            bar.pickingMode = PickingMode.Ignore;
            bar.style.position = Position.Absolute;
            bar.style.left = 16; bar.style.top = 16;
            root.Add(bar);

            _gear = new UiToolToggle(UiIcon.Gear, null, false, SetPanelOpen) { name = "gear" };
            bar.Add(_gear);
            UiTip.Set(_gear, "Control Panel: the Scenario, the weather, the wind, the fire, and the display.");
            _helpTool = new UiToolToggle(UiIcon.Help, null, false, SetHelpOpen) { name = "help-tool" };
            bar.Add(_helpTool);
            UiTip.Set(_helpTool, "Help Panel (F1).");
            bar.Add(UiStyle.Box("fc-bar-rule"));

            _igniteTool = new UiToolToggle(UiIcon.Flame, "Ignite", true, on =>
            {
                if (on && _tools != null) _tools.SetTool(AnnotationTool.None);
                if (on && _probes != null) _probes.SetToolOn(false);
                _app.IgniteToolOn = on;
            }) { name = "ignite-tool" };
            bar.Add(_igniteTool);
            UiTip.Set(_igniteTool, "Ignite tool: a left click on the terrain starts a fire there.");

            var time = UiStyle.Box("fc-time");
            time.name = "time-scale";
            _playButton = UiStyle.Box("fc-time-play");
            _playIcon = new UiIcon(UiIcon.Play, 24f, UiStyle.Text);
            _playButton.Add(_playIcon);
            _playButton.AddManipulator(new Clickable(() => { _app.Clock.Playing = !_app.Clock.Playing; RefreshTime(); }));
            time.Add(_playButton);
            UiTip.Set(_playButton, "Start or pause the Sim Clock.");
            time.Add(UiTip.Set(StepButton(UiIcon.Minus, -1), "A lower time scale."));
            _barTimeScale = UiStyle.Text_("", "fc-mono-bold", "fc-time-value");
            time.Add(_barTimeScale);
            UiTip.Set(_barTimeScale, "The time scale: the simulated seconds in one second of real time.");
            time.Add(UiTip.Set(StepButton(UiIcon.Plus, 1), "A higher time scale, up to 1000x."));
            bar.Add(time);

            // The Orbit toggle has no text, so the Tool Bar with the help button fits next to the Stats HUD at a width of 1920 (decision D41).
            _orbitTool = new UiToolToggle(UiIcon.Orbit, null, false, on => { if (_camera != null) _camera.SetAutoOrbit(on); }) { name = "orbit-tool" };
            bar.Add(_orbitTool);
            UiTip.Set(_orbitTool, "Orbit: the camera turns around the look-at point while the Sim Clock runs.");
            if (_probes != null)
            {
                // The Probe tool works in both views (docs/06-instruction-tools.md, "Probe").
                // A click on the Probe toggle also opens a Probe Panel that the user closed (decision D41).
                _probeTool = new UiToolToggle(UiIcon.Pin, "Probe", false, on => { _probes.SetToolOn(on); _probes.SetPanelOpen(true); }) { name = "probe-tool" };
                bar.Add(_probeTool);
                UiTip.Set(_probeTool, "Probe tool: a click on the terrain places a Probe. A Probe reads the fuel, the weather, the wind, and the fire behavior of one cell.");
            }

            var clock = UiStyle.Box("fc-card", "fc-clock");
            _barDay = UiStyle.Text_("", "fc-caps");
            _barClock = UiStyle.Text_("", "fc-mono-bold", "fc-clock-time");
            clock.Add(_barDay);
            // The Tool Bar shows the date. "DAY 1" next to "12:00" read as "day 112". A rule keeps the date and the time apart.
            var clockRule = UiStyle.Box("fc-bar-rule");
            clockRule.style.marginLeft = 10;
            clockRule.style.marginRight = 0;
            clock.Add(clockRule);
            clock.Add(_barClock);
            bar.Add(clock);
            UiTip.Set(clock, "The date and the solar time of the Sim Clock. The Stats HUD shows the day of the run.");

            // The slow GPU notice, below the Tool Bar (decision D46).
            _slowGpuNotice = UiStyle.Text_("", "fc-card");
            _slowGpuNotice.name = "slow-gpu-notice";
            _slowGpuNotice.pickingMode = PickingMode.Ignore;
            _slowGpuNotice.style.position = Position.Absolute;
            _slowGpuNotice.style.left = 16; _slowGpuNotice.style.top = 72;
            _slowGpuNotice.style.maxWidth = 520;
            _slowGpuNotice.style.whiteSpace = WhiteSpace.Normal;
            _slowGpuNotice.style.paddingLeft = 14; _slowGpuNotice.style.paddingRight = 14;
            _slowGpuNotice.style.paddingTop = 8; _slowGpuNotice.style.paddingBottom = 8;
            _slowGpuNotice.style.display = DisplayStyle.None;
            root.Add(_slowGpuNotice);

            if (_map == null) return;
            // The view buttons and the tools of the Map View (docs/06-instruction-tools.md).
            var gap = UiStyle.Box("fc-bar-rule");
            gap.style.marginLeft = 12;
            bar.Add(gap);
            bar.Add(UiTip.Set(new UiToolButton(UiIcon.Swap, () => _map.Swap()) { name = "swap-view" }, "Exchange the Main View and the Inset (Tab)."));
            _insetToggle = new UiToolToggle(UiIcon.Inset, null, false, on => _map.SetInsetVisible(on)) { name = "inset-toggle" };
            _insetToggle.SetValueWithoutNotify(_map.InsetVisible);
            bar.Add(_insetToggle);
            UiTip.Set(_insetToggle, "Show or hide the Inset: the other view, in a corner of the screen.");
            if (_tools == null) return;
            // The measurement group and the prediction tool are on show only while the Map View is the Main View.
            _measureGroup = UiStyle.Box("fc-tool-group");
            _measureGroup.name = "measure-tools";
            _measureGroup.Add(UiStyle.Box("fc-bar-rule"));
            AddTool(_measureGroup, AnnotationTool.Distance, UiIcon.Distance, null, "tool-distance", "Distance: click two points to measure the distance between them.");
            AddTool(_measureGroup, AnnotationTool.Path, UiIcon.Path, null, "tool-path", "Path: click each point of a line to measure its length. A double click ends the line.");
            AddTool(_measureGroup, AnnotationTool.Rectangle, UiIcon.Rectangle, null, "tool-rectangle", "Rectangle: click two opposite corners to measure an area.");
            AddTool(_measureGroup, AnnotationTool.Polygon, UiIcon.Polygon, null, "tool-polygon", "Polygon: click each corner to measure an area. A double click closes the shape.");
            AddTool(_measureGroup, AnnotationTool.Freehand, UiIcon.Freehand, null, "tool-freehand", "Freehand: drag a shape to measure its area.");
            AddTool(_measureGroup, AnnotationTool.FireSize, UiIcon.FireSize, null, "tool-fire-size", "Fire size: click the map to read the area and the perimeter of the fire.");
            _measureGroup.Add(UiStyle.Box("fc-bar-rule"));
            // The prediction tool has no text: the Tool Bar with the Order tools must fit next to the Stats HUD at a width of 1920.
            AddTool(_measureGroup, AnnotationTool.Prediction, UiIcon.Predict, null, "predict-tool", "Prediction: drag the area that you expect to be burned at a later time. The app scores the Prediction at that time.");
            // The Order tools (docs/07-suppression-spotting.md, "Orders and the Resource Panel").
            _suppression = FindFirstObjectByType<Suppression>();
            if (_suppression != null)
            {
                _measureGroup.Add(UiStyle.Box("fc-bar-rule"));
                // The fuel break tool needs no Resource and no Lesson Mode (decision D53).
                AddOrderTool(OrderTool.FuelBreak, UiIcon.FuelBreak, "fuel-break", "Fuel break: click each point of a line on the map. A double click ends the line. The break is in place at once, with no Resource.");
                AddOrderTool(OrderTool.Place, UiIcon.Pin, "order-place", "Place: click the map to put the selected Resource on the ground. Lesson Mode only.");
                AddOrderTool(OrderTool.Move, UiIcon.OrderMove, "order-move", "Move: click each point of the way for the selected Resource. A double click ends the line.");
                AddOrderTool(OrderTool.Fireline, UiIcon.OrderFireline, "order-fireline", "Build Fireline: click each point of the line for the selected hand crew or dozer. A double click ends the line.");
                AddOrderTool(OrderTool.BurnOut, UiIcon.Flame, "order-burnout", "Burn out: click each point of a line that the selected hand crew ignites. A double click ends the line.");
                AddOrderTool(OrderTool.Drop, UiIcon.OrderDrop, "order-drop", "Drop: click the start of the swath, then a point in its direction, for the selected aircraft.");
            }
            bar.Add(_measureGroup);
        }

        Suppression _suppression;
        readonly List<(OrderTool tool, UiToolToggle toggle)> _orderToggles = new List<(OrderTool, UiToolToggle)>();

        void AddOrderTool(OrderTool tool, string icon, string name, string tip)
        {
            var toggle = new UiToolToggle(icon, null, tool == OrderTool.BurnOut, on => _suppression.Ui.SetTool(on ? tool : OrderTool.None)) { name = name };
            _measureGroup.Add(toggle);
            _orderToggles.Add((tool, toggle));
            UiTip.Set(toggle, tip);
        }

        UiToolToggle _insetToggle;
        VisualElement _measureGroup;
        readonly List<(AnnotationTool tool, UiToolToggle toggle)> _toolToggles = new List<(AnnotationTool, UiToolToggle)>();

        void AddTool(VisualElement group, AnnotationTool tool, string icon, string text, string name, string tip)
        {
            var toggle = new UiToolToggle(icon, text, false, on => _tools.SetTool(on ? tool : AnnotationTool.None)) { name = name };
            group.Add(toggle);
            _toolToggles.Add((tool, toggle));
            UiTip.Set(toggle, tip);
        }

        // The state of the Tool Bar and of the legend after an exchange of the Main View and the Inset.
        void RefreshView()
        {
            if (_map == null) return;
            if (_measureGroup != null) _measureGroup.style.display = _map.MapIsMain ? DisplayStyle.Flex : DisplayStyle.None;
            if (_insetToggle != null) _insetToggle.SetValueWithoutNotify(_map.InsetVisible);
            if (_legend != null) _legend.EnableInClassList("fc-legend--raised", _map.MapIsMain && _map.FurnitureVisible);
            RefreshLegend();
        }

        /// <summary>The Overlay of the Main View: the Map Overlay, or the Overlay of the 3D view.</summary>
        OverlayInfo MainOverlay => _map != null && _map.MapIsMain ? _map.MapOverlay : _app.Overlays.Selected;
        string MainOverlayKey => (_map != null && _map.MapIsMain ? "map:" : "") + (MainOverlay != null ? MainOverlay.Name : Overlays.NoneName)
            + (_app != null && _app.LessonMode ? ":lesson" : "") + (_app != null && _app.FirebrandsEnabled ? ":brands" : "") + (_app != null && _app.Spread != null && _app.Spread.TreatmentOn ? ":treatment" : "") + (_map != null && _map.WindArrowsVisible ? ":arrows" : "");

        // ---- Annotations group ----

        VisualElement _annotationList;
        UiButton _scoreCardButton;
        const int MaxAnnotationRows = 8;

        void RefreshAnnotations()
        {
            if (_annotationList == null || _tools == null) return;
            _annotationList.Clear();
            IReadOnlyList<Annotation> items = _tools.Items;
            if (items.Count == 0)
                _annotationList.Add(UiStyle.Text_("No Annotation. The tools are on the Tool Bar while the Map View is the Main View.", "fc-help"));
            // The list shows the newest Annotations, so the tab does not scroll.
            int first = Mathf.Max(0, items.Count - MaxAnnotationRows);
            if (first > 0) _annotationList.Add(UiStyle.Text_($"{first} older Annotations are not in the list.", "fc-help"));
            for (int k = first; k < items.Count; k++)
            {
                Annotation a = items[k];
                _annotationList.Add(new UiSwitch(a.Name(_app.Clock), a.Visible, on => _tools.SetVisible(a, on)) { name = "annotation-row" });
            }
            if (_scoreCardButton != null) _scoreCardButton.SetEnabled(_tools.HasScoreCard);
        }

        VisualElement StepButton(string icon, int direction)
        {
            var button = UiStyle.Box("fc-time-step");
            button.Add(new UiIcon(icon, 20f, UiStyle.Text));
            button.AddManipulator(new Clickable(() => { _app.Clock.SetTimeScale(NextTimeScale(_app.Clock.TimeScale, direction)); RefreshTime(); }));
            return button;
        }

        /// <summary>The next time scale of TimeScaleSteps above the value (direction 1) or below it (direction -1).</summary>
        public static float NextTimeScale(float current, int direction)
        {
            if (direction > 0)
            {
                foreach (float step in TimeScaleSteps) if (step > current * 1.001f) return step;
                return TimeScaleSteps[TimeScaleSteps.Length - 1];
            }
            for (int i = TimeScaleSteps.Length - 1; i >= 0; i--) if (TimeScaleSteps[i] < current * 0.999f) return TimeScaleSteps[i];
            return TimeScaleSteps[0];
        }

        // ---- Control Panel ----

        void BuildPanel(VisualElement root)
        {
            _panel = UiStyle.Box("fc-card", "fc-panel");
            _panel.name = "control-panel";
            _panel.style.display = DisplayStyle.None;
            root.Add(_panel);
            UiSlide.Attach(_panel, false);

            var head = UiStyle.Box("fc-panel-head");
            head.Add(UiStyle.Text_("Control Panel", "fc-bold", "fc-panel-title"));
            var close = UiStyle.Box("fc-close");
            close.Add(new UiIcon(UiIcon.Close, 20f, UiStyle.DimText));
            close.AddManipulator(new Clickable(() => SetPanelOpen(false)));
            head.Add(close);
            _panel.Add(head);

            var tabs = new UiTabs { name = "control-tabs" };
            _tabs = tabs;
            _panel.Add(tabs);
            BuildToolsTab(tabs.AddTab(TabNames[0], UiIcon.Tools, "fc-columns"));
            BuildWeatherTab(tabs.AddTab(TabNames[1], UiIcon.Weather, "fc-columns"));
            BuildDisplayTab(tabs.AddTab(TabNames[2], UiIcon.Display, "fc-columns"));
            // The tooltips, by the name of the control (decision D47).
            foreach (var tip in ControlPanelTips.ByName) UiTip.Set(_panel.Q<VisualElement>(tip.Key), tip.Value);
        }

        static VisualElement[] Columns(VisualElement page, int count)
        {
            var columns = new VisualElement[count];
            for (int i = 0; i < count; i++)
            {
                if (i > 0) page.Add(UiStyle.Box("fc-column-gap"));
                columns[i] = UiStyle.Box("fc-column");
                page.Add(columns[i]);
            }
            return columns;
        }

        static void Group(VisualElement column, string title)
        {
            if (column.childCount > 0) column.Add(UiStyle.Box("fc-group-gap"));
            column.Add(UiStyle.Caption(title));
        }

        static string Fixed0(float v) => v.ToString("F0");
        static string Fixed2(float v) => v.ToString("F2");
        static string Percent01(float v) => (v * 100f).ToString("F0") + " %";

        UiSlider Slider(VisualElement parent, string label, string name, float low, float high, float value,
            Func<float, string> format, Action<float> onChange, float step = 0f, string tip = null)
        {
            var slider = new UiSlider(label, low, high, value, format, onChange, step) { name = name };
            UiTip.Set(slider, tip);
            parent.Add(slider);
            return slider;
        }

        UiSwitch Switch(VisualElement parent, string label, string name, bool value, Action<bool> onChange, bool fire = false, string tip = null)
        {
            var toggle = new UiSwitch(label, value, onChange, fire) { name = name };
            UiTip.Set(toggle, tip);
            parent.Add(toggle);
            return toggle;
        }

        // ---- Tools tab: Scenario, ignition, time, camera, slice tool ----

        DemoRun _demo;
        UiButton _demoButton, _playTextButton, _pauseTextButton;
        Label _clockReadout;
        UiSlider _timeScale, _orbitPeriod, _startDay, _startHour;
        Label _startNote;
        Label _recordStatus;

        /// <summary>The text of the Record group: the perimeters of the Record, and the scores after a comparison.</summary>
        void RefreshRecord()
        {
            if (_recordStatus == null || _app == null) return;
            FireRecord record = _app.FireRecord;
            if (record == null)
            {
                _recordStatus.text = "This Scenario has no Record.";
                return;
            }
            var text = new System.Text.StringBuilder();
            if (_app.RecordScores.Count == 0)
            {
                text.Append("The Record holds the observed perimeters below. Run the fire past the time of a perimeter, then select the button.");
                foreach (RecordData.Perimeter p in record.Data.perimeters)
                    text.Append($"\n{p.name}, hour {p.hour:F1}");
            }
            else
            {
                foreach (RecordScore s in _app.RecordScores)
                    text.Append($"{s.Name} (hour {s.Hour:F1}): observed {Units.Area(s.ObservedHa)}, model {Units.Area(s.ModelHa)}, " +
                        $"both {Units.Area(s.BothHa)}, overlap {s.Sorensen:F2}\n");
            }
            if (!string.IsNullOrEmpty(record.Data.source)) text.Append($"\n\nSource: {record.Data.source}");
            _recordStatus.text = text.ToString().Trim();
        }

        /// <summary>A day of the year as a date: "Jul 6". The year has 365 days.</summary>
        public static string DayOfYearText(int dayOfYear) =>
            new DateTime(2001, 1, 1).AddDays(Mathf.Clamp(dayOfYear, 1, 365) - 1).ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>A solar hour as a clock time: "13:30".</summary>
        public static string HourText(float hour)
        {
            int minutes = Mathf.RoundToInt(hour * 60f);
            return $"{minutes / 60 % 24:00}:{minutes % 60:00}";
        }
        UiSwitch _igniteSwitch, _orbitSwitch;
        Label _sliceRange;

        void BuildToolsTab(VisualElement page)
        {
            var columns = Columns(page, 3);

            // Scenario
            Group(columns[0], "Scenario");
            var ids = new List<string>(ScenarioLoader.ListScenarios());
            _scenarioList = new UiSelect(ids, ids.Count > 0 ? 0 : -1, null) { name = "scenario-list" };
            columns[0].Add(_scenarioList);
            columns[0].Add(UiButton.RowOf(
                new UiButton("Load", () => { if (!string.IsNullOrEmpty(_scenarioList.Value)) _app.LoadScenario(_scenarioList.Value); }, true),
                new UiButton("Reset", () => _app.ResetScenario())));
            if (FindFirstObjectByType<Suppression>() is Suppression suppression)
            {
                var clear = new UiButton("Clear Treatment", () => suppression.ClearTreatment()) { name = "clear-treatment-tools" };
                UiTip.Set(clear, "Removes each fuel break, each Fireline, the retardant, and the water from the terrain. The fire does not change.");
                columns[0].Add(clear);
            }
            // The start of a run (decision D50). The values take effect at the next reset.
            _startDay = Slider(columns[0], "Start date", "start-day", 1f, 365f, _app.StartDay ?? _app.ScenarioStartDay,
                v => DayOfYearText(Mathf.RoundToInt(v)), v => { _app.SetStart(Mathf.RoundToInt(v), _app.StartHour); RefreshScenario(); }, 1f);
            _startHour = Slider(columns[0], "Start time (solar)", "start-hour", 0f, 23.5f, _app.StartHour ?? _app.ScenarioStartHour,
                HourText, v => { _app.SetStart(_app.StartDay, v); RefreshScenario(); }, 0.5f);
            _startNote = UiStyle.Text_("", "fc-help");
            _startNote.name = "start-note";
            columns[0].Add(_startNote);
            _demo = FindFirstObjectByType<DemoRun>();
            if (_demo != null)
            {
                _demoButton = new UiButton("Start demo run (F5)", () => { if (_demo.Running) _demo.StopDemo(); else _demo.StartDemo(); }) { name = "demo-run" };
                columns[0].Add(UiButton.RowOf(_demoButton));
            }
            _scenarioStatus = UiStyle.Text_("", "fc-help");
            _scenarioStatus.name = "scenario-status";
            columns[0].Add(_scenarioStatus);

            // The Record: the observed perimeters of a real fire (decision D54).
            Group(columns[0], "Record");
            var compare = new UiButton("Compare with the Record", () => { _app.CompareWithRecord(); RefreshRecord(); }) { name = "record-compare" };
            UiTip.Set(compare, "Compares the area that the model burned with each observed perimeter of the Record, at the time of the perimeter. " +
                "The overlap is 1 for the same area in the same place, and 0 for no shared area.");
            columns[0].Add(compare);
            _recordStatus = UiStyle.Text_("", "fc-help");
            _recordStatus.name = "record-status";
            columns[0].Add(_recordStatus);

            // Ignition
            Group(columns[0], "Ignition");
            _igniteSwitch = Switch(columns[0], "Ignite tool", "ignite-switch", false, on => _app.IgniteToolOn = on, true);
            columns[0].Add(UiStyle.Text_("While the ignite tool is on, a left click on the terrain ignites the cells within 6 m.", "fc-help"));
            columns[0].Add(UiButton.RowOf(new UiButton("Clear Fire", () => _app.ClearFire())));

            // Lesson Mode (docs/06-instruction-tools.md, "Fixed schedule")
            Group(columns[0], "Lesson");
            _lessonSwitch = Switch(columns[0], "Lesson Mode (a change resets the Scenario)", "lesson-mode", _app.LessonMode, on => _app.LessonMode = on);
            Slider(columns[0], "Seed", "lesson-seed", 1f, 999f, _app.LessonSeed, Fixed0, v => _app.LessonSeed = Mathf.RoundToInt(v), 1f);
            columns[0].Add(UiButton.RowOf(
                new UiButton("Save Action Log", () =>
                {
                    string path = _app.SaveActionLog();
                    _lessonStatus.text = path != null ? $"Saved {_app.Actions.Count} actions to {path}" : "No Scenario is loaded.";
                }) { name = "lesson-save" },
                new UiButton("Replay Action Log", () =>
                {
                    bool started = _app.LastActionLogPath != null && _app.ReplayActionLog(_app.LastActionLogPath);
                    _lessonStatus.text = started ? "The replay runs from Tick 0. Start the Sim Clock." : "Save an Action Log first.";
                }) { name = "lesson-replay" }));
            _lessonStatus = UiStyle.Text_("", "fc-help");
            _lessonStatus.name = "lesson-status";
            columns[0].Add(_lessonStatus);

            // Time
            Group(columns[1], "Time");
            _clockReadout = UiStyle.Text_("", "fc-mono-bold");
            _clockReadout.name = "clock-readout";
            _clockReadout.style.fontSize = 15;
            _clockReadout.style.marginTop = 8;
            columns[1].Add(_clockReadout);
            _playTextButton = new UiButton("Play", () => { _app.Clock.Playing = true; RefreshTime(); });
            _pauseTextButton = new UiButton("Pause", () => { _app.Clock.Playing = false; RefreshTime(); });
            columns[1].Add(UiButton.RowOf(_playTextButton, _pauseTextButton));
            // The slider is logarithmic: the slider value is log10 of the time scale, from 1 to 1000.
            _timeScale = Slider(columns[1], "Time scale", "time-scale-slider", 0f, 3f, Mathf.Log10(SimClock.DefaultTimeScale),
                v => Mathf.Pow(10f, v).ToString("F0") + "x",
                v => { _app.Clock.SetTimeScale(Mathf.Pow(10f, v)); RefreshTime(); });

            // Camera
            Group(columns[1], "Camera");
            _orbitSwitch = Switch(columns[1], "Orbit the look-at point", "orbit-switch", false, on => { if (_camera != null) _camera.SetAutoOrbit(on); });
            _orbitPeriod = Slider(columns[1], "Time for one orbit (Sim Clock)", "orbit-period",
                CameraRig.MinOrbitPeriodHours, CameraRig.MaxOrbitPeriodHours,
                _camera != null ? _camera.OrbitPeriodHours : CameraRig.DefaultOrbitPeriodHours,
                v => v.ToString("F2") + " h", v => { if (_camera != null) _camera.OrbitPeriodHours = v; }, 0.25f);
            for (int r = 0; r < 2; r++)
            {
                int first = r * 2;
                columns[1].Add(UiButton.RowOf(
                    new UiButton(CameraRig.PresetNames[first], () => { if (_camera != null) _camera.ApplyPreset(first); }),
                    new UiButton(CameraRig.PresetNames[first + 1], () => { if (_camera != null) _camera.ApplyPreset(first + 1); })));
            }
            _modeButton = new UiButton("", () => { if (_camera != null) _camera.ToggleMode(); });
            columns[1].Add(UiButton.RowOf(_modeButton));
            columns[1].Add(UiStyle.Text_(
                "Orbit: right drag rotates, middle drag pans, wheel zooms. " +
                "Fly: right drag looks, W A S D Q E move, Shift is fast. F switches the mode. Keys 1 to 4 select a preset. " +
                "Tab exchanges the Main View and the Inset.", "fc-help"));

            // Snapshots, Ghost Runs, and the Baseline Run (docs/06-instruction-tools.md, "Snapshots")
            if (_snapshots != null)
            {
                Group(columns[1], "Snapshots");
                columns[1].Add(UiButton.RowOf(new UiButton("Take Snapshot", () => { _snapshots.Take(); RefreshSnapshots(); }) { name = "snapshot-take" }));
                _snapshotList = new VisualElement { name = "snapshot-list" };
                columns[1].Add(_snapshotList);
                _baselineHours = Slider(columns[1], "Baseline Run, time after the Snapshot", "baseline-hours", 0.5f, 12f, 3f, v => v.ToString("F1") + " h", null, 0.5f);
                columns[1].Add(UiButton.RowOf(new UiButton("Run Baseline", () =>
                {
                    Snapshot s = SelectedSnapshot();
                    if (s != null) _snapshots.RunBaseline(s, s.ClockS + _baselineHours.Value * 3600.0);
                    RefreshSnapshots();
                }) { name = "baseline-run" }));
                _snapshotStatus = UiStyle.Text_("", "fc-help");
                _snapshotStatus.name = "snapshot-status";
                columns[1].Add(_snapshotStatus);
                _ghostList = new VisualElement { name = "ghost-list" };
                columns[1].Add(_ghostList);
            }

            // Slice tool
            Group(columns[2], "Slice tool");
            var slice = FindFirstObjectByType<SlicePlane>();
            if (slice != null)
            {
                Switch(columns[2], "Slice plane", "slice-plane", slice.Visible, on => slice.SetVisible(on));
                var field = new UiSelect(new List<string>(SlicePlane.FieldNames), (int)slice.SelectedField, index =>
                {
                    slice.SetField((SlicePlane.Field)index);
                    _sliceRange.text = "Range: " + SlicePlane.FieldRanges[index] + ".";
                }) { name = "slice-field" };
                columns[2].Add(field);
                _sliceRange = UiStyle.Text_("Range: " + SlicePlane.FieldRanges[(int)slice.SelectedField] + ".", "fc-help");
                columns[2].Add(_sliceRange);
                columns[2].Add(new UiSelect(new List<string> { "East-west cut", "North-south cut" }, slice.EastWestCut ? 0 : 1,
                    index => slice.SetEastWestCut(index == 0)) { name = "slice-cut" });
                Slider(columns[2], "Position", "slice-position", 0f, 1f, slice.Position01, Percent01, v => slice.SetPosition(v));
            }

            // Annotations (docs/06-instruction-tools.md)
            if (_tools != null)
            {
                Group(columns[2], "Annotations");
                _annotationList = new VisualElement { name = "annotation-list" };
                columns[2].Add(_annotationList);
                _scoreCardButton = new UiButton("Score Card", () => _tools.ReopenScoreCard()) { name = "score-card-open" };
                columns[2].Add(UiButton.RowOf(new UiButton("Delete all Measurements", () => _tools.DeleteAllMeasurements()) { name = "delete-measurements" }));
                columns[2].Add(UiButton.RowOf(_scoreCardButton));
            }
        }

        // ---- Lesson and Snapshots groups ----

        Snapshots _snapshots;
        UiSwitch _lessonSwitch;
        Label _lessonStatus, _snapshotStatus;
        VisualElement _snapshotList, _ghostList;
        UiSlider _baselineHours;
        Snapshot _selectedSnapshot, _restoreOffer;

        // The Snapshot of the last click on a list entry, or the newest Snapshot.
        Snapshot SelectedSnapshot()
        {
            if (_snapshots == null || _snapshots.Items.Count == 0) return null;
            foreach (Snapshot s in _snapshots.Items) if (s == _selectedSnapshot) return s;
            return _snapshots.Items[_snapshots.Items.Count - 1];
        }

        void RefreshSnapshots()
        {
            if (_snapshotList == null || _snapshots == null) return;
            _snapshotList.Clear();
            if (_snapshots.Items.Count == 0)
                _snapshotList.Add(UiStyle.Text_("No Snapshot. Pause the Sim Clock in Lesson Mode, then take one.", "fc-help"));
            Snapshot selected = SelectedSnapshot();
            foreach (Snapshot item in _snapshots.Items)
            {
                Snapshot s = item;
                var row = UiStyle.Row("fc-between", "fc-snapshot-row");
                row.name = "snapshot-row";
                var text = UiStyle.Text_($"{s.Name}, {Annotation.ClockTime(_app.Clock, s.ClockS)}, {s.Bytes / (1024.0 * 1024.0):F0} MB", s == selected ? "fc-bold" : "fc-dim");
                text.AddManipulator(new Clickable(() => { _selectedSnapshot = s; RefreshSnapshots(); }));
                row.Add(text);
                var buttons = UiStyle.Row();
                var restore = new UiButton("Restore", () => { _restoreOffer = s; _selectedSnapshot = s; RefreshSnapshots(); }) { name = "snapshot-restore" };
                restore.AddToClassList("fc-button--small");
                var delete = new UiButton("Delete", () => { _snapshots.Delete(s); }) { name = "snapshot-delete" };
                delete.AddToClassList("fc-button--small");
                delete.style.marginLeft = 6;
                buttons.Add(restore);
                buttons.Add(delete);
                row.Add(buttons);
                _snapshotList.Add(row);
                if (_restoreOffer == s)
                {
                    // Before a restore, the app offers to keep the present run as a Ghost Run.
                    _snapshotList.Add(UiStyle.Text_("Keep the present run as a Ghost Run?", "fc-help"));
                    _snapshotList.Add(UiButton.RowOf(
                        new UiButton("Keep", () => { _restoreOffer = null; _snapshots.Restore(s, true); RefreshSnapshots(); }, true) { name = "snapshot-keep" },
                        new UiButton("Do not keep", () => { _restoreOffer = null; _snapshots.Restore(s, false); RefreshSnapshots(); }) { name = "snapshot-drop" },
                        new UiButton("Cancel", () => { _restoreOffer = null; RefreshSnapshots(); })));
                }
            }
            _ghostList.Clear();
            foreach (GhostRun item in _snapshots.Ghosts)
            {
                GhostRun g = item;
                _ghostList.Add(new UiSwitch($"{g.Name}, {Units.Area(g.BurnedHa)}", g.Visible, on => _snapshots.SetGhostVisible(g, on)) { name = "ghost-row" });
            }
            RefreshSnapshotStatus();
        }

        void RefreshSnapshotStatus()
        {
            if (_snapshotStatus == null || _snapshots == null) return;
            string text = _snapshots.BaselineRunning
                ? $"The Baseline Run computes: {_snapshots.BaselineProgress * 100f:F0} %"
                : _snapshots.Message;
            if (_snapshotStatus.text != text) _snapshotStatus.text = text;
        }

        // ---- Weather, Wind, Fire tab ----

        UiSlider _windSpeed, _windDirection, _tempMax, _tempMin, _rhMin, _couplingGain, _liveMoisture;
        UiSwitch _useScenarioWeather;
        Label _weatherReadout;

        void BuildWeatherTab(VisualElement page)
        {
            var columns = Columns(page, 3);

            Group(columns[0], "Weather");
            _weatherReadout = UiStyle.Text_("", "fc-help");
            _weatherReadout.name = "weather-readout";
            columns[0].Add(_weatherReadout);
            _useScenarioWeather = Switch(columns[0], "Use Scenario weather", "use-scenario-weather", true, on =>
            {
                WeatherModel weather = _app.Weather;
                if (weather == null) return;
                // On: the Scenario values return. Off: the current values become manual values.
                if (on) _app.UseScenarioWeather();
                else ApplyManualWeather();
            });
            _windSpeed = Slider(columns[0], "Background wind speed", "wind-speed", 0f, 20f, 0f, v => Units.WindSpeed(v), v => ApplyManualWeather());
            _windDirection = Slider(columns[0], "Background wind direction (from)", "wind-direction", 0f, 360f, 0f,
                v => v.ToString("F0") + " deg (" + UiStyle.CompassPoint(v) + ")", v => ApplyManualWeather());
            _tempMax = Slider(columns[0], "Highest air temperature of the day", "temp-max", 0f, 50f, 0f, v => Units.Temperature(v), v => ApplyManualWeather());
            _tempMin = Slider(columns[0], "Lowest air temperature of the day", "temp-min", -10f, 40f, 0f, v => Units.Temperature(v), v => ApplyManualWeather());
            _rhMin = Slider(columns[0], "Lowest relative humidity of the day", "rh-min", 2f, 80f, 0f, v => v.ToString("F0") + " %", v => ApplyManualWeather());

            // The Wind Solver (docs/decisions.md, decision D31) and the Wind Nest (decision D32).
            Group(columns[1], "Wind Solver");
            Slider(columns[1], "Advection sharpness (0 is the smooth advection)", "advection-sharpness", 0f, 1f,
                _app.AdvectionSharpness, Fixed2, v => _app.AdvectionSharpness = v);
            Slider(columns[1], "Vorticity confinement (0 turns the force off)", "vorticity-confinement", 0f, WindSolver.MaxVorticityConfinement,
                _app.VorticityConfinement, v => v.ToString("F3"), v => _app.VorticityConfinement = v);
            Slider(columns[1], "Simulation time in one frame (ms)", "sim-budget", StepScheduler.MinSimBudgetMs, StepScheduler.MaxSimBudgetMs,
                _app.SimBudgetMs, Fixed0, v => _app.SimBudgetMs = v, 1f);
            columns[1].Add(UiStyle.Text_("A lower value gives a higher frame rate and a lower time scale.", "fc-help"));
            Group(columns[1], "Wind Nest");
            Switch(columns[1], "Wind Nest (finer wind around the fire)", "wind-nest", _app.WindNestEnabled, on => _app.WindNestEnabled = on);
            Slider(columns[1], "Cell size, for the next placement", "wind-nest-cell-size", WindNest.MinCellSizeM, WindNest.MaxCellSizeM,
                _app.WindNestCellSizeM, v => WindNest.SnapCellSize(v).ToString("F0") + " m", v => _app.WindNestCellSizeM = v);
            columns[1].Add(UiButton.RowOf(new UiButton("Move the Wind Nest to the view", () =>
            {
                if (_camera != null) _app.PlaceWindNest(new Vector2(_camera.Target.x, _camera.Target.z));
            }) { name = "wind-nest-move" }));

            Group(columns[2], "Fire");
            _couplingGain = Slider(columns[2], "Fire coupling gain (0 turns fire coupling off)", "coupling-gain", 0f, 2f, _app.CouplingGain,
                Fixed2, v => _app.CouplingGain = v);
            _liveMoisture = Slider(columns[2], "Live fuel moisture", "live-moisture", 30f, 300f, 100f, v => v.ToString("F0") + " %",
                v => _app.SetLiveMoisture(v / 100f));

            // The Firebrands (docs/07-suppression-spotting.md, "Display and controls").
            Group(columns[2], "Firebrands");
            _firebrandSwitch = Switch(columns[2], "Firebrands", "firebrands-switch", _app.FirebrandsEnabled, on => _app.FirebrandsEnabled = on, true);
            _firebrandRate = Slider(columns[2], "Firebrand rate", "firebrand-rate", 0f, FireCAApp.MaxFirebrandRate, _app.FirebrandRate,
                Fixed2, v => _app.FirebrandRate = v);
        }

        UiSwitch _firebrandSwitch;
        UiSlider _firebrandRate;

        // A manual weather value overrides the Scenario value until the user turns "Use Scenario weather" on.
        void ApplyManualWeather()
        {
            WeatherModel weather = _app != null ? _app.Weather : null;
            if (weather == null) return;
            _app.SetManualWeather(_windSpeed.Value, _windDirection.Value, _tempMax.Value, _tempMin.Value, _rhMin.Value);
        }

        void RefreshWeather()
        {
            WeatherModel weather = _app != null ? _app.Weather : null;
            if (weather == null || _weatherReadout == null) return;
            _useScenarioWeather.SetValueWithoutNotify(weather.UseScenarioWeather);
            _windSpeed.Sync(weather.WindSpeedMps);
            _windDirection.Sync(weather.WindFromDeg);
            _tempMax.Sync(weather.TempMaxC);
            _tempMin.Sync(weather.TempMinC);
            _rhMin.Sync(weather.RhMinPct);
            _liveMoisture.Sync(weather.MLive * 100f);
            _firebrandSwitch.SetValueWithoutNotify(_app.FirebrandsEnabled);
            _firebrandRate.Sync(_app.FirebrandRate);
            _couplingGain.Sync(_app.CouplingGain);
            float sunElevation = Mathf.Asin(Mathf.Clamp(weather.SunDirection.y, -1f, 1f)) * Mathf.Rad2Deg;
            _weatherReadout.text =
                $"Air {Units.Temperature(weather.ReferenceTempC)}, humidity {weather.ReferenceRhPct:F0} percent, sun elevation {sunElevation:F0} degrees. " +
                $"Fuel moisture: 10-h {weather.M10 * 100f:F1}, 100-h {weather.M100 * 100f:F1}, live {weather.MLive * 100f:F0} percent.";
        }

        // ---- Display tab ----

        UiSwitch _unitSwitch;
        UiSlider _fuelSmoothing;

        /// <summary>
        /// True when the "Fuel color smoothing" slider changes the picture: the Ground Image does not cover the fuel
        /// colors of the 3D terrain completely (decision D47).
        /// </summary>
        public bool FuelSmoothingHasEffect => _app.Overlays.GroundImage == null || _app.Overlays.GroundImageOpacity < 0.995f;

        void BuildDisplayTab(VisualElement page)
        {
            var columns = Columns(page, 3);

            Group(columns[0], "Overlay");
            var names = new List<string> { Overlays.NoneName };
            foreach (var overlay in Overlays.Catalog)
                if (overlay.Available) names.Add(overlay.Name);
            _overlayList = new UiSelect(names, 0, index =>
            {
                _app.Overlays.Select(Overlays.Find(names[index]));
                RefreshLegend();
            }) { name = "overlay-list" };
            columns[0].Add(_overlayList);
            Slider(columns[0], "Overlay opacity", "overlay-opacity", 0f, 1f, Overlays.DefaultOpacity, Percent01, v => _app.Overlays.SetOpacity(v));
            _fuelSmoothing = Slider(columns[0], "Fuel color smoothing", "fuel-color-smoothing", 0f, Overlays.MaxFuelColorSmoothingM,
                _app.Overlays.FuelColorSmoothingM, v => v.ToString("F0") + " m", v => _app.Overlays.SetFuelColorSmoothing(v));
            // The slider has an effect when the Scenario has a Ground Image.
            Slider(columns[0], "Ground Image opacity", "ground-image-opacity", 0f, 1f,
                _app.Overlays.GroundImageOpacity, Percent01, v => _app.Overlays.SetGroundImageOpacity(v));

            var vegetation = FindFirstObjectByType<Vegetation>();
            if (vegetation != null)
            {
                Group(columns[0], "Vegetation");
                Switch(columns[0], "Vegetation", "vegetation", vegetation.Visible, on => vegetation.Visible = on);
                Slider(columns[0], "Vegetation density", "vegetation-density", 0f, 1f, vegetation.Density, Percent01, v => vegetation.Density = v);
                Slider(columns[0], "Vegetation draw distance", "vegetation-distance", Vegetation.MinDrawDistanceM, Vegetation.MaxDrawDistanceM,
                    vegetation.DrawDistanceM, v => Units.Distance(v), v => vegetation.DrawDistanceM = v);
                Switch(columns[0], "Flames and smoke on burning plants", "vegetation-effects", vegetation.EffectsVisible, on => vegetation.EffectsVisible = on);
                Switch(columns[0], "Plant shadows", "vegetation-shadows", vegetation.CastShadows, on => vegetation.CastShadows = on);
            }

            Group(columns[1], "Smoke");
            Switch(columns[1], "Smoke", "smoke", _app.SmokeVisible, on => _app.SmokeVisible = on);
            Slider(columns[1], "Smoke density", "smoke-density", 0f, FireCAApp.MaxSmokeDensity, _app.SmokeDensity, Fixed2, v => _app.SmokeDensity = v);
            Slider(columns[1], "Smoke darkness", "smoke-darkness", 0f, 1f, _app.SmokeDarkness, Fixed2, v => _app.SmokeDarkness = v);
            Slider(columns[1], "Smoke billows", "smoke-billows", 0f, 1f, _app.SmokeBillows, Fixed2, v => _app.SmokeBillows = v);
            Slider(columns[1], "Turbulence in smoke and particles", "turbulence-gain", 0f, FireCAApp.MaxTurbulenceGain,
                _app.TurbulenceGain, Fixed2, v => _app.TurbulenceGain = v);

            // The Unit System and the Presentation scale (docs/06-instruction-tools.md, "Presentation Rules").
            Group(columns[1], "Units and scale");
            _unitSwitch = Switch(columns[1], "US fire units (off is SI)", "unit-system", !Units.IsSI, on => Units.Set(on ? UnitSystem.USFire : UnitSystem.SI));
            Switch(columns[1], "Dark 3D view at night", "night-darkening", _app.NightDarkening, on => _app.NightDarkening = on);
            if (_map != null)
                Slider(columns[1], "Presentation scale", "presentation-scale", MapView.MinPresentationScale, MapView.MaxPresentationScale,
                    _map.PresentationScale, v => v.ToString("F2"), v => _map.PresentationScale = v, 0.25f);

            var particles = FindFirstObjectByType<WindParticles>();
            if (particles != null)
            {
                Group(columns[2], "Wind Particles");
                Switch(columns[2], "Wind Particles", "wind-particles", particles.Visible, on => particles.Visible = on);
                Slider(columns[2], "Particle count", "wind-particle-count", WindParticles.MinCount, WindParticles.MaxCount, particles.Count,
                    v => v.ToString("N0"), v => particles.SetCount(Mathf.RoundToInt(v)), 1000f);
                Slider(columns[2], "Particle width", "wind-particle-size", 0f, WindParticles.MaxSizeM, particles.SizeM,
                    v => v.ToString("F1") + " m", v => particles.SetSize(v));
                Slider(columns[2], "Particle opacity", "wind-particle-opacity", 0.1f, 1f, particles.Opacity, Fixed2, v => particles.Opacity = v);
                Switch(columns[2], "Color by rising and sinking air", "wind-particle-vertical", particles.Color == WindParticles.ColorMode.Vertical,
                    on => particles.Color = on ? WindParticles.ColorMode.Vertical : WindParticles.ColorMode.Speed);
            }

            if (_map != null)
            {
                Group(columns[2], "Map");
                var mapNames = new List<string> { Overlays.NoneName };
                foreach (var overlay in Overlays.Catalog)
                    if (overlay.Available) mapNames.Add(overlay.Name);
                columns[2].Add(new UiSelect(mapNames, 0, index => { _map.MapOverlay = Overlays.Find(mapNames[index]); RefreshLegend(); }) { name = "map-overlay-list" });
                Slider(columns[2], "Map Overlay opacity", "map-overlay-opacity", 0f, 1f, _map.MapOverlayOpacity, Percent01, v => _map.MapOverlayOpacity = v);
                Switch(columns[2], "Contour lines", "map-contours", _map.ContoursVisible, on => _map.ContoursVisible = on);
                Switch(columns[2], "Ghost Run outlines", "map-ghost", _map.GhostVisible, on => _map.GhostVisible = on);
                Switch(columns[2], "Record perimeters", "map-record", _map.RecordVisible, on => _map.RecordVisible = on);
                Switch(columns[2], "Surface wind arrows", "map-wind-arrows", _map.WindArrowsVisible, on => _map.WindArrowsVisible = on);
                Switch(columns[2], "Scale bar, north arrow, pointer readout", "map-furniture-switch", _map.FurnitureVisible, on => { _map.FurnitureVisible = on; RefreshView(); });
            }
        }

        // ---- legend of the selected Overlay, on the main screen ----

        void BuildLegend(VisualElement root)
        {
            _legend = UiStyle.Box("fc-card", "fc-legend");
            _legend.name = "overlay-legend";
            _legend.pickingMode = PickingMode.Ignore;
            _legend.style.display = DisplayStyle.None;
            root.Add(_legend);
        }

        /// <summary>The left edge of the legend while the Probe Panel is on show at the left edge of the screen, pixels.</summary>
        public const float LegendLeftBesideProbePanelPx = 396f;
        VisualElement _probePanel;

        // The Probe Panel reaches down to the legend, so the legend moves to the right of it (decision D51).
        void PlaceLegend()
        {
            if (_legend == null || _legend.panel == null) return;
            _probePanel ??= _legend.panel.visualTree.Q<VisualElement>("probe-panel");
            bool beside = _probePanel != null && _probePanel.resolvedStyle.display == DisplayStyle.Flex && !UiSlide.IsAway(_probePanel);
            float left = beside ? LegendLeftBesideProbePanelPx : 16f;
            if (_legend.style.left.keyword != StyleKeyword.Undefined || _legend.style.left.value.value != left) _legend.style.left = left;
        }

        void RefreshLegend()
        {
            if (_legend == null || _app == null) return;
            _legend.Clear();
            _arrivalEnd = null;
            OverlayInfo overlay = MainOverlay;
            _legendOverlay = MainOverlayKey;
            bool mapMain = _map != null && _map.MapIsMain;
            _legend.style.display = overlay != null || mapMain ? DisplayStyle.Flex : DisplayStyle.None;
            if (overlay == null)
            {
                if (mapMain) AddMapSymbols();
                return;
            }

            _legend.Add(UiStyle.Caption(_map != null && _map.MapIsMain ? "Map Overlay" : "Overlay"));
            _legend.Add(UiStyle.Text_(overlay.Name, "fc-bold", "fc-legend-name"));
            string rangeText = overlay.RangeText;
            if (overlay.Name == "Air temperature" && _app.Weather != null)
            {
                // The range of the Air temperature Overlay follows the weather inputs.
                Vector2 range = Overlays.AirTemperatureRange(_app.Weather);
                rangeText = $"{range.x:F0} to {range.y:F0}";
            }

            string unit = overlay.Unit;
            LegendUnits(overlay, ref unit, ref rangeText);
            var unitLine = UiStyle.Text_($"Unit: {unit}. Range: {rangeText}.", "fc-small", "fc-dim");
            unitLine.style.marginBottom = 4;
            _legend.Add(unitLine);

            if (overlay.Categorical)
            {
                for (int code = 1; code <= FuelCodes.FuelModelCount; code++)
                    _legend.Add(Swatch(Overlays.CategoricalColor(code), $"{code,2}  {FuelCodes.NameOf(code)}"));
                foreach (int code in Overlays.NotBurnableCodes)
                    _legend.Add(Swatch(Overlays.CategoricalColor(code), $"{code,2}  {FuelCodes.NameOf(code)}, does not burn"));
            }
            else
            {
                var bar = new Image { image = _app.Overlays.ColorMap, scaleMode = ScaleMode.StretchToFill };
                bar.AddToClassList("fc-legend-bar");
                _legend.Add(bar);
                var ends = UiStyle.Row("fc-between");
                ends.style.marginTop = 4;
                string[] range = rangeText.Split(new[] { " to " }, StringSplitOptions.None);
                bool arrival = overlay.Name == "Arrival time";
                // The color map of the Arrival time Overlay spans the time from the first ignition to the Sim Clock value (decision D48).
                ends.Add(UiStyle.Text_(arrival ? "first ignition" : range.Length == 2 ? range[0] : "", "fc-mono", "fc-small", "fc-dim"));
                ends.Add(UiStyle.Text_(arrival ? "" : unit, "fc-mono", "fc-small", "fc-dim"));
                Label last = UiStyle.Text_(arrival ? ArrivalEndText() : range.Length == 2 ? range[1].Split(',')[0] : "", "fc-mono", "fc-small", "fc-dim");
                if (arrival) _arrivalEnd = last;
                ends.Add(last);
                _legend.Add(ends);
            }
            // The 3D view draws the arrows with the Surface wind Overlay. The Map View has its own switch.
            if (!mapMain && overlay.Name == "Surface wind") AddWindArrows();
            if (mapMain) AddMapSymbols();
            foreach (VisualElement child in _legend.Query<VisualElement>().Build()) child.pickingMode = PickingMode.Ignore;
        }

        /// <summary>The names of the map symbols in the legend, in order. The symbols of Lesson Mode follow the first three.</summary>
        public static readonly string[] MapSymbolNames =
        {
            "Fire perimeter, color by its rate of spread", "Flaming now", "Burned, with enclosed ground that has no fuel",
            "Spot Fire, for 5 minutes", "Fireline", "Fireline that the fire crossed", "Retardant", "Water, half is gone after about 20 minutes",
        };

        // The symbols of the Map View: the fire, the Spot Fires, and in Lesson Mode the Treatment (decisions D47 and D55).
        void AddMapSymbols()
        {
            var caption = UiStyle.Caption("Map symbols");
            if (_legend.childCount > 0) caption.style.marginTop = 10;
            _legend.Add(caption);
            // The fire perimeter: its color scale, with the rate of spread at four places of the scale (decision D48).
            _legend.Add(UiStyle.Text_(MapSymbolNames[0], "fc-small"));
            _perimeterScale ??= BuildPerimeterScale();
            var scale = new Image { image = _perimeterScale, scaleMode = ScaleMode.StretchToFill };
            scale.AddToClassList("fc-legend-bar");
            scale.style.height = 6;
            _legend.Add(scale);
            var marks = UiStyle.Row("fc-between");
            marks.style.marginBottom = 4;
            for (int k = 0; k <= 3; k++)
            {
                double value = Units.RateOfSpreadValue(MapView.EdgeRateAt(k / 3f));
                string text = k == 0 ? "stopped" : value.ToString(value < 9.5 ? "F1" : "F0", System.Globalization.CultureInfo.InvariantCulture);
                marks.Add(UiStyle.Text_(k == 3 ? $"{text} {Units.RateOfSpreadUnit}" : text, "fc-mono", "fc-small", "fc-dim"));
            }
            _legend.Add(marks);
            if (_map.WindArrowsVisible) AddWindArrows();
            _legend.Add(Swatch(UiStyle.Fire, MapSymbolNames[1]));
            _legend.Add(Swatch(UiStyle.Hex(0x3A3A3A), MapSymbolNames[2]));
            // A fuel break is a Fireline, so its rows are on show with a Treatment and no Lesson Mode (decision D53).
            if (!_app.LessonMode && _app.Spread != null && _app.Spread.TreatmentOn)
            {
                _legend.Add(Swatch(SuppressionUi.FirelineColor, "Fuel break", SwatchShape.Line));
                _legend.Add(Swatch(UiStyle.Alert, "Fuel break that the fire crossed", SwatchShape.Line));
            }
            if (_app.FirebrandsEnabled) _legend.Add(Swatch(SuppressionUi.SpotFireColor, MapSymbolNames[3], SwatchShape.RingDot));
            if (_app.LessonMode)
            {
                _legend.Add(Swatch(SuppressionUi.FirelineColor, MapSymbolNames[4], SwatchShape.Line));
                _legend.Add(Swatch(UiStyle.Alert, MapSymbolNames[5], SwatchShape.Line));
                _legend.Add(Swatch(SuppressionUi.RetardantColor, MapSymbolNames[6]));
                _legend.Add(Swatch(SuppressionUi.WaterColor, MapSymbolNames[7]));
            }
            foreach (VisualElement child in _legend.Query<VisualElement>().Build()) child.pickingMode = PickingMode.Ignore;
        }

        Texture2D _perimeterScale;

        /// <summary>The two lines of the legend that give the speed of the longest and of the shortest wind arrow (decision D49).</summary>
        public static string[] WindArrowTexts() => new[]
        {
            $"Wind arrow, full length: {Units.WindSpeedValue(Overlays.ArrowFullSpeedMps):F0} {Units.WindSpeedUnit} or more",
            $"Wind arrow, shortest: {Units.WindSpeedValue(Overlays.ArrowFullSpeedMps * Overlays.ArrowCalmShare):F0} {Units.WindSpeedUnit} or less",
        };

        void AddWindArrows()
        {
            string[] texts = WindArrowTexts();
            Color color = _map != null && _map.MapIsMain ? UiStyle.Wind : new Color(0.95f, 0.95f, 0.95f);
            VisualElement full = Swatch(color, texts[0], SwatchShape.Line);
            full.ElementAt(0).style.width = 28;
            VisualElement calm = Swatch(color, texts[1], SwatchShape.Line);
            calm.ElementAt(0).style.width = 28 * Overlays.ArrowCalmShare;
            calm.ElementAt(0).style.marginRight = 8 + 28 * (1f - Overlays.ArrowCalmShare);
            _legend.Add(full);
            _legend.Add(calm);
        }

        static Texture2D BuildPerimeterScale()
        {
            const int width = 96;
            var texture = new Texture2D(width, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[width];
            for (int k = 0; k < width; k++) pixels[k] = MapView.PerimeterColor(MapView.EdgeRateAt(k / (width - 1f))).gamma;
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return texture;
        }

        enum SwatchShape { Box, Line, Ring, RingDot }

        static VisualElement Swatch(Color color, string text, SwatchShape shape = SwatchShape.Box)
        {
            var row = UiStyle.Box("fc-swatch-row");
            var box = UiStyle.Box("fc-swatch");
            if (shape == SwatchShape.Ring || shape == SwatchShape.RingDot)
            {
                box.style.borderTopWidth = box.style.borderBottomWidth = box.style.borderLeftWidth = box.style.borderRightWidth = 2;
                box.style.borderTopColor = box.style.borderBottomColor = box.style.borderLeftColor = box.style.borderRightColor = color;
                box.style.borderTopLeftRadius = box.style.borderTopRightRadius = box.style.borderBottomLeftRadius = box.style.borderBottomRightRadius = 6;
            }
            else box.style.backgroundColor = color;
            if (shape == SwatchShape.RingDot)
            {
                // The symbol "Hot Spot - Spot Fire" of NWCG PMS 936: a ring with a dot at its center.
                box.style.alignItems = Align.Center;
                box.style.justifyContent = Justify.Center;
                var dot = new VisualElement();
                dot.style.width = dot.style.height = 4;
                dot.style.backgroundColor = color;
                dot.style.borderTopLeftRadius = dot.style.borderTopRightRadius = dot.style.borderBottomLeftRadius = dot.style.borderBottomRightRadius = 2;
                box.Add(dot);
            }
            if (shape == SwatchShape.Line)
            {
                box.style.height = 3;
                box.style.borderTopLeftRadius = box.style.borderTopRightRadius = box.style.borderBottomLeftRadius = box.style.borderBottomRightRadius = 0;
            }
            row.Add(box);
            row.Add(UiStyle.Text_(text, "fc-small"));
            return row;
        }

        // ---- refresh ----

        void RefreshTime()
        {
            if (_app == null || _clockReadout == null) return;
            SimClock clock = _app.Clock;
            // The spin-up progress readout. The Sim Clock does not start before the spin-up ends.
            bool spinningUp = _app.Scheduler != null && _app.Scheduler.SpinningUp;
            double hour = clock.SolarHour;
            int h = (int)hour, m = (int)((hour - h) * 60.0), s = (int)((hour - h) * 3600.0) % 60;
            if (spinningUp)
            {
                string percent = $"{_app.Wind.SpinUpProgress * 100f:F0} %";
                _clockReadout.text = "Wind spin-up: " + percent;
                _barDay.text = "WIND SPIN-UP";
                _barClock.text = percent;
            }
            else
            {
                _clockReadout.text = clock.Readout;
                _barDay.text = DateText(clock.Day).ToUpperInvariant();
                _barClock.text = $"{h:00}:{m:00}:{s:00}";
            }
            if (_slowGpuNotice != null)
            {
                bool slow = _app.Scheduler != null && _app.Scheduler.SlowGpu;
                _slowGpuNotice.style.display = slow ? DisplayStyle.Flex : DisplayStyle.None;
                if (slow) _slowGpuNotice.text = SlowGpuText(_app.Scheduler.SlowGpuMs);
            }
            _barTimeScale.text = $"{clock.TimeScale:F0}x";
            _timeScale.Sync(Mathf.Log10(clock.TimeScale));
            _playTextButton.SetEnabled(!clock.Playing && !spinningUp);
            _pauseTextButton.SetEnabled(clock.Playing);
            _playButton.SetEnabled(!spinningUp);
            _playButton.EnableInClassList("fc-time-play--on", clock.Playing);
            _playIcon.Set(clock.Playing ? UiIcon.Pause : UiIcon.Play, clock.Playing ? UiStyle.Wind : spinningUp ? UiStyle.Off : UiStyle.Text);
        }

        UnitSystem _unitsShown = Units.System;

        /// <summary>The date of a day of the run, from the day of the year of the Scenario: "Jul 6".</summary>
        public string DateText(int day)
        {
            int dayOfYear = _app != null && _app.Scenario != null && _app.Scenario.Data != null ? _app.Scenario.Data.dayOfYear : 1;
            // A year of 365 days, as the Weather Model has.
            int index = ((dayOfYear - 1 + day - 1) % 365 + 365) % 365;
            return new DateTime(2001, 1, 1).AddDays(index).ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>The unit and the range of an Overlay in the Unit System, for the legend.</summary>
        public static void LegendUnits(OverlayInfo overlay, ref string unit, ref string range)
        {
            if (Units.IsSI || overlay == null) return;
            switch (overlay.Name)
            {
                case "Surface wind": unit = Units.WindSpeedUnit; range = $"0 to {Units.WindSpeedValue(20.0):F0}"; break;
                case "Rate of spread": unit = Units.RateOfSpreadUnit; range = $"{Units.RateOfSpreadValue(0.001):F1} to {Units.RateOfSpreadValue(5.0):F0}, logarithmic"; break;
                case "Flame length": unit = Units.LengthUnit; range = $"0 to {Units.LengthValue(20.0):F0}"; break;
                case "Air temperature":
                    unit = Units.TemperatureUnit;
                    string[] ends = range.Split(new[] { " to " }, StringSplitOptions.None);
                    if (ends.Length == 2 && double.TryParse(ends[0], out double low) && double.TryParse(ends[1], out double high))
                        range = $"{Units.TemperatureValue(low):F0} to {Units.TemperatureValue(high):F0}";
                    break;
            }
        }

        void Update()
        {
            if (_app == null || _panel == null) return;
            if (_unitsShown != Units.System)
            {
                // The sliders and the legend show their values in the Unit System.
                _unitsShown = Units.System;
                foreach (UiSlider slider in _panel.Query<UiSlider>().Build()) slider.Reformat();
                RefreshLegend();
            }
            var keyboard = UnityEngine.InputSystem.Keyboard.current;
            if (keyboard != null && _help != null)
            {
                if (keyboard.f1Key.wasPressedThisFrame) SetHelpOpen(!HelpOpen);
                else if (HelpOpen && keyboard.escapeKey.wasPressedThisFrame) SetHelpOpen(false);
                else if (HelpOpen && keyboard.pageDownKey.wasPressedThisFrame) _help.ScrollPages(1f);
                else if (HelpOpen && keyboard.pageUpKey.wasPressedThisFrame) _help.ScrollPages(-1f);
            }
            var mouse = UnityEngine.InputSystem.Mouse.current;
            if (mouse != null && HelpOpen)
            {
                // One wheel notch reports 120 on Windows and 1 on some other platforms.
                float rawScroll = mouse.scroll.ReadValue().y;
                var root = _document.rootVisualElement;
                if (rawScroll != 0f && root.panel != null)
                {
                    Vector2 pointer = mouse.position.ReadValue();
                    Vector2 at = RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(pointer.x, Screen.height - pointer.y));
                    _help.Wheel(at, Mathf.Sign(rawScroll) * Mathf.Clamp(Mathf.Abs(rawScroll) / 120f, 1f, 3f));
                }
            }
            // The Sim Clock, the tools, and the weather can change outside the Control Panel, so the readouts refresh in each frame.
            RefreshTime();
            RefreshWeather();
            _igniteTool.SetValueWithoutNotify(_app.IgniteToolOn);
            _igniteSwitch.SetValueWithoutNotify(_app.IgniteToolOn);
            bool orbit = _camera != null && _camera.AutoOrbit;
            _orbitTool.SetValueWithoutNotify(orbit);
            _orbitSwitch.SetValueWithoutNotify(orbit);
            if (_camera != null) _orbitPeriod.Sync(_camera.OrbitPeriodHours);
            // The demo run selects an Overlay outside the Control Panel.
            string selected = _app.Overlays.Selected != null ? _app.Overlays.Selected.Name : Overlays.NoneName;
            _overlayList.SetValueWithoutNotify(selected);
            if (_legendOverlay != MainOverlayKey) RefreshLegend();
            if (_arrivalEnd != null) _arrivalEnd.text = ArrivalEndText();
            PlaceLegend();
            if (_tools != null)
                foreach (var (tool, toggle) in _toolToggles) toggle.SetValueWithoutNotify(_tools.ActiveTool == tool);
            if (_unitSwitch != null) _unitSwitch.SetValueWithoutNotify(!Units.IsSI);
            if (_fuelSmoothing != null)
            {
                // The slider is off while the Ground Image covers the fuel colors.
                bool effect = FuelSmoothingHasEffect;
                if (_fuelSmoothing.enabledSelf != effect)
                {
                    _fuelSmoothing.SetEnabled(effect);
                    _fuelSmoothing.style.opacity = effect ? 1f : 0.4f;
                }
            }
            if (_suppression != null && _suppression.Ui != null)
                foreach (var (tool, toggle) in _orderToggles)
                {
                    toggle.SetValueWithoutNotify(_suppression.Ui.Tool == tool);
                    // The Order tools need a Resource, so they are on show in Lesson Mode only (decision D53).
                    DisplayStyle show = tool == OrderTool.FuelBreak || _app.LessonMode ? DisplayStyle.Flex : DisplayStyle.None;
                    if (toggle.style.display != show) toggle.style.display = show;
                }
            if (_probeTool != null) _probeTool.SetValueWithoutNotify(_probes.ToolOn);
            if (_lessonSwitch != null) _lessonSwitch.SetValueWithoutNotify(_app.LessonMode);
            RefreshSnapshotStatus();
            if (_demoButton != null && _demo != null) _demoButton.Text = _demo.Running ? "Stop demo run (F5)" : "Start demo run (F5)";
        }

        void RefreshScenario()
        {
            if (_app == null || _scenarioStatus == null) return;
            RefreshTime();
            RefreshRecord();
            if (_app.LastError != null)
            {
                _scenarioStatus.text = _app.LastError;
                _scenarioStatus.AddToClassList("fc-error");
                return;
            }
            _scenarioStatus.RemoveFromClassList("fc-error");
            if (_startDay != null && _app.Scenario != null)
            {
                // The sliders show the start that the next reset gives.
                _startDay.Sync(_app.StartDay ?? _app.ScenarioStartDay);
                _startHour.Sync(_app.StartHour ?? _app.ScenarioStartHour);
                _startNote.text = _app.StartIsPending
                    ? $"The next run starts on {DayOfYearText(_app.StartDay ?? _app.ScenarioStartDay)} at {HourText(_app.StartHour ?? _app.ScenarioStartHour)}. Select Reset to start it."
                    : "A change of the start date or the start time takes effect at the next Reset.";
            }
            if (_app.Scenario == null)
            {
                _scenarioStatus.text = "No Scenario is loaded.";
                return;
            }
            var s = _app.Scenario;
            _scenarioList.SetValueWithoutNotify(s.Id);
            _scenarioStatus.text =
                $"{s.Id}: {s.Grid.FireCells} x {s.Grid.FireCells} cells, elevation {s.MinElevation:F0} m to {s.MaxElevation:F0} m. " +
                $"Loaded in {_app.LastLoadSeconds:F2} s.";
        }

        void RefreshMode()
        {
            if (_modeButton == null) return;
            var mode = _camera != null ? _camera.CurrentMode : CameraRig.Mode.Orbit;
            _modeButton.Text = mode == CameraRig.Mode.Orbit ? "Camera mode: Orbit" : "Camera mode: Fly";
        }
    }
}
