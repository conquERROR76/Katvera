using Katvera.Core;

namespace Katvera.Tests;

public sealed class SettingsStoreTests
{
    [Fact]
    public void Load_WhenNoFileExists_ReturnsTurkishDefaults()
    {
        using var ws = new TestWorkspace();

        var settings = ws.Services.Settings.Load();

        Assert.Equal("tr", settings.Language);
        Assert.Null(settings.DefaultTemplateId);
    }

    [Fact]
    public void SaveAndLoad_RoundTrip_PersistsAcrossInstances()
    {
        using var ws = new TestWorkspace();

        var updated = new AppSettings
        {
            Language = "en",
            DefaultTemplateId = "gelistirici"
        };
        ws.Services.Settings.Save(updated);

        var loaded = KatveraServices.CreateDefault(ws.Root).Settings.Load();
        Assert.Equal("en", loaded.Language);
        Assert.Equal("gelistirici", loaded.DefaultTemplateId);

        var reset = new AppSettings
        {
            Language = "tr",
            DefaultTemplateId = null
        };
        ws.Services.Settings.Save(reset);

        var reloaded = KatveraServices.CreateDefault(ws.Root).Settings.Load();
        Assert.Equal("tr", reloaded.Language);
        Assert.Null(reloaded.DefaultTemplateId);
    }

    [Fact]
    public void CorruptSettingsJson_PreservedAsCorruptFile_AndReturnsDefaults()
    {
        using var ws = new TestWorkspace();
        const string corrupt = "{ broken settings";
        File.WriteAllText(ws.Services.Paths.SettingsFile, corrupt);

        var loaded = ws.Services.Settings.Load();

        Assert.Equal("tr", loaded.Language);
        Assert.Null(loaded.DefaultTemplateId);
        var backup = Assert.Single(Directory.GetFiles(ws.Root, "settings.json.corrupt-*"));
        Assert.Equal(corrupt, File.ReadAllText(backup));
    }
}
