using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Data;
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
    private bool _isRefreshingRunning;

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
        CopyProfileCommand = new AsyncRelayCommand<ProfileItemViewModel>(CopyProfileAsync, onError: HandleError);
        BackupProfileCommand = new AsyncRelayCommand<ProfileItemViewModel>(BackupProfileAsync, onError: HandleError);
        RestoreBackupCommand = new AsyncRelayCommand(RestoreBackupAsync, onError: HandleError);
        OpenOutputsCommand = new AsyncRelayCommand<ProfileItemViewModel>(OpenOutputsAsync, onError: HandleError);
        VmCheckpointCommand = new AsyncRelayCommand<ProfileItemViewModel>(VmCheckpointAsync, onError: HandleError);
        VmRevertCommand = new AsyncRelayCommand<ProfileItemViewModel>(VmRevertAsync, onError: HandleError);
        OpenGroupCommand = new AsyncRelayCommand<ProfileGroupHeader>(OpenGroupAsync, onError: HandleError);
        OpenSandboxCommand = new AsyncRelayCommand(OpenSandboxAsync, onError: HandleError);
        CollectionViewSource.GetDefaultView(Profiles).GroupDescriptions.Add(new PropertyGroupDescription(nameof(ProfileItemViewModel.GroupHeader)));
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
    public AsyncRelayCommand<ProfileItemViewModel> CopyProfileCommand { get; }
    public AsyncRelayCommand<ProfileItemViewModel> BackupProfileCommand { get; }
    public AsyncRelayCommand RestoreBackupCommand { get; }
    public AsyncRelayCommand<ProfileItemViewModel> OpenOutputsCommand { get; }
    public AsyncRelayCommand<ProfileItemViewModel> VmCheckpointCommand { get; }
    public AsyncRelayCommand<ProfileItemViewModel> VmRevertCommand { get; }
    public AsyncRelayCommand<ProfileGroupHeader> OpenGroupCommand { get; }
    public AsyncRelayCommand OpenSandboxCommand { get; }
    public RelayCommand DismissErrorCommand { get; }
    public RelayCommand DismissStatusCommand { get; }

    public async Task LoadAsync()
    {
        IsLoading = true;
        HasLoadError = false;
        ErrorMessage = null;

        try
        {
            _profilesTime = File.GetLastWriteTimeUtc(_services.Paths.ProfilesFile);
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
            var hasGroups = loaded.Any(p => !string.IsNullOrWhiteSpace(p.Group));
            foreach (var profile in loaded.OrderBy(p => string.IsNullOrWhiteSpace(p.Group))
                .ThenBy(p => p.Group, StringComparer.Create(_localization.CurrentCulture, true))
                .ThenByDescending(p => p.LastLaunchedAt ?? p.CreatedAt))
            {
                Profiles.Add(new ProfileItemViewModel(profile, _localization, running.Contains(profile.Id)) { GroupHeader = Header(profile.Group, hasGroups) });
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

    private ProfileGroupHeader Header(string? group, bool hasGroups) => !string.IsNullOrWhiteSpace(group)
        ? new(group.Trim(), true)
        : new(hasGroups ? _localization.GetString("Clones_NoGroup") : null, false);

    public void ShowStatus(string message) => StatusMessage = message;

    public async Task RefreshRunningStatesAsync(CancellationToken cancellationToken)
    {
        if (Profiles.Count == 0 || !Profiles.Any(p => p.ShowRunningState) || _isRefreshingRunning)
        {
            return;
        }

        _isRefreshingRunning = true;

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
            _isRefreshingRunning = false;
        }
    }

    private async Task OpenSandboxAsync()
    {
        ClearMessages();
        var result = await SandboxQuestion.OpenEmptyAsync(_services, _localization, _dialogs);
        if (result is { Success: false }) ErrorMessage = ErrorText(result);
    }

    private DateTime _profilesTime;

    /// <summary>The right-click menu adds clones in another process.</summary>
    public async Task ReloadIfChangedAsync()
    {
        if (!IsLoading && File.GetLastWriteTimeUtc(_services.Paths.ProfilesFile) != _profilesTime) await LoadAsync();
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
            bool? withApps = null;
            if (item.UsesSandbox)
            {
                if (await SandboxQuestion.AskAsync(_services, _localization, _dialogs, SandboxPurpose.Profile) is not { } answer) return;
                withApps = answer.WithApps;
            }

            var result = await Task.Run(() => _services.Launcher.Launch(item.Profile, withApps));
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

            // A desktop shortcut may have launched the profile while the dialog was open.
            await Task.Run(() => _services.Profiles.Save(updated with
            {
                LastLaunchedAt = _services.Profiles.GetAll().FirstOrDefault(p => p.Id == updated.Id)?.LastLaunchedAt ?? updated.LastLaunchedAt
            }));
            if (CanCreateShortcuts) CloneShortcut.Refresh(updated);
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
            await Task.Yield();
            StatusMessage = _localization.Format("Clones_ShortcutCreated", CloneShortcut.Create(item.Profile));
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
            if (item.IsVm && result.DeleteData)
            {
                var deleted = await Task.Run(() => _services.Vm.Delete(item.Profile));
                if (!deleted.Success)
                {
                    ErrorMessage = ErrorText(deleted);
                    return;
                }
            }

            await Task.Run(() => _services.Profiles.Remove(item.Id, result.DeleteData && !item.IsVm));
            if (CanCreateShortcuts) CloneShortcut.Remove(item.Id);
            await LoadAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
    }

    private string ErrorText(LaunchResult result) => result.Error is not null
        ? _localization.For(result.Error)
        : _localization.GetString("Clones_LaunchFailedTitle");

    private void ClearMessages()
    {
        ErrorMessage = null;
        StatusMessage = null;
    }

    private async Task OpenGroupAsync(ProfileGroupHeader? header)
    {
        if (header is not { CanOpen: true }) return;
        ClearMessages();
        var errors = new List<string>();
        var sandboxUsed = false;
        bool? withApps = null;
        foreach (var item in Profiles.Where(p => Equals(p.GroupHeader, header) && !p.IsRunning).ToList())
        {
            if (item.UsesSandbox)
            {
                if (sandboxUsed)
                {
                    errors.Add(_localization.Format("Clones_GroupSandboxSkipped", item.Name));
                    continue;
                }

                sandboxUsed = true;
                if (await SandboxQuestion.AskAsync(_services, _localization, _dialogs, SandboxPurpose.Profile) is not { } answer) continue;
                withApps = answer.WithApps;
            }

            item.IsLaunching = true;
            try
            {
                var result = await Task.Run(() => _services.Launcher.Launch(item.Profile, withApps));
                if (!result.Success) errors.Add($"{item.Name}: {ErrorText(result)}");
            }
            finally
            {
                item.IsLaunching = false;
            }
        }

        await LoadAsync();
        if (errors.Count > 0) ErrorMessage = string.Join(Environment.NewLine, errors);
    }

    private async Task CopyProfileAsync(ProfileItemViewModel? item)
    {
        if (item is null || item.IsVm) return;
        ClearMessages();
        await Task.Run(() => _services.Profiles.Save(item.Profile with
        {
            Id = Guid.NewGuid(), Name = _localization.Format("Clones_CopyName", item.Name), CreatedAt = DateTimeOffset.Now, LastLaunchedAt = null
        }));
        await LoadAsync();
    }

    private async Task BackupProfileAsync(ProfileItemViewModel? item)
    {
        if (item is null || item.IsVm) return;
        ClearMessages();
        var title = _localization.GetString("Backup_Title");
        var password = _dialogs.ShowPasswordDialog(title, _localization.GetString("Backup_Message"), _localization.GetString("Backup_Confirm"), true);
        if (password is null) return;
        var name = string.Join("_", item.Name.Split(Path.GetInvalidFileNameChars()));
        var file = _dialogs.PickFileToSave(title, _localization.GetString("Filter_Backup"), ".katvera", $"{name} {DateTime.Now:yyyy-MM-dd}.katvera");
        if (file is null) return;
        StatusMessage = _localization.GetString("Update_Working");
        try
        {
            await Task.Run(() => _services.Backup.Export(item.Profile, file, password));
            StatusMessage = _localization.Format("Clones_BackupDone", file);
        }
        catch
        {
            StatusMessage = null;
            throw;
        }
    }

    private async Task RestoreBackupAsync()
    {
        ClearMessages();
        var title = _localization.GetString("Restore_Title");
        var file = _dialogs.PickFile(title, _localization.GetString("Filter_Backup"), ".katvera");
        if (file is null) return;
        var password = _dialogs.ShowPasswordDialog(title, _localization.GetString("Restore_Message"), _localization.GetString("Restore_Confirm"), false);
        if (password is null) return;
        StatusMessage = _localization.GetString("Update_Working");
        CloneProfile profile;
        try { profile = await Task.Run(() => _services.Backup.Import(file, password)); }
        finally { StatusMessage = null; }

        var review = _localization.Format("Restore_Review", profile.Name, profile.ExecutablePath,
            profile.ExtraArguments.Count == 0 ? _localization.GetString("Common_None") : string.Join(" ", profile.ExtraArguments));
        if (!File.Exists(profile.ExecutablePath)) review += Environment.NewLine + Environment.NewLine + _localization.GetString("Restore_ExeMissing");
        if (!_dialogs.ShowConfirmDialog(title, review, _localization.GetString("Restore_Confirm")))
        {
            // Unpacked a moment ago for this review. No profile uses it.
            var folder = _services.Paths.ProfileData(profile.Id);
            await Task.Run(() => { if (Directory.Exists(folder)) Directory.Delete(folder, true); });
            return;
        }

        await Task.Run(() => _services.Profiles.Save(profile));
        await LoadAsync();
        StatusMessage = _localization.Format("Clones_RestoreDone", profile.Name);
    }

    private Task OpenOutputsAsync(ProfileItemViewModel? item)
    {
        if (item is null) return Task.CompletedTask;
        ClearMessages();
        var folder = Directory.CreateDirectory(_services.Paths.OutputFolder(item.Profile)).FullName;
        using var process = Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { folder } });
        return Task.CompletedTask;
    }

    private async Task VmCheckpointAsync(ProfileItemViewModel? item)
    {
        if (item is null) return;
        ClearMessages();
        var result = await Task.Run(() => _services.Vm.Checkpoint(item.Profile));
        if (result.Success) StatusMessage = _localization.GetString("Clones_VmCheckpointDone");
        else ErrorMessage = ErrorText(result);
    }

    private async Task VmRevertAsync(ProfileItemViewModel? item)
    {
        if (item is null) return;
        ClearMessages();
        if (!_dialogs.ShowConfirmDialog(_localization.GetString("Clones_VmRevertConfirm"), _localization.Format("Clones_VmRevertMessage", item.Name),
            _localization.GetString("Clones_VmRevertConfirm"), true)) return;
        var result = await Task.Run(() => _services.Vm.Revert(item.Profile));
        if (result.Success) StatusMessage = _localization.GetString("Clones_VmRevertDone");
        else ErrorMessage = ErrorText(result);
    }

    private void OnLanguageChanged(string _)
    {
        foreach (var item in Profiles)
        {
            item.RefreshLocalizedText();
            if (item.GroupHeader is { Title: not null, CanOpen: false }) item.GroupHeader = Header(null, true);
        }

        CollectionViewSource.GetDefaultView(Profiles).Refresh();

        OnPropertyChanged(nameof(ShortcutTooltip));
    }

    private void HandleError(Exception ex) => ErrorMessage = _localization.FormatError(ex);

    public void Dispose() => _localization.LanguageChanged -= OnLanguageChanged;
}
