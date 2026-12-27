using System.Text.Json;
using System.Text.Json.Serialization;

namespace Boardy.Models;

public sealed class StrokePointData
{
    public double X { get; set; }
    public double Y { get; set; }
    public float Pressure { get; set; } = 0.5f;

    public StrokePointData() { }
    public StrokePointData(double x, double y, float pressure = 0.5f)
    {
        X = x; Y = y; Pressure = pressure;
    }
}

[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(StrokeElement), "stroke")]
[JsonDerivedType(typeof(ShapeElement), "shape")]
[JsonDerivedType(typeof(TextElement), "text")]
[JsonDerivedType(typeof(StickyNoteElement), "sticky")]
[JsonDerivedType(typeof(ImageElement), "image")]
[JsonDerivedType(typeof(GifElement), "gif")]
[JsonDerivedType(typeof(VideoElement), "video")]
[JsonDerivedType(typeof(AccessoryElement), "accessory")]
[JsonDerivedType(typeof(FloodFillElement), "fill")]
public abstract class BoardElement
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string LayerId { get; set; } = "default";
    public string? GroupId { get; set; }
    public string Name { get; set; } = "Object";
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public double Rotation { get; set; }
    public double Opacity { get; set; } = 1.0;
    public int ZIndex { get; set; }
    public bool IsLocked { get; set; }
    public bool IsVisible { get; set; } = true;
    public bool FlipX { get; set; }
    public bool FlipY { get; set; }
    public bool HasShadow { get; set; }

    public virtual BoardElement DeepClone()
    {
        var json = JsonSerializer.Serialize<BoardElement>(this, CloneJsonOptions);
        return JsonSerializer.Deserialize<BoardElement>(json, CloneJsonOptions)!;
    }

    public static readonly JsonSerializerOptions CloneJsonOptions = new()
    {
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };
}

public sealed class StrokeElement : BoardElement
{
    public DrawingTool Tool { get; set; } = DrawingTool.Pen;
    public string ColorHex { get; set; } = "#FF1E293B";
    public string? GradientEndColorHex { get; set; }
    public bool UseGradient { get; set; }
    public double Thickness { get; set; } = 3.5;
    public double Smoothing { get; set; } = 0.65;
    public bool PressureSensitive { get; set; } = true;
    public StrokeDashStyle DashStyle { get; set; } = StrokeDashStyle.Solid;
    public bool IsEraser { get; set; }
    public List<StrokePointData> Points { get; set; } = [];
    public int Seed { get; set; } = Random.Shared.Next();

    public void RecalculateBounds()
    {
        if (Points.Count == 0) { Width = Height = 0; return; }
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var p in Points)
        {
            if (p.X < minX) minX = p.X;
            if (p.Y < minY) minY = p.Y;
            if (p.X > maxX) maxX = p.X;
            if (p.Y > maxY) maxY = p.Y;
        }
        double pad = Math.Max(4, Thickness * (Tool == DrawingTool.NeonPen ? 2.2 : 1.0));
        X = minX - pad;
        Y = minY - pad;
        Width = Math.Max(8, (maxX - minX) + pad * 2);
        Height = Math.Max(8, (maxY - minY) + pad * 2);
    }

    public void TranslateBy(double dx, double dy)
    {
        X += dx;
        Y += dy;
        foreach (var p in Points)
        {
            p.X += dx;
            p.Y += dy;
        }
    }
}

public sealed class ShapeElement : BoardElement
{
    public ShapeKind ShapeKind { get; set; } = ShapeKind.Rectangle;
    public string StrokeColorHex { get; set; } = "#FF1E293B";
    public string FillColorHex { get; set; } = "#00000000";
    public string? GradientEndColorHex { get; set; }
    public bool UseGradientFill { get; set; }
    public FillMode FillMode { get; set; } = FillMode.Solid;
    public double StrokeThickness { get; set; } = 3.0;
    public StrokeDashStyle DashStyle { get; set; } = StrokeDashStyle.Solid;
    public double CornerRadius { get; set; } = 12.0;
    public int PolygonSides { get; set; } = 6;
    public double EndX { get; set; }
    public double EndY { get; set; }
    public string? LabelText { get; set; }
    public string? StartElementId { get; set; }
    public string? EndElementId { get; set; }
    public List<StrokePointData> FreeformPoints { get; set; } = [];
}

public sealed class TextElement : BoardElement
{
    public string Text { get; set; } = "Double-click to edit";
    public string FontFamily { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 22.0;
    public bool IsBold { get; set; }
    public bool IsItalic { get; set; }
    public bool IsUnderline { get; set; }
    public string ColorHex { get; set; } = "#FF1E293B";
    public string BackgroundHex { get; set; } = "#00000000";
    public string HighlightHex { get; set; } = "#00000000";
    public string BorderHex { get; set; } = "#00000000";
    public double BorderThickness { get; set; }
    public TextAlignMode Alignment { get; set; } = TextAlignMode.Left;
    public ListMode ListMode { get; set; } = ListMode.None;
    public bool IsRightToLeft { get; set; }
    public bool ShowBox { get; set; }
    public double CornerRadius { get; set; } = 6.0;
}

public sealed class StickyNoteElement : BoardElement
{
    public string Text { get; set; } = "Note...";
    public string NoteColorHex { get; set; } = "#FFFFF3A3";
    public string TextColorHex { get; set; } = "#FF292524";
    public string FontFamily { get; set; } = "Segoe UI";
    public double FontSize { get; set; } = 16.0;
    public bool IsBold { get; set; }
    public bool IsRightToLeft { get; set; }
    public bool ShowPin { get; set; } = true;
    public string PinColorHex { get; set; } = "#FFDC2626";
}

public sealed class ImageElement : BoardElement
{
    public string? AssetId { get; set; }
    public string? SourcePath { get; set; }
    public bool IsSvg { get; set; }
    public double CropLeft { get; set; }
    public double CropTop { get; set; }
    public double CropRight { get; set; }
    public double CropBottom { get; set; }
}

public sealed class GifElement : BoardElement
{
    public string? AssetId { get; set; }
    public string? SourcePath { get; set; }
    public bool IsPlaying { get; set; } = true;
    public bool Loop { get; set; } = true;
}

public sealed class VideoElement : BoardElement
{
    public string? AssetId { get; set; }
    public string? SourcePath { get; set; }
    public bool Loop { get; set; } = true;
    public bool IsMuted { get; set; }
    public double Volume { get; set; } = 0.8;
}

public sealed class AccessoryElement : BoardElement
{
    public AccessoryKind AccessoryKind { get; set; } = AccessoryKind.MagnetRed;
    public string AccentColorHex { get; set; } = "#FFDC2626";
    public string? LabelText { get; set; }
}

public sealed class FloodFillElement : BoardElement
{
    public string? AssetId { get; set; }
    public string ColorHex { get; set; } = "#FF38BDF8";
    public FillMode FillMode { get; set; } = FillMode.Solid;
    public string? GradientEndColorHex { get; set; }
}
