using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using MimiToolbox.Desktop.ViewModels;

namespace MimiToolbox.Desktop.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContextChanged += (_, args) =>
        {
            if (args.OldValue is ShellViewModel oldViewModel) oldViewModel.PropertyChanged -= OnViewModelChanged;
            if (args.NewValue is ShellViewModel newViewModel) newViewModel.PropertyChanged += OnViewModelChanged;
        };
        Closed += (_, _) => { if (DataContext is ShellViewModel viewModel) viewModel.PropertyChanged -= OnViewModelChanged; };
    }

    private void OnViewModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ShellViewModel.CurrentPage)) ContentScroll.ScrollToTop();
    }

    private void MinimizeClick(object sender, RoutedEventArgs e) => SystemCommands.MinimizeWindow(this);
    private void MaximizeClick(object sender, RoutedEventArgs e)
    {
        if (WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(this);
        else SystemCommands.MaximizeWindow(this);
    }
    private void CloseClick(object sender, RoutedEventArgs e) => Close();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (DataContext is not ShellViewModel viewModel) return;
        if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (!viewModel.IsCatalog) viewModel.HomeCommand.Execute(null);
            Catalog.FocusSearch();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && !string.IsNullOrEmpty(viewModel.StatusMessage))
        {
            viewModel.DismissStatusCommand.Execute(null);
            e.Handled = true;
        }
    }
}
