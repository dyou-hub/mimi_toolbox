using MimiToolbox.Desktop.Presentation;

namespace MimiToolbox.Desktop.ViewModels;

public sealed class CategoryFilterViewModel : ObservableObject
{
    public string Label { get; }
    public string? Key { get; }
    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }
    public RelayCommand Command { get; }
    public CategoryFilterViewModel(string label, string? key, Action<CategoryFilterViewModel> select)
    {
        Label = label;
        Key = key;
        Command = new(() => select(this));
    }
}
