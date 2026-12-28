using System.Windows;
using System.Windows.Controls;
using MimiToolbox.Desktop.ViewModels;

namespace MimiToolbox.Desktop.Views;

public partial class CatalogView : UserControl
{
    public CatalogView() => InitializeComponent();
    public void FocusSearch() { SearchInput.Focus(); SearchInput.SelectAll(); }
    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (DataContext is ShellViewModel viewModel) viewModel.SetContentWidth(e.NewSize.Width);
    }
}
