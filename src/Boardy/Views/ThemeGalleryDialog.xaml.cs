using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Boardy.Helpers;
using Boardy.Models;
using Boardy.Services;
using Microsoft.Win32;

namespace Boardy.Views;

public partial class ThemeGalleryDialog : Window
{
    private bool _suppress;
    public BoardAppearance WorkingAppearance { get; private set; }
    public string? LoadedImagePath { get; private set; }
    public bool Applied { get; private set; }

    public ThemeGalleryDialog(BoardAppearance current)
    {
        InitializeComponent();
        WorkingAppearance = current.Clone();

        FrameCombo.ItemsSource = Enum.GetValues<FrameStyle>();
        PatternCombo.ItemsSource = Enum.GetValues<BoardPattern>();

        SyncControlsFromAppearance();
        BuildThemeCards();
    }

    private void BuildThemeCards()
    {
        ThemeGrid.Children.Clear();
        foreach (var preset in BoardThemePreset.All)
        {
            var isSelected = preset.Id == WorkingAppearance.StyleId;
            var card = new Border
            {
                Width = 172,
                Height = 136,
                Margin = new Thickness(0, 0, 12, 12),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Color.FromRgb(28, 34, 45)),
                BorderBrush = new SolidColorBrush(isSelected ? Color.FromRgb(59, 130, 246) : Color.FromArgb(46, 255, 255, 255)),
                BorderThickness = new Thickness(isSelected ? 2 : 1),
                Cursor = Cursors.Hand,
                Padding = new Thickness(8)
            };

            var stack = new StackPanel();
            var bg = GeometryHelpers.ParseColor(preset.Appearance.BackgroundColorHex);
            var fc = GeometryHelpers.ParseColor(preset.Appearance.FrameColorHex);

            var previewOuter = new Border
            {
                Height = 76,
                CornerRadius = new CornerRadius(6),
                BorderBrush = new SolidColorBrush(fc),
                BorderThickness = new Thickness(Math.Clamp(preset.Appearance.FrameThickness * 0.35, 2, 6)),
                ClipToBounds = true,
                Background = preset.Appearance.Texture == SurfaceTextureKind.Transparent
                    ? CreateCheckerBrush()
                    : BoardTextureGenerator.GetSurfaceTextureBrush(preset.Appearance.Texture, preset.Appearance.TextureIntensity, bg)
            };

            // Add miniature grid/dots visual inside preview
            if (preset.Appearance.Pattern == BoardPattern.SquareGrid || preset.Appearance.Pattern == BoardPattern.BlueprintGrid)
            {
                var gc = GeometryHelpers.ParseColor(preset.Appearance.GridColorHex);
                var gBrush = new DrawingBrush
                {
                    TileMode = TileMode.Tile,
                    Viewport = new Rect(0, 0, 12, 12),
                    ViewportUnits = BrushMappingMode.Absolute,
                    Drawing = new GeometryDrawing(null, new Pen(new SolidColorBrush(gc), 0.7),
                        new RectangleGeometry(new Rect(0, 0, 12, 12)))
                };
                previewOuter.Child = new Border { Background = gBrush };
            }
            else if (preset.Appearance.Pattern == BoardPattern.DottedGrid)
            {
                var gc = GeometryHelpers.ParseColor(preset.Appearance.GridColorHex);
                var dBrush = new DrawingBrush
                {
                    TileMode = TileMode.Tile,
                    Viewport = new Rect(0, 0, 12, 12),
                    ViewportUnits = BrushMappingMode.Absolute,
                    Drawing = new GeometryDrawing(new SolidColorBrush(gc), null, new EllipseGeometry(new Point(6, 6), 1.3, 1.3))
                };
                previewOuter.Child = new Border { Background = dBrush };
            }

            stack.Children.Add(previewOuter);
            stack.Children.Add(new TextBlock
            {
                Text = preset.Name,
                Foreground = Brushes.White,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(2, 6, 2, 0)
            });
            stack.Children.Add(new TextBlock
            {
                Text = preset.Subtitle,
                Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)),
                FontSize = 10,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(2, 1, 2, 0)
            });

            card.Child = stack;
            var captured = preset;
            card.MouseLeftButtonDown += (_, _) =>
            {
                WorkingAppearance = captured.Appearance.Clone();
                SyncControlsFromAppearance();
                BuildThemeCards();
            };
            ThemeGrid.Children.Add(card);
        }
    }

    private static Brush CreateCheckerBrush()
    {
        var dg = new DrawingGroup();
        dg.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(71, 85, 105)), null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
        dg.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(100, 116, 139)), null, new RectangleGeometry(new Rect(0, 0, 8, 8))));
        dg.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(100, 116, 139)), null, new RectangleGeometry(new Rect(8, 8, 8, 8))));
        return new DrawingBrush(dg) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 16, 16), ViewportUnits = BrushMappingMode.Absolute };
    }

    private void SyncControlsFromAppearance()
    {
        _suppress = true;
        FrameCombo.SelectedItem = WorkingAppearance.Frame;
        PatternCombo.SelectedItem = WorkingAppearance.Pattern;
        ShowGridCheck.IsChecked = WorkingAppearance.ShowGrid;
        ShowTrayCheck.IsChecked = WorkingAppearance.ShowMarkerTray;
        ShowCornersCheck.IsChecked = WorkingAppearance.ShowCornerDetails;
        TextureSlider.Value = WorkingAppearance.TextureIntensity;
        GlossSlider.Value = WorkingAppearance.GlossIntensity;
        BrightnessSlider.Value = WorkingAppearance.Brightness;
        FrameThickSlider.Value = WorkingAppearance.FrameThickness;
        CornerRadiusSlider.Value = WorkingAppearance.CornerRadius;
        GridSpacingSlider.Value = WorkingAppearance.GridSpacing;
        _suppress = false;
    }

    private void Custom_Changed(object sender, EventArgs e)
    {
        if (_suppress || !IsLoaded) return;
        if (FrameCombo.SelectedItem is FrameStyle fs) WorkingAppearance.Frame = fs;
        if (PatternCombo.SelectedItem is BoardPattern bp) WorkingAppearance.Pattern = bp;
        WorkingAppearance.ShowGrid = ShowGridCheck.IsChecked == true;
        WorkingAppearance.ShowMarkerTray = ShowTrayCheck.IsChecked == true;
        WorkingAppearance.ShowCornerDetails = ShowCornersCheck.IsChecked == true;
        WorkingAppearance.TextureIntensity = TextureSlider.Value;
        WorkingAppearance.GlossIntensity = GlossSlider.Value;
        WorkingAppearance.Brightness = BrightnessSlider.Value;
        WorkingAppearance.FrameThickness = FrameThickSlider.Value;
        WorkingAppearance.CornerRadius = CornerRadiusSlider.Value;
        WorkingAppearance.GridSpacing = GridSpacingSlider.Value;
    }

    private void LoadCustomImage_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "Choose Board Background Image",
            Filter = "Image Files|*.png;*.jpg;*.jpeg;*.bmp;*.webp|All Files|*.*"
        };
        if (dlg.ShowDialog(this) == true)
        {
            LoadedImagePath = dlg.FileName;
            WorkingAppearance.StyleId = BoardStyleId.CustomImage;
            WorkingAppearance.CustomBackgroundPath = dlg.FileName;
            BuildThemeCards();
        }
    }

    private void Header_Drag(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Apply_Click(object sender, RoutedEventArgs e) { Applied = true; Close(); }
}
