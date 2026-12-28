using System.Globalization;
using System.Windows;
using Katvera.Core;

namespace Katvera.App.Infrastructure;

public sealed class LocalizationService : ObservableObject
{
    private const string StringsPathPrefix = "Resources/Strings.";
    private readonly List<WeakReference<Action<string>>> _listeners = [];
    private ResourceDictionary? _currentStringsDictionary;
    private string _language = "tr";

    public event Action<string>? LanguageChanged
    {
        add
        {
            if (value is null)
            {
                return;
            }

            PruneDeadListeners();
            _listeners.Add(new WeakReference<Action<string>>(value));
        }
        remove
        {
            if (value is null)
            {
                return;
            }

            _listeners.RemoveAll(wr => !wr.TryGetTarget(out var target) || target == value);
        }
    }

    public string Language
    {
        get => _language;
        private set => SetProperty(ref _language, value);
    }

    public CultureInfo CurrentCulture => CultureInfo.GetCultureInfo(Language == "en" ? "en-US" : "tr-TR");

    public void SetLanguage(string language)
    {
        var normalized = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "tr";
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
        }

        _currentStringsDictionary = newDictionary;
        var changed = !string.Equals(_language, normalized, StringComparison.Ordinal);
        Language = normalized;

        if (changed)
        {
            NotifyListeners(normalized);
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

    private void NotifyListeners(string language)
    {
        PruneDeadListeners();
        var snapshot = _listeners.ToArray();
        foreach (var wr in snapshot)
        {
            if (wr.TryGetTarget(out var handler))
            {
                handler(language);
            }
        }
    }

    private void PruneDeadListeners() => _listeners.RemoveAll(wr => !wr.TryGetTarget(out _));
}
