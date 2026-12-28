using MimiToolbox.Desktop.Presentation;
using MimiToolbox.ToolCatalog.Contracts;

namespace MimiToolbox.Desktop.ViewModels;

public sealed class ToolCardViewModel : ObservableObject
{
    public ToolSummary Tool { get; }
    public string Id => Tool.Id.Value;
    public string Name => Tool.DisplayName;
    public string Description => Tool.Description;
    public string Category => Tool.Category;
    public string CategoryKey => Tool.CategoryKey;
    public string IntegrationHint => Tool.IntegrationHint;
    public IReadOnlyList<string> Tags => Tool.Tags;
    public IReadOnlyList<CapabilitySummary> Capabilities => Tool.Capabilities;
    public string AvailabilityText => Tool.Availability switch { ToolAvailability.Planned => "规划中", ToolAvailability.Registered => "已接入", _ => "已禁用" };
    public string VersionText => Tool.Availability == ToolAvailability.Planned ? "待开发后确定" : "由工具模块提供";
    public string Icon => CategoryKey switch { "Network" => "\uE968", "Device" => "\uE713", _ => "\uE756" };
    public string IconColor => CategoryKey switch { "Network" => "#A5BFE3", "Device" => "#A6D9C5", _ => "#D6C09B" };
    public string IconBackground => CategoryKey switch { "Network" => "#263341", "Device" => "#263B33", _ => "#3A342B" };
    public RelayCommand OpenCommand { get; }
    public AsyncCommand FavoriteCommand { get; }
    private bool _isFavorite;
    public bool IsFavorite { get => _isFavorite; set { if (Set(ref _isFavorite, value)) { OnPropertyChanged(nameof(FavoriteHint)); OnPropertyChanged(nameof(FavoriteLabel)); } } }
    public string FavoriteHint => IsFavorite ? $"取消收藏{Name}" : $"收藏{Name}";
    public string FavoriteLabel => IsFavorite ? "已收藏规划" : "收藏这个规划";
    private bool _isSelected;
    public bool IsSelected { get => _isSelected; set => Set(ref _isSelected, value); }

    public ToolCardViewModel(ToolSummary tool, Action<ToolCardViewModel> open, Func<ToolCardViewModel, Task> toggleFavorite, Action<Exception> onError)
    {
        Tool = tool;
        OpenCommand = new(() => open(this));
        FavoriteCommand = new(() => toggleFavorite(this), onError);
    }
}
