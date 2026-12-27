using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Boardy.Helpers;
using Boardy.Models;
using Boardy.Services;

namespace Boardy.Controls;

/// <summary>
/// High-performance hardware-accelerated infinite whiteboard canvas supporting:
/// - 11 realistic board styles with procedural textures, lighting, patterns & custom images
/// - 11 freehand drawing tools (pen, fine-tip, marker, highlighter, pencil, brush, chalk, neon, calligraphy, eraser, stroke eraser)
/// - 16 geometric shape types + Smart Shape Recognition accept/reject
/// - Flood fill / Replace color with tolerance + gradient/pattern fills
/// - Eyedropper color sampling from live board surface
/// - Full Unicode / Arabic / RTL text & sticky notes with inline editing
/// - Images (PNG/JPG/BMP/WEBP/SVG), animated GIFs (live animation timer), and embedded Video playback
/// - Realistic physical accessories (magnets, pushpins, tape, paper sheets, corner clips, labels, props)
/// - Selection, multi-select marquee, resize & rotation handles, drag-and-drop, snap-to-grid, alignment guides
/// - Infinite pan/zoom centered on cursor
/// </summary>
public sealed class BoardCanvas : Grid
{
    private readonly ProjectFileService _projectService;
    private readonly Canvas _overlayHost = new() { ClipToBounds = true };
    private readonly Canvas _mediaLayer = new();
    private readonly Canvas _inlineEditorLayer = new();
    private readonly SurfaceRenderLayer _surfaceLayer;

    // Live interactive state
    private BoardPage? _page;
    private readonly List<BoardElement> _selected = [];
    private StrokeElement? _activeStroke;
    private ShapeElement? _activeShape;
    private Point _dragStartScreen;
    private Point _dragStartWorld;
    private Point _lastWorld;
    private bool _isPanning;
    private bool _isSpaceDown;
    private bool _isDrawing;
    private bool _isMovingSelection;
    private bool _isResizing;
    private bool _isRotating;
    private bool _isMarqueeSelecting;
    private int _resizeHandleIndex = -1;
    private Rect _marqueeWorld;
    private double _panStartOffsetX, _panStartOffsetY;
    private readonly Dictionary<string, (double X, double Y, double EndX, double EndY, double W, double H)> _moveOriginals = new();
    private double _rotateStartAngle;
    private double _elementStartRotation;
    private Rect _resizeStartBounds;
    private double? _guideX, _guideY;
    private Point? _hoverScreenPt;
    private bool _eraserMutated;
    private TextBox? _activeTextEditor;
    private BoardElement? _editingElement;

    // Smart shape suggestion state
    private StrokeElement? _pendingSmartSource;
    private ShapeRecognitionResult? _pendingSmartResult;

    // Media caches
    private readonly Dictionary<string, ImageSource> _imageCache = new();
    private readonly Dictionary<string, AnimatedGifData> _gifCache = new();
    private readonly Dictionary<string, (int FrameIdx, DateTime NextTick)> _gifPlayback = new();
    private readonly Dictionary<string, FrameworkElement> _hostedControls = new();
    private readonly DispatcherTimer _gifTimer;

    // Current tool configuration (kept synced by MainViewModel)
    public DrawingTool ActiveTool { get; set; } = DrawingTool.Pen;
    public ShapeKind ActiveShapeKind { get; set; } = ShapeKind.Rectangle;
    public string ActiveColorHex { get; set; } = "#FF1E293B";
    public string ActiveFillColorHex { get; set; } = "#00000000";
    public string ActiveGradientEndHex { get; set; } = "#FF60A5FA";
    public bool UseGradient { get; set; }
    public FillMode ActiveFillMode { get; set; } = FillMode.Solid;
    public int FillTolerance { get; set; } = 32;
    public double ActiveThickness { get; set; } = 3.6;
    public double ActiveOpacity { get; set; } = 1.0;
    public double ActiveSmoothing { get; set; } = 0.65;
    public bool PressureSensitive { get; set; } = true;
    public StrokeDashStyle ActiveDashStyle { get; set; } = StrokeDashStyle.Solid;
    public double ShapeCornerRadius { get; set; } = 12.0;
    public int PolygonSides { get; set; } = 6;
    public bool SnapToGrid { get; set; }
    public bool ShowSmartGuides { get; set; } = true;

    // Events for ViewModel / MainWindow
    public event EventHandler? BeforeMutate;
    public event EventHandler? DocumentChanged;
    public event EventHandler<IReadOnlyList<BoardElement>>? SelectionChanged;
    public event EventHandler<Color>? ColorSampled;
    public event EventHandler<Point>? CursorWorldMoved;
    public event EventHandler<double>? ZoomChanged;
    public event EventHandler<ShapeRecognitionResult?>? SmartShapeSuggested;
    public event EventHandler<string[]>? FilesDropped;
    public event EventHandler<string>? VideoFullscreenRequested;

    public IReadOnlyList<BoardElement> SelectedElements => _selected;
    public BoardPage? Page => _page;

    public BoardCanvas(ProjectFileService projectService)
    {
        _projectService = projectService;
        ClipToBounds = true;
        Focusable = true;
        AllowDrop = true;
        Background = Brushes.Transparent;

        _surfaceLayer = new SurfaceRenderLayer(this);
        Children.Add(_surfaceLayer);
        Children.Add(_mediaLayer);
        Children.Add(_overlayHost);
        Children.Add(_inlineEditorLayer);

        _overlayHost.IsHitTestVisible = false;
        _mediaLayer.ClipToBounds = true;
        _inlineEditorLayer.ClipToBounds = true;

        _gifTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _gifTimer.Tick += GifTimer_Tick;
        _gifTimer.Start();

        SizeChanged += (_, _) => { SyncHostedControls(); Redraw(); };
        DragOver += OnDragOver;
        Drop += OnDrop;
    }

    public void LoadPage(BoardPage? page)
    {
        CommitInlineTextEdit();
        ClearHostedVideoControls();
        _page = page;
        _selected.Clear();
        _pendingSmartSource = null;
        _pendingSmartResult = null;
        SmartShapeSuggested?.Invoke(this, null);
        SelectionChanged?.Invoke(this, _selected);
        SyncHostedControls();
        Redraw();
        if (_page != null) ZoomChanged?.Invoke(this, _page.Viewport.Zoom);
    }

    public void SetSpacePan(bool down)
    {
        _isSpaceDown = down;
        UpdateCursor();
    }

    public void ClearSelection()
    {
        if (_selected.Count == 0) return;
        _selected.Clear();
        SelectionChanged?.Invoke(this, _selected);
        Redraw();
    }

    public void SelectAll()
    {
        if (_page == null) return;
        _selected.Clear();
        foreach (var el in _page.Elements)
        {
            if (el.IsVisible && !el.IsLocked && IsLayerEditable(el.LayerId))
                _selected.Add(el);
        }
        SelectionChanged?.Invoke(this, _selected);
        Redraw();
    }

    public void SetSelection(IEnumerable<BoardElement> elements)
    {
        _selected.Clear();
        _selected.AddRange(elements);
        SelectionChanged?.Invoke(this, _selected);
        Redraw();
    }

    public void Redraw()
    {
        _surfaceLayer.InvalidateVisual();
        SyncHostedControlTransforms();
    }

    public void InvalidateAssetCaches()
    {
        _imageCache.Clear();
        _gifCache.Clear();
        SyncHostedControls();
        Redraw();
    }

    public void DisposeResources()
    {
        _gifTimer.Stop();
        ClearHostedVideoControls();
        _imageCache.Clear();
        _gifCache.Clear();
    }

    public void AcceptSmartShape()
    {
        if (_page == null || _pendingSmartSource == null || _pendingSmartResult == null) return;
        BeforeMutate?.Invoke(this, EventArgs.Empty);
        int idx = _page.Elements.IndexOf(_pendingSmartSource);
        if (idx >= 0) _page.Elements.RemoveAt(idx);
        var sh = _pendingSmartResult.Shape;
        sh.ZIndex = GetNextZIndex();
        _page.Elements.Add(sh);
        _pendingSmartSource = null;
        _pendingSmartResult = null;
        SmartShapeSuggested?.Invoke(this, null);
        DocumentChanged?.Invoke(this, EventArgs.Empty);
        Redraw();
    }

    public void RejectSmartShape()
    {
        _pendingSmartSource = null;
        _pendingSmartResult = null;
        SmartShapeSuggested?.Invoke(this, null);
        Redraw();
    }

    public void ZoomBy(double factor, Point? screenCenter = null)
    {
        if (_page == null) return;
        var center = screenCenter ?? new Point(ActualWidth * 0.5, ActualHeight * 0.5);
        double oldZoom = Math.Max(0.1, _page.Viewport.Zoom);
        double newZoom = Math.Clamp(oldZoom * factor, 0.12, 6.0);
        double worldX = (center.X - _page.Viewport.OffsetX) / oldZoom;
        double worldY = (center.Y - _page.Viewport.OffsetY) / oldZoom;
        _page.Viewport.Zoom = newZoom;
        _page.Viewport.OffsetX = center.X - worldX * newZoom;
        _page.Viewport.OffsetY = center.Y - worldY * newZoom;
        ZoomChanged?.Invoke(this, newZoom);
        Redraw();
    }

    public void ResetZoom()
    {
        if (_page == null) return;
        _page.Viewport.Zoom = 1.0;
        _page.Viewport.OffsetX = 0;
        _page.Viewport.OffsetY = 0;
        ZoomChanged?.Invoke(this, 1.0);
        Redraw();
    }

    public void ZoomToFit()
    {
        if (_page == null || ActualWidth <= 10 || ActualHeight <= 10) return;
        var bounds = ComputeContentBounds();
        if (bounds.IsEmpty)
        {
            ResetZoom();
            return;
        }
        double pad = 80;
        double scaleX = (ActualWidth - pad * 2) / Math.Max(100, bounds.Width);
        double scaleY = (ActualHeight - pad * 2) / Math.Max(100, bounds.Height);
        double zoom = Math.Clamp(Math.Min(scaleX, scaleY), 0.15, 2.5);
        _page.Viewport.Zoom = zoom;
        _page.Viewport.OffsetX = ActualWidth * 0.5 - (bounds.X + bounds.Width * 0.5) * zoom;
        _page.Viewport.OffsetY = ActualHeight * 0.5 - (bounds.Y + bounds.Height * 0.5) * zoom;
        ZoomChanged?.Invoke(this, zoom);
        Redraw();
    }

    public void NavigateToWorldCenter(Point worldCenter)
    {
        if (_page == null) return;
        double z = _page.Viewport.Zoom;
        _page.Viewport.OffsetX = ActualWidth * 0.5 - worldCenter.X * z;
        _page.Viewport.OffsetY = ActualHeight * 0.5 - worldCenter.Y * z;
        Redraw();
    }

    public Point ScreenToWorld(Point screenPt)
    {
        if (_page == null) return screenPt;
        double z = Math.Max(0.05, _page.Viewport.Zoom);
        return new Point((screenPt.X - _page.Viewport.OffsetX) / z, (screenPt.Y - _page.Viewport.OffsetY) / z);
    }

    public Point WorldToScreen(Point worldPt)
    {
        if (_page == null) return worldPt;
        double z = _page.Viewport.Zoom;
        return new Point(worldPt.X * z + _page.Viewport.OffsetX, worldPt.Y * z + _page.Viewport.OffsetY);
    }

    public Rect ComputeContentBounds()
    {
        if (_page == null || _page.Elements.Count == 0) return Rect.Empty;
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        bool any = false;
        foreach (var el in _page.Elements.Where(e => e.IsVisible))
        {
            var b = GeometryHelpers.GetElementBounds(el);
            minX = Math.Min(minX, b.Left);
            minY = Math.Min(minY, b.Top);
            maxX = Math.Max(maxX, b.Right);
            maxY = Math.Max(maxY, b.Bottom);
            any = true;
        }
        return any ? new Rect(minX, minY, Math.Max(10, maxX - minX), Math.Max(10, maxY - minY)) : Rect.Empty;
    }

    public BitmapSource RenderToBitmap(bool includeBackground = true, double dpiScale = 2.0)
    {
        double w = Math.Max(100, ActualWidth);
        double h = Math.Max(100, ActualHeight);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
        {
            if (includeBackground) RenderBackground(dc, new Size(w, h));
            RenderWorldElements(dc, showSelectionUi: false);
        }
        int pw = (int)Math.Ceiling(w * dpiScale);
        int ph = (int)Math.Ceiling(h * dpiScale);
        var rtb = new RenderTargetBitmap(pw, ph, 96 * dpiScale, 96 * dpiScale, PixelFormats.Pbgra32);
        rtb.Render(dv);
        rtb.Freeze();
        return rtb;
    }

    public void UpdateCursor()
    {
        if (_isSpaceDown || ActiveTool == DrawingTool.Pan) Cursor = _isPanning ? Cursors.SizeAll : Cursors.Hand;
        else if (ActiveTool == DrawingTool.Select) Cursor = Cursors.Arrow;
        else if (ActiveTool == DrawingTool.Text) Cursor = Cursors.IBeam;
        else if (ActiveTool == DrawingTool.Eyedropper) Cursor = Cursors.Cross;
        else if (ActiveTool == DrawingTool.FillBucket) Cursor = Cursors.Cross;
        else Cursor = Cursors.Pen;
    }

    public int GetNextZIndex() => _page == null || _page.Elements.Count == 0 ? 1 : _page.Elements.Max(e => e.ZIndex) + 1;

    private bool IsLayerEditable(string layerId)
    {
        if (_page == null) return false;
        var l = _page.Layers.FirstOrDefault(x => x.Id == layerId);
        return l == null || (l.IsVisible && !l.IsLocked);
    }

    private double GetLayerOpacity(string layerId)
    {
        if (_page == null) return 1.0;
        var l = _page.Layers.FirstOrDefault(x => x.Id == layerId);
        return l?.Opacity ?? 1.0;
    }

    private bool IsLayerVisible(string layerId)
    {
        if (_page == null) return true;
        var l = _page.Layers.FirstOrDefault(x => x.Id == layerId);
        return l?.IsVisible ?? true;
    }

    // ─────────────────────────────────────────────
    // Pointer & Keyboard Input Handling
    // ─────────────────────────────────────────────

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        double factor = e.Delta > 0 ? 1.12 : 1.0 / 1.12;
        ZoomBy(factor, e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (_page == null) return;
        Focus();

        // Don't hijack clicks meant for the inline text editor
        if (_activeTextEditor != null && _activeTextEditor.IsMouseOver) return;

        // If user clicked inside an active Video transport bar, let the control handle it
        if (e.OriginalSource is DependencyObject dep && IsInsideVideoControl(dep) && ActiveTool == DrawingTool.Select && e.ChangedButton == MouseButton.Left)
        {
            if (e.OriginalSource is System.Windows.Controls.Primitives.ButtonBase or Slider) return;
        }

        CommitInlineTextEdit();

        var screenPt = e.GetPosition(this);
        var worldPt = ScreenToWorld(screenPt);
        _dragStartScreen = screenPt;
        _dragStartWorld = worldPt;
        _lastWorld = worldPt;

        // Middle button or Space+Left or Pan tool -> Pan infinite canvas
        if (e.ChangedButton == MouseButton.Middle || ((_isSpaceDown || ActiveTool == DrawingTool.Pan) && e.ChangedButton == MouseButton.Left))
        {
            _isPanning = true;
            _panStartOffsetX = _page.Viewport.OffsetX;
            _panStartOffsetY = _page.Viewport.OffsetY;
            CaptureMouse();
            UpdateCursor();
            e.Handled = true;
            return;
        }

        if (e.ChangedButton != MouseButton.Left) return;

        // Eyedropper samples the live rendered board color
        if (ActiveTool == DrawingTool.Eyedropper)
        {
            SampleColorAt(screenPt);
            e.Handled = true;
            return;
        }

        // Flood fill bucket
        if (ActiveTool == DrawingTool.FillBucket)
        {
            ExecuteFloodFillAt(screenPt, worldPt);
            e.Handled = true;
            return;
        }

        // Text placement
        if (ActiveTool == DrawingTool.Text)
        {
            BeforeMutate?.Invoke(this, EventArgs.Empty);
            var textEl = new TextElement
            {
                LayerId = _page.ActiveLayerId,
                Name = "Text",
                Text = "",
                X = SnapValue(worldPt.X),
                Y = SnapValue(worldPt.Y),
                Width = 240,
                Height = 52,
                FontSize = Math.Max(14, ActiveThickness * 5.2),
                ColorHex = ActiveColorHex,
                ZIndex = GetNextZIndex()
            };
            _page.Elements.Add(textEl);
            _selected.Clear();
            _selected.Add(textEl);
            SelectionChanged?.Invoke(this, _selected);
            DocumentChanged?.Invoke(this, EventArgs.Empty);
            BeginInlineTextEdit(textEl);
            Redraw();
            e.Handled = true;
            return;
        }

        // Sticky note placement
        if (ActiveTool == DrawingTool.StickyNote)
        {
            BeforeMutate?.Invoke(this, EventArgs.Empty);
            var note = new StickyNoteElement
            {
                LayerId = _page.ActiveLayerId,
                Name = "Sticky Note",
                Text = "",
                X = SnapValue(worldPt.X - 95),
                Y = SnapValue(worldPt.Y - 95),
                Width = 190,
                Height = 180,
                NoteColorHex = "#FFFFF3A3",
                TextColorHex = "#FF292524",
                PinColorHex = "#FFDC2626",
                HasShadow = true,
                ZIndex = GetNextZIndex()
            };
            _page.Elements.Add(note);
            _selected.Clear();
            _selected.Add(note);
            SelectionChanged?.Invoke(this, _selected);
            DocumentChanged?.Invoke(this, EventArgs.Empty);
            BeginInlineTextEdit(note);
            Redraw();
            e.Handled = true;
            return;
        }

        // Selection tool
        if (ActiveTool == DrawingTool.Select)
        {
            HandleSelectMouseDown(screenPt, worldPt, e.ClickCount);
            e.Handled = true;
            return;
        }

        // Stroke eraser OR true geometric ink eraser (never damages background texture/grid!)
        if (ActiveTool is DrawingTool.StrokeEraser or DrawingTool.Eraser)
        {
            BeforeMutate?.Invoke(this, EventArgs.Empty);
            _isDrawing = true;
            _eraserMutated = false;
            CaptureMouse();
            if (ActiveTool == DrawingTool.StrokeEraser)
                EraseWholeStrokesAt(worldPt);
            else
                EraseInkAreaAt(worldPt);
            e.Handled = true;
            return;
        }

        // Shape / Connector tool
        if (ActiveTool is DrawingTool.Shape or DrawingTool.Connector)
        {
            BeforeMutate?.Invoke(this, EventArgs.Empty);
            _isDrawing = true;
            CaptureMouse();
            double sx = SnapValue(worldPt.X), sy = SnapValue(worldPt.Y);
            _activeShape = new ShapeElement
            {
                LayerId = _page.ActiveLayerId,
                Name = ActiveTool == DrawingTool.Connector ? "Connector" : ActiveShapeKind.ToString(),
                ShapeKind = ActiveTool == DrawingTool.Connector ? ShapeKind.Arrow : ActiveShapeKind,
                X = sx, Y = sy, EndX = sx, EndY = sy,
                Width = 2, Height = 2,
                StrokeColorHex = ActiveColorHex,
                FillColorHex = ActiveFillColorHex,
                GradientEndColorHex = UseGradient ? ActiveGradientEndHex : null,
                UseGradientFill = UseGradient,
                FillMode = ActiveFillMode,
                StrokeThickness = Math.Max(1.5, ActiveThickness),
                DashStyle = ActiveDashStyle,
                CornerRadius = ShapeCornerRadius,
                PolygonSides = PolygonSides,
                Opacity = ActiveOpacity,
                ZIndex = GetNextZIndex()
            };
            if (_activeShape.ShapeKind == ShapeKind.Freeform)
                _activeShape.FreeformPoints.Add(new StrokePointData(sx, sy));
            e.Handled = true;
            return;
        }

        // Freehand drawing tools (including SmartShape)
        BeforeMutate?.Invoke(this, EventArgs.Empty);
        _pendingSmartSource = null;
        _pendingSmartResult = null;
        SmartShapeSuggested?.Invoke(this, null);

        _isDrawing = true;
        CaptureMouse();
        float pressure = ExtractPressure(e);
        _activeStroke = new StrokeElement
        {
            LayerId = _page.ActiveLayerId,
            Name = ActiveTool.ToString(),
            Tool = ActiveTool == DrawingTool.SmartShape ? DrawingTool.Pen : ActiveTool,
            ColorHex = ActiveColorHex,
            GradientEndColorHex = UseGradient ? ActiveGradientEndHex : null,
            UseGradient = UseGradient,
            Thickness = ActiveThickness,
            Opacity = ActiveOpacity,
            Smoothing = ActiveSmoothing,
            PressureSensitive = PressureSensitive,
            DashStyle = ActiveDashStyle,
            IsEraser = false,
            ZIndex = GetNextZIndex(),
            Points = [new StrokePointData(worldPt.X, worldPt.Y, pressure)]
        };
        Redraw();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_page == null) return;
        var screenPt = e.GetPosition(this);
        var worldPt = ScreenToWorld(screenPt);
        _hoverScreenPt = screenPt;
        CursorWorldMoved?.Invoke(this, worldPt);

        if (!_isDrawing && ActiveTool is DrawingTool.Eraser or DrawingTool.StrokeEraser)
            _surfaceLayer.InvalidateVisual();

        if (_isPanning)
        {
            _page.Viewport.OffsetX = _panStartOffsetX + (screenPt.X - _dragStartScreen.X);
            _page.Viewport.OffsetY = _panStartOffsetY + (screenPt.Y - _dragStartScreen.Y);
            Redraw();
            return;
        }

        if (_isRotating && _selected.Count == 1)
        {
            var el = _selected[0];
            var b = GeometryHelpers.GetElementBounds(el);
            var center = new Point(b.X + b.Width * 0.5, b.Y + b.Height * 0.5);
            double angle = Math.Atan2(worldPt.Y - center.Y, worldPt.X - center.X) * 180.0 / Math.PI;
            double newRot = _elementStartRotation + (angle - _rotateStartAngle);
            if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                newRot = Math.Round(newRot / 15.0) * 15.0;
            el.Rotation = newRot;
            Redraw();
            return;
        }

        if (_isResizing && _selected.Count == 1)
        {
            ApplyResize(_selected[0], worldPt);
            Redraw();
            return;
        }

        if (_isMovingSelection && _selected.Count > 0)
        {
            double dx = worldPt.X - _dragStartWorld.X;
            double dy = worldPt.Y - _dragStartWorld.Y;
            ApplySmartGuidesAndSnap(ref dx, ref dy);

            foreach (var el in _selected)
            {
                if (!_moveOriginals.TryGetValue(el.Id, out var orig)) continue;
                if (el is StrokeElement st)
                {
                    double curDx = (orig.X + dx) - st.X;
                    double curDy = (orig.Y + dy) - st.Y;
                    st.TranslateBy(curDx, curDy);
                }
                else if (el is ShapeElement sh && sh.ShapeKind is ShapeKind.Line or ShapeKind.Arrow or ShapeKind.DoubleArrow)
                {
                    sh.X = orig.X + dx;
                    sh.Y = orig.Y + dy;
                    sh.EndX = orig.EndX + dx;
                    sh.EndY = orig.EndY + dy;
                }
                else
                {
                    el.X = orig.X + dx;
                    el.Y = orig.Y + dy;
                }
            }
            Redraw();
            return;
        }

        if (_isMarqueeSelecting)
        {
            _marqueeWorld = new Rect(_dragStartWorld, worldPt);
            Redraw();
            return;
        }

        if (_isDrawing)
        {
            if (ActiveTool == DrawingTool.StrokeEraser)
            {
                EraseWholeStrokesAt(worldPt);
                return;
            }
            if (ActiveTool == DrawingTool.Eraser)
            {
                EraseInkAlongSegment(_lastWorld, worldPt);
                _lastWorld = worldPt;
                return;
            }

            if (_activeShape != null)
            {
                double ex = SnapValue(worldPt.X), ey = SnapValue(worldPt.Y);
                if (_activeShape.ShapeKind == ShapeKind.Freeform)
                {
                    _activeShape.FreeformPoints.Add(new StrokePointData(ex, ey));
                    double minX = _activeShape.FreeformPoints.Min(p => p.X);
                    double minY = _activeShape.FreeformPoints.Min(p => p.Y);
                    double maxX = _activeShape.FreeformPoints.Max(p => p.X);
                    double maxY = _activeShape.FreeformPoints.Max(p => p.Y);
                    _activeShape.X = minX; _activeShape.Y = minY;
                    _activeShape.Width = Math.Max(4, maxX - minX);
                    _activeShape.Height = Math.Max(4, maxY - minY);
                }
                else if (_activeShape.ShapeKind is ShapeKind.Line or ShapeKind.Arrow or ShapeKind.DoubleArrow)
                {
                    if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    {
                        double dx = ex - _activeShape.X, dy = ey - _activeShape.Y;
                        double angle = Math.Round(Math.Atan2(dy, dx) / (Math.PI / 4)) * (Math.PI / 4);
                        double len = Math.Sqrt(dx * dx + dy * dy);
                        ex = _activeShape.X + Math.Cos(angle) * len;
                        ey = _activeShape.Y + Math.Sin(angle) * len;
                    }
                    _activeShape.EndX = ex;
                    _activeShape.EndY = ey;
                }
                else
                {
                    double x = Math.Min(_dragStartWorld.X, ex);
                    double y = Math.Min(_dragStartWorld.Y, ey);
                    double w = Math.Abs(ex - _dragStartWorld.X);
                    double h = Math.Abs(ey - _dragStartWorld.Y);
                    if (_activeShape.ShapeKind == ShapeKind.Circle || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                    {
                        double side = Math.Max(w, h);
                        w = h = side;
                    }
                    _activeShape.X = x; _activeShape.Y = y;
                    _activeShape.Width = w; _activeShape.Height = h;
                }
                Redraw();
                return;
            }

            if (_activeStroke != null)
            {
                if ((worldPt - _lastWorld).Length >= 1.2)
                {
                    _activeStroke.Points.Add(new StrokePointData(worldPt.X, worldPt.Y, ExtractPressure(e)));
                    _lastWorld = worldPt;
                    Redraw();
                }
            }
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (_page == null) return;
        ReleaseMouseCapture();

        _guideX = _guideY = null;

        if (_isPanning)
        {
            _isPanning = false;
            UpdateCursor();
            return;
        }

        if (_isMovingSelection || _isResizing || _isRotating)
        {
            _isMovingSelection = false;
            _isResizing = false;
            _isRotating = false;
            DocumentChanged?.Invoke(this, EventArgs.Empty);
            Redraw();
            return;
        }

        if (_isMarqueeSelecting)
        {
            _isMarqueeSelecting = false;
            _selected.Clear();
            foreach (var el in _page.Elements.Where(el => el.IsVisible && !el.IsLocked && IsLayerEditable(el.LayerId)))
            {
                if (_marqueeWorld.IntersectsWith(GeometryHelpers.GetElementBounds(el)))
                    _selected.Add(el);
            }
            SelectionChanged?.Invoke(this, _selected);
            Redraw();
            return;
        }

        if (_isDrawing)
        {
            _isDrawing = false;
            if (ActiveTool is DrawingTool.Eraser or DrawingTool.StrokeEraser)
            {
                if (_eraserMutated)
                {
                    _eraserMutated = false;
                    DocumentChanged?.Invoke(this, EventArgs.Empty);
                }
                Redraw();
                return;
            }

            if (_activeShape != null)
            {
                bool valid = _activeShape.ShapeKind is ShapeKind.Line or ShapeKind.Arrow or ShapeKind.DoubleArrow
                    ? (new Vector(_activeShape.EndX - _activeShape.X, _activeShape.EndY - _activeShape.Y)).Length > 4
                    : _activeShape.Width > 4 || _activeShape.Height > 4;
                if (valid)
                {
                    _page.Elements.Add(_activeShape);
                    DocumentChanged?.Invoke(this, EventArgs.Empty);
                }
                _activeShape = null;
                Redraw();
                return;
            }

            if (_activeStroke != null)
            {
                _activeStroke.RecalculateBounds();
                _page.Elements.Add(_activeStroke);
                var finished = _activeStroke;
                _activeStroke = null;
                DocumentChanged?.Invoke(this, EventArgs.Empty);

                // Trigger Smart Shape Recognition when using SmartShape tool
                if (ActiveTool == DrawingTool.SmartShape && !finished.IsEraser)
                {
                    var match = ShapeRecognitionService.Recognize(finished);
                    if (match != null)
                    {
                        _pendingSmartSource = finished;
                        _pendingSmartResult = match;
                        SmartShapeSuggested?.Invoke(this, match);
                    }
                }
                Redraw();
            }
        }
    }

    private void HandleSelectMouseDown(Point screenPt, Point worldPt, int clickCount)
    {
        if (_page == null) return;

        // 1. Check resize/rotate handles if exactly 1 item is selected
        if (_selected.Count == 1)
        {
            var sel = _selected[0];
            var bounds = GeometryHelpers.GetElementBounds(sel);
            var rotHandleScreen = GetRotationHandleScreenPoint(bounds);
            if ((screenPt - rotHandleScreen).Length <= 11)
            {
                BeforeMutate?.Invoke(this, EventArgs.Empty);
                _isRotating = true;
                var center = new Point(bounds.X + bounds.Width * 0.5, bounds.Y + bounds.Height * 0.5);
                _rotateStartAngle = Math.Atan2(worldPt.Y - center.Y, worldPt.X - center.X) * 180.0 / Math.PI;
                _elementStartRotation = sel.Rotation;
                CaptureMouse();
                return;
            }

            int handle = HitTestResizeHandle(bounds, screenPt);
            if (handle >= 0)
            {
                BeforeMutate?.Invoke(this, EventArgs.Empty);
                _isResizing = true;
                _resizeHandleIndex = handle;
                _resizeStartBounds = bounds;
                CaptureMouse();
                return;
            }
        }

        // 2. Hit test elements top-to-bottom
        var hit = HitTestElement(worldPt);
        if (hit != null)
        {
            // Double-click edits text / sticky note
            if (clickCount == 2 && hit is TextElement or StickyNoteElement)
            {
                _selected.Clear();
                _selected.Add(hit);
                SelectionChanged?.Invoke(this, _selected);
                BeginInlineTextEdit(hit);
                return;
            }

            bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);
            if (!shift && !_selected.Contains(hit))
            {
                _selected.Clear();
                _selected.Add(hit);
                // Select group members together
                if (!string.IsNullOrEmpty(hit.GroupId))
                {
                    foreach (var g in _page.Elements.Where(x => x.GroupId == hit.GroupId && x.Id != hit.Id && !x.IsLocked))
                        _selected.Add(g);
                }
            }
            else if (shift)
            {
                if (_selected.Contains(hit)) _selected.Remove(hit);
                else _selected.Add(hit);
            }

            SelectionChanged?.Invoke(this, _selected);

            if (_selected.Count > 0 && _selected.All(e => !e.IsLocked))
            {
                BeforeMutate?.Invoke(this, EventArgs.Empty);
                _isMovingSelection = true;
                _moveOriginals.Clear();
                foreach (var el in _selected)
                {
                    double ex = el is ShapeElement sh ? sh.EndX : 0;
                    double ey = el is ShapeElement sh2 ? sh2.EndY : 0;
                    _moveOriginals[el.Id] = (el.X, el.Y, ex, ey, el.Width, el.Height);
                }
                CaptureMouse();
            }
            Redraw();
        }
        else
        {
            if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
                _selected.Clear();
            SelectionChanged?.Invoke(this, _selected);
            _isMarqueeSelecting = true;
            _marqueeWorld = new Rect(worldPt, worldPt);
            CaptureMouse();
            Redraw();
        }
    }

    private BoardElement? HitTestElement(Point worldPt)
    {
        if (_page == null) return null;
        foreach (var el in _page.Elements.OrderByDescending(e => e.ZIndex))
        {
            if (!el.IsVisible || el.IsLocked || !IsLayerEditable(el.LayerId)) continue;
            if (el is StrokeElement st)
            {
                if (!st.IsEraser && GeometryHelpers.HitTestStroke(st, worldPt, 12)) return el;
            }
            else if (el is ShapeElement sh && sh.ShapeKind is ShapeKind.Line or ShapeKind.Arrow or ShapeKind.DoubleArrow)
            {
                if (GeometryHelpers.DistancePointToSegment(worldPt, new Point(sh.X, sh.Y), new Point(sh.EndX, sh.EndY)) <= Math.Max(10, sh.StrokeThickness + 6))
                    return el;
            }
            else
            {
                var r = GeometryHelpers.GetElementBounds(el);
                r.Inflate(4, 4);
                if (r.Contains(worldPt)) return el;
            }
        }
        return null;
    }

    private void EraseWholeStrokesAt(Point worldPt)
    {
        if (_page == null) return;
        double radius = Math.Max(12, ActiveThickness * 0.8);
        var toRemove = _page.Elements
            .OfType<StrokeElement>()
            .Where(s => !s.IsEraser && IsLayerEditable(s.LayerId) && GeometryHelpers.HitTestStroke(s, worldPt, radius))
            .ToList();
        if (toRemove.Count > 0)
        {
            foreach (var s in toRemove)
            {
                _page.Elements.Remove(s);
                _selected.Remove(s);
            }
            _eraserMutated = true;
            Redraw();
        }
    }

    private void EraseInkAlongSegment(Point from, Point to)
    {
        double radius = Math.Max(8, ActiveThickness * 0.55);
        double dist = (to - from).Length;
        double step = Math.Max(2.5, radius * 0.45);
        int samples = Math.Max(1, (int)Math.Ceiling(dist / step));
        bool any = false;
        for (int i = 1; i <= samples; i++)
        {
            double t = i / (double)samples;
            var pt = new Point(from.X + (to.X - from.X) * t, from.Y + (to.Y - from.Y) * t);
            if (EraseInkCircle(pt, radius)) any = true;
        }
        if (any) _eraserMutated = true;
        Redraw();
    }

    private void EraseInkAreaAt(Point worldPt)
    {
        double radius = Math.Max(8, ActiveThickness * 0.55);
        if (EraseInkCircle(worldPt, radius)) _eraserMutated = true;
        Redraw();
    }

    /// <summary>
    /// True non-destructive geometric ink eraser: removes only stroke points/segments inside
    /// the eraser circle and splits affected strokes cleanly into untouched fragments.
    /// Never paints over or damages background textures, grids, images, text, or shapes.
    /// </summary>
    private bool EraseInkCircle(Point center, double radius)
    {
        if (_page == null) return false;
        bool modified = false;
        var toRemove = new List<StrokeElement>();
        var toAdd = new List<StrokeElement>();

        double maxSegStep = Math.Max(2.5, radius * 0.32);

        foreach (var st in _page.Elements.OfType<StrokeElement>().ToList())
        {
            if (st.IsEraser || !st.IsVisible || st.IsLocked || !IsLayerEditable(st.LayerId) || st.Points.Count == 0)
                continue;

            // Fast bounding-box reject
            if (center.X + radius < st.X || center.X - radius > st.X + st.Width ||
                center.Y + radius < st.Y || center.Y - radius > st.Y + st.Height)
                continue;

            double hitRad = radius + st.Thickness * 0.35;
            double hitRadSq = hitRad * hitRad;

            bool strokeHit = false;
            var runs = new List<List<StrokePointData>>();
            var currentRun = new List<StrokePointData>();

            void FlushRun()
            {
                if (currentRun.Count > 0)
                {
                    runs.Add(currentRun);
                    currentRun = [];
                }
            }

            if (st.Points.Count == 1)
            {
                var p = st.Points[0];
                double dx = p.X - center.X, dy = p.Y - center.Y;
                if (dx * dx + dy * dy <= hitRadSq) strokeHit = true;
                else currentRun.Add(p);
                FlushRun();
            }
            else
            {
                for (int i = 0; i < st.Points.Count - 1; i++)
                {
                    var a = st.Points[i];
                    var b = st.Points[i + 1];
                    double distSeg = GeometryHelpers.DistancePointToSegment(center, new Point(a.X, a.Y), new Point(b.X, b.Y));

                    if (distSeg > hitRad)
                    {
                        if (currentRun.Count == 0) currentRun.Add(a);
                        currentRun.Add(b);
                    }
                    else
                    {
                        strokeHit = true;
                        double segLen = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
                        int subs = Math.Max(1, (int)Math.Ceiling(segLen / maxSegStep));
                        for (int k = 0; k <= subs; k++)
                        {
                            if (i > 0 && k == 0) continue;
                            double t = k / (double)subs;
                            double px = a.X + (b.X - a.X) * t;
                            double py = a.Y + (b.Y - a.Y) * t;
                            float pr = a.Pressure + (b.Pressure - a.Pressure) * (float)t;
                            double dx = px - center.X, dy = py - center.Y;
                            if (dx * dx + dy * dy > hitRadSq)
                                currentRun.Add(new StrokePointData(px, py, pr));
                            else
                                FlushRun();
                        }
                    }
                }
                FlushRun();
            }

            if (!strokeHit) continue;
            modified = true;
            toRemove.Add(st);
            _selected.Remove(st);

            foreach (var run in runs)
            {
                if (run.Count < 1) continue;
                var frag = new StrokeElement
                {
                    LayerId = st.LayerId,
                    GroupId = st.GroupId,
                    Name = st.Name,
                    Tool = st.Tool,
                    ColorHex = st.ColorHex,
                    GradientEndColorHex = st.GradientEndColorHex,
                    UseGradient = st.UseGradient,
                    Thickness = st.Thickness,
                    Smoothing = st.Smoothing,
                    PressureSensitive = st.PressureSensitive,
                    DashStyle = st.DashStyle,
                    Opacity = st.Opacity,
                    ZIndex = st.ZIndex,
                    Seed = st.Seed,
                    Points = run
                };
                frag.RecalculateBounds();
                toAdd.Add(frag);
            }
        }

        if (modified)
        {
            foreach (var r in toRemove) _page.Elements.Remove(r);
            foreach (var a in toAdd) _page.Elements.Add(a);
        }
        return modified;
    }

    private void SampleColorAt(Point screenPt)
    {
        try
        {
            var bmp = RenderToBitmap(includeBackground: true, dpiScale: 1.0);
            int px = Math.Clamp((int)screenPt.X, 0, bmp.PixelWidth - 1);
            int py = Math.Clamp((int)screenPt.Y, 0, bmp.PixelHeight - 1);
            var pixel = new byte[4];
            bmp.CopyPixels(new Int32Rect(px, py, 1, 1), pixel, 4, 0);
            var c = Color.FromArgb(255, pixel[2], pixel[1], pixel[0]);
            ColorSampled?.Invoke(this, c);
        }
        catch { }
    }

    private void ExecuteFloodFillAt(Point screenPt, Point worldPt)
    {
        if (_page == null) return;
        try
        {
            var targetColor = GeometryHelpers.ParseColor(ActiveColorHex);
            Color? endColor = UseGradient ? GeometryHelpers.ParseColor(ActiveGradientEndHex) : null;
            var raster = RenderToBitmap(includeBackground: true, dpiScale: 1.0);
            var worldBounds = new Rect(ScreenToWorld(new Point(0, 0)), ScreenToWorld(new Point(raster.PixelWidth, raster.PixelHeight)));
            int sx = Math.Clamp((int)screenPt.X, 0, raster.PixelWidth - 1);
            int sy = Math.Clamp((int)screenPt.Y, 0, raster.PixelHeight - 1);

            var result = FloodFillService.Execute(raster, sx, sy, worldBounds, targetColor, endColor, ActiveFillMode, FillTolerance, _page.ActiveLayerId);
            if (result != null)
            {
                BeforeMutate?.Invoke(this, EventArgs.Empty);
                var (el, pngBytes) = result.Value;
                _projectService.RegisterAsset(pngBytes, ".png", el.AssetId);
                el.ZIndex = GetNextZIndex();
                _page.Elements.Add(el);
                DocumentChanged?.Invoke(this, EventArgs.Empty);
                Redraw();
            }
        }
        catch { }
        _ = worldPt;
    }

    private double SnapValue(double v)
    {
        if (!SnapToGrid || _page == null) return v;
        double step = Math.Max(8, _page.Appearance.GridSpacing);
        return Math.Round(v / step) * step;
    }

    private void ApplySmartGuidesAndSnap(ref double dx, ref double dy)
    {
        _guideX = _guideY = null;
        if (_page == null || _selected.Count == 0) return;

        var first = _selected[0];
        if (!_moveOriginals.TryGetValue(first.Id, out var orig)) return;
        double newX = orig.X + dx, newY = orig.Y + dy;

        if (SnapToGrid)
        {
            newX = SnapValue(newX);
            newY = SnapValue(newY);
            dx = newX - orig.X;
            dy = newY - orig.Y;
        }
        else if (ShowSmartGuides)
        {
            double thresh = 6.0 / Math.Max(0.2, _page.Viewport.Zoom);
            foreach (var other in _page.Elements)
            {
                if (_selected.Contains(other) || !other.IsVisible) continue;
                var ob = GeometryHelpers.GetElementBounds(other);
                if (Math.Abs(newX - ob.Left) < thresh) { dx = ob.Left - orig.X; _guideX = ob.Left; }
                else if (Math.Abs(newX + orig.W * 0.5 - (ob.Left + ob.Width * 0.5)) < thresh)
                { dx = (ob.Left + ob.Width * 0.5 - orig.W * 0.5) - orig.X; _guideX = ob.Left + ob.Width * 0.5; }

                if (Math.Abs(newY - ob.Top) < thresh) { dy = ob.Top - orig.Y; _guideY = ob.Top; }
                else if (Math.Abs(newY + orig.H * 0.5 - (ob.Top + ob.Height * 0.5)) < thresh)
                { dy = (ob.Top + ob.Height * 0.5 - orig.H * 0.5) - orig.Y; _guideY = ob.Top + ob.Height * 0.5; }
            }
        }
    }

    private void ApplyResize(BoardElement el, Point worldPt)
    {
        if (el is ShapeElement sh && sh.ShapeKind is ShapeKind.Line or ShapeKind.Arrow or ShapeKind.DoubleArrow)
        {
            if (_resizeHandleIndex == 0) { sh.X = SnapValue(worldPt.X); sh.Y = SnapValue(worldPt.Y); }
            else { sh.EndX = SnapValue(worldPt.X); sh.EndY = SnapValue(worldPt.Y); }
            return;
        }

        double l = _resizeStartBounds.Left, t = _resizeStartBounds.Top;
        double r = _resizeStartBounds.Right, b = _resizeStartBounds.Bottom;
        double wx = SnapValue(worldPt.X), wy = SnapValue(worldPt.Y);

        switch (_resizeHandleIndex)
        {
            case 0: l = wx; t = wy; break; // TL
            case 1: t = wy; break;          // T
            case 2: r = wx; t = wy; break; // TR
            case 3: r = wx; break;          // R
            case 4: r = wx; b = wy; break; // BR
            case 5: b = wy; break;          // B
            case 6: l = wx; b = wy; break; // BL
            case 7: l = wx; break;          // L
        }

        if (r - l < 24) r = l + 24;
        if (b - t < 24) b = t + 24;

        if (el is StrokeElement st && st.Points.Count > 0)
        {
            double oldW = Math.Max(1, st.Width), oldH = Math.Max(1, st.Height);
            double sx = (r - l) / oldW, sy = (b - t) / oldH;
            foreach (var p in st.Points)
            {
                p.X = l + (p.X - st.X) * sx;
                p.Y = t + (p.Y - st.Y) * sy;
            }
        }

        el.X = l; el.Y = t;
        el.Width = r - l; el.Height = b - t;
    }

    private Point[] GetResizeHandlesScreen(Rect bounds)
    {
        double l = bounds.Left, t = bounds.Top, r = bounds.Right, b = bounds.Bottom;
        double mx = (l + r) * 0.5, my = (t + b) * 0.5;
        return
        [
            WorldToScreen(new Point(l, t)),
            WorldToScreen(new Point(mx, t)),
            WorldToScreen(new Point(r, t)),
            WorldToScreen(new Point(r, my)),
            WorldToScreen(new Point(r, b)),
            WorldToScreen(new Point(mx, b)),
            WorldToScreen(new Point(l, b)),
            WorldToScreen(new Point(l, my))
        ];
    }

    private Point GetRotationHandleScreenPoint(Rect bounds)
    {
        var topMid = WorldToScreen(new Point(bounds.Left + bounds.Width * 0.5, bounds.Top));
        return new Point(topMid.X, topMid.Y - 26);
    }

    private int HitTestResizeHandle(Rect bounds, Point screenPt)
    {
        var handles = GetResizeHandlesScreen(bounds);
        for (int i = 0; i < handles.Length; i++)
            if ((screenPt - handles[i]).Length <= 9) return i;
        return -1;
    }

    private static float ExtractPressure(MouseEventArgs e)
    {
        if (e.StylusDevice != null)
        {
            var pts = e.StylusDevice.GetStylusPoints(null);
            if (pts.Count > 0) return Math.Clamp(pts[^1].PressureFactor, 0.1f, 1.0f);
        }
        return 0.55f;
    }

    // ─────────────────────────────────────────────
    // Inline Text & Sticky Note Editor
    // ─────────────────────────────────────────────

    public void BeginInlineTextEdit(BoardElement el)
    {
        CommitInlineTextEdit();
        _editingElement = el;

        string text = "";
        string fontFamily = "Segoe UI";
        double fontSize = 20;
        bool bold = false, italic = false, rtl = false;
        Color fg = Colors.Black;
        TextAlignment align = TextAlignment.Left;

        if (el is TextElement tx)
        {
            text = tx.Text; fontFamily = tx.FontFamily; fontSize = tx.FontSize;
            bold = tx.IsBold; italic = tx.IsItalic; rtl = tx.IsRightToLeft;
            fg = GeometryHelpers.ParseColor(tx.ColorHex);
            align = tx.Alignment switch { TextAlignMode.Center => TextAlignment.Center, TextAlignMode.Right => TextAlignment.Right, TextAlignMode.Justify => TextAlignment.Justify, _ => TextAlignment.Left };
        }
        else if (el is StickyNoteElement sn)
        {
            text = sn.Text; fontFamily = sn.FontFamily; fontSize = sn.FontSize;
            bold = sn.IsBold; rtl = sn.IsRightToLeft;
            fg = GeometryHelpers.ParseColor(sn.TextColorHex);
        }
        else return;

        double z = _page?.Viewport.Zoom ?? 1.0;
        var pos = WorldToScreen(new Point(el.X, el.Y));
        _activeTextEditor = new TextBox
        {
            Text = text,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = new FontFamily(fontFamily),
            FontSize = Math.Max(11, fontSize * z),
            FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = italic ? FontStyles.Italic : FontStyles.Normal,
            Foreground = new SolidColorBrush(fg),
            Background = new SolidColorBrush(Color.FromArgb(el is StickyNoteElement ? (byte)220 : (byte)32, 255, 255, 255)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(59, 130, 246)),
            BorderThickness = new Thickness(1.5),
            Padding = new Thickness(el is StickyNoteElement ? 12 : 6),
            TextAlignment = align,
            FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            Width = Math.Max(160, el.Width * z),
            MinHeight = Math.Max(44, el.Height * z)
        };
        Canvas.SetLeft(_activeTextEditor, pos.X);
        Canvas.SetTop(_activeTextEditor, pos.Y);
        _activeTextEditor.LostFocus += (_, _) => CommitInlineTextEdit();
        _activeTextEditor.KeyDown += (_, ke) =>
        {
            if (ke.Key == Key.Escape) { CommitInlineTextEdit(); ke.Handled = true; }
        };

        _inlineEditorLayer.Children.Add(_activeTextEditor);
        Dispatcher.BeginInvoke(() => { _activeTextEditor?.Focus(); _activeTextEditor?.SelectAll(); }, DispatcherPriority.Input);
    }

    public void CommitInlineTextEdit()
    {
        if (_activeTextEditor == null || _editingElement == null) return;
        string val = _activeTextEditor.Text;
        if (_editingElement is TextElement tx)
        {
            tx.Text = string.IsNullOrWhiteSpace(val) ? "Text" : val;
            tx.Height = Math.Max(36, _activeTextEditor.ActualHeight / Math.Max(0.1, _page?.Viewport.Zoom ?? 1.0));
        }
        else if (_editingElement is StickyNoteElement sn)
        {
            sn.Text = val;
        }
        _inlineEditorLayer.Children.Clear();
        _activeTextEditor = null;
        _editingElement = null;
        DocumentChanged?.Invoke(this, EventArgs.Empty);
        Redraw();
    }

    // ─────────────────────────────────────────────
    // Hosted Video Controls & Animated GIF Timer
    // ─────────────────────────────────────────────

    public void SyncHostedControls()
    {
        var activeVideoIds = _page?.Elements.OfType<VideoElement>().Where(v => v.IsVisible).Select(v => v.Id).ToHashSet() ?? [];
        var toRemove = _hostedControls.Keys.Where(id => !activeVideoIds.Contains(id)).ToList();
        foreach (var id in toRemove)
        {
            if (_hostedControls[id] is VideoBoardControl vc) vc.DisposePlayer();
            _mediaLayer.Children.Remove(_hostedControls[id]);
            _hostedControls.Remove(id);
        }

        if (_page == null) return;
        foreach (var vid in _page.Elements.OfType<VideoElement>().Where(v => v.IsVisible))
        {
            if (!_hostedControls.ContainsKey(vid.Id))
            {
                try
                {
                    string? path = !string.IsNullOrEmpty(vid.SourcePath) && File.Exists(vid.SourcePath)
                        ? vid.SourcePath
                        : _projectService.MaterializeAssetToTempFile(vid.AssetId);
                    var ctrl = new VideoBoardControl(vid, path);
                    ctrl.FullscreenRequested += (_, p) => VideoFullscreenRequested?.Invoke(this, p);
                    _hostedControls[vid.Id] = ctrl;
                    _mediaLayer.Children.Add(ctrl);
                }
                catch { }
            }
        }
        SyncHostedControlTransforms();
    }

    private void SyncHostedControlTransforms()
    {
        if (_page == null) return;
        double z = _page.Viewport.Zoom;
        foreach (var vid in _page.Elements.OfType<VideoElement>())
        {
            if (!_hostedControls.TryGetValue(vid.Id, out var ctrl)) continue;
            ctrl.Visibility = (vid.IsVisible && IsLayerVisible(vid.LayerId)) ? Visibility.Visible : Visibility.Collapsed;
            var pos = WorldToScreen(new Point(vid.X, vid.Y));
            Canvas.SetLeft(ctrl, pos.X);
            Canvas.SetTop(ctrl, pos.Y);
            ctrl.Width = Math.Max(140, vid.Width * z);
            ctrl.Height = Math.Max(100, vid.Height * z);
            ctrl.Opacity = vid.Opacity * GetLayerOpacity(vid.LayerId);
            ctrl.RenderTransformOrigin = new Point(0.5, 0.5);
            var tg = new TransformGroup();
            if (vid.FlipX || vid.FlipY) tg.Children.Add(new ScaleTransform(vid.FlipX ? -1 : 1, vid.FlipY ? -1 : 1));
            if (Math.Abs(vid.Rotation) > 0.01) tg.Children.Add(new RotateTransform(vid.Rotation));
            ctrl.RenderTransform = tg;
        }
    }

    private void ClearHostedVideoControls()
    {
        foreach (var c in _hostedControls.Values)
            if (c is VideoBoardControl vc) vc.DisposePlayer();
        _hostedControls.Clear();
        _mediaLayer.Children.Clear();
    }

    private static bool IsInsideVideoControl(DependencyObject? d)
    {
        while (d != null)
        {
            if (d is VideoBoardControl) return true;
            d = VisualTreeHelper.GetParent(d);
        }
        return false;
    }

    private void GifTimer_Tick(object? sender, EventArgs e)
    {
        if (_page == null) return;
        bool needRedraw = false;
        var now = DateTime.UtcNow;
        foreach (var gif in _page.Elements.OfType<GifElement>().Where(g => g.IsVisible && g.IsPlaying))
        {
            var data = GetOrLoadGif(gif);
            if (data == null || data.Frames.Count <= 1) continue;
            if (!_gifPlayback.TryGetValue(gif.Id, out var state))
            {
                _gifPlayback[gif.Id] = (0, now + data.Frames[0].Delay);
                needRedraw = true;
                continue;
            }
            if (now >= state.NextTick)
            {
                int next = state.FrameIdx + 1;
                if (next >= data.Frames.Count)
                {
                    if (!gif.Loop) { gif.IsPlaying = false; continue; }
                    next = 0;
                }
                _gifPlayback[gif.Id] = (next, now + data.Frames[next].Delay);
                needRedraw = true;
            }
        }
        if (needRedraw) _surfaceLayer.InvalidateVisual();
    }

    private AnimatedGifData? GetOrLoadGif(GifElement gif)
    {
        string key = gif.AssetId ?? gif.SourcePath ?? "";
        if (string.IsNullOrEmpty(key)) return null;
        if (_gifCache.TryGetValue(key, out var cached)) return cached;

        try
        {
            Stream? stream = null;
            var bytes = _projectService.GetAssetBytes(gif.AssetId);
            if (bytes != null) stream = new MemoryStream(bytes);
            else if (!string.IsNullOrEmpty(gif.SourcePath) && File.Exists(gif.SourcePath)) stream = File.OpenRead(gif.SourcePath);
            if (stream != null)
            {
                using (stream)
                {
                    var loaded = GifDecoderService.Load(stream);
                    if (loaded != null) { _gifCache[key] = loaded; return loaded; }
                }
            }
        }
        catch { }
        return null;
    }

    private ImageSource? GetOrLoadImage(string? assetId, string? path, bool isSvg = false)
    {
        string key = assetId ?? path ?? "";
        if (string.IsNullOrEmpty(key)) return null;
        if (_imageCache.TryGetValue(key, out var cached)) return cached;

        try
        {
            var bytes = _projectService.GetAssetBytes(assetId);
            if (isSvg)
            {
                Stream? s = bytes != null ? new MemoryStream(bytes) : (!string.IsNullOrEmpty(path) && File.Exists(path) ? File.OpenRead(path) : null);
                if (s != null)
                {
                    using (s)
                    {
                        var svg = SvgLoaderService.Load(s);
                        if (svg != null) { _imageCache[key] = svg.Value.Image; return svg.Value.Image; }
                    }
                }
                return null;
            }

            var bi = new BitmapImage();
            bi.BeginInit();
            bi.CacheOption = BitmapCacheOption.OnLoad;
            if (bytes != null) bi.StreamSource = new MemoryStream(bytes);
            else if (!string.IsNullOrEmpty(path) && File.Exists(path)) bi.UriSource = new Uri(path, UriKind.Absolute);
            else return null;
            bi.EndInit();
            bi.Freeze();
            _imageCache[key] = bi;
            return bi;
        }
        catch { return null; }
    }

    // ─────────────────────────────────────────────
    // Drag & Drop Files From Windows Explorer
    // ─────────────────────────────────────────────

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            FilesDropped?.Invoke(this, files);
    }

    // ─────────────────────────────────────────────
    // Core Rendering Pipeline
    // ─────────────────────────────────────────────

    private void RenderBackground(DrawingContext dc, Size size)
    {
        if (_page == null)
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(size));
            return;
        }

        var a = _page.Appearance;
        var rect = new Rect(size);
        var baseColor = GeometryHelpers.AdjustBrightness(GeometryHelpers.ParseColor(a.BackgroundColorHex), a.Brightness);

        if (a.StyleId == BoardStyleId.CustomImage && (!string.IsNullOrEmpty(a.CustomBackgroundAssetId) || !string.IsNullOrEmpty(a.CustomBackgroundPath)))
        {
            var img = GetOrLoadImage(a.CustomBackgroundAssetId, a.CustomBackgroundPath);
            if (img != null)
            {
                dc.DrawImage(img, rect);
            }
            else
            {
                dc.DrawRectangle(new SolidColorBrush(baseColor), null, rect);
            }
        }
        else if (a.Texture == SurfaceTextureKind.Transparent)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)Math.Clamp(baseColor.A * a.Brightness, 12, 220), baseColor.R, baseColor.G, baseColor.B)), null, rect);
        }
        else
        {
            var texBrush = BoardTextureGenerator.GetSurfaceTextureBrush(a.Texture, a.TextureIntensity, baseColor);
            dc.DrawRectangle(texBrush, null, rect);
        }

        // Subtle vertical ambient light wash matching physical room lighting
        if (a.Texture != SurfaceTextureKind.Transparent)
        {
            var secColor = GeometryHelpers.AdjustBrightness(GeometryHelpers.ParseColor(a.SecondaryColorHex), a.Brightness);
            var wash = new LinearGradientBrush(
                Color.FromArgb(16, 255, 255, 255),
                Color.FromArgb(32, secColor.R, secColor.G, secColor.B),
                new Point(0, 0), new Point(0, 1));
            dc.DrawRectangle(wash, null, rect);
        }

        // Grid / Dotted / Blueprint / Ruled / Isometric background patterns
        if (a.ShowGrid && a.Pattern != BoardPattern.None)
            RenderPattern(dc, size, a);

        // Optional canvas boundary outline
        if (_page.UseCanvasBounds)
        {
            dc.PushTransform(new TranslateTransform(_page.Viewport.OffsetX, _page.Viewport.OffsetY));
            dc.PushTransform(new ScaleTransform(_page.Viewport.Zoom, _page.Viewport.Zoom));
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(140, 59, 130, 246)), 2.5 / _page.Viewport.Zoom)
            { DashStyle = DashStyles.Dash };
            dc.DrawRectangle(null, pen, new Rect(0, 0, _page.CanvasWidth, _page.CanvasHeight));
            dc.Pop(); dc.Pop();
        }
    }

    private void RenderPattern(DrawingContext dc, Size size, BoardAppearance a)
    {
        double zoom = Math.Max(0.1, _page!.Viewport.Zoom);
        double step = Math.Max(12, a.GridSpacing) * zoom;
        if (step < 8) return;

        double ox = ((_page.Viewport.OffsetX % step) + step) % step;
        double oy = ((_page.Viewport.OffsetY % step) + step) % step;
        var gridColor = GeometryHelpers.ParseColor(a.GridColorHex);
        var pen = new Pen(new SolidColorBrush(gridColor), 1.0);
        var majorPen = new Pen(new SolidColorBrush(Color.FromArgb((byte)Math.Min(255, gridColor.A * 1.9), gridColor.R, gridColor.G, gridColor.B)), 1.4);

        switch (a.Pattern)
        {
            case BoardPattern.SquareGrid:
                for (double x = ox; x < size.Width; x += step) dc.DrawLine(pen, new Point(x, 0), new Point(x, size.Height));
                for (double y = oy; y < size.Height; y += step) dc.DrawLine(pen, new Point(0, y), new Point(size.Width, y));
                break;

            case BoardPattern.BlueprintGrid:
                int colIdx = (int)Math.Floor(-_page.Viewport.OffsetX / step);
                for (double x = ox; x < size.Width; x += step, colIdx++)
                    dc.DrawLine(colIdx % 4 == 0 ? majorPen : pen, new Point(x, 0), new Point(x, size.Height));
                int rowIdx = (int)Math.Floor(-_page.Viewport.OffsetY / step);
                for (double y = oy; y < size.Height; y += step, rowIdx++)
                    dc.DrawLine(rowIdx % 4 == 0 ? majorPen : pen, new Point(0, y), new Point(size.Width, y));
                break;

            case BoardPattern.RuledLines:
                for (double y = oy; y < size.Height; y += step)
                    dc.DrawLine(pen, new Point(0, y), new Point(size.Width, y));
                break;

            case BoardPattern.DottedGrid:
                var dotBrush = new SolidColorBrush(gridColor);
                double r = Math.Clamp(1.5 * Math.Sqrt(zoom), 1.0, 2.8);
                for (double y = oy; y < size.Height; y += step)
                    for (double x = ox; x < size.Width; x += step)
                        dc.DrawEllipse(dotBrush, null, new Point(x, y), r, r);
                break;

            case BoardPattern.IsometricDots:
                var isoBrush = new SolidColorBrush(gridColor);
                double ir = Math.Clamp(1.4 * Math.Sqrt(zoom), 1.0, 2.4);
                int row = 0;
                for (double y = oy; y < size.Height; y += step * 0.866, row++)
                {
                    double shift = (row % 2 == 1) ? step * 0.5 : 0;
                    for (double x = ox + shift - step; x < size.Width; x += step)
                        dc.DrawEllipse(isoBrush, null, new Point(x, y), ir, ir);
                }
                break;
        }
    }

    private void RenderWorldElements(DrawingContext dc, bool showSelectionUi)
    {
        if (_page == null) return;
        dc.PushTransform(new TranslateTransform(_page.Viewport.OffsetX, _page.Viewport.OffsetY));
        dc.PushTransform(new ScaleTransform(_page.Viewport.Zoom, _page.Viewport.Zoom));

        foreach (var el in _page.Elements.OrderBy(e => e.ZIndex))
        {
            if (!el.IsVisible || !IsLayerVisible(el.LayerId)) continue;
            if (el is VideoElement) continue; // Rendered via hosted VideoBoardControl
            RenderElement(dc, el, GetLayerOpacity(el.LayerId));
        }

        // Active live previews
        if (_activeStroke != null) RenderStroke(dc, _activeStroke, 1.0);
        if (_activeShape != null) RenderShape(dc, _activeShape, 1.0);

        // Pending smart shape suggestion preview
        if (_pendingSmartResult != null)
        {
            var preview = (ShapeElement)_pendingSmartResult.Shape.DeepClone();
            preview.StrokeColorHex = "#FF2563EB";
            preview.DashStyle = StrokeDashStyle.Dashed;
            preview.StrokeThickness = Math.Max(2.5, preview.StrokeThickness);
            RenderShape(dc, preview, 0.9);
        }

        // Alignment guides
        if (showSelectionUi && (_guideX.HasValue || _guideY.HasValue))
        {
            var gPen = new Pen(new SolidColorBrush(Color.FromArgb(200, 236, 72, 153)), 1.2 / Math.Max(0.2, _page.Viewport.Zoom))
            { DashStyle = DashStyles.Dash };
            if (_guideX.HasValue) dc.DrawLine(gPen, new Point(_guideX.Value, -5000), new Point(_guideX.Value, 5000));
            if (_guideY.HasValue) dc.DrawLine(gPen, new Point(-5000, _guideY.Value), new Point(5000, _guideY.Value));
        }

        dc.Pop();
        dc.Pop();

        // Selection adorners drawn in crisp screen coordinates
        if (showSelectionUi) RenderSelectionOverlay(dc);
    }

    private void RenderElement(DrawingContext dc, BoardElement el, double layerOpacity)
    {
        double opacity = el.Opacity * layerOpacity;
        var bounds = GeometryHelpers.GetElementBounds(el);
        double cx = bounds.X + bounds.Width * 0.5, cy = bounds.Y + bounds.Height * 0.5;
        bool hasTransform = Math.Abs(el.Rotation) > 0.01 || el.FlipX || el.FlipY;
        if (hasTransform)
        {
            var tg = new TransformGroup();
            if (el.FlipX || el.FlipY) tg.Children.Add(new ScaleTransform(el.FlipX ? -1 : 1, el.FlipY ? -1 : 1, cx, cy));
            if (Math.Abs(el.Rotation) > 0.01) tg.Children.Add(new RotateTransform(el.Rotation, cx, cy));
            dc.PushTransform(tg);
        }

        switch (el)
        {
            case StrokeElement st: RenderStroke(dc, st, opacity); break;
            case ShapeElement sh: RenderShape(dc, sh, opacity); break;
            case TextElement tx: RenderText(dc, tx, opacity); break;
            case StickyNoteElement sn: RenderStickyNote(dc, sn, opacity); break;
            case ImageElement img: RenderImage(dc, img, opacity); break;
            case GifElement gif: RenderGif(dc, gif, opacity); break;
            case AccessoryElement acc: RenderAccessory(dc, acc, opacity); break;
            case FloodFillElement fl: RenderFloodFill(dc, fl, opacity); break;
        }

        if (hasTransform) dc.Pop();
    }

    private void RenderStroke(DrawingContext dc, StrokeElement st, double opacity)
    {
        if (st.Points.Count == 0 || st.IsEraser) return;
        var baseColor = GeometryHelpers.ParseColor(st.ColorHex);

        Brush brush;
        if (!st.IsEraser && st.UseGradient && !string.IsNullOrEmpty(st.GradientEndColorHex))
        {
            var endC = GeometryHelpers.ParseColor(st.GradientEndColorHex);
            var grad = new LinearGradientBrush(baseColor, endC, new Point(0, 0), new Point(1, 1));
            grad.Freeze();
            brush = grad;
        }
        else
        {
            var sb = new SolidColorBrush(baseColor) { Opacity = opacity };
            sb.Freeze();
            brush = sb;
        }

        var geom = GeometryHelpers.BuildSmoothStrokeGeometry(st.Points, st.Smoothing);
        var dash = GeometryHelpers.GetDashCollection(st.DashStyle);

        if (st.Tool == DrawingTool.NeonPen && !st.IsEraser)
        {
            // Multi-layer glowing neon halo
            var glow1 = new Pen(new SolidColorBrush(Color.FromArgb(42, baseColor.R, baseColor.G, baseColor.B)), st.Thickness * 4.0)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            var glow2 = new Pen(new SolidColorBrush(Color.FromArgb(105, baseColor.R, baseColor.G, baseColor.B)), st.Thickness * 2.1)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            var core = new Pen(new SolidColorBrush(Color.FromArgb(245, 255, 255, 255)), Math.Max(1.6, st.Thickness * 0.65))
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(null, glow1, geom);
            dc.DrawGeometry(null, glow2, geom);
            dc.DrawGeometry(null, core, geom);
            return;
        }

        if (st.Tool == DrawingTool.Chalk && !st.IsEraser)
        {
            // Textured dusty chalk stroke using deterministic speckles along segments
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(185, baseColor.R, baseColor.G, baseColor.B)) { Opacity = opacity }, st.Thickness)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(null, pen, geom);
            var rng = new Random(st.Seed);
            var dustBrush = new SolidColorBrush(Color.FromArgb(95, baseColor.R, baseColor.G, baseColor.B)) { Opacity = opacity };
            for (int i = 0; i < st.Points.Count; i += 2)
            {
                var p = st.Points[i];
                for (int k = 0; k < 3; k++)
                {
                    double jx = (rng.NextDouble() - 0.5) * st.Thickness * 1.45;
                    double jy = (rng.NextDouble() - 0.5) * st.Thickness * 1.45;
                    dc.DrawEllipse(dustBrush, null, new Point(p.X + jx, p.Y + jy), 0.9 + rng.NextDouble() * 1.4, 0.8 + rng.NextDouble() * 1.2);
                }
            }
            return;
        }

        if (st.Tool == DrawingTool.Pencil && !st.IsEraser)
        {
            var p1 = new Pen(new SolidColorBrush(Color.FromArgb(150, baseColor.R, baseColor.G, baseColor.B)) { Opacity = opacity }, st.Thickness)
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            var p2 = new Pen(new SolidColorBrush(Color.FromArgb(80, baseColor.R, baseColor.G, baseColor.B)) { Opacity = opacity }, Math.Max(0.8, st.Thickness * 0.55))
            { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round, DashStyle = new DashStyle([3, 1.5], 0.4) };
            dc.DrawGeometry(null, p1, geom);
            dc.DrawGeometry(null, p2, geom);
            return;
        }

        if (st.Tool == DrawingTool.CalligraphyPen && !st.IsEraser && st.Points.Count >= 2)
        {
            // Angled chisel nib segments
            var nibBrush = new SolidColorBrush(baseColor) { Opacity = opacity };
            double nib = st.Thickness * 1.25;
            double ang = -Math.PI / 4;
            var offset = new Vector(Math.Cos(ang) * nib * 0.5, Math.Sin(ang) * nib * 0.5);
            var cg = new StreamGeometry();
            using (var ctx = cg.Open())
            {
                for (int i = 0; i < st.Points.Count - 1; i++)
                {
                    var a = new Point(st.Points[i].X, st.Points[i].Y);
                    var b = new Point(st.Points[i + 1].X, st.Points[i + 1].Y);
                    ctx.BeginFigure(a - offset, true, true);
                    ctx.LineTo(a + offset, true, false);
                    ctx.LineTo(b + offset, true, false);
                    ctx.LineTo(b - offset, true, false);
                }
            }
            cg.Freeze();
            dc.DrawGeometry(nibBrush, null, cg);
            return;
        }

        if (st.Tool == DrawingTool.Highlighter && !st.IsEraser)
        {
            var pen = new Pen(new SolidColorBrush(Color.FromArgb(95, baseColor.R, baseColor.G, baseColor.B)) { Opacity = opacity }, st.Thickness)
            { StartLineCap = PenLineCap.Square, EndLineCap = PenLineCap.Square, LineJoin = PenLineJoin.Round };
            dc.DrawGeometry(null, pen, geom);
            return;
        }

        // Standard Pen, FineTipPen, ThickMarker, Brush (with optional pressure modulation), or Eraser
        if (st.PressureSensitive && !st.IsEraser && st.Points.Count >= 3 && dash == null && (st.Tool == DrawingTool.Brush || st.Tool == DrawingTool.Pen))
        {
            for (int i = 0; i < st.Points.Count - 1; i++)
            {
                var p0 = st.Points[i];
                var p1 = st.Points[i + 1];
                double pf = 0.55 + (p0.Pressure + p1.Pressure) * 0.45;
                var segPen = new Pen(brush, Math.Max(0.8, st.Thickness * pf))
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.DrawLine(segPen, new Point(p0.X, p0.Y), new Point(p1.X, p1.Y));
            }
        }
        else
        {
            var pen = new Pen(brush, st.Thickness)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round,
                LineJoin = PenLineJoin.Round
            };
            if (dash != null) pen.DashStyle = new DashStyle(dash, 0);
            dc.DrawGeometry(null, pen, geom);
        }
    }

    private void RenderShape(DrawingContext dc, ShapeElement sh, double opacity)
    {
        var geom = GeometryHelpers.BuildShapeGeometry(sh);
        bool lineLike = sh.ShapeKind is ShapeKind.Line or ShapeKind.Arrow or ShapeKind.DoubleArrow or ShapeKind.LeftBracket or ShapeKind.RightBracket or ShapeKind.Freeform;

        if (sh.HasShadow)
        {
            dc.PushTransform(new TranslateTransform(3, 5));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(44 * opacity), 0, 0, 0)), null, geom);
            dc.Pop();
        }

        Brush? fill = null;
        if (!lineLike)
        {
            var fc = GeometryHelpers.ParseColor(sh.FillColorHex);
            if (fc.A > 0 || sh.FillMode != FillMode.Solid)
            {
                fill = GeometryHelpers.CreatePatternFillBrush(
                    sh.UseGradientFill ? FillMode.Gradient : sh.FillMode,
                    sh.FillColorHex,
                    sh.GradientEndColorHex);
            }
        }

        var sc = GeometryHelpers.ParseColor(sh.StrokeColorHex);
        var pen = new Pen(new SolidColorBrush(sc) { Opacity = opacity }, sh.StrokeThickness)
        {
            StartLineCap = PenLineCap.Round,
            EndLineCap = PenLineCap.Round,
            LineJoin = PenLineJoin.Round
        };
        var dash = GeometryHelpers.GetDashCollection(sh.DashStyle);
        if (dash != null) pen.DashStyle = new DashStyle(dash, 0);

        if (opacity < 0.999) dc.PushOpacity(opacity);
        dc.DrawGeometry(fill, pen, geom);
        if (opacity < 0.999) dc.Pop();

        // Centered label text (used by generated flowcharts, tables, mind maps, etc.)
        if (!string.IsNullOrEmpty(sh.LabelText) && !lineLike)
        {
            var lblColor = GeometryHelpers.ParseColor(sh.StrokeColorHex);
            var ft = new FormattedText(
                sh.LabelText,
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal),
                13.5,
                new SolidColorBrush(lblColor),
                96.0)
            {
                MaxTextWidth = Math.Max(16, sh.Width - 10),
                TextAlignment = TextAlignment.Center
            };
            dc.DrawText(ft, new Point(sh.X + 5, sh.Y + (sh.Height - ft.Height) * 0.5));
        }
    }

    private void RenderText(DrawingContext dc, TextElement tx, double opacity)
    {
        if (tx == _editingElement) return;
        var rect = new Rect(tx.X, tx.Y, Math.Max(40, tx.Width), Math.Max(28, tx.Height));
        var bg = GeometryHelpers.ParseColor(tx.BackgroundHex);
        var border = GeometryHelpers.ParseColor(tx.BorderHex);

        if (tx.ShowBox || bg.A > 0 || border.A > 0)
        {
            dc.DrawRoundedRectangle(
                bg.A > 0 ? new SolidColorBrush(bg) { Opacity = opacity } : null,
                border.A > 0 ? new Pen(new SolidColorBrush(border) { Opacity = opacity }, Math.Max(1, tx.BorderThickness)) : null,
                rect, tx.CornerRadius, tx.CornerRadius);
        }

        string display = FormatListText(tx.Text, tx.ListMode);
        if (string.IsNullOrEmpty(display)) display = " ";
        var ft = new FormattedText(
            display,
            CultureInfo.CurrentCulture,
            tx.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            new Typeface(new FontFamily(tx.FontFamily), tx.IsItalic ? FontStyles.Italic : FontStyles.Normal, tx.IsBold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
            tx.FontSize,
            new SolidColorBrush(GeometryHelpers.ParseColor(tx.ColorHex)) { Opacity = opacity },
            96.0)
        {
            MaxTextWidth = Math.Max(40, tx.Width - 12),
            TextAlignment = tx.Alignment switch { TextAlignMode.Center => TextAlignment.Center, TextAlignMode.Right => TextAlignment.Right, TextAlignMode.Justify => TextAlignment.Justify, _ => TextAlignment.Left }
        };
        if (tx.IsUnderline) ft.SetTextDecorations(TextDecorations.Underline);

        var hl = GeometryHelpers.ParseColor(tx.HighlightHex);
        if (hl.A > 0)
            dc.DrawRectangle(new SolidColorBrush(hl) { Opacity = opacity }, null, new Rect(tx.X + 4, tx.Y + 4, Math.Min(tx.Width - 8, ft.Width + 6), ft.Height + 2));

        dc.DrawText(ft, new Point(tx.X + 6, tx.Y + 5));
    }

    private static string FormatListText(string raw, ListMode mode)
    {
        if (mode == ListMode.None || string.IsNullOrEmpty(raw)) return raw;
        var lines = raw.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i])) continue;
            lines[i] = mode == ListMode.Bullets ? $"•  {lines[i]}" : $"{i + 1}.  {lines[i]}";
        }
        return string.Join("\n", lines);
    }

    private void RenderStickyNote(DrawingContext dc, StickyNoteElement sn, double opacity)
    {
        if (sn == _editingElement) return;
        var rect = new Rect(sn.X, sn.Y, Math.Max(80, sn.Width), Math.Max(80, sn.Height));
        var c = GeometryHelpers.ParseColor(sn.NoteColorHex);

        // Realistic cast shadow + subtle paper curl
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(58 * opacity), 0, 0, 0)), null,
            new Rect(rect.X + 4, rect.Y + 7, rect.Width, rect.Height), 4, 4);

        var paperBrush = new LinearGradientBrush(
            GeometryHelpers.AdjustBrightness(c, 1.04),
            GeometryHelpers.AdjustBrightness(c, 0.94),
            new Point(0, 0), new Point(0, 1))
        { Opacity = opacity };
        dc.DrawRoundedRectangle(paperBrush, new Pen(new SolidColorBrush(Color.FromArgb(40, 0, 0, 0)), 0.8), rect, 3, 3);

        // Slight top adhesive strip tint
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb((byte)(28 * opacity), 0, 0, 0)), null, new Rect(rect.X, rect.Y, rect.Width, 22));

        // Optional physical pushpin / magnet on top center
        if (sn.ShowPin)
        {
            var pinC = GeometryHelpers.ParseColor(sn.PinColorHex);
            var px = rect.X + rect.Width * 0.5;
            var py = rect.Y + 11;
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(80, 0, 0, 0)), null, new Point(px + 2, py + 3), 7, 7);
            dc.DrawEllipse(new RadialGradientBrush(GeometryHelpers.AdjustBrightness(pinC, 1.45), pinC)
            { Center = new Point(0.35, 0.3), GradientOrigin = new Point(0.35, 0.3) }, null, new Point(px, py), 7.5, 7.5);
        }

        var ft = new FormattedText(
            string.IsNullOrEmpty(sn.Text) ? "Double-click to type..." : sn.Text,
            CultureInfo.CurrentCulture,
            sn.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            new Typeface(new FontFamily(sn.FontFamily), FontStyles.Normal, sn.IsBold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
            sn.FontSize,
            new SolidColorBrush(GeometryHelpers.ParseColor(sn.TextColorHex)) { Opacity = opacity * (string.IsNullOrEmpty(sn.Text) ? 0.55 : 1.0) },
            96.0)
        {
            MaxTextWidth = Math.Max(30, rect.Width - 26),
            MaxTextHeight = Math.Max(24, rect.Height - 36)
        };
        dc.DrawText(ft, new Point(rect.X + 13, rect.Y + 28));
    }

    private void RenderImage(DrawingContext dc, ImageElement img, double opacity)
    {
        var src = GetOrLoadImage(img.AssetId, img.SourcePath, img.IsSvg);
        var rect = new Rect(img.X, img.Y, Math.Max(20, img.Width), Math.Max(20, img.Height));
        if (src == null)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(60, 148, 163, 184)), new Pen(Brushes.Gray, 1), rect);
            return;
        }
        if (opacity < 0.999) dc.PushOpacity(opacity);
        if (img.HasShadow)
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(52, 0, 0, 0)), null, new Rect(rect.X + 4, rect.Y + 6, rect.Width, rect.Height));

        if (!img.IsSvg && src is BitmapSource bs && (img.CropLeft > 0 || img.CropTop > 0 || img.CropRight > 0 || img.CropBottom > 0))
        {
            int cx = (int)(bs.PixelWidth * Math.Clamp(img.CropLeft, 0, 0.45));
            int cy = (int)(bs.PixelHeight * Math.Clamp(img.CropTop, 0, 0.45));
            int cw = Math.Max(1, (int)(bs.PixelWidth * (1 - Math.Clamp(img.CropLeft, 0, 0.45) - Math.Clamp(img.CropRight, 0, 0.45))));
            int ch = Math.Max(1, (int)(bs.PixelHeight * (1 - Math.Clamp(img.CropTop, 0, 0.45) - Math.Clamp(img.CropBottom, 0, 0.45))));
            dc.DrawImage(new CroppedBitmap(bs, new Int32Rect(cx, cy, cw, ch)), rect);
        }
        else
        {
            dc.DrawImage(src, rect);
        }
        if (opacity < 0.999) dc.Pop();
    }

    private void RenderGif(DrawingContext dc, GifElement gif, double opacity)
    {
        var data = GetOrLoadGif(gif);
        var rect = new Rect(gif.X, gif.Y, Math.Max(20, gif.Width), Math.Max(20, gif.Height));
        if (data == null || data.Frames.Count == 0)
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(60, 148, 163, 184)), new Pen(Brushes.Gray, 1), rect);
            return;
        }
        int idx = _gifPlayback.TryGetValue(gif.Id, out var s) ? Math.Clamp(s.FrameIdx, 0, data.Frames.Count - 1) : 0;
        if (opacity < 0.999) dc.PushOpacity(opacity);
        dc.DrawImage(data.Frames[idx].Image, rect);
        if (opacity < 0.999) dc.Pop();
    }

    private void RenderFloodFill(DrawingContext dc, FloodFillElement fl, double opacity)
    {
        var src = GetOrLoadImage(fl.AssetId, null);
        if (src == null) return;
        if (opacity < 0.999) dc.PushOpacity(opacity);
        dc.DrawImage(src, new Rect(fl.X, fl.Y, Math.Max(2, fl.Width), Math.Max(2, fl.Height)));
        if (opacity < 0.999) dc.Pop();
    }

    private void RenderAccessory(DrawingContext dc, AccessoryElement acc, double opacity)
    {
        var r = new Rect(acc.X, acc.Y, Math.Max(18, acc.Width), Math.Max(18, acc.Height));
        var c = GeometryHelpers.ParseColor(acc.AccentColorHex);
        if (opacity < 0.999) dc.PushOpacity(opacity);

        switch (acc.AccessoryKind)
        {
            case AccessoryKind.MagnetRed:
            case AccessoryKind.MagnetBlue:
            case AccessoryKind.MagnetGold:
                var cx = r.X + r.Width * 0.5;
                var cy = r.Y + r.Height * 0.5;
                var rad = Math.Min(r.Width, r.Height) * 0.46;
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(88, 0, 0, 0)), null, new Point(cx + 2, cy + 4), rad, rad);
                var magBrush = new RadialGradientBrush(GeometryHelpers.AdjustBrightness(c, 1.48), GeometryHelpers.AdjustBrightness(c, 0.72))
                { Center = new Point(0.35, 0.3), GradientOrigin = new Point(0.32, 0.28) };
                dc.DrawEllipse(magBrush, new Pen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 1.0), new Point(cx, cy), rad, rad);
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(145, 255, 255, 255)), null, new Point(cx - rad * 0.28, cy - rad * 0.3), rad * 0.22, rad * 0.14);
                break;

            case AccessoryKind.PushpinRed:
            case AccessoryKind.PushpinYellow:
            case AccessoryKind.PushpinGreen:
                double px = r.X + r.Width * 0.5, py = r.Y + r.Height * 0.42;
                double pr = Math.Min(r.Width, r.Height) * 0.32;
                // Metal needle
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(148, 163, 184)), 2.2), new Point(px, py + pr * 0.6), new Point(px + 3, r.Bottom - 2));
                // Cast shadow
                dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), null, new Point(px + 5, py + 7), pr * 0.9, pr * 0.7);
                // Glossy head
                var pBrush = new RadialGradientBrush(GeometryHelpers.AdjustBrightness(c, 1.5), c) { Center = new Point(0.32, 0.28), GradientOrigin = new Point(0.32, 0.28) };
                dc.DrawEllipse(pBrush, null, new Point(px, py), pr, pr);
                break;

            case AccessoryKind.TapeStrip:
                var tape = new SolidColorBrush(Color.FromArgb(175, 248, 243, 212));
                dc.DrawRoundedRectangle(tape, new Pen(new SolidColorBrush(Color.FromArgb(40, 120, 113, 108)), 0.8), r, 2, 2);
                break;

            case AccessoryKind.PaperSheet:
                dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(62, 0, 0, 0)), null, new Rect(r.X + 4, r.Y + 6, r.Width, r.Height));
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(253, 252, 247)), new Pen(new SolidColorBrush(Color.FromRgb(203, 213, 225)), 1), r);
                var rulePen = new Pen(new SolidColorBrush(Color.FromArgb(110, 147, 197, 253)), 0.8);
                for (double y = r.Y + 26; y < r.Bottom - 14; y += 22)
                    dc.DrawLine(rulePen, new Point(r.X + 12, y), new Point(r.Right - 12, y));
                break;

            case AccessoryKind.CornerClip:
                var clip = new StreamGeometry();
                using (var ctx = clip.Open())
                {
                    ctx.BeginFigure(new Point(r.X, r.Y), true, true);
                    ctx.LineTo(new Point(r.Right, r.Y), true, false);
                    ctx.LineTo(new Point(r.X, r.Bottom), true, false);
                }
                clip.Freeze();
                dc.DrawGeometry(new LinearGradientBrush(Color.FromRgb(226, 232, 240), Color.FromRgb(100, 116, 139), 45),
                    new Pen(new SolidColorBrush(Color.FromArgb(110, 30, 41, 59)), 1), clip);
                break;

            case AccessoryKind.MiniLabel:
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(80, 0, 0, 0)), null, new Rect(r.X + 2, r.Y + 3, r.Width, r.Height), 5, 5);
                dc.DrawRoundedRectangle(new SolidColorBrush(c), new Pen(Brushes.White, 1.5), r, 5, 5);
                var lblFt = new FormattedText(acc.LabelText ?? "LABEL", CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface("Segoe UI"), 12, Brushes.White, 96.0)
                { TextAlignment = TextAlignment.Center, MaxTextWidth = Math.Max(20, r.Width - 8) };
                dc.DrawText(lblFt, new Point(r.X + 4, r.Y + (r.Height - lblFt.Height) * 0.5));
                break;

            case AccessoryKind.BoardEraserProp:
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(85, 0, 0, 0)), null, new Rect(r.X + 3, r.Y + 5, r.Width, r.Height), 6, 6);
                dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(51, 65, 85), Color.FromRgb(30, 41, 59), 90), null, r, 5, 5);
                dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(148, 163, 184)), null, new Rect(r.X + 2, r.Bottom - 9, r.Width - 4, 7));
                break;

            case AccessoryKind.MarkerProp:
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(72, 0, 0, 0)), null, new Rect(r.X + 2, r.Y + 4, r.Width, r.Height), 6, 6);
                dc.DrawRoundedRectangle(new LinearGradientBrush(Colors.White, Color.FromRgb(203, 213, 225), 90), new Pen(new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)), 0.7), r, 6, 6);
                dc.DrawRoundedRectangle(new SolidColorBrush(c), null, new Rect(r.Right - r.Width * 0.28, r.Y - 1, r.Width * 0.28, r.Height + 2), 5, 5);
                break;
        }
        if (opacity < 0.999) dc.Pop();
    }

    private void RenderSelectionOverlay(DrawingContext dc)
    {
        // Live circular eraser cursor preview
        if (_hoverScreenPt.HasValue && ActiveTool is DrawingTool.Eraser or DrawingTool.StrokeEraser)
        {
            double z = _page?.Viewport.Zoom ?? 1.0;
            double rWorld = ActiveTool == DrawingTool.StrokeEraser
                ? Math.Max(12, ActiveThickness * 0.8)
                : Math.Max(8, ActiveThickness * 0.55);
            double rScreen = Math.Max(6, rWorld * z);
            var ringBrush = new SolidColorBrush(Color.FromArgb(40, 248, 113, 113));
            var ringPen = new Pen(new SolidColorBrush(Color.FromArgb(200, 239, 68, 68)), 1.3)
            { DashStyle = ActiveTool == DrawingTool.StrokeEraser ? new DashStyle([3, 2], 0) : DashStyles.Solid };
            dc.DrawEllipse(ringBrush, ringPen, _hoverScreenPt.Value, rScreen, rScreen);
        }

        if (_isMarqueeSelecting)
        {
            var a = WorldToScreen(_marqueeWorld.TopLeft);
            var b = WorldToScreen(_marqueeWorld.BottomRight);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(35, 59, 130, 246)),
                new Pen(new SolidColorBrush(Color.FromRgb(59, 130, 246)), 1.4), new Rect(a, b));
        }

        if (_selected.Count == 0) return;

        var accent = new SolidColorBrush(Color.FromRgb(59, 130, 246));
        var accentPen = new Pen(accent, 1.5) { DashStyle = new DashStyle([4, 2], 0) };

        foreach (var el in _selected)
        {
            var b = GeometryHelpers.GetElementBounds(el);
            var tl = WorldToScreen(b.TopLeft);
            var br = WorldToScreen(b.BottomRight);
            var sr = new Rect(tl, br);
            dc.DrawRectangle(null, accentPen, sr);
        }

        if (_selected.Count == 1)
        {
            var el = _selected[0];
            var b = GeometryHelpers.GetElementBounds(el);
            if (el is ShapeElement sh && sh.ShapeKind is ShapeKind.Line or ShapeKind.Arrow or ShapeKind.DoubleArrow)
            {
                DrawHandle(dc, WorldToScreen(new Point(sh.X, sh.Y)));
                DrawHandle(dc, WorldToScreen(new Point(sh.EndX, sh.EndY)));
            }
            else
            {
                var handles = GetResizeHandlesScreen(b);
                foreach (var h in handles) DrawHandle(dc, h);

                var topMid = WorldToScreen(new Point(b.Left + b.Width * 0.5, b.Top));
                var rotPt = GetRotationHandleScreenPoint(b);
                dc.DrawLine(new Pen(accent, 1.2), topMid, rotPt);
                dc.DrawEllipse(Brushes.White, new Pen(accent, 1.8), rotPt, 5.5, 5.5);
            }
        }
    }

    private static void DrawHandle(DrawingContext dc, Point center)
    {
        dc.DrawRoundedRectangle(Brushes.White, new Pen(new SolidColorBrush(Color.FromRgb(37, 99, 235)), 1.6),
            new Rect(center.X - 4.5, center.Y - 4.5, 9, 9), 2, 2);
    }

    private sealed class SurfaceRenderLayer : FrameworkElement
    {
        private readonly BoardCanvas _owner;
        public SurfaceRenderLayer(BoardCanvas owner) => _owner = owner;

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 2 || h <= 2) return;
            _owner.RenderBackground(dc, new Size(w, h));
            _owner.RenderWorldElements(dc, showSelectionUi: true);
        }
    }
}
