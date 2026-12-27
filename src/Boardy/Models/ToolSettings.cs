namespace Boardy.Models;

public enum DrawingTool
{
    Select,
    Pan,
    Pen,
    FineTipPen,
    ThickMarker,
    Highlighter,
    Pencil,
    Brush,
    Chalk,
    NeonPen,
    CalligraphyPen,
    Eraser,
    StrokeEraser,
    Shape,
    SmartShape,
    FillBucket,
    Eyedropper,
    Text,
    StickyNote,
    Connector
}

public enum ShapeKind
{
    Line,
    Arrow,
    DoubleArrow,
    Rectangle,
    RoundedRectangle,
    Circle,
    Ellipse,
    Triangle,
    Polygon,
    Star,
    Diamond,
    SpeechBubble,
    Cloud,
    LeftBracket,
    RightBracket,
    Freeform
}

public enum StrokeDashStyle
{
    Solid,
    Dashed,
    Dotted,
    DashDot
}

public enum FillMode
{
    Solid,
    Gradient,
    PatternHatch,
    PatternDots,
    PatternCross,
    Transparent,
    ReplaceColor
}

public enum AccessoryKind
{
    MagnetRed,
    MagnetBlue,
    MagnetGold,
    PushpinRed,
    PushpinYellow,
    PushpinGreen,
    TapeStrip,
    PaperSheet,
    CornerClip,
    MiniLabel,
    BoardEraserProp,
    MarkerProp
}

public enum TextAlignMode
{
    Left,
    Center,
    Right,
    Justify
}

public enum ListMode
{
    None,
    Bullets,
    Numbers
}

public sealed class ToolDefaults
{
    public double Thickness { get; set; } = 3.5;
    public double Opacity { get; set; } = 1.0;
    public double Smoothing { get; set; } = 0.65;
    public bool PressureSensitive { get; set; } = true;
    public StrokeDashStyle DashStyle { get; set; } = StrokeDashStyle.Solid;
    public string ColorHex { get; set; } = "#FF1E293B";

    public static ToolDefaults ForTool(DrawingTool tool, string defaultInkHex) => tool switch
    {
        DrawingTool.FineTipPen => new() { Thickness = 1.8, Opacity = 1.0, Smoothing = 0.72, ColorHex = defaultInkHex },
        DrawingTool.Pen => new() { Thickness = 3.6, Opacity = 1.0, Smoothing = 0.65, ColorHex = defaultInkHex },
        DrawingTool.ThickMarker => new() { Thickness = 9.5, Opacity = 0.94, Smoothing = 0.6, ColorHex = "#FF2563EB" },
        DrawingTool.Highlighter => new() { Thickness = 22.0, Opacity = 0.36, Smoothing = 0.75, ColorHex = "#FFFACC15", PressureSensitive = false },
        DrawingTool.Pencil => new() { Thickness = 2.4, Opacity = 0.78, Smoothing = 0.35, ColorHex = defaultInkHex },
        DrawingTool.Brush => new() { Thickness = 12.0, Opacity = 0.88, Smoothing = 0.7, ColorHex = "#FFDC2626" },
        DrawingTool.Chalk => new() { Thickness = 7.5, Opacity = 0.9, Smoothing = 0.4, ColorHex = "#FFFFFDF5" },
        DrawingTool.NeonPen => new() { Thickness = 6.0, Opacity = 1.0, Smoothing = 0.68, ColorHex = "#FF22D3EE" },
        DrawingTool.CalligraphyPen => new() { Thickness = 8.0, Opacity = 0.98, Smoothing = 0.75, ColorHex = defaultInkHex },
        DrawingTool.Eraser => new() { Thickness = 24.0, Opacity = 1.0, Smoothing = 0.2, PressureSensitive = false },
        DrawingTool.StrokeEraser => new() { Thickness = 16.0, Opacity = 1.0, Smoothing = 0.0, PressureSensitive = false },
        _ => new() { Thickness = 3.5, Opacity = 1.0, Smoothing = 0.6, ColorHex = defaultInkHex }
    };
}

public static class ColorPalettes
{
    public static readonly (string Name, string[] HexColors)[] Presets =
    [
        ("Marker Essentials", ["#FF1E293B", "#FFDC2626", "#FF2563EB", "#FF16A34A", "#FFEA580C", "#FF9333EA", "#FF0891B2", "#FFDB2777"]),
        ("Chalk Pastels",     ["#FFFFFFFF", "#FFFEF08A", "#FFBAE6FD", "#FFBBF7D0", "#FFFECACA", "#FFE9D5FF", "#FFFED7AA", "#FFFBCFE8"]),
        ("Neon Glow",         ["#FF22D3EE", "#FFF43F5E", "#FFA3E635", "#FFFACC15", "#FFC084FC", "#FFFB923C", "#FF2DD4BF", "#FFFF00FF"]),
        ("Blueprint & Ink",   ["#FF0F172A", "#FF334155", "#FF0284C7", "#FF0EA5E9", "#FF38BDF8", "#FF14B8A6", "#FFE11D48", "#FFF8FAFC"]),
        ("Earth & Cork",      ["#FF292524", "#FF78350F", "#FFB45309", "#FFD97706", "#FF65A30D", "#FF15803D", "#FF991B1B", "#FFFEF3C7"])
    ];
}
