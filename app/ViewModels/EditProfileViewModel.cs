using System.Collections.ObjectModel;
using System.Windows.Media;
using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

public sealed class EditMethodOptionItem : ObservableObject
{
    private readonly LocalizationService _localization;
    private bool _isSelected;

    public EditMethodOptionItem(MethodOption option, bool isCurrent, LocalizationService localization)
    {
        Option = option;
        IsCurrent = isCurrent;
        _localization = localization;
    }

    public MethodOption Option { get; }
    public IsolationMethod Method => Option.Method;
    public bool Available => Option.Available;
    public bool IsCurrent { get; }
    public bool IsSelectable => Option.Available || IsCurrent;
    public bool ShowUnavailableBadge => !Option.Available;
    public bool ShowSessionText => Option.Available;
    public bool KeepsSession => Option.KeepsSession;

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
}

public sealed class EditProfileViewModel : ObservableObject
{
    private const string MinimalWindowsTemplateId = "minimal-windows";

    private readonly CloneProfile _original;
    private readonly MethodRecommendation _recommendation;
    private readonly LocalizationService _localization;
    private string _name;
    private string _badge;
    private string _colorHex;
    private EditMethodOptionItem _selectedMethodOption;
    private TemplatePickerItem? _selectedTemplate;
    private bool _confirmDowngrade;
    private string? _validationError;

    public EditProfileViewModel(
        CloneProfile profile,
        MethodRecommendation recommendation,
        IReadOnlyList<EnvironmentTemplate> templates,
        string? defaultTemplateId,
        LocalizationService localization)
    {
        _original = profile;
        _recommendation = recommendation;
        _localization = localization;
        _name = profile.Name;
        _badge = profile.Badge;
        _colorHex = ColorContrastHelper.NormalizeHex(profile.Color);
        Group = profile.Group ?? string.Empty;
        KeepOutput = profile.KeepOutput;

        Swatches = new ObservableCollection<ColorSwatchItem>(
            ColorContrastHelper.Presets.Select(p =>
                new ColorSwatchItem(p, localization, string.Equals(p.Hex, _colorHex, StringComparison.OrdinalIgnoreCase))));

        MethodOptions = recommendation.Options
            // A virtual machine is created with its own setup image, so a profile cannot switch to or from one.
            .Where(o => (o.Method == IsolationMethod.PersistentVm) == (profile.Method == IsolationMethod.PersistentVm))
            .Select(o => new EditMethodOptionItem(o, o.Method == profile.Method, localization))
            .ToList();

        _selectedMethodOption = MethodOptions.FirstOrDefault(o => o.Method == profile.Method)
            ?? MethodOptions[0];
        _selectedMethodOption.IsSelected = true;

        var templateChoices = new List<TemplatePickerItem>
        {
            new(null, localization)
        };
        templateChoices.AddRange(templates.Select(t => new TemplatePickerItem(t, localization)));
        Templates = templateChoices;

        // Preselection: if profile.TemplateId is null, keep "Use default template" (stores null);
        // otherwise pick profile.TemplateId, falling back to defaultTemplateId, then "minimal-windows", then Use default.
        if (profile.TemplateId is null)
        {
            _selectedTemplate = Templates[0];
        }
        else
        {
            _selectedTemplate =
                Templates.FirstOrDefault(t => string.Equals(t.Id, profile.TemplateId, StringComparison.Ordinal))
                ?? Templates.FirstOrDefault(t => !string.IsNullOrEmpty(defaultTemplateId) && string.Equals(t.Id, defaultTemplateId, StringComparison.Ordinal))
                ?? Templates.FirstOrDefault(t => string.Equals(t.Id, MinimalWindowsTemplateId, StringComparison.Ordinal))
                ?? Templates[0];
        }

        SelectColorCommand = new RelayCommand<string>(hex =>
        {
            if (!string.IsNullOrWhiteSpace(hex))
            {
                ColorHex = hex;
            }
        });

        SelectMethodCommand = new RelayCommand<EditMethodOptionItem>(SelectMethodOption, o => o is not null && o.IsSelectable);
    }

    public ObservableCollection<ColorSwatchItem> Swatches { get; }
    public IReadOnlyList<EditMethodOptionItem> MethodOptions { get; }
    public IReadOnlyList<TemplatePickerItem> Templates { get; }

    public string Group { get; set; }
    public bool KeepOutput { get; set; }

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value))
            {
                OnPropertyChanged(nameof(PreviewBadgeText));
                Validate();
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
                Validate();
            }
        }
    }

    public EditMethodOptionItem SelectedMethodOption
    {
        get => _selectedMethodOption;
        private set
        {
            if (SetProperty(ref _selectedMethodOption, value))
            {
                ConfirmDowngrade = false;
                OnPropertyChanged(nameof(IsSandboxSelected));
                OnPropertyChanged(nameof(IsLightSelected));
                OnPropertyChanged(nameof(ShowSharesSignInWarning));
                OnPropertyChanged(nameof(IsDowngradingFromSandbox));
                OnPropertyChanged(nameof(SelectedMethodLabel));
                OnPropertyChanged(nameof(SessionNoticeText));
                OnPropertyChanged(nameof(CanSave));
                Validate();
            }
        }
    }

    public TemplatePickerItem? SelectedTemplate
    {
        get => _selectedTemplate;
        set => SetProperty(ref _selectedTemplate, value);
    }

    public bool ConfirmDowngrade
    {
        get => _confirmDowngrade;
        set
        {
            if (SetProperty(ref _confirmDowngrade, value))
            {
                OnPropertyChanged(nameof(CanSave));
                Validate();
            }
        }
    }

    public bool IsLightSelected => SelectedMethodOption.Method == IsolationMethod.LightProfile;

    public bool IsSandboxSelected => SelectedMethodOption.Method is IsolationMethod.WindowsSandbox or IsolationMethod.IsolatedClone;

    public bool IsDowngradingFromSandbox =>
        _original.Method == IsolationMethod.WindowsSandbox &&
        SelectedMethodOption.Method != IsolationMethod.WindowsSandbox;

    public bool ShowSharesSignInWarning => IsLightSelected && _recommendation.Compatibility?.SharesSignIn == true;

    public string SelectedMethodLabel => SelectedMethodOption.MethodName;

    public string SessionNoticeText => _localization.GetString(SelectedMethodOption.Method switch
    {
        IsolationMethod.LightProfile => "NewClone_NoticeSessionKept",
        IsolationMethod.WindowsSandbox => "NewClone_NoticeSessionReset",
        IsolationMethod.PersistentVm => "Vm_Notice",
        _ => "Clones_SessionUnavailable"
    });

    public bool CanSave =>
        !string.IsNullOrWhiteSpace(Name) &&
        ColorContrastHelper.TryParseHex(ColorHex, out _) &&
        (!IsDowngradingFromSandbox || ConfirmDowngrade);

    public string? ValidationError
    {
        get => _validationError;
        private set => SetProperty(ref _validationError, value);
    }

    public string PreviewBadgeText => string.IsNullOrWhiteSpace(Badge)
        ? ColorContrastHelper.BuildDefaultBadge(Name)
        : Badge.Trim();

    public SolidColorBrush PreviewBadgeBackground =>
        ColorContrastHelper.CreateFrozenBrush(ColorContrastHelper.ParseOrDefault(ColorHex));

    public SolidColorBrush PreviewBadgeForeground =>
        ColorContrastHelper.CreateFrozenBrush(ColorContrastHelper.GetReadableForeground(ColorHex));

    public RelayCommand<string> SelectColorCommand { get; }
    public RelayCommand<EditMethodOptionItem> SelectMethodCommand { get; }

    private void SelectMethodOption(EditMethodOptionItem? option)
    {
        if (option is null || !option.IsSelectable)
        {
            return;
        }

        foreach (var item in MethodOptions)
        {
            item.IsSelected = ReferenceEquals(item, option);
        }

        SelectedMethodOption = option;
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

    public bool Validate()
    {
        if (string.IsNullOrWhiteSpace(Name))
        {
            ValidationError = _localization.GetString("EditDialog_NameRequired");
            OnPropertyChanged(nameof(CanSave));
            return false;
        }

        if (!ColorContrastHelper.TryParseHex(ColorHex, out _))
        {
            ValidationError = _localization.GetString("EditDialog_InvalidColor");
            OnPropertyChanged(nameof(CanSave));
            return false;
        }

        if (IsDowngradingFromSandbox && !ConfirmDowngrade)
        {
            ValidationError = _localization.GetString("EditDialog_DowngradeRequired");
            OnPropertyChanged(nameof(CanSave));
            return false;
        }

        ValidationError = null;
        OnPropertyChanged(nameof(CanSave));
        return true;
    }

    public CloneProfile BuildUpdatedProfile()
    {
        var badge = string.IsNullOrWhiteSpace(Badge)
            ? ColorContrastHelper.BuildDefaultBadge(Name)
            : Badge.Trim();

        return _original with
        {
            Name = Name.Trim(),
            Badge = badge,
            Color = ColorContrastHelper.NormalizeHex(ColorHex),
            Method = SelectedMethodOption.Method,
            Group = string.IsNullOrWhiteSpace(Group) ? null : Group.Trim(),
            KeepOutput = IsSandboxSelected && KeepOutput,
            TemplateId = IsSandboxSelected ? SelectedTemplate?.Id : null
        };
    }
}
