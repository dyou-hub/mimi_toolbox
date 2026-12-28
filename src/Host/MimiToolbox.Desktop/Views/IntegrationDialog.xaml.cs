using System.Windows;
using System.Windows.Input;
namespace MimiToolbox.Desktop.Views;
public partial class IntegrationDialog : Window
{
    public IntegrationDialog()
    {
        InitializeComponent();
        Loaded += (_, _) => DismissButton.Focus();
    }
    private void CloseClick(object sender, RoutedEventArgs e) => Close();
    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }
}
