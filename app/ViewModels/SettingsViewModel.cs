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

public sealed class SettingsViewModel : ObservableObject, IDisposable
{
    private readonly KatveraServices _services;
    private readonly LocalizationService _localization;

    private bool _isLoading;
    private bool _suppressSave;
    private LanguageOption? _selectedLanguage;
    private DefaultTemplateOption? _selectedDefaultTemplate;
    private string? _errorMessage;
    private string? _statusMessage;

    public SettingsViewModel(KatveraServices services, LocalizationService localization)
    {
        _services = services;
        _localization = localization;

        Languages =
        [
            new LanguageOption("tr", "Türkçe"),
            new LanguageOption("en", "English")
        ];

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
            var settings = new AppSettings
            {
                Language = SelectedLanguage?.Code ?? _localization.Language,
                DefaultTemplateId = SelectedDefaultTemplate?.Id
            };

            await Task.Run(() => _services.Settings.Save(settings));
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
    }

    public void Dispose() => _localization.LanguageChanged -= OnLanguageChanged;
}
