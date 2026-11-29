using System;
using System.Collections.Generic;
using UnityEngine;

namespace FireCA
{
    public enum AnnotationKind { Distance, Path, Rectangle, Polygon, Freehand, FireSize, Prediction }

    /// <summary>The result of the scoring of one Prediction (docs/06-instruction-tools.md, "Scoring").</summary>
    public struct PredictionScore
    {
        /// <summary>100 times the hit area over the sum of the hit area, the over area, and the under area.</summary>
        public double Score;
        public double PredictedHa, ActualHa, HitHa, OverHa, UnderHa;
    }

    /// <summary>
    /// One object that the user draws on the Map View: a Measurement or a Prediction. An Order is an Annotation
    /// of milestone M13. A point is a world position (X, Z) in meters.
    /// </summary>
    public sealed class Annotation
    {
        public int Id;
        public AnnotationKind Kind;
        public List<Vector2> Points = new List<Vector2>();
        public bool Visible = true;
        /// <summary>The Sim Clock value at the creation, s.</summary>
        public double CreatedS;

        // Measurement values, in SI.
        public double HorizontalM, SurfaceM, ElevationChangeM, MeanSlopePct, PerimeterM, AreaHa;

        // Prediction values.
        public int Team;
        public double TargetS;
        public bool Scored;
        public PredictionScore Score;

        public bool IsPrediction => Kind == AnnotationKind.Prediction;
        public bool IsMeasurement => Kind != AnnotationKind.Prediction;
        /// <summary>True for a shape with an area.</summary>
        public bool IsClosed => Kind == AnnotationKind.Rectangle || Kind == AnnotationKind.Polygon
            || Kind == AnnotationKind.Freehand || Kind == AnnotationKind.Prediction;

        /// <summary>The corners of the drawn outline. A Rectangle holds two opposite corners and has four outline corners.</summary>
        public List<Vector2> Outline()
        {
            if (Kind != AnnotationKind.Rectangle || Points.Count < 2) return Points;
            Vector2 a = Points[0], b = Points[1];
            return new List<Vector2> { a, new Vector2(b.x, a.y), b, new Vector2(a.x, b.y) };
        }

        public Annotation Clone()
        {
            var copy = (Annotation)MemberwiseClone();
            copy.Points = new List<Vector2>(Points);
            return copy;
        }

        /// <summary>The name of the Annotation in the Annotations group, for example "Distance 3" or "Team 2, 14:30".</summary>
        public string Name(SimClock clock)
        {
            if (IsPrediction) return $"Team {Team}, {ClockTime(clock, TargetS)}";
            return $"{KindName(Kind)} {Id}";
        }

        public static string KindName(AnnotationKind kind) => kind == AnnotationKind.FireSize ? "Fire size" : kind.ToString();

        /// <summary>The clock time of the Sim Clock at a number of seconds from the start of the Scenario, as hours and minutes.</summary>
        public static string ClockTime(SimClock clock, double seconds)
        {
            double hour = ((clock != null ? clock.StartSolarHour : 0f) + seconds / 3600.0) % 24.0;
            int minutes = (int)Math.Round(hour * 60.0) % (24 * 60);
            return $"{minutes / 60:00}:{minutes % 60:00}";
        }

        /// <summary>The text of the label next to the shape, in the Unit System.</summary>
        public string Label(SimClock clock)
        {
            switch (Kind)
            {
                case AnnotationKind.Distance:
                    return $"{Units.Distance(HorizontalM)} horizontal, {Units.Distance(SurfaceM)} on the surface\n" +
                        $"{(ElevationChangeM >= 0.0 ? "+" : "-")}{Units.Elevation(Math.Abs(ElevationChangeM))}, slope {MeanSlopePct:F0} %";
                case AnnotationKind.Path:
                    return $"{Units.Distance(HorizontalM)} horizontal\n{Units.Distance(SurfaceM)} on the surface";
                case AnnotationKind.FireSize:
                    return $"Fire at {ClockTime(clock, CreatedS)}: {Units.Area(AreaHa)}\n{Units.Distance(PerimeterM)} cell edge perimeter";
                case AnnotationKind.Prediction:
                    return Name(clock);
                default:
                    return $"{Units.Area(AreaHa)}\n{Units.Distance(PerimeterM)} perimeter";
            }
        }
    }

    /// <summary>The geometry of the measurement tools (docs/06-instruction-tools.md, "Measurement Tools").</summary>
    public static class Measure
    {
        /// <summary>The distance between the Elevation samples of the surface distance, m.</summary>
        public const float SampleStepM = 2f;
        public const int MaxFreehandPoints = 512;
        public const float FreehandToleranceM = 2f;

        /// <summary>
        /// The horizontal length and the surface length of a line of points. The surface length follows the
        /// terrain, with one Elevation sample each 2 m.
        /// </summary>
        public static void Line(IReadOnlyList<Vector2> points, Func<float, float, float> elevation,
            out double horizontalM, out double surfaceM, out double elevationChangeM)
        {
            horizontalM = 0.0;
            surfaceM = 0.0;
            elevationChangeM = 0.0;
            if (points.Count < 2) return;
            for (int k = 0; k + 1 < points.Count; k++)
            {
                Vector2 a = points[k], b = points[k + 1];
                double length = Vector2.Distance(a, b);
                if (length <= 0.0) continue;
                horizontalM += length;
                int steps = Math.Max(1, (int)Math.Ceiling(length / SampleStepM));
                double part = length / steps;
                float before = elevation(a.x, a.y);
                for (int s = 1; s <= steps; s++)
                {
                    Vector2 p = Vector2.Lerp(a, b, s / (float)steps);
                    float here = elevation(p.x, p.y);
                    double rise = here - before;
                    surfaceM += Math.Sqrt(part * part + rise * rise);
                    before = here;
                }
            }
            Vector2 first = points[0], last = points[points.Count - 1];
            elevationChangeM = elevation(last.x, last.y) - elevation(first.x, first.y);
        }

        /// <summary>The horizontal area of a closed shape, m2.</summary>
        public static double PolygonAreaM2(IReadOnlyList<Vector2> corners)
        {
            double sum = 0.0;
            for (int k = 0; k < corners.Count; k++)
            {
                Vector2 a = corners[k], b = corners[(k + 1) % corners.Count];
                sum += (double)a.x * b.y - (double)b.x * a.y;
            }
            return Math.Abs(sum) * 0.5;
        }

        /// <summary>The horizontal perimeter of a closed shape, m.</summary>
        public static double PolygonPerimeterM(IReadOnlyList<Vector2> corners)
        {
            double sum = 0.0;
            for (int k = 0; k < corners.Count; k++) sum += Vector2.Distance(corners[k], corners[(k + 1) % corners.Count]);
            return sum;
        }

        /// <summary>
        /// Simplifies a drawn line to at most 512 points with a tolerance of 2 m (Douglas and Peucker). When the
        /// result has more than 512 points, the tolerance doubles until the result fits.
        /// </summary>
        public static List<Vector2> Simplify(IReadOnlyList<Vector2> points, float toleranceM = FreehandToleranceM, int maxPoints = MaxFreehandPoints)
        {
            var result = new List<Vector2>(points);
            if (points.Count < 3) return result;
            for (float tolerance = toleranceM; ; tolerance *= 2f)
            {
                var keep = new bool[points.Count];
                keep[0] = keep[points.Count - 1] = true;
                var stack = new Stack<(int, int)>();
                stack.Push((0, points.Count - 1));
                while (stack.Count > 0)
                {
                    (int first, int last) = stack.Pop();
                    float worst = 0f;
                    int index = -1;
                    for (int k = first + 1; k < last; k++)
                    {
                        float d = DistanceToSegment(points[k], points[first], points[last]);
                        if (d > worst) { worst = d; index = k; }
                    }
                    if (index < 0 || worst <= tolerance) continue;
                    keep[index] = true;
                    stack.Push((first, index));
                    stack.Push((index, last));
                }
                result.Clear();
                for (int k = 0; k < points.Count; k++) if (keep[k]) result.Add(points[k]);
                if (result.Count <= maxPoints) return result;
            }
        }

        public static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lengthSq = ab.sqrMagnitude;
            float t = lengthSq > 1e-12f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lengthSq) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>Fills the Measurement values of an Annotation from its points.</summary>
        public static void Update(Annotation a, Func<float, float, float> elevation)
        {
            switch (a.Kind)
            {
                case AnnotationKind.Distance:
                case AnnotationKind.Path:
                    Line(a.Points, elevation, out a.HorizontalM, out a.SurfaceM, out a.ElevationChangeM);
                    a.MeanSlopePct = a.HorizontalM > 0.0 ? Math.Abs(a.ElevationChangeM) / a.HorizontalM * 100.0 : 0.0;
                    break;
                case AnnotationKind.Rectangle:
                case AnnotationKind.Polygon:
                case AnnotationKind.Freehand:
                case AnnotationKind.Prediction:
                    List<Vector2> outline = a.Outline();
                    a.AreaHa = PolygonAreaM2(outline) / 10000.0;
                    a.PerimeterM = PolygonPerimeterM(outline);
                    break;
            }
        }
    }
}
