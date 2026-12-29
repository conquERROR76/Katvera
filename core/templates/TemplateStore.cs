using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Katvera.Core;

internal sealed class TemplateStore(KatveraPaths paths, ISandboxService sandbox) : ITemplateStore
{
    private const int Limit = 1024 * 1024;
    private readonly EnvironmentTemplate[] builtIns = JsonStore.Resources<EnvironmentTemplate>("templates").ToArray();
    private static readonly JsonSerializerOptions Strict = new(JsonStore.Options)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
    // Names and paths may say "1Password" or "task-scheduler". Only real values count there.
    private static readonly Regex SecretValue = new(
        @"(?:password|passwd|pwd|token|secret|api[\s_-]*key|cookie|authorization)\s*[:=]\s*\S|bearer\s+\S|://[^/\s]+:[^/\s]+@|(?:^|[^a-z0-9])(?:sk-[a-z0-9_-]{16,}|gh[pousr]_[a-z0-9]{16,})|eyJ[\w-]+\.[\w-]+\.",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    // Free text and arguments are where a secret is likely to be pasted.
    private static readonly Regex SecretHint = new(
        @"password|passwd|(?:^|\W)pwd\b|token|secret|api[\s_-]*key|cookie|authorization\s*:|bearer\s+|://[^/\s]+:[^/\s]+@",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    public bool IsBuiltIn(string id) => builtIns.Any(t => t.Id == id);

    private string UserFile(string id)
    {
        if (!ValidId(id) || IsBuiltIn(id))
            throw new InvalidDataException("Geçersiz veya yerleşik şablon kimliği.").WithText("Geçersiz veya yerleşik şablon kimliği.", "Invalid or built-in template ID.");
        return Path.Combine(paths.UserTemplates, id + ".json");
    }

    private static bool ValidId(string id) => id is not null && Regex.IsMatch(id, @"\A[a-z0-9][a-z0-9-]{0,63}\z");

    private static bool WellFormed(EnvironmentTemplate t) =>
        t.SchemaVersion == 1 && ValidId(t.Id) && t.Apps.All(a => a != null && a.Arguments.All(v => v != null))
        && t.SharedFolders.All(f => f != null) && t.Dependencies.All(d => d != null) && t.WindowsFeatures.All(f => f != null);

    public IReadOnlyList<EnvironmentTemplate> GetAll()
    {
        var result = builtIns.ToList();
        if (Directory.Exists(paths.UserTemplates))
            foreach (var file in Directory.EnumerateFiles(paths.UserTemplates, "*.json").Order(StringComparer.Ordinal))
            {
                var id = Path.GetFileNameWithoutExtension(file);
                if (IsBuiltIn(id)) continue;
                var template = JsonStore.Load<EnvironmentTemplate>(file, t => WellFormed(t) && t.Id == id);
                if (template != null) result.Add(template);
            }
        return result;
    }

    private static bool Sensitive(EnvironmentTemplate template) => SensitiveSetting(template) != null;

    /// <summary>Name of the first property that seems to hold a secret, or null.</summary>
    private static string? SensitiveSetting(EnvironmentTemplate template)
    {
        if (SecretHint.IsMatch(template.Description.Tr) || SecretHint.IsMatch(template.Description.En)) return nameof(template.Description);
        if (template.Apps.Any(a => a.Arguments.Any(SecretHint.IsMatch))) return nameof(template.Apps);
        return typeof(EnvironmentTemplate).GetProperties()
            .FirstOrDefault(p => ContainsSecret(JsonSerializer.SerializeToElement(p.GetValue(template), Strict)))?.Name;
    }

    private static bool ContainsSecret(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => SecretValue.IsMatch(value.GetString()!),
        JsonValueKind.Array => value.EnumerateArray().Any(ContainsSecret),
        JsonValueKind.Object => value.EnumerateObject().Any(p => ContainsSecret(p.Value)),
        _ => false
    };

    public void Save(EnvironmentTemplate template)
    {
        var file = UserFile(template.Id);
        if (!WellFormed(template) || Sensitive(template))
            throw new InvalidDataException("Şablon geçersiz veya gizli bilgi içeriyor.").WithText("Şablon geçersiz veya gizli bilgi içeriyor.", "Invalid template or sensitive data.");
        JsonStore.Load<EnvironmentTemplate>(file, t => WellFormed(t) && t.Id == template.Id);
        JsonStore.Write(file, template);
    }

    public void Remove(string id)
    {
        var file = UserFile(id);
        if (JsonStore.Load<EnvironmentTemplate>(file, t => WellFormed(t) && t.Id == id) != null)
            File.Move(file, file + ".removed-" + Guid.NewGuid().ToString("N"));
    }

    private static EnvironmentTemplate Read(string file)
    {
        using var stream = File.OpenRead(file);
        if (stream.Length > Limit) throw new InvalidDataException("Dosya 1 MB sınırını aşıyor.").WithText("Dosya 1 MB sınırını aşıyor.", "File exceeds 1 MB.");
        try
        {
            using var doc = JsonDocument.Parse(stream);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("schemaVersion", out var version)
                || version.ValueKind != JsonValueKind.Number || !version.TryGetInt32(out var n) || n != 1)
                throw new InvalidDataException("Şema sürümü 1 olmalı.").WithText("Şema sürümü 1 olmalı.", "Schema version must be 1.");
            var template = root.Deserialize<EnvironmentTemplate>(Strict);
            if (template == null || !WellFormed(template)) throw new JsonException();
            return template;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Şablon biçimi geçersiz.", ex)
                .WithText($"Şablon biçimi geçersiz. {ex.Path}".TrimEnd(), $"Invalid template format. {ex.Path}".TrimEnd());
        }
    }

    private List<TemplateIssue> Issues(EnvironmentTemplate template)
    {
        var issues = sandbox.Validate(template).ToList();
        if (IsBuiltIn(template.Id))
            issues.Add(new(IssueSeverity.Error, nameof(template.Id), new("Yerleşik şablon değiştirilemez.", "Built-in templates cannot be replaced.")));
        if (SensitiveSetting(template) is { } setting)
            issues.Add(new(IssueSeverity.Error, setting, new("Şablonda parola, anahtar veya oturum bilgisi olabilir.", "The template may contain a password, key or session data.")));
        return issues;
    }

    public TemplateImportPreview PreviewImport(string filePath)
    {
        var template = Read(filePath);
        var previous = builtIns.FirstOrDefault(t => t.Id == template.Id);
        bool replaces = previous != null || File.Exists(UserFile(template.Id));
        if (previous == null && replaces)
            try { previous = Read(UserFile(template.Id)); }
            catch (InvalidDataException) { } // A damaged old copy must not block the good file. Save sets it aside.
        var changes = new List<TemplateChange>();
        foreach (var property in typeof(EnvironmentTemplate).GetProperties())
        {
            string Format(EnvironmentTemplate t)
            {
                var value = JsonSerializer.SerializeToElement(property.GetValue(t), Strict);
                return value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
            }
            string? before = previous == null ? null : Format(previous);
            string after = Format(template);
            if (before != after) changes.Add(new(property.Name, before, after));
        }
        return new(template, replaces, changes, Issues(template));
    }

    public void Import(TemplateImportPreview preview)
    {
        var t = preview.Template;
        if (!preview.CanImport || !WellFormed(t) || JsonSerializer.SerializeToUtf8Bytes(t, Strict).Length > Limit
            || Issues(t).Any(i => i.Severity == IssueSeverity.Error))
            throw new InvalidDataException("Şablon doğrulanamadı.").WithText("Şablon doğrulanamadı.", "Template validation failed.");
        Save(t);
    }

    public void Export(string id, string filePath)
    {
        var template = GetAll().FirstOrDefault(t => t.Id == id) ?? throw new InvalidDataException("Şablon bulunamadı.").WithText("Şablon bulunamadı.", "Template not found.");
        if (Sensitive(template)) throw new InvalidDataException("Gizli bilgiler dışa aktarılamaz.").WithText("Gizli bilgiler dışa aktarılamaz.", "Cannot export sensitive data.");
        JsonStore.Write(filePath, template);
    }
}
