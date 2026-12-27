using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Boardy.Controls;
using Boardy.Helpers;
using Boardy.Models;
using Boardy.Native;
using Boardy.Services;
using Microsoft.Win32;

namespace Boardy.Views;

public partial class MainWindow : Window
{
    private readonly SettingsService _settingsService = new();
    private readonly ProjectFileService _projectService = new();
    private readonly UndoRedoService _undoRedo = new();
    private readonly AppSettings _settings;
    private readonly BoardCanvas _board;
    private readonly DispatcherTimer _autoSaveTimer;

    private BoardDocument _document;
    private string? _currentFilePath;
    private bool _isDirty;
    private bool _isFullscreen;
    private bool _isBoardOnly;
    private bool _isClickThrough;
    private bool _pickingFillColor;
    private bool _suppressUiEvents;
    private WindowState _stateBeforeFullscreen = WindowState.Normal;
    private bool _rightPanelBeforeBoardOnly;
    private bool _minimapBeforeBoardOnly;
    private bool _statusBarBeforeBoardOnly;
    private List<BoardElement> _clipboard = [];
    private HwndSource? _hwndSource;

    public MainWindow()
    {
        InitializeComponent();

        _settings = _settingsService.Load();
        _document = BoardDocument.CreateDefault("Untitled Board", _settings.DefaultTheme);

        // Initialize custom hardware-accelerated BoardCanvas inside physical frame
        _board = new BoardCanvas(_projectService);
        CanvasHost.Children.Add(_board);

        WireCanvasEvents();
        PopulateStaticCombos();
        ApplySettingsToWindow();
        ApplyBoardAppearance();

        _board.LoadPage(_document.GetActivePage());
        RebuildPageTabs();
        RebuildLayersPanel();
        UpdateTitleAndStatus();
        RefreshUndoButtons();
        FloatingColorPicker.RefreshSavedAndRecent(_settings.SavedColors, _settings.RecentColors);

        // Auto-save recovery timer
        _autoSaveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Max(15, _settings.AutoSaveIntervalSeconds)) };
        _autoSaveTimer.Tick += async (_, _) =>
        {
            if (_settings.AutoSaveEnabled && _isDirty)
                await _projectService.SaveAutoSaveAsync(_document);
        };
        _autoSaveTimer.Start();

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _hwndSource = (HwndSource)PresentationSource.FromVisual(this)!;
        _hwndSource.AddHook(WndProc);
        Win32Interop.ApplyWindows11Chrome(this, rounded: true, darkMode: true);
        Win32Interop.RegisterHotKey(_hwndSource.Handle, Win32Interop.HOTKEY_CLICKTHROUGH,
            Win32Interop.MOD_CONTROL | Win32Interop.MOD_ALT | Win32Interop.MOD_NOREPEAT, Win32Interop.VK_B);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Smooth opening animation
        var scale = new ScaleTransform(0.97, 0.97);
        OuterWindowFrame.RenderTransformOrigin = new Point(0.5, 0.5);
        OuterWindowFrame.RenderTransform = scale;
        OuterWindowFrame.Opacity = 0;

        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        var sAnim = new DoubleAnimation(0.97, 1, TimeSpan.FromMilliseconds(240)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
        OuterWindowFrame.BeginAnimation(OpacityProperty, fade);
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, sAnim);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, sAnim);

        // Offer crash recovery if recovery.boardy exists
        var recovery = _projectService.GetAutoSavePath();
        if (File.Exists(recovery))
        {
            var res = MessageBox.Show(this,
                "An autosaved board from a previous session was found. Would you like to recover it?",
                "Recover Session", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (res == MessageBoxResult.Yes)
                _ = OpenProjectFileAsync(recovery, isRecovery: true);
            else
                _projectService.ClearAutoSave();
        }
        else
        {
            SeedWelcomeContentIfEmpty();
        }

        Minimap.UpdateState(_document.GetActivePage(), new Size(_board.ActualWidth, _board.ActualHeight));
        Minimap.NavigateRequested += (_, worldPt) => { _board.NavigateToWorldCenter(worldPt); RefreshMinimap(); };
    }

    private void SeedWelcomeContentIfEmpty()
    {
        var p = _document.GetActivePage();
        if (p.Elements.Count > 0) return;
        // Subtle welcoming starter note so the board looks alive right away
        p.Elements.Add(new StickyNoteElement
        {
            Name = "Welcome Note",
            Text = "Welcome to Boardy!\n• Draw freely with pens & chalk\n• Double-click to edit text\n• Drag images, GIFs & videos onto the board",
            X = 68, Y = 56, Width = 250, Height = 165,
            NoteColorHex = "#FFFFF3A3", TextColorHex = "#FF292524",
            PinColorHex = "#FFDC2626", HasShadow = true, ZIndex = 1
        });
        p.Elements.Add(new AccessoryElement
        {
            Name = "Blue Magnet", AccessoryKind = AccessoryKind.MagnetBlue,
            AccentColorHex = "#FF2563EB", X = 352, Y = 72, Width = 32, Height = 32, ZIndex = 2
        });
        _board.Redraw();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == Win32Interop.WM_GETMINMAXINFO)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            Win32Interop.HandleGetMinMaxInfo(hwnd, lParam, MinWidth, MinHeight, dpi.DpiScaleX, dpi.DpiScaleY);
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == Win32Interop.WM_HOTKEY && wParam.ToInt32() == Win32Interop.HOTKEY_CLICKTHROUGH)
        {
            SetClickThroughMode(!_isClickThrough);
            handled = true;
            return IntPtr.Zero;
        }

        if (msg == Win32Interop.WM_NCHITTEST && WindowState == WindowState.Normal && !_isFullscreen)
        {
            int x = (short)(lParam.ToInt32() & 0xFFFF);
            int y = (short)((lParam.ToInt32() >> 16) & 0xFFFF);
            var screenPt = new Point(x, y);
            var dpi = VisualTreeHelper.GetDpi(this);
            var winRect = new Rect(Left * dpi.DpiScaleX, Top * dpi.DpiScaleY, ActualWidth * dpi.DpiScaleX, ActualHeight * dpi.DpiScaleY);

            int resizeHit = Win32Interop.GetResizeHitTest(screenPt, winRect, (int)(9 * dpi.DpiScaleX));
            if (resizeHit != Win32Interop.HTCLIENT)
            {
                handled = true;
                return new IntPtr(resizeHit);
            }

            // Windows 11 Snap Layouts flyout on hover over our custom Maximize button
            var localMax = MaxBtn.PointFromScreen(screenPt);
            if (new Rect(0, 0, MaxBtn.ActualWidth, MaxBtn.ActualHeight).Contains(localMax))
            {
                handled = true;
                return new IntPtr(Win32Interop.HTMAXBUTTON);
            }
        }

        return IntPtr.Zero;
    }

    private void WireCanvasEvents()
    {
        _board.BeforeMutate += (_, _) => _undoRedo.PushSnapshot(_document.GetActivePage());
        _board.DocumentChanged += (_, _) =>
        {
            _isDirty = true;
            RefreshUndoButtons();
            RefreshMinimap();
            UpdateTitleAndStatus();
        };
        _board.SelectionChanged += (_, sel) =>
        {
            SelectionToolbar.Visibility = sel.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            SyncSelectionToInspector(sel);
            UpdateTitleAndStatus();
        };
        _board.ColorSampled += (_, c) =>
        {
            SetActiveInkColor(c);
            SelectTool(DrawingTool.Pen);
        };
        _board.CursorWorldMoved += (_, pt) => CoordsLbl.Text = $"X: {(int)pt.X}  Y: {(int)pt.Y}";
        _board.ZoomChanged += (_, z) =>
        {
            ZoomLbl.Text = $"{(int)Math.Round(z * 100)}%";
            RefreshMinimap();
        };
        _board.SmartShapeSuggested += (_, match) =>
        {
            if (match == null) SmartShapeToast.Visibility = Visibility.Collapsed;
            else
            {
                SmartShapeLabel.Text = $"Detected: {match.Label} ({(int)(match.Confidence * 100)}%)";
                SmartShapeToast.Visibility = Visibility.Visible;
            }
        };
        _board.FilesDropped += (_, files) => ImportFiles(files);
        _board.VideoFullscreenRequested += (_, path) => new FullscreenVideoWindow(path) { Owner = this }.ShowDialog();

        _undoRedo.StateChanged += (_, _) => RefreshUndoButtons();

        FloatingColorPicker.ColorSelected += (_, c) =>
        {
            if (_pickingFillColor)
            {
                _board.ActiveFillColorHex = GeometryHelpers.ToHex(c);
                FillColorBtn.Background = new SolidColorBrush(c);
                ApplyColorToSelectedFill(c);
            }
            else
            {
                SetActiveInkColor(c);
            }
        };
        FloatingColorPicker.SaveColorRequested += (_, hex) =>
        {
            if (!_settings.SavedColors.Contains(hex))
            {
                _settings.SavedColors.Add(hex);
                _settingsService.Save(_settings);
                FloatingColorPicker.RefreshSavedAndRecent(_settings.SavedColors, _settings.RecentColors);
            }
        };
    }

    private void PopulateStaticCombos()
    {
        _suppressUiEvents = true;
        DashCombo.ItemsSource = Enum.GetValues<StrokeDashStyle>();
        DashCombo.SelectedItem = StrokeDashStyle.Solid;
        ShapeKindCombo.ItemsSource = Enum.GetValues<ShapeKind>();
        ShapeKindCombo.SelectedItem = ShapeKind.Rectangle;
        FillModeCombo.ItemsSource = Enum.GetValues<FillMode>();
        FillModeCombo.SelectedItem = FillMode.Solid;
        ListModeCombo.ItemsSource = Enum.GetValues<ListMode>();
        ListModeCombo.SelectedItem = ListMode.None;
        FontFamilyCombo.ItemsSource = Fonts.SystemFontFamilies.Select(f => f.Source).OrderBy(n => n).ToList();
        FontFamilyCombo.SelectedItem = "Segoe UI";
        _suppressUiEvents = false;
    }

    private void ApplySettingsToWindow()
    {
        if (!double.IsNaN(_settings.WindowWidth) && _settings.WindowWidth >= MinWidth) Width = _settings.WindowWidth;
        if (!double.IsNaN(_settings.WindowHeight) && _settings.WindowHeight >= MinHeight) Height = _settings.WindowHeight;
        Topmost = _settings.AlwaysOnTop;
        AlwaysOnTopBtn.IsChecked = _settings.AlwaysOnTop;
        Opacity = Math.Clamp(_settings.WindowOpacity, 0.25, 1.0);
        WinOpacitySlider.Value = Opacity;
        RightPanelCol.Width = _settings.ShowRightPanel ? new GridLength(254) : new GridLength(0);
        RightPanel.Visibility = _settings.ShowRightPanel ? Visibility.Visible : Visibility.Collapsed;
        Minimap.Visibility = _settings.ShowMinimap ? Visibility.Visible : Visibility.Collapsed;
        StatusBarRow.Height = _settings.ShowStatusBar ? new GridLength(34) : new GridLength(0);
        _board.SnapToGrid = _settings.SnapToGrid;
        _board.ShowSmartGuides = _settings.SmartGuides;
        ApplyFramelessMode(_settings.FramelessMode);
    }

    private void ApplyBoardAppearance()
    {
        var a = _document.GetActivePage().Appearance;
        PhysicalFrame.Appearance = a;
        double inset = a.Frame == FrameStyle.None ? 0 : Math.Max(0, a.FrameThickness);
        BoardSurfaceClip.Margin = new Thickness(inset);
        BoardSurfaceClip.CornerRadius = new CornerRadius(Math.Max(2, a.CornerRadius - inset * 0.4));

        // Update background window translucency when Transparent Glass board or Board-Only Mode is active
        if (_isBoardOnly)
            OuterWindowFrame.Background = Brushes.Transparent;
        else if (a.Texture == SurfaceTextureKind.Transparent)
            OuterWindowFrame.Background = new SolidColorBrush(Color.FromArgb(40, 15, 23, 42));
        else
            OuterWindowFrame.Background = new SolidColorBrush(Color.FromArgb(242, 21, 25, 33));

        var defaultInk = BoardThemePreset.GetById(a.StyleId).DefaultInkHex;
        SetActiveInkColor(GeometryHelpers.ParseColor(defaultInk));
        _board.Redraw();
        RefreshMinimap();
    }

    private void SetActiveInkColor(Color c)
    {
        string hex = GeometryHelpers.ToHex(c);
        _board.ActiveColorHex = hex;
        ColorSwatchPreview.Background = new SolidColorBrush(c);

        _settings.RecentColors.Remove(hex);
        _settings.RecentColors.Insert(0, hex);
        if (_settings.RecentColors.Count > 10) _settings.RecentColors.RemoveRange(10, _settings.RecentColors.Count - 10);

        foreach (var el in _board.SelectedElements)
        {
            if (el is StrokeElement st && !st.IsEraser) st.ColorHex = hex;
            else if (el is ShapeElement sh) sh.StrokeColorHex = hex;
            else if (el is TextElement tx) tx.ColorHex = hex;
        }
        _board.Redraw();
    }

    private void ApplyColorToSelectedFill(Color c)
    {
        string hex = GeometryHelpers.ToHex(c);
        foreach (var el in _board.SelectedElements.OfType<ShapeElement>())
            el.FillColorHex = hex;
        _board.Redraw();
    }

    private void SyncSelectionToInspector(IReadOnlyList<BoardElement> sel)
    {
        _suppressUiEvents = true;
        if (sel.Count == 1)
        {
            switch (sel[0])
            {
                case TextElement tx:
                    FontFamilyCombo.SelectedItem = tx.FontFamily;
                    BoldBtn.IsChecked = tx.IsBold;
                    ItalicBtn.IsChecked = tx.IsItalic;
                    UnderlineBtn.IsChecked = tx.IsUnderline;
                    RtlBtn.IsChecked = tx.IsRightToLeft;
                    ListModeCombo.SelectedItem = tx.ListMode;
                    break;
                case ShapeElement sh:
                    ShapeKindCombo.SelectedItem = sh.ShapeKind;
                    FillModeCombo.SelectedItem = sh.FillMode;
                    FillColorBtn.Background = new SolidColorBrush(GeometryHelpers.ParseColor(sh.FillColorHex));
                    break;
            }
        }
        _suppressUiEvents = false;
    }

    private void RefreshUndoButtons()
    {
        UndoBtn.IsEnabled = _undoRedo.CanUndo;
        RedoBtn.IsEnabled = _undoRedo.CanRedo;
    }

    private void RefreshMinimap() =>
        Minimap.UpdateState(_document.GetActivePage(), new Size(_board.ActualWidth, _board.ActualHeight));

    private void UpdateTitleAndStatus()
    {
        string dirtyMark = _isDirty ? " •" : "";
        DocTitleLabel.Text = $"— {_document.Title}{dirtyMark}";
        Title = $"Boardy Studio — {_document.Title}{dirtyMark}";
        var page = _document.GetActivePage();
        int selCount = _board.SelectedElements.Count;
        StatusInfoLbl.Text = selCount > 0
            ? $"{selCount} selected  |  {page.Elements.Count} objects"
            : $"{page.Elements.Count} objects  |  {BoardThemePreset.GetById(page.Appearance.StyleId).Name}";
    }

    // ─────────────────────────────────────────────
    // Custom Window Chrome Actions
    // ─────────────────────────────────────────────

    private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) ToggleMaximize();
        else Win32Interop.DragMoveWindow(this);
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        MaxBtn.Content = WindowState == WindowState.Maximized ? "❐" : "□";
        OuterWindowFrame.Margin = WindowState == WindowState.Maximized ? new Thickness(0) : new Thickness(6);
        OuterWindowFrame.CornerRadius = WindowState == WindowState.Maximized ? new CornerRadius(0) : new CornerRadius(12);
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_isDirty)
        {
            var res = MessageBox.Show(this,
                $"Save changes to \"{_document.Title}\" before exiting?",
                "Boardy Studio", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
            if (res == MessageBoxResult.Cancel) { e.Cancel = true; return; }
            if (res == MessageBoxResult.Yes) SaveBoard_Click(this, new RoutedEventArgs());
        }

        _settings.WindowWidth = ActualWidth;
        _settings.WindowHeight = ActualHeight;
        _settings.AlwaysOnTop = Topmost;
        _settings.WindowOpacity = Opacity;
        _settingsService.Save(_settings);

        if (_hwndSource != null)
            Win32Interop.UnregisterHotKey(_hwndSource.Handle, Win32Interop.HOTKEY_CLICKTHROUGH);
        _board.DisposeResources();
    }

    private void AlwaysOnTop_Click(object sender, RoutedEventArgs e)
    {
        Topmost = AlwaysOnTopBtn.IsChecked == true;
        _settings.AlwaysOnTop = Topmost;
    }

    private void ClickThrough_Click(object sender, RoutedEventArgs e) =>
        SetClickThroughMode(ClickThroughBtn.IsChecked == true);

    private void SetClickThroughMode(bool enabled)
    {
        _isClickThrough = enabled;
        ClickThroughBtn.IsChecked = enabled;
        ClickThroughBadge.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        Win32Interop.SetClickThrough(this, enabled);
    }

    private void OpacityBtn_Click(object sender, RoutedEventArgs e) => OpacityPopup.IsOpen = !OpacityPopup.IsOpen;

    private void WinOpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        Opacity = e.NewValue;
        WinOpacityLbl.Text = $"Window Opacity: {(int)Math.Round(e.NewValue * 100)}%";
    }

    private void Frameless_Click(object sender, RoutedEventArgs e)
    {
        _settings.FramelessMode = !_settings.FramelessMode;
        ApplyFramelessMode(_settings.FramelessMode);
    }

    private void ApplyFramelessMode(bool frameless)
    {
        TitleBarRow.Height = frameless ? new GridLength(32) : new GridLength(42);
        BoardViewportShell.Margin = frameless ? new Thickness(2) : new Thickness(14, 12, 14, 14);
        OuterWindowFrame.BorderThickness = new Thickness(frameless ? 0 : 1);
    }

    private void Fullscreen_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    private void ToggleFullscreen()
    {
        if (!_isFullscreen)
        {
            _stateBeforeFullscreen = WindowState;
            _isFullscreen = true;
            WindowState = WindowState.Maximized;
            OuterWindowFrame.Margin = new Thickness(0);
            OuterWindowFrame.CornerRadius = new CornerRadius(0);
            TitleBarRow.Height = new GridLength(0);
        }
        else
        {
            _isFullscreen = false;
            TitleBarRow.Height = _settings.FramelessMode ? new GridLength(32) : new GridLength(42);
            WindowState = _stateBeforeFullscreen;
            OuterWindowFrame.Margin = WindowState == WindowState.Maximized ? new Thickness(0) : new Thickness(6);
            OuterWindowFrame.CornerRadius = WindowState == WindowState.Maximized ? new CornerRadius(0) : new CornerRadius(12);
        }
    }

    private void BoardOnly_Click(object sender, RoutedEventArgs e) => ToggleBoardOnlyMode();

    private void ToggleBoardOnlyMode()
    {
        if (!_isBoardOnly)
        {
            _rightPanelBeforeBoardOnly = _settings.ShowRightPanel;
            _minimapBeforeBoardOnly = _settings.ShowMinimap;
            _statusBarBeforeBoardOnly = _settings.ShowStatusBar;
            _isBoardOnly = true;

            // Hide every UI element except the realistic physical whiteboard itself
            TitleBarRow.Height = new GridLength(0);
            StatusBarRow.Height = new GridLength(0);
            LeftDockCol.Width = new GridLength(0);
            LeftToolDock.Visibility = Visibility.Collapsed;
            RightPanelCol.Width = new GridLength(0);
            RightPanel.Visibility = Visibility.Collapsed;
            Minimap.Visibility = Visibility.Collapsed;
            SelectionToolbar.Visibility = Visibility.Collapsed;

            // Remove dark studio window backdrop & border so only the physical board floats on desktop
            OuterWindowFrame.Background = Brushes.Transparent;
            OuterWindowFrame.BorderThickness = new Thickness(0);
            OuterWindowFrame.Margin = new Thickness(0);
            OuterWindowFrame.Effect = null;
            BoardViewportBg.Background = Brushes.Transparent;
            BoardViewportShell.Margin = new Thickness(8);

            BoardOnlyExitPill.Visibility = Visibility.Visible;
        }
        else
        {
            _isBoardOnly = false;
            BoardOnlyExitPill.Visibility = Visibility.Collapsed;

            // Restore window chrome & panels to their exact previous state
            TitleBarRow.Height = _settings.FramelessMode ? new GridLength(32) : new GridLength(42);
            StatusBarRow.Height = _statusBarBeforeBoardOnly ? new GridLength(34) : new GridLength(0);
            LeftDockCol.Width = new GridLength(58);
            LeftToolDock.Visibility = Visibility.Visible;
            RightPanelCol.Width = _rightPanelBeforeBoardOnly ? new GridLength(254) : new GridLength(0);
            RightPanel.Visibility = _rightPanelBeforeBoardOnly ? Visibility.Visible : Visibility.Collapsed;
            Minimap.Visibility = _minimapBeforeBoardOnly ? Visibility.Visible : Visibility.Collapsed;
            if (_board.SelectedElements.Count > 0) SelectionToolbar.Visibility = Visibility.Visible;

            OuterWindowFrame.BorderThickness = new Thickness(_settings.FramelessMode ? 0 : 1);
            OuterWindowFrame.Margin = WindowState == WindowState.Maximized ? new Thickness(0) : new Thickness(6);
            OuterWindowFrame.Effect = (System.Windows.Media.Effects.Effect)FindResource("PanelShadow");
            BoardViewportBg.Background = new SolidColorBrush(Color.FromRgb(13, 17, 23));
            BoardViewportShell.Margin = _settings.FramelessMode ? new Thickness(2) : new Thickness(14, 12, 14, 14);
            ApplyBoardAppearance();
        }
    }

    private void BoardFrame_MouseDown(object sender, MouseButtonEventArgs e)
    {
        // Alt+Drag anywhere or clicking the outer frame rim in Board-Only Mode moves the floating whiteboard
        if (_isBoardOnly && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt) && e.ChangedButton == MouseButton.Left)
        {
            Win32Interop.DragMoveWindow(this);
            e.Handled = true;
        }
    }

    private void DragBoardOnly_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed)
            Win32Interop.DragMoveWindow(this);
    }

    private void ToggleRightPanel_Click(object sender, RoutedEventArgs e)
    {
        _settings.ShowRightPanel = !_settings.ShowRightPanel;
        RightPanelCol.Width = _settings.ShowRightPanel ? new GridLength(254) : new GridLength(0);
        RightPanel.Visibility = _settings.ShowRightPanel ? Visibility.Visible : Visibility.Collapsed;
    }

    // ─────────────────────────────────────────────
    // Tool Selection & Properties
    // ─────────────────────────────────────────────

    private void ToolButton_Click(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton tb && tb.Tag is string name && Enum.TryParse<DrawingTool>(name, out var tool))
            SelectTool(tool);
    }

    private void SelectTool(DrawingTool tool)
    {
        _board.ActiveTool = tool;
        _board.UpdateCursor();

        foreach (var child in ToolsStack.Children)
            if (child is ToggleButton tb && tb.Tag is string name)
                tb.IsChecked = name == tool.ToString();

        var def = ToolDefaults.ForTool(tool, _board.ActiveColorHex);
        _suppressUiEvents = true;
        ThicknessSlider.Value = def.Thickness;
        StrokeOpacitySlider.Value = def.Opacity;
        SmoothingSlider.Value = def.Smoothing;
        PressureCheck.IsChecked = def.PressureSensitive;
        _board.ActiveThickness = def.Thickness;
        _board.ActiveOpacity = def.Opacity;
        _board.ActiveSmoothing = def.Smoothing;
        _board.PressureSensitive = def.PressureSensitive;
        ThicknessValLbl.Text = $"{def.Thickness:0.#} px";
        OpacityValLbl.Text = $"{(int)(def.Opacity * 100)}%";
        SmoothValLbl.Text = $"{(int)(def.Smoothing * 100)}%";
        _suppressUiEvents = false;
    }

    private void ShapeTool_Click(object sender, RoutedEventArgs e) => SelectTool(DrawingTool.Shape);

    private void ShapeMenu_Click(object sender, MouseButtonEventArgs e)
    {
        var menu = new ContextMenu();
        foreach (var sk in Enum.GetValues<ShapeKind>())
        {
            var mi = new MenuItem { Header = sk.ToString() };
            var captured = sk;
            mi.Click += (_, _) =>
            {
                _board.ActiveShapeKind = captured;
                ShapeKindCombo.SelectedItem = captured;
                SelectTool(DrawingTool.Shape);
            };
            menu.Items.Add(mi);
        }
        menu.IsOpen = true;
    }

    private void ToolProp_Changed(object sender, EventArgs e)
    {
        if (_suppressUiEvents || !IsLoaded) return;
        _board.ActiveThickness = ThicknessSlider.Value;
        _board.ActiveOpacity = StrokeOpacitySlider.Value;
        _board.ActiveSmoothing = SmoothingSlider.Value;
        _board.PressureSensitive = PressureCheck.IsChecked == true;
        _board.UseGradient = GradientCheck.IsChecked == true;
        _board.FillTolerance = (int)ToleranceSlider.Value;
        if (DashCombo.SelectedItem is StrokeDashStyle ds) _board.ActiveDashStyle = ds;
        if (ShapeKindCombo.SelectedItem is ShapeKind sk) _board.ActiveShapeKind = sk;
        if (FillModeCombo.SelectedItem is FillMode fm) _board.ActiveFillMode = fm;

        ThicknessValLbl.Text = $"{ThicknessSlider.Value:0.#} px";
        OpacityValLbl.Text = $"{(int)(StrokeOpacitySlider.Value * 100)}%";
        SmoothValLbl.Text = $"{(int)(SmoothingSlider.Value * 100)}%";
        TolValLbl.Text = $"{(int)ToleranceSlider.Value}";

        // Apply live to selected shapes/strokes
        foreach (var el in _board.SelectedElements)
        {
            if (el is ShapeElement sh)
            {
                sh.StrokeThickness = ThicknessSlider.Value;
                sh.DashStyle = _board.ActiveDashStyle;
                sh.FillMode = _board.ActiveFillMode;
                sh.UseGradientFill = _board.UseGradient;
            }
            else if (el is StrokeElement st)
            {
                st.Thickness = ThicknessSlider.Value;
                st.Opacity = StrokeOpacitySlider.Value;
                st.DashStyle = _board.ActiveDashStyle;
            }
        }
        _board.Redraw();
    }

    private void TextProp_Changed(object sender, EventArgs e)
    {
        if (_suppressUiEvents || !IsLoaded) return;
        foreach (var el in _board.SelectedElements)
        {
            if (el is TextElement tx)
            {
                if (FontFamilyCombo.SelectedItem is string ff) tx.FontFamily = ff;
                tx.IsBold = BoldBtn.IsChecked == true;
                tx.IsItalic = ItalicBtn.IsChecked == true;
                tx.IsUnderline = UnderlineBtn.IsChecked == true;
                tx.IsRightToLeft = RtlBtn.IsChecked == true;
                if (ListModeCombo.SelectedItem is ListMode lm) tx.ListMode = lm;
            }
            else if (el is StickyNoteElement sn)
            {
                if (FontFamilyCombo.SelectedItem is string ff) sn.FontFamily = ff;
                sn.IsBold = BoldBtn.IsChecked == true;
                sn.IsRightToLeft = RtlBtn.IsChecked == true;
            }
        }
        _board.Redraw();
    }

    private void StickyColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string hex)
        {
            foreach (var sn in _board.SelectedElements.OfType<StickyNoteElement>())
                sn.NoteColorHex = hex;
            _board.Redraw();
        }
    }

    private void ColorSwatchBtn_Click(object sender, RoutedEventArgs e)
    {
        _pickingFillColor = false;
        ColorPickerPopup.PlacementTarget = ColorSwatchBtn;
        FloatingColorPicker.SetColor(_board.ActiveColorHex);
        FloatingColorPicker.RefreshSavedAndRecent(_settings.SavedColors, _settings.RecentColors);
        ColorPickerPopup.IsOpen = true;
    }

    private void PickFillColor_Click(object sender, RoutedEventArgs e)
    {
        _pickingFillColor = true;
        ColorPickerPopup.PlacementTarget = FillColorBtn;
        FloatingColorPicker.SetColor(_board.ActiveFillColorHex);
        ColorPickerPopup.IsOpen = true;
    }

    private void ClearFill_Click(object sender, RoutedEventArgs e)
    {
        _board.ActiveFillColorHex = "#00000000";
        FillColorBtn.Background = Brushes.Transparent;
        foreach (var sh in _board.SelectedElements.OfType<ShapeElement>())
            sh.FillColorHex = "#00000000";
        _board.Redraw();
    }

    // ─────────────────────────────────────────────
    // Menus: File / Insert / Accessories / Export
    // ─────────────────────────────────────────────

    private void FileMenu_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        AddItem(menu, "New Board (Ctrl+N)", () => NewBoard());
        AddItem(menu, "Open Board... (Ctrl+O)", () => OpenBoardDialog());
        menu.Items.Add(new Separator());
        AddItem(menu, "Save (Ctrl+S)", () => SaveBoard_Click(this, e));
        AddItem(menu, "Save As... (Ctrl+Shift+S)", () => SaveBoardAs());
        if (_settings.RecentBoards.Count > 0)
        {
            var recent = new MenuItem { Header = "Recent Boards" };
            foreach (var rb in _settings.RecentBoards)
            {
                var captured = rb.FilePath;
                var sub = new MenuItem { Header = $"{rb.Title}  ({Path.GetFileName(rb.FilePath)})" };
                sub.Click += async (_, _) => await OpenProjectFileAsync(captured);
                recent.Items.Add(sub);
            }
            menu.Items.Add(recent);
        }
        menu.Items.Add(new Separator());
        AddItem(menu, "Rename Current Board...", () => RenameBoard());
        AddItem(menu, "Clear Board Content", () => ClearCurrentPage());
        menu.PlacementTarget = sender as UIElement;
        menu.IsOpen = true;
    }

    private void InsertMenu_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        AddItem(menu, "Image (PNG, JPG, BMP, WEBP, SVG)...", () => ImportMediaDialog("Images|*.png;*.jpg;*.jpeg;*.bmp;*.webp;*.svg"));
        AddItem(menu, "Animated GIF...", () => ImportMediaDialog("GIF Images|*.gif"));
        AddItem(menu, "Video (MP4, MOV, AVI, MKV)...", () => ImportMediaDialog("Videos|*.mp4;*.mov;*.avi;*.mkv;*.wmv"));
        menu.Items.Add(new Separator());
        AddItem(menu, "Diagram / Shape Generator...", () => OpenGenerator_Click(sender, e));
        AddItem(menu, "Sticky Note", () => SelectTool(DrawingTool.StickyNote));
        AddItem(menu, "Text Box", () => SelectTool(DrawingTool.Text));
        menu.PlacementTarget = sender as UIElement;
        menu.IsOpen = true;
    }

    private void AccessoriesMenu_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        var items = new (string Label, AccessoryKind Kind, string Color, double W, double H, string? Text)[]
        {
            ("Red Magnet", AccessoryKind.MagnetRed, "#FFDC2626", 32, 32, null),
            ("Blue Magnet", AccessoryKind.MagnetBlue, "#FF2563EB", 32, 32, null),
            ("Gold Magnet", AccessoryKind.MagnetGold, "#FFD97706", 32, 32, null),
            ("Red Pushpin", AccessoryKind.PushpinRed, "#FFEF4444", 30, 36, null),
            ("Yellow Pushpin", AccessoryKind.PushpinYellow, "#FFEAB308", 30, 36, null),
            ("Green Pushpin", AccessoryKind.PushpinGreen, "#FF16A34A", 30, 36, null),
            ("Masking Tape Strip", AccessoryKind.TapeStrip, "#FFF8F3D4", 110, 26, null),
            ("Ruled Paper Sheet", AccessoryKind.PaperSheet, "#FFFDFCF7", 240, 300, null),
            ("Corner Clip", AccessoryKind.CornerClip, "#FF94A3B8", 44, 44, null),
            ("Mini Label Tag", AccessoryKind.MiniLabel, "#FF2563EB", 104, 30, "IMPORTANT"),
            ("Physical Eraser Prop", AccessoryKind.BoardEraserProp, "#FF334155", 92, 34, null),
            ("Marker Pen Prop", AccessoryKind.MarkerProp, "#FFDC2626", 120, 18, null)
        };

        foreach (var it in items)
        {
            var captured = it;
            AddItem(menu, it.Label, () =>
            {
                var p = _document.GetActivePage();
                var center = _board.ScreenToWorld(new Point(_board.ActualWidth * 0.5, _board.ActualHeight * 0.5));
                _undoRedo.PushSnapshot(p);
                p.Elements.Add(new AccessoryElement
                {
                    LayerId = p.ActiveLayerId, Name = captured.Label,
                    AccessoryKind = captured.Kind, AccentColorHex = captured.Color,
                    LabelText = captured.Text,
                    X = center.X - captured.W * 0.5, Y = center.Y - captured.H * 0.5,
                    Width = captured.W, Height = captured.H,
                    ZIndex = _board.GetNextZIndex()
                });
                _isDirty = true;
                _board.Redraw();
            });
        }
        menu.PlacementTarget = sender as UIElement;
        menu.IsOpen = true;
    }

    private void ExportMenu_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        AddItem(menu, "Export PNG Image...", () => ExportBoard("png"));
        AddItem(menu, "Export JPG Image...", () => ExportBoard("jpg"));
        AddItem(menu, "Export PDF Document...", () => ExportBoard("pdf"));
        AddItem(menu, "Export SVG Vector...", () => ExportBoard("svg"));
        menu.PlacementTarget = sender as UIElement;
        menu.IsOpen = true;
    }

    private void OpenThemes_Click(object sender, RoutedEventArgs e)
    {
        var page = _document.GetActivePage();
        var dlg = new ThemeGalleryDialog(page.Appearance) { Owner = this };
        dlg.ShowDialog();
        if (dlg.Applied)
        {
            page.Appearance = dlg.WorkingAppearance;
            if (!string.IsNullOrEmpty(dlg.LoadedImagePath))
                page.Appearance.CustomBackgroundAssetId = _projectService.RegisterAssetFromFile(dlg.LoadedImagePath);
            _board.InvalidateAssetCaches();
            ApplyBoardAppearance();
            _isDirty = true;
            UpdateTitleAndStatus();
        }
    }

    private void OpenGenerator_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ShapeGeneratorDialog { Owner = this };
        dlg.ShowDialog();
        if (dlg.Confirmed)
        {
            var p = _document.GetActivePage();
            var center = _board.ScreenToWorld(new Point(_board.ActualWidth * 0.5, _board.ActualHeight * 0.5));
            _undoRedo.PushSnapshot(p);
            var generated = ShapeGeneratorService.Generate(
                dlg.SelectedKind, center.X - 180, center.Y - 120, p.ActiveLayerId,
                _board.ActiveColorHex, _board.ActiveFillColorHex, dlg.Rows, dlg.Columns, dlg.Sides);
            int z = _board.GetNextZIndex();
            foreach (var el in generated) { el.ZIndex = z++; p.Elements.Add(el); }
            _isDirty = true;
            _board.Redraw();
            RefreshMinimap();
            UpdateTitleAndStatus();
        }
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new SettingsDialog(_settings, _document.GetActivePage()) { Owner = this };
        dlg.ShowDialog();
        if (dlg.Saved)
        {
            _settingsService.Save(_settings);
            ApplySettingsToWindow();
            _autoSaveTimer.Interval = TimeSpan.FromSeconds(Math.Max(15, _settings.AutoSaveIntervalSeconds));
            _board.Redraw();
        }
    }

    // ─────────────────────────────────────────────
    // Media Importing (Images, SVG, GIF, Video)
    // ─────────────────────────────────────────────

    private void ImportMediaDialog(string filter)
    {
        var dlg = new OpenFileDialog { Title = "Import Media onto Board", Filter = filter, Multiselect = true };
        if (dlg.ShowDialog(this) == true) ImportFiles(dlg.FileNames);
    }

    private void ImportFiles(string[] files)
    {
        var p = _document.GetActivePage();
        var center = _board.ScreenToWorld(new Point(_board.ActualWidth * 0.5, _board.ActualHeight * 0.5));
        _undoRedo.PushSnapshot(p);
        double offset = 0;

        foreach (var file in files)
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            if (ext == ".gif")
            {
                string? assetId = _projectService.RegisterAssetFromFile(file);
                p.Elements.Add(new GifElement
                {
                    LayerId = p.ActiveLayerId, Name = Path.GetFileName(file),
                    AssetId = assetId, SourcePath = file,
                    X = center.X - 150 + offset, Y = center.Y - 120 + offset,
                    Width = 300, Height = 240, IsPlaying = true, Loop = true,
                    ZIndex = _board.GetNextZIndex()
                });
            }
            else if (ext is ".mp4" or ".mov" or ".avi" or ".mkv" or ".wmv")
            {
                string? assetId = _projectService.RegisterAssetFromFile(file);
                p.Elements.Add(new VideoElement
                {
                    LayerId = p.ActiveLayerId, Name = Path.GetFileName(file),
                    AssetId = assetId, SourcePath = file,
                    X = center.X - 220 + offset, Y = center.Y - 150 + offset,
                    Width = 440, Height = 290, Loop = true,
                    ZIndex = _board.GetNextZIndex()
                });
            }
            else if (ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".webp" or ".svg")
            {
                string? assetId = _projectService.RegisterAssetFromFile(file);
                p.Elements.Add(new ImageElement
                {
                    LayerId = p.ActiveLayerId, Name = Path.GetFileName(file),
                    AssetId = assetId, SourcePath = file, IsSvg = ext == ".svg",
                    X = center.X - 170 + offset, Y = center.Y - 120 + offset,
                    Width = 340, Height = 240, HasShadow = true,
                    ZIndex = _board.GetNextZIndex()
                });
            }
            offset += 24;
        }

        _isDirty = true;
        _board.SyncHostedControls();
        _board.Redraw();
        RefreshMinimap();
        UpdateTitleAndStatus();
    }

    // ─────────────────────────────────────────────
    // Project Save / Load / Export
    // ─────────────────────────────────────────────

    private void NewBoard()
    {
        _document = BoardDocument.CreateDefault("Untitled Board", _settings.DefaultTheme);
        _currentFilePath = null;
        _isDirty = false;
        _undoRedo.Clear();
        _board.LoadPage(_document.GetActivePage());
        ApplyBoardAppearance();
        RebuildPageTabs();
        RebuildLayersPanel();
        UpdateTitleAndStatus();
    }

    private void OpenBoardDialog()
    {
        var dlg = new OpenFileDialog { Title = "Open Boardy Project", Filter = "Boardy Projects|*.boardy|All Files|*.*" };
        if (dlg.ShowDialog(this) == true)
            _ = OpenProjectFileAsync(dlg.FileName);
    }

    private async Task OpenProjectFileAsync(string path, bool isRecovery = false)
    {
        try
        {
            var doc = await _projectService.LoadAsync(path);
            _document = doc;
            _currentFilePath = isRecovery ? null : path;
            _isDirty = isRecovery;
            _undoRedo.Clear();
            _board.InvalidateAssetCaches();
            _board.LoadPage(_document.GetActivePage());
            ApplyBoardAppearance();
            RebuildPageTabs();
            RebuildLayersPanel();
            if (!isRecovery) _settingsService.AddRecentBoard(_settings, path, _document.Title, _document.GetActivePage().Appearance.StyleId);
            UpdateTitleAndStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not open board:\n{ex.Message}", "Open Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private async void SaveBoard_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrEmpty(_currentFilePath)) { SaveBoardAs(); return; }
        await SaveToPathAsync(_currentFilePath);
    }

    private async void SaveBoardAs()
    {
        var dlg = new SaveFileDialog
        {
            Title = "Save Boardy Project",
            Filter = "Boardy Project|*.boardy",
            FileName = $"{_document.Title}.boardy"
        };
        if (dlg.ShowDialog(this) == true)
            await SaveToPathAsync(dlg.FileName);
    }

    private async Task SaveToPathAsync(string path)
    {
        try
        {
            _document.Title = Path.GetFileNameWithoutExtension(path);
            await _projectService.SaveAsync(_document, path);
            _currentFilePath = path;
            _isDirty = false;
            _projectService.ClearAutoSave();
            _settingsService.AddRecentBoard(_settings, path, _document.Title, _document.GetActivePage().Appearance.StyleId);
            UpdateTitleAndStatus();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not save board:\n{ex.Message}", "Save Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExportBoard(string format)
    {
        var dlg = new SaveFileDialog
        {
            Title = $"Export Board as {format.ToUpperInvariant()}",
            Filter = $"{format.ToUpperInvariant()} File|*.{format}",
            FileName = $"{_document.Title}.{format}"
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            if (format == "svg")
            {
                var bounds = _board.ComputeContentBounds();
                if (bounds.IsEmpty) bounds = new Rect(0, 0, Math.Max(800, _board.ActualWidth), Math.Max(600, _board.ActualHeight));
                else bounds.Inflate(40, 40);
                ExportService.ExportSvg(_document.GetActivePage(), bounds, _projectService, dlg.FileName);
            }
            else
            {
                var bmp = _board.RenderToBitmap(includeBackground: true, dpiScale: 2.0);
                if (format == "png") ExportService.ExportPng(bmp, dlg.FileName);
                else if (format == "jpg") ExportService.ExportJpg(bmp, dlg.FileName);
                else if (format == "pdf") ExportService.ExportPdf(bmp, dlg.FileName);
            }
            StatusInfoLbl.Text = $"Exported {Path.GetFileName(dlg.FileName)}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Export failed:\n{ex.Message}", "Export Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void RenameBoard()
    {
        var p = _document.GetActivePage();
        var win = new Window
        {
            Title = "Rename Board", Width = 320, Height = 140, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = this, Background = new SolidColorBrush(Color.FromRgb(21, 25, 33)), ResizeMode = ResizeMode.NoResize
        };
        var tb = new TextBox { Text = p.Name, Margin = new Thickness(14, 14, 14, 10), Padding = new Thickness(6) };
        var ok = new Button { Content = "OK", Width = 80, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 14, 10) };
        ok.Click += (_, _) => { p.Name = string.IsNullOrWhiteSpace(tb.Text) ? p.Name : tb.Text.Trim(); win.Close(); RebuildPageTabs(); };
        win.Content = new StackPanel { Children = { tb, ok } };
        win.ShowDialog();
    }

    private void ClearCurrentPage()
    {
        var p = _document.GetActivePage();
        if (p.Elements.Count == 0) return;
        _undoRedo.PushSnapshot(p);
        p.Elements.Clear();
        _board.ClearSelection();
        _board.SyncHostedControls();
        _board.Redraw();
        _isDirty = true;
        UpdateTitleAndStatus();
    }

    // ─────────────────────────────────────────────
    // Multi-Page Tabs & Layers Panel
    // ─────────────────────────────────────────────

    private void RebuildPageTabs()
    {
        PageTabsPanel.Children.Clear();
        foreach (var pg in _document.Pages)
        {
            bool active = pg.Id == _document.ActivePageId;
            var btn = new Button
            {
                Content = pg.Name,
                FontSize = 11,
                Padding = new Thickness(10, 3, 10, 3),
                Margin = new Thickness(0, 0, 4, 0),
                Foreground = Brushes.White,
                Background = new SolidColorBrush(active ? Color.FromRgb(59, 130, 246) : Color.FromArgb(30, 255, 255, 255)),
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
            var captured = pg;
            btn.Click += (_, _) =>
            {
                _document.ActivePageId = captured.Id;
                _undoRedo.Clear();
                _board.LoadPage(captured);
                ApplyBoardAppearance();
                RebuildPageTabs();
                RebuildLayersPanel();
            };
            var ctx = new ContextMenu();
            AddItem(ctx, "Duplicate Page", () =>
            {
                var dup = new BoardPage { Name = captured.Name + " Copy", Appearance = captured.Appearance.Clone() };
                foreach (var el in captured.Elements) dup.Elements.Add(el.DeepClone());
                _document.Pages.Add(dup);
                _document.ActivePageId = dup.Id;
                _board.LoadPage(dup);
                RebuildPageTabs();
            });
            if (_document.Pages.Count > 1)
            {
                AddItem(ctx, "Delete Page", () =>
                {
                    _document.Pages.Remove(captured);
                    _board.LoadPage(_document.GetActivePage());
                    RebuildPageTabs();
                });
            }
            btn.ContextMenu = ctx;
            PageTabsPanel.Children.Add(btn);
        }
    }

    private void AddPage_Click(object sender, RoutedEventArgs e)
    {
        var np = new BoardPage
        {
            Name = $"Board {_document.Pages.Count + 1}",
            Appearance = _document.GetActivePage().Appearance.Clone()
        };
        _document.Pages.Add(np);
        _document.ActivePageId = np.Id;
        _undoRedo.Clear();
        _board.LoadPage(np);
        ApplyBoardAppearance();
        RebuildPageTabs();
        RebuildLayersPanel();
    }

    private void RebuildLayersPanel()
    {
        LayersList.Children.Clear();
        var p = _document.GetActivePage();
        foreach (var layer in p.Layers.OrderByDescending(l => l.Order))
        {
            var row = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(26, 255, 255, 255)),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(7, 4, 5, 4),
                Margin = new Thickness(0, 0, 0, 4)
            };
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var nameLbl = new TextBlock { Text = layer.Name, Foreground = Brushes.White, FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(nameLbl);

            var visBtn = new Button
            {
                Content = layer.IsVisible ? "👁" : "🚫", Width = 24, Height = 22, FontSize = 11,
                Background = Brushes.Transparent, Foreground = Brushes.White, BorderThickness = new Thickness(0), Cursor = Cursors.Hand
            };
            Grid.SetColumn(visBtn, 1);
            var captured = layer;
            visBtn.Click += (_, _) => { captured.IsVisible = !captured.IsVisible; RebuildLayersPanel(); _board.Redraw(); };
            g.Children.Add(visBtn);

            var lockBtn = new Button
            {
                Content = layer.IsLocked ? "🔒" : "🔓", Width = 24, Height = 22, FontSize = 11,
                Background = Brushes.Transparent, Foreground = Brushes.White, BorderThickness = new Thickness(0), Cursor = Cursors.Hand
            };
            Grid.SetColumn(lockBtn, 2);
            lockBtn.Click += (_, _) => { captured.IsLocked = !captured.IsLocked; RebuildLayersPanel(); };
            g.Children.Add(lockBtn);

            row.Child = g;
            LayersList.Children.Add(row);
        }
    }

    private void AddLayer_Click(object sender, RoutedEventArgs e)
    {
        var p = _document.GetActivePage();
        p.Layers.Add(new BoardLayer { Name = $"Layer {p.Layers.Count + 1}", Order = p.Layers.Count });
        RebuildLayersPanel();
    }

    // ─────────────────────────────────────────────
    // Object Manipulation, Clipboard & Alignment
    // ─────────────────────────────────────────────

    private void Undo_Click(object sender, RoutedEventArgs e)
    {
        if (_undoRedo.TryUndo(_document.GetActivePage()))
        {
            _board.ClearSelection();
            _board.SyncHostedControls();
            _board.Redraw();
            RefreshMinimap();
            UpdateTitleAndStatus();
        }
    }

    private void Redo_Click(object sender, RoutedEventArgs e)
    {
        if (_undoRedo.TryRedo(_document.GetActivePage()))
        {
            _board.ClearSelection();
            _board.SyncHostedControls();
            _board.Redraw();
            RefreshMinimap();
            UpdateTitleAndStatus();
        }
    }

    private void AcceptSmartShape_Click(object sender, RoutedEventArgs e) => _board.AcceptSmartShape();
    private void RejectSmartShape_Click(object sender, RoutedEventArgs e) => _board.RejectSmartShape();

    private void Duplicate_Click(object sender, RoutedEventArgs e)
    {
        if (_board.SelectedElements.Count == 0) return;
        var p = _document.GetActivePage();
        _undoRedo.PushSnapshot(p);
        var clones = new List<BoardElement>();
        foreach (var el in _board.SelectedElements)
        {
            var c = el.DeepClone();
            c.Id = Guid.NewGuid().ToString("N");
            if (c is StrokeElement st) st.TranslateBy(24, 24);
            else if (c is ShapeElement sh && sh.ShapeKind is ShapeKind.Line or ShapeKind.Arrow or ShapeKind.DoubleArrow)
            { sh.X += 24; sh.Y += 24; sh.EndX += 24; sh.EndY += 24; }
            else { c.X += 24; c.Y += 24; }
            c.ZIndex = _board.GetNextZIndex();
            p.Elements.Add(c);
            clones.Add(c);
        }
        _board.SetSelection(clones);
        _board.SyncHostedControls();
        _isDirty = true;
    }

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        if (_board.SelectedElements.Count == 0) return;
        var p = _document.GetActivePage();
        _undoRedo.PushSnapshot(p);
        foreach (var el in _board.SelectedElements.ToList()) p.Elements.Remove(el);
        _board.ClearSelection();
        _board.SyncHostedControls();
        _board.Redraw();
        _isDirty = true;
        UpdateTitleAndStatus();
    }

    private void BringFront_Click(object sender, RoutedEventArgs e)
    {
        int z = _board.GetNextZIndex();
        foreach (var el in _board.SelectedElements) el.ZIndex = z++;
        _board.Redraw();
    }

    private void SendBack_Click(object sender, RoutedEventArgs e)
    {
        var p = _document.GetActivePage();
        int minZ = p.Elements.Count == 0 ? 0 : p.Elements.Min(x => x.ZIndex) - 1;
        foreach (var el in _board.SelectedElements) el.ZIndex = minZ--;
        _board.Redraw();
    }

    private void Group_Click(object sender, RoutedEventArgs e)
    {
        if (_board.SelectedElements.Count < 2) return;
        string gid = Guid.NewGuid().ToString("N");
        foreach (var el in _board.SelectedElements) el.GroupId = gid;
        StatusInfoLbl.Text = "Grouped selected objects";
    }

    private void Ungroup_Click(object sender, RoutedEventArgs e)
    {
        foreach (var el in _board.SelectedElements) el.GroupId = null;
        StatusInfoLbl.Text = "Ungrouped";
    }

    private void LockToggle_Click(object sender, RoutedEventArgs e)
    {
        foreach (var el in _board.SelectedElements) el.IsLocked = !el.IsLocked;
        _board.ClearSelection();
    }

    private void FlipH_Click(object sender, RoutedEventArgs e) { foreach (var el in _board.SelectedElements) el.FlipX = !el.FlipX; _board.Redraw(); }
    private void FlipV_Click(object sender, RoutedEventArgs e) { foreach (var el in _board.SelectedElements) el.FlipY = !el.FlipY; _board.Redraw(); }
    private void ShadowToggle_Click(object sender, RoutedEventArgs e) { foreach (var el in _board.SelectedElements) el.HasShadow = !el.HasShadow; _board.Redraw(); }

    private void AlignLeft_Click(object sender, RoutedEventArgs e) => AlignSelected("left");
    private void AlignCenter_Click(object sender, RoutedEventArgs e) => AlignSelected("center");
    private void AlignRight_Click(object sender, RoutedEventArgs e) => AlignSelected("right");
    private void AlignTop_Click(object sender, RoutedEventArgs e) => AlignSelected("top");
    private void AlignBottom_Click(object sender, RoutedEventArgs e) => AlignSelected("bottom");

    private void AlignSelected(string mode)
    {
        var sel = _board.SelectedElements;
        if (sel.Count < 2) return;
        _undoRedo.PushSnapshot(_document.GetActivePage());
        var bounds = sel.Select(GeometryHelpers.GetElementBounds).ToList();
        double minX = bounds.Min(b => b.Left), maxX = bounds.Max(b => b.Right), midX = (minX + maxX) * 0.5;
        double minY = bounds.Min(b => b.Top), maxY = bounds.Max(b => b.Bottom);

        for (int i = 0; i < sel.Count; i++)
        {
            double dx = 0, dy = 0;
            if (mode == "left") dx = minX - bounds[i].Left;
            else if (mode == "center") dx = midX - (bounds[i].Left + bounds[i].Width * 0.5);
            else if (mode == "right") dx = maxX - bounds[i].Right;
            else if (mode == "top") dy = minY - bounds[i].Top;
            else if (mode == "bottom") dy = maxY - bounds[i].Bottom;

            if (sel[i] is StrokeElement st) st.TranslateBy(dx, dy);
            else if (sel[i] is ShapeElement sh && sh.ShapeKind is ShapeKind.Line or ShapeKind.Arrow or ShapeKind.DoubleArrow)
            { sh.X += dx; sh.Y += dy; sh.EndX += dx; sh.EndY += dy; }
            else { sel[i].X += dx; sel[i].Y += dy; }
        }
        _board.Redraw();
    }

    private void ZoomIn_Click(object sender, RoutedEventArgs e) => _board.ZoomBy(1.18);
    private void ZoomOut_Click(object sender, RoutedEventArgs e) => _board.ZoomBy(1.0 / 1.18);
    private void ZoomFit_Click(object sender, RoutedEventArgs e) => _board.ZoomToFit();
    private void ZoomReset_Click(object sender, RoutedEventArgs e) => _board.ResetZoom();

    // ─────────────────────────────────────────────
    // Keyboard Shortcuts
    // ─────────────────────────────────────────────

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (Keyboard.FocusedElement is TextBox) return;
        bool ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        bool shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

        if (e.Key == Key.Space) { _board.SetSpacePan(true); return; }
        if (e.Key == Key.F10) { ToggleBoardOnlyMode(); e.Handled = true; return; }
        if (e.Key == Key.H && ctrl && shift) { ToggleBoardOnlyMode(); e.Handled = true; return; }
        if (e.Key == Key.F11) { ToggleFullscreen(); e.Handled = true; return; }
        if (e.Key == Key.Escape)
        {
            if (_isBoardOnly) ToggleBoardOnlyMode();
            else if (_isFullscreen) ToggleFullscreen();
            else { _board.RejectSmartShape(); _board.ClearSelection(); }
            e.Handled = true; return;
        }
        if (e.Key == Key.Delete) { Delete_Click(this, e); e.Handled = true; return; }

        if (ctrl)
        {
            switch (e.Key)
            {
                case Key.Z: Undo_Click(this, e); e.Handled = true; break;
                case Key.Y: Redo_Click(this, e); e.Handled = true; break;
                case Key.S: if (shift) SaveBoardAs(); else SaveBoard_Click(this, e); e.Handled = true; break;
                case Key.O: OpenBoardDialog(); e.Handled = true; break;
                case Key.N: NewBoard(); e.Handled = true; break;
                case Key.A: _board.SelectAll(); e.Handled = true; break;
                case Key.D: Duplicate_Click(this, e); e.Handled = true; break;
                case Key.G: if (shift) Ungroup_Click(this, e); else Group_Click(this, e); e.Handled = true; break;
                case Key.D0: _board.ZoomToFit(); e.Handled = true; break;
                case Key.D1: _board.ResetZoom(); e.Handled = true; break;
                case Key.C:
                    _clipboard = _board.SelectedElements.Select(x => x.DeepClone()).ToList();
                    e.Handled = true; break;
                case Key.X:
                    _clipboard = _board.SelectedElements.Select(x => x.DeepClone()).ToList();
                    Delete_Click(this, e);
                    e.Handled = true; break;
                case Key.V:
                    if (_clipboard.Count > 0)
                    {
                        var p = _document.GetActivePage();
                        _undoRedo.PushSnapshot(p);
                        var pasted = new List<BoardElement>();
                        foreach (var src in _clipboard)
                        {
                            var c = src.DeepClone();
                            c.Id = Guid.NewGuid().ToString("N");
                            if (c is StrokeElement st) st.TranslateBy(28, 28);
                            else { c.X += 28; c.Y += 28; }
                            c.ZIndex = _board.GetNextZIndex();
                            p.Elements.Add(c);
                            pasted.Add(c);
                        }
                        _board.SetSelection(pasted);
                        _board.SyncHostedControls();
                        _board.Redraw();
                        _isDirty = true;
                    }
                    e.Handled = true; break;
            }
            return;
        }

        // Single-key quick tool shortcuts
        switch (e.Key)
        {
            case Key.V: SelectTool(DrawingTool.Select); break;
            case Key.P: SelectTool(DrawingTool.Pen); break;
            case Key.E: SelectTool(DrawingTool.Eraser); break;
            case Key.T: SelectTool(DrawingTool.Text); break;
            case Key.S: SelectTool(DrawingTool.Shape); break;
        }
    }

    private void Window_PreviewKeyUp(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Space) _board.SetSpacePan(false);
    }

    private static void AddItem(ItemsControl menu, string header, Action onClick)
    {
        var mi = new MenuItem { Header = header };
        mi.Click += (_, _) => onClick();
        menu.Items.Add(mi);
    }
}
