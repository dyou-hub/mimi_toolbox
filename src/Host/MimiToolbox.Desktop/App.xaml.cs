using System.IO;
using System.Windows;
using MimiToolbox.Desktop.CompositionRoot;
using MimiToolbox.Desktop.Diagnostics;
using MimiToolbox.Desktop.Views;

namespace MimiToolbox.Desktop;

public partial class App : System.Windows.Application
{
    private FileDiagnostics? _diagnostics;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Mimi_toolbox");
            if (e.Args.Length > 0)
            {
                if (e.Args.Length != 2 || e.Args[0] != "--data-dir") throw new ArgumentException("仅支持 --data-dir <数据目录> 参数。");
                directory = Path.GetFullPath(e.Args[1]);
            }
            _diagnostics = new(directory);
            DispatcherUnhandledException += (_, args) =>
            {
                _diagnostics.Write(args.Exception);
                MessageBox.Show("工具箱遇到未处理的错误，将关闭。详情已记录在数据目录的 logs 中。", "Mimi_toolbox", MessageBoxButton.OK, MessageBoxImage.Error);
                args.Handled = true;
                Shutdown(1);
            };
            var viewModel = DesktopComposition.Create(directory, _diagnostics);
            await viewModel.InitializeAsync();
            MainWindow = new MainWindow { DataContext = viewModel };
            MainWindow.Show();
        }
        catch (Exception exception)
        {
            _diagnostics?.Write(exception);
            MessageBox.Show($"工具箱无法启动：{exception.Message}", "Mimi_toolbox", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
