using System.Windows;
using System.Windows.Media;
using Boardy.Models;

namespace Boardy.Helpers;

public static class GeometryHelpers
{
    public static Color ParseColor(string? hex, Color? fallback = null)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback ?? Colors.Black;
        try
        {
            var s = hex.Trim();
            if (!s.StartsWith('#')) s = "#" + s;
            if (s.Length == 7) s = "#FF" + s[1..];
            return (Color)ColorConverter.ConvertFromString(s);
        }
        catch
        {
            return fallback ?? Colors.Black;
        }
    }

    public static string ToHex(Color c, bool includeAlpha = true) =>
        includeAlpha
            ? $"#{c.A:X2}{c.R:X2}{c.G:X2}{c.B:X2}"
            : $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static SolidColorBrush CreateBrush(string? hex, double opacity = 1.0)
    {
        var c = ParseColor(hex);
        var b = new SolidColorBrush(c) { Opacity = Math.Clamp(opacity, 0, 1) };
        b.Freeze();
        return b;
    }

    public static Color AdjustBrightness(Color c, double factor)
    {
        factor = Math.Clamp(factor, 0.25, 1.8);
        return Color.FromArgb(
            c.A,
            (byte)Math.Clamp(c.R * factor, 0, 255),
            (byte)Math.Clamp(c.G * factor, 0, 255),
            (byte)Math.Clamp(c.B * factor, 0, 255));
    }

    public static (double H, double S, double V) RgbToHsv(Color c)
    {
        double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double delta = max - min;
        double h = 0;
        if (delta > 0.0001)
        {
            if (max == r) h = 60 * (((g - b) / delta) % 6);
            else if (max == g) h = 60 * (((b - r) / delta) + 2);
            else h = 60 * (((r - g) / delta) + 4);
            if (h < 0) h += 360;
        }
        double s = max <= 0.0001 ? 0 : delta / max;
        return (h, s, max);
    }

    public static Color HsvToRgb(double h, double s, double v, byte alpha = 255)
    {
        h = ((h % 360) + 360) % 360;
        s = Math.Clamp(s, 0, 1);
        v = Math.Clamp(v, 0, 1);
        double c = v * s;
        double x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        double m = v - c;
        double r = 0, g = 0, b = 0;
        if (h < 60) { r = c; g = x; }
        else if (h < 120) { r = x; g = c; }
        else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; }
        else if (h < 300) { r = x; b = c; }
        else { r = c; b = x; }
        return Color.FromArgb(alpha, (byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
    }

    public static DoubleCollection? GetDashCollection(StrokeDashStyle style) => style switch
    {
        StrokeDashStyle.Dashed => new DoubleCollection { 5, 3 },
        StrokeDashStyle.Dotted => new DoubleCollection { 1.2, 2.4 },
        StrokeDashStyle.DashDot => new DoubleCollection { 5, 2.5, 1.2, 2.5 },
        _ => null
    };

    /// <summary>
    /// Smooths a sequence of points using Chaikin / Catmull-Rom inspired quadratic Bezier interpolation.
    /// </summary>
    public static List<Point> SmoothPoints(IReadOnlyList<StrokePointData> pts, double smoothing)
    {
        var result = new List<Point>(pts.Count);
        if (pts.Count == 0) return result;
        if (pts.Count <= 2 || smoothing <= 0.05)
        {
            foreach (var p in pts) result.Add(new Point(p.X, p.Y));
            return result;
        }

        // First apply gentle moving average weighted by smoothing factor
        var filtered = new Point[pts.Count];
        filtered[0] = new Point(pts[0].X, pts[0].Y);
        filtered[^1] = new Point(pts[^1].X, pts[^1].Y);
        double w = Math.Clamp(smoothing * 0.45, 0.05, 0.42);
        for (int i = 1; i < pts.Count - 1; i++)
        {
            double x = pts[i].X * (1 - 2 * w) + (pts[i - 1].X + pts[i + 1].X) * w;
            double y = pts[i].Y * (1 - 2 * w) + (pts[i - 1].Y + pts[i + 1].Y) * w;
            filtered[i] = new Point(x, y);
        }

        result.AddRange(filtered);
        return result;
    }

    public static StreamGeometry BuildSmoothStrokeGeometry(IReadOnlyList<StrokePointData> pts, double smoothing)
    {
        var geom = new StreamGeometry();
        if (pts.Count == 0) { geom.Freeze(); return geom; }
        var smooth = SmoothPoints(pts, smoothing);
        using (var ctx = geom.Open())
        {
            ctx.BeginFigure(smooth[0], false, false);
            if (smooth.Count == 1)
            {
                ctx.LineTo(new Point(smooth[0].X + 0.2, smooth[0].Y + 0.2), true, false);
            }
            else if (smooth.Count == 2)
            {
                ctx.LineTo(smooth[1], true, false);
            }
            else
            {
                for (int i = 1; i < smooth.Count - 1; i++)
                {
                    var mid = new Point(
                        (smooth[i].X + smooth[i + 1].X) * 0.5,
                        (smooth[i].Y + smooth[i + 1].Y) * 0.5);
                    ctx.QuadraticBezierTo(smooth[i], mid, true, true);
                }
                ctx.LineTo(smooth[^1], true, true);
            }
        }
        geom.Freeze();
        return geom;
    }

    public static Rect GetShapeBoundingRect(ShapeElement s)
    {
        if (s.ShapeKind is ShapeKind.Line or ShapeKind.Arrow or ShapeKind.DoubleArrow)
        {
            double minX = Math.Min(s.X, s.EndX);
            double minY = Math.Min(s.Y, s.EndY);
            double maxX = Math.Max(s.X, s.EndX);
            double maxY = Math.Max(s.Y, s.EndY);
            return new Rect(minX - 6, minY - 6, Math.Max(12, maxX - minX + 12), Math.Max(12, maxY - minY + 12));
        }
        return new Rect(s.X, s.Y, Math.Max(1, s.Width), Math.Max(1, s.Height));
    }

    public static Rect GetElementBounds(BoardElement el) => el switch
    {
        ShapeElement s => GetShapeBoundingRect(s),
        _ => new Rect(el.X, el.Y, Math.Max(8, el.Width), Math.Max(8, el.Height))
    };

    public static Geometry BuildShapeGeometry(ShapeElement s)
    {
        double x = s.X, y = s.Y, w = Math.Max(2, s.Width), h = Math.Max(2, s.Height);
        switch (s.ShapeKind)
        {
            case ShapeKind.Line:
                return FreezeLine(s.X, s.Y, s.EndX, s.EndY);

            case ShapeKind.Arrow:
            case ShapeKind.DoubleArrow:
                return BuildArrowGeometry(s.X, s.Y, s.EndX, s.EndY, s.StrokeThickness, s.ShapeKind == ShapeKind.DoubleArrow);

            case ShapeKind.Rectangle:
                return FreezeGeom(new RectangleGeometry(new Rect(x, y, w, h)));

            case ShapeKind.RoundedRectangle:
                double cr = Math.Min(s.CornerRadius, Math.Min(w, h) * 0.45);
                return FreezeGeom(new RectangleGeometry(new Rect(x, y, w, h), cr, cr));

            case ShapeKind.Circle:
                double d = Math.Min(w, h);
                return FreezeGeom(new EllipseGeometry(new Point(x + w / 2, y + h / 2), d / 2, d / 2));

            case ShapeKind.Ellipse:
                return FreezeGeom(new EllipseGeometry(new Point(x + w / 2, y + h / 2), w / 2, h / 2));

            case ShapeKind.Triangle:
                return BuildPolygonGeometry([
                    new Point(x + w / 2, y),
                    new Point(x + w, y + h),
                    new Point(x, y + h)
                ]);

            case ShapeKind.Diamond:
                return BuildPolygonGeometry([
                    new Point(x + w / 2, y),
                    new Point(x + w, y + h / 2),
                    new Point(x + w / 2, y + h),
                    new Point(x, y + h / 2)
                ]);

            case ShapeKind.Polygon:
                int sides = Math.Clamp(s.PolygonSides, 3, 16);
                var polyPts = new Point[sides];
                double cx = x + w / 2, cy = y + h / 2, rx = w / 2, ry = h / 2;
                for (int i = 0; i < sides; i++)
                {
                    double a = -Math.PI / 2 + i * 2 * Math.PI / sides;
                    polyPts[i] = new Point(cx + Math.Cos(a) * rx, cy + Math.Sin(a) * ry);
                }
                return BuildPolygonGeometry(polyPts);

            case ShapeKind.Star:
                var starPts = new Point[10];
                double scx = x + w / 2, scy = y + h / 2, srx = w / 2, sry = h / 2;
                for (int i = 0; i < 10; i++)
                {
                    double r = i % 2 == 0 ? 1.0 : 0.44;
                    double a = -Math.PI / 2 + i * Math.PI / 5;
                    starPts[i] = new Point(scx + Math.Cos(a) * srx * r, scy + Math.Sin(a) * sry * r);
                }
                return BuildPolygonGeometry(starPts);

            case ShapeKind.SpeechBubble:
                return BuildSpeechBubble(x, y, w, h, Math.Min(s.CornerRadius, Math.Min(w, h) * 0.25));

            case ShapeKind.Cloud:
                return BuildCloud(x, y, w, h);

            case ShapeKind.LeftBracket:
                return BuildBracket(x, y, w, h, true);

            case ShapeKind.RightBracket:
                return BuildBracket(x, y, w, h, false);

            case ShapeKind.Freeform:
                if (s.FreeformPoints.Count >= 2)
                    return BuildSmoothStrokeGeometry(s.FreeformPoints, 0.5);
                return FreezeGeom(new RectangleGeometry(new Rect(x, y, w, h)));

            default:
                return FreezeGeom(new RectangleGeometry(new Rect(x, y, w, h)));
        }
    }

    private static Geometry FreezeGeom(Geometry g) { g.Freeze(); return g; }

    private static Geometry FreezeLine(double x1, double y1, double x2, double y2)
    {
        var g = new LineGeometry(new Point(x1, y1), new Point(x2, y2));
        g.Freeze();
        return g;
    }

    private static Geometry BuildArrowGeometry(double x1, double y1, double x2, double y2, double thickness, bool bothEnds)
    {
        var g = new StreamGeometry();
        double angle = Math.Atan2(y2 - y1, x2 - x1);
        double headLen = Math.Max(14, thickness * 4.2);
        double spread = Math.PI / 6.5;
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(x1, y1), false, false);
            ctx.LineTo(new Point(x2, y2), true, false);

            // End arrowhead
            ctx.BeginFigure(new Point(x2 - headLen * Math.Cos(angle - spread), y2 - headLen * Math.Sin(angle - spread)), false, false);
            ctx.LineTo(new Point(x2, y2), true, true);
            ctx.LineTo(new Point(x2 - headLen * Math.Cos(angle + spread), y2 - headLen * Math.Sin(angle + spread)), true, true);

            if (bothEnds)
            {
                double rev = angle + Math.PI;
                ctx.BeginFigure(new Point(x1 - headLen * Math.Cos(rev - spread), y1 - headLen * Math.Sin(rev - spread)), false, false);
                ctx.LineTo(new Point(x1, y1), true, true);
                ctx.LineTo(new Point(x1 - headLen * Math.Cos(rev + spread), y1 - headLen * Math.Sin(rev + spread)), true, true);
            }
        }
        g.Freeze();
        return g;
    }

    private static Geometry BuildPolygonGeometry(Point[] pts)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(pts[0], true, true);
            for (int i = 1; i < pts.Length; i++)
                ctx.LineTo(pts[i], true, false);
        }
        g.Freeze();
        return g;
    }

    private static Geometry BuildSpeechBubble(double x, double y, double w, double h, double r)
    {
        double bodyH = h * 0.78;
        r = Math.Max(4, Math.Min(r, Math.Min(w, bodyH) * 0.3));
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(x + r, y), true, true);
            ctx.LineTo(new Point(x + w - r, y), true, true);
            ctx.QuadraticBezierTo(new Point(x + w, y), new Point(x + w, y + r), true, true);
            ctx.LineTo(new Point(x + w, y + bodyH - r), true, true);
            ctx.QuadraticBezierTo(new Point(x + w, y + bodyH), new Point(x + w - r, y + bodyH), true, true);
            ctx.LineTo(new Point(x + w * 0.38, y + bodyH), true, true);
            ctx.LineTo(new Point(x + w * 0.18, y + h), true, true);
            ctx.LineTo(new Point(x + w * 0.24, y + bodyH), true, true);
            ctx.LineTo(new Point(x + r, y + bodyH), true, true);
            ctx.QuadraticBezierTo(new Point(x, y + bodyH), new Point(x, y + bodyH - r), true, true);
            ctx.LineTo(new Point(x, y + r), true, true);
            ctx.QuadraticBezierTo(new Point(x, y), new Point(x + r, y), true, true);
        }
        g.Freeze();
        return g;
    }

    private static Geometry BuildCloud(double x, double y, double w, double h)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(x + w * 0.22, y + h * 0.76), true, true);
            ctx.BezierTo(new Point(x - w * 0.02, y + h * 0.72), new Point(x + w * 0.02, y + h * 0.35), new Point(x + w * 0.25, y + h * 0.35), true, true);
            ctx.BezierTo(new Point(x + w * 0.30, y + h * 0.08), new Point(x + w * 0.58, y + h * 0.02), new Point(x + w * 0.68, y + h * 0.25), true, true);
            ctx.BezierTo(new Point(x + w * 0.96, y + h * 0.22), new Point(x + w * 1.04, y + h * 0.64), new Point(x + w * 0.80, y + h * 0.76), true, true);
            ctx.BezierTo(new Point(x + w * 0.68, y + h * 0.92), new Point(x + w * 0.34, y + h * 0.92), new Point(x + w * 0.22, y + h * 0.76), true, true);
        }
        g.Freeze();
        return g;
    }

    private static Geometry BuildBracket(double x, double y, double w, double h, bool left)
    {
        var g = new StreamGeometry();
        double midX = left ? x + w * 0.65 : x + w * 0.35;
        double edgeX = left ? x + w : x;
        double tipX = left ? x : x + w;
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(edgeX, y), false, false);
            ctx.QuadraticBezierTo(new Point(midX, y), new Point(midX, y + h * 0.14), true, true);
            ctx.LineTo(new Point(midX, y + h * 0.42), true, true);
            ctx.QuadraticBezierTo(new Point(midX, y + h * 0.5), new Point(tipX, y + h * 0.5), true, true);
            ctx.QuadraticBezierTo(new Point(midX, y + h * 0.5), new Point(midX, y + h * 0.58), true, true);
            ctx.LineTo(new Point(midX, y + h * 0.86), true, true);
            ctx.QuadraticBezierTo(new Point(midX, y + h), new Point(edgeX, y + h), true, true);
        }
        g.Freeze();
        return g;
    }

    public static double DistancePointToSegment(Point p, Point a, Point b)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y;
        double lenSq = dx * dx + dy * dy;
        if (lenSq < 0.0001) return (p - a).Length;
        double t = Math.Clamp(((p.X - a.X) * dx + (p.Y - a.Y) * dy) / lenSq, 0, 1);
        var proj = new Point(a.X + t * dx, a.Y + t * dy);
        return (p - proj).Length;
    }

    public static bool HitTestStroke(StrokeElement s, Point pt, double tolerance = 10)
    {
        double r = Math.Max(tolerance, s.Thickness * 0.6 + 6);
        if (s.Points.Count == 1)
            return (pt - new Point(s.Points[0].X, s.Points[0].Y)).Length <= r;
        for (int i = 0; i < s.Points.Count - 1; i++)
        {
            var a = new Point(s.Points[i].X, s.Points[i].Y);
            var b = new Point(s.Points[i + 1].X, s.Points[i + 1].Y);
            if (DistancePointToSegment(pt, a, b) <= r) return true;
        }
        return false;
    }

    public static Brush CreatePatternFillBrush(FillMode mode, string colorHex, string? endHex = null)
    {
        var primary = ParseColor(colorHex);
        switch (mode)
        {
            case FillMode.Transparent:
                return Brushes.Transparent;

            case FillMode.Gradient:
                var secondary = endHex != null ? ParseColor(endHex) : AdjustBrightness(primary, 0.65);
                var grad = new LinearGradientBrush(primary, secondary, new Point(0, 0), new Point(1, 1));
                grad.Freeze();
                return grad;

            case FillMode.PatternHatch:
                var hatchDg = new DrawingGroup();
                hatchDg.Children.Add(new GeometryDrawing(
                    new SolidColorBrush(Color.FromArgb(40, primary.R, primary.G, primary.B)), null,
                    new RectangleGeometry(new Rect(0, 0, 12, 12))));
                hatchDg.Children.Add(new GeometryDrawing(null,
                    new Pen(new SolidColorBrush(primary), 1.6),
                    new LineGeometry(new Point(0, 12), new Point(12, 0))));
                var hatchBrush = new DrawingBrush(hatchDg)
                {
                    TileMode = TileMode.Tile,
                    Viewport = new Rect(0, 0, 12, 12),
                    ViewportUnits = BrushMappingMode.Absolute
                };
                hatchBrush.Freeze();
                return hatchBrush;

            case FillMode.PatternCross:
                var crossDg = new DrawingGroup();
                crossDg.Children.Add(new GeometryDrawing(
                    new SolidColorBrush(Color.FromArgb(26, primary.R, primary.G, primary.B)), null,
                    new RectangleGeometry(new Rect(0, 0, 12, 12))));
                crossDg.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(primary), 1.2),
                    new LineGeometry(new Point(0, 12), new Point(12, 0))));
                crossDg.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(primary), 1.2),
                    new LineGeometry(new Point(0, 0), new Point(12, 12))));
                var crossBrush = new DrawingBrush(crossDg)
                {
                    TileMode = TileMode.Tile,
                    Viewport = new Rect(0, 0, 12, 12),
                    ViewportUnits = BrushMappingMode.Absolute
                };
                crossBrush.Freeze();
                return crossBrush;

            case FillMode.PatternDots:
                var dotDg = new DrawingGroup();
                dotDg.Children.Add(new GeometryDrawing(
                    new SolidColorBrush(Color.FromArgb(28, primary.R, primary.G, primary.B)), null,
                    new RectangleGeometry(new Rect(0, 0, 12, 12))));
                dotDg.Children.Add(new GeometryDrawing(
                    new SolidColorBrush(primary), null,
                    new EllipseGeometry(new Point(6, 6), 2.2, 2.2)));
                var dotBrush = new DrawingBrush(dotDg)
                {
                    TileMode = TileMode.Tile,
                    Viewport = new Rect(0, 0, 12, 12),
                    ViewportUnits = BrushMappingMode.Absolute
                };
                dotBrush.Freeze();
                return dotBrush;

            default:
                var solid = new SolidColorBrush(primary);
                solid.Freeze();
                return solid;
        }
    }
}
