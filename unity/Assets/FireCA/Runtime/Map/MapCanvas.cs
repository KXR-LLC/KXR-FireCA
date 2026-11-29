using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace FireCA
{
    /// <summary>
    /// The drawing layer over the Map View: layer 11 (the Annotations) and the vector parts of layer 12 (the north
    /// arrow and the footprint of the 3D camera). The layer uses the vector painter of UI Toolkit, and its labels
    /// are text elements (docs/decisions.md, decision D36).
    /// </summary>
    sealed class MapCanvas : VisualElement
    {
        readonly MapView _view;
        readonly bool _inset;
        readonly List<Label> _labels = new List<Label>();
        int _labelsUsed;

        public MapCanvas(MapView view, bool inset)
        {
            _view = view;
            _inset = inset;
            pickingMode = PickingMode.Ignore;
            AddToClassList("fc-map-canvas");
            generateVisualContent += Draw;
        }

        Vector2 ToPanel(Vector2 world) => _inset ? _view.WorldToInsetPanel(world) : _view.WorldToMainPanel(world);

        /// <summary>Places the labels and asks for a repaint. The Map View calls this in each frame.</summary>
        public void Refresh()
        {
            _labelsUsed = 0;
            AnnotationTools tools = _view.Tools;
            if (!_inset && tools != null && _view.App != null)
            {
                SimClock clock = _view.App.Clock;
                foreach (Annotation a in tools.Items)
                {
                    if (!tools.IsShown(a)) continue;
                    Vector2 anchor = LabelAnchor(a);
                    Label label = NextLabel();
                    label.text = a.Label(clock);
                    label.style.color = AnnotationTools.ColorOf(a);
                    label.style.left = anchor.x + 10f;
                    label.style.top = anchor.y - 8f;
                }
                if (_view.FurnitureVisible)
                {
                    // The letter of the north arrow.
                    Label north = NextLabel();
                    north.text = "N";
                    north.style.color = UiStyle.Text;
                    Vector2 at = NorthArrowCenter();
                    north.style.left = at.x - 5f;
                    north.style.top = at.y - 46f;
                }
            }
            for (int k = _labelsUsed; k < _labels.Count; k++) _labels[k].style.display = DisplayStyle.None;
            MarkDirtyRepaint();
        }

        Label NextLabel()
        {
            if (_labelsUsed == _labels.Count)
            {
                var label = UiStyle.Text_("", "fc-bold", "fc-map-label");
                label.pickingMode = PickingMode.Ignore;
                Add(label);
                _labels.Add(label);
            }
            Label next = _labels[_labelsUsed++];
            next.style.display = DisplayStyle.Flex;
            return next;
        }

        // The label of a line is at its last point. The label of a closed shape is at its east corner.
        Vector2 LabelAnchor(Annotation a)
        {
            if (a.Kind == AnnotationKind.FireSize)
                return a.Points.Count > 0 ? ToPanel(a.Points[0]) : new Vector2(40f, 120f);
            List<Vector2> outline = a.Outline();
            if (outline.Count == 0) return Vector2.zero;
            Vector2 best = outline[outline.Count - 1];
            if (a.IsClosed)
                foreach (Vector2 p in outline) if (p.x > best.x) best = p;
            return ToPanel(best);
        }

        Vector2 NorthArrowCenter()
        {
            float width = resolvedStyle.width;
            return new Vector2((float.IsNaN(width) ? 1920f : width) - 400f, 84f);
        }

        void Draw(MeshGenerationContext context)
        {
            if (_view.App == null || _view.App.Scenario == null) return;
            var painter = context.painter2D;
            painter.lineCap = LineCap.Round;
            painter.lineJoin = LineJoin.Round;

            AnnotationTools tools = _view.Tools;
            if (tools != null)
            {
                foreach (Annotation a in tools.Items)
                {
                    if (!tools.IsShown(a) || a.Kind == AnnotationKind.FireSize) continue;
                    DrawShape(painter, a.Outline(), a.IsClosed, AnnotationTools.ColorOf(a), a == tools.Selected ? 3.5f : 2.5f);
                    if (a == tools.Selected && !_inset)
                        foreach (Vector2 p in a.Points) DrawHandle(painter, ToPanel(p), AnnotationTools.ColorOf(a));
                }
                // The shape that the user draws now.
                if (!_inset && tools.Draft.Count > 0)
                {
                    var draft = new List<Vector2>(tools.Draft);
                    if (tools.DraftFollowsPointer) draft.Add(tools.PointerWorld);
                    if (tools.ActiveTool == AnnotationTool.Rectangle && draft.Count == 2)
                    {
                        Vector2 p = draft[0], q = draft[1];
                        draft = new List<Vector2> { p, new Vector2(q.x, p.y), q, new Vector2(p.x, q.y) };
                        DrawShape(painter, draft, true, tools.DraftColor, 2.5f);
                    }
                    else DrawShape(painter, draft, false, tools.DraftColor, 2.5f);
                    foreach (Vector2 p in tools.Draft) DrawHandle(painter, ToPanel(p), tools.DraftColor);
                }
            }

            // The Orders of the Resources (docs/07-suppression-spotting.md).
            Suppression suppression = _view.SuppressionRef;
            if (suppression != null && suppression.Ui != null) suppression.Ui.DrawOnMap(painter, ToPanel, _inset);

            if (_view.FurnitureVisible)
            {
                DrawCameraFootprint(painter);
                if (!_inset) DrawNorthArrow(painter);
            }
        }

        void DrawShape(Painter2D painter, List<Vector2> points, bool closed, Color color, float width)
        {
            if (points.Count < 2) return;
            // A dark line under the colored line keeps the shape readable on a bright base.
            for (int pass = 0; pass < 2; pass++)
            {
                painter.strokeColor = pass == 0 ? new Color(0.03f, 0.07f, 0.11f, 0.85f) : color;
                painter.lineWidth = pass == 0 ? width + 2.5f : width;
                painter.BeginPath();
                painter.MoveTo(ToPanel(points[0]));
                for (int k = 1; k < points.Count; k++) painter.LineTo(ToPanel(points[k]));
                if (closed) painter.ClosePath();
                painter.Stroke();
            }
        }

        static void DrawHandle(Painter2D painter, Vector2 at, Color color)
        {
            painter.fillColor = color;
            painter.strokeColor = new Color(0.03f, 0.07f, 0.11f, 1f);
            painter.lineWidth = 1.5f;
            painter.BeginPath();
            painter.Arc(at, 4.5f, 0f, 360f);
            painter.Fill();
            painter.Stroke();
        }

        // The footprint of the 3D camera: a wedge at the position of the camera that opens along the view direction.
        void DrawCameraFootprint(Painter2D painter)
        {
            Camera camera = _view.ViewCamera;
            if (camera == null) return;
            Transform t = camera.transform;
            Vector2 at = ToPanel(new Vector2(t.position.x, t.position.z));
            Vector2 forward = new Vector2(t.forward.x, t.forward.z);
            if (forward.sqrMagnitude < 1e-6f) forward = new Vector2(t.up.x, t.up.z);
            forward.Normalize();
            // Panel Y points down, and world Z points up on the map.
            Vector2 direction = new Vector2(forward.x, -forward.y);
            float halfAngle = 0.5f * Camera.VerticalToHorizontalFieldOfView(camera.fieldOfView, camera.aspect) * Mathf.Deg2Rad;
            float reach = _inset ? 26f : 64f;
            Vector2 a = at + Rotate(direction, halfAngle) * reach, b = at + Rotate(direction, -halfAngle) * reach;
            painter.fillColor = new Color(UiStyle.Text.r, UiStyle.Text.g, UiStyle.Text.b, 0.22f);
            painter.strokeColor = UiStyle.Text;
            painter.lineWidth = 1.5f;
            painter.BeginPath();
            painter.MoveTo(at);
            painter.LineTo(a);
            painter.LineTo(b);
            painter.ClosePath();
            painter.Fill();
            painter.Stroke();
            painter.fillColor = UiStyle.Text;
            painter.BeginPath();
            painter.Arc(at, 3f, 0f, 360f);
            painter.Fill();
        }

        static Vector2 Rotate(Vector2 v, float radians)
        {
            float c = Mathf.Cos(radians), s = Mathf.Sin(radians);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        void DrawNorthArrow(Painter2D painter)
        {
            Vector2 c = NorthArrowCenter();
            painter.strokeColor = UiStyle.Text;
            painter.fillColor = UiStyle.Text;
            painter.lineWidth = 2f;
            painter.BeginPath();
            painter.MoveTo(c + new Vector2(0f, 22f));
            painter.LineTo(c + new Vector2(0f, -18f));
            painter.Stroke();
            painter.BeginPath();
            painter.MoveTo(c + new Vector2(0f, -26f));
            painter.LineTo(c + new Vector2(-7f, -10f));
            painter.LineTo(c + new Vector2(7f, -10f));
            painter.ClosePath();
            painter.Fill();
        }
    }
}
