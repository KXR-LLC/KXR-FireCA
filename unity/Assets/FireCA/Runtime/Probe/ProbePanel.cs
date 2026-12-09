using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using UnityEngine.UIElements;

namespace FireCA
{
    /// <summary>
    /// The Probe Panel: the present values at the selected Probe, with the reasons (docs/06-instruction-tools.md).
    /// The panel sits at the left edge of the screen, under the Tool Bar.
    /// </summary>
    sealed class ProbePanelUi
    {
        public readonly VisualElement Root;
        readonly Probes _probes;
        readonly VisualElement[] _chips = new VisualElement[Probes.MaxProbes];
        readonly Label _position, _elevation, _slope, _aspect, _fuel, _depth, _extinction;
        readonly Label _m1, _m10, _m100, _live, _treatment, _air, _humidity, _insolation, _wind, _midflame;
        readonly Label _r0, _head, _headDirection, _flame, _reaction, _class, _classMeaning, _notBurn, _mismatch, _state, _arrival, _budgetText;
        readonly VisualElement _behavior;
        readonly BudgetBar _budget;
        readonly ProbeCompass _compass;

        public bool Visible => Root.style.display == DisplayStyle.Flex;
        /// <summary>True after the user closed the panel. The Probes stay in place (decision D41).</summary>
        public bool Closed { get; private set; }

        /// <summary>Opens the panel, or closes it until the user opens it again. The panel shows only with a Probe.</summary>
        public void SetOpen(bool open)
        {
            Closed = !open;
            Root.style.display = _probes.Count > 0 && !Closed ? DisplayStyle.Flex : DisplayStyle.None;
        }

        public ProbePanelUi(Probes probes)
        {
            _probes = probes;
            Root = UiStyle.Box("fc-card", "fc-probe-panel");
            Root.name = "probe-panel";
            Root.style.display = DisplayStyle.None;
            UiSlide.Attach(Root, false);

            var head = UiStyle.Row("fc-between", "fc-probe-head");
            var chips = UiStyle.Row();
            chips.Add(UiStyle.Text_("PROBE", "fc-caps"));
            for (int k = 0; k < Probes.MaxProbes; k++)
            {
                int index = k;
                var chip = UiStyle.Box("fc-probe-chip");
                chip.name = "probe-chip-" + "ABCD".Substring(k, 1);
                var letter = UiStyle.Text_("ABCD".Substring(k, 1), "fc-bold");
                letter.pickingMode = PickingMode.Ignore;
                chip.Add(letter);
                chip.AddManipulator(new Clickable(() => { if (_probes.Slots[index] != null) _probes.Select(_probes.Slots[index]); }));
                _chips[k] = chip;
                chips.Add(chip);
            }
            head.Add(chips);
            var graph = new UiButton("Graphs", () => _probes.SetGraphOpen(!_probes.GraphOpen)) { name = "probe-graph-button" };
            graph.AddToClassList("fc-button--small");
            var buttons = UiStyle.Row();
            buttons.Add(graph);
            var close = UiStyle.Box("fc-close");
            close.name = "probe-panel-close";
            close.style.marginLeft = 4;
            close.Add(new UiIcon(UiIcon.Close, 20f, UiStyle.DimText));
            close.AddManipulator(new Clickable(() => _probes.SetPanelOpen(false)));
            buttons.Add(close);
            head.Add(buttons);
            Root.Add(head);

            var body = UiStyle.Box("fc-probe-body");
            Root.Add(body);

            body.Add(UiStyle.Caption("Place"));
            _position = UiStyle.Readout(body, "Position");
            _elevation = UiStyle.Readout(body, "Elevation");
            _slope = UiStyle.Readout(body, "Slope");
            _aspect = UiStyle.Readout(body, "Aspect");

            Group(body, "Fuel");
            _fuel = UiStyle.Readout(body, "Fuel model");
            _depth = UiStyle.Readout(body, "Fuel bed depth");
            _extinction = UiStyle.Readout(body, "Dead moisture of extinction");

            Group(body, "Moisture");
            _m1 = UiStyle.Readout(body, "1-h fuel moisture");
            _m10 = UiStyle.Readout(body, "10-h fuel moisture");
            _m100 = UiStyle.Readout(body, "100-h fuel moisture");
            _live = UiStyle.Readout(body, "Live fuel moisture");
            _treatment = UiStyle.Readout(body, "Treatment");

            Group(body, "Weather");
            _air = UiStyle.Readout(body, "Air temperature");
            _humidity = UiStyle.Readout(body, "Relative humidity");
            _insolation = UiStyle.Readout(body, "Insolation");

            Group(body, "Wind");
            _wind = UiStyle.Readout(body, "Surface Wind at 6.1 m");
            _midflame = UiStyle.Readout(body, "Midflame wind");

            Group(body, "Fire behavior");
            _notBurn = UiStyle.Text_("", "fc-bold", "fc-probe-note");
            body.Add(_notBurn);
            _behavior = new VisualElement();
            body.Add(_behavior);
            _r0 = UiStyle.Readout(_behavior, "No-wind rate of spread");
            _head = UiStyle.Readout(_behavior, "Head rate of spread", true);
            _headDirection = UiStyle.Readout(_behavior, "Head direction");
            // The values are of this one cell, and do not depend on the place of the fire (decision D47).
            UiTip.Set(_r0.parent, "The rate of spread that the fuel of this cell gives on flat ground with no wind.");
            UiTip.Set(_head.parent, "The rate of spread that a fire head has in this cell now, from the fuel, the moisture, the wind, and the slope of the cell. The value does not depend on the place of the fire.");
            UiTip.Set(_headDirection.parent, "The direction of the fastest spread in this cell, from the wind and the slope.");
            _flame = UiStyle.Readout(_behavior, "Flame length", true);
            _reaction = UiStyle.Readout(_behavior, "Reaction intensity");
            _class = UiStyle.Readout(_behavior, "Fire behavior class");
            _classMeaning = UiStyle.Text_("", "fc-help");
            _behavior.Add(_classMeaning);
            _mismatch = UiStyle.Text_("model mismatch", "fc-bold", "fc-error", "fc-probe-note");
            _mismatch.name = "probe-mismatch";
            _behavior.Add(_mismatch);
            var reasons = UiStyle.Row("fc-probe-reasons");
            var budgetColumn = UiStyle.Box("fc-probe-budget");
            budgetColumn.Add(UiStyle.Text_("Spread budget", "fc-dim", "fc-small"));
            _budget = new BudgetBar();
            budgetColumn.Add(_budget);
            _budgetText = UiStyle.Text_("", "fc-mono", "fc-small");
            budgetColumn.Add(_budgetText);
            reasons.Add(budgetColumn);
            _compass = new ProbeCompass(72f);
            reasons.Add(_compass);
            _behavior.Add(reasons);
            _behavior.Add(UiStyle.Text_("Compass: wind in blue, upslope in white, head in orange.", "fc-help"));

            Group(body, "State");
            _state = UiStyle.Readout(body, "State");
            _arrival = UiStyle.Readout(body, "Arrival Time");
        }

        static void Group(VisualElement body, string title)
        {
            body.Add(UiStyle.Box("fc-probe-gap"));
            body.Add(UiStyle.Caption(title));
        }

        public void Refresh(Probe selected)
        {
            Root.style.display = _probes.Count > 0 && !Closed ? DisplayStyle.Flex : DisplayStyle.None;
            for (int k = 0; k < Probes.MaxProbes; k++)
            {
                Probe p = _probes.Slots[k];
                Color color = Probes.Colors[k];
                _chips[k].style.backgroundColor = p != null && p == selected ? color : new Color(0f, 0f, 0f, 0f);
                _chips[k].style.borderLeftColor = _chips[k].style.borderRightColor = _chips[k].style.borderTopColor = _chips[k].style.borderBottomColor =
                    p != null ? color : UiStyle.Line;
                _chips[k].Q<Label>().style.color = p == null ? UiStyle.Off : p == selected ? UiStyle.Night : color;
            }
            if (selected == null) return;

            ScenarioFiles scenario = FireCAApp.Instance != null ? FireCAApp.Instance.Scenario : null;
            _position.text = scenario != null && scenario.Data != null
                ? scenario.Data.PositionText(selected.World.x, selected.World.y)
                : $"East {selected.World.x:F0} m   North {selected.World.y:F0} m";
            ProbeReading r = selected.Reading;
            if (r == null)
            {
                foreach (Label label in new[] { _elevation, _slope, _aspect, _fuel, _depth, _extinction, _m1, _m10, _m100, _live, _air, _humidity,
                    _insolation, _wind, _midflame, _state, _arrival }) label.text = "--";
                _treatment.text = "none";
                _behavior.style.display = DisplayStyle.None;
                _notBurn.style.display = DisplayStyle.None;
                return;
            }
            ProbeValues v = r.Values;
            _elevation.text = Units.Elevation(v.ElevationM);
            _slope.text = $"{r.SlopePct:F0} %";
            _aspect.text = r.SlopePct < 0.5 ? "flat" : UiStyle.CompassPoint((float)r.AspectDeg);
            _fuel.text = $"{v.FuelCode}, {r.FuelName}";
            _depth.text = r.Burnable ? Units.Length(r.FuelDepthM) : "--";
            _extinction.text = r.Burnable ? $"{r.MxDeadPct:F0} %" : "--";
            _m1.text = $"{v.M1 * 100f:F1} %";
            _m10.text = $"{v.M10 * 100f:F1} %";
            _m100.text = $"{v.M100 * 100f:F1} %";
            _live.text = $"{v.MLive * 100f:F0} %";
            _treatment.text = r.TreatmentText;
            _air.text = Units.Temperature(v.AirTempC);
            _humidity.text = $"{v.RhPct:F0} %";
            _insolation.text = $"{v.InsolationWm2:F0} W/m2, {(r.Sunlit ? "sun" : "shade")}";
            _wind.text = r.WindSpeedMps < 0.05
                ? "calm"
                : $"{Units.WindSpeed(r.WindSpeedMps)} from {r.WindFromDeg:F0} deg ({UiStyle.CompassPoint((float)r.WindFromDeg)})";
            _midflame.text = r.Burnable ? Units.WindSpeed(r.MidflameMps) : "--";

            _behavior.style.display = r.Burnable ? DisplayStyle.Flex : DisplayStyle.None;
            _notBurn.style.display = r.Burnable ? DisplayStyle.None : DisplayStyle.Flex;
            if (!r.Burnable) _notBurn.text = $"does not burn: {r.NotBurnReason}";
            else
            {
                _r0.text = Units.RateOfSpread(r.R0Mps);
                _head.text = Units.RateOfSpread(r.HeadRosMps);
                _headDirection.text = r.HeadRosMps > 0.0 && (r.BudgetWindMps + r.BudgetSlopeMps) > 0.0
                    ? $"toward {r.HeadDeg:F0} deg ({UiStyle.CompassPoint((float)r.HeadDeg)})"
                    : "none";
                _flame.text = Units.FlameLength(r.FlameLengthM);
                _reaction.text = $"{r.ReactionKwM2:F0} kW/m2";
                _class.text = r.Class.ToString();
                _classMeaning.text = ProbeModel.ClassMeaning(r.Class);
                _mismatch.style.display = r.ModelMismatch ? DisplayStyle.Flex : DisplayStyle.None;
                _budget.Set(r.BudgetNoWindMps, r.BudgetWindMps, r.BudgetSlopeMps);
                _budgetText.text = $"no wind {Units.RateOfSpread(r.BudgetNoWindMps)}\nwind +{Units.RateOfSpread(r.BudgetWindMps)}\nslope +{Units.RateOfSpread(r.BudgetSlopeMps)}";
                bool hasHead = r.HeadRosMps > 0.0 && (r.BudgetWindMps + r.BudgetSlopeMps) > 0.0;
                _compass.Set(r.WindSpeedMps >= 0.05, (float)r.WindToDeg, r.SlopePct >= 0.5, (float)r.UpslopeDeg, hasHead, (float)r.HeadDeg);
            }
            _state.text = ProbeModel.StateName(r.State);
            _arrival.text = r.Ignited ? Annotation.ClockTime(_probes.App.Clock, v.ArrivalS) : "not ignited";
        }
    }

    /// <summary>The spread budget bar: the no-wind rate, the part that the wind adds, and the part that the slope adds.</summary>
    sealed class BudgetBar : VisualElement
    {
        double _noWind, _wind, _slope;

        public BudgetBar()
        {
            pickingMode = PickingMode.Ignore;
            AddToClassList("fc-budget-bar");
            generateVisualContent += Draw;
        }

        public void Set(double noWind, double wind, double slope)
        {
            if (Math.Abs(noWind - _noWind) + Math.Abs(wind - _wind) + Math.Abs(slope - _slope) < 1e-7) return;
            _noWind = noWind; _wind = wind; _slope = slope;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            float width = contentRect.width, height = contentRect.height;
            double total = _noWind + _wind + _slope;
            if (width <= 0f || total <= 0.0) return;
            var painter = context.painter2D;
            float x = 0f;
            Segment(painter, ref x, (float)(_noWind / total) * width, height, UiStyle.DimText);
            Segment(painter, ref x, (float)(_wind / total) * width, height, UiStyle.Wind);
            Segment(painter, ref x, (float)(_slope / total) * width, height, UiStyle.Fire);
        }

        static void Segment(Painter2D painter, ref float x, float width, float height, Color color)
        {
            if (width > 0.25f)
            {
                painter.fillColor = color;
                painter.BeginPath();
                painter.MoveTo(new Vector2(x, 0f));
                painter.LineTo(new Vector2(x + width, 0f));
                painter.LineTo(new Vector2(x + width, height));
                painter.LineTo(new Vector2(x, height));
                painter.ClosePath();
                painter.Fill();
            }
            x += width;
        }
    }

    /// <summary>The compass of the Probe Panel. North is up. The arrows show where the wind goes, the upslope direction, and the head direction.</summary>
    sealed class ProbeCompass : VisualElement
    {
        bool _hasWind, _hasSlope, _hasHead;
        float _wind, _slope, _head;

        public ProbeCompass(float sizePx)
        {
            pickingMode = PickingMode.Ignore;
            style.width = sizePx;
            style.height = sizePx;
            style.flexShrink = 0;
            generateVisualContent += Draw;
        }

        public void Set(bool hasWind, float windToDeg, bool hasSlope, float upslopeDeg, bool hasHead, float headDeg)
        {
            _hasWind = hasWind; _wind = windToDeg;
            _hasSlope = hasSlope; _slope = upslopeDeg;
            _hasHead = hasHead; _head = headDeg;
            MarkDirtyRepaint();
        }

        void Draw(MeshGenerationContext context)
        {
            float size = contentRect.width;
            if (size <= 0f) return;
            var painter = context.painter2D;
            Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
            float radius = size * 0.5f - 3f;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;
            painter.strokeColor = UiStyle.Line;
            painter.lineWidth = 1.5f;
            painter.BeginPath();
            painter.Arc(center, radius, 0f, 360f);
            painter.Stroke();
            painter.strokeColor = UiStyle.DimText;
            painter.BeginPath();
            painter.MoveTo(center + Direction(0f) * radius);
            painter.LineTo(center + Direction(0f) * (radius - 7f));
            painter.Stroke();
            if (_hasSlope) Arrow(painter, center, _slope, radius * 0.62f, UiStyle.Text, 2f);
            if (_hasWind) Arrow(painter, center, _wind, radius * 0.78f, UiStyle.Wind, 2f);
            if (_hasHead) Arrow(painter, center, _head, radius * 0.94f, UiStyle.Fire, 2.5f);
        }

        static void Arrow(Painter2D painter, Vector2 center, float degrees, float reach, Color color, float width)
        {
            Vector2 d = Direction(degrees), side = new Vector2(-d.y, d.x);
            Vector2 tip = center + d * reach;
            painter.strokeColor = color;
            painter.lineWidth = width;
            painter.BeginPath();
            painter.MoveTo(center);
            painter.LineTo(tip);
            painter.MoveTo(tip - d * 7f + side * 5f);
            painter.LineTo(tip);
            painter.LineTo(tip - d * 7f - side * 5f);
            painter.Stroke();
        }

        static Vector2 Direction(float degrees)
        {
            float a = degrees * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
        }
    }

    /// <summary>
    /// The Graph Panel: three strip charts of the samples of the Probes, with one shared time axis. The panel sits
    /// at the bottom of the screen, to the left of the Inset, and is closed at startup.
    /// </summary>
    sealed class GraphPanelUi
    {
        public static readonly string[] SpanNames = { "1 h", "6 h", "24 h" };
        static readonly double[] SpanSeconds = { 3600.0, 6.0 * 3600.0, 24.0 * 3600.0 };

        public readonly VisualElement Root;
        readonly Probes _probes;
        readonly FireCAApp _app;
        readonly StripChart[] _charts = new StripChart[3];
        readonly Label[] _high = new Label[3], _low = new Label[3];
        readonly Label[] _times = new Label[3];
        readonly Label _path;
        readonly MapView _view;
        int _span = 1;
        float _right = -1f, _left = -1f;
        bool _dirty = true;
        float _sinceRepaint;
        double _drawMs;

        public bool Open => Root.style.display == DisplayStyle.Flex;

        public GraphPanelUi(Probes probes, FireCAApp app)
        {
            _probes = probes;
            _app = app;
            _view = UnityEngine.Object.FindFirstObjectByType<MapView>();
            Root = UiStyle.Box("fc-card", "fc-graph-panel");
            Root.name = "graph-panel";
            Root.style.display = DisplayStyle.None;

            var head = UiStyle.Row("fc-between", "fc-graph-head");
            head.Add(UiStyle.Text_("Graph Panel", "fc-bold"));
            var controls = UiStyle.Row();
            _path = UiStyle.Text_("", "fc-help", "fc-graph-path");
            _path.name = "graph-path";
            controls.Add(_path);
            var span = new UiSelect(new List<string>(SpanNames), _span, index => { _span = index; MarkChanged(); }) { name = "graph-span" };
            span.AddToClassList("fc-graph-span");
            controls.Add(span);
            var export = new UiButton("Export CSV", () =>
            {
                List<string> paths = _probes.ExportCsv();
                _path.text = paths.Count > 0 ? $"{paths.Count} files in {Probes.ExportFolder}" : "No Probe to export.";
            }) { name = "graph-export" };
            export.AddToClassList("fc-button--small");
            controls.Add(export);
            var close = UiStyle.Box("fc-close");
            close.Add(new UiIcon(UiIcon.Close, 20f, UiStyle.DimText));
            close.AddManipulator(new Clickable(() => SetOpen(false)));
            controls.Add(close);
            head.Add(controls);
            Root.Add(head);

            var defaults = new[] { ProbeVariable.WindSpeed, ProbeVariable.Moisture1h, ProbeVariable.HeadRateOfSpread };
            for (int k = 0; k < 3; k++)
            {
                int index = k;
                var row = UiStyle.Row("fc-graph-row");
                var side = UiStyle.Box("fc-graph-side");
                var variable = new UiSelect(new List<string>(Probes.VariableNames), (int)defaults[k], choice =>
                {
                    _charts[index].Variable = (ProbeVariable)choice;
                    MarkChanged();
                }) { name = "graph-variable-" + k };
                side.Add(variable);
                _high[k] = UiStyle.Text_("", "fc-mono", "fc-small", "fc-dim");
                _low[k] = UiStyle.Text_("", "fc-mono", "fc-small", "fc-dim");
                side.Add(_high[k]);
                side.Add(_low[k]);
                row.Add(side);
                _charts[k] = new StripChart(this) { Variable = defaults[k], name = "graph-chart-" + k };
                row.Add(_charts[k]);
                Root.Add(row);
            }

            var axis = UiStyle.Row("fc-between", "fc-graph-axis");
            for (int k = 0; k < 3; k++)
            {
                _times[k] = UiStyle.Text_("", "fc-mono", "fc-small", "fc-dim");
                axis.Add(_times[k]);
            }
            Root.Add(axis);
        }

        public void SetOpen(bool open)
        {
            Root.style.display = open ? DisplayStyle.Flex : DisplayStyle.None;
            MarkChanged();
        }

        public void MarkChanged() => _dirty = true;

        public double TakeDrawMs()
        {
            double ms = _drawMs;
            _drawMs = 0.0;
            return ms;
        }

        internal void AddDrawMs(double ms) => _drawMs += ms;

        /// <summary>The time span of the charts: it ends at the Sim Clock value.</summary>
        internal void Window(out double start, out double end)
        {
            end = _app.Clock.Seconds;
            start = end - SpanSeconds[_span];
        }

        internal IReadOnlyList<Probe> Slots => _probes.Slots;

        // Repaints the charts at most four times per second.
        public void Tick()
        {
            if (!Open) return;
            // The Graph Panel sits between the Probe Panel and the Inset.
            float right = _view != null ? Mathf.Round(_view.InsetScreenRect.width / _view.PixelsPerPanelUnit + 2f * MapView.InsetMargin) : 350f;
            float left = _probes.PanelVisible ? 372f : 16f;
            if (_right != right) { _right = right; Root.style.right = right; }
            if (_left != left) { _left = left; Root.style.left = left; }
            _sinceRepaint += Time.unscaledDeltaTime;
            if (!_dirty && _sinceRepaint < 1f) return;
            if (_sinceRepaint < Probes.UpdateIntervalS) return;
            _sinceRepaint = 0f;
            _dirty = false;
            Window(out double start, out double end);
            for (int k = 0; k < 3; k++)
            {
                _charts[k].UpdateRange(start, end);
                _high[k].text = _charts[k].HasData ? Probes.FormatValue(_charts[k].Variable, _charts[k].High) : "";
                _low[k].text = _charts[k].HasData ? Probes.FormatValue(_charts[k].Variable, _charts[k].Low) : "";
                _charts[k].MarkDirtyRepaint();
            }
            _times[0].text = Annotation.ClockTime(_app.Clock, start);
            _times[1].text = Annotation.ClockTime(_app.Clock, 0.5 * (start + end));
            _times[2].text = Annotation.ClockTime(_app.Clock, end);
        }
    }

    /// <summary>One strip chart of the Graph Panel: one line per Probe, and a vertical line at the Arrival Time of each Probe that has burned.</summary>
    sealed class StripChart : VisualElement
    {
        readonly GraphPanelUi _panel;
        readonly Stopwatch _watch = new Stopwatch();
        double _start, _end;

        public ProbeVariable Variable;
        public float Low, High;
        public bool HasData;

        public StripChart(GraphPanelUi panel)
        {
            _panel = panel;
            pickingMode = PickingMode.Ignore;
            AddToClassList("fc-graph-chart");
            generateVisualContent += Draw;
        }

        /// <summary>Finds the lowest and the highest sample value in the time span.</summary>
        public void UpdateRange(double start, double end)
        {
            _start = start;
            _end = end;
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            foreach (Probe p in _panel.Slots)
            {
                if (p == null) continue;
                List<ProbeSample> samples = p.Samples;
                for (int k = FirstIndex(samples, start); k < samples.Count; k++)
                {
                    float value = Probes.SampleValue(samples[k], Variable);
                    if (value < low) low = value;
                    if (value > high) high = value;
                }
            }
            HasData = low <= high;
            if (!HasData) { low = 0f; high = 1f; }
            if (high - low < 1e-4f * Mathf.Max(1f, Mathf.Abs(high))) { high += 0.5f; low -= 0.5f; }
            Low = low;
            High = high;
        }

        // The samples are in the order of time, one each 60 seconds.
        static int FirstIndex(List<ProbeSample> samples, double start)
        {
            int lo = 0, hi = samples.Count;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (samples[mid].TimeS < start) lo = mid + 1; else hi = mid;
            }
            return lo;
        }

        void Draw(MeshGenerationContext context)
        {
            _watch.Restart();
            float width = contentRect.width, height = contentRect.height;
            if (width > 4f && height > 4f && _end > _start)
            {
                var painter = context.painter2D;
                painter.lineJoin = LineJoin.Round;
                painter.lineCap = LineCap.Round;
                // The grid: the middle line and the frame.
                painter.strokeColor = UiStyle.Line;
                painter.lineWidth = 1f;
                painter.BeginPath();
                painter.MoveTo(new Vector2(0f, height * 0.5f));
                painter.LineTo(new Vector2(width, height * 0.5f));
                painter.MoveTo(new Vector2(0f, height));
                painter.LineTo(new Vector2(width, height));
                painter.Stroke();

                double span = _end - _start;
                float range = Mathf.Max(High - Low, 1e-6f);
                foreach (Probe p in _panel.Slots)
                {
                    if (p == null) continue;
                    List<ProbeSample> samples = p.Samples;
                    int first = FirstIndex(samples, _start);
                    if (first < samples.Count)
                    {
                        painter.strokeColor = p.Color;
                        painter.lineWidth = 1.75f;
                        painter.BeginPath();
                        bool started = false;
                        float lastX = -10f;
                        for (int k = first; k < samples.Count; k++)
                        {
                            float x = (float)((samples[k].TimeS - _start) / span) * width;
                            // One point per 2 pixels keeps the cost of a long history low.
                            if (started && x - lastX < 2f && k < samples.Count - 1) continue;
                            float y = height - 2f - (Probes.SampleValue(samples[k], Variable) - Low) / range * (height - 4f);
                            if (started) painter.LineTo(new Vector2(x, y));
                            else painter.MoveTo(new Vector2(x, y));
                            started = true;
                            lastX = x;
                        }
                        painter.Stroke();
                    }
                    // The Arrival Time of a Probe that has burned.
                    if (p.Reading != null && p.Reading.Ignited && p.Reading.Values.ArrivalS >= _start && p.Reading.Values.ArrivalS <= _end)
                    {
                        float x = (float)((p.Reading.Values.ArrivalS - _start) / span) * width;
                        painter.strokeColor = new Color(p.Color.r, p.Color.g, p.Color.b, 0.7f);
                        painter.lineWidth = 1f;
                        painter.BeginPath();
                        painter.MoveTo(new Vector2(x, 0f));
                        painter.LineTo(new Vector2(x, height));
                        painter.Stroke();
                    }
                }
            }
            _panel.AddDrawMs(_watch.Elapsed.TotalMilliseconds);
        }
    }
}
