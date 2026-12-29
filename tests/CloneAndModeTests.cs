using System.Text.Json;
using System.Xml.Linq;
using Katvera.Core;
using Xunit;

namespace Katvera.Tests;

public sealed class CloneAndModeTests
{
    private static XElement[] Folders(string wsb) => XDocument.Load(wsb).Descendants("MappedFolder").ToArray();

    private static EnvironmentTemplate Mode(TestWorkspace ws, string id) => ws.Services.Templates.GetAll().Single(t => t.Id == id);

    [Fact]
    public void IsolatedMode_SharesNothing_AndIsTheStrictest()
    {
        using var ws = new TestWorkspace();
        ws.Services.Settings.Save(new AppSettings { SharedFolders = [new(ws.CreateSiblingDir("ortak"), true)] });
        var wsb = XDocument.Load(ws.Services.Sandbox.Prepare(null, Mode(ws, SandboxModes.Isolated), false)).Root!;
        foreach (var name in new[] { "Networking", "ClipboardRedirection", "PrinterRedirection", "AudioInput", "VideoInput", "vGPU" })
            Assert.Equal("Disable", wsb.Element(name)!.Value);
        Assert.Equal("Enable", wsb.Element("ProtectedClient")!.Value);
        Assert.All(wsb.Descendants("MappedFolder"), f => Assert.Equal("true", f.Element("ReadOnly")!.Value));
        Assert.DoesNotContain(wsb.Descendants("SandboxFolder"), f => f.Value.Contains("Shared"));
    }

    [Fact]
    public void SharedMode_MapsTheChosenFolders()
    {
        using var ws = new TestWorkspace();
        var folder = ws.CreateSiblingDir("ortak");
        ws.Services.Settings.Save(new AppSettings { SharedFolders = [new(folder, false)] });
        var shared = Folders(ws.Services.Sandbox.Prepare(null, Mode(ws, SandboxModes.Shared), false)).Single(f => f.Element("SandboxFolder")!.Value.Contains("Shared"));
        Assert.Equal(folder, shared.Element("HostFolder")!.Value, true);
        Assert.Equal("false", shared.Element("ReadOnly")!.Value);
        Assert.DoesNotContain(Folders(ws.Services.Sandbox.Prepare(null, Mode(ws, SandboxModes.Normal), false)), f => f.Element("SandboxFolder")!.Value.Contains("Shared"));
    }

    [Fact]
    public void Memory_ComesFromTheTemplate_ThenFromSettings()
    {
        using var ws = new TestWorkspace();
        ws.Services.Settings.Save(new AppSettings { MemoryInMB = 6144 });
        string Memory(EnvironmentTemplate t) => XDocument.Load(ws.Services.Sandbox.Prepare(null, t, false)).Root!.Element("MemoryInMB")!.Value;
        Assert.All(SandboxModes.All, id => Assert.Equal("6144", Memory(Mode(ws, id))));
        Assert.Equal("8192", Memory(Mode(ws, SandboxModes.Normal) with { MemoryInMB = 8192 }));
    }

    [Fact]
    public void PersistentClone_WritesOnlyToItsOwnFolder()
    {
        using var ws = new TestWorkspace();
        var profile = new CloneProfile { Name = "A", AppName = "A", ExecutablePath = ws.CreateSiblingFile("app", "A.exe"), Method = IsolationMethod.IsolatedClone };
        Directory.CreateDirectory(ws.Services.Paths.ProfileData(profile.Id));
        var wsb = ws.Services.Sandbox.Prepare(profile, Mode(ws, SandboxModes.Normal), false);
        var writable = Assert.Single(Folders(wsb), f => f.Element("ReadOnly")!.Value == "false");
        Assert.Equal(ws.Services.Paths.ProfileData(profile.Id), writable.Element("HostFolder")!.Value, true);
        using var setup = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(wsb)!, "Setup", "setup.json")));
        Assert.True(setup.RootElement.GetProperty("persistent").GetBoolean());
        Assert.Single(Folders(ws.Services.Sandbox.Prepare(profile with { Method = IsolationMethod.WindowsSandbox }, Mode(ws, SandboxModes.Normal), false)),
            f => f.Element("SandboxFolder")!.Value == @"C:\Katvera\App");
    }

    [Fact]
    public void ElectronApp_GetsALightProfile()
    {
        using var ws = new TestWorkspace();
        var exe = ws.CreateSiblingFile("Sohbet", "Sohbet.exe");
        Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(exe)!, "resources"));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(exe)!, "resources", "app.asar"), "x");
        Assert.Equal(IsolationMethod.LightProfile, ws.Services.Advisor.Recommend(exe).Recommended);
        Assert.Equal(exe, AppFinder.Find(Path.GetDirectoryName(exe)!));
    }

    [Fact]
    public void Finder_PicksTheProgramOfTheFolder_NotItsHelpers()
    {
        using var ws = new TestWorkspace();
        var app = ws.CreateSiblingFile("My App", "MyApp.exe");
        var folder = Path.GetDirectoryName(app)!;
        foreach (var name in new[] { "unins000.exe", "Updater.exe", "crashpad_handler.exe", "Tool.exe" }) File.WriteAllText(Path.Combine(folder, name), "x");
        Assert.Equal(app, AppFinder.Find(folder + "\\"));
        File.Delete(app);
        Assert.Equal("Tool.exe", Path.GetFileName(AppFinder.Find(folder)));
        File.WriteAllText(Path.Combine(folder, "Other.exe"), "x");
        Assert.Null(AppFinder.Find(folder));
        Assert.Null(AppFinder.Find(ws.CreateSiblingFile("belge", "a.pdf")));
    }

    [Fact]
    public void Finder_FollowsASquirrelShortcut_AndLaterUpdates()
    {
        using var ws = new TestWorkspace();
        var update = ws.CreateSiblingFile("Slacky", "Update.exe");
        var root = Path.GetDirectoryName(update)!;
        foreach (var version in new[] { "app-1.9.0", "app-1.10.0" })
            File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(root, version)).FullName, "Slacky.exe"), "x");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        var link = shell.CreateShortcut(Path.Combine(ws.BaseDir, "Slacky.lnk"));
        link.TargetPath = update;
        link.Save();
        var newest = Path.Combine(root, "app-1.10.0", "Slacky.exe");
        Assert.Equal(newest, AppFinder.Find(Path.Combine(ws.BaseDir, "Slacky.lnk")));
    }
}

public sealed class TranslationTests
{
    private static readonly string Repo = FindRepo();
    public static TheoryData<string> Added => ["ar", "ru", "de", "sl", "es", "zh", "pt", "pt-br", "fr", "hi"];
    public static TheoryData<string> AllLanguages => ["tr", "en", "ar", "ru", "de", "sl", "es", "zh", "pt", "pt-br", "fr", "hi"];

    private static string FindRepo()
    {
        var folder = AppContext.BaseDirectory;
        while (!Directory.Exists(Path.Combine(folder, "translations"))) folder = Path.GetDirectoryName(folder)!;
        return folder;
    }

    private static Dictionary<string, string> Strings(string language)
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return XDocument.Load(Path.Combine(Repo, "app", "Resources", $"Strings.{language}.xaml")).Root!.Elements().ToDictionary(e => e.Attribute(x + "Key")!.Value, e => e.Value);
    }

    private static string Placeholders(string text) => string.Join(",", System.Text.RegularExpressions.Regex.Matches(text, @"\{\d[^}]*\}").Select(m => m.Value).Order());

    [Theory]
    [InlineData("tr")]
    [MemberData(nameof(Added))]
    public void Screens_HaveEveryText(string language)
    {
        var (english, other) = (Strings("en"), Strings(language));
        Assert.Equal(english.Keys.Order(), other.Keys.Order());
        Assert.All(english, pair =>
        {
            Assert.False(string.IsNullOrWhiteSpace(other[pair.Key]) && pair.Value.Length > 0, pair.Key);
            Assert.True(Placeholders(pair.Value) == Placeholders(other[pair.Key]), pair.Key);
        });
    }

    /// <summary>Reads the messages out of the source, so a new one without a translation fails here.</summary>
    [Theory]
    [MemberData(nameof(Added))]
    public void Messages_HaveEveryText(string language)
    {
        var known = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(Path.Combine(Repo, "translations", $"{language}.json")))!;
        var pair = new System.Text.RegularExpressions.Regex(@"\$?""((?:[^""\\]|\\.)*)"",\s*\$?""((?:[^""\\]|\\.)*)""");
        var texts = Directory.EnumerateFiles(Path.Combine(Repo, "core"), "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains(@"\obj\"))
            .SelectMany(f => pair.Matches(File.ReadAllText(f))).Where(m => m.Groups[1].Value.Any(c => "çğıöşüÇĞİÖŞÜ".Contains(c)) && m.Groups[2].Value.Contains(' '))
            .Select(m => System.Text.RegularExpressions.Regex.Replace(m.Groups[2].Value, @"\{[^}]+\}", "{0}")).ToHashSet();
        foreach (var file in new[] { "templates", "compatibility" }.SelectMany(d => Directory.EnumerateFiles(Path.Combine(Repo, d), "*.json")))
            using (var json = JsonDocument.Parse(File.ReadAllText(file)))
                foreach (var name in new[] { "name", "description", "notes" })
                    if (json.RootElement.TryGetProperty(name, out var text) && text.ValueKind == JsonValueKind.Object) texts.Add(text.GetProperty("en").GetString()!);
        Assert.True(texts.Count > 70);
        Assert.All(texts, t => Assert.True(known.TryGetValue(t, out var translated) && Placeholders(translated) == Placeholders(t), t));
    }

    [Fact]
    public void Message_KeepsInsertedText_AndTranslatesAMessageInside()
    {
        var inner = new LocalizedText("x", "File not found.");
        var outer = new LocalizedText("x", "Could not start the sandbox. " + inner.En);
        Assert.Contains(inner.For("de"), outer.For("de"));
        Assert.DoesNotContain("not", outer.For("de").Split(' '));
        Assert.EndsWith(@"C:\a (1)", new LocalizedText("x", @"Could not start the sandbox. C:\a (1)").For("ru"));
        Assert.Equal("Özel", new LocalizedText("Özel", "").For("ar"));
        Assert.Equal("Untranslated", new LocalizedText("Çevrilmemiş", "Untranslated").For("ar"));
    }

    [Theory]
    [MemberData(nameof(AllLanguages))]
    public void HelpGuide_HasEveryArticleAndCategory(string language)
    {
        var english = HelpGuideStore.Load("en");
        var localized = HelpGuideStore.Load(language);

        Assert.NotEmpty(english.Categories);
        Assert.True(english.Articles.Count >= 20);
        Assert.Equal(english.Categories.Select(c => c.Id), localized.Categories.Select(c => c.Id));
        Assert.Equal(english.Articles.Select(a => a.Id), localized.Articles.Select(a => a.Id));

        Assert.All(localized.Categories, c => Assert.False(string.IsNullOrWhiteSpace(c.Title), c.Id));
        Assert.All(localized.Articles, a =>
        {
            Assert.False(string.IsNullOrWhiteSpace(a.Title), a.Id);
            Assert.False(string.IsNullOrWhiteSpace(a.Summary), a.Id);
            Assert.False(string.IsNullOrWhiteSpace(a.Outcome), a.Id);
            Assert.NotEmpty(a.Causes);
            Assert.True(a.Solutions.Count >= 2, $"{language}:{a.Id} should have multiple solutions");
            Assert.All(a.Solutions, s =>
            {
                Assert.False(string.IsNullOrWhiteSpace(s.Title), a.Id);
                Assert.NotEmpty(s.Steps);
            });
        });
    }

    [Fact]
    public void HelpGuide_SearchFindsByErrorCodeDiacriticsAndCategory()
    {
        var tr = HelpGuideStore.Load("tr");

        var byCode = HelpGuideStore.Search(tr, "0x80070002");
        Assert.Contains(byCode, a => a.Id == "sandbox-error-codes");

        var byAscii = HelpGuideStore.Search(tr, "sanallastirma");
        Assert.Contains(byAscii, a => a.Id == "virtualization-bios-disabled");

        var byCategory = HelpGuideStore.Search(tr, "", "network");
        Assert.NotEmpty(byCategory);
        Assert.All(byCategory, a => Assert.Equal("network", a.CategoryId));

        var none = HelpGuideStore.Search(tr, "nonexistent-xyz-99999");
        Assert.Empty(none);
    }
}
