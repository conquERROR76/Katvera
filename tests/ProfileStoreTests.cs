using Katvera.Core;

namespace Katvera.Tests;

public sealed class ProfileStoreTests
{
    [Fact]
    public void GetAll_WhenNoFileExists_ReturnsEmpty()
    {
        using var ws = new TestWorkspace();
        Assert.Empty(ws.Services.Profiles.GetAll());
    }

    [Fact]
    public void SaveReplaceRemove_RoundTrip_PersistsAcrossInstances()
    {
        using var ws = new TestWorkspace();

        var created = new DateTimeOffset(2026, 12, 28, 10, 0, 0, TimeSpan.Zero);
        var p1 = new CloneProfile
        {
            Id = Guid.NewGuid(),
            Name = "İş Hesabı",
            AppName = "Cursor",
            ExecutablePath = @"C:\Apps\Cursor\Cursor.exe",
            Method = IsolationMethod.LightProfile,
            Color = "#FFDD00",
            Badge = "İŞ",
            ExtraArguments = ["--disable-gpu", "arg with spaces"],
            CompatibilityId = "cursor",
            TemplateId = null,
            CreatedAt = created,
            LastLaunchedAt = null
        };
        var p2 = new CloneProfile
        {
            Id = Guid.NewGuid(),
            Name = "Sandbox Test",
            AppName = "App",
            ExecutablePath = @"C:\Apps\Test\App.exe",
            Method = IsolationMethod.WindowsSandbox,
            Color = "#0D0D0F",
            Badge = "SB",
            TemplateId = "minimal-windows",
            CreatedAt = created.AddMinutes(5)
        };

        ws.Services.Profiles.Save(p1);
        ws.Services.Profiles.Save(p2);

        // Reload with a fresh services instance to confirm disk persistence.
        var reloaded = KatveraServices.CreateDefault(ws.Root).Profiles.GetAll();
        Assert.Equal(2, reloaded.Count);
        var loaded1 = Assert.Single(reloaded, p => p.Id == p1.Id);
        Assert.Equal(p1.Name, loaded1.Name);
        Assert.Equal(p1.AppName, loaded1.AppName);
        Assert.Equal(p1.ExecutablePath, loaded1.ExecutablePath);
        Assert.Equal(p1.Method, loaded1.Method);
        Assert.Equal(p1.Color, loaded1.Color);
        Assert.Equal(p1.Badge, loaded1.Badge);
        Assert.Equal(p1.ExtraArguments, loaded1.ExtraArguments);
        Assert.Equal(p1.CompatibilityId, loaded1.CompatibilityId);
        Assert.Equal(p1.CreatedAt, loaded1.CreatedAt);
        Assert.Null(loaded1.LastLaunchedAt);

        // Replace existing profile by Id.
        var launchedAt = created.AddHours(1);
        var updated = p1 with
        {
            Name = "Güncel İş",
            Color = "#F5F5F7",
            Badge = "Gİ",
            ExtraArguments = ["--new-flag"],
            LastLaunchedAt = launchedAt
        };
        ws.Services.Profiles.Save(updated);

        var afterReplace = KatveraServices.CreateDefault(ws.Root).Profiles.GetAll();
        Assert.Equal(2, afterReplace.Count);
        var replaced = Assert.Single(afterReplace, p => p.Id == p1.Id);
        Assert.Equal("Güncel İş", replaced.Name);
        Assert.Equal("#F5F5F7", replaced.Color);
        Assert.Equal("Gİ", replaced.Badge);
        Assert.Equal(["--new-flag"], replaced.ExtraArguments);
        Assert.Equal(launchedAt, replaced.LastLaunchedAt);

        // Remove with deleteData: false leaves profile data directory intact.
        var dataDir = ws.Services.Paths.ProfileData(p1.Id);
        Directory.CreateDirectory(dataDir);
        var marker = Path.Combine(dataDir, "keep.txt");
        File.WriteAllText(marker, "still here");

        ws.Services.Profiles.Remove(p1.Id, deleteData: false);

        var afterRemove = KatveraServices.CreateDefault(ws.Root).Profiles.GetAll();
        Assert.Single(afterRemove);
        Assert.Equal(p2.Id, afterRemove[0].Id);
        Assert.True(File.Exists(marker));

        // Removing an unknown Id is a safe no-op.
        ws.Services.Profiles.Remove(Guid.NewGuid(), deleteData: false);
        Assert.Single(ws.Services.Profiles.GetAll());
    }

    [Fact]
    public void CorruptProfilesJson_OnGetAll_PreservedAsCorruptFile_AndNotLost()
    {
        using var ws = new TestWorkspace();
        const string corruptContent = "{ this is not valid json [[[";
        File.WriteAllText(ws.Services.Paths.ProfilesFile, corruptContent);

        var profiles = ws.Services.Profiles.GetAll();

        Assert.Empty(profiles);
        Assert.False(File.Exists(ws.Services.Paths.ProfilesFile));

        var backups = Directory.GetFiles(ws.Root, "profiles.json.corrupt-*");
        var backup = Assert.Single(backups);
        Assert.Equal(corruptContent, File.ReadAllText(backup));
    }

    [Fact]
    public void CorruptProfilesJson_OnSave_PreservesCorruptBackup_AndWritesValidProfile()
    {
        using var ws = new TestWorkspace();
        const string corruptContent = "[{\"id\": \"not-a-guid\"}]";
        File.WriteAllText(ws.Services.Paths.ProfilesFile, corruptContent);

        var profile = new CloneProfile
        {
            Name = "Recovered",
            AppName = "Cursor",
            ExecutablePath = @"C:\Apps\Cursor.exe",
            Method = IsolationMethod.LightProfile
        };

        ws.Services.Profiles.Save(profile);

        var backups = Directory.GetFiles(ws.Root, "profiles.json.corrupt-*");
        var backup = Assert.Single(backups);
        Assert.Equal(corruptContent, File.ReadAllText(backup));

        var loaded = ws.Services.Profiles.GetAll();
        var single = Assert.Single(loaded);
        Assert.Equal(profile.Id, single.Id);
    }

    [Theory]
    [InlineData("[null]")]
    [InlineData("{\"not\":\"an array\"}")]
    public void StructurallyInvalidProfilesJson_PreservedAsCorruptFile(string badJson)
    {
        using var ws = new TestWorkspace();
        File.WriteAllText(ws.Services.Paths.ProfilesFile, badJson);

        var profiles = ws.Services.Profiles.GetAll();

        Assert.Empty(profiles);
        var backups = Directory.GetFiles(ws.Root, "profiles.json.corrupt-*");
        var backup = Assert.Single(backups);
        Assert.Equal(badJson, File.ReadAllText(backup));
    }
}
