using System.Collections.ObjectModel;
using MimiToolbox.Desktop.Presentation;
using MimiToolbox.Desktop.Services;
using MimiToolbox.ToolCatalog.Contracts;
using MimiToolbox.ToolExecution.Application;
using MimiToolbox.ToolExecution.Domain;
using MimiToolbox.Workspace.Application;

namespace MimiToolbox.Desktop.ViewModels;

public enum ShellPage { Home, Favorites, Tool, Settings, About }

public sealed class ShellViewModel : ObservableObject
{
    private readonly IToolCatalog _catalog;
    private readonly WorkspaceService _workspace;
    private readonly ToolExecutionService _execution;
    private readonly Action<Exception> _logError;
    private WorkspacePreferences _preferences = WorkspacePreferences.Default;
    private ShellPage _currentPage;
    private string _query = "";
    private string? _categoryKey;
    private string _statusMessage = "";
    private int _cardColumns = 3;
    private int _runningCount;
    private ToolCardViewModel? _selectedTool;

    public ObservableCollection<ToolCardViewModel> Tools { get; } = [];
    public ObservableCollection<ToolCardViewModel> VisibleTools { get; } = [];
    public ObservableCollection<CategoryFilterViewModel> Categories { get; } = [];
    public string DataDirectory { get; }
    public string AppVersion => "v0.1.0";
    public RelayCommand HomeCommand { get; }
    public RelayCommand FavoritesCommand { get; }
    public RelayCommand SettingsCommand { get; }
    public RelayCommand AboutCommand { get; }
    public RelayCommand AddToolCommand { get; }
    public RelayCommand ClearFilterCommand { get; }
    public RelayCommand DismissStatusCommand { get; }
    public AsyncCommand ToggleCompactCommand { get; }
    public AsyncCommand StartHomeCommand { get; }
    public AsyncCommand StartFavoritesCommand { get; }
    public AsyncCommand ResetPreferencesCommand { get; }
    public AsyncCommand OpenSelectedToolCommand { get; }

    public ShellPage CurrentPage => _currentPage;
    public bool IsHome => _currentPage == ShellPage.Home;
    public bool IsFavorites => _currentPage == ShellPage.Favorites;
    public bool IsCatalog => IsHome || IsFavorites;
    public bool IsTool => _currentPage == ShellPage.Tool;
    public bool IsSettings => _currentPage == ShellPage.Settings;
    public bool IsAbout => _currentPage == ShellPage.About;
    public string PageTitle => _currentPage switch { ShellPage.Favorites => "我的收藏", ShellPage.Tool => SelectedTool?.Name ?? "工具", ShellPage.Settings => "设置", ShellPage.About => "关于 Mimi", _ => "工作台" };
    public string PageEyebrow => _currentPage switch { ShellPage.Favorites => "YOUR FAVORITES", ShellPage.Settings => "MAKE IT YOURS", ShellPage.About => "A SPACE FOR YOUR IDEAS", _ => "YOUR PERSONAL WORKSPACE" };
    public string PageDescription => _currentPage switch { ShellPage.Favorites => "给常用的工具留一个更近的位置。", ShellPage.Settings => "让这个空间，更符合你的使用习惯。", ShellPage.About => "让你自己做的工具，有一个共同的家。", _ => "不同的工具，同一个顺手的入口。" };
    public ToolCardViewModel? SelectedTool { get => _selectedTool; private set => Set(ref _selectedTool, value); }
    public string Query { get => _query; set { if (Set(ref _query, value)) FilterTools(); } }
    public string StatusMessage { get => _statusMessage; private set => Set(ref _statusMessage, value); }
    public int CardColumns { get => _cardColumns; private set => Set(ref _cardColumns, value); }
    public int PlannedCount => Tools.Count(t => t.Tool.Availability == ToolAvailability.Planned);
    public int RegisteredCount => Tools.Count(t => t.Tool.Availability == ToolAvailability.Registered);
    public int RunningCount { get => _runningCount; private set => Set(ref _runningCount, value); }
    public int FavoriteCount => Tools.Count(t => t.IsFavorite);
    public bool CompactCards => _preferences.CompactCards;
    public bool IsStartHome => _preferences.StartPage == StartPage.Home;
    public bool IsStartFavorites => _preferences.StartPage == StartPage.Favorites;
    public bool HasNoResults => VisibleTools.Count == 0;
    public string CatalogHeading => IsFavorites ? "已收藏的规划" : "工具目录";
    public string ResultLabel => $"{VisibleTools.Count} 个{(IsFavorites ? "收藏" : "规划示例")}";
    public string EmptyTitle => IsFavorites && FavoriteCount == 0 ? "把顺手的工具，留在这里" : "没有找到匹配的工具";
    public string EmptyDescription => IsFavorites && FavoriteCount == 0 ? "在工具卡片上点击星标，收藏你感兴趣的规划。" : "换个关键词，或清空筛选再试试。";

    public ShellViewModel(IToolCatalog catalog, WorkspaceService workspace, ToolExecutionService execution,
        IUserDialogService dialogs, string dataDirectory, Action<Exception> logError)
    {
        _catalog = catalog; _workspace = workspace; _execution = execution; _logError = logError;
        DataDirectory = dataDirectory;
        HomeCommand = new(() => Navigate(ShellPage.Home));
        FavoritesCommand = new(() => Navigate(ShellPage.Favorites));
        SettingsCommand = new(() => Navigate(ShellPage.Settings));
        AboutCommand = new(() => Navigate(ShellPage.About));
        AddToolCommand = new(dialogs.ShowIntegrationGuide);
        DismissStatusCommand = new(() => StatusMessage = "");
        ClearFilterCommand = new(() => { _categoryKey = null; Query = ""; UpdateCategorySelection(); FilterTools(); });
        ToggleCompactCommand = new(async () => { ApplyPreferences(await _workspace.SetCompactAsync(!CompactCards)); StatusMessage = "卡片显示偏好已保存。"; }, ReportError);
        StartHomeCommand = new(() => SetStartPageAsync(StartPage.Home), ReportError);
        StartFavoritesCommand = new(() => SetStartPageAsync(StartPage.Favorites), ReportError);
        ResetPreferencesCommand = new(async () => { ApplyPreferences(await _workspace.ResetAsync()); StatusMessage = "已恢复默认偏好。"; }, ReportError);
        OpenSelectedToolCommand = new(OpenSelectedAsync, ReportError);
        Categories.Add(new("全部", null, SelectCategory));
        Categories.Add(new("网络工具", "Network", SelectCategory));
        Categories.Add(new("设备控制", "Device", SelectCategory));
        Categories.Add(new("开发工具", "Development", SelectCategory));
        UpdateCategorySelection();
    }

    public async Task InitializeAsync()
    {
        var summaries = await _catalog.ListAsync();
        foreach (var tool in summaries) Tools.Add(new(tool, SelectTool, ToggleFavoriteAsync, ReportError));
        var workspace = await _workspace.LoadAsync();
        ApplyPreferences(workspace.Preferences);
        RunningCount = (await _execution.ListAsync()).Count(s => s.Status == SessionStatus.Running);
        Navigate(workspace.Preferences.StartPage == StartPage.Favorites ? ShellPage.Favorites : ShellPage.Home);
        if (workspace.Warning is not null) StatusMessage = workspace.Warning;
        OnPropertyChanged(nameof(PlannedCount)); OnPropertyChanged(nameof(RegisteredCount));
    }

    public void SetContentWidth(double width) => CardColumns = width < 720 ? 2 : 3;

    private void Navigate(ShellPage page)
    {
        _currentPage = page;
        _query = ""; _categoryKey = null;
        if (page != ShellPage.Tool) SelectedTool = null;
        foreach (var tool in Tools) tool.IsSelected = page == ShellPage.Tool && tool == SelectedTool;
        UpdateCategorySelection();
        foreach (var property in new[] { nameof(CurrentPage), nameof(IsHome), nameof(IsFavorites), nameof(IsCatalog), nameof(IsTool), nameof(IsSettings), nameof(IsAbout), nameof(PageTitle), nameof(PageEyebrow), nameof(PageDescription), nameof(Query), nameof(CatalogHeading) }) OnPropertyChanged(property);
        FilterTools();
    }

    private void SelectTool(ToolCardViewModel tool) { SelectedTool = tool; Navigate(ShellPage.Tool); }
    private void SelectCategory(CategoryFilterViewModel category) { _categoryKey = category.Key; UpdateCategorySelection(); FilterTools(); }
    private void UpdateCategorySelection() { foreach (var category in Categories) category.IsSelected = category.Key == _categoryKey; }

    private void FilterTools()
    {
        var query = Query.Trim();
        var filtered = Tools.Where(t => (!IsFavorites || t.IsFavorite) && (_categoryKey is null || t.CategoryKey == _categoryKey) &&
            (query.Length == 0 || $"{t.Name} {t.Description} {t.Category} {string.Join(' ', t.Tags)}".Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
        VisibleTools.Clear();
        foreach (var tool in filtered) VisibleTools.Add(tool);
        foreach (var property in new[] { nameof(HasNoResults), nameof(ResultLabel), nameof(EmptyTitle), nameof(EmptyDescription) }) OnPropertyChanged(property);
    }

    private async Task ToggleFavoriteAsync(ToolCardViewModel tool)
    {
        ApplyPreferences(await _workspace.ToggleFavoriteAsync(tool.Tool.Id));
        StatusMessage = tool.IsFavorite ? $"已收藏 {tool.Name}，已保存到本地。" : $"已取消收藏 {tool.Name}。";
    }

    private async Task SetStartPageAsync(StartPage startPage)
    {
        ApplyPreferences(await _workspace.SetStartPageAsync(startPage));
        StatusMessage = "启动视图已保存，下次打开工具箱时生效。";
    }

    private void ApplyPreferences(WorkspacePreferences preferences)
    {
        _preferences = preferences;
        foreach (var tool in Tools) tool.IsFavorite = preferences.Favorites.Contains(tool.Id);
        foreach (var property in new[] { nameof(FavoriteCount), nameof(CompactCards), nameof(IsStartHome), nameof(IsStartFavorites) }) OnPropertyChanged(property);
        FilterTools();
    }

    private async Task OpenSelectedAsync()
    {
        if (SelectedTool is null) return;
        var result = await _execution.OpenAsync(SelectedTool.Tool.Id);
        StatusMessage = result.Message;
        RunningCount = (await _execution.ListAsync()).Count(s => s.Status == SessionStatus.Running);
    }

    private void ReportError(Exception exception)
    {
        _logError(exception);
        StatusMessage = exception is System.IO.IOException or UnauthorizedAccessException
            ? "无法保存偏好，请检查数据目录权限。之前的设置仍然保留，详情已记入日志。"
            : "操作未能完成，详情已记入本地日志。";
    }
}
