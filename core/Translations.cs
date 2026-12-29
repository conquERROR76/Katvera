using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Katvera.Core;

/// <summary>Finds the translation of an English message. "{0}" in the files stands for any inserted text.</summary>
internal static class Translations
{
    private sealed record Table(IReadOnlyDictionary<string, string> Exact, IReadOnlyList<(Regex Pattern, string Text)> Patterns);

    private static readonly ConcurrentDictionary<string, Table> Tables = new();

    internal static string? Find(string language, string english)
    {
        var table = Tables.GetOrAdd(language, Load);
        if (table.Exact.TryGetValue(english, out var exact)) return exact;
        foreach (var (pattern, text) in table.Patterns)
        {
            var match = pattern.Match(english);
            // The inserted text can be a message of its own.
            if (match.Success) return text.Replace("{0}", Find(language, match.Groups[1].Value) ?? match.Groups[1].Value);
        }
        return null;
    }

    private static Table Load(string language)
    {
        using var stream = typeof(Translations).Assembly.GetManifestResourceStream($"translations/{language}.json");
        var all = stream == null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
        return new(all, all.Where(p => p.Key.Contains("{0}"))
            .Select(p => (new Regex("^" + Regex.Escape(p.Key).Replace(@"\{0}", "(.+)") + "$", RegexOptions.Singleline | RegexOptions.CultureInvariant), p.Value)).ToArray());
    }
}
