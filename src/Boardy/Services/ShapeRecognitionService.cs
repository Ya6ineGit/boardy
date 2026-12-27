using System.Windows;
using Boardy.Models;

namespace Boardy.Services;

public sealed class ShapeRecognitionResult
{
    public required ShapeElement Shape { get; init; }
    public required string Label { get; init; }
    public required double Confidence { get; init; }
}

/// <summary>
/// Recognizes rough freehand strokes and proposes clean geometric replacements:
/// Line, Arrow, Circle, Ellipse, Rectangle, Triangle, Diamond, Regular Polygon.
/// </summary>
public static class ShapeRecognitionService
{
    public static ShapeRecognitionResult? Recognize(StrokeElement stroke)
    {
        var raw = stroke.Points;
        if (raw.Count < 6) return null;

        var pts = raw.Select(p => new Point(p.X, p.Y)).ToList();
        double minX = pts.Min(p => p.X), maxX = pts.Max(p => p.X);
        double minY = pts.Min(p => p.Y), maxY = pts.Max(p => p.Y);
        double w = maxX - minX, h = maxY - minY;
        double diag = Math.Sqrt(w * w + h * h);
        if (diag < 28) return null;

        double totalLen = 0;
        for (int i = 1; i < pts.Count; i++) totalLen += (pts[i] - pts[i - 1]).Length;
        double endDist = (pts[^1] - pts[0]).Length;

        // 1. Straight line check
        if (endDist > diag * 0.80)
        {
            double maxDev = 0;
            for (int i = 1; i < pts.Count - 1; i++)
                maxDev = Math.Max(maxDev, Helpers.GeometryHelpers.DistancePointToSegment(pts[i], pts[0], pts[^1]));

            if (maxDev < diag * 0.085)
            {
                return new ShapeRecognitionResult
                {
                    Label = "Straight Line",
                    Confidence = Math.Clamp(1.0 - maxDev / diag, 0.7, 0.99),
                    Shape = MakeShape(stroke, ShapeKind.Line, pts[0].X, pts[0].Y, 0, 0, pts[^1].X, pts[^1].Y)
                };
            }
        }

        // 2. Simple Arrow check (main straight line with sharp tip hook at end)
        if (pts.Count >= 12)
        {
            var splitIdx = (int)(pts.Count * 0.72);
            var tipCandidate = pts.Skip(splitIdx).OrderByDescending(p => (p - pts[0]).Length).First();
            double shaftLen = (tipCandidate - pts[0]).Length;
            int tipIdx = pts.IndexOf(tipCandidate);
            double tailBack = tipIdx < pts.Count - 1 ? (pts[^1] - tipCandidate).Length : 0;
            if (shaftLen > diag * 0.65 && tailBack > 10 && tailBack < shaftLen * 0.48)
            {
                double dev = 0;
                for (int i = 1; i < tipIdx; i++)
                    dev = Math.Max(dev, Helpers.GeometryHelpers.DistancePointToSegment(pts[i], pts[0], tipCandidate));
                if (dev < shaftLen * 0.12)
                {
                    return new ShapeRecognitionResult
                    {
                        Label = "Arrow",
                        Confidence = 0.84,
                        Shape = MakeShape(stroke, ShapeKind.Arrow, pts[0].X, pts[0].Y, 0, 0, tipCandidate.X, tipCandidate.Y)
                    };
                }
            }
        }

        // 3. Closed shape checks
        bool isClosed = endDist < Math.Max(36, diag * 0.28);
        if (!isClosed) return null;

        // Compute radial stats for circle / ellipse test
        double cx = (minX + maxX) * 0.5;
        double cy = (minY + maxY) * 0.5;
        double rx = Math.Max(1, w * 0.5);
        double ry = Math.Max(1, h * 0.5);

        double normErr = 0;
        foreach (var p in pts)
        {
            double nx = (p.X - cx) / rx;
            double ny = (p.Y - cy) / ry;
            normErr += Math.Abs(Math.Sqrt(nx * nx + ny * ny) - 1.0);
        }
        normErr /= pts.Count;

        // Detect corners using Douglas-Peucker simplification
        var simplified = SimplifyClosed(pts, diag * 0.065);
        int corners = simplified.Count;

        double aspect = w > h ? h / w : w / h;

        if (normErr < 0.145 && corners >= 5)
        {
            if (aspect >= 0.78)
            {
                double d = (w + h) * 0.5;
                return new ShapeRecognitionResult
                {
                    Label = "Circle",
                    Confidence = Math.Clamp(1.0 - normErr * 3, 0.7, 0.98),
                    Shape = MakeShape(stroke, ShapeKind.Circle, cx - d * 0.5, cy - d * 0.5, d, d, 0, 0)
                };
            }
            return new ShapeRecognitionResult
            {
                Label = "Ellipse",
                Confidence = Math.Clamp(1.0 - normErr * 3, 0.7, 0.96),
                Shape = MakeShape(stroke, ShapeKind.Ellipse, minX, minY, w, h, 0, 0)
            };
        }

        if (corners == 3)
        {
            return new ShapeRecognitionResult
            {
                Label = "Triangle",
                Confidence = 0.88,
                Shape = MakeShape(stroke, ShapeKind.Triangle, minX, minY, w, h, 0, 0)
            };
        }

        if (corners == 4)
        {
            // Check diamond vs rectangle by checking whether corners are near edge midpoints
            double midHits = 0;
            foreach (var c in simplified)
            {
                double dx = Math.Abs(c.X - cx) / rx;
                double dy = Math.Abs(c.Y - cy) / ry;
                if ((dx < 0.38 && dy > 0.72) || (dy < 0.38 && dx > 0.72)) midHits++;
            }
            if (midHits >= 3)
            {
                return new ShapeRecognitionResult
                {
                    Label = "Diamond",
                    Confidence = 0.87,
                    Shape = MakeShape(stroke, ShapeKind.Diamond, minX, minY, w, h, 0, 0)
                };
            }

            return new ShapeRecognitionResult
            {
                Label = "Rectangle",
                Confidence = 0.91,
                Shape = MakeShape(stroke, ShapeKind.Rectangle, minX, minY, w, h, 0, 0)
            };
        }

        if (corners is >= 5 and <= 8)
        {
            var shape = MakeShape(stroke, ShapeKind.Polygon, minX, minY, w, h, 0, 0);
            shape.PolygonSides = corners;
            return new ShapeRecognitionResult
            {
                Label = $"{corners}-Sided Polygon",
                Confidence = 0.79,
                Shape = shape
            };
        }

        if (normErr < 0.24)
        {
            double d = (w + h) * 0.5;
            return new ShapeRecognitionResult
            {
                Label = aspect >= 0.78 ? "Circle" : "Ellipse",
                Confidence = 0.75,
                Shape = MakeShape(stroke, aspect >= 0.78 ? ShapeKind.Circle : ShapeKind.Ellipse,
                    aspect >= 0.78 ? cx - d * 0.5 : minX,
                    aspect >= 0.78 ? cy - d * 0.5 : minY,
                    aspect >= 0.78 ? d : w,
                    aspect >= 0.78 ? d : h, 0, 0)
            };
        }

        return null;
    }

    private static ShapeElement MakeShape(StrokeElement src, ShapeKind kind, double x, double y, double w, double h, double endX, double endY) => new()
    {
        LayerId = src.LayerId,
        Name = kind.ToString(),
        ShapeKind = kind,
        X = x,
        Y = y,
        Width = w,
        Height = h,
        EndX = endX,
        EndY = endY,
        StrokeColorHex = src.ColorHex,
        StrokeThickness = Math.Max(2.0, src.Thickness),
        DashStyle = src.DashStyle,
        Opacity = src.Opacity,
        FillColorHex = "#00000000"
    };

    private static List<Point> SimplifyClosed(List<Point> pts, double epsilon)
    {
        var dp = DouglasPeucker(pts, epsilon);
        if (dp.Count > 2 && (dp[^1] - dp[0]).Length < epsilon * 2.2)
            dp.RemoveAt(dp.Count - 1);
        // Merge very close adjacent corners
        var merged = new List<Point>();
        foreach (var p in dp)
        {
            if (merged.Count == 0 || (p - merged[^1]).Length > epsilon * 1.4)
                merged.Add(p);
        }
        return merged;
    }

    private static List<Point> DouglasPeucker(List<Point> pts, double epsilon)
    {
        if (pts.Count < 3) return [.. pts];
        double maxDist = 0;
        int index = 0;
        for (int i = 1; i < pts.Count - 1; i++)
        {
            double d = Helpers.GeometryHelpers.DistancePointToSegment(pts[i], pts[0], pts[^1]);
            if (d > maxDist) { maxDist = d; index = i; }
        }
        if (maxDist > epsilon)
        {
            var left = DouglasPeucker(pts.GetRange(0, index + 1), epsilon);
            var right = DouglasPeucker(pts.GetRange(index, pts.Count - index), epsilon);
            left.RemoveAt(left.Count - 1);
            left.AddRange(right);
            return left;
        }
        return [pts[0], pts[^1]];
    }
}
