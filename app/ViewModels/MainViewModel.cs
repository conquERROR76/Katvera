using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

public enum AppPage
{
    Clones,
    NewClone,
    Designer,
    Settings,
    Help,
    About
}

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private AppPage _currentPage = AppPage.Clones;
    private object? _currentViewModel;
    private bool _isConfirmingLeave;

    public MainViewModel(
        KatveraServices services,
        LocalizationService localization,
        IDialogService dialogs,
        bool isCustomDataRoot = false)
    {
        Localization = localization;

        Clones = new ClonesViewModel(
            services,
            localization,
            dialogs,
            navigateToNewClone: () => _ = NavigateAsync(AppPage.NewClone),
            isCustomDataRoot: isCustomDataRoot);

        NewClone = new NewCloneViewModel(
            services,
            localization,
            dialogs,
            onCompleted: async () => await NavigateAsync(AppPage.Clones),
            onCancelled: () => _ = NavigateAsync(AppPage.Clones));

        Designer = new DesignerViewModel(services, localization, dialogs);
        Settings = new SettingsViewModel(services, localization, dialogs, isCustomDataRoot);
        Help = new HelpViewModel(localization);
        About = new AboutViewModel(services, localization);
        localization.LanguageChanged += OnLanguageChanged;

        NavigateCommand = new RelayCommand<string>(pageName =>
        {
            if (Enum.TryParse<AppPage>(pageName, true, out var page))
            {
                _ = NavigateAsync(page);
            }
        });

        _currentViewModel = Clones;
    }

    public LocalizationService Localization { get; }
    public ClonesViewModel Clones { get; }
    public NewCloneViewModel NewClone { get; }
    public DesignerViewModel Designer { get; }
    public SettingsViewModel Settings { get; }
    public HelpViewModel Help { get; }
    public AboutViewModel About { get; }

    public AppPage CurrentPage
    {
        get => _currentPage;
        private set
        {
            if (SetProperty(ref _currentPage, value))
            {
                NotifyNavActiveProperties();
            }
        }
    }

    public object? CurrentViewModel
    {
        get => _currentViewModel;
        private set => SetProperty(ref _currentViewModel, value);
    }

    public bool IsClonesNavActive => CurrentPage is AppPage.Clones or AppPage.NewClone;
    public bool IsDesignerNavActive => CurrentPage == AppPage.Designer;
    public bool IsSettingsNavActive => CurrentPage == AppPage.Settings;
    public bool IsHelpNavActive => CurrentPage == AppPage.Help;
    public bool IsAboutNavActive => CurrentPage == AppPage.About;

    public RelayCommand<string> NavigateCommand { get; }

    public async Task NavigateAsync(AppPage page)
    {
        if (CurrentPage == AppPage.Designer && page != AppPage.Designer)
        {
            if (_isConfirmingLeave)
            {
                return;
            }

            _isConfirmingLeave = true;
            try
            {
                var canLeave = await Designer.ConfirmCanLeaveAsync();
                if (!canLeave)
                {
                    NotifyNavActiveProperties();
                    return;
                }
            }
            finally
            {
                _isConfirmingLeave = false;
            }
        }

        CurrentPage = page;
        CurrentViewModel = page switch
        {
            AppPage.Clones => Clones,
            AppPage.NewClone => NewClone,
            AppPage.Designer => Designer,
            AppPage.Settings => Settings,
            AppPage.Help => Help,
            AppPage.About => About,
            _ => Clones
        };

        switch (page)
        {
            case AppPage.Clones:
                await Clones.LoadAsync();
                break;
            case AppPage.NewClone:
                await NewClone.InitializeAsync();
                break;
            case AppPage.Designer:
                await Designer.LoadAsync();
                break;
            case AppPage.Settings:
                await Settings.LoadAsync();
                break;
        }
    }

    public bool ConfirmCanClose() =>
        CurrentPage != AppPage.Designer || Designer.ConfirmCanClose();

    private void NotifyNavActiveProperties()
    {
        OnPropertyChanged(nameof(IsClonesNavActive));
        OnPropertyChanged(nameof(IsDesignerNavActive));
        OnPropertyChanged(nameof(IsSettingsNavActive));
        OnPropertyChanged(nameof(IsHelpNavActive));
        OnPropertyChanged(nameof(IsAboutNavActive));
    }

    private void OnLanguageChanged(string _) => About.RefreshLocalizedText();

    public void Dispose()
    {
        Localization.LanguageChanged -= OnLanguageChanged;
        Clones.Dispose();
        NewClone.Dispose();
        Designer.Dispose();
        Settings.Dispose();
        Help.Dispose();
    }
}
