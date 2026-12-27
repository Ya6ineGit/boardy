using System.Windows;
using System.Windows.Input;
using Boardy.Services;

namespace Boardy.Views;

public partial class ShapeGeneratorDialog : Window
{
    public GeneratedTemplateKind SelectedKind { get; private set; }
    public int Rows => (int)RowsSlider.Value;
    public int Columns => (int)ColsSlider.Value;
    public int Sides => (int)SidesSlider.Value;
    public bool Confirmed { get; private set; }

    public ShapeGeneratorDialog()
    {
        InitializeComponent();
        TemplateCombo.ItemsSource = Enum.GetValues<GeneratedTemplateKind>();
        TemplateCombo.SelectedIndex = 0;

        RowsSlider.ValueChanged += (_, _) => RowsLbl.Text = $"{(int)RowsSlider.Value} rows";
        ColsSlider.ValueChanged += (_, _) => ColsLbl.Text = $"{(int)ColsSlider.Value} columns";
        SidesSlider.ValueChanged += (_, _) => SidesLbl.Text = $"{(int)SidesSlider.Value} sides";
    }

    private void Header_Drag(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

    private void Insert_Click(object sender, RoutedEventArgs e)
    {
        if (TemplateCombo.SelectedItem is GeneratedTemplateKind k) SelectedKind = k;
        Confirmed = true;
        Close();
    }
}
