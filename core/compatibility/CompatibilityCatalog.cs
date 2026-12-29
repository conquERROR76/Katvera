namespace Katvera.Core;

internal sealed class CompatibilityCatalog : ICompatibilityCatalog
{
    public IReadOnlyList<CompatibilityEntry> Entries { get; } = JsonStore.Resources<CompatibilityEntry>("compatibility").ToArray();

    public CompatibilityEntry? FindByExecutable(string executablePath) =>
        Entries.FirstOrDefault(e => e.Executables.Contains(Path.GetFileName(executablePath), StringComparer.OrdinalIgnoreCase)) ?? AppProbe.Detect(executablePath);

    public IReadOnlyList<(CompatibilityEntry Entry, string ExecutablePath)> DetectInstalled() =>
        Entries.SelectMany(e => e.KnownPaths.Select(Environment.ExpandEnvironmentVariables)
            .Where(path => Path.IsPathFullyQualified(path) && File.Exists(path))
            .Distinct(StringComparer.OrdinalIgnoreCase).Select(path => (e, path)))
            .Concat(AppProbe.StoreApps().Select(app => (Entries.FirstOrDefault(e => e.Executables.Contains(Path.GetFileName(app.Path), StringComparer.OrdinalIgnoreCase)) ?? app.Entry, app.Path)))
            .DistinctBy(pair => pair.Item2, StringComparer.OrdinalIgnoreCase).ToArray();
}
