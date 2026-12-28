using System.Windows.Input;

namespace MimiToolbox.Desktop.Presentation;

public sealed class RelayCommand(Action execute) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => execute();
}

/// <summary>ICommand 的异步边界：防重入且集中报告异常，调用方不会遗失 Task。</summary>
public sealed class AsyncCommand(Func<Task> execute, Action<Exception> onError) : ICommand
{
    private bool _executing;
    public event EventHandler? CanExecuteChanged;
    public bool CanExecute(object? parameter) => !_executing;

    public async void Execute(object? parameter)
    {
        if (_executing) return;
        _executing = true;
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        try { await execute(); }
        catch (Exception exception) { onError(exception); }
        finally
        {
            _executing = false;
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
