using MimiToolbox.Desktop.Views;

namespace MimiToolbox.Desktop.Services;

public sealed class WpfUserDialogService : IUserDialogService
{
    public void ShowIntegrationGuide() => new IntegrationDialog { Owner = System.Windows.Application.Current.MainWindow }.ShowDialog();
}
