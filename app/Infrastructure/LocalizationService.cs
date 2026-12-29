using System.Globalization;
using System.Windows;
using Katvera.Core;

namespace Katvera.App.Infrastructure;

public sealed class LocalizationService : ObservableObject
{
    private const string StringsPathPrefix = "Resources/Strings.";
    // Arabic numbers and dates would follow the region. Plain "ar" keeps both simple.
    private static readonly Dictionary<string, string> Cultures = new(StringComparer.OrdinalIgnoreCase)
    {
        ["tr"] = "tr-TR",
        ["en"] = "en-US",
        ["ar"] = "ar",
        ["ru"] = "ru-RU",
        ["de"] = "de-DE",
        ["sl"] = "sl-SI",
        ["es"] = "es-ES",
        ["zh"] = "zh-CN",
        ["pt"] = "pt-PT",
        ["pt-br"] = "pt-BR",
        ["fr"] = "fr-FR",
        ["hi"] = "hi-IN"
    };

    /// <summary>Codes with the name that speakers of the language use.</summary>
    public static IReadOnlyList<(string Code, string Name)> Languages { get; } =
    [
        ("tr", "Türkçe"),
        ("en", "English"),
        ("ar", "العربية"),
        ("ru", "Русский"),
        ("de", "Deutsch"),
        ("sl", "Slovenščina"),
        ("es", "Español"),
        ("zh", "中文 (简体)"),
        ("pt", "Português"),
        ("pt-br", "Português (Brasil)"),
        ("fr", "Français"),
        ("hi", "हिन्दी")
    ];

    private ResourceDictionary? _currentStringsDictionary;
    private string _language = "tr";

    public event Action<string>? LanguageChanged;

    public string Language
    {
        get => _language;
        private set => SetProperty(ref _language, value);
    }

    public CultureInfo CurrentCulture => CultureInfo.GetCultureInfo(Cultures[Language]);

    public void SetLanguage(string language)
    {
        var candidate = language is null ? "tr" : language.Trim().ToLowerInvariant() switch
        {
            "ptbr" or "pt_br" => "pt-br",
            "zh-cn" or "zh_cn" or "zh-hans" => "zh",
            "pt-pt" or "pt_pt" => "pt",
            var other => other
        };
        var normalized = Cultures.ContainsKey(candidate) ? candidate : "tr";
        var sourceUri = new Uri($"{StringsPathPrefix}{normalized}.xaml", UriKind.Relative);
        var newDictionary = new ResourceDictionary { Source = sourceUri };

        var app = Application.Current;
        if (app is not null)
        {
            var merged = app.Resources.MergedDictionaries;
            if (_currentStringsDictionary is not null)
            {
                merged.Remove(_currentStringsDictionary);
            }
            else
            {
                var existing = merged.FirstOrDefault(d =>
                    d.Source?.OriginalString.Contains(StringsPathPrefix, StringComparison.OrdinalIgnoreCase) == true);
                if (existing is not null)
                {
                    merged.Remove(existing);
                }
            }

            merged.Add(newDictionary);
            app.Resources["AppFlowDirection"] = normalized == "ar" ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        }

        _currentStringsDictionary = newDictionary;
        var changed = !string.Equals(_language, normalized, StringComparison.Ordinal);
        Language = normalized;

        if (changed)
        {
            LanguageChanged?.Invoke(normalized);
        }
    }

    public string GetString(string key)
    {
        if (_currentStringsDictionary is not null && _currentStringsDictionary.Contains(key) && _currentStringsDictionary[key] is string local)
        {
            return local;
        }

        if (Application.Current?.TryFindResource(key) is string found)
        {
            return found;
        }

        return key;
    }

    public string Format(string key, params object[] args)
    {
        var template = GetString(key);
        return string.Format(CurrentCulture, template, args);
    }

    public string For(LocalizedText? text) => text is null ? string.Empty : text.For(Language);

    public string FormatError(Exception exception)
    {
        var localized = exception.GetLocalizedText()?.For(Language);
        if (!string.IsNullOrWhiteSpace(localized))
        {
            return localized;
        }

        return string.IsNullOrWhiteSpace(exception.Message)
            ? GetString("ErrorDialog_Unexpected")
            : exception.Message;
    }

    public string MethodName(IsolationMethod method) => method switch
    {
        IsolationMethod.LightProfile => GetString("Method_LightProfile"),
        IsolationMethod.IsolatedClone => GetString("Method_IsolatedClone"),
        IsolationMethod.WindowsSandbox => GetString("Method_WindowsSandbox"),
        IsolationMethod.PersistentVm => GetString("Method_PersistentVm"),
        _ => method.ToString()
    };

    public string CompatibilityStatusName(CompatibilityStatus status) => status switch
    {
        CompatibilityStatus.Verified => GetString("Compat_Verified"),
        CompatibilityStatus.Partial => GetString("Compat_Partial"),
        CompatibilityStatus.Unverified => GetString("Compat_Unverified"),
        CompatibilityStatus.Unsupported => GetString("Compat_Unsupported"),
        _ => GetString("Compat_Unknown")
    };

    public string SeverityName(IssueSeverity severity) => severity switch
    {
        IssueSeverity.Error => GetString("Severity_Error"),
        IssueSeverity.Warning => GetString("Severity_Warning"),
        _ => GetString("Severity_Info")
    };

    public string ThemeName(AppTheme theme) => theme switch
    {
        AppTheme.Dark => GetString("Theme_Dark"),
        AppTheme.Light => GetString("Theme_Light"),
        _ => GetString("Theme_System")
    };

}
