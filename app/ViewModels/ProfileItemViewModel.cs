using System.Windows.Media;
using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

/// <summary>Title of a list section. Null title means that no profile has a group.</summary>
public sealed record ProfileGroupHeader(string? Title, bool CanOpen)
{
    // Screen readers read this.
    public override string ToString() => Title ?? string.Empty;
}

public sealed class ProfileItemViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private bool _isRunning;
    private bool _isLaunching;

    public ProfileItemViewModel(CloneProfile profile, LocalizationService localization, bool isRunning)
    {
        Profile = profile;
        _localization = localization;
        _isRunning = isRunning;

        var bgColor = ColorContrastHelper.ParseOrDefault(profile.Color);
        BadgeBackground = ColorContrastHelper.CreateFrozenBrush(bgColor);
        BadgeForeground = ColorContrastHelper.CreateFrozenBrush(ColorContrastHelper.GetReadableForeground(bgColor));
        DisplayBadge = string.IsNullOrWhiteSpace(profile.Badge)
            ? ColorContrastHelper.BuildDefaultBadge(profile.Name)
            : profile.Badge.Trim();
    }

    public CloneProfile Profile { get; }
    public Guid Id => Profile.Id;
    public string Name => Profile.Name;
    public override string ToString() => Name;
    public string AppName => Profile.AppName;
    public string ExecutablePath => Profile.ExecutablePath;
    public IsolationMethod Method => Profile.Method;
    public bool ShowRunningState => Profile.Method != IsolationMethod.PersistentVm;
    public bool IsVm => Profile.Method == IsolationMethod.PersistentVm;
    public bool IsNotVm => !IsVm;
    public bool UsesSandbox => Method is IsolationMethod.WindowsSandbox or IsolationMethod.IsolatedClone;
    public bool KeepsOutput => UsesSandbox && Profile.KeepOutput;
    public ProfileGroupHeader? GroupHeader { get; set; }
    public string DisplayBadge { get; }
    public SolidColorBrush BadgeBackground { get; }
    public SolidColorBrush BadgeForeground { get; }

    public bool IsRunning
    {
        get => _isRunning;
        set
        {
            if (SetProperty(ref _isRunning, value))
            {
                OnPropertyChanged(nameof(RunningStateText));
            }
        }
    }

    public bool IsLaunching
    {
        get => _isLaunching;
        set
        {
            if (SetProperty(ref _isLaunching, value))
            {
                OnPropertyChanged(nameof(OpenButtonText));
            }
        }
    }

    public string MethodText => _localization.MethodName(Profile.Method);

    public string RunningStateText => IsRunning
        ? _localization.GetString("Clones_StateRunning")
        : _localization.GetString("Clones_StateStopped");

    public string LastOpenedText => Profile.LastLaunchedAt is { } dt
        ? _localization.Format("Clones_LastOpenedPrefix", dt.ToLocalTime().ToString("g", _localization.CurrentCulture))
        : _localization.GetString("Clones_NeverOpened");

    public string SessionPolicyText => Profile.Method switch
    {
        IsolationMethod.WindowsSandbox when Profile.KeepOutput => _localization.GetString("Clones_OutputsKept"),
        IsolationMethod.LightProfile or IsolationMethod.IsolatedClone or IsolationMethod.PersistentVm => _localization.GetString("Clones_SessionKept"),
        IsolationMethod.WindowsSandbox => _localization.GetString("Clones_SessionReset"),
        _ => _localization.GetString("Clones_SessionUnavailable")
    };

    public string OpenButtonText => IsLaunching
        ? _localization.GetString("Clones_ActionOpening")
        : _localization.GetString("Clones_ActionOpen");

    public void RefreshLocalizedText()
    {
        OnPropertyChanged(nameof(MethodText));
        OnPropertyChanged(nameof(RunningStateText));
        OnPropertyChanged(nameof(LastOpenedText));
        OnPropertyChanged(nameof(SessionPolicyText));
        OnPropertyChanged(nameof(OpenButtonText));
    }
}
