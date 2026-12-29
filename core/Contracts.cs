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
    /// <summary>Generated sandbox files. Reused on every launch, so runs do not pile up. Null is the designer's trial run.</summary>
    public string SandboxRun(Guid? id) => Path.Combine(SandboxRuns, id?.ToString("N") ?? "deneme");
    /// <summary>Installers already downloaded for sandboxes.</summary>
    public string Cache => Path.Combine(Root, "cache");
    /// <summary>Installed app folders that sandboxes open without installing anything.</summary>
    public string Ready => Path.Combine(Root, "ready");
    /// <summary>Results the user keeps. In Documents for the normal data folder, so they are easy to find.</summary>
    public string Outputs => root == null
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Katvera")
        : Path.Combine(Root, "outputs");
    /// <summary>The ID in the name keeps the folder the same after a rename.</summary>
    public string OutputFolder(CloneProfile profile)
    {
        var suffix = $"({profile.Id.ToString("N")[..8]})";
        return (Directory.Exists(Outputs) ? Directory.EnumerateDirectories(Outputs, "*" + suffix).FirstOrDefault() : null)
            ?? Path.Combine(Outputs, $"{SafeName(profile.Name)} {suffix}");
    }
    public static string SafeName(string text)
    {
        var name = string.Join("_", text.Split(Path.GetInvalidFileNameChars()));
        if (name.Length > 100) name = name[..100];
        name = name.Trim(' ', '.');
        return name.Length == 0 ? "Profil" : name;
    }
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

public sealed record ReadyApp(string Id, string Name);

public interface ISandboxService
{
    /// <summary>Read-only check. Never changes Windows features.</summary>
    SandboxAvailability CheckAvailability();
    /// <summary>True while any Windows Sandbox is open. Windows allows only one at a time.</summary>
    bool IsRunning();
    IReadOnlyList<TemplateIssue> Validate(EnvironmentTemplate template);
    /// <summary>Writes the .wsb file and setup script for one run and returns the .wsb path. Without withApps the settings decide.</summary>
    string Prepare(CloneProfile? profile, EnvironmentTemplate template, bool? withApps = null);
    LaunchResult Launch(string wsbPath);
    /// <summary>Apps that Katvera can install silently in every sandbox.</summary>
    IReadOnlyList<ReadyApp> ReadyApps { get; }
    /// <summary>False when a selected app still has to be prepared.</summary>
    bool ReadyAppsPrepared { get; }
    /// <summary>Downloads the selected apps and installs them once in a hidden sandbox. False when one is still missing.</summary>
    bool PrepareReadyApps(IProgress<PrepareProgress>? progress = null);
    /// <summary>Downloads missing or old installers to the cache. Never throws: false when something is still missing.</summary>
    bool RefreshCache(EnvironmentTemplate template, bool? withApps = null);
    /// <summary>Opens a sandbox without an app.</summary>
    LaunchResult Open(EnvironmentTemplate template, bool? withApps = null);
    /// <summary>Copies one file or folder and opens the copy in a sandbox. Programs start by themselves.</summary>
    LaunchResult OpenFile(string file, EnvironmentTemplate template, bool? withApps = null);
    /// <summary>Stops a hidden preparation, so the user's own sandbox does not wait for it. Finished apps are kept.</summary>
    void InterruptPreparation();
}

public interface IProfileLauncher
{
    /// <summary>Never falls back to a weaker method than the profile asks for.</summary>
    LaunchResult Launch(CloneProfile profile, bool? withApps = null);
    /// <summary>Ids of profiles that currently have a running process or an open sandbox.</summary>
    Task<IReadOnlySet<Guid>> GetRunningAsync(CancellationToken cancellationToken = default);
}

/// <summary>Virtual machines. Every call asks for administrator approval, because Hyper-V needs it.</summary>
public interface IVmService
{
    SandboxAvailability CheckAvailability();
    LaunchResult Create(CloneProfile profile, VmOptions options);
    /// <summary>Starts the machine when needed and opens its screen.</summary>
    LaunchResult Open(CloneProfile profile);
    LaunchResult Checkpoint(CloneProfile profile);
    /// <summary>Goes back to the newest checkpoint. Later changes are lost.</summary>
    LaunchResult Revert(CloneProfile profile);
    /// <summary>Deletes the machine and its disk for good.</summary>
    LaunchResult Delete(CloneProfile profile);
}

public interface IProfileBackup
{
    /// <summary>Writes settings and profile data to one encrypted file.</summary>
    void Export(CloneProfile profile, string file, string password);
    /// <summary>Restores as a new profile. Nothing is saved until the caller stores the result.</summary>
    CloneProfile Import(string file, string password);
}

public sealed record UpdateInfo(Version Version, string Url, string Sha256, string PageUrl);

public interface IUpdateService
{
    /// <summary>Null when this version is current or nothing is published.</summary>
    Task<UpdateInfo?> CheckAsync(Version current, CancellationToken cancellationToken = default);
    /// <summary>Downloads the setup file and checks its SHA-256. Returns its path.</summary>
    Task<string> DownloadAsync(UpdateInfo update, CancellationToken cancellationToken = default);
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
    public required IVmService Vm { get; init; }
    public required IProfileBackup Backup { get; init; }
    public required IUpdateService Updates { get; init; }
}
