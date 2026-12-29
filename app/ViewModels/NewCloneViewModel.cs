using System.Collections.ObjectModel;
using System.IO;
using System.Windows.Media;
using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

public sealed class DetectedAppItem : ObservableObject
{
    private readonly LocalizationService _localization;

    public DetectedAppItem(CompatibilityEntry entry, string executablePath, ImageSource? icon, LocalizationService localization)
    {
        Entry = entry;
        ExecutablePath = executablePath;
        Icon = icon;
        _localization = localization;
    }

    public CompatibilityEntry Entry { get; }
    public string Name => Entry.Name;
    public string ExecutablePath { get; }
    public ImageSource? Icon { get; }
    public string CompatibilityLabel => _localization.CompatibilityStatusName(Entry.LightProfileStatus);

    public void RefreshLocalizedText() => OnPropertyChanged(nameof(CompatibilityLabel));
}

public sealed class MethodOptionItem : ObservableObject
{
    private readonly LocalizationService _localization;
    private bool _isSelected;

    public MethodOptionItem(MethodOption option, bool isRecommended, LocalizationService localization)
    {
        Option = option;
        IsRecommended = isRecommended;
        _localization = localization;
    }

    public MethodOption Option { get; }
    public IsolationMethod Method => Option.Method;
    public bool Available => Option.Available;
    public bool ShowSessionText => Option.Available;
    public bool KeepsSession => Option.KeepsSession;
    public bool IsRecommended { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string MethodName => _localization.MethodName(Option.Method);
    public string ReasonText => _localization.For(Option.Reason);
    public string SessionText => Option.KeepsSession
        ? _localization.GetString("Clones_SessionKept")
        : _localization.GetString("Clones_SessionReset");

    public void RefreshLocalizedText()
    {
        OnPropertyChanged(nameof(MethodName));
        OnPropertyChanged(nameof(ReasonText));
        OnPropertyChanged(nameof(SessionText));
    }
}

public sealed class TemplatePickerItem : ObservableObject
{
    private readonly LocalizationService _localization;

    public TemplatePickerItem(EnvironmentTemplate? template, LocalizationService localization)
    {
        Template = template;
        _localization = localization;
    }

    public EnvironmentTemplate? Template { get; }
    public string? Id => Template?.Id;
    public string DisplayName => Template is null
        ? _localization.GetString("Template_UseDefault")
        : _localization.For(Template.Name);
    public string Description => Template is null
        ? string.Empty
        : _localization.For(Template.Description);

    public void RefreshLocalizedText()
    {
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(Description));
    }

    public override string ToString() => DisplayName;
}

public sealed class NewCloneViewModel : ObservableObject, IDisposable
{
    private const string MinimalWindowsTemplateId = "minimal-windows";

    private readonly KatveraServices _services;
    private int _evaluation;
    private readonly LocalizationService _localization;
    private readonly IDialogService _dialogs;
    private readonly Func<Task> _onCompleted;
    private readonly Action _onCancelled;

    private int _currentStep = 1;
    private bool _isDetecting;
    private bool _isEvaluating;
    private string? _errorMessage;
    private DetectedAppItem? _selectedDetectedApp;
    private string _selectedAppName = string.Empty;
    private string _selectedExecutablePath = string.Empty;
    private ImageSource? _selectedAppIcon;
    private MethodRecommendation? _recommendation;
    private MethodOptionItem? _selectedMethodOption;
    private TemplatePickerItem? _selectedTemplate;

    private string _profileName = string.Empty;
    private string _badge = string.Empty;
    private string _colorHex = "#FFDD00";
    private string? _validationError;
    private string _group = string.Empty;
    private bool _keepOutput;
    private string _vmIsoPath = string.Empty;
    private string _vmMemory = "4096";
    private string _vmDisk = "80";
    private bool _vmNetworking = true;

    public NewCloneViewModel(
        KatveraServices services,
        LocalizationService localization,
        IDialogService dialogs,
        Func<Task> onCompleted,
        Action onCancelled)
    {
        _services = services;
        _localization = localization;
        _dialogs = dialogs;
        _onCompleted = onCompleted;
        _onCancelled = onCancelled;

        Swatches = new ObservableCollection<ColorSwatchItem>(
            ColorContrastHelper.Presets.Select(p =>
                new ColorSwatchItem(p, localization, string.Equals(p.Hex, _colorHex, StringComparison.OrdinalIgnoreCase))));

        BrowseIsoCommand = new RelayCommand(() =>
            VmIsoPath = _dialogs.PickFile(_localization.GetString("Vm_Iso"), _localization.GetString("Filter_Iso"), ".iso") ?? VmIsoPath);
        CancelCommand = new RelayCommand(_onCancelled);
        BrowseExeCommand = new AsyncRelayCommand(BrowseExecutableAsync, onError: HandleError);
        ContinueFromStep1Command = new AsyncRelayCommand(ContinueFromStep1Async, () => SelectedDetectedApp is not null, HandleError);
        BackToStep1Command = new RelayCommand(() =>
        {
            _evaluation++;
            IsEvaluating = false;
            CurrentStep = 1;
        });
        SelectMethodCommand = new RelayCommand<MethodOptionItem>(SelectMethodOption, o => o is not null && o.Available);
        ContinueFromStep2Command = new RelayCommand(ContinueFromStep2, CanContinueFromStep2);
        BackToStep2Command = new RelayCommand(() => CurrentStep = 2);
        SelectColorCommand = new RelayCommand<string>(hex =>
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                ColorHex = hex;
            }
        });
        CreateCommand = new AsyncRelayCommand(CreateProfileAsync, CanCreate, HandleError);

        _localization.LanguageChanged += OnLanguageChanged;
    }

    public ObservableCollection<DetectedAppItem> DetectedApps { get; } = [];
    public ObservableCollection<MethodOptionItem> MethodOptions { get; } = [];
    public ObservableCollection<TemplatePickerItem> Templates { get; } = [];
    public ObservableCollection<ColorSwatchItem> Swatches { get; }

    public int CurrentStep
    {
        get => _currentStep;
        set
        {
            if (SetProperty(ref _currentStep, value))
            {
                OnPropertyChanged(nameof(IsStep1));
                OnPropertyChanged(nameof(IsStep2));
                OnPropertyChanged(nameof(IsStep3));
            }
        }
    }

    public bool IsStep1 => CurrentStep == 1;
    public bool IsStep2 => CurrentStep == 2;
    public bool IsStep3 => CurrentStep == 3;

    public bool IsDetecting
    {
        get => _isDetecting;
        private set
        {
            if (SetProperty(ref _isDetecting, value))
            {
                OnPropertyChanged(nameof(HasNoDetectedApps));
                OnPropertyChanged(nameof(ShowDetectedApps));
            }
        }
    }

    public bool ShowDetectedApps => !IsDetecting && DetectedApps.Count > 0;

    public bool HasNoDetectedApps => !IsDetecting && DetectedApps.Count == 0;

    public bool IsEvaluating
    {
        get => _isEvaluating;
        private set => SetProperty(ref _isEvaluating, value);
    }

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public DetectedAppItem? SelectedDetectedApp
    {
        get => _selectedDetectedApp;
        set
        {
            if (SetProperty(ref _selectedDetectedApp, value))
            {
                ContinueFromStep1Command.RaiseCanExecuteChanged();
            }
        }
    }

    public string SelectedAppName
    {
        get => _selectedAppName;
        private set => SetProperty(ref _selectedAppName, value);
    }

    public string SelectedExecutablePath
    {
        get => _selectedExecutablePath;
        private set => SetProperty(ref _selectedExecutablePath, value);
    }

    public ImageSource? SelectedAppIcon
    {
        get => _selectedAppIcon;
        private set => SetProperty(ref _selectedAppIcon, value);
    }

    public MethodRecommendation? Recommendation
    {
        get => _recommendation;
        private set
        {
            if (SetProperty(ref _recommendation, value))
            {
                NotifyRecommendationProperties();
            }
        }
    }

    public MethodOptionItem? SelectedMethodOption
    {
        get => _selectedMethodOption;
        private set
        {
            if (SetProperty(ref _selectedMethodOption, value))
            {
                OnPropertyChanged(nameof(IsSandboxSelected));
                OnPropertyChanged(nameof(IsVmSelected));
                OnPropertyChanged(nameof(IsLightSelected));
                OnPropertyChanged(nameof(ShowSharesSignInWarning));
                OnPropertyChanged(nameof(SelectedMethodName));
                OnPropertyChanged(nameof(SessionNoticeText));
                ContinueFromStep2Command.RaiseCanExecuteChanged();
                CreateCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public TemplatePickerItem? SelectedTemplate
    {
        get => _selectedTemplate;
        set
        {
            if (SetProperty(ref _selectedTemplate, value))
            {
                ContinueFromStep2Command.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsLightSelected => SelectedMethodOption?.Method == IsolationMethod.LightProfile;

    public bool IsSandboxSelected => SelectedMethodOption?.Method is IsolationMethod.WindowsSandbox or IsolationMethod.IsolatedClone;

    public bool IsVmSelected => SelectedMethodOption?.Method == IsolationMethod.PersistentVm;

    public string Group { get => _group; set => SetProperty(ref _group, value); }
    public bool KeepOutput { get => _keepOutput; set => SetProperty(ref _keepOutput, value); }
    public string VmIsoPath { get => _vmIsoPath; set => SetProperty(ref _vmIsoPath, value); }
    public string VmMemory { get => _vmMemory; set => SetProperty(ref _vmMemory, value); }
    public string VmDisk { get => _vmDisk; set => SetProperty(ref _vmDisk, value); }
    public bool VmNetworking { get => _vmNetworking; set => SetProperty(ref _vmNetworking, value); }
    public RelayCommand BrowseIsoCommand { get; }

    public string CompatibilityStatusText => Recommendation?.Compatibility is { } c
        ? _localization.CompatibilityStatusName(c.LightProfileStatus)
        : _localization.CompatibilityStatusName(CompatibilityStatus.Unknown);

    public string RecommendationReasonText => Recommendation is not null
        ? _localization.For(Recommendation.Reason)
        : string.Empty;

    public string CompatibilityNotesText
    {
        get
        {
            var notes = Recommendation?.Compatibility is { } c ? _localization.For(c.Notes) : string.Empty;
            if (string.Equals(notes, RecommendationReasonText, StringComparison.Ordinal))
            {
                return string.Empty;
            }

            return notes;
        }
    }

    public string TestedVersionsText => Recommendation?.Compatibility is { TestedVersions.Count: > 0 } c
        ? string.Join(", ", c.TestedVersions)
        : string.Empty;

    public string UncertaintyText
    {
        get
        {
            if (Recommendation?.Uncertainty is null)
            {
                return string.Empty;
            }

            var text = _localization.For(Recommendation.Uncertainty);
            if (string.IsNullOrWhiteSpace(text))
            {
                return string.Empty;
            }

            // Avoid duplicating text already shown verbatim as the recommendation reason or an option reason.
            if (string.Equals(text, RecommendationReasonText, StringComparison.Ordinal) ||
                Recommendation.Options.Any(o => string.Equals(_localization.For(o.Reason), text, StringComparison.Ordinal)))
            {
                return string.Empty;
            }

            return text;
        }
    }

    public bool ShowSharesSignInWarning => IsLightSelected && Recommendation?.Compatibility?.SharesSignIn == true;

    public string SelectedMethodName => SelectedMethodOption is not null
        ? _localization.MethodName(SelectedMethodOption.Method)
        : string.Empty;

    public string SessionNoticeText => IsVmSelected ? _localization.GetString("Vm_Notice") : SelectedMethodOption?.KeepsSession == true
        ? _localization.GetString("NewClone_NoticeSessionKept")
        : _localization.GetString("NewClone_NoticeSessionReset");

    public string ProfileName
    {
        get => _profileName;
        set
        {
            if (SetProperty(ref _profileName, value))
            {
                OnPropertyChanged(nameof(PreviewBadgeText));
                ValidateStep3();
            }
        }
    }

    public string Badge
    {
        get => _badge;
        set
        {
            var trimmed = value is { Length: > 2 } ? value[..2] : value;
            if (SetProperty(ref _badge, trimmed))
            {
                OnPropertyChanged(nameof(PreviewBadgeText));
            }
        }
    }

    public string ColorHex
    {
        get => _colorHex;
        set
        {
            if (SetProperty(ref _colorHex, value))
            {
                UpdateSwatchSelection();
                OnPropertyChanged(nameof(PreviewBadgeBackground));
                OnPropertyChanged(nameof(PreviewBadgeForeground));
                ValidateStep3();
            }
        }
    }

    public string? ValidationError
    {
        get => _validationError;
        private set => SetProperty(ref _validationError, value);
    }

    public string PreviewBadgeText => string.IsNullOrWhiteSpace(Badge)
        ? ColorContrastHelper.BuildDefaultBadge(ProfileName)
        : Badge.Trim();

    public SolidColorBrush PreviewBadgeBackground =>
        ColorContrastHelper.CreateFrozenBrush(ColorContrastHelper.ParseOrDefault(ColorHex));

    public SolidColorBrush PreviewBadgeForeground =>
        ColorContrastHelper.CreateFrozenBrush(ColorContrastHelper.GetReadableForeground(ColorHex));

    public RelayCommand CancelCommand { get; }
    public AsyncRelayCommand BrowseExeCommand { get; }
    public AsyncRelayCommand ContinueFromStep1Command { get; }
    public RelayCommand BackToStep1Command { get; }
    public RelayCommand<MethodOptionItem> SelectMethodCommand { get; }
    public RelayCommand ContinueFromStep2Command { get; }
    public RelayCommand BackToStep2Command { get; }
    public RelayCommand<string> SelectColorCommand { get; }
    public AsyncRelayCommand CreateCommand { get; }

    public async Task InitializeAsync()
    {
        _evaluation++;
        IsEvaluating = false;
        CurrentStep = 1;
        ErrorMessage = null;
        ValidationError = null;
        SelectedDetectedApp = null;
        Recommendation = null;
        SelectedMethodOption = null;
        MethodOptions.Clear();
        IsDetecting = true;

        try
        {
            var detected = await Task.Run(() =>
            {
                var found = _services.Compatibility.DetectInstalled();
                return found.Select(pair => (pair.Entry, pair.ExecutablePath, Icon: ExeIconExtractor.ExtractIcon(pair.ExecutablePath))).ToList();
            });

            DetectedApps.Clear();
            foreach (var (entry, path, icon) in detected)
            {
                DetectedApps.Add(new DetectedAppItem(entry, path, icon, _localization));
            }
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
        finally
        {
            IsDetecting = false;
            OnPropertyChanged(nameof(HasNoDetectedApps));
            OnPropertyChanged(nameof(ShowDetectedApps));
        }
    }

    public async Task OpenExecutableDirectlyAsync(string executablePath, string? appName = null)
    {
        if (string.IsNullOrWhiteSpace(executablePath))
        {
            return;
        }

        await EvaluateExecutableAsync(executablePath, appName);
    }

    private async Task BrowseExecutableAsync()
    {
        var path = _dialogs.PickExecutableFile(_localization.GetString("NewClone_PickExeTitle"));
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        await EvaluateExecutableAsync(path, null);
    }

    private async Task ContinueFromStep1Async()
    {
        if (SelectedDetectedApp is null)
        {
            return;
        }

        await EvaluateExecutableAsync(SelectedDetectedApp.ExecutablePath, SelectedDetectedApp.Name, SelectedDetectedApp.Icon);
    }

    private async Task EvaluateExecutableAsync(string executablePath, string? preferredAppName, ImageSource? knownIcon = null)
    {
        // Going back or picking another app makes this result stale.
        var evaluation = ++_evaluation;
        ErrorMessage = null;
        IsEvaluating = true;
        CurrentStep = 2;

        try
        {
            var (recommendation, templates, settings, icon) = await Task.Run(() =>
            {
                var rec = _services.Advisor.Recommend(executablePath);
                var tmpls = _services.Templates.GetAll();
                var appSettings = _services.Settings.Load();
                var extracted = knownIcon ?? ExeIconExtractor.ExtractIcon(executablePath);
                return (rec, tmpls, appSettings, extracted);
            });

            if (evaluation != _evaluation)
            {
                return;
            }

            SelectedExecutablePath = executablePath;
            SelectedAppName = recommendation.Compatibility?.Name
                ?? preferredAppName
                ?? Path.GetFileNameWithoutExtension(executablePath);
            SelectedAppIcon = icon;
            Recommendation = recommendation;

            MethodOptions.Clear();
            MethodOptionItem? preselected = null;
            foreach (var option in recommendation.Options)
            {
                var isRec = recommendation.Recommended.HasValue && recommendation.Recommended.Value == option.Method;
                var item = new MethodOptionItem(option, isRec, _localization);
                MethodOptions.Add(item);

                // Strictly: if nothing is recommended (Recommended == null), preselect nothing.
                if (isRec && option.Available)
                {
                    preselected = item;
                }
            }

            SelectMethodOption(preselected);

            Templates.Clear();
            foreach (var template in templates)
            {
                Templates.Add(new TemplatePickerItem(template, _localization));
            }

            // Preselect settings DefaultTemplateId, else "minimal-windows", never just the first networked template.
            SelectedTemplate =
                Templates.FirstOrDefault(t => !string.IsNullOrEmpty(settings.DefaultTemplateId) && string.Equals(t.Id, settings.DefaultTemplateId, StringComparison.Ordinal))
                ?? Templates.FirstOrDefault(t => string.Equals(t.Id, MinimalWindowsTemplateId, StringComparison.Ordinal))
                ?? Templates.FirstOrDefault();

            ProfileName = SelectedAppName;
            Badge = ColorContrastHelper.BuildDefaultBadge(SelectedAppName);
            ColorHex = "#FFDD00";
            Group = string.Empty;
            KeepOutput = false;
        }
        catch (Exception ex) when (evaluation == _evaluation)
        {
            ErrorMessage = _localization.FormatError(ex);
            CurrentStep = 1;
        }
        catch
        {
            // The user already moved on.
        }
        finally
        {
            if (evaluation == _evaluation)
            {
                IsEvaluating = false;
            }
        }
    }

    private void SelectMethodOption(MethodOptionItem? option)
    {
        if (option is not null && !option.Available)
        {
            return;
        }

        foreach (var item in MethodOptions)
        {
            item.IsSelected = ReferenceEquals(item, option);
        }

        SelectedMethodOption = option;
        // Without network most apps that should remember a sign-in are useless.
        if (option?.Method == IsolationMethod.IsolatedClone && SelectedTemplate?.Id == MinimalWindowsTemplateId)
            SelectedTemplate = Templates.FirstOrDefault(t => t.Id == SandboxModes.Normal) ?? SelectedTemplate;
    }

    private bool CanContinueFromStep2()
    {
        if (SelectedMethodOption is null || !SelectedMethodOption.Available)
        {
            return false;
        }

        if (IsSandboxSelected && Templates.Count > 0 && SelectedTemplate is null)
        {
            return false;
        }

        return true;
    }

    private void ContinueFromStep2()
    {
        if (!CanContinueFromStep2())
        {
            return;
        }

        ValidateStep3();
        CurrentStep = 3;
    }

    private void UpdateSwatchSelection()
    {
        var normalized = ColorContrastHelper.TryParseHex(ColorHex, out _)
            ? ColorContrastHelper.NormalizeHex(ColorHex)
            : null;
        foreach (var swatch in Swatches)
        {
            swatch.IsSelected = normalized is not null &&
                string.Equals(swatch.Hex, normalized, StringComparison.OrdinalIgnoreCase);
        }
    }

    private bool ValidateStep3()
    {
        if (string.IsNullOrWhiteSpace(ProfileName))
        {
            ValidationError = _localization.GetString("EditDialog_NameRequired");
            CreateCommand.RaiseCanExecuteChanged();
            return false;
        }

        if (!ColorContrastHelper.TryParseHex(ColorHex, out _))
        {
            ValidationError = _localization.GetString("EditDialog_InvalidColor");
            CreateCommand.RaiseCanExecuteChanged();
            return false;
        }

        ValidationError = null;
        CreateCommand.RaiseCanExecuteChanged();
        return true;
    }

    private bool CanCreate() =>
        SelectedMethodOption is not null &&
        SelectedMethodOption.Available &&
        !string.IsNullOrWhiteSpace(ProfileName) &&
        ColorContrastHelper.TryParseHex(ColorHex, out _);

    private async Task CreateProfileAsync()
    {
        if (!ValidateStep3() || SelectedMethodOption is null)
        {
            return;
        }

        ErrorMessage = null;
        try
        {
            var normalizedHex = ColorContrastHelper.NormalizeHex(ColorHex);
            var badge = string.IsNullOrWhiteSpace(Badge)
                ? ColorContrastHelper.BuildDefaultBadge(ProfileName)
                : Badge.Trim();

            var profile = new CloneProfile
            {
                Name = ProfileName.Trim(),
                AppName = SelectedAppName,
                ExecutablePath = SelectedExecutablePath,
                Method = SelectedMethodOption.Method,
                Color = normalizedHex,
                Badge = badge,
                CompatibilityId = Recommendation?.Compatibility?.Id,
                TemplateId = IsSandboxSelected ? SelectedTemplate?.Id : null,
                Group = string.IsNullOrWhiteSpace(Group) ? null : Group.Trim(),
                KeepOutput = IsSandboxSelected && KeepOutput,
                CreatedAt = DateTimeOffset.Now
            };

            VmOptions? vm = null;
            if (IsVmSelected)
            {
                if (!int.TryParse(VmMemory, out var memory) || !int.TryParse(VmDisk, out var disk))
                {
                    ErrorMessage = _localization.GetString("Vm_InvalidNumbers");
                    return;
                }

                vm = new VmOptions(VmIsoPath.Trim(), memory, disk, Math.Min(4, Environment.ProcessorCount), VmNetworking);
            }

            await Task.Run(() => _services.Profiles.Save(profile));
            if (vm is not null)
            {
                var result = await Task.Run(() => _services.Vm.Create(profile, vm));
                if (!result.Success)
                {
                    await Task.Run(() => _services.Profiles.Remove(profile.Id, false));
                    ErrorMessage = result.Error is null ? _localization.GetString("Clones_LaunchFailedTitle") : _localization.For(result.Error);
                    return;
                }
            }

            await _onCompleted();
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
    }

    private void NotifyRecommendationProperties()
    {
        OnPropertyChanged(nameof(CompatibilityStatusText));
        OnPropertyChanged(nameof(CompatibilityNotesText));
        OnPropertyChanged(nameof(TestedVersionsText));
        OnPropertyChanged(nameof(RecommendationReasonText));
        OnPropertyChanged(nameof(UncertaintyText));
        OnPropertyChanged(nameof(ShowSharesSignInWarning));
    }

    private void OnLanguageChanged(string _)
    {
        foreach (var item in DetectedApps) item.RefreshLocalizedText();
        foreach (var option in MethodOptions) option.RefreshLocalizedText();
        foreach (var template in Templates) template.RefreshLocalizedText();
        foreach (var swatch in Swatches) swatch.RefreshLocalizedText();

        NotifyRecommendationProperties();
        OnPropertyChanged(nameof(SelectedMethodName));
        OnPropertyChanged(nameof(SessionNoticeText));
    }

    private void HandleError(Exception ex) => ErrorMessage = _localization.FormatError(ex);

    public void Dispose() => _localization.LanguageChanged -= OnLanguageChanged;
}
