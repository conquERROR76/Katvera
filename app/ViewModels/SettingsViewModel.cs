using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

public sealed class LanguageOption(string code, string displayName)
{
    public string Code { get; } = code;
    public string DisplayName { get; } = displayName;
    public override string ToString() => DisplayName;
}

public sealed class DefaultTemplateOption : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly EnvironmentTemplate? _template;

    public DefaultTemplateOption(EnvironmentTemplate? template, LocalizationService localization)
    {
        _template = template;
        _localization = localization;
    }

    public string? Id => _template?.Id;
    public string DisplayName => _template is null
        ? _localization.GetString("Common_None")
        : _localization.For(_template.Name);

    public void RefreshLocalizedText() => OnPropertyChanged(nameof(DisplayName));
    public override string ToString() => DisplayName;
}

public sealed class SandboxStartOption(SandboxStart value, LocalizationService localization) : ObservableObject
{
    public SandboxStart Value { get; } = value;
    public string DisplayName => localization.GetString(Value switch
    {
        SandboxStart.Ask => "Settings_StartAsk",
        SandboxStart.WithApps => "Sandbox_WithApps",
        _ => "Sandbox_Empty"
    });

    public void RefreshLocalizedText() => OnPropertyChanged(nameof(DisplayName));
    public override string ToString() => DisplayName;
}

public sealed class ReadyAppOption(ReadyApp app, Action changed) : ObservableObject
{
    private bool _isSelected;
    public string Id => app.Id;
    public string Name => app.Name;
    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (SetProperty(ref _isSelected, value)) changed();
        }
    }
}

public sealed class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly KatveraServices _services;
    private readonly SemaphoreSlim _saveGate = new(1, 1);
    private readonly LocalizationService _localization;

    private bool _isLoading;
    private bool _suppressSave;
    private LanguageOption? _selectedLanguage;
    private DefaultTemplateOption? _selectedDefaultTemplate;
    private string? _errorMessage;
    private bool _tray, _hotkey, _checkUpdates, _fileMenu;
    private SandboxModeItem? _sandboxTemplate, _fileTemplate;
    private MemoryOption? _memory;
    private SandboxStartOption? _selectedStart;
    private string? _statusMessage;

    public SettingsViewModel(KatveraServices services, LocalizationService localization, IDialogService dialogs, bool isCustomDataRoot = false)
    {
        CanUseFileMenu = !isCustomDataRoot;
        _services = services;
        _localization = localization;

        Languages = LocalizationService.Languages.Select(l => new LanguageOption(l.Code, l.Name)).ToList();

        StartOptions = [new(SandboxStart.Ask, localization), new(SandboxStart.WithApps, localization), new(SandboxStart.Empty, localization)];
        SharedFolders = new SharedFolderList(dialogs, localization, () => { if (!_suppressSave) _ = SaveSettingsAsync(); });
        ReadyApps = services.Sandbox.ReadyApps.Select(app => new ReadyAppOption(app, OnReadyAppsChanged)).ToList();
        OpenDataFolderCommand = new RelayCommand(OpenDataFolder);
        DismissErrorCommand = new RelayCommand(() => ErrorMessage = null);

        _localization.LanguageChanged += OnLanguageChanged;
    }

    public IReadOnlyList<LanguageOption> Languages { get; }
    public ObservableCollection<DefaultTemplateOption> TemplateOptions { get; } = [];
    public string DataFolderPath => _services.Paths.Root;

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    public LanguageOption? SelectedLanguage
    {
        get => _selectedLanguage;
        set
        {
            if (SetProperty(ref _selectedLanguage, value) && !_suppressSave && value is not null)
            {
                _localization.SetLanguage(value.Code);
                _ = SaveSettingsAsync();
            }
        }
    }

    public DefaultTemplateOption? SelectedDefaultTemplate
    {
        get => _selectedDefaultTemplate;
        set
        {
            if (SetProperty(ref _selectedDefaultTemplate, value) && !_suppressSave)
            {
                _ = SaveSettingsAsync();
            }
        }
    }

    /// <summary>Raised after settings.json was written.</summary>
    public event Action<AppSettings>? Saved;

    public bool Tray { get => _tray; set => Toggle(ref _tray, value); }
    public bool Hotkey { get => _hotkey; set => Toggle(ref _hotkey, value); }
    public bool CheckUpdates { get => _checkUpdates; set => Toggle(ref _checkUpdates, value); }

    /// <summary>Stored in the registry, so what the user sees is what Explorer uses.</summary>
    public bool FileMenu
    {
        get => _fileMenu;
        set
        {
            if (!SetProperty(ref _fileMenu, value) || _suppressSave) return;
            try
            {
                FileContextMenu.Set(value, _localization);
                ErrorMessage = null;
                StatusMessage = _localization.GetString("Settings_Saved");
            }
            catch (Exception ex)
            {
                ErrorMessage = _localization.FormatError(ex);
            }
        }
    }

    public IReadOnlyList<SandboxStartOption> StartOptions { get; }

    public SandboxStartOption? SelectedStart
    {
        get => _selectedStart;
        set
        {
            if (SetProperty(ref _selectedStart, value) && !_suppressSave && value is not null) _ = SaveSettingsAsync();
        }
    }

    public SharedFolderList SharedFolders { get; }
    public ObservableCollection<SandboxModeItem> ModeOptions { get; } = [];
    public ObservableCollection<MemoryOption> MemoryOptions { get; } = [];

    public SandboxModeItem? SandboxTemplate { get => _sandboxTemplate; set => Choose(ref _sandboxTemplate, value); }
    public SandboxModeItem? FileTemplate { get => _fileTemplate; set => Choose(ref _fileTemplate, value); }
    public MemoryOption? Memory { get => _memory; set => Choose(ref _memory, value); }

    private void Choose<T>(ref T? field, T? value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null) where T : class
    {
        if (SetProperty(ref field, value, name) && !_suppressSave && value is not null) _ = SaveSettingsAsync();
    }

    public bool CanUseFileMenu { get; }
    public IReadOnlyList<ReadyAppOption> ReadyApps { get; }

    private async void OnReadyAppsChanged()
    {
        if (_suppressSave) return;
        await SaveSettingsAsync();
        if (ErrorMessage is not null || !ReadyApps.Any(a => a.IsSelected)) return;

        // Downloaded now, so the first sandbox does not have to wait.
        StatusMessage = _localization.GetString("Settings_ReadyDownloading");
        var complete = await Task.Run(() => _services.Sandbox.PrepareReadyApps());
        StatusMessage = _localization.GetString(complete ? "Settings_ReadyDone" : "Settings_ReadyMissing");
    }

    private void Toggle(ref bool field, bool value, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (SetProperty(ref field, value, name) && !_suppressSave) _ = SaveSettingsAsync();
    }

    public void ShowError(string message) => ErrorMessage = message;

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

    public RelayCommand OpenDataFolderCommand { get; }
    public RelayCommand DismissErrorCommand { get; }

    public async Task LoadAsync()
    {
        IsLoading = true;
        ErrorMessage = null;
        StatusMessage = null;
        _suppressSave = true;

        try
        {
            var (settings, templates) = await Task.Run(() =>
            {
                var s = _services.Settings.Load();
                var t = _services.Templates.GetAll();
                return (s, t);
            });
            Tray = settings.Tray;
            Hotkey = settings.Hotkey;
            CheckUpdates = settings.CheckUpdates;
            FileMenu = FileContextMenu.IsEnabled;
            ModeOptions.Clear();
            foreach (var template in templates.Where(t => t.Method == IsolationMethod.WindowsSandbox).OrderBy(t => SandboxModes.All.Contains(t.Id) ? 0 : 1))
                ModeOptions.Add(new SandboxModeItem(template, _localization, () => { }));
            SandboxTemplate = ModeOptions.FirstOrDefault(m => m.Id == settings.SandboxTemplateId) ?? ModeOptions.First(m => m.Id == SandboxModes.Normal);
            FileTemplate = ModeOptions.FirstOrDefault(m => m.Id == settings.FileTemplateId) ?? ModeOptions.First(m => m.Id == SandboxModes.Isolated);
            MemoryOptions.Clear();
            foreach (var option in MemoryOption.For(settings.MemoryInMB)) MemoryOptions.Add(option);
            Memory = MemoryOptions.First(m => m.Megabytes == settings.MemoryInMB);
            SharedFolders.Load(settings.SharedFolders);
            SelectedStart = StartOptions.First(o => o.Value == settings.SandboxStart);
            foreach (var app in ReadyApps) app.IsSelected = settings.ReadyApps?.Contains(app.Id) == true;

            TemplateOptions.Clear();
            TemplateOptions.Add(new DefaultTemplateOption(null, _localization));
            foreach (var template in templates)
            {
                TemplateOptions.Add(new DefaultTemplateOption(template, _localization));
            }

            var activeLanguage = _localization.Language;
            SelectedLanguage = Languages.FirstOrDefault(l => string.Equals(l.Code, activeLanguage, StringComparison.OrdinalIgnoreCase))
                ?? Languages.FirstOrDefault(l => string.Equals(l.Code, settings.Language, StringComparison.OrdinalIgnoreCase))
                ?? Languages[0];

            SelectedDefaultTemplate = TemplateOptions.FirstOrDefault(o => string.Equals(o.Id, settings.DefaultTemplateId, StringComparison.Ordinal))
                ?? TemplateOptions[0];
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
        finally
        {
            _suppressSave = false;
            IsLoading = false;
        }
    }

    private async Task SaveSettingsAsync()
    {
        ErrorMessage = null;
        StatusMessage = null;

        try
        {
            var language = SelectedLanguage?.Code ?? _localization.Language;
            var templateId = SelectedDefaultTemplate?.Id;
            var (tray, hotkey, checkUpdates) = (Tray, Hotkey, CheckUpdates);
            var start = SelectedStart?.Value ?? SandboxStart.Ask;
            var (sandboxTemplate, fileTemplate, memory) = (SandboxTemplate?.Id ?? SandboxModes.Normal, FileTemplate?.Id ?? SandboxModes.Isolated, Memory?.Megabytes ?? 4096);
            var folders = SharedFolders.ToModel();
            var readyApps = ReadyApps.Where(a => a.IsSelected).Select(a => a.Id).ToArray();
            AppSettings settings;

            // Quick changes must reach the disk in the order they were made.
            await _saveGate.WaitAsync();
            try
            {
                settings = await Task.Run(() =>
                {
                    // Keeps fields that this page does not show.
                    AppSettings current;
                    try { current = _services.Settings.Load(); }
                    catch { current = new AppSettings(); }
                    current = current with { Language = language, DefaultTemplateId = templateId, Tray = tray, Hotkey = hotkey, CheckUpdates = checkUpdates, ReadyApps = readyApps, SandboxStart = start,
                        SandboxTemplateId = sandboxTemplate, FileTemplateId = fileTemplate, MemoryInMB = memory, SharedFolders = folders };
                    _services.Settings.Save(current);
                    return current;
                });
            }
            finally
            {
                _saveGate.Release();
            }

            Saved?.Invoke(settings);
            StatusMessage = _localization.GetString("Settings_Saved");
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
    }

    private void OpenDataFolder()
    {
        ErrorMessage = null;
        try
        {
            var path = _services.Paths.Root;
            Directory.CreateDirectory(path);
            Process.Start(new ProcessStartInfo("explorer.exe", path) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
    }

    private void OnLanguageChanged(string _)
    {
        foreach (var option in TemplateOptions)
        {
            option.RefreshLocalizedText();
        }

        foreach (var option in StartOptions) option.RefreshLocalizedText();
        foreach (var option in ModeOptions) option.RefreshLocalizedText();
        if (CanUseFileMenu && FileContextMenu.IsEnabled) FileContextMenu.Set(true, _localization);
    }

    public void Dispose() => _localization.LanguageChanged -= OnLanguageChanged;
}
