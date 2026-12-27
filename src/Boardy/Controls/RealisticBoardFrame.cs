using System.Windows;
using System.Windows.Media;
using Boardy.Helpers;
using Boardy.Models;

namespace Boardy.Controls;

/// <summary>
/// Renders the realistic physical whiteboard frame, recessed inner shadow, metallic/wooden bevels,
/// corner hardware caps, glossy diagonal reflection, and optional physical marker tray with
/// sculpted markers/chalk and felt eraser.
/// </summary>
public sealed class RealisticBoardFrame : FrameworkElement
{
    public static readonly DependencyProperty AppearanceProperty =
        DependencyProperty.Register(nameof(Appearance), typeof(BoardAppearance), typeof(RealisticBoardFrame),
            new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public BoardAppearance? Appearance
    {
        get => (BoardAppearance?)GetValue(AppearanceProperty);
        set => SetValue(AppearanceProperty, value);
    }

    public Thickness ContentInset
    {
        get
        {
            var a = Appearance;
            if (a == null || a.Frame == FrameStyle.None) return new Thickness(0);
            double t = Math.Max(0, a.FrameThickness);
            return new Thickness(t);
        }
    }

    public RealisticBoardFrame()
    {
        IsHitTestVisible = false;
    }

    protected override void OnRender(DrawingContext dc)
    {
        var a = Appearance;
        double w = ActualWidth, h = ActualHeight;
        if (a == null || w <= 10 || h <= 10) return;

        double t = a.Frame == FrameStyle.None ? 0 : Math.Clamp(a.FrameThickness, 0, 32);
        double outerR = Math.Clamp(a.CornerRadius, 0, 28);
        double innerR = Math.Max(2, outerR - t * 0.45);

        // 1. Frame outer rim (with realistic material gradient)
        if (t > 0.5)
        {
            var outerGeom = new RectangleGeometry(new Rect(0, 0, w, h), outerR, outerR);
            var innerGeom = new RectangleGeometry(new Rect(t, t, Math.Max(1, w - 2 * t), Math.Max(1, h - 2 * t)), innerR, innerR);
            var frameRing = new CombinedGeometry(GeometryCombineMode.Exclude, outerGeom, innerGeom);

            Brush frameBrush = CreateFrameBrush(a.Frame, GeometryHelpers.ParseColor(a.FrameColorHex), w, h);
            dc.DrawGeometry(frameBrush, null, frameRing);

            // Top-left bevel highlight + bottom-right shade
            var outerBevelPen = new Pen(new SolidColorBrush(Color.FromArgb(a.Frame == FrameStyle.FrostedGlass ? (byte)130 : (byte)95, 255, 255, 255)), 1.2);
            dc.DrawRoundedRectangle(null, outerBevelPen, new Rect(0.6, 0.6, w - 1.2, h - 1.2), outerR, outerR);

            // Inner lip bevel shadow around board surface
            var innerLipPen = new Pen(new SolidColorBrush(Color.FromArgb(145, 10, 14, 22)), 2.2);
            dc.DrawRoundedRectangle(null, innerLipPen, new Rect(t - 0.5, t - 0.5, Math.Max(1, w - 2 * t + 1), Math.Max(1, h - 2 * t + 1)), innerR, innerR);

            // Recessed soft inner ambient shadow on top & left edges
            var topShadow = new LinearGradientBrush(Color.FromArgb(48, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), new Point(0, 0), new Point(0, 1));
            dc.DrawRectangle(topShadow, null, new Rect(t, t, Math.Max(0, w - 2 * t), 14));
            var leftShadow = new LinearGradientBrush(Color.FromArgb(34, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), new Point(0, 0), new Point(1, 0));
            dc.DrawRectangle(leftShadow, null, new Rect(t, t, 12, Math.Max(0, h - 2 * t)));

            // Optional corner protective brackets / brushed caps
            if (a.ShowCornerDetails && t >= 8)
                DrawCornerBrackets(dc, w, h, t, outerR, a.Frame);
        }

        // 2. Subtle physical studio lighting sheen / diagonal reflection across glossy or glass boards
        if (a.GlossIntensity > 0.03)
        {
            var innerRect = new Rect(t, t, Math.Max(1, w - 2 * t), Math.Max(1, h - 2 * t));
            dc.PushClip(new RectangleGeometry(innerRect, innerR, innerR));

            byte alpha = (byte)Math.Clamp(a.GlossIntensity * 46, 0, 56);
            var sheen = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0.85, 0.72),
                GradientStops =
                [
                    new GradientStop(Color.FromArgb(alpha, 255, 255, 255), 0.0),
                    new GradientStop(Color.FromArgb((byte)(alpha * 0.45), 255, 255, 255), 0.22),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 0.44),
                    new GradientStop(Color.FromArgb((byte)(alpha * 0.28), 255, 255, 255), 0.76),
                    new GradientStop(Color.FromArgb(0, 255, 255, 255), 1.0)
                ]
            };
            dc.DrawRectangle(sheen, null, innerRect);

            // Soft vignette on dark surfaces for authentic lighting falloff
            if (a.IsDarkSurface)
            {
                var vignette = new RadialGradientBrush
                {
                    Center = new Point(0.5, 0.45),
                    RadiusX = 0.72,
                    RadiusY = 0.72,
                    GradientStops =
                    [
                        new GradientStop(Color.FromArgb(0, 0, 0, 0), 0.4),
                        new GradientStop(Color.FromArgb(72, 0, 0, 0), 1.0)
                    ]
                };
                dc.DrawRectangle(vignette, null, innerRect);
            }
            dc.Pop();
        }

        // 3. Realistic physical marker tray along the bottom center of the frame
        if (a.ShowMarkerTray && w > 420 && h > 220)
            DrawMarkerTray(dc, w, h, t, a.IsDarkSurface, a.StyleId is BoardStyleId.DarkBlackboard or BoardStyleId.GreenChalkboard);
    }

    private static Brush CreateFrameBrush(FrameStyle style, Color tint, double w, double h) => style switch
    {
        FrameStyle.BrushedAluminum => new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops =
            [
                new GradientStop(Color.FromRgb(220, 227, 236), 0.0),
                new GradientStop(Color.FromRgb(166, 176, 189), 0.28),
                new GradientStop(Color.FromRgb(210, 218, 228), 0.55),
                new GradientStop(Color.FromRgb(128, 138, 152), 0.85),
                new GradientStop(Color.FromRgb(186, 194, 206), 1.0)
            ]
        },
        FrameStyle.WarmOak => new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 0.8),
            GradientStops =
            [
                new GradientStop(Color.FromRgb(198, 156, 109), 0.0),
                new GradientStop(Color.FromRgb(168, 124, 78), 0.35),
                new GradientStop(Color.FromRgb(189, 144, 96), 0.68),
                new GradientStop(Color.FromRgb(140, 99, 58), 1.0)
            ]
        },
        FrameStyle.DarkWalnut => new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops =
            [
                new GradientStop(Color.FromRgb(94, 68, 49), 0.0),
                new GradientStop(Color.FromRgb(64, 45, 32), 0.5),
                new GradientStop(Color.FromRgb(82, 58, 41), 0.8),
                new GradientStop(Color.FromRgb(48, 33, 23), 1.0)
            ]
        },
        FrameStyle.MatteBlackMetal => new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops =
            [
                new GradientStop(Color.FromRgb(56, 63, 75), 0.0),
                new GradientStop(Color.FromRgb(30, 35, 43), 0.5),
                new GradientStop(Color.FromRgb(46, 52, 62), 1.0)
            ]
        },
        FrameStyle.FrostedGlass => new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, 1),
            GradientStops =
            [
                new GradientStop(Color.FromArgb(170, 224, 242, 250), 0.0),
                new GradientStop(Color.FromArgb(110, 165, 204, 220), 0.5),
                new GradientStop(Color.FromArgb(165, 212, 235, 245), 1.0)
            ]
        },
        _ => new SolidColorBrush(tint)
    };

    private static void DrawCornerBrackets(DrawingContext dc, double w, double h, double t, double r, FrameStyle style)
    {
        Color capColor = style is FrameStyle.DarkWalnut or FrameStyle.MatteBlackMetal
            ? Color.FromRgb(74, 82, 96)
            : Color.FromRgb(148, 160, 174);
        var capBrush = new SolidColorBrush(capColor);
        var screwBrush = new SolidColorBrush(Color.FromRgb(220, 226, 234));
        var screwRim = new Pen(new SolidColorBrush(Color.FromArgb(130, 15, 23, 42)), 0.8);
        double arm = Math.Min(30, t * 2.1);

        // Top-left, Top-right, Bottom-left, Bottom-right small subtle screw dots
        var corners = new[]
        {
            new Point(t * 0.5, t * 0.5),
            new Point(w - t * 0.5, t * 0.5),
            new Point(t * 0.5, h - t * 0.5),
            new Point(w - t * 0.5, h - t * 0.5)
        };
        foreach (var c in corners)
        {
            dc.DrawEllipse(capBrush, null, c, Math.Min(5.2, t * 0.34), Math.Min(5.2, t * 0.34));
            dc.DrawEllipse(screwBrush, screwRim, c, Math.Min(2.4, t * 0.16), Math.Min(2.4, t * 0.16));
        }
        _ = arm;
    }

    private static void DrawMarkerTray(DrawingContext dc, double w, double h, double t, bool isDark, bool isChalk)
    {
        double trayW = Math.Min(360, w * 0.36);
        double trayH = 12;
        double trayX = (w - trayW) * 0.5;
        double trayY = h - Math.Max(t, 12) - 4;

        // Tray cast shadow
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(75, 0, 0, 0)), null,
            new Rect(trayX + 4, trayY + 5, trayW - 8, trayH + 2), 6, 6);

        // Metallic tray ledge
        var ledgeBrush = new LinearGradientBrush(
            isDark ? Color.FromRgb(92, 99, 112) : Color.FromRgb(226, 232, 240),
            isDark ? Color.FromRgb(50, 56, 66) : Color.FromRgb(148, 163, 184),
            new Point(0, 0), new Point(0, 1));
        dc.DrawRoundedRectangle(ledgeBrush, new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 0.8),
            new Rect(trayX, trayY, trayW, trayH), 5, 5);

        if (isChalk)
        {
            // Chalk sticks resting on the ledge
            DrawChalkStick(dc, trayX + 26, trayY - 4, 46, Color.FromRgb(252, 250, 242));
            DrawChalkStick(dc, trayX + 82, trayY - 4, 40, Color.FromRgb(254, 240, 138));
            DrawChalkStick(dc, trayX + 132, trayY - 4, 38, Color.FromRgb(186, 230, 253));
            DrawChalkStick(dc, trayX + 180, trayY - 4, 36, Color.FromRgb(254, 202, 202));
        }
        else
        {
            // Realistic dry-erase markers with colored caps
            DrawMarkerProp(dc, trayX + 22, trayY - 6, 62, Color.FromRgb(30, 41, 59));
            DrawMarkerProp(dc, trayX + 94, trayY - 6, 62, Color.FromRgb(37, 99, 235));
            DrawMarkerProp(dc, trayX + 166, trayY - 6, 62, Color.FromRgb(220, 38, 38));
        }

        // Physical felt board eraser prop sitting on right side of tray
        double ex = trayX + trayW - 76;
        double ey = trayY - 9;
        var eraserBody = new LinearGradientBrush(Color.FromRgb(51, 65, 85), Color.FromRgb(30, 41, 59), 90);
        dc.DrawRoundedRectangle(eraserBody, null, new Rect(ex, ey, 54, 10), 3, 3);
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(148, 163, 184)), null, new Rect(ex + 1, ey + 8, 52, 3));
    }

    private static void DrawMarkerProp(DrawingContext dc, double x, double y, double len, Color capColor)
    {
        // White barrel
        var barrel = new LinearGradientBrush(Color.FromRgb(255, 255, 255), Color.FromRgb(203, 213, 225), 90);
        dc.DrawRoundedRectangle(barrel, new Pen(new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)), 0.5),
            new Rect(x, y, len, 7.5), 3.5, 3.5);
        // Colored cap
        var cap = new LinearGradientBrush(GeometryHelpers.AdjustBrightness(capColor, 1.3), capColor, 90);
        dc.DrawRoundedRectangle(cap, null, new Rect(x + len - 20, y - 0.5, 20, 8.5), 3.2, 3.2);
        // End plug
        dc.DrawRoundedRectangle(new SolidColorBrush(capColor), null, new Rect(x, y + 0.8, 5, 5.8), 2, 2);
    }

    private static void DrawChalkStick(DrawingContext dc, double x, double y, double len, Color color)
    {
        var b = new LinearGradientBrush(color, GeometryHelpers.AdjustBrightness(color, 0.84), 90);
        dc.DrawRoundedRectangle(b, new Pen(new SolidColorBrush(Color.FromArgb(45, 0, 0, 0)), 0.4),
            new Rect(x, y, len, 6), 2.2, 2.2);
    }
}
