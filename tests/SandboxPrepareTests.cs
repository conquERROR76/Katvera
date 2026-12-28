using System.Diagnostics;
using System.Text.Json;
using System.Xml.Linq;
using Katvera.Core;

namespace Katvera.Tests;

public sealed class SandboxPrepareTests
{
    private static EnvironmentTemplate CleanTemplate() => new()
    {
        SchemaVersion = 1,
        Id = "prepare-test",
        Name = new("Hazırlık", "Prepare"),
        Method = IsolationMethod.WindowsSandbox,
        Theme = AppTheme.Dark,
        MemoryInMB = 4096
    };

    [Fact]
    public void Prepare_MinimalWindows_AllTogglesExplicitAndDisabled_SetupMappedReadOnly()
    {
        using var ws = new TestWorkspace();
        var minimal = ws.Services.Templates.GetAll().Single(t => t.Id == "minimal-windows");

        var wsbPath = ws.Services.Sandbox.Prepare(profile: null, minimal);
        Assert.True(File.Exists(wsbPath));

        var doc = XDocument.Load(wsbPath);
        var config = doc.Root;
        Assert.NotNull(config);
        Assert.Equal("Configuration", config.Name.LocalName);

        Assert.Equal("Disable", config.Element("vGPU")?.Value);
        Assert.Equal("Disable", config.Element("Networking")?.Value);
        Assert.Equal("Disable", config.Element("AudioInput")?.Value);
        Assert.Equal("Disable", config.Element("VideoInput")?.Value);
        Assert.Equal("Disable", config.Element("ClipboardRedirection")?.Value);
        Assert.Equal("Disable", config.Element("PrinterRedirection")?.Value);
        Assert.Equal("4096", config.Element("MemoryInMB")?.Value);

        var logonCommand = config.Element("LogonCommand")?.Element("Command")?.Value;
        Assert.NotNull(logonCommand);
        Assert.Contains(@"C:\Katvera\Setup\setup.ps1", logonCommand);

        var mappedFolders = config.Element("MappedFolders")?.Elements("MappedFolder").ToList();
        Assert.NotNull(mappedFolders);
        var setupMapping = Assert.Single(mappedFolders);
        Assert.Equal(@"C:\Katvera\Setup", setupMapping.Element("SandboxFolder")?.Value);
        Assert.Equal("true", setupMapping.Element("ReadOnly")?.Value, ignoreCase: true);
    }

    [Fact]
    public void Prepare_GelistiriciBuiltInTemplate_MatchesExpectedTogglesMemoryAndDependencies()
    {
        using var ws = new TestWorkspace();
        var dev = ws.Services.Templates.GetAll().Single(t => t.Id == "gelistirici");

        var wsbPath = ws.Services.Sandbox.Prepare(profile: null, dev);
        var config = XDocument.Load(wsbPath).Root!;

        Assert.Equal("Enable", config.Element("vGPU")?.Value);
        Assert.Equal("Enable", config.Element("Networking")?.Value);
        Assert.Equal("Enable", config.Element("ClipboardRedirection")?.Value);
        Assert.Equal("Disable", config.Element("AudioInput")?.Value);
        Assert.Equal("Disable", config.Element("VideoInput")?.Value);
        Assert.Equal("Disable", config.Element("PrinterRedirection")?.Value);
        Assert.Equal("8192", config.Element("MemoryInMB")?.Value);

        var setupJsonPath = Path.Combine(Path.GetDirectoryName(wsbPath)!, "Setup", "setup.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(setupJsonPath));
        var deps = doc.RootElement.GetProperty("dependencies").EnumerateArray().ToList();
        Assert.Equal(3, deps.Count);
    }

    [Fact]
    public void Prepare_EnabledToggles_AreExplicitlyEnabled_PrinterRemainsDisabled()
    {
        using var ws = new TestWorkspace();
        var template = CleanTemplate() with
        {
            VirtualGpu = true,
            Networking = true,
            Microphone = true,
            Camera = true,
            Clipboard = true
        };

        var wsbPath = ws.Services.Sandbox.Prepare(profile: null, template);
        var config = XDocument.Load(wsbPath).Root!;

        Assert.Equal("Enable", config.Element("vGPU")?.Value);
        Assert.Equal("Enable", config.Element("Networking")?.Value);
        Assert.Equal("Enable", config.Element("AudioInput")?.Value);
        Assert.Equal("Enable", config.Element("VideoInput")?.Value);
        Assert.Equal("Enable", config.Element("ClipboardRedirection")?.Value);
        Assert.Equal("Disable", config.Element("PrinterRedirection")?.Value);
    }

    [Fact]
    public void Prepare_SharedFolders_ReadOnlyByDefault_AndHonoursExplicitWritable()
    {
        using var ws = new TestWorkspace();
        var defaultRoDir = ws.CreateSiblingDir("shared-default-ro");
        var explicitRwDir = ws.CreateSiblingDir("shared-explicit-rw");

        var template = CleanTemplate() with
        {
            SharedFolders =
            [
                new SharedFolder(defaultRoDir),
                new SharedFolder(explicitRwDir, ReadOnly: false)
            ]
        };

        var wsbPath = ws.Services.Sandbox.Prepare(profile: null, template);
        var mappings = XDocument.Load(wsbPath).Root!
            .Element("MappedFolders")!
            .Elements("MappedFolder")
            .ToList();

        var roMap = Assert.Single(mappings, m => string.Equals(m.Element("HostFolder")?.Value, Path.GetFullPath(defaultRoDir), StringComparison.OrdinalIgnoreCase));
        Assert.Equal("true", roMap.Element("ReadOnly")?.Value, ignoreCase: true);

        var rwMap = Assert.Single(mappings, m => string.Equals(m.Element("HostFolder")?.Value, Path.GetFullPath(explicitRwDir), StringComparison.OrdinalIgnoreCase));
        Assert.Equal("false", rwMap.Element("ReadOnly")?.Value, ignoreCase: true);
    }

    [Fact]
    public void Prepare_SpecialCharactersInFoldersAndArguments_SurviveWsbAndSetupJson()
    {
        using var ws = new TestWorkspace();
        // NTFS forbids '<' in directory names, so folder names test &, ', Turkish letters, and spaces,
        // while arguments test &, <, ', quotes, Turkish letters, spaces, and trailing backslashes.
        var specialSharedDir = ws.CreateSiblingDir("Özel & 'Türkçe' Klasör ğüşöçı İĞÜŞÖÇ");
        var specialInstaller = ws.CreateSiblingFile("Kurulum & 'ŞĞÜÖÇİ' Klasörü", "setup & 'test'.exe");
        var specialAppExe = ws.CreateSiblingFile("Uygulama & 'ğüşöçı'", "app.exe");

        var appArgs = new[] { "/S", "a & b < c 'd' ğüşöçı İĞÜŞÖÇ", "with spaces", @"C:\dir\" };
        var profileArgs = new[] { "--title=Özel & <test> 'çğıöşü'", "quoted \"value\"" };

        var template = CleanTemplate() with
        {
            SharedFolders = [new SharedFolder(specialSharedDir)],
            Apps = [new TemplateApp("Özel & <Kurulum>", specialInstaller, appArgs)]
        };
        var profile = new CloneProfile
        {
            Name = "Özel Profil",
            AppName = "App",
            ExecutablePath = specialAppExe,
            Method = IsolationMethod.WindowsSandbox,
            ExtraArguments = profileArgs
        };

        var wsbPath = ws.Services.Sandbox.Prepare(profile, template);
        var config = XDocument.Load(wsbPath).Root!;
        var hostFolders = config.Element("MappedFolders")!
            .Elements("MappedFolder")
            .Select(m => m.Element("HostFolder")!.Value)
            .ToList();

        Assert.Contains(Path.GetFullPath(specialSharedDir), hostFolders, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(Path.GetDirectoryName(Path.GetFullPath(specialInstaller))!, hostFolders, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(Path.GetDirectoryName(Path.GetFullPath(specialAppExe))!, hostFolders, StringComparer.OrdinalIgnoreCase);

        var setupJsonPath = Path.Combine(Path.GetDirectoryName(wsbPath)!, "Setup", "setup.json");
        using var setupDoc = JsonDocument.Parse(File.ReadAllText(setupJsonPath));
        var root = setupDoc.RootElement;

        var appEl = root.GetProperty("apps")[0];
        Assert.Equal("Özel & <Kurulum>", appEl.GetProperty("name").GetString());
        Assert.EndsWith("setup & 'test'.exe", appEl.GetProperty("file").GetString());
        var parsedAppArgs = appEl.GetProperty("arguments").GetString()!;
        Assert.Contains("a & b < c 'd' ğüşöçı İĞÜŞÖÇ", parsedAppArgs);
        Assert.Contains("\"with spaces\"", parsedAppArgs);
        Assert.Contains(@"C:\dir\\", parsedAppArgs);

        var profileEl = root.GetProperty("profile");
        Assert.Equal(@"C:\Katvera\App\app.exe", profileEl.GetProperty("file").GetString());
        var parsedProfileArgs = profileEl.GetProperty("arguments").GetString()!;
        Assert.Contains("--title=Özel & <test> 'çğıöşü'", parsedProfileArgs);
        Assert.Contains("quoted \\\"value\\\"", parsedProfileArgs);
    }

    [Fact]
    public void Prepare_SetupJsonContents_IncludesThemeDependenciesAppsAndProfile()
    {
        using var ws = new TestWorkspace();
        var installer = ws.CreateSiblingFile("inst-single", "tool.msi");
        var appExe = ws.CreateSiblingFile("app-dir", "MyTool.exe");

        var template = CleanTemplate() with
        {
            Theme = AppTheme.Light,
            Networking = true,
            Dependencies = ["dotnet-desktop-10", "webview2", "vcredist-x64"],
            Apps = [new TemplateApp("Tool", installer, ["/qn"])]
        };
        var profile = new CloneProfile
        {
            Name = "P",
            AppName = "MyTool",
            ExecutablePath = appExe,
            Method = IsolationMethod.WindowsSandbox,
            ExtraArguments = ["--flag"]
        };

        var wsbPath = ws.Services.Sandbox.Prepare(profile, template);
        var setupJsonPath = Path.Combine(Path.GetDirectoryName(wsbPath)!, "Setup", "setup.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(setupJsonPath));
        var root = doc.RootElement;

        Assert.Equal("light", root.GetProperty("theme").GetString());

        var deps = root.GetProperty("dependencies").EnumerateArray().ToList();
        Assert.Equal(3, deps.Count);
        Assert.Contains(deps, d => d.GetProperty("file").GetString() == "windowsdesktop-runtime-10-win-x64.exe");
        Assert.Contains(deps, d => d.GetProperty("file").GetString() == "MicrosoftEdgeWebview2Setup.exe");
        Assert.Contains(deps, d => d.GetProperty("file").GetString() == "VC_redist.x64.exe");
        Assert.All(deps, d =>
        {
            Assert.StartsWith("https://", d.GetProperty("url").GetString());
            Assert.False(string.IsNullOrWhiteSpace(d.GetProperty("arguments").GetString()));
        });

        var app = Assert.Single(root.GetProperty("apps").EnumerateArray());
        Assert.Equal("Tool", app.GetProperty("name").GetString());
        Assert.Equal(@"C:\Katvera\Installers\0\tool.msi", app.GetProperty("file").GetString());
        Assert.Equal("\"/qn\"", app.GetProperty("arguments").GetString());

        var prof = root.GetProperty("profile");
        Assert.Equal(@"C:\Katvera\App\MyTool.exe", prof.GetProperty("file").GetString());
        Assert.Equal("\"--flag\"", prof.GetProperty("arguments").GetString());

        // When profile is null, setup.json profile property is null.
        var wsbNoProfile = ws.Services.Sandbox.Prepare(null, template);
        using var docNoProfile = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(wsbNoProfile)!, "Setup", "setup.json")));
        Assert.Equal(JsonValueKind.Null, docNoProfile.RootElement.GetProperty("profile").ValueKind);
    }

    [Fact]
    public void Prepare_TwoInstallersInOneFolder_ProduceOneMapping()
    {
        using var ws = new TestWorkspace();
        var inst1 = ws.CreateSiblingFile("shared-installers", "first.exe");
        var inst2 = ws.CreateSiblingFile("shared-installers", "second.exe");
        var expectedHostFolder = Path.GetDirectoryName(Path.GetFullPath(inst1))!;

        var template = CleanTemplate() with
        {
            Apps =
            [
                new TemplateApp("First", inst1, ["/S"]),
                new TemplateApp("Second", inst2, ["/quiet"])
            ]
        };

        var wsbPath = ws.Services.Sandbox.Prepare(profile: null, template);
        var mappings = XDocument.Load(wsbPath).Root!
            .Element("MappedFolders")!
            .Elements("MappedFolder")
            .ToList();

        var installerMappings = mappings
            .Where(m => string.Equals(m.Element("HostFolder")?.Value, expectedHostFolder, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var singleMapping = Assert.Single(installerMappings);
        Assert.Equal(@"C:\Katvera\Installers\0", singleMapping.Element("SandboxFolder")?.Value);
        Assert.Equal("true", singleMapping.Element("ReadOnly")?.Value, ignoreCase: true);

        var setupJsonPath = Path.Combine(Path.GetDirectoryName(wsbPath)!, "Setup", "setup.json");
        using var doc = JsonDocument.Parse(File.ReadAllText(setupJsonPath));
        var apps = doc.RootElement.GetProperty("apps").EnumerateArray().ToList();
        Assert.Equal(2, apps.Count);
        Assert.Equal(@"C:\Katvera\Installers\0\first.exe", apps[0].GetProperty("file").GetString());
        Assert.Equal(@"C:\Katvera\Installers\0\second.exe", apps[1].GetProperty("file").GetString());
    }

    [Theory]
    [InlineData(0, 2048)]
    [InlineData(512, 2048)]
    [InlineData(2047, 2048)]
    [InlineData(2048, 2048)]
    [InlineData(null, 4096)]
    [InlineData(8192, 8192)]
    public void Prepare_MemoryFloor_Is2048_AndNullDefaultsTo4096(int? requestedMb, int expectedMb)
    {
        using var ws = new TestWorkspace();
        var template = CleanTemplate() with { MemoryInMB = requestedMb };

        var wsbPath = ws.Services.Sandbox.Prepare(profile: null, template);
        var memory = XDocument.Load(wsbPath).Root!.Element("MemoryInMB")!.Value;

        Assert.Equal(expectedMb.ToString(), memory);
    }

    [Fact]
    public void Prepare_ThrowsOnValidationError_AndOnInvalidProfileExecutable()
    {
        using var ws = new TestWorkspace();

        var badDep = CleanTemplate() with { Networking = false, Dependencies = ["dotnet-desktop-10"] };
        Assert.Throws<InvalidOperationException>(() => ws.Services.Sandbox.Prepare(null, badDep));

        var badFolder = CleanTemplate() with { SharedFolders = [new SharedFolder(@"C:\")] };
        Assert.Throws<InvalidOperationException>(() => ws.Services.Sandbox.Prepare(null, badFolder));

        var badMethod = CleanTemplate() with { Method = IsolationMethod.LightProfile };
        Assert.Throws<InvalidOperationException>(() => ws.Services.Sandbox.Prepare(null, badMethod));

        var missingExeProfile = new CloneProfile
        {
            Name = "Missing",
            AppName = "App",
            ExecutablePath = Path.Combine(ws.BaseDir, "missing.exe"),
            Method = IsolationMethod.WindowsSandbox
        };
        Assert.Throws<InvalidOperationException>(() => ws.Services.Sandbox.Prepare(missingExeProfile, CleanTemplate()));

        var unsafeExeProfile = new CloneProfile
        {
            Name = "Unsafe",
            AppName = "Notepad",
            ExecutablePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "notepad.exe"),
            Method = IsolationMethod.WindowsSandbox
        };
        Assert.Throws<InvalidOperationException>(() => ws.Services.Sandbox.Prepare(unsafeExeProfile, CleanTemplate()));
    }

    [Fact]
    public void Prepare_SetupPs1_ParsesCleanlyWithWindowsPowerShell_WithoutExecuting()
    {
        using var ws = new TestWorkspace();
        var minimal = ws.Services.Templates.GetAll().Single(t => t.Id == "minimal-windows");
        var wsbPath = ws.Services.Sandbox.Prepare(profile: null, minimal);
        var scriptPath = Path.Combine(Path.GetDirectoryName(wsbPath)!, "Setup", "setup.ps1");
        Assert.True(File.Exists(scriptPath));

        var psi = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        psi.Environment["KATVERA_PARSE_SCRIPT"] = scriptPath;
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-Command");
        psi.ArgumentList.Add(
            "$tokens = $null; $errors = $null; " +
            "[void][System.Management.Automation.Language.Parser]::ParseFile($env:KATVERA_PARSE_SCRIPT, [ref]$tokens, [ref]$errors); " +
            "if ($errors.Count -gt 0) { $errors | ForEach-Object { Write-Error $_.ToString() }; exit 1 }; " +
            "if ($tokens.Count -le 0) { Write-Error 'No tokens parsed'; exit 2 }; " +
            "Write-Output \"TOKENS=$($tokens.Count)\"");

        using var process = Process.Start(psi)!;
        var stdout = process.StandardOutput.ReadToEnd();
        var stderr = process.StandardError.ReadToEnd();
        Assert.True(process.WaitForExit(15_000), "powershell.exe syntax check timed out.");

        Assert.True(process.ExitCode == 0, $"PowerShell parse failed (exit {process.ExitCode}): {stderr}\n{stdout}");
        Assert.Contains("TOKENS=", stdout);
    }
}
