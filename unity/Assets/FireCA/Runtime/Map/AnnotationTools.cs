using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace FireCA
{
    public enum AnnotationTool { None, Distance, Path, Rectangle, Polygon, Freehand, FireSize, Prediction }

    /// <summary>
    /// The Annotation list, the six measurement tools, the prediction tool, the scoring, and the Score Card
    /// (docs/06-instruction-tools.md). The tools work while the Map View is the Main View.
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public sealed class AnnotationTools : MonoBehaviour
    {
        public const int TeamCount = 4;
        /// <summary>The user cannot edit a Prediction after the Sim Clock passes its creation time by more than this, s.</summary>
        public const double PredictionEditS = 60.0;
        public const float MinCustomHorizonMin = 5f, MaxCustomHorizonMin = 24f * 60f;
        public static readonly double[] HorizonChoicesS = { 600.0, 1800.0, 3600.0, 7200.0, 21600.0, 36000.0 };
        public static readonly string[] HorizonNames = { "10 min", "30 min", "1 h", "2 h", "6 h", "10 h", "Custom" };
        public static readonly Color[] TeamColors = { UiStyle.Hex(0xC77DFF), UiStyle.Hex(0x7BE07B), UiStyle.Hex(0xFFD23F), UiStyle.Hex(0xFF8FB1) };

        [SerializeField] ComputeShader annotationCompute;
        [SerializeField] Material lineMaterial;
        public ComputeShader AnnotationCompute { get => annotationCompute; set => annotationCompute = value; }
        public Material LineMaterial { get => lineMaterial; set => lineMaterial = value; }

        FireCAApp _app;
        MapView _view;
        CameraRig _rig;
        Probes _probes;
        Suppression _suppression;
        ComputeBuffer _polygonBuffer, _countBuffer;
        int _rasterize, _score, _perimeter;
        readonly List<Annotation> _items = new List<Annotation>();
        readonly List<List<Annotation>> _undo = new List<List<Annotation>>();
        readonly Dictionary<AnnotationKind, int> _nextId = new Dictionary<AnnotationKind, int>();
        readonly List<LineRenderer> _lines = new List<LineRenderer>();
        string _scenarioId;
        int _maskOwner = -1;

        // The state of the shape that the user draws now.
        bool _dragging, _movingCorner;
        int _cornerIndex;
        double _draftStartS;
        float _lastClickTime = -10f;
        Vector2 _lastClickPosition;

        public IReadOnlyList<Annotation> Items => _items;
        public Annotation Selected { get; private set; }
        public AnnotationTool ActiveTool { get; private set; }
        /// <summary>The points of the shape that the user draws now, as world positions (X, Z).</summary>
        public List<Vector2> Draft { get; } = new List<Vector2>();
        /// <summary>The world position (X, Z) under the pointer.</summary>
        public Vector2 PointerWorld { get; private set; }
        /// <summary>True when the draft has a line from its last point to the pointer.</summary>
        public bool DraftFollowsPointer => ActiveTool == AnnotationTool.Distance || ActiveTool == AnnotationTool.Path
            || ActiveTool == AnnotationTool.Rectangle || ActiveTool == AnnotationTool.Polygon;
        public Color DraftColor => ActiveTool == AnnotationTool.Prediction ? TeamColors[Team - 1] : UiStyle.Text;

        // ---- settings of the prediction tool ----

        /// <summary>The selected team, from 1 to 4.</summary>
        public int Team { get => _team; set => _team = Mathf.Clamp(value, 1, TeamCount); }
        int _team = 1;
        /// <summary>The time from the start of a drawing to the target time of the Prediction, s.</summary>
        public double HorizonS { get; set; } = 3600.0;
        /// <summary>When true, the Map View shows only the Prediction of the selected team.</summary>
        public bool HideOtherTeams { get; set; }
        /// <summary>When true, the Sim Clock pauses at the next target time.</summary>
        public bool PauseAtTarget { get; set; } = true;

        /// <summary>Raised after a change of the Annotation list.</summary>
        public event Action Changed;
        public event Action ToolChanged;

        /// <summary>The help text of the active tool, or an empty text.</summary>
        public string HelpText { get; private set; } = "";
        /// <summary>The text that the last "Copy" of the Score Card wrote to the clipboard.</summary>
        public string LastCopiedText { get; private set; }

        public static Color ColorOf(Annotation a) => a.IsPrediction ? TeamColors[Mathf.Clamp(a.Team, 1, TeamCount) - 1] : UiStyle.Text;

        /// <summary>True when the Map View draws the Annotation.</summary>
        public bool IsShown(Annotation a) => a.Visible && !(HideOtherTeams && a.IsPrediction && a.Team != Team);

        /// <summary>True when the user can no longer edit the Prediction.</summary>
        public bool IsLocked(Annotation a) => a.IsPrediction && _app != null && _app.Clock.Seconds > a.CreatedS + PredictionEditS;

        void Start()
        {
            _app = FireCAApp.Instance;
            _view = FindFirstObjectByType<MapView>();
            _rig = FindFirstObjectByType<CameraRig>();
            _probes = FindFirstObjectByType<Probes>();
            if (annotationCompute != null)
            {
                _polygonBuffer = new ComputeBuffer(Measure.MaxFreehandPoints, 2 * sizeof(float), ComputeBufferType.Structured);
                _countBuffer = new ComputeBuffer(8, sizeof(uint), ComputeBufferType.Structured);
                _rasterize = annotationCompute.FindKernel("RasterizeKernel");
                _score = annotationCompute.FindKernel("ScoreKernel");
                _perimeter = annotationCompute.FindKernel("PerimeterKernel");
            }
            if (_app != null) _app.ScenarioChanged += OnScenarioChanged;
            if (_view != null) _view.Changed += OnViewChanged;
            Units.Changed += OnUnitsChanged;
            BuildUi();
            OnScenarioChanged();
        }

        void OnDestroy()
        {
            if (_app != null) _app.ScenarioChanged -= OnScenarioChanged;
            if (_view != null) _view.Changed -= OnViewChanged;
            Units.Changed -= OnUnitsChanged;
            _polygonBuffer?.Release();
            _countBuffer?.Release();
        }

        void OnUnitsChanged()
        {
            RefreshScoreCard();
            Changed?.Invoke();
        }

        void OnViewChanged()
        {
            // The tools work only while the Map View is the Main View.
            if (_view != null && !_view.MapIsMain) SetTool(AnnotationTool.None);
            ApplyScoreFill();
        }

        // A new Scenario removes every Annotation. A reset of the same Scenario keeps the Measurements.
        void OnScenarioChanged()
        {
            if (_app == null || _app.Scenario == null) return;
            bool sameScenario = _scenarioId == _app.Scenario.Id;
            _scenarioId = _app.Scenario.Id;
            if (sameScenario) _items.RemoveAll(a => a.IsPrediction);
            else _items.Clear();
            _undo.Clear();
            Draft.Clear();
            Selected = null;
            _maskOwner = -1;
            CloseScoreCard();
            NotifyChanged();
        }

        // ---- tools ----

        public void SetTool(AnnotationTool tool)
        {
            if (tool != AnnotationTool.None && (_view == null || !_view.MapIsMain)) tool = AnnotationTool.None;
            if (tool == ActiveTool) return;
            ActiveTool = tool;
            Draft.Clear();
            _dragging = false;
            if (tool != AnnotationTool.None)
            {
                Selected = null;
                if (_app != null) _app.IgniteToolOn = false;
                if (_probes != null) _probes.SetToolOn(false);
            }
            RefreshOptions();
            ToolChanged?.Invoke();
        }

        /// <summary>Stops the active tool: an Annotation tool, the ignite tool, or the orbit tool. The Escape key calls this.</summary>
        public void StopTools()
        {
            SetTool(AnnotationTool.None);
            if (_app != null) _app.IgniteToolOn = false;
            if (_rig != null) _rig.SetAutoOrbit(false);
            if (_probes != null) _probes.SetToolOn(false);
            if (_suppression != null && _suppression.Ui != null) _suppression.Ui.SetTool(OrderTool.None);
        }

        int NextId(AnnotationKind kind)
        {
            _nextId.TryGetValue(kind, out int last);
            _nextId[kind] = last + 1;
            return last + 1;
        }

        void PushUndo()
        {
            var copy = new List<Annotation>(_items.Count);
            foreach (Annotation a in _items) copy.Add(a.Clone());
            _undo.Add(copy);
            if (_undo.Count > 64) _undo.RemoveAt(0);
        }

        /// <summary>Takes back the last edit of the Annotation list. Returns false when no edit is left.</summary>
        public bool Undo()
        {
            if (_undo.Count == 0) return false;
            List<Annotation> before = _undo[_undo.Count - 1];
            _undo.RemoveAt(_undo.Count - 1);
            int selectedId = Selected != null ? Selected.Id : -1;
            AnnotationKind selectedKind = Selected != null ? Selected.Kind : AnnotationKind.Distance;
            _items.Clear();
            _items.AddRange(before);
            Selected = selectedId >= 0 ? _items.Find(a => a.Id == selectedId && a.Kind == selectedKind) : null;
            _maskOwner = -1;
            NotifyChanged();
            return true;
        }

        void NotifyChanged()
        {
            RebuildLines();
            RefreshScoreCard();
            Changed?.Invoke();
        }

        float Elevation(float x, float z) => _app.SampleElevation(x, z);

        /// <summary>Adds a Distance, a Path, a Rectangle, a Polygon, or a Freehand Measurement from world positions (X, Z).</summary>
        public Annotation AddMeasurement(AnnotationKind kind, IReadOnlyList<Vector2> points)
        {
            if (_app == null || _app.Scenario == null || kind == AnnotationKind.Prediction || kind == AnnotationKind.FireSize) return null;
            var list = kind == AnnotationKind.Freehand ? Measure.Simplify(points) : new List<Vector2>(points);
            int needed = kind == AnnotationKind.Polygon || kind == AnnotationKind.Freehand ? 3 : 2;
            if (list.Count < needed) return null;
            PushUndo();
            var a = new Annotation { Id = NextId(kind), Kind = kind, Points = list, CreatedS = _app.Clock.Seconds };
            Measure.Update(a, Elevation);
            _items.Add(a);
            NotifyChanged();
            return a;
        }

        /// <summary>
        /// The Fire size tool: the area and the perimeter of the ignited cells at the Sim Clock time. The area comes
        /// from the Block Stats texture. The perimeter is the count of border cell edges times 2 m.
        /// </summary>
        public Annotation AddFireSize(Vector2? labelAt = null)
        {
            if (_app == null || _app.Scenario == null || annotationCompute == null) return null;
            PushUndo();
            var a = new Annotation { Id = NextId(AnnotationKind.FireSize), Kind = AnnotationKind.FireSize, CreatedS = _app.Clock.Seconds };
            if (labelAt.HasValue) a.Points.Add(labelAt.Value);
            uint[] counts = RunCount(_perimeter, 0.0, 0.0, false);
            a.PerimeterM = counts[0] * (double)GridSpec.FireCellSizeM;
            a.AreaHa = _app.Spread.BurnedAreaHa;
            _items.Add(a);
            NotifyChanged();
            return a;
        }

        /// <summary>
        /// Adds a Prediction of a team: a closed shape and a target time of the Sim Clock value plus the horizon.
        /// A Prediction of the same team for the same target time is replaced.
        /// </summary>
        public Annotation AddPrediction(int team, IReadOnlyList<Vector2> points, double horizonS, double? createdS = null)
        {
            if (_app == null || _app.Scenario == null) return null;
            List<Vector2> list = Measure.Simplify(points);
            if (list.Count < 3) return null;
            double created = createdS ?? _app.Clock.Seconds;
            double target = created + horizonS;
            PushUndo();
            _items.RemoveAll(p => p.IsPrediction && p.Team == team && Math.Abs(p.TargetS - target) < 1.0);
            var a = new Annotation
            {
                Id = NextId(AnnotationKind.Prediction), Kind = AnnotationKind.Prediction, Points = list,
                CreatedS = created, TargetS = target, Team = Mathf.Clamp(team, 1, TeamCount),
            };
            Measure.Update(a, Elevation);
            _items.Add(a);
            NotifyChanged();
            return a;
        }

        public void Delete(Annotation a)
        {
            if (a == null || !_items.Contains(a)) return;
            PushUndo();
            _items.Remove(a);
            if (Selected == a) Selected = null;
            NotifyChanged();
        }

        public void DeleteAllMeasurements()
        {
            if (!_items.Exists(a => a.IsMeasurement)) return;
            PushUndo();
            _items.RemoveAll(a => a.IsMeasurement);
            if (Selected != null && Selected.IsMeasurement) Selected = null;
            NotifyChanged();
        }

        public void SetVisible(Annotation a, bool visible)
        {
            if (a == null || a.Visible == visible) return;
            a.Visible = visible;
            NotifyChanged();
        }

        public void Select(Annotation a) => Selected = a != null && _items.Contains(a) ? a : null;

        /// <summary>Moves one point of an Annotation. Returns false for a Prediction that the user can no longer edit.</summary>
        public bool MoveCorner(Annotation a, int index, Vector2 world, bool pushUndo = true)
        {
            if (a == null || index < 0 || index >= a.Points.Count || IsLocked(a) || a.Scored) return false;
            if (pushUndo) PushUndo();
            a.Points[index] = world;
            Measure.Update(a, Elevation);
            if (_maskOwner == a.Id) _maskOwner = -1;
            NotifyChanged();
            return true;
        }

        // ---- scoring ----

        void SetGridUniforms()
        {
            annotationCompute.SetInt("_FireGridSize", _app.Scenario.Grid.FireCells);
            annotationCompute.SetFloat("_FireCellSize", GridSpec.FireCellSizeM);
        }

        // Writes the mask of a closed shape to the Prediction mask texture.
        void Rasterize(Annotation a)
        {
            List<Vector2> points = a.Points;
            int count = Mathf.Min(points.Count, Measure.MaxFreehandPoints);
            var data = new Vector2[Measure.MaxFreehandPoints];
            Vector2 min = points[0], max = points[0];
            for (int k = 0; k < count; k++)
            {
                data[k] = points[k];
                min = Vector2.Min(min, points[k]);
                max = Vector2.Max(max, points[k]);
            }
            _polygonBuffer.SetData(data);
            SetGridUniforms();
            annotationCompute.SetInt("_PolygonCount", count);
            annotationCompute.SetVector("_PolygonBounds", new Vector4(min.x, min.y, max.x, max.y));
            annotationCompute.SetBuffer(_rasterize, "_Polygon", _polygonBuffer);
            annotationCompute.SetTexture(_rasterize, "_MaskOut", _app.Registry.Get(SimTextures.PredictionMask));
            int groups = (_app.Scenario.Grid.FireCells + 7) / 8;
            annotationCompute.Dispatch(_rasterize, groups, groups, 1);
            _maskOwner = a.Id;
        }

        uint[] RunCount(int kernel, double createdS, double targetS, bool withMask)
        {
            _countBuffer.SetData(new uint[8]);
            SetGridUniforms();
            annotationCompute.SetVector("_ScoreTimes", new Vector4((float)createdS, (float)targetS, (float)_app.Clock.Seconds, 0f));
            annotationCompute.SetTexture(kernel, "_ArrivalRead", _app.Registry.Get(SimTextures.ArrivalTime));
            if (withMask)
            {
                annotationCompute.SetTexture(kernel, "_Fuel", _app.Registry.Get(SimTextures.Fuel));
                annotationCompute.SetTexture(kernel, "_MaskRead", _app.Registry.Get(SimTextures.PredictionMask));
            }
            annotationCompute.SetBuffer(kernel, "_Counts", _countBuffer);
            int groups = (_app.Scenario.Grid.FireCells + 7) / 8;
            annotationCompute.Dispatch(kernel, groups, groups, 1);
            var counts = new uint[8];
            _countBuffer.GetData(counts);
            return counts;
        }

        /// <summary>
        /// Scores a Prediction against the Arrival Time at its target time. The Arrival Time holds the history of
        /// the fire, so the score is valid at any Sim Clock value at or after the target time.
        /// </summary>
        public PredictionScore ScorePrediction(Annotation a)
        {
            if (a == null || !a.IsPrediction || annotationCompute == null || _app == null || _app.Scenario == null) return default;
            Rasterize(a);
            uint[] c = RunCount(_score, a.CreatedS, a.TargetS, true);
            double cellHa = GridSpec.FireCellSizeM * GridSpec.FireCellSizeM / 10000.0;
            double hit = c[2], over = c[3], under = c[4];
            double total = hit + over + under;
            a.Score = new PredictionScore
            {
                // With no predicted growth and no actual growth, the score is 100.
                Score = total > 0.0 ? 100.0 * hit / total : 100.0,
                PredictedHa = c[0] * cellHa, ActualHa = c[1] * cellHa, HitHa = hit * cellHa, OverHa = over * cellHa, UnderHa = under * cellHa,
            };
            a.Scored = true;
            return a.Score;
        }

        // Scores each Prediction whose target time has come, and keeps the pause time of the Step Scheduler.
        void UpdateTargets()
        {
            double now = _app.Clock.Seconds;
            double next = double.PositiveInfinity, due = double.NaN;
            foreach (Annotation a in _items)
            {
                if (!a.IsPrediction || a.Scored) continue;
                if (a.TargetS <= now + 1.0e-6)
                {
                    ScorePrediction(a);
                    due = a.TargetS;
                }
                else next = Math.Min(next, a.TargetS);
            }
            if (_app.Scheduler != null) _app.Scheduler.PauseAtSeconds = PauseAtTarget ? next : double.PositiveInfinity;
            if (!double.IsNaN(due))
            {
                OpenScoreCard(due);
                Changed?.Invoke();
            }
        }

        // ---- Score Card ----

        VisualElement _scoreCard, _scoreRows, _options, _customRow, _helpCard;
        Label _scoreTitle, _helpLabel;
        UiSelect _teamList, _horizonList;
        UiSlider _customHorizon;
        Annotation _scoreSelected;

        public bool ScoreCardOpen => _scoreCard != null && _scoreCard.style.display == DisplayStyle.Flex;
        /// <summary>The target time of the Predictions on the Score Card, s.</summary>
        public double ScoreCardTargetS { get; private set; } = double.NaN;
        /// <summary>True after a Score Card was open, so the Annotations group can open it again.</summary>
        public bool HasScoreCard => !double.IsNaN(ScoreCardTargetS) && ScoreCardRows().Count > 0;

        /// <summary>The scored Predictions of the Score Card, with the highest score first.</summary>
        public List<Annotation> ScoreCardRows()
        {
            var rows = _items.FindAll(a => a.IsPrediction && a.Scored && Math.Abs(a.TargetS - ScoreCardTargetS) < 1.0);
            rows.Sort((x, y) => y.Score.Score.CompareTo(x.Score.Score));
            return rows;
        }

        public void OpenScoreCard(double targetS)
        {
            ScoreCardTargetS = targetS;
            List<Annotation> rows = ScoreCardRows();
            if (rows.Count == 0 || _scoreCard == null) return;
            if (_scoreSelected == null || !rows.Contains(_scoreSelected)) _scoreSelected = rows[0];
            _scoreCard.style.display = DisplayStyle.Flex;
            RefreshScoreCard();
            ApplyScoreFill();
        }

        /// <summary>Opens the last Score Card again.</summary>
        public void ReopenScoreCard()
        {
            if (HasScoreCard) OpenScoreCard(ScoreCardTargetS);
        }

        public void CloseScoreCard()
        {
            if (_scoreCard != null) _scoreCard.style.display = DisplayStyle.None;
            ApplyScoreFill();
        }

        /// <summary>The table of the Score Card as tab-separated text, in the Unit System.</summary>
        public string ScoreCardText()
        {
            var text = new StringBuilder("Team\tScore\tPredicted growth\tActual growth\tOver\tUnder\n");
            foreach (Annotation a in ScoreCardRows())
                text.Append($"Team {a.Team}\t{a.Score.Score:F0}\t{Units.Area(a.Score.PredictedHa)}\t{Units.Area(a.Score.ActualHa)}\t" +
                    $"{Units.Area(a.Score.OverHa)}\t{Units.Area(a.Score.UnderHa)}\n");
            return text.ToString();
        }

        // While the Score Card is open, the Map View fills the hit, over, and under cells of the selected team.
        void ApplyScoreFill()
        {
            if (_view == null) return;
            bool on = ScoreCardOpen && _view.MapIsMain && _scoreSelected != null && _items.Contains(_scoreSelected) && annotationCompute != null;
            if (on && _maskOwner != _scoreSelected.Id) Rasterize(_scoreSelected);
            _view.ScoreFillOn = on;
            if (!on) return;
            _view.ScoreFillColor = ColorOf(_scoreSelected);
            _view.ScoreFillCreatedS = _scoreSelected.CreatedS;
            _view.ScoreFillTargetS = _scoreSelected.TargetS;
        }

        void RefreshScoreCard()
        {
            if (_scoreRows == null || !ScoreCardOpen) return;
            List<Annotation> rows = ScoreCardRows();
            if (rows.Count == 0) { CloseScoreCard(); return; }
            if (_scoreSelected == null || !rows.Contains(_scoreSelected)) _scoreSelected = rows[0];
            _scoreTitle.text = $"Score Card, target time {Annotation.ClockTime(_app.Clock, ScoreCardTargetS)}";
            _scoreRows.Clear();
            _scoreRows.Add(ScoreRow(null, "Team", "Score", "Predicted", "Actual", "Over", "Under"));
            foreach (Annotation a in rows)
            {
                Annotation row = a;
                VisualElement line = ScoreRow(a, $"Team {a.Team}", a.Score.Score.ToString("F0"), Units.Area(a.Score.PredictedHa),
                    Units.Area(a.Score.ActualHa), Units.Area(a.Score.OverHa), Units.Area(a.Score.UnderHa));
                line.EnableInClassList("fc-score-row--on", a == _scoreSelected);
                line.AddManipulator(new Clickable(() => { _scoreSelected = row; RefreshScoreCard(); ApplyScoreFill(); }));
                _scoreRows.Add(line);
            }
        }

        static VisualElement ScoreRow(Annotation a, params string[] cells)
        {
            var row = UiStyle.Box("fc-score-row");
            if (a == null) row.AddToClassList("fc-score-row--head");
            for (int k = 0; k < cells.Length; k++)
            {
                var cell = UiStyle.Text_(cells[k], a == null ? "fc-caps" : k == 1 ? "fc-mono-bold" : "fc-mono", k == 0 ? "fc-score-team" : "fc-score-cell");
                cell.pickingMode = PickingMode.Ignore;
                if (a != null && k == 0) cell.style.color = ColorOf(a);
                row.Add(cell);
            }
            return row;
        }

        void BuildUi()
        {
            var document = FindFirstObjectByType<UIDocument>();
            if (document == null) return;
            VisualElement root = document.rootVisualElement;

            // The options of the prediction tool, under the Tool Bar.
            _options = UiStyle.Box("fc-card", "fc-tool-options");
            _options.name = "predict-options";
            _options.Add(UiStyle.Caption("Prediction"));
            var teams = new List<string>();
            for (int t = 1; t <= TeamCount; t++) teams.Add($"Team {t}");
            _teamList = new UiSelect(teams, Team - 1, index => Team = index + 1) { name = "predict-team" };
            _options.Add(_teamList);
            _horizonList = new UiSelect(new List<string>(HorizonNames), 2, index =>
            {
                bool custom = index >= HorizonChoicesS.Length;
                HorizonS = custom ? _customHorizon.Value * 60.0 : HorizonChoicesS[index];
                _customRow.style.display = custom ? DisplayStyle.Flex : DisplayStyle.None;
            }) { name = "predict-horizon" };
            _options.Add(_horizonList);
            _customRow = new VisualElement { name = "predict-custom" };
            _customHorizon = new UiSlider("Custom horizon", MinCustomHorizonMin, MaxCustomHorizonMin, 180f,
                v => v >= 60f ? $"{(int)v / 60} h {(int)v % 60:00} min" : $"{v:F0} min", v => HorizonS = v * 60.0, 5f);
            _customRow.Add(_customHorizon);
            _customRow.style.display = DisplayStyle.None;
            _options.Add(_customRow);
            _options.Add(new UiSwitch("Hide other teams", HideOtherTeams, on => HideOtherTeams = on) { name = "predict-hide" });
            _options.Add(new UiSwitch("Pause at target time", PauseAtTarget, on => PauseAtTarget = on) { name = "predict-pause" });
            _options.style.display = DisplayStyle.None;
            root.Add(_options);

            // The Score Card.
            _scoreCard = UiStyle.Box("fc-card", "fc-score-card");
            _scoreCard.name = "score-card";
            var head = UiStyle.Box("fc-panel-head");
            _scoreTitle = UiStyle.Text_("Score Card", "fc-bold", "fc-panel-title");
            head.Add(_scoreTitle);
            var close = UiStyle.Box("fc-close");
            close.Add(new UiIcon(UiIcon.Close, 20f, UiStyle.DimText));
            close.AddManipulator(new Clickable(CloseScoreCard));
            head.Add(close);
            _scoreCard.Add(head);
            _scoreRows = UiStyle.Box("fc-score-rows");
            _scoreCard.Add(_scoreRows);
            var foot = UiStyle.Box("fc-score-foot");
            foot.Add(UiStyle.Text_("Solid: hit. Hatch: predicted, did not burn. Dots: burned, not predicted. A click on a row selects the team.", "fc-help"));
            foot.Add(UiButton.RowOf(new UiButton("Copy", () =>
            {
                LastCopiedText = ScoreCardText();
                GUIUtility.systemCopyBuffer = LastCopiedText;
            }) { name = "score-copy" }));
            _scoreCard.Add(foot);
            _scoreCard.style.display = DisplayStyle.None;
            root.Add(_scoreCard);

            // One line of help text at the bottom center of the screen while a tool is active.
            _helpCard = UiStyle.Box("fc-card", "fc-help-line");
            _helpCard.name = "tool-help";
            _helpCard.pickingMode = PickingMode.Ignore;
            _helpLabel = UiStyle.Text_("");
            _helpLabel.pickingMode = PickingMode.Ignore;
            _helpCard.Add(_helpLabel);
            _helpCard.style.display = DisplayStyle.None;
            root.Add(_helpCard);
        }

        void RefreshOptions()
        {
            if (_options != null) _options.style.display = ActiveTool == AnnotationTool.Prediction ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // The options of the prediction tool sit to the right of the Probe Panel while the Probe Panel is on show.
        void PlaceOptions()
        {
            if (_options != null) _options.style.left = _probes != null && _probes.PanelVisible ? 372f : 16f;
        }

        void RefreshHelp()
        {
            string text = "";
            switch (ActiveTool)
            {
                case AnnotationTool.Distance: text = "Distance: click two points. Esc stops the tool."; break;
                case AnnotationTool.Path: text = "Path: click each point. A double click ends the line. Esc stops the tool."; break;
                case AnnotationTool.Rectangle: text = "Rectangle: click two opposite corners. Esc stops the tool."; break;
                case AnnotationTool.Polygon: text = "Polygon: click each corner. A click on the first corner or a double click closes the shape."; break;
                case AnnotationTool.Freehand: text = "Freehand: drag a shape. The tool closes the shape on release. Esc stops the tool."; break;
                case AnnotationTool.FireSize: text = "Fire size: click the map to read the area and the perimeter of the fire."; break;
                case AnnotationTool.Prediction:
                    text = $"Prediction: drag the area that Team {Team} expects to be burned at " +
                        $"{Annotation.ClockTime(_app.Clock, _app.Clock.Seconds + HorizonS)}. Esc stops the tool.";
                    break;
                default:
                    if (_suppression == null) _suppression = FindFirstObjectByType<Suppression>();
                    if (_suppression != null && _suppression.Ui != null && _suppression.Ui.HelpText.Length > 0) text = _suppression.Ui.HelpText;
                    else if (_app.IgniteToolOn) text = "Ignite: click the terrain to ignite the cells within 6 m. Esc stops the tool.";
                    else if (_probes != null && _probes.ToolOn)
                        text = _probes.Count < Probes.MaxProbes
                            ? "Probe: click the terrain to place the next Probe. A click on a pin selects the Probe. Esc stops the tool."
                            : "Probe: click the terrain to move the selected Probe. The Delete key removes the selected Probe.";
                    else if (_rig != null && _rig.AutoOrbit) text = "Orbit: the camera turns around the look-at point while the Sim Clock runs. Esc stops the tool.";
                    break;
            }
            HelpText = text;
            if (_helpCard == null) return;
            _helpCard.style.display = text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (_helpLabel.text != text) _helpLabel.text = text;
        }

        // ---- input ----

        void Update()
        {
            if (_app == null || _app.Scenario == null || _view == null) return;
            UpdateTargets();

            var keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.escapeKey.wasPressedThisFrame) StopTools();
                bool control = keyboard.leftCtrlKey.isPressed || keyboard.rightCtrlKey.isPressed;
                if (control && keyboard.zKey.wasPressedThisFrame) Undo();
                if (keyboard.deleteKey.wasPressedThisFrame && Selected != null) Delete(Selected);
                if (keyboard.enterKey.wasPressedThisFrame) CommitDraft();
            }
            RefreshHelp();
            PlaceOptions();
            UpdateLineWidths();

            var mouse = Mouse.current;
            if (!_view.MapIsMain || mouse == null) return;
            Vector2 pointer = mouse.position.ReadValue();
            bool blocked = (_app.PointerBlocked != null && _app.PointerBlocked(pointer))
                || (_view.InsetVisible && _view.InsetScreenRect.Contains(pointer));
            float extent = _app.Scenario.Grid.ExtentM;
            Vector2 world = _view.ScreenToWorld(pointer);
            PointerWorld = new Vector2(Mathf.Clamp(world.x, 0f, extent - 0.01f), Mathf.Clamp(world.y, 0f, extent - 0.01f));

            bool pressed = mouse.leftButton.wasPressedThisFrame && !blocked;
            bool doubleClick = false;
            if (pressed)
            {
                doubleClick = Time.unscaledTime - _lastClickTime < 0.35f && Vector2.Distance(pointer, _lastClickPosition) < 8f;
                _lastClickTime = doubleClick ? -10f : Time.unscaledTime;
                _lastClickPosition = pointer;
            }

            switch (ActiveTool)
            {
                case AnnotationTool.None:
                    bool orderTool = _suppression != null && _suppression.Ui != null && _suppression.Ui.Tool != OrderTool.None;
                    if (!_app.IgniteToolOn && !orderTool) UpdateSelection(mouse, pointer, pressed);
                    break;
                case AnnotationTool.Distance:
                case AnnotationTool.Rectangle:
                    if (pressed)
                    {
                        Draft.Add(PointerWorld);
                        if (Draft.Count == 2) CommitDraft();
                    }
                    break;
                case AnnotationTool.Path:
                case AnnotationTool.Polygon:
                    if (!pressed) break;
                    bool closes = ActiveTool == AnnotationTool.Polygon && Draft.Count >= 3
                        && Vector2.Distance(_view.WorldToScreen(Draft[0]), pointer) < 10f;
                    if (doubleClick || closes) CommitDraft();
                    else Draft.Add(PointerWorld);
                    break;
                case AnnotationTool.Freehand:
                case AnnotationTool.Prediction:
                    if (pressed)
                    {
                        _dragging = true;
                        _draftStartS = _app.Clock.Seconds;
                        Draft.Clear();
                        Draft.Add(PointerWorld);
                    }
                    else if (_dragging && mouse.leftButton.isPressed)
                    {
                        if (Vector2.Distance(Draft[Draft.Count - 1], PointerWorld) >= _view.MetersPerPixel) Draft.Add(PointerWorld);
                    }
                    else if (_dragging)
                    {
                        _dragging = false;
                        CommitDraft();
                    }
                    break;
                case AnnotationTool.FireSize:
                    if (pressed) AddFireSize(PointerWorld);
                    break;
            }
        }

        // Makes an Annotation from the draft.
        void CommitDraft()
        {
            if (Draft.Count == 0) return;
            var points = new List<Vector2>(Draft);
            Draft.Clear();
            switch (ActiveTool)
            {
                case AnnotationTool.Distance: AddMeasurement(AnnotationKind.Distance, points); break;
                case AnnotationTool.Path: AddMeasurement(AnnotationKind.Path, points); break;
                case AnnotationTool.Rectangle: AddMeasurement(AnnotationKind.Rectangle, points); break;
                case AnnotationTool.Polygon: AddMeasurement(AnnotationKind.Polygon, points); break;
                case AnnotationTool.Freehand: AddMeasurement(AnnotationKind.Freehand, points); break;
                case AnnotationTool.Prediction: AddPrediction(Team, points, HorizonS, _draftStartS); break;
            }
        }

        // With no active tool: a click selects an Annotation, and a drag moves a corner of the selected Annotation.
        void UpdateSelection(Mouse mouse, Vector2 pointer, bool pressed)
        {
            if (pressed)
            {
                _movingCorner = false;
                if (Selected != null)
                {
                    for (int k = 0; k < Selected.Points.Count; k++)
                    {
                        if (Vector2.Distance(_view.WorldToScreen(Selected.Points[k]), pointer) > 9f) continue;
                        if (IsLocked(Selected) || Selected.Scored) break;
                        PushUndo();
                        _movingCorner = true;
                        _cornerIndex = k;
                        break;
                    }
                }
                if (!_movingCorner) Selected = Nearest(pointer, 7f);
            }
            else if (_movingCorner && mouse.leftButton.isPressed && Selected != null)
            {
                if (Vector2.Distance(Selected.Points[_cornerIndex], PointerWorld) > 0.01f)
                    MoveCorner(Selected, _cornerIndex, PointerWorld, false);
            }
            else _movingCorner = false;
        }

        // The Annotation with an outline within a distance of a screen position, in pixels.
        Annotation Nearest(Vector2 pointer, float pixels)
        {
            Annotation best = null;
            float bestDistance = pixels;
            foreach (Annotation a in _items)
            {
                if (!IsShown(a)) continue;
                List<Vector2> outline = a.Outline();
                int segments = a.IsClosed ? outline.Count : outline.Count - 1;
                for (int k = 0; k < segments; k++)
                {
                    float d = Measure.DistanceToSegment(pointer, _view.WorldToScreen(outline[k]), _view.WorldToScreen(outline[(k + 1) % outline.Count]));
                    if (d < bestDistance) { bestDistance = d; best = a; }
                }
            }
            return best;
        }

        // ---- the Measurements in the 3D view ----

        // Each visible Measurement is a line on the terrain in the 3D view.
        void RebuildLines()
        {
            int used = 0;
            if (lineMaterial != null && _app != null && _app.Scenario != null)
            {
                foreach (Annotation a in _items)
                {
                    if (!a.IsMeasurement || !a.Visible || a.Kind == AnnotationKind.FireSize) continue;
                    List<Vector2> outline = a.Outline();
                    if (outline.Count < 2) continue;
                    if (used == _lines.Count)
                    {
                        var child = new GameObject("Measurement Line") { hideFlags = HideFlags.DontSave };
                        child.transform.SetParent(transform, false);
                        var line = child.AddComponent<LineRenderer>();
                        line.sharedMaterial = lineMaterial;
                        line.useWorldSpace = true;
                        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                        line.receiveShadows = false;
                        line.numCornerVertices = 2;
                        _lines.Add(line);
                    }
                    LineRenderer renderer = _lines[used++];
                    renderer.gameObject.SetActive(true);
                    var positions = new List<Vector3>();
                    int segments = a.IsClosed ? outline.Count : outline.Count - 1;
                    for (int k = 0; k < segments; k++)
                    {
                        Vector2 p = outline[k], q = outline[(k + 1) % outline.Count];
                        int steps = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(p, q) / 8f), 1, 2048);
                        for (int s = 0; s < steps; s++)
                        {
                            Vector2 at = Vector2.Lerp(p, q, s / (float)steps);
                            positions.Add(new Vector3(at.x, Elevation(at.x, at.y) + 2f, at.y));
                        }
                    }
                    Vector2 end = a.IsClosed ? outline[0] : outline[outline.Count - 1];
                    positions.Add(new Vector3(end.x, Elevation(end.x, end.y) + 2f, end.y));
                    renderer.loop = false;
                    renderer.positionCount = positions.Count;
                    renderer.SetPositions(positions.ToArray());
                }
            }
            for (int k = used; k < _lines.Count; k++) _lines[k].gameObject.SetActive(false);
        }

        /// <summary>The count of Measurement lines on show in the 3D view.</summary>
        public int VisibleLineCount
        {
            get
            {
                int count = 0;
                foreach (LineRenderer line in _lines) if (line != null && line.gameObject.activeSelf) count++;
                return count;
            }
        }

        // A line keeps about the same width on the screen at each distance of the camera.
        void UpdateLineWidths()
        {
            if (_lines.Count == 0 || _rig == null) return;
            float width = Mathf.Max(1.5f, Vector3.Distance(_rig.transform.position, _rig.Target) * 0.0035f);
            foreach (LineRenderer line in _lines)
                if (line != null && line.gameObject.activeSelf) line.widthMultiplier = width;
        }
    }
}
