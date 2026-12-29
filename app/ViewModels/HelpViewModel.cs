using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

public sealed class HelpCategoryChipViewModel(string id, string title, Action<string> onSelect) : ObservableObject
{
    private bool _isSelected;
    public string Id { get; } = id;
    public string Title { get; } = title;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public RelayCommand SelectCommand { get; } = new(() => onSelect(id));
}

public sealed class HelpSolutionViewModel : ObservableObject
{
    private bool _copied;

    public HelpSolutionViewModel(int index, HelpSolution solution, LocalizationService localization)
    {
        IndexLabel = localization.Format("Help_SolutionNumber", index);
        Title = solution.Title;
        Steps = solution.Steps;
        Command = solution.Command;
        Note = solution.Note;
        HasCommand = !string.IsNullOrWhiteSpace(solution.Command);
        HasNote = !string.IsNullOrWhiteSpace(solution.Note);
        CopyCommand = new RelayCommand(CopyToClipboard);
    }

    public string IndexLabel { get; }
    public string Title { get; }
    public IReadOnlyList<string> Steps { get; }
    public string? Command { get; }
    public string? Note { get; }
    public bool HasCommand { get; }
    public bool HasNote { get; }

    public bool Copied
    {
        get => _copied;
        private set => SetProperty(ref _copied, value);
    }

    public RelayCommand CopyCommand { get; }

    private void CopyToClipboard()
    {
        if (string.IsNullOrWhiteSpace(Command)) return;
        try
        {
            Clipboard.SetText(Command);
            Copied = true;
            _ = ResetCopiedAsync();
        }
        catch
        {
            // Clipboard can be temporarily locked by another Windows process.
        }
    }

    private async Task ResetCopiedAsync()
    {
        await Task.Delay(1800);
        Copied = false;
    }
}

public sealed class HelpArticleViewModel : ObservableObject
{
    private bool _isExpanded;

    public HelpArticleViewModel(HelpArticle article, string categoryTitle, LocalizationService localization)
    {
        Id = article.Id;
        CategoryTitle = categoryTitle;
        ScopeLabel = article.Scope switch
        {
            "windows" => localization.GetString("Help_ScopeWindows"),
            "app" => localization.GetString("Help_ScopeApp"),
            _ => localization.GetString("Help_ScopeBoth")
        };
        Title = article.Title;
        Summary = article.Summary;
        Outcome = article.Outcome;
        Causes = article.Causes;
        Solutions = article.Solutions
            .Select((s, i) => new HelpSolutionViewModel(i + 1, s, localization))
            .ToList();
        SolutionCountLabel = localization.Format("Help_SolutionCount", Solutions.Count);
        ToggleExpandCommand = new RelayCommand(() => IsExpanded = !IsExpanded);
    }

    public string Id { get; }
    public string CategoryTitle { get; }
    public string ScopeLabel { get; }
    public string Title { get; }
    public string Summary { get; }
    public string Outcome { get; }
    public IReadOnlyList<string> Causes { get; }
    public IReadOnlyList<HelpSolutionViewModel> Solutions { get; }
    public string SolutionCountLabel { get; }

    public bool IsExpanded
    {
        get => _isExpanded;
        set => SetProperty(ref _isExpanded, value);
    }

    public RelayCommand ToggleExpandCommand { get; }
}

public sealed class HelpViewModel : ObservableObject, IDisposable
{
    private readonly LocalizationService _localization;
    private HelpGuideDocument _document = new([], []);
    private string _searchQuery = string.Empty;
    private string _selectedCategoryId = "all";
    private string _resultsCountText = string.Empty;

    public HelpViewModel(LocalizationService localization)
    {
        _localization = localization;
        _localization.LanguageChanged += OnLanguageChanged;

        ClearSearchCommand = new RelayCommand(() =>
        {
            SearchQuery = string.Empty;
            SelectCategory("all");
        });
        ExpandAllCommand = new RelayCommand(() =>
        {
            foreach (var item in Articles) item.IsExpanded = true;
        });
        CollapseAllCommand = new RelayCommand(() =>
        {
            foreach (var item in Articles) item.IsExpanded = false;
        });
        OpenIssuesCommand = new RelayCommand(OpenIssues, () => HasIssuesUrl);

        ReloadGuide();
    }

    public ObservableCollection<HelpCategoryChipViewModel> Categories { get; } = [];
    public ObservableCollection<HelpArticleViewModel> Articles { get; } = [];

    public string SearchQuery
    {
        get => _searchQuery;
        set
        {
            if (SetProperty(ref _searchQuery, value))
            {
                OnPropertyChanged(nameof(HasSearchQuery));
                ApplyFilter();
            }
        }
    }

    public bool HasSearchQuery => !string.IsNullOrWhiteSpace(_searchQuery);
    public bool IsEmpty => Articles.Count == 0;
    public bool HasArticles => Articles.Count > 0;
    public bool HasIssuesUrl => !string.IsNullOrWhiteSpace(ProjectLinks.IssuesUrl);

    public string ResultsCountText
    {
        get => _resultsCountText;
        private set => SetProperty(ref _resultsCountText, value);
    }

    public RelayCommand ClearSearchCommand { get; }
    public RelayCommand ExpandAllCommand { get; }
    public RelayCommand CollapseAllCommand { get; }
    public RelayCommand OpenIssuesCommand { get; }

    public void ReloadGuide()
    {
        _document = HelpGuideStore.Load(_localization.Language);

        Categories.Clear();
        Categories.Add(new HelpCategoryChipViewModel("all", _localization.GetString("Help_CategoryAll"), SelectCategory)
        {
            IsSelected = string.Equals(_selectedCategoryId, "all", StringComparison.OrdinalIgnoreCase)
        });

        foreach (var cat in _document.Categories)
        {
            Categories.Add(new HelpCategoryChipViewModel(cat.Id, cat.Title, SelectCategory)
            {
                IsSelected = string.Equals(_selectedCategoryId, cat.Id, StringComparison.OrdinalIgnoreCase)
            });
        }

        if (!Categories.Any(c => c.IsSelected) && Categories.Count > 0)
        {
            _selectedCategoryId = "all";
            Categories[0].IsSelected = true;
        }

        ApplyFilter();
    }

    private void SelectCategory(string categoryId)
    {
        _selectedCategoryId = categoryId;
        foreach (var chip in Categories)
        {
            chip.IsSelected = string.Equals(chip.Id, categoryId, StringComparison.OrdinalIgnoreCase);
        }

        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var categoryMap = _document.Categories.ToDictionary(c => c.Id, c => c.Title, StringComparer.OrdinalIgnoreCase);
        var matched = HelpGuideStore.Search(_document, _searchQuery, _selectedCategoryId);
        var autoExpand = HasSearchQuery && matched.Count <= 3;

        Articles.Clear();
        foreach (var article in matched)
        {
            var catTitle = categoryMap.TryGetValue(article.CategoryId, out var title) ? title : article.CategoryId;
            var vm = new HelpArticleViewModel(article, catTitle, _localization)
            {
                IsExpanded = autoExpand
            };
            Articles.Add(vm);
        }

        if (!HasSearchQuery && Articles.Count > 0 && string.Equals(_selectedCategoryId, "all", StringComparison.OrdinalIgnoreCase))
        {
            Articles[0].IsExpanded = true;
        }

        ResultsCountText = _localization.Format("Help_ResultCount", Articles.Count, _document.Articles.Count);
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasArticles));
    }

    private void OpenIssues()
    {
        if (string.IsNullOrWhiteSpace(ProjectLinks.IssuesUrl)) return;
        try
        {
            Process.Start(new ProcessStartInfo(ProjectLinks.IssuesUrl) { UseShellExecute = true });
        }
        catch
        {
            // Ignore shell open failure on offline/restricted environments.
        }
    }

    private void OnLanguageChanged(string _) => ReloadGuide();

    public void Dispose() => _localization.LanguageChanged -= OnLanguageChanged;
}
