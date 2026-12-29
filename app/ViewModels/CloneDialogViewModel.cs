using System.Diagnostics;
using System.Windows.Media;
using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

/// <summary>"Clone this app" from the right-click menu. Offers only methods that keep the data.</summary>
public sealed class CloneDialogViewModel : ObservableObject
{
    private readonly MethodRecommendation _recommendation;
    private readonly string _appName;
    private string _name;

    public CloneDialogViewModel(string executablePath, MethodRecommendation recommendation, IReadOnlyList<CloneProfile> profiles,
        LocalizationService localization)
    {
        ExecutablePath = executablePath;
        _recommendation = recommendation;
        _appName = recommendation.Compatibility?.Name ?? ReadName(executablePath);
        Icon = ExeIconExtractor.ExtractIcon(executablePath);
        var names = profiles.Select(p => p.Name).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        _name = Enumerable.Range(2, 1000).Select(i => $"{_appName} {i}").First(n => !names.Contains(n));
        Methods = recommendation.Options.Where(o => o.Method is IsolationMethod.LightProfile or IsolationMethod.IsolatedClone && o.Available)
            .Select(o => new CloneMethodItem(o, localization)).ToList();
        var chosen = Methods.FirstOrDefault(m => m.Method == IsolationMethod.LightProfile && recommendation.Compatibility?.SharesSignIn != true) ?? Methods.LastOrDefault();
        if (chosen is not null) chosen.IsSelected = true;
        // Nothing can be created, so say why.
        Problem = Methods.Count > 0 ? null : localization.For(recommendation.Options.First(o => o.Method == IsolationMethod.IsolatedClone).Reason);
    }

    public string ExecutablePath { get; }
    public ImageSource? Icon { get; }
    public IReadOnlyList<CloneMethodItem> Methods { get; }
    public string? Problem { get; }
    public bool Shortcut { get; set; } = true;
    public bool OpenNow { get; set; } = true;

    public string Name
    {
        get => _name;
        set
        {
            if (SetProperty(ref _name, value)) OnPropertyChanged(nameof(CanCreate));
        }
    }

    public bool CanCreate => Methods.Count > 0 && !string.IsNullOrWhiteSpace(Name);

    public CloneProfile Build()
    {
        var method = Methods.First(m => m.IsSelected).Method;
        return new()
        {
            Name = Name.Trim(), AppName = _appName, ExecutablePath = ExecutablePath, Method = method,
            // Without network most apps that should remember a sign-in are useless.
            TemplateId = method == IsolationMethod.IsolatedClone ? SandboxModes.Normal : null,
            Badge = ColorContrastHelper.BuildDefaultBadge(Name), CompatibilityId = _recommendation.Compatibility?.Id
        };
    }

    private static string ReadName(string path)
    {
        try
        {
            if (FileVersionInfo.GetVersionInfo(path) is { ProductName.Length: > 0 and < 60 } info) return info.ProductName.Trim();
        }
        catch (System.IO.IOException) { }
        return System.IO.Path.GetFileNameWithoutExtension(path);
    }
}

public sealed class CloneMethodItem(MethodOption option, LocalizationService localization) : ObservableObject
{
    private bool _isSelected;
    public IsolationMethod Method => option.Method;
    public string DisplayName => localization.MethodName(option.Method);
    public string Reason => localization.For(option.Reason);
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
}
