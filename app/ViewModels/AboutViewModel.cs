using System.Diagnostics;
using System.Reflection;
using Katvera.App.Infrastructure;
using Katvera.Core;

namespace Katvera.App.ViewModels;

public sealed class AboutViewModel : ObservableObject
{
    private readonly LocalizationService _localization;
    private readonly KatveraServices _services;
    private UpdateInfo? _update;
    private string? _updateText;
    private string? _errorMessage;

    public AboutViewModel(KatveraServices services, LocalizationService localization)
    {
        _services = services;
        UpdateCommand = new AsyncRelayCommand(UpdateAsync, onError: ex =>
        {
            UpdateText = null;
            ErrorMessage = _localization!.FormatError(ex);
        });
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

    public AsyncRelayCommand UpdateCommand { get; }
    public string UpdateButtonText => _localization.GetString(_update is null ? "Update_Check" : "Update_Install");
    /// <summary>Asks the app to close so that setup can replace its files.</summary>
    public event Action? ExitRequested;

    public string? UpdateText
    {
        get => _updateText;
        private set => SetProperty(ref _updateText, value);
    }

    public static Version CurrentVersion => Assembly.GetExecutingAssembly().GetName().Version ?? new(0, 0, 0);

    public void SetUpdate(UpdateInfo update)
    {
        _update = update;
        UpdateText = _localization.Format("Update_Available", update.Version);
        OnPropertyChanged(nameof(UpdateButtonText));
    }

    private async Task UpdateAsync()
    {
        ErrorMessage = null;
        UpdateText = _localization.GetString("Update_Working");
        if (_update is null)
        {
            var found = await _services.Updates.CheckAsync(CurrentVersion);
            if (found is null) UpdateText = _localization.GetString("Update_None");
            else SetUpdate(found);
            return;
        }

        var setup = await _services.Updates.DownloadAsync(_update);
        using var process = Process.Start(new ProcessStartInfo(setup) { UseShellExecute = true });
        ExitRequested?.Invoke();
    }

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

    public void RefreshLocalizedText()
    {
        OnPropertyChanged(nameof(UpdateButtonText));
        UpdateText = _update is null ? null : _localization.Format("Update_Available", _update.Version);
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
