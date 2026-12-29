namespace Katvera.Core;

public enum IsolationMethod
{
    /// <summary>Separate data directory passed to an app that supports it. Not a security boundary.</summary>
    LightProfile,
    /// <summary>Windows Sandbox whose app data lives in the profile folder, so the app keeps it after closing.</summary>
    IsolatedClone,
    /// <summary>Windows Sandbox. Everything inside is discarded when the window closes.</summary>
    WindowsSandbox,
    /// <summary>Hyper-V virtual machine. Keeps everything until the user deletes it.</summary>
    PersistentVm
}

public enum CompatibilityStatus { Unknown, Unverified, Partial, Verified, Unsupported }

/// <summary>Text shown to the user, written in Turkish and English. Other languages come from the translation files.</summary>
public sealed record LocalizedText(string Tr, string En)
{
    public string For(string language) => language == "tr" ? Tr.Length > 0 ? Tr : En
        : En.Length == 0 ? Tr : language == "en" ? En : Translations.Find(language, En) ?? En;
}

public sealed record CompatibilityEntry
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    /// <summary>File names, such as "Cursor.exe". Matched case-insensitively.</summary>
    public required IReadOnlyList<string> Executables { get; init; }
    /// <summary>Install paths that may contain environment variables, such as "%LOCALAPPDATA%\\Programs\\cursor\\Cursor.exe".</summary>
    public IReadOnlyList<string> KnownPaths { get; init; } = [];
    public required CompatibilityStatus LightProfileStatus { get; init; }
    /// <summary>Launch arguments. "{profileDir}" is replaced with the profile's data directory. One element is one argument.</summary>
    public IReadOnlyList<string> LightProfileArguments { get; init; } = [];
    /// <summary>App versions on which behaviour was measured. Empty when nothing was measured.</summary>
    public IReadOnlyList<string> TestedVersions { get; init; } = [];
    /// <summary>True only when sign-in data is known to live outside the profile directory.</summary>
    public bool SharesSignIn { get; init; }
    public required LocalizedText Notes { get; init; }
    public string? SourceUrl { get; init; }
}

public sealed record CloneProfile
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string Name { get; init; }
    public required string AppName { get; init; }
    public required string ExecutablePath { get; init; }
    public required IsolationMethod Method { get; init; }
    /// <summary>"#RRGGBB".</summary>
    public string Color { get; init; } = "#FFDD00";
    /// <summary>One or two characters drawn on the profile badge.</summary>
    public string Badge { get; init; } = "";
    /// <summary>Extra launch arguments. One element is one argument.</summary>
    public IReadOnlyList<string> ExtraArguments { get; init; } = [];
    public string? CompatibilityId { get; init; }
    public string? TemplateId { get; init; }
    /// <summary>Profiles with the same group are listed and opened together. Null or empty means none.</summary>
    public string? Group { get; init; }
    /// <summary>Sandbox only. Shares one writable host folder that outlives the session.</summary>
    public bool KeepOutput { get; init; }
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.Now;
    public DateTimeOffset? LastLaunchedAt { get; init; }
}

public enum AppTheme { System, Dark, Light }

/// <summary>Known runtime ids: "dotnet-desktop-8", "dotnet-desktop-10", "webview2", "vcredist-x64".</summary>
public sealed record EnvironmentTemplate
{
    public int SchemaVersion { get; init; } = 1;
    public required string Id { get; init; }
    public required LocalizedText Name { get; init; }
    public LocalizedText Description { get; init; } = new("", "");
    public string Version { get; init; } = "1.0.0";
    public IsolationMethod Method { get; init; } = IsolationMethod.WindowsSandbox;
    public IReadOnlyList<TemplateApp> Apps { get; init; } = [];
    public IReadOnlyList<string> Dependencies { get; init; } = [];
    public IReadOnlyList<string> WindowsFeatures { get; init; } = [];
    public AppTheme Theme { get; init; } = AppTheme.System;
    /// <summary>BCP-47 tag such as "tr-TR", or null to leave unchanged.</summary>
    public string? Language { get; init; }
    public int? MemoryInMB { get; init; }
    public int? CpuCount { get; init; }
    public bool Networking { get; init; }
    public bool Clipboard { get; init; }
    public bool Camera { get; init; }
    public bool Microphone { get; init; }
    public bool VirtualGpu { get; init; }
    public IReadOnlyList<SharedFolder> SharedFolders { get; init; } = [];
    /// <summary>User preference. Windows Sandbox cannot honour it.</summary>
    public bool Persistent { get; init; }
}

/// <summary>An installer on the host, run silently inside the environment.</summary>
public sealed record TemplateApp(string Name, string InstallerPath, IReadOnlyList<string> Arguments);
public sealed record SharedFolder(string HostPath, bool ReadOnly = true);

public enum IssueSeverity { Info, Warning, Error }

/// <summary>Setting is the EnvironmentTemplate property name. Error blocks launch.</summary>
public sealed record TemplateIssue(IssueSeverity Severity, string Setting, LocalizedText Message);

/// <summary>One changed setting for the import preview. Before is null when the template is new.</summary>
public sealed record TemplateChange(string Setting, string? Before, string After);
public sealed record TemplateImportPreview(
    EnvironmentTemplate Template, bool ReplacesExisting,
    IReadOnlyList<TemplateChange> Changes, IReadOnlyList<TemplateIssue> Issues)
{
    public bool CanImport => Issues.All(i => i.Severity != IssueSeverity.Error);
}

public sealed record MethodOption(IsolationMethod Method, bool Available, bool KeepsSession, LocalizedText Reason);

/// <summary>Local, rule-based suggestion. Recommended is null when nothing can be suggested honestly.</summary>
public sealed record MethodRecommendation(
    IsolationMethod? Recommended, CompatibilityEntry? Compatibility,
    LocalizedText Reason, LocalizedText? Uncertainty, IReadOnlyList<MethodOption> Options);

public enum SandboxState { Ready, NotInstalled, UnsupportedEdition }
public sealed record SandboxAvailability(SandboxState State, LocalizedText Message);

public sealed record LaunchResult(bool Success, LocalizedText? Error = null);

/// <summary>IDs of the built-in templates that the user sees as modes.</summary>
public static class SandboxModes
{
    public const string Isolated = "minimal-windows", Normal = "normal", Shared = "paylasimli";
    public static readonly IReadOnlyList<string> All = [Isolated, Normal, Shared];
}

/// <summary>What a new sandbox contains besides Windows.</summary>
public enum SandboxStart { Ask, WithApps, Empty }

/// <summary>Installing is false while files are still being downloaded.</summary>
public sealed record PrepareProgress(int Percent, bool Installing);

public sealed record AppSettings
{
    public string Language { get; init; } = "tr";
    public string? DefaultTemplateId { get; init; }
    /// <summary>Closing the window keeps Katvera in the notification area.</summary>
    public bool Tray { get; init; }
    /// <summary>Ctrl+Alt+K opens the quick launch menu while Katvera runs.</summary>
    public bool Hotkey { get; init; }
    public bool CheckUpdates { get; init; } = true;
    /// <summary>IDs of the ready apps that every sandbox installs by itself. The value here is what a new user gets.</summary>
    public IReadOnlyList<string> ReadyApps { get; init; } =
    [
        "app-chrome", "app-firefox", "app-whatsapp", "app-telegram", "app-vlc", "app-klite", "app-notepadpp", "app-irfanview",
        "app-libreoffice", "app-pdfxchange", "app-7zip", "dotnet-desktop-10", "vcredist-x64", "vcredist-x86",
        "app-procexp", "app-autoruns", "app-tcpview", "app-procmon"
    ];
    public SandboxStart SandboxStart { get; init; }
    /// <summary>Template of a sandbox that is opened without an app.</summary>
    public string SandboxTemplateId { get; init; } = SandboxModes.Normal;
    /// <summary>Template for files from the right-click menu. Isolated, because such files are often suspicious.</summary>
    public string FileTemplateId { get; init; } = SandboxModes.Isolated;
    /// <summary>For every template that sets no memory of its own.</summary>
    public int MemoryInMB { get; init; } = 4096;
    /// <summary>What the built-in mode with shared folders shows.</summary>
    public IReadOnlyList<SharedFolder> SharedFolders { get; init; } = [];
    public DateTimeOffset? LastUpdateCheck { get; init; }
}

/// <summary>Sizes for a new virtual machine. IsoPath is the user's own Windows setup image.</summary>
public sealed record VmOptions(string IsoPath, int MemoryInMB = 4096, int DiskInGB = 80, int CpuCount = 4, bool Networking = true);
