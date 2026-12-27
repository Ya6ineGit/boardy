using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Boardy.Helpers;
using Boardy.Models;

namespace Boardy.Controls;

/// <summary>
/// Live minimap overview displaying all board elements and an interactive draggable viewport rectangle.
/// </summary>
public sealed class MinimapControl : FrameworkElement
{
    private BoardPage? _page;
    private Size _canvasSize = new(1000, 600);
    private Rect _worldBounds = new(-400, -300, 2000, 1400);
    private bool _dragging;

    public event EventHandler<Point>? NavigateRequested;

    public MinimapControl()
    {
        Width = 176;
        Height = 112;
        Cursor = Cursors.Hand;
        ClipToBounds = true;
    }

    public void UpdateState(BoardPage? page, Size viewportSize)
    {
        _page = page;
        _canvasSize = viewportSize;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 2 || h <= 2) return;

        var bgColor = _page != null
            ? GeometryHelpers.ParseColor(_page.Appearance.BackgroundColorHex)
            : Color.FromRgb(240, 244, 248);

        var outerRect = new Rect(0, 0, w, h);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(230, 18, 22, 30)),
            new Pen(new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)), 1), outerRect, 8, 8);

        if (_page == null) return;

        // Compute world bounds containing viewport + all elements
        double zoom = Math.Max(0.05, _page.Viewport.Zoom);
        var viewWorld = new Rect(
            -_page.Viewport.OffsetX / zoom,
            -_page.Viewport.OffsetY / zoom,
            _canvasSize.Width / zoom,
            _canvasSize.Height / zoom);

        double minX = viewWorld.Left, minY = viewWorld.Top, maxX = viewWorld.Right, maxY = viewWorld.Bottom;
        foreach (var el in _page.Elements.Where(e => e.IsVisible))
        {
            var b = GeometryHelpers.GetElementBounds(el);
            if (b.Left < minX) minX = b.Left;
            if (b.Top < minY) minY = b.Top;
            if (b.Right > maxX) maxX = b.Right;
            if (b.Bottom > maxY) maxY = b.Bottom;
        }
        double pad = 160;
        _worldBounds = new Rect(minX - pad, minY - pad, Math.Max(600, maxX - minX + pad * 2), Math.Max(400, maxY - minY + pad * 2));

        double scale = Math.Min((w - 10) / _worldBounds.Width, (h - 10) / _worldBounds.Height);
        double ox = 5 + ((w - 10) - _worldBounds.Width * scale) * 0.5;
        double oy = 5 + ((h - 10) - _worldBounds.Height * scale) * 0.5;

        // Draw miniature board surface
        var mapRect = new Rect(ox, oy, _worldBounds.Width * scale, _worldBounds.Height * scale);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(200, bgColor.R, bgColor.G, bgColor.B)), null, mapRect, 3, 3);

        // Draw element thumbnails
        foreach (var el in _page.Elements.Where(e => e.IsVisible))
        {
            var b = GeometryHelpers.GetElementBounds(el);
            var er = new Rect(ox + (b.X - _worldBounds.X) * scale, oy + (b.Y - _worldBounds.Y) * scale,
                Math.Max(2, b.Width * scale), Math.Max(2, b.Height * scale));
            var c = el switch
            {
                StrokeElement s => GeometryHelpers.ParseColor(s.ColorHex),
                ShapeElement sh => GeometryHelpers.ParseColor(sh.StrokeColorHex),
                StickyNoteElement sn => GeometryHelpers.ParseColor(sn.NoteColorHex),
                _ => Color.FromRgb(59, 130, 246)
            };
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(200, c.R, c.G, c.B)), null, er);
        }

        // Draw active viewport rectangle
        var vr = new Rect(
            ox + (viewWorld.X - _worldBounds.X) * scale,
            oy + (viewWorld.Y - _worldBounds.Y) * scale,
            Math.Max(8, viewWorld.Width * scale),
            Math.Max(8, viewWorld.Height * scale));
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(35, 59, 130, 246)),
            new Pen(new SolidColorBrush(Color.FromRgb(59, 130, 246)), 1.5), vr);
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _dragging = true;
        CaptureMouse();
        JumpTo(e.GetPosition(this));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_dragging) JumpTo(e.GetPosition(this));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        _dragging = false;
        ReleaseMouseCapture();
    }

    private void JumpTo(Point p)
    {
        double w = ActualWidth, h = ActualHeight;
        double scale = Math.Min((w - 10) / _worldBounds.Width, (h - 10) / _worldBounds.Height);
        double ox = 5 + ((w - 10) - _worldBounds.Width * scale) * 0.5;
        double oy = 5 + ((h - 10) - _worldBounds.Height * scale) * 0.5;
        double wx = _worldBounds.X + (p.X - ox) / scale;
        double wy = _worldBounds.Y + (p.Y - oy) / scale;
        NavigateRequested?.Invoke(this, new Point(wx, wy));
    }
}
