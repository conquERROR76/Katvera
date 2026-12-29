using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using Katvera.Core;

namespace Katvera.Tests;

public sealed class FeatureTests
{
    private const string Password = "uzun-parola-1";

    private static CloneProfile Profile(string exe, IsolationMethod method = IsolationMethod.LightProfile) =>
        new() { Name = "İş: hesap", AppName = "App", ExecutablePath = exe, Method = method };

    private static (CloneProfile Profile, string File) Export(TestWorkspace ws, byte[] big)
    {
        var profile = Profile(ws.CreateSiblingFile("app", "a.exe")) with { Group = "İş", ExtraArguments = ["--x"] };
        ws.Services.Profiles.Save(profile);
        var data = ws.Services.Paths.ProfileData(profile.Id);
        Directory.CreateDirectory(Path.Combine(data, "Default", "Cache"));
        File.WriteAllText(Path.Combine(data, "Default", "Cookies"), "gizli-oturum");
        File.WriteAllText(Path.Combine(data, "Default", "Cache", "x"), "cache");
        File.WriteAllBytes(Path.Combine(data, "büyük.bin"), big);
        File.WriteAllText(Path.Combine(data, "boş.txt"), "");
        var file = Path.Combine(ws.BaseDir, "a.katvera");
        ws.Services.Backup.Export(profile, file, Password);
        return (profile, file);
    }

    private static byte[] Big()
    {
        var data = new byte[3 * 1024 * 1024 + 17];
        new Random(1).NextBytes(data);
        return data;
    }

    [Fact]
    public void Backup_RoundTrips_AsNewProfile_WithoutCache()
    {
        using var ws = new TestWorkspace();
        var big = Big();
        var (profile, file) = Export(ws, big);

        var restored = ws.Services.Backup.Import(file, Password);
        var data = ws.Services.Paths.ProfileData(restored.Id);

        Assert.NotEqual(profile.Id, restored.Id);
        Assert.Equal((profile.Name, profile.Group, "--x"), (restored.Name, restored.Group, Assert.Single(restored.ExtraArguments)));
        Assert.Equal("gizli-oturum", File.ReadAllText(Path.Combine(data, "Default", "Cookies")));
        Assert.Equal(big, File.ReadAllBytes(Path.Combine(data, "büyük.bin")));
        Assert.Equal(0, new FileInfo(Path.Combine(data, "boş.txt")).Length);
        Assert.False(Directory.Exists(Path.Combine(data, "Default", "Cache")));
        Assert.Single(ws.Services.Profiles.GetAll());
        Assert.DoesNotContain("gizli-oturum", Encoding.UTF8.GetString(File.ReadAllBytes(file)));
    }

    [Fact]
    public void Backup_RejectsWrongPasswordAndDamage_AndLeavesNothingBehind()
    {
        using var ws = new TestWorkspace();
        var (profile, file) = Export(ws, Big());
        var good = File.ReadAllBytes(file);
        void Rejected(byte[] bytes, string password = Password)
        {
            File.WriteAllBytes(file, bytes);
            Assert.Throws<InvalidDataException>(() => ws.Services.Backup.Import(file, password));
            var left = Assert.Single(Directory.GetDirectories(Path.Combine(ws.Root, "profiles")));
            Assert.Equal(ws.Services.Paths.ProfileData(profile.Id), left);
        }

        Rejected(good, "baska-parola-2");
        Rejected(good[..^1]);
        Rejected(good[..(good.Length / 2)]);
        Rejected([.. good, 0]);
        var flipped = good.ToArray();
        flipped[good.Length / 2] ^= 1;
        Rejected(flipped);
        // The last chunk is missing, but the file ends exactly at a chunk border.
        Rejected(good[..(24 + 21 + (1 << 20))]);
        Rejected([]);
    }

    [Fact]
    public void Backup_NeedsLongPassword()
    {
        using var ws = new TestWorkspace();
        Assert.Throws<ArgumentException>(() => ws.Services.Backup.Export(Profile("x"), Path.Combine(ws.BaseDir, "x"), "kisa"));
    }

    [Fact]
    public void OutputFolder_IsWritable_OnlyWhenAsked_AndSurvivesRename()
    {
        using var ws = new TestWorkspace();
        var template = new EnvironmentTemplate { Id = "t", Name = new("T", "T") };
        var profile = Profile(ws.CreateSiblingFile("app", "a.exe"), IsolationMethod.WindowsSandbox);
        XElement[] Writable(CloneProfile p) => XDocument.Load(ws.Services.Sandbox.Prepare(p, template)).Descendants("MappedFolder")
            .Where(f => f.Element("ReadOnly")!.Value == "false").ToArray();

        Assert.Empty(Writable(profile));
        var host = Assert.Single(Writable(profile with { KeepOutput = true })).Element("HostFolder")!.Value;
        Assert.True(Directory.Exists(host));
        Assert.Equal(host, Assert.Single(Writable(profile with { KeepOutput = true, Name = "Yeni ad" })).Element("HostFolder")!.Value);
    }

    [Fact]
    public void Cache_IsMappedReadOnly_OnlyForTemplatesThatInstall()
    {
        using var ws = new TestWorkspace();
        Directory.CreateDirectory(ws.Services.Paths.Cache);
        var template = new EnvironmentTemplate { Id = "t", Name = new("T", "T") };
        XElement[] Mapped(EnvironmentTemplate t) => XDocument.Load(ws.Services.Sandbox.Prepare(null, t)).Descendants("MappedFolder")
            .Where(f => f.Element("SandboxFolder")!.Value == @"C:\Katvera\Cache").ToArray();

        Assert.Empty(Mapped(template));
        Assert.Equal("true", Assert.Single(Mapped(template with { Networking = true, Dependencies = ["vcredist-x64"] })).Element("ReadOnly")!.Value);
    }

    private static System.Text.Json.JsonElement Setup(string wsb)
    {
        using var setup = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(wsb)!, "Setup", "setup.json")));
        return setup.RootElement.Clone();
    }

    private static readonly EnvironmentTemplate Plain = new() { Id = "t", Name = new("T", "T") };

    private static void MakeReady(TestWorkspace ws, string id, string program)
    {
        var file = Path.Combine(ws.Services.Paths.Ready, id, program);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "x");
    }

    [Fact]
    public void DefaultApps_AreAllKnown_AndMissingOnesDoNotDelayTheSandbox()
    {
        using var ws = new TestWorkspace();
        var known = ws.Services.Sandbox.ReadyApps.Select(a => a.Id).ToArray();
        Assert.All(new AppSettings().ReadyApps, id => Assert.Contains(id, known));
        if (!SandboxService.CanPrepare) return;
        Assert.Empty(Setup(ws.Services.Sandbox.Prepare(null, Plain)).GetProperty("dependencies").EnumerateArray());
        Assert.True(ws.Services.Sandbox.RefreshCache(Plain));
    }

    [Theory]
    [InlineData(SandboxStart.Ask, null, true)]
    [InlineData(SandboxStart.WithApps, null, true)]
    [InlineData(SandboxStart.Empty, null, false)]
    [InlineData(SandboxStart.Empty, true, true)]
    [InlineData(SandboxStart.WithApps, false, false)]
    public void EmptySandbox_GetsNoReadyApps(SandboxStart start, bool? choice, bool expected)
    {
        using var ws = new TestWorkspace();
        ws.Services.Settings.Save(new() { SandboxStart = start });
        MakeReady(ws, "app-7zip", "7zFM.exe");
        var wsb = ws.Services.Sandbox.Prepare(null, Plain, choice);
        Assert.Equal(expected, Setup(wsb).GetProperty("ready").EnumerateArray().Any(a => a.GetProperty("id").GetString() == "app-7zip"));
        Assert.Equal(expected, XDocument.Load(wsb).Descendants("SandboxFolder").Any(f => f.Value == @"C:\Katvera\Ready\app-7zip"));
    }

    [Fact]
    public void FileTypes_BelongToOneAppEach()
    {
        using var ws = new TestWorkspace();
        foreach (var (id, program) in new[] { ("app-7zip", "7zFM.exe"), ("app-vlc", "vlc.exe"), ("app-klite", @"MPC-HC64\mpc-hc64.exe"), ("app-notepadpp", "notepad++.exe"),
            ("app-irfanview", "i_view64.exe"), ("app-libreoffice", @"program\soffice.exe"), ("app-pdfxchange", "PDFXEdit.exe") }) MakeReady(ws, id, program);
        var types = Setup(ws.Services.Sandbox.Prepare(null, Plain)).GetProperty("ready").EnumerateArray()
            .SelectMany(a => a.GetProperty("types").EnumerateArray()).Select(t => t.GetString()!).ToArray();
        Assert.Equal(types.Length, types.Distinct().Count());
        Assert.All(new[] { "zip", "docx", "pdf", "mp4", "txt", "png" }, t => Assert.Contains(t, types));
        // Double click must still run programs and scripts as Windows does.
        Assert.DoesNotContain(types, t => t is "exe" or "msi" or "bat" or "js" or "vbs" or "ps1");
    }

    [Fact]
    public void Latest_PicksHighestVersion_AndChecksum()
    {
        var versions = new SandboxService.Latest("", @"href=""(\d[\d.]+)/""", "x/$1/y_$1.msi");
        Assert.Equal(("x/26.10.1/y_26.10.1.msi", null), versions.Find("href=\"26.8.4/\" href=\"26.10.1/\" href=\"25.8.7/\""));
        Assert.Equal(("https://a/b.exe", new string('a', 64)), new SandboxService.Latest("", @"""(https[^""]+)""\s(?<sha>\w{64})", "$1").Find($"\"https://a/b.exe\" {new string('a', 64)}"));
        Assert.Null(versions.Find("bakım"));
    }

    [Fact]
    public void PreparedApps_AreMappedReadOnly_AndNotInstalledAgain()
    {
        using var ws = new TestWorkspace();
        ws.Services.Settings.Save(new() { ReadyApps = ["app-firefox"] });
        Assert.False(ws.Services.Sandbox.ReadyAppsPrepared);
        var folder = Directory.CreateDirectory(Path.Combine(ws.Services.Paths.Ready, "app-firefox")).FullName;
        File.WriteAllText(Path.Combine(folder, "firefox.exe"), "x");
        Assert.True(ws.Services.Sandbox.ReadyAppsPrepared);

        var wsb = ws.Services.Sandbox.Prepare(null, new() { Id = "t", Name = new("T", "T") });
        var map = Assert.Single(XDocument.Load(wsb).Descendants("MappedFolder"), f => f.Element("HostFolder")!.Value == folder);
        Assert.Equal("true", map.Element("ReadOnly")!.Value);
        using var setup = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(wsb)!, "Setup", "setup.json")));
        Assert.Empty(setup.RootElement.GetProperty("dependencies").EnumerateArray());
        Assert.Equal(@"C:\Katvera\Ready\app-firefox\firefox.exe", Assert.Single(setup.RootElement.GetProperty("ready").EnumerateArray()).GetProperty("file").GetString());
        // Nothing left to download, so this must not touch the network.
        Assert.True(ws.Services.Sandbox.RefreshCache(new() { Id = "t", Name = new("T", "T") }));
    }

    [Fact]
    public void RefreshCache_KeepsFreshFile()
    {
        using var ws = new TestWorkspace();
        Directory.CreateDirectory(ws.Services.Paths.Cache);
        var file = Path.Combine(ws.Services.Paths.Cache, "windowsdesktop-runtime-8-win-x64.exe");
        File.WriteAllText(file, "hazır");
        ws.Services.Sandbox.RefreshCache(new() { Id = "t", Name = new("T", "T"), Dependencies = ["dotnet-desktop-8", "webview2"] });
        Assert.Equal("hazır", File.ReadAllText(file));
        Assert.Single(Directory.GetFiles(ws.Services.Paths.Cache));
    }

    [Fact]
    public void Settings_AndProfiles_KeepNewFields()
    {
        using var ws = new TestWorkspace();
        ws.Services.Settings.Save(new() { Tray = true, Hotkey = true, CheckUpdates = false });
        var settings = ws.Services.Settings.Load();
        Assert.True(settings is { Tray: true, Hotkey: true, CheckUpdates: false });
        ws.Services.Profiles.Save(Profile("x") with { Group = "İş", KeepOutput = true });
        Assert.True(ws.Services.Profiles.GetAll().Single() is { Group: "İş", KeepOutput: true });
    }

    [Theory]
    [InlineData("create")]
    [InlineData("open")]
    [InlineData("checkpoint")]
    [InlineData("revert")]
    [InlineData("delete")]
    public void VmScripts_AreValidPowerShell(string kind)
    {
        var id = Guid.NewGuid();
        // PowerShell also ends a string at typographic quotes.
        var options = new VmOptions(@"C:\a'; Remove-Item x; '\b’; whoami; ’.iso");
        var script = VmService.Wrap(kind switch
        {
            "create" => VmService.CreateScript(id, options),
            "open" => VmService.OpenScript(id),
            "checkpoint" => VmService.CheckpointScript(id),
            "revert" => VmService.RevertScript(id),
            _ => VmService.DeleteScript(id)
        });
        var probe = "$t=$null;$e=$null;$text=[Text.Encoding]::Unicode.GetString([Convert]::FromBase64String('"
            + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)) + "'));"
            + "$ast=[Management.Automation.Language.Parser]::ParseInput($text,[ref]$t,[ref]$e);"
            + "$c=@($ast.FindAll({$args[0] -is [Management.Automation.Language.CommandAst]},$true)|%{$_.GetCommandName()});"
            + "\"$($e.Count)|$($c -contains 'whoami')\"";
        // The probe itself is longer than -EncodedCommand should carry, so it goes through a file.
        var file = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllText(file, probe, Encoding.UTF8);
        try
        {
            using var process = Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{file}\"") { RedirectStandardOutput = true })!;
            Assert.Equal("0|False", process.StandardOutput.ReadToEnd().Trim());
        }
        finally { File.Delete(file); }
        Assert.InRange(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)).Length, 1, 30000);
    }

    [Theory]
    [InlineData("", 4096, 80)]
    [InlineData("iso", 1024, 80)]
    [InlineData("iso", 4096, 10)]
    public void Vm_RejectsBadOptions_BeforeAskingForApproval(string iso, int memory, int disk)
    {
        using var ws = new TestWorkspace();
        var path = iso == "" ? @"C:\yok.iso" : ws.CreateSiblingFile("iso", "w.iso");
        Assert.False(ws.Services.Vm.Create(Profile("x", IsolationMethod.PersistentVm), new(path, memory, disk, 2)).Success);
    }

    [Fact]
    public void OpenFile_ReportsMissingFile()
    {
        using var ws = new TestWorkspace();
        Assert.False(ws.Services.Sandbox.OpenFile(Path.Combine(ws.BaseDir, "yok.pdf"), new EnvironmentTemplate { Id = "x", Name = new("x", "x") }).Success);
    }

    [Theory]
    [InlineData("v0.3.0", "0.2.0.0", true)]
    [InlineData("v0.2.0", "0.2.0.0", false)]
    [InlineData("v0.1.9", "0.2.0.0", false)]
    [InlineData("nightly", "0.2.0.0", false)]
    public void Update_OffersOnlyNewerReleases(string tag, string current, bool offered) =>
        Assert.Equal(offered, UpdateService.Parse(Release(tag), Version.Parse(current)) != null);

    [Fact]
    public void Update_IgnoresFilesWithoutHash_OrFromElsewhere()
    {
        var current = new Version(0, 2, 0);
        Assert.Null(UpdateService.Parse(Release("v9.0.0", digest: "null"), current));
        Assert.Null(UpdateService.Parse(Release("v9.0.0", host: "https://example.com/"), current));
    }

    private static string Release(string tag, string digest = "\"sha256:ab\"", string host = "https://github.com/conquERROR76/Katvera/releases/download/") =>
        $$"""{"tag_name":"{{tag}}","html_url":"https://x","assets":[{"name":"Katvera-Setup-1.exe","browser_download_url":"{{host}}v/Katvera-Setup-1.exe","digest":{{digest}}}]}""";

    [Fact]
    public void Catalog_StartsNewAppsWithTheProfileFolder()
    {
        using var ws = new TestWorkspace();
        foreach (var name in new[] { "firefox.exe", "brave.exe", "opera.exe", "Telegram.exe", "Obsidian.exe" })
        {
            var entry = ws.Services.Compatibility.FindByExecutable(ws.CreateSiblingFile(name, name));
            Assert.NotNull(entry);
            Assert.Contains(entry.LightProfileArguments, a => a.Contains("{profileDir}"));
        }
    }
}
