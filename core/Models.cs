namespace Katvera.Core;

public enum IsolationMethod
{
    /// <summary>Separate data directory passed to an app that supports it. Not a security boundary.</summary>
    LightProfile,
    /// <summary>Reserved. No backend has been chosen yet, so it is never launchable in this version.</summary>
    IsolatedClone,
    /// <summary>Windows Sandbox. Everything inside is discarded when the window closes.</summary>
    WindowsSandbox
}

public enum CompatibilityStatus { Unknown, Unverified, Partial, Verified, Unsupported }

/// <summary>Text shown to the user, in both UI languages.</summary>
public sealed record LocalizedText(string Tr, string En)
{
    public string For(string language) => language == "en" ? En : Tr;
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

public sealed record AppSettings
{
    public string Language { get; init; } = "tr";
    public string? DefaultTemplateId { get; init; }
}
