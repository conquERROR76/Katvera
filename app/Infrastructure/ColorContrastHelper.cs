using System.Globalization;
using System.Windows.Media;
using Katvera.Core;

namespace Katvera.App.Infrastructure;

public sealed record ColorPreset(string Hex, LocalizedText Name);

public sealed class ColorSwatchItem : ObservableObject
{
    private readonly LocalizationService _localization;
    private bool _isSelected;

    public ColorSwatchItem(ColorPreset preset, LocalizationService localization, bool isSelected)
    {
        Preset = preset;
        _localization = localization;
        _isSelected = isSelected;

        var color = ColorContrastHelper.ParseOrDefault(preset.Hex);
        FillBrush = ColorContrastHelper.CreateFrozenBrush(color);
        CheckBrush = ColorContrastHelper.CreateFrozenBrush(ColorContrastHelper.GetReadableForeground(color));
    }

    public ColorPreset Preset { get; }
    public string Hex => Preset.Hex;
    public SolidColorBrush FillBrush { get; }
    public SolidColorBrush CheckBrush { get; }
    public string AccessibleName => _localization.For(Preset.Name);

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public void RefreshLocalizedText() => OnPropertyChanged(nameof(AccessibleName));
}

public static class ColorContrastHelper
{
    private static readonly Color DarkInk = Color.FromRgb(0x0D, 0x0D, 0x0F);
    private static readonly Color LightInk = Color.FromRgb(0xF5, 0xF5, 0xF7);
    private static readonly Color DefaultAccent = Color.FromRgb(0xFF, 0xDD, 0x00);

    public static IReadOnlyList<ColorPreset> Presets { get; } =
    [
        new("#FFDD00", new("Sarı", "Yellow")),
        new("#4CC9F0", new("Açık mavi", "Sky blue")),
        new("#5B8DEF", new("Mavi", "Blue")),
        new("#B388FF", new("Lavanta", "Lavender")),
        new("#F2A7C3", new("Pembe", "Rose pink")),
        new("#E8D9C0", new("Kum beji", "Warm sand")),
        new("#A8A8B3", new("Gri", "Neutral grey")),
        new("#F5F5F7", new("Kırık beyaz", "Off-white"))
    ];

    public static bool TryParseHex(string? hex, out Color color)
    {
        color = DefaultAccent;
        if (string.IsNullOrWhiteSpace(hex))
        {
            return false;
        }

        var cleaned = hex.Trim();
        if (cleaned.StartsWith('#'))
        {
            cleaned = cleaned[1..];
        }

        if (cleaned.Length != 6)
        {
            return false;
        }

        if (byte.TryParse(cleaned[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) &&
            byte.TryParse(cleaned[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
            byte.TryParse(cleaned[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
        {
            color = Color.FromRgb(r, g, b);
            return true;
        }

        return false;
    }

    public static string NormalizeHex(string? hex, string fallback = "#FFDD00")
    {
        return TryParseHex(hex, out var color)
            ? $"#{color.R:X2}{color.G:X2}{color.B:X2}"
            : fallback;
    }

    public static Color ParseOrDefault(string? hex)
    {
        return TryParseHex(hex, out var color) ? color : DefaultAccent;
    }

    public static Color GetReadableForeground(Color background)
    {
        var bgLum = RelativeLuminance(background);
        var darkContrast = ContrastRatio(bgLum, RelativeLuminance(DarkInk));
        var lightContrast = ContrastRatio(bgLum, RelativeLuminance(LightInk));
        return darkContrast >= lightContrast ? DarkInk : LightInk;
    }

    public static Color GetReadableForeground(string? hex) => GetReadableForeground(ParseOrDefault(hex));

    public static SolidColorBrush CreateFrozenBrush(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    public static string BuildDefaultBadge(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "K";
        }

        var parts = name.Trim().Split([' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
        {
            return "K";
        }

        if (parts.Length >= 2)
        {
            return string.Concat(char.ToUpper(parts[0][0], CultureInfo.CurrentCulture),
                char.ToUpper(parts[1][0], CultureInfo.CurrentCulture));
        }

        var word = parts[0];
        return word.Length >= 2
            ? word[..2].ToUpper(CultureInfo.CurrentCulture)
            : word.ToUpper(CultureInfo.CurrentCulture);
    }

    private static double RelativeLuminance(Color c)
    {
        var r = Linearize(c.R / 255.0);
        var g = Linearize(c.G / 255.0);
        var b = Linearize(c.B / 255.0);
        return (0.2126 * r) + (0.7152 * g) + (0.0722 * b);
    }

    private static double Linearize(double channel)
    {
        return channel <= 0.03928
            ? channel / 12.92
            : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }

    private static double ContrastRatio(double l1, double l2)
    {
        var lighter = Math.Max(l1, l2);
        var darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }
}
