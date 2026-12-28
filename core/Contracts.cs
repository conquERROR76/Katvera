namespace Katvera.Core;

/// <summary>All on-disk locations. Tests pass a temporary root.</summary>
public sealed class KatveraPaths(string? root = null)
{
    public string Root { get; } = Path.GetFullPath(root ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Katvera"));
    public string ProfilesFile => Path.Combine(Root, "profiles.json");
    public string SettingsFile => Path.Combine(Root, "settings.json");
    public string UserTemplates => Path.Combine(Root, "templates");
    public string SandboxRuns => Path.Combine(Root, "sandbox");
    public string ProfileData(Guid id) => Path.Combine(Root, "profiles", id.ToString("N"));
}

public interface ISettingsStore
{
    AppSettings Load();
    void Save(AppSettings settings);
}

public interface IProfileStore
{
    IReadOnlyList<CloneProfile> GetAll();
    /// <summary>Adds or replaces by Id.</summary>
    void Save(CloneProfile profile);
    /// <summary>Removes the entry. Moves its data directory to the Recycle Bin only when deleteData is true.</summary>
    void Remove(Guid id, bool deleteData);
}

public interface ICompatibilityCatalog
{
    IReadOnlyList<CompatibilityEntry> Entries { get; }
    CompatibilityEntry? FindByExecutable(string executablePath);
    /// <summary>Catalog apps found on this PC, with the resolved executable path.</summary>
    IReadOnlyList<(CompatibilityEntry Entry, string ExecutablePath)> DetectInstalled();
}

public interface IMethodAdvisor
{
    MethodRecommendation Recommend(string executablePath);
}

public interface ITemplateStore
{
    /// <summary>Built-in templates first, then the user's.</summary>
    IReadOnlyList<EnvironmentTemplate> GetAll();
    bool IsBuiltIn(string id);
    void Save(EnvironmentTemplate template);
    void Remove(string id);
    /// <summary>Reads and validates without writing anything. Throws InvalidDataException with a readable message.</summary>
    TemplateImportPreview PreviewImport(string filePath);
    void Import(TemplateImportPreview preview);
    void Export(string id, string filePath);
}

public interface ISandboxService
{
    /// <summary>Read-only check. Never changes Windows features.</summary>
    SandboxAvailability CheckAvailability();
    IReadOnlyList<TemplateIssue> Validate(EnvironmentTemplate template);
    /// <summary>Writes the .wsb file and setup script for one run and returns the .wsb path.</summary>
    string Prepare(CloneProfile? profile, EnvironmentTemplate template);
    LaunchResult Launch(string wsbPath);
}

public interface IProfileLauncher
{
    /// <summary>Never falls back to a weaker method than the profile asks for.</summary>
    LaunchResult Launch(CloneProfile profile);
    /// <summary>Ids of light profiles that currently have a running process.</summary>
    Task<IReadOnlySet<Guid>> GetRunningAsync(CancellationToken cancellationToken = default);
    /// <summary>Creates a desktop shortcut that runs Katvera with "--launch {id}". Returns its path.</summary>
    string CreateShortcut(CloneProfile profile, string katveraExecutable);
}

/// <summary>Composition root shared by the app and the tests.</summary>
public sealed partial class KatveraServices
{
    public required KatveraPaths Paths { get; init; }
    public required ISettingsStore Settings { get; init; }
    public required IProfileStore Profiles { get; init; }
    public required ICompatibilityCatalog Compatibility { get; init; }
    public required IMethodAdvisor Advisor { get; init; }
    public required ITemplateStore Templates { get; init; }
    public required ISandboxService Sandbox { get; init; }
    public required IProfileLauncher Launcher { get; init; }
}
