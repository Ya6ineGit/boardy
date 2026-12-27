using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Boardy.Helpers;
using Boardy.Models;

namespace Boardy.Controls;

public partial class ColorPickerControl : UserControl
{
    private bool _suppress;
    private bool _draggingSv;
    private double _h = 220, _s = 0.84, _v = 0.92;
    private byte _a = 255;

    public event EventHandler<Color>? ColorSelected;
    public event EventHandler<string>? SaveColorRequested;

    public Color CurrentColor { get; private set; } = Color.FromRgb(37, 99, 235);

    public ColorPickerControl()
    {
        InitializeComponent();
        foreach (var p in ColorPalettes.Presets)
            PaletteCombo.Items.Add(p.Name);
        PaletteCombo.SelectedIndex = 0;
        Loaded += (_, _) => UpdateSvCursor();
    }

    public void SetColor(string hex)
    {
        var c = GeometryHelpers.ParseColor(hex);
        SetColor(c, false);
    }

    public void SetColor(Color c, bool raiseEvent = true)
    {
        _suppress = true;
        CurrentColor = c;
        (_h, _s, _v) = GeometryHelpers.RgbToHsv(c);
        _a = c.A;
        HueSlider.Value = _h;
        AlphaSlider.Value = _a;
        RSlider.Value = c.R;
        GSlider.Value = c.G;
        BSlider.Value = c.B;
        SyncVisuals();
        _suppress = false;
        if (raiseEvent) ColorSelected?.Invoke(this, c);
    }

    public void RefreshSavedAndRecent(IEnumerable<string> saved, IEnumerable<string> recent)
    {
        PopulateSwatches(SavedSwatches, saved);
        PopulateSwatches(RecentSwatches, recent);
    }

    private void SyncVisuals()
    {
        SvHueBg.Fill = new SolidColorBrush(GeometryHelpers.HsvToRgb(_h, 1, 1));
        PreviewSwatch.Background = new SolidColorBrush(CurrentColor);
        HexBox.Text = GeometryHelpers.ToHex(CurrentColor);
        AlphaLabel.Text = $"{(int)Math.Round(_a / 2.55)}%";
        RLbl.Text = CurrentColor.R.ToString();
        GLbl.Text = CurrentColor.G.ToString();
        BLbl.Text = CurrentColor.B.ToString();
        UpdateSvCursor();
    }

    private void UpdateSvCursor()
    {
        double w = SvArea.ActualWidth;
        double h = SvArea.ActualHeight;
        if (w <= 1 || h <= 1) return;
        Canvas.SetLeft(SvCursor, _s * w - 6);
        Canvas.SetTop(SvCursor, (1 - _v) * h - 6);
    }

    private void HsvSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppress || !IsLoaded) return;
        _suppress = true;
        _h = HueSlider.Value;
        _a = (byte)Math.Clamp(AlphaSlider.Value, 0, 255);
        CurrentColor = GeometryHelpers.HsvToRgb(_h, _s, _v, _a);
        RSlider.Value = CurrentColor.R;
        GSlider.Value = CurrentColor.G;
        BSlider.Value = CurrentColor.B;
        SyncVisuals();
        _suppress = false;
        ColorSelected?.Invoke(this, CurrentColor);
    }

    private void RgbSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_suppress || !IsLoaded) return;
        _suppress = true;
        CurrentColor = Color.FromArgb(_a, (byte)RSlider.Value, (byte)GSlider.Value, (byte)BSlider.Value);
        (_h, _s, _v) = GeometryHelpers.RgbToHsv(CurrentColor);
        HueSlider.Value = _h;
        SyncVisuals();
        _suppress = false;
        ColorSelected?.Invoke(this, CurrentColor);
    }

    private void SvArea_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _draggingSv = true;
        SvArea.CaptureMouse();
        PickSv(e.GetPosition(SvArea));
    }

    private void SvArea_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_draggingSv) return;
        PickSv(e.GetPosition(SvArea));
    }

    private void SvArea_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _draggingSv = false;
        SvArea.ReleaseMouseCapture();
    }

    private void PickSv(Point p)
    {
        double w = Math.Max(1, SvArea.ActualWidth);
        double h = Math.Max(1, SvArea.ActualHeight);
        _s = Math.Clamp(p.X / w, 0, 1);
        _v = Math.Clamp(1 - p.Y / h, 0, 1);
        _suppress = true;
        CurrentColor = GeometryHelpers.HsvToRgb(_h, _s, _v, _a);
        RSlider.Value = CurrentColor.R;
        GSlider.Value = CurrentColor.G;
        BSlider.Value = CurrentColor.B;
        SyncVisuals();
        _suppress = false;
        ColorSelected?.Invoke(this, CurrentColor);
    }

    private void HexBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) ApplyHexInput();
    }

    private void HexBox_LostFocus(object sender, RoutedEventArgs e) => ApplyHexInput();

    private void ApplyHexInput()
    {
        if (_suppress) return;
        var c = GeometryHelpers.ParseColor(HexBox.Text, CurrentColor);
        SetColor(c, true);
    }

    private void SaveColor_Click(object sender, RoutedEventArgs e) =>
        SaveColorRequested?.Invoke(this, GeometryHelpers.ToHex(CurrentColor));

    private void PaletteCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        int idx = PaletteCombo.SelectedIndex;
        if (idx < 0 || idx >= ColorPalettes.Presets.Length) return;
        PopulateSwatches(PaletteSwatches, ColorPalettes.Presets[idx].HexColors);
    }

    private void PopulateSwatches(WrapPanel panel, IEnumerable<string> hexList)
    {
        panel.Children.Clear();
        foreach (var hex in hexList)
        {
            var c = GeometryHelpers.ParseColor(hex);
            var btn = new Button
            {
                Width = 22, Height = 22, Margin = new Thickness(0, 0, 5, 5),
                Background = new SolidColorBrush(c),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                ToolTip = hex,
                Cursor = Cursors.Hand
            };
            var captured = c;
            btn.Click += (_, _) => SetColor(captured, true);
            panel.Children.Add(btn);
        }
    }
}
