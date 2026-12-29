using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

public sealed class IssueDisplayItem : ObservableObject
{
    private readonly LocalizationService _localization;

    public IssueDisplayItem(TemplateIssue issue, LocalizationService localization)
    {
        Issue = issue;
        _localization = localization;
    }

    public TemplateIssue Issue { get; }
    public IssueSeverity Severity => Issue.Severity;
    public string Setting => Issue.Setting;
    public string SeverityLabel => _localization.SeverityName(Issue.Severity);
    public string MessageText => _localization.For(Issue.Message);
    public bool IsError => Issue.Severity == IssueSeverity.Error;
    public bool IsWarning => Issue.Severity == IssueSeverity.Warning;
    public bool IsInfo => Issue.Severity == IssueSeverity.Info;

    public void RefreshLocalizedText()
    {
        OnPropertyChanged(nameof(SeverityLabel));
        OnPropertyChanged(nameof(MessageText));
    }
}

public sealed class TemplateListItem : ObservableObject
{
    private readonly LocalizationService _localization;
    private bool _isDefault;

    public TemplateListItem(EnvironmentTemplate template, bool isBuiltIn, bool isDefault, LocalizationService localization)
    {
        Template = template;
        IsBuiltIn = isBuiltIn;
        _isDefault = isDefault;
        _localization = localization;
    }

    public EnvironmentTemplate Template { get; }
    public string Id => Template.Id;
    public string Version => Template.Version;
    public bool IsBuiltIn { get; }

    public bool IsDefault
    {
        get => _isDefault;
        set => SetProperty(ref _isDefault, value);
    }

    public string DisplayName => _localization.For(Template.Name);

    public void RefreshLocalizedText() => OnPropertyChanged(nameof(DisplayName));
}

public sealed class EditableTemplateApp : ObservableObject
{
    private readonly Action _onChanged;
    private string _name;
    private string _installerPath;
    private string _argumentsText;

    public EditableTemplateApp(string name, string installerPath, IReadOnlyList<string> arguments, Action onChanged)
    {
        _name = name;
        _installerPath = installerPath;
        _argumentsText = string.Join(Environment.NewLine, arguments);
        _onChanged = onChanged;
    }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                _onChanged();
            }
        }
    }

    public string InstallerPath
    {
        get => _installerPath;
        set
        {
            if (SetProperty(ref _installerPath, value))
            {
                _onChanged();
            }
        }
    }

    public string ArgumentsText
    {
        get => _argumentsText;
        set
        {
            if (SetProperty(ref _argumentsText, value))
            {
                _onChanged();
            }
        }
    }

    public TemplateApp ToModel()
    {
        var args = string.IsNullOrEmpty(ArgumentsText)
            ? Array.Empty<string>()
            : ArgumentsText
                .Split(["\r\n", "\n", "\r"], StringSplitOptions.None)
                .Where(line => !string.IsNullOrWhiteSpace(line))
                .ToArray();
        return new TemplateApp(Name.Trim(), InstallerPath.Trim(), args);
    }
}

public sealed class EditableSharedFolder : ObservableObject
{
    private readonly Action _onChanged;
    private string _hostPath;
    private bool _readOnly;

    public EditableSharedFolder(string hostPath, bool readOnly, Action onChanged)
    {
        _hostPath = hostPath;
        _readOnly = readOnly;
        _onChanged = onChanged;
    }

    public string HostPath
    {
        get => _hostPath;
        set
        {
            if (SetProperty(ref _hostPath, value))
            {
                _onChanged();
            }
        }
    }

    public bool ReadOnly
    {
        get => _readOnly;
        set
        {
            if (SetProperty(ref _readOnly, value))
            {
                _onChanged();
            }
        }
    }

    public SharedFolder ToModel() => new(HostPath.Trim(), ReadOnly);
}

public sealed class EnumChoice<T>(T value, Func<T, string> labelProvider) : ObservableObject where T : struct, Enum
{
    public T Value { get; } = value;
    public string Label => labelProvider(Value);
    public void RefreshLabel() => OnPropertyChanged(nameof(Label));
    public override string ToString() => Label;
}

public sealed class DesignerViewModel : ObservableObject, IDisposable
{
    private static readonly string[] KnownDependencies =
    [
        "dotnet-desktop-8",
        "dotnet-desktop-10",
        "webview2",
        "vcredist-x64"
    ];

    private readonly KatveraServices _services;
    private readonly LocalizationService _localization;
    private readonly IDialogService _dialogs;

    private CancellationTokenSource? _validationCts;
    private bool _suppressDraftEvents;
    private bool _suppressSelectionGuard;
    private bool _isLoading;
    private bool _isTestingSandbox;
    private string? _errorMessage;
    private string? _statusMessage;
    private SandboxAvailability? _sandboxAvailability;
    private string? _defaultTemplateId;
    private TemplateListItem? _selectedTemplateItem;
    private bool _hasBlockingErrors;
    private string? _memoryInputError;
    private string? _cpuInputError;
    private string _savedBaselineJson = string.Empty;
    private bool _isDirty;

    // Draft fields
    private string _draftId = string.Empty;
    private string _nameTr = string.Empty;
    private string _nameEn = string.Empty;
    private string _descTr = string.Empty;
    private string _descEn = string.Empty;
    private string _version = "1.0.0";
    private EnumChoice<IsolationMethod>? _selectedMethodChoice;
    private EnumChoice<AppTheme>? _selectedThemeChoice;
    private string _languageTag = string.Empty;
    private string _memoryInMBText = string.Empty;
    private string _cpuCountText = string.Empty;
    private bool _networking;
    private bool _clipboard;
    private bool _camera;
    private bool _microphone;
    private bool _virtualGpu;
    private bool _persistent;
    private bool _depDotNet8;
    private bool _depDotNet10;
    private bool _depWebView2;
    private bool _depVcRedist;
    private string _newCustomDependency = string.Empty;
    private string _newFeatureText = string.Empty;

    public DesignerViewModel(KatveraServices services, LocalizationService localization, IDialogService dialogs)
    {
        _services = services;
        _localization = localization;
        _dialogs = dialogs;

        MethodChoices =
        [
            new EnumChoice<IsolationMethod>(IsolationMethod.WindowsSandbox, m => _localization.MethodName(m)),
            new EnumChoice<IsolationMethod>(IsolationMethod.LightProfile, m => _localization.MethodName(m)),
            new EnumChoice<IsolationMethod>(IsolationMethod.IsolatedClone, m => _localization.MethodName(m))
        ];

        ThemeChoices =
        [
            new EnumChoice<AppTheme>(AppTheme.System, t => _localization.ThemeName(t)),
            new EnumChoice<AppTheme>(AppTheme.Dark, t => _localization.ThemeName(t)),
            new EnumChoice<AppTheme>(AppTheme.Light, t => _localization.ThemeName(t))
        ];

        NewTemplateCommand = new AsyncRelayCommand(CreateNewTemplateAsync, onError: HandleError);
        DuplicateTemplateCommand = new AsyncRelayCommand(DuplicateSelectedAsync, () => SelectedTemplateItem is not null, HandleError);
        SaveTemplateCommand = new AsyncRelayCommand(SaveSelectedAsync, () => CanSave, HandleError);
        SetAsDefaultCommand = new AsyncRelayCommand(SetAsDefaultAsync, () => HasSelection && !IsSelectedDefault, HandleError);
        DeleteTemplateCommand = new AsyncRelayCommand(DeleteSelectedAsync, () => IsEditable && HasSelection, HandleError);
        ImportTemplateCommand = new AsyncRelayCommand(ImportTemplateAsync, onError: HandleError);
        ExportTemplateCommand = new AsyncRelayCommand(ExportSelectedAsync, () => HasSelection, HandleError);
        TestInSandboxCommand = new AsyncRelayCommand(TestInSandboxAsync, () => CanTestInSandbox, HandleError);

        AddCustomDependencyCommand = new RelayCommand(AddCustomDependency, () => IsEditable && !string.IsNullOrWhiteSpace(NewCustomDependency));
        RemoveCustomDependencyCommand = new RelayCommand<string>(RemoveCustomDependency, _ => IsEditable);
        AddFeatureCommand = new RelayCommand(AddFeature, () => IsEditable && !string.IsNullOrWhiteSpace(NewFeatureText));
        RemoveFeatureCommand = new RelayCommand<string>(RemoveFeature, _ => IsEditable);
        AddAppCommand = new RelayCommand(AddApp, () => IsEditable);
        RemoveAppCommand = new RelayCommand<EditableTemplateApp>(RemoveApp, _ => IsEditable);
        BrowseAppInstallerCommand = new RelayCommand<EditableTemplateApp>(BrowseAppInstaller, _ => IsEditable);
        AddFolderCommand = new RelayCommand(AddFolder, () => IsEditable);
        RemoveFolderCommand = new RelayCommand<EditableSharedFolder>(RemoveFolder, _ => IsEditable);
        BrowseFolderCommand = new RelayCommand<EditableSharedFolder>(BrowseFolder, _ => IsEditable);
        DismissErrorCommand = new RelayCommand(() => ErrorMessage = null);
        DismissStatusCommand = new RelayCommand(() => StatusMessage = null);

        _localization.LanguageChanged += OnLanguageChanged;
    }

    public ObservableCollection<TemplateListItem> Templates { get; } = [];
    public IReadOnlyList<EnumChoice<IsolationMethod>> MethodChoices { get; }
    public IReadOnlyList<EnumChoice<AppTheme>> ThemeChoices { get; }

    public ObservableCollection<string> CustomDependencies { get; } = [];
    public ObservableCollection<string> WindowsFeatures { get; } = [];
    public ObservableCollection<EditableTemplateApp> Apps { get; } = [];
    public ObservableCollection<EditableSharedFolder> SharedFolders { get; } = [];

    // Live per-setting issue buckets
    public ObservableCollection<IssueDisplayItem> GeneralIssues { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesMethod { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesMemoryInMB { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesCpuCount { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesTheme { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesLanguage { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesNetworking { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesClipboard { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesCamera { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesMicrophone { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesVirtualGpu { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesPersistent { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesDependencies { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesWindowsFeatures { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesApps { get; } = [];
    public ObservableCollection<IssueDisplayItem> IssuesSharedFolders { get; } = [];

    public bool IsLoading
    {
        get => _isLoading;
        private set => SetProperty(ref _isLoading, value);
    }

    public bool IsTestingSandbox
    {
        get => _isTestingSandbox;
        private set
        {
            if (SetProperty(ref _isTestingSandbox, value))
            {
                NotifyTestButtonState();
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

    public bool ShowSandboxBanner => _sandboxAvailability is not null && _sandboxAvailability.State != SandboxState.Ready;
    public string SandboxBannerText => _sandboxAvailability is not null ? _localization.For(_sandboxAvailability.Message) : string.Empty;

    public bool IsDirty
    {
        get => _isDirty;
        private set => SetProperty(ref _isDirty, value);
    }

    public string? MemoryInputError
    {
        get => _memoryInputError;
        private set
        {
            if (SetProperty(ref _memoryInputError, value))
            {
                OnPropertyChanged(nameof(HasInputValidationErrors));
                OnPropertyChanged(nameof(CanSave));
                SaveTemplateCommand.RaiseCanExecuteChanged();
                NotifyTestButtonState();
            }
        }
    }

    public string? CpuInputError
    {
        get => _cpuInputError;
        private set
        {
            if (SetProperty(ref _cpuInputError, value))
            {
                OnPropertyChanged(nameof(HasInputValidationErrors));
                OnPropertyChanged(nameof(CanSave));
                SaveTemplateCommand.RaiseCanExecuteChanged();
                NotifyTestButtonState();
            }
        }
    }

    public bool HasInputValidationErrors =>
        !string.IsNullOrEmpty(MemoryInputError) || !string.IsNullOrEmpty(CpuInputError);

    public bool CanSave => IsEditable && HasSelection && !HasInputValidationErrors;

    public TemplateListItem? SelectedTemplateItem
    {
        get => _selectedTemplateItem;
        set
        {
            if (ReferenceEquals(_selectedTemplateItem, value))
            {
                return;
            }

            if (!_suppressSelectionGuard && IsEditable && IsDirty)
            {
                var current = _selectedTemplateItem;
                var choice = _dialogs.ShowUnsavedChangesDialog(GetCurrentDisplayName(), !HasInputValidationErrors);
                if (choice == UnsavedChangesChoice.Cancel)
                {
                    // Revert ListBox visual selection back to current item cleanly.
                    Application.Current?.Dispatcher.BeginInvoke(() =>
                    {
                        OnPropertyChanged(nameof(SelectedTemplateItem));
                    }, DispatcherPriority.Send);
                    return;
                }

                if (choice == UnsavedChangesChoice.Save)
                {
                    if (!TrySaveCurrentSynchronously())
                    {
                        Application.Current?.Dispatcher.BeginInvoke(() =>
                        {
                            OnPropertyChanged(nameof(SelectedTemplateItem));
                        }, DispatcherPriority.Send);
                        return;
                    }

                    // Reload templates list while switching to target id.
                    var targetId = value?.Id;
                    _ = LoadAsync(targetId);
                    return;
                }

                // DontSave: discard edits and proceed to switch.
                IsDirty = false;
            }

            if (SetProperty(ref _selectedTemplateItem, value))
            {
                LoadDraftFromSelection();
                OnPropertyChanged(nameof(HasSelection));
                OnPropertyChanged(nameof(IsSelectedBuiltIn));
                OnPropertyChanged(nameof(IsEditable));
                OnPropertyChanged(nameof(IsSelectedDefault));
                OnPropertyChanged(nameof(CanSave));
                NotifyTestButtonState();
                RaiseEditorCommandStates();
            }
        }
    }

    public bool HasSelection => SelectedTemplateItem is not null;
    public bool IsSelectedBuiltIn => SelectedTemplateItem?.IsBuiltIn == true;
    public bool IsEditable => SelectedTemplateItem is not null && !SelectedTemplateItem.IsBuiltIn;
    public bool IsSelectedDefault => SelectedTemplateItem is not null &&
        string.Equals(SelectedTemplateItem.Id, _defaultTemplateId, StringComparison.Ordinal);

    public bool HasBlockingErrors
    {
        get => _hasBlockingErrors;
        private set
        {
            if (SetProperty(ref _hasBlockingErrors, value))
            {
                NotifyTestButtonState();
            }
        }
    }

    public bool CanTestInSandbox =>
        HasSelection &&
        !IsTestingSandbox &&
        _sandboxAvailability?.State == SandboxState.Ready &&
        !HasBlockingErrors &&
        !HasInputValidationErrors;

    // Shown in ToolTip (including while disabled via ToolTipService.ShowOnDisabled)
    public string? TestButtonTooltip
    {
        get
        {
            if (!HasSelection || IsTestingSandbox)
            {
                return null;
            }

            if (_sandboxAvailability is not null && _sandboxAvailability.State != SandboxState.Ready)
            {
                return _localization.For(_sandboxAvailability.Message);
            }

            if (HasBlockingErrors || HasInputValidationErrors)
            {
                return _localization.GetString("Designer_TestDisabledIssues");
            }

            return null;
        }
    }

    // Shown inline below toolbar ONLY for blocking validation errors (not duplicating the top sandbox banner)
    public string? TestBlockingErrorText =>
        HasSelection && !IsTestingSandbox && (HasBlockingErrors || HasInputValidationErrors)
            ? _localization.GetString("Designer_TestDisabledIssues")
            : null;

    public string TestButtonText => IsTestingSandbox
        ? _localization.GetString("Designer_TestingSandbox")
        : _localization.GetString("Designer_TestInSandbox");

    public string NameTr
    {
        get => _nameTr;
        set => SetDraftProperty(ref _nameTr, value);
    }

    public string NameEn
    {
        get => _nameEn;
        set => SetDraftProperty(ref _nameEn, value);
    }

    public string DescTr
    {
        get => _descTr;
        set => SetDraftProperty(ref _descTr, value);
    }

    public string DescEn
    {
        get => _descEn;
        set => SetDraftProperty(ref _descEn, value);
    }

    public string Version
    {
        get => _version;
        set => SetDraftProperty(ref _version, value);
    }

    public EnumChoice<IsolationMethod>? SelectedMethodChoice
    {
        get => _selectedMethodChoice;
        set => SetDraftProperty(ref _selectedMethodChoice, value);
    }

    public EnumChoice<AppTheme>? SelectedThemeChoice
    {
        get => _selectedThemeChoice;
        set => SetDraftProperty(ref _selectedThemeChoice, value);
    }

    public string LanguageTag
    {
        get => _languageTag;
        set => SetDraftProperty(ref _languageTag, value);
    }

    public string MemoryInMBText
    {
        get => _memoryInMBText;
        set
        {
            if (SetProperty(ref _memoryInMBText, value) && !_suppressDraftEvents)
            {
                ValidateNumericInputs();
                OnDraftChanged();
            }
        }
    }

    public string CpuCountText
    {
        get => _cpuCountText;
        set
        {
            if (SetProperty(ref _cpuCountText, value) && !_suppressDraftEvents)
            {
                ValidateNumericInputs();
                OnDraftChanged();
            }
        }
    }

    public bool Networking
    {
        get => _networking;
        set => SetDraftProperty(ref _networking, value);
    }

    public bool Clipboard
    {
        get => _clipboard;
        set => SetDraftProperty(ref _clipboard, value);
    }

    public bool Camera
    {
        get => _camera;
        set => SetDraftProperty(ref _camera, value);
    }

    public bool Microphone
    {
        get => _microphone;
        set => SetDraftProperty(ref _microphone, value);
    }

    public bool VirtualGpu
    {
        get => _virtualGpu;
        set => SetDraftProperty(ref _virtualGpu, value);
    }

    public bool Persistent
    {
        get => _persistent;
        set => SetDraftProperty(ref _persistent, value);
    }

    public bool DepDotNet8
    {
        get => _depDotNet8;
        set => SetDraftProperty(ref _depDotNet8, value);
    }

    public bool DepDotNet10
    {
        get => _depDotNet10;
        set => SetDraftProperty(ref _depDotNet10, value);
    }

    public bool DepWebView2
    {
        get => _depWebView2;
        set => SetDraftProperty(ref _depWebView2, value);
    }

    public bool DepVcRedist
    {
        get => _depVcRedist;
        set => SetDraftProperty(ref _depVcRedist, value);
    }

    public string NewCustomDependency
    {
        get => _newCustomDependency;
        set
        {
            if (SetProperty(ref _newCustomDependency, value))
            {
                AddCustomDependencyCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string NewFeatureText
    {
        get => _newFeatureText;
        set
        {
            if (SetProperty(ref _newFeatureText, value))
            {
                AddFeatureCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public AsyncRelayCommand NewTemplateCommand { get; }
    public AsyncRelayCommand DuplicateTemplateCommand { get; }
    public AsyncRelayCommand SaveTemplateCommand { get; }
    public AsyncRelayCommand SetAsDefaultCommand { get; }
    public AsyncRelayCommand DeleteTemplateCommand { get; }
    public AsyncRelayCommand ImportTemplateCommand { get; }
    public AsyncRelayCommand ExportTemplateCommand { get; }
    public AsyncRelayCommand TestInSandboxCommand { get; }
    public RelayCommand AddCustomDependencyCommand { get; }
    public RelayCommand<string> RemoveCustomDependencyCommand { get; }
    public RelayCommand AddFeatureCommand { get; }
    public RelayCommand<string> RemoveFeatureCommand { get; }
    public RelayCommand AddAppCommand { get; }
    public RelayCommand<EditableTemplateApp> RemoveAppCommand { get; }
    public RelayCommand<EditableTemplateApp> BrowseAppInstallerCommand { get; }
    public RelayCommand AddFolderCommand { get; }
    public RelayCommand<EditableSharedFolder> RemoveFolderCommand { get; }
    public RelayCommand<EditableSharedFolder> BrowseFolderCommand { get; }
    public RelayCommand DismissErrorCommand { get; }
    public RelayCommand DismissStatusCommand { get; }

    public async Task<bool> ConfirmCanLeaveAsync()
    {
        if (!IsEditable || !IsDirty)
        {
            return true;
        }

        var choice = _dialogs.ShowUnsavedChangesDialog(GetCurrentDisplayName(), !HasInputValidationErrors);
        if (choice == UnsavedChangesChoice.Cancel)
        {
            return false;
        }

        if (choice == UnsavedChangesChoice.Save)
        {
            return await SaveCurrentDraftAsync();
        }

        LoadDraftFromSelection();
        return true;
    }

    public bool ConfirmCanClose()
    {
        if (!IsEditable || !IsDirty)
        {
            return true;
        }

        var choice = _dialogs.ShowUnsavedChangesDialog(GetCurrentDisplayName(), !HasInputValidationErrors);
        if (choice == UnsavedChangesChoice.Cancel)
        {
            return false;
        }

        if (choice == UnsavedChangesChoice.Save)
        {
            return TrySaveCurrentSynchronously();
        }

        IsDirty = false;
        return true;
    }

    public async Task LoadAsync(string? selectId = null)
    {
        IsLoading = true;
        ErrorMessage = null;

        try
        {
            var previousId = selectId ?? SelectedTemplateItem?.Id;

            var (templates, builtInIds, settings, availability) = await Task.Run(() =>
            {
                var list = _services.Templates.GetAll();
                var builtIns = list.Where(t => _services.Templates.IsBuiltIn(t.Id)).Select(t => t.Id).ToHashSet(StringComparer.Ordinal);
                var appSettings = _services.Settings.Load();
                var avail = _services.Sandbox.CheckAvailability();
                return (list, builtIns, appSettings, avail);
            });

            _sandboxAvailability = availability;
            _defaultTemplateId = settings.DefaultTemplateId;
            OnPropertyChanged(nameof(ShowSandboxBanner));
            OnPropertyChanged(nameof(SandboxBannerText));

            _suppressSelectionGuard = true;
            try
            {
                Templates.Clear();
                foreach (var template in templates)
                {
                    var isBuiltIn = builtInIds.Contains(template.Id);
                    var isDefault = string.Equals(template.Id, _defaultTemplateId, StringComparison.Ordinal);
                    Templates.Add(new TemplateListItem(template, isBuiltIn, isDefault, _localization));
                }

                SelectedTemplateItem = Templates.FirstOrDefault(t => string.Equals(t.Id, previousId, StringComparison.Ordinal))
                    ?? Templates.FirstOrDefault();
            }
            finally
            {
                _suppressSelectionGuard = false;
            }

            NotifyTestButtonState();
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void LoadDraftFromSelection()
    {
        _suppressDraftEvents = true;
        try
        {
            MemoryInputError = null;
            CpuInputError = null;

            var template = SelectedTemplateItem?.Template;
            if (template is null)
            {
                _draftId = string.Empty;
                _savedBaselineJson = string.Empty;
                IsDirty = false;
                ClearAllIssueBuckets();
                return;
            }

            _draftId = template.Id;
            NameTr = template.Name.Tr;
            NameEn = template.Name.En;
            DescTr = template.Description.Tr;
            DescEn = template.Description.En;
            Version = template.Version;
            SelectedMethodChoice = MethodChoices.FirstOrDefault(m => m.Value == template.Method) ?? MethodChoices[0];
            SelectedThemeChoice = ThemeChoices.FirstOrDefault(t => t.Value == template.Theme) ?? ThemeChoices[0];
            LanguageTag = template.Language ?? string.Empty;
            MemoryInMBText = template.MemoryInMB?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            CpuCountText = template.CpuCount?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
            Networking = template.Networking;
            Clipboard = template.Clipboard;
            Camera = template.Camera;
            Microphone = template.Microphone;
            VirtualGpu = template.VirtualGpu;
            Persistent = template.Persistent;

            var deps = new HashSet<string>(template.Dependencies, StringComparer.OrdinalIgnoreCase);
            DepDotNet8 = deps.Contains("dotnet-desktop-8");
            DepDotNet10 = deps.Contains("dotnet-desktop-10");
            DepWebView2 = deps.Contains("webview2");
            DepVcRedist = deps.Contains("vcredist-x64");

            CustomDependencies.Clear();
            foreach (var dep in template.Dependencies)
            {
                if (!KnownDependencies.Contains(dep, StringComparer.OrdinalIgnoreCase))
                {
                    CustomDependencies.Add(dep);
                }
            }

            WindowsFeatures.Clear();
            foreach (var feature in template.WindowsFeatures)
            {
                WindowsFeatures.Add(feature);
            }

            Apps.Clear();
            foreach (var app in template.Apps)
            {
                Apps.Add(new EditableTemplateApp(app.Name, app.InstallerPath, app.Arguments, OnDraftChanged));
            }

            SharedFolders.Clear();
            foreach (var folder in template.SharedFolders)
            {
                SharedFolders.Add(new EditableSharedFolder(folder.HostPath, folder.ReadOnly, OnDraftChanged));
            }

            _savedBaselineJson = SerializeDraft(BuildDraft());
            IsDirty = false;
        }
        finally
        {
            _suppressDraftEvents = false;
        }

        TriggerValidation();
    }

    private EnvironmentTemplate BuildDraft()
    {
        var dependencies = new List<string>();
        if (DepDotNet8) dependencies.Add("dotnet-desktop-8");
        if (DepDotNet10) dependencies.Add("dotnet-desktop-10");
        if (DepWebView2) dependencies.Add("webview2");
        if (DepVcRedist) dependencies.Add("vcredist-x64");
        dependencies.AddRange(CustomDependencies.Where(d => !string.IsNullOrWhiteSpace(d)));

        int? memory = TryParsePositiveInt(MemoryInMBText, out var parsedMem) ? parsedMem : null;
        int? cpu = TryParsePositiveInt(CpuCountText, out var parsedCpu) ? parsedCpu : null;

        return new EnvironmentTemplate
        {
            SchemaVersion = 1,
            Id = string.IsNullOrWhiteSpace(_draftId) ? GenerateCustomId() : _draftId,
            Name = new LocalizedText(
                string.IsNullOrWhiteSpace(NameTr) ? NameEn.Trim() : NameTr.Trim(),
                string.IsNullOrWhiteSpace(NameEn) ? NameTr.Trim() : NameEn.Trim()),
            Description = new LocalizedText(DescTr.Trim(), DescEn.Trim()),
            Version = string.IsNullOrWhiteSpace(Version) ? "1.0.0" : Version.Trim(),
            Method = SelectedMethodChoice?.Value ?? IsolationMethod.WindowsSandbox,
            Theme = SelectedThemeChoice?.Value ?? AppTheme.System,
            Language = string.IsNullOrWhiteSpace(LanguageTag) ? null : LanguageTag.Trim(),
            MemoryInMB = memory,
            CpuCount = cpu,
            Networking = Networking,
            Clipboard = Clipboard,
            Camera = Camera,
            Microphone = Microphone,
            VirtualGpu = VirtualGpu,
            Persistent = Persistent,
            Dependencies = dependencies,
            WindowsFeatures = WindowsFeatures.Where(f => !string.IsNullOrWhiteSpace(f)).ToList(),
            Apps = Apps.Select(a => a.ToModel()).ToList(),
            SharedFolders = SharedFolders.Select(f => f.ToModel()).ToList()
        };
    }

    private void ValidateNumericInputs()
    {
        MemoryInputError = ValidateOptionalPositiveInt(MemoryInMBText);
        CpuInputError = ValidateOptionalPositiveInt(CpuCountText);
    }

    private string? ValidateOptionalPositiveInt(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        return TryParsePositiveInt(raw, out _)
            ? null
            : _localization.GetString("Designer_InvalidPositiveNumber");
    }

    private static bool TryParsePositiveInt(string? raw, out int value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(raw))
        {
            return false;
        }

        return int.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value) && value > 0;
    }

    private void SetDraftProperty<T>(ref T field, T value, [System.Runtime.CompilerServices.CallerMemberName] string? propertyName = null)
    {
        if (SetProperty(ref field, value, propertyName) && !_suppressDraftEvents)
        {
            OnDraftChanged();
        }
    }

    private void OnDraftChanged()
    {
        UpdateDirtyState();
        TriggerValidation();
    }

    private void UpdateDirtyState()
    {
        if (!IsEditable || !HasSelection)
        {
            IsDirty = false;
            return;
        }

        IsDirty = HasInputValidationErrors ||
            !string.Equals(SerializeDraft(BuildDraft()), _savedBaselineJson, StringComparison.Ordinal);
    }

    private static string SerializeDraft(EnvironmentTemplate template) => JsonSerializer.Serialize(template);

    private static string GenerateCustomId() => $"custom-{Guid.NewGuid():N}"[..15];

    private string GetCurrentDisplayName() =>
        SelectedTemplateItem?.DisplayName
        ?? (string.IsNullOrWhiteSpace(NameTr) ? NameEn : NameTr);

    private void TriggerValidation()
    {
        if (!HasSelection)
        {
            return;
        }

        _validationCts?.Cancel();
        _validationCts?.Dispose();
        var cts = new CancellationTokenSource();
        _validationCts = cts;
        var draft = BuildDraft();
        _ = ValidateDraftAsync(draft, cts.Token);
    }

    private async Task ValidateDraftAsync(EnvironmentTemplate draft, CancellationToken cancellationToken)
    {
        try
        {
            var issues = await Task.Run(() => _services.Sandbox.Validate(draft), cancellationToken);
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            ClearAllIssueBuckets();
            var hasError = false;

            foreach (var issue in issues)
            {
                if (issue.Severity == IssueSeverity.Error)
                {
                    hasError = true;
                }

                var item = new IssueDisplayItem(issue, _localization);
                GetBucketForSetting(issue.Setting).Add(item);
            }

            HasBlockingErrors = hasError;
        }
        catch (OperationCanceledException)
        {
            // Newer edit superseded this validation.
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
    }

    private ObservableCollection<IssueDisplayItem> GetBucketForSetting(string setting) => setting switch
    {
        nameof(EnvironmentTemplate.Method) => IssuesMethod,
        nameof(EnvironmentTemplate.MemoryInMB) => IssuesMemoryInMB,
        nameof(EnvironmentTemplate.CpuCount) => IssuesCpuCount,
        nameof(EnvironmentTemplate.Theme) => IssuesTheme,
        nameof(EnvironmentTemplate.Language) => IssuesLanguage,
        nameof(EnvironmentTemplate.Networking) => IssuesNetworking,
        nameof(EnvironmentTemplate.Clipboard) => IssuesClipboard,
        nameof(EnvironmentTemplate.Camera) => IssuesCamera,
        nameof(EnvironmentTemplate.Microphone) => IssuesMicrophone,
        nameof(EnvironmentTemplate.VirtualGpu) => IssuesVirtualGpu,
        nameof(EnvironmentTemplate.Persistent) => IssuesPersistent,
        nameof(EnvironmentTemplate.Dependencies) => IssuesDependencies,
        nameof(EnvironmentTemplate.WindowsFeatures) => IssuesWindowsFeatures,
        nameof(EnvironmentTemplate.Apps) => IssuesApps,
        nameof(EnvironmentTemplate.SharedFolders) => IssuesSharedFolders,
        _ => GeneralIssues
    };

    private IEnumerable<ObservableCollection<IssueDisplayItem>> AllIssueBuckets() =>
    [
        GeneralIssues,
        IssuesMethod,
        IssuesMemoryInMB,
        IssuesCpuCount,
        IssuesTheme,
        IssuesLanguage,
        IssuesNetworking,
        IssuesClipboard,
        IssuesCamera,
        IssuesMicrophone,
        IssuesVirtualGpu,
        IssuesPersistent,
        IssuesDependencies,
        IssuesWindowsFeatures,
        IssuesApps,
        IssuesSharedFolders
    ];

    private void ClearAllIssueBuckets()
    {
        foreach (var bucket in AllIssueBuckets())
        {
            bucket.Clear();
        }
    }

    private async Task<bool> SaveCurrentDraftAsync()
    {
        ValidateNumericInputs();
        if (!CanSave)
        {
            return false;
        }

        ErrorMessage = null;
        StatusMessage = null;
        try
        {
            var draft = BuildDraft();
            await Task.Run(() => _services.Templates.Save(draft));
            _savedBaselineJson = SerializeDraft(draft);
            IsDirty = false;
            StatusMessage = _localization.GetString("Designer_SavedNotice");
            return true;
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
            return false;
        }
    }

    private bool TrySaveCurrentSynchronously()
    {
        ValidateNumericInputs();
        if (!CanSave)
        {
            return false;
        }

        ErrorMessage = null;
        try
        {
            var draft = BuildDraft();
            _services.Templates.Save(draft);
            _savedBaselineJson = SerializeDraft(draft);
            IsDirty = false;
            return true;
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
            return false;
        }
    }

    private async Task CreateNewTemplateAsync()
    {
        if (!await ConfirmCanLeaveAsync())
        {
            return;
        }

        ErrorMessage = null;
        StatusMessage = null;
        var newId = GenerateCustomId();

        // New templates start locked down: everything off.
        var template = new EnvironmentTemplate
        {
            Id = newId,
            Name = new LocalizedText(
                _localization.GetString("Designer_NewTemplateNameTr"),
                _localization.GetString("Designer_NewTemplateNameEn")),
            Description = new LocalizedText("", ""),
            Version = "1.0.0",
            Method = IsolationMethod.WindowsSandbox,
            Networking = false,
            Clipboard = false,
            Camera = false,
            Microphone = false,
            VirtualGpu = false,
            Persistent = false
        };

        await Task.Run(() => _services.Templates.Save(template));
        await LoadAsync(newId);
    }

    private async Task DuplicateSelectedAsync()
    {
        if (SelectedTemplateItem is null)
        {
            return;
        }

        if (IsEditable && IsDirty)
        {
            if (!await ConfirmCanLeaveAsync())
            {
                return;
            }
        }

        ErrorMessage = null;
        StatusMessage = null;
        var source = BuildDraft();
        var newId = GenerateCustomId();
        var copy = source with
        {
            Id = newId,
            Name = new LocalizedText(
                $"{source.Name.Tr} (Kopya)",
                $"{source.Name.En} (Copy)")
        };

        await Task.Run(() => _services.Templates.Save(copy));
        await LoadAsync(newId);
    }

    private async Task SaveSelectedAsync()
    {
        if (await SaveCurrentDraftAsync())
        {
            await LoadAsync(_draftId);
        }
    }

    private async Task SetAsDefaultAsync()
    {
        if (SelectedTemplateItem is null)
        {
            return;
        }

        if (IsEditable && IsDirty)
        {
            var choice = _dialogs.ShowUnsavedChangesDialog(GetCurrentDisplayName(), !HasInputValidationErrors);
            if (choice == UnsavedChangesChoice.Cancel)
            {
                return;
            }

            if (choice == UnsavedChangesChoice.Save)
            {
                if (!await SaveCurrentDraftAsync())
                {
                    return;
                }
            }
            else
            {
                LoadDraftFromSelection();
            }
        }

        ErrorMessage = null;
        StatusMessage = null;
        var targetId = SelectedTemplateItem.Id;

        await Task.Run(() =>
        {
            var current = _services.Settings.Load();
            _services.Settings.Save(current with { DefaultTemplateId = targetId });
        });

        _defaultTemplateId = targetId;
        foreach (var item in Templates)
        {
            item.IsDefault = string.Equals(item.Id, targetId, StringComparison.Ordinal);
        }

        OnPropertyChanged(nameof(IsSelectedDefault));
        SetAsDefaultCommand.RaiseCanExecuteChanged();
        await LoadAsync(targetId);
    }

    private async Task DeleteSelectedAsync()
    {
        if (!IsEditable || SelectedTemplateItem is null)
        {
            return;
        }

        var target = SelectedTemplateItem;
        int referencingCount;
        try
        {
            referencingCount = await Task.Run(() =>
                _services.Profiles.GetAll().Count(p => string.Equals(p.TemplateId, target.Id, StringComparison.Ordinal)));
        }
        catch
        {
            referencingCount = 0;
        }

        var message = referencingCount > 0
            ? _localization.Format("Designer_DeleteConfirmWithProfiles", target.DisplayName, referencingCount)
            : _localization.Format("Designer_DeleteConfirm", target.DisplayName);

        var confirmed = _dialogs.ShowConfirmDialog(
            _localization.GetString("Designer_DeleteTitle"),
            message,
            _localization.GetString("Common_Delete"),
            isDestructive: true);

        if (!confirmed)
        {
            return;
        }

        ErrorMessage = null;
        StatusMessage = null;
        IsDirty = false;

        await Task.Run(() =>
        {
            _services.Templates.Remove(target.Id);
            if (string.Equals(_defaultTemplateId, target.Id, StringComparison.Ordinal))
            {
                var currentSettings = _services.Settings.Load();
                if (string.Equals(currentSettings.DefaultTemplateId, target.Id, StringComparison.Ordinal))
                {
                    _services.Settings.Save(currentSettings with { DefaultTemplateId = null });
                }
            }
        });

        await LoadAsync();
    }

    private async Task ImportTemplateAsync()
    {
        if (!await ConfirmCanLeaveAsync())
        {
            return;
        }

        ErrorMessage = null;
        StatusMessage = null;
        var path = _dialogs.PickJsonFileToOpen(_localization.GetString("Designer_PickImportTitle"));
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var preview = await Task.Run(() => _services.Templates.PreviewImport(path));
        if (!_dialogs.ShowImportTemplateDialog(preview))
        {
            return;
        }

        await Task.Run(() => _services.Templates.Import(preview));
        StatusMessage = _localization.GetString("Designer_ImportedNotice");
        await LoadAsync(preview.Template.Id);
    }

    private async Task ExportSelectedAsync()
    {
        if (SelectedTemplateItem is null)
        {
            return;
        }

        if (IsEditable && IsDirty)
        {
            var choice = _dialogs.ShowUnsavedChangesDialog(GetCurrentDisplayName(), !HasInputValidationErrors);
            if (choice == UnsavedChangesChoice.Cancel)
            {
                return;
            }

            if (choice == UnsavedChangesChoice.Save)
            {
                if (!await SaveCurrentDraftAsync())
                {
                    return;
                }

                // The list still holds the version from before the save.
                await LoadAsync(SelectedTemplateItem.Id);
                if (SelectedTemplateItem is null)
                {
                    return;
                }
            }
        }

        ErrorMessage = null;
        StatusMessage = null;
        var path = _dialogs.PickJsonFileToSave(
            _localization.GetString("Designer_PickExportTitle"),
            $"{SelectedTemplateItem.Id}.json");

        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        var id = SelectedTemplateItem.Id;
        await Task.Run(() => _services.Templates.Export(id, path));
        StatusMessage = _localization.Format("Designer_ExportedNotice", path);
    }

    private async Task TestInSandboxAsync()
    {
        ValidateNumericInputs();
        if (!CanTestInSandbox)
        {
            return;
        }

        ErrorMessage = null;
        StatusMessage = null;
        IsTestingSandbox = true;

        try
        {
            if (await SandboxQuestion.AskAsync(_services, _localization, _dialogs, SandboxPurpose.Profile) is not { } answer) return;
            var draft = BuildDraft();
            var result = await Task.Run(() =>
            {
                _services.Sandbox.RefreshCache(draft, answer.WithApps);
                var wsbPath = _services.Sandbox.Prepare(null, draft, answer.WithApps);
                return _services.Sandbox.Launch(wsbPath);
            });

            if (!result.Success)
            {
                ErrorMessage = result.Error is not null
                    ? _localization.For(result.Error)
                    : _localization.GetString("Clones_LaunchFailedTitle");
                return;
            }

            StatusMessage = _localization.GetString("Designer_SandboxLaunched");
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
        finally
        {
            IsTestingSandbox = false;
        }
    }

    private void AddCustomDependency()
    {
        var dep = NewCustomDependency.Trim();
        if (string.IsNullOrWhiteSpace(dep))
        {
            return;
        }

        if (!CustomDependencies.Contains(dep, StringComparer.OrdinalIgnoreCase))
        {
            CustomDependencies.Add(dep);
            OnDraftChanged();
        }

        NewCustomDependency = string.Empty;
    }

    private void RemoveCustomDependency(string? dep)
    {
        if (dep is not null && CustomDependencies.Remove(dep))
        {
            OnDraftChanged();
        }
    }

    private void AddFeature()
    {
        var feature = NewFeatureText.Trim();
        if (string.IsNullOrWhiteSpace(feature))
        {
            return;
        }

        if (!WindowsFeatures.Contains(feature, StringComparer.OrdinalIgnoreCase))
        {
            WindowsFeatures.Add(feature);
            OnDraftChanged();
        }

        NewFeatureText = string.Empty;
    }

    private void RemoveFeature(string? feature)
    {
        if (feature is not null && WindowsFeatures.Remove(feature))
        {
            OnDraftChanged();
        }
    }

    private void AddApp()
    {
        Apps.Add(new EditableTemplateApp(string.Empty, string.Empty, [], OnDraftChanged));
        OnDraftChanged();
    }

    private void RemoveApp(EditableTemplateApp? app)
    {
        if (app is not null && Apps.Remove(app))
        {
            OnDraftChanged();
        }
    }

    private void BrowseAppInstaller(EditableTemplateApp? app)
    {
        if (app is null)
        {
            return;
        }

        var path = _dialogs.PickExecutableFile(_localization.GetString("Designer_PickInstallerTitle"));
        if (!string.IsNullOrWhiteSpace(path))
        {
            app.InstallerPath = path;
            if (string.IsNullOrWhiteSpace(app.Name))
            {
                app.Name = System.IO.Path.GetFileNameWithoutExtension(path);
            }
        }
    }

    private void AddFolder()
    {
        SharedFolders.Add(new EditableSharedFolder(string.Empty, true, OnDraftChanged));
        OnDraftChanged();
    }

    private void RemoveFolder(EditableSharedFolder? folder)
    {
        if (folder is not null && SharedFolders.Remove(folder))
        {
            OnDraftChanged();
        }
    }

    private void BrowseFolder(EditableSharedFolder? folder)
    {
        if (folder is null)
        {
            return;
        }

        var picked = _dialogs.PickFolder(_localization.GetString("Designer_PickFolderTitle"), folder.HostPath);
        if (!string.IsNullOrWhiteSpace(picked))
        {
            folder.HostPath = picked;
        }
    }

    private void NotifyTestButtonState()
    {
        OnPropertyChanged(nameof(CanTestInSandbox));
        OnPropertyChanged(nameof(TestButtonTooltip));
        OnPropertyChanged(nameof(TestBlockingErrorText));
        OnPropertyChanged(nameof(TestButtonText));
        TestInSandboxCommand.RaiseCanExecuteChanged();
    }

    private void RaiseEditorCommandStates()
    {
        DuplicateTemplateCommand.RaiseCanExecuteChanged();
        SaveTemplateCommand.RaiseCanExecuteChanged();
        SetAsDefaultCommand.RaiseCanExecuteChanged();
        DeleteTemplateCommand.RaiseCanExecuteChanged();
        ExportTemplateCommand.RaiseCanExecuteChanged();
        TestInSandboxCommand.RaiseCanExecuteChanged();
        AddCustomDependencyCommand.RaiseCanExecuteChanged();
        RemoveCustomDependencyCommand.RaiseCanExecuteChanged();
        AddFeatureCommand.RaiseCanExecuteChanged();
        RemoveFeatureCommand.RaiseCanExecuteChanged();
        AddAppCommand.RaiseCanExecuteChanged();
        RemoveAppCommand.RaiseCanExecuteChanged();
        BrowseAppInstallerCommand.RaiseCanExecuteChanged();
        AddFolderCommand.RaiseCanExecuteChanged();
        RemoveFolderCommand.RaiseCanExecuteChanged();
        BrowseFolderCommand.RaiseCanExecuteChanged();
    }

    private void OnLanguageChanged(string _)
    {
        foreach (var item in Templates) item.RefreshLocalizedText();
        foreach (var choice in MethodChoices) choice.RefreshLabel();
        foreach (var choice in ThemeChoices) choice.RefreshLabel();
        foreach (var bucket in AllIssueBuckets())
        {
            foreach (var issue in bucket) issue.RefreshLocalizedText();
        }

        ValidateNumericInputs();
        OnPropertyChanged(nameof(SandboxBannerText));
        NotifyTestButtonState();
    }

    private void HandleError(Exception ex) => ErrorMessage = _localization.FormatError(ex);

    public void Dispose()
    {
        _localization.LanguageChanged -= OnLanguageChanged;
        _validationCts?.Cancel();
        _validationCts?.Dispose();
    }
}
