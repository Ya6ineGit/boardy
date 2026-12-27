using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using Boardy.Helpers;

namespace Boardy.Services;

/// <summary>
/// Lightweight offline SVG vector importer supporting path, rect, circle, ellipse,
/// line, polyline, polygon, basic fill/stroke styles, opacity, and group transforms.
/// </summary>
public static class SvgLoaderService
{
    public static (DrawingImage Image, double Width, double Height)? Load(Stream stream)
    {
        try
        {
            var doc = XDocument.Load(stream);
            var root = doc.Root;
            if (root == null) return null;

            double w = ParseLength(root.Attribute("width")?.Value, 300);
            double h = ParseLength(root.Attribute("height")?.Value, 300);

            var vb = root.Attribute("viewBox")?.Value;
            double vbX = 0, vbY = 0;
            if (!string.IsNullOrWhiteSpace(vb))
            {
                var parts = vb.Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length == 4)
                {
                    vbX = ParseDouble(parts[0], 0);
                    vbY = ParseDouble(parts[1], 0);
                    w = ParseDouble(parts[2], w);
                    h = ParseDouble(parts[3], h);
                }
            }

            var group = new DrawingGroup();
            if (vbX != 0 || vbY != 0)
                group.Transform = new TranslateTransform(-vbX, -vbY);
            group.ClipGeometry = new RectangleGeometry(new Rect(vbX, vbY, Math.Max(1, w), Math.Max(1, h)));

            ParseContainer(root, group, "#FF000000", null, 1.0);

            var img = new DrawingImage(group);
            img.Freeze();
            return (img, Math.Max(20, w), Math.Max(20, h));
        }
        catch
        {
            return null;
        }
    }

    private static void ParseContainer(XElement container, DrawingGroup target, string inheritedFill, string? inheritedStroke, double inheritedStrokeW)
    {
        foreach (var el in container.Elements())
        {
            string tag = el.Name.LocalName.ToLowerInvariant();
            string fillAttr = el.Attribute("fill")?.Value ?? inheritedFill;
            string? strokeAttr = el.Attribute("stroke")?.Value ?? inheritedStroke;
            double strokeW = ParseLength(el.Attribute("stroke-width")?.Value, inheritedStrokeW);
            double opacity = ParseDouble(el.Attribute("opacity")?.Value, 1.0);

            // Inline style attribute overrides
            var style = el.Attribute("style")?.Value;
            if (!string.IsNullOrWhiteSpace(style))
            {
                foreach (var pair in style.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = pair.Split(':');
                    if (kv.Length != 2) continue;
                    var k = kv[0].Trim().ToLowerInvariant();
                    var v = kv[1].Trim();
                    if (k == "fill") fillAttr = v;
                    else if (k == "stroke") strokeAttr = v;
                    else if (k == "stroke-width") strokeW = ParseLength(v, strokeW);
                    else if (k == "opacity") opacity = ParseDouble(v, opacity);
                }
            }

            Brush? fill = MakeBrush(fillAttr, opacity);
            Pen? pen = null;
            var strokeBrush = MakeBrush(strokeAttr, opacity);
            if (strokeBrush != null && strokeW > 0)
            {
                pen = new Pen(strokeBrush, strokeW) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                pen.Freeze();
            }

            if (tag == "g")
            {
                var sub = new DrawingGroup();
                ParseContainer(el, sub, fillAttr, strokeAttr, strokeW);
                target.Children.Add(sub);
                continue;
            }

            Geometry? geom = tag switch
            {
                "rect" => new RectangleGeometry(new Rect(
                    ParseLength(el.Attribute("x")?.Value, 0),
                    ParseLength(el.Attribute("y")?.Value, 0),
                    ParseLength(el.Attribute("width")?.Value, 0),
                    ParseLength(el.Attribute("height")?.Value, 0)),
                    ParseLength(el.Attribute("rx")?.Value, 0),
                    ParseLength(el.Attribute("ry")?.Value, ParseLength(el.Attribute("rx")?.Value, 0))),
                "circle" => new EllipseGeometry(
                    new Point(ParseLength(el.Attribute("cx")?.Value, 0), ParseLength(el.Attribute("cy")?.Value, 0)),
                    ParseLength(el.Attribute("r")?.Value, 0),
                    ParseLength(el.Attribute("r")?.Value, 0)),
                "ellipse" => new EllipseGeometry(
                    new Point(ParseLength(el.Attribute("cx")?.Value, 0), ParseLength(el.Attribute("cy")?.Value, 0)),
                    ParseLength(el.Attribute("rx")?.Value, 0),
                    ParseLength(el.Attribute("ry")?.Value, 0)),
                "line" => new LineGeometry(
                    new Point(ParseLength(el.Attribute("x1")?.Value, 0), ParseLength(el.Attribute("y1")?.Value, 0)),
                    new Point(ParseLength(el.Attribute("x2")?.Value, 0), ParseLength(el.Attribute("y2")?.Value, 0))),
                "path" => TryParsePath(el.Attribute("d")?.Value),
                "polygon" => ParsePoly(el.Attribute("points")?.Value, true),
                "polyline" => ParsePoly(el.Attribute("points")?.Value, false),
                _ => null
            };

            if (geom != null)
            {
                geom.Freeze();
                target.Children.Add(new GeometryDrawing(tag is "line" or "polyline" ? null : fill, pen, geom));
            }
        }
    }

    private static Geometry? TryParsePath(string? d)
    {
        if (string.IsNullOrWhiteSpace(d)) return null;
        try { return Geometry.Parse(d); } catch { return null; }
    }

    private static Geometry? ParsePoly(string? points, bool closed)
    {
        if (string.IsNullOrWhiteSpace(points)) return null;
        var tokens = points.Split([' ', ',', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < 4) return null;
        var g = new StreamGeometry();
        using var ctx = g.Open();
        ctx.BeginFigure(new Point(ParseDouble(tokens[0], 0), ParseDouble(tokens[1], 0)), closed, closed);
        for (int i = 2; i + 1 < tokens.Length; i += 2)
            ctx.LineTo(new Point(ParseDouble(tokens[i], 0), ParseDouble(tokens[i + 1], 0)), true, false);
        g.Freeze();
        return g;
    }

    private static Brush? MakeBrush(string? val, double opacity)
    {
        if (string.IsNullOrWhiteSpace(val) || val.Equals("none", StringComparison.OrdinalIgnoreCase) || val.Equals("transparent", StringComparison.OrdinalIgnoreCase))
            return null;
        if (val.StartsWith("url(", StringComparison.OrdinalIgnoreCase)) return null;
        var c = GeometryHelpers.ParseColor(val, Colors.Black);
        var b = new SolidColorBrush(c) { Opacity = Math.Clamp(opacity, 0, 1) };
        b.Freeze();
        return b;
    }

    private static double ParseLength(string? s, double fallback)
    {
        if (string.IsNullOrWhiteSpace(s)) return fallback;
        s = s.Trim().Replace("px", "").Replace("pt", "");
        return ParseDouble(s, fallback);
    }

    private static double ParseDouble(string? s, double fallback) =>
        double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
}
