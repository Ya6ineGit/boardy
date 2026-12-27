using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
using Boardy.Models;

namespace Boardy.Views;

public partial class SettingsDialog : Window
{
    private readonly AppSettings _settings;
    private readonly BoardPage _activePage;
    private ObservableCollection<ShortcutBinding> _shortcuts;

    public bool Saved { get; private set; }

    public SettingsDialog(AppSettings settings, BoardPage activePage)
    {
        InitializeComponent();
        _settings = settings;
        _activePage = activePage;

        DockCombo.ItemsSource = Enum.GetValues<ToolbarDockPosition>();
        DockCombo.SelectedItem = settings.ToolbarPosition;

        AutoSaveCheck.IsChecked = settings.AutoSaveEnabled;
        IntervalBox.Text = settings.AutoSaveIntervalSeconds.ToString();
        SnapGridCheck.IsChecked = settings.SnapToGrid;
        SmartGuidesCheck.IsChecked = settings.SmartGuides;
        ShowMinimapCheck.IsChecked = settings.ShowMinimap;
        ShowStatusBarCheck.IsChecked = settings.ShowStatusBar;
        CompactToolbarCheck.IsChecked = settings.CompactToolbar;
        FramelessCheck.IsChecked = settings.FramelessMode;
        OpacitySlider.Value = settings.WindowOpacity;
        UseBoundsCheck.IsChecked = activePage.UseCanvasBounds;

        _shortcuts = new ObservableCollection<ShortcutBinding>(
            settings.Shortcuts.Select(s => new ShortcutBinding { ActionId = s.ActionId, DisplayName = s.DisplayName, Gesture = s.Gesture }));
        ShortcutsGrid.ItemsSource = _shortcuts;
    }

    private void ResetShortcuts_Click(object sender, RoutedEventArgs e)
    {
        _shortcuts = new ObservableCollection<ShortcutBinding>(AppSettings.DefaultShortcuts());
        ShortcutsGrid.ItemsSource = _shortcuts;
    }

    private void Header_Drag(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        _settings.AutoSaveEnabled = AutoSaveCheck.IsChecked == true;
        if (int.TryParse(IntervalBox.Text, out var sec))
            _settings.AutoSaveIntervalSeconds = Math.Clamp(sec, 10, 600);
        _settings.SnapToGrid = SnapGridCheck.IsChecked == true;
        _settings.SmartGuides = SmartGuidesCheck.IsChecked == true;
        _settings.ShowMinimap = ShowMinimapCheck.IsChecked == true;
        _settings.ShowStatusBar = ShowStatusBarCheck.IsChecked == true;
        _settings.CompactToolbar = CompactToolbarCheck.IsChecked == true;
        _settings.FramelessMode = FramelessCheck.IsChecked == true;
        _settings.WindowOpacity = OpacitySlider.Value;
        if (DockCombo.SelectedItem is ToolbarDockPosition pos) _settings.ToolbarPosition = pos;
        _activePage.UseCanvasBounds = UseBoundsCheck.IsChecked == true;
        _settings.Shortcuts = _shortcuts.ToList();
        Saved = true;
        Close();
    }
}
