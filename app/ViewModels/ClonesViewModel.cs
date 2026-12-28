using System.Collections.ObjectModel;
using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

public sealed class ClonesViewModel : ObservableObject, IDisposable
{
    private readonly KatveraServices _services;
    private readonly LocalizationService _localization;
    private readonly IDialogService _dialogs;
    private readonly Action _navigateToNewClone;
    private readonly bool _isCustomDataRoot;
    private readonly SemaphoreSlim _runningRefreshGate = new(1, 1);

    private bool _isLoading;
    private bool _hasLoadError;
    private string? _errorMessage;
    private string? _statusMessage;

    public ClonesViewModel(
        KatveraServices services,
        LocalizationService localization,
        IDialogService dialogs,
        Action navigateToNewClone,
        bool isCustomDataRoot)
    {
        _services = services;
        _localization = localization;
        _dialogs = dialogs;
        _navigateToNewClone = navigateToNewClone;
        _isCustomDataRoot = isCustomDataRoot;

        LoadCommand = new AsyncRelayCommand(LoadAsync, onError: HandleError);
        NewCloneCommand = new RelayCommand(_navigateToNewClone);
        OpenProfileCommand = new AsyncRelayCommand<ProfileItemViewModel>(OpenProfileAsync, p => p is not null && !p.IsLaunching, HandleError);
        EditProfileCommand = new AsyncRelayCommand<ProfileItemViewModel>(EditProfileAsync, p => p is not null, HandleError);
        CreateShortcutCommand = new AsyncRelayCommand<ProfileItemViewModel>(CreateShortcutAsync, p => p is not null && CanCreateShortcuts, HandleError);
        RemoveProfileCommand = new AsyncRelayCommand<ProfileItemViewModel>(RemoveProfileAsync, p => p is not null, HandleError);
        DismissErrorCommand = new RelayCommand(() => ErrorMessage = null);
        DismissStatusCommand = new RelayCommand(() => StatusMessage = null);

        _localization.LanguageChanged += OnLanguageChanged;
    }

    public ObservableCollection<ProfileItemViewModel> Profiles { get; } = [];

    public bool CanCreateShortcuts => !_isCustomDataRoot;

    public string ShortcutTooltip => CanCreateShortcuts
        ? _localization.GetString("Clones_ActionShortcut")
        : _localization.GetString("Clones_ShortcutDisabledDataRoot");

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (SetProperty(ref _isLoading, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
                OnPropertyChanged(nameof(ShowList));
            }
        }
    }

    public bool HasLoadError
    {
        get => _hasLoadError;
        private set
        {
            if (SetProperty(ref _hasLoadError, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
                OnPropertyChanged(nameof(ShowList));
            }
        }
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public string? StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public bool IsEmpty => !IsLoading && !HasLoadError && Profiles.Count == 0;
    public bool ShowList => !IsLoading && !HasLoadError && Profiles.Count > 0;

    public AsyncRelayCommand LoadCommand { get; }
    public RelayCommand NewCloneCommand { get; }
    public AsyncRelayCommand<ProfileItemViewModel> OpenProfileCommand { get; }
    public AsyncRelayCommand<ProfileItemViewModel> EditProfileCommand { get; }
    public AsyncRelayCommand<ProfileItemViewModel> CreateShortcutCommand { get; }
    public AsyncRelayCommand<ProfileItemViewModel> RemoveProfileCommand { get; }
    public RelayCommand DismissErrorCommand { get; }
    public RelayCommand DismissStatusCommand { get; }

    public async Task LoadAsync()
    {
        IsLoading = true;
        HasLoadError = false;
        ErrorMessage = null;

        try
        {
            var loaded = await Task.Run(() => _services.Profiles.GetAll());
            IReadOnlySet<Guid> running;
            try
            {
                running = await _services.Launcher.GetRunningAsync();
            }
            catch
            {
                running = new HashSet<Guid>();
            }

            Profiles.Clear();
            foreach (var profile in loaded.OrderByDescending(p => p.LastLaunchedAt ?? p.CreatedAt))
            {
                var isRunning = profile.Method == IsolationMethod.LightProfile && running.Contains(profile.Id);
                Profiles.Add(new ProfileItemViewModel(profile, _localization, isRunning));
            }
        }
        catch (Exception ex)
        {
            HasLoadError = true;
            ErrorMessage = _localization.FormatError(ex);
        }
        finally
        {
            IsLoading = false;
            OnPropertyChanged(nameof(IsEmpty));
            OnPropertyChanged(nameof(ShowList));
        }
    }

    public async Task RefreshRunningStatesAsync(CancellationToken cancellationToken)
    {
        if (Profiles.Count == 0 || !Profiles.Any(p => p.ShowRunningState) || !_runningRefreshGate.Wait(0))
        {
            return;
        }

        try
        {
            var running = await _services.Launcher.GetRunningAsync(cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            foreach (var item in Profiles)
            {
                if (item.ShowRunningState)
                {
                    item.IsRunning = running.Contains(item.Id);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Ignored on shutdown or hide.
        }
        catch
        {
            // Background polling failures should not disrupt the user.
        }
        finally
        {
            _runningRefreshGate.Release();
        }
    }

    private async Task OpenProfileAsync(ProfileItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        ErrorMessage = null;
        StatusMessage = null;
        item.IsLaunching = true;
        OpenProfileCommand.RaiseCanExecuteChanged();

        try
        {
            var result = await Task.Run(() => _services.Launcher.Launch(item.Profile));
            if (!result.Success)
            {
                ErrorMessage = result.Error is not null
                    ? _localization.For(result.Error)
                    : _localization.GetString("Clones_LaunchFailedTitle");
                return;
            }

            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
        finally
        {
            item.IsLaunching = false;
            OpenProfileCommand.RaiseCanExecuteChanged();
        }
    }

    private async Task EditProfileAsync(ProfileItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        ErrorMessage = null;
        StatusMessage = null;

        try
        {
            var (recommendation, templates, settings) = await Task.Run(() =>
            {
                var rec = _services.Advisor.Recommend(item.ExecutablePath);
                var tmpls = _services.Templates.GetAll();
                var appSettings = _services.Settings.Load();
                return (rec, tmpls, appSettings);
            });

            var updated = _dialogs.ShowEditProfileDialog(item.Profile, recommendation, templates, settings.DefaultTemplateId);
            if (updated is null)
            {
                return;
            }

            await Task.Run(() => _services.Profiles.Save(updated));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
    }

    private async Task CreateShortcutAsync(ProfileItemViewModel? item)
    {
        if (item is null || !CanCreateShortcuts)
        {
            return;
        }

        ErrorMessage = null;
        StatusMessage = null;

        try
        {
            var exePath = Environment.ProcessPath ?? string.Empty;
            var shortcutPath = await Task.Run(() => _services.Launcher.CreateShortcut(item.Profile, exePath));
            StatusMessage = _localization.Format("Clones_ShortcutCreated", shortcutPath);
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
    }

    private async Task RemoveProfileAsync(ProfileItemViewModel? item)
    {
        if (item is null)
        {
            return;
        }

        ErrorMessage = null;
        StatusMessage = null;

        var dataPath = _services.Paths.ProfileData(item.Id);
        var result = _dialogs.ShowRemoveProfileDialog(item.Profile, dataPath);
        if (!result.Confirmed)
        {
            return;
        }

        try
        {
            await Task.Run(() => _services.Profiles.Remove(item.Id, result.DeleteData));
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
    }

    private void OnLanguageChanged(string _)
    {
        foreach (var item in Profiles)
        {
            item.RefreshLocalizedText();
        }

        OnPropertyChanged(nameof(ShortcutTooltip));
    }

    private void HandleError(Exception ex) => ErrorMessage = _localization.FormatError(ex);

    public void Dispose()
    {
        _localization.LanguageChanged -= OnLanguageChanged;
        _runningRefreshGate.Dispose();
    }
}
