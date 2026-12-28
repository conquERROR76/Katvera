using System.Diagnostics;
using System.Reflection;
using Katvera.App.Infrastructure;

namespace Katvera.App.ViewModels;

public sealed class AboutViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private string? _errorMessage;

    public AboutViewModel(LocalizationService localization)
    {
        _localization = localization;
        VersionText = ReadAssemblyVersion();
        OpenBuyMeACoffeeCommand = new RelayCommand(() => OpenUrl(ProjectLinks.BuyMeACoffeeUrl));
        OpenIssuesCommand = new RelayCommand(
            () =>
            {
                if (!string.IsNullOrWhiteSpace(ProjectLinks.IssuesUrl))
                {
                    OpenUrl(ProjectLinks.IssuesUrl);
                }
            },
            () => HasIssuesUrl);
    }

    public string VersionText { get; }
    public string BuyMeACoffeeUrl => ProjectLinks.BuyMeACoffeeUrl;
    public string? IssuesUrl => ProjectLinks.IssuesUrl;
    public bool HasIssuesUrl => !string.IsNullOrWhiteSpace(ProjectLinks.IssuesUrl);

    public string? ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    public RelayCommand OpenBuyMeACoffeeCommand { get; }
    public RelayCommand OpenIssuesCommand { get; }

    private void OpenUrl(string url)
    {
        ErrorMessage = null;
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ErrorMessage = _localization.FormatError(ex);
        }
    }

    private static string ReadAssemblyVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var info = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (!string.IsNullOrWhiteSpace(info))
        {
            var plusIndex = info.IndexOf('+');
            return plusIndex > 0 ? info[..plusIndex] : info;
        }

        var version = assembly.GetName().Version;
        return version is not null ? $"{version.Major}.{version.Minor}.{version.Build}" : "0.1.0";
    }
}
