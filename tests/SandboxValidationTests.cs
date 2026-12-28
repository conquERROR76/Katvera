using Katvera.Core;

namespace Katvera.Tests;

public sealed class SandboxValidationTests
{
    private static EnvironmentTemplate CleanTemplate() => new()
    {
        SchemaVersion = 1,
        Id = "clean-test",
        Name = new("Temiz", "Clean"),
        Method = IsolationMethod.WindowsSandbox,
        MemoryInMB = 4096,
        Networking = false,
        Clipboard = false,
        Camera = false,
        Microphone = false,
        VirtualGpu = false
    };

    [Fact]
    public void Validate_CleanMinimalTemplate_HasNoIssues()
    {
        using var ws = new TestWorkspace();
        var issues = ws.Services.Sandbox.Validate(CleanTemplate());
        Assert.Empty(issues);
    }

    [Fact]
    public void Validate_SafeReadOnlySharedFolder_HasNoIssues()
    {
        using var ws = new TestWorkspace();
        var safeDir = ws.CreateSiblingDir("safe-shared");
        var template = CleanTemplate() with { SharedFolders = [new SharedFolder(safeDir, ReadOnly: true)] };

        var issues = ws.Services.Sandbox.Validate(template);
        Assert.Empty(issues);
    }

    [Theory]
    [InlineData(IsolationMethod.LightProfile)]
    [InlineData(IsolationMethod.IsolatedClone)]
    public void Validate_NonSandboxMethod_ProducesError(IsolationMethod method)
    {
        using var ws = new TestWorkspace();
        var template = CleanTemplate() with { Method = method };

        var issues = ws.Services.Sandbox.Validate(template);

        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.Method));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public void Validate_UnsupportedSchemaVersion_ProducesError(int schemaVersion)
    {
        using var ws = new TestWorkspace();
        var template = CleanTemplate() with { SchemaVersion = schemaVersion };

        var issues = ws.Services.Sandbox.Validate(template);

        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.SchemaVersion));
    }

    [Fact]
    public void Validate_DependencyWithoutNetworking_ProducesError()
    {
        using var ws = new TestWorkspace();
        var template = CleanTemplate() with
        {
            Networking = false,
            Dependencies = ["dotnet-desktop-10"]
        };

        var issues = ws.Services.Sandbox.Validate(template);

        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.Networking));
    }

    [Fact]
    public void Validate_UnknownDependency_ProducesError()
    {
        using var ws = new TestWorkspace();
        var template = CleanTemplate() with
        {
            Networking = true,
            Dependencies = ["mystery-runtime-99"]
        };

        var issues = ws.Services.Sandbox.Validate(template);

        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.Dependencies));
    }

    [Fact]
    public void Validate_DuplicateDependency_ProducesError()
    {
        using var ws = new TestWorkspace();
        var template = CleanTemplate() with
        {
            Networking = true,
            Dependencies = ["webview2", "webview2"]
        };

        var issues = ws.Services.Sandbox.Validate(template);

        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.Dependencies));
    }

    [Fact]
    public void Validate_ProtectedAndInvalidSharedFolders_AllProduceErrors()
    {
        using var ws = new TestWorkspace();
        var katveraSubfolder = Path.Combine(ws.Root, "profiles");
        Directory.CreateDirectory(katveraSubfolder);

        var windowsDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var windowsSubfolder = Path.Combine(windowsDir, "System32");
        var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var usersParent = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(userProfile))!;
        var programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var programFilesX86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var driveRoot = Path.GetPathRoot(windowsDir)!; // e.g. C:\
        var missingPath = Path.Combine(ws.BaseDir, "does-not-exist");

        string[] disallowedPaths =
        [
            driveRoot,
            usersParent,
            userProfile,
            windowsDir,
            windowsSubfolder,
            programFiles,
            programFilesX86,
            ws.Root,
            katveraSubfolder,
            ws.BaseDir, // parent of Katvera root would expose Katvera root
            @"relative\subfolder",
            ".",
            missingPath,
            @"\\localhost\c$\temp"
        ];

        foreach (var path in disallowedPaths)
        {
            if (string.IsNullOrWhiteSpace(path)) continue;
            var template = CleanTemplate() with { SharedFolders = [new SharedFolder(path, ReadOnly: true)] };
            var issues = ws.Services.Sandbox.Validate(template);

            Assert.True(
                issues.Any(i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.SharedFolders)),
                $"Expected SharedFolders Error for disallowed path: '{path}'");
        }
    }

    [Fact]
    public void Validate_DuplicateSharedFolders_ProducesError()
    {
        using var ws = new TestWorkspace();
        var safeDir = ws.CreateSiblingDir("dup-shared");
        var template = CleanTemplate() with
        {
            SharedFolders =
            [
                new SharedFolder(safeDir, ReadOnly: true),
                new SharedFolder(safeDir + Path.DirectorySeparatorChar, ReadOnly: true)
            ]
        };

        var issues = ws.Services.Sandbox.Validate(template);

        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.SharedFolders));
    }

    [Fact]
    public void Validate_AppErrors_MissingRelativeUnsafeDuplicateDependencyConflictAndHttpWithoutNet()
    {
        using var ws = new TestWorkspace();
        var validInstaller = ws.CreateSiblingFile("inst", "setup.exe");
        var unsafeInstaller = Path.Combine(ws.Root, "inside-root.exe");
        File.WriteAllText(unsafeInstaller, "x");
        var vcRedistFile = ws.CreateSiblingFile("inst2", "VC_redist.x64.exe");

        // Missing installer
        var missingIssues = ws.Services.Sandbox.Validate(CleanTemplate() with
        {
            Apps = [new TemplateApp("Missing", Path.Combine(ws.BaseDir, "inst", "nope.exe"), [])]
        });
        Assert.Contains(missingIssues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.Apps));

        // Relative installer path
        var relativeIssues = ws.Services.Sandbox.Validate(CleanTemplate() with
        {
            Apps = [new TemplateApp("Rel", @"inst\setup.exe", [])]
        });
        Assert.Contains(relativeIssues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.Apps));

        // Installer inside Katvera root (unsafe folder)
        var unsafeIssues = ws.Services.Sandbox.Validate(CleanTemplate() with
        {
            Apps = [new TemplateApp("Unsafe", unsafeInstaller, [])]
        });
        Assert.Contains(unsafeIssues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.Apps));

        // Duplicate installer
        var dupIssues = ws.Services.Sandbox.Validate(CleanTemplate() with
        {
            Apps =
            [
                new TemplateApp("One", validInstaller, []),
                new TemplateApp("Two", validInstaller, [])
            ]
        });
        Assert.Contains(dupIssues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.Apps));

        // App name conflicts with dependency ID
        var conflictByName = ws.Services.Sandbox.Validate(CleanTemplate() with
        {
            Networking = true,
            Dependencies = ["vcredist-x64"],
            Apps = [new TemplateApp("vcredist-x64", validInstaller, [])]
        });
        Assert.Contains(conflictByName, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.Apps));

        // App file name conflicts with dependency download file
        var conflictByFile = ws.Services.Sandbox.Validate(CleanTemplate() with
        {
            Networking = true,
            Dependencies = ["vcredist-x64"],
            Apps = [new TemplateApp("Visual C++", vcRedistFile, [])]
        });
        Assert.Contains(conflictByFile, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.Apps));

        // HTTP URL installer without networking
        var httpNoNet = ws.Services.Sandbox.Validate(CleanTemplate() with
        {
            Networking = false,
            Apps = [new TemplateApp("Remote", "https://example.com/setup.exe", [])]
        });
        Assert.Contains(httpNoNet, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.Networking));
    }

    [Fact]
    public void Validate_DuplicateWindowsFeatures_ProducesError()
    {
        using var ws = new TestWorkspace();
        var template = CleanTemplate() with
        {
            WindowsFeatures = ["Containers", "containers"]
        };

        var issues = ws.Services.Sandbox.Validate(template);

        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.WindowsFeatures));
    }

    [Fact]
    public void Validate_EveryWarningCase_ProducesExpectedWarningWithoutError()
    {
        using var ws = new TestWorkspace();
        var writableDir = ws.CreateSiblingDir("writable-shared");
        var installer = ws.CreateSiblingFile("installer-only", "app-setup.exe");

        var template = CleanTemplate() with
        {
            SharedFolders = [new SharedFolder(writableDir, ReadOnly: false)],
            Apps = [new TemplateApp("MyApp", installer, ["/S"])],
            Persistent = true,
            CpuCount = 4,
            WindowsFeatures = ["Microsoft-Windows-Subsystem-Linux"],
            Language = "tr-TR",
            MemoryInMB = 1024,
            Networking = true,
            Clipboard = true,
            Camera = true,
            Microphone = true
        };

        var issues = ws.Services.Sandbox.Validate(template);

        Assert.DoesNotContain(issues, i => i.Severity == IssueSeverity.Error);

        string[] expectedWarningSettings =
        [
            nameof(EnvironmentTemplate.SharedFolders),
            nameof(EnvironmentTemplate.Apps),
            nameof(EnvironmentTemplate.Persistent),
            nameof(EnvironmentTemplate.CpuCount),
            nameof(EnvironmentTemplate.WindowsFeatures),
            nameof(EnvironmentTemplate.Language),
            nameof(EnvironmentTemplate.MemoryInMB),
            nameof(EnvironmentTemplate.Networking),
            nameof(EnvironmentTemplate.Clipboard),
            nameof(EnvironmentTemplate.Camera),
            nameof(EnvironmentTemplate.Microphone)
        ];

        foreach (var setting in expectedWarningSettings)
        {
            Assert.Contains(issues, i => i.Severity == IssueSeverity.Warning && i.Setting == setting);
        }
    }
}
