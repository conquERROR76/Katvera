using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Katvera.Core;

public sealed record HelpCategory(string Id, string Title);

public sealed record HelpSolution(
    string Title,
    IReadOnlyList<string> Steps,
    string? Command = null,
    string? Note = null);

public sealed record HelpArticle(
    string Id,
    string CategoryId,
    string Scope,
    string Title,
    string Summary,
    string Outcome,
    IReadOnlyList<string> Causes,
    IReadOnlyList<HelpSolution> Solutions,
    IReadOnlyList<string> Keywords);

public sealed record HelpGuideDocument(
    IReadOnlyList<HelpCategory> Categories,
    IReadOnlyList<HelpArticle> Articles);

/// <summary>Loads and searches the embedded offline troubleshooting guide for each supported language.</summary>
public static class HelpGuideStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly ConcurrentDictionary<string, HelpGuideDocument> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static HelpGuideDocument Load(string language)
    {
        var normalized = string.IsNullOrWhiteSpace(language) ? "tr" : language.Trim().ToLowerInvariant();
        return Cache.GetOrAdd(normalized, LoadFromResource);
    }

    public static IReadOnlyList<HelpArticle> Search(HelpGuideDocument document, string? query, string? categoryId = null)
    {
        IEnumerable<HelpArticle> items = document.Articles;

        if (!string.IsNullOrWhiteSpace(categoryId) && !string.Equals(categoryId, "all", StringComparison.OrdinalIgnoreCase))
        {
            items = items.Where(a => string.Equals(a.CategoryId, categoryId, StringComparison.OrdinalIgnoreCase));
        }

        if (string.IsNullOrWhiteSpace(query))
        {
            return items.ToList();
        }

        var tokens = NormalizeForSearch(query)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (tokens.Length == 0)
        {
            return items.ToList();
        }

        return items
            .Select(article => (Article: article, Score: ScoreArticle(article, tokens)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Select(x => x.Article)
            .ToList();
    }

    private static int ScoreArticle(HelpArticle article, string[] tokens)
    {
        var title = NormalizeForSearch(article.Title);
        var summary = NormalizeForSearch(article.Summary);
        var outcome = NormalizeForSearch(article.Outcome);
        var keywords = NormalizeForSearch(string.Join(' ', article.Keywords));
        var causes = NormalizeForSearch(string.Join(' ', article.Causes));
        var solutions = NormalizeForSearch(string.Join(' ', article.Solutions.SelectMany(s =>
            new[] { s.Title, s.Command ?? string.Empty, s.Note ?? string.Empty }.Concat(s.Steps))));

        var combined = $"{title} {summary} {outcome} {keywords} {causes} {solutions}";

        var score = 0;
        foreach (var token in tokens)
        {
            if (!combined.Contains(token, StringComparison.Ordinal))
            {
                return 0;
            }

            if (title.Contains(token, StringComparison.Ordinal)) score += 6;
            if (keywords.Contains(token, StringComparison.Ordinal)) score += 5;
            if (summary.Contains(token, StringComparison.Ordinal)) score += 3;
            if (outcome.Contains(token, StringComparison.Ordinal)) score += 2;
            if (causes.Contains(token, StringComparison.Ordinal) || solutions.Contains(token, StringComparison.Ordinal)) score += 1;
        }

        return score;
    }

    private static string NormalizeForSearch(string text)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;

        // Handle Turkish dotted/dotless I consistently before removing diacritics.
        var folded = text
            .Replace('İ', 'i')
            .Replace('I', 'i')
            .Replace('ı', 'i')
            .ToLowerInvariant()
            .Normalize(NormalizationForm.FormD);

        var sb = new StringBuilder(folded.Length);
        foreach (var ch in folded)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark)
            {
                sb.Append(ch);
            }
        }

        return sb.ToString().Normalize(NormalizationForm.FormC);
    }

    private static HelpGuideDocument LoadFromResource(string language)
    {
        var assembly = typeof(HelpGuideStore).Assembly;
        using var stream = assembly.GetManifestResourceStream($"help/{language}.json")
            ?? assembly.GetManifestResourceStream("help/en.json")
            ?? assembly.GetManifestResourceStream("help/tr.json");

        if (stream is null)
        {
            return new HelpGuideDocument([], []);
        }

        return JsonSerializer.Deserialize<HelpGuideDocument>(stream, JsonOptions)
            ?? new HelpGuideDocument([], []);
    }
}
