using System.Text.Json;
using System.Text.Json.Serialization;

namespace Katvera.Core;

internal static class JsonStore
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, false) },
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false
    };

    internal static IEnumerable<T> Resources<T>(string folder) where T : class
    {
        var assembly = typeof(JsonStore).Assembly;
        foreach (string name in assembly.GetManifestResourceNames().Order(StringComparer.Ordinal))
            if (name.StartsWith(folder + "/", StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.Ordinal))
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                yield return JsonSerializer.Deserialize<T>(stream, Options) ?? throw new InvalidDataException(name);
            }
    }

    internal static T? Load<T>(string file, Func<T, bool>? valid = null) where T : class
    {
        if (!File.Exists(file)) return null;
        try
        {
            // Sharing delete lets another Katvera process replace the file while it is being read.
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var value = JsonSerializer.Deserialize<T>(stream, Options);
            if (value is null || valid?.Invoke(value) == false) throw new JsonException();
            return value;
        }
        catch (JsonException)
        {
            File.Move(file, $"{file}.corrupt-{DateTime.UtcNow:yyyyMMddHHmmssfffffff}");
            return null;
        }
    }

    internal static void Write<T>(string file, T value)
    {
        file = Path.GetFullPath(file);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(stream, value, Options);
                stream.Flush(true);
            }
            File.Move(temp, file, true);
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }
}

internal sealed class SettingsStore(KatveraPaths paths) : ISettingsStore
{
    public AppSettings Load() => JsonStore.Load<AppSettings>(paths.SettingsFile) ?? new();

    public void Save(AppSettings settings)
    {
        Load();
        JsonStore.Write(paths.SettingsFile, settings);
    }
}
