using Katvera.Core;

namespace Katvera.Tests;

public sealed class CatalogAndAdvisorTests
{
    [Fact]
    public void EveryEmbeddedCompatibilityFile_Loads_WithUniqueIds()
    {
        using var ws = new TestWorkspace();
        var embeddedCount = typeof(KatveraServices).Assembly
            .GetManifestResourceNames()
            .Count(n => n.StartsWith("compatibility/", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal));

        var entries = ws.Services.Compatibility.Entries;

        Assert.True(embeddedCount > 0, "Expected embedded compatibility JSON files.");
        Assert.Equal(embeddedCount, entries.Count);

        var ids = entries.Select(e => e.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var entry in entries)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Id));
            Assert.False(string.IsNullOrWhiteSpace(entry.Name));
            Assert.NotEmpty(entry.Executables);
            Assert.False(string.IsNullOrWhiteSpace(entry.Notes.Tr));
            Assert.False(string.IsNullOrWhiteSpace(entry.Notes.En));
        }
    }

    [Fact]
    public void EveryEmbeddedTemplateFile_Loads_WithUniqueIds()
    {
        using var ws = new TestWorkspace();
        var embeddedCount = typeof(KatveraServices).Assembly
            .GetManifestResourceNames()
            .Count(n => n.StartsWith("templates/", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal));

        var templates = ws.Services.Templates.GetAll();

        Assert.True(embeddedCount > 0, "Expected embedded template JSON files.");
        Assert.Equal(embeddedCount, templates.Count);

        var ids = templates.Select(t => t.Id).ToList();
        Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());

        foreach (var template in templates)
        {
            Assert.True(ws.Services.Templates.IsBuiltIn(template.Id));
            Assert.Equal(1, template.SchemaVersion);
            Assert.False(string.IsNullOrWhiteSpace(template.Name.Tr));
            Assert.False(string.IsNullOrWhiteSpace(template.Name.En));
        }
    }

    [Fact]
    public void LightProfileEntries_ContainProfileDirPlaceholder()
    {
        using var ws = new TestWorkspace();
        var entries = ws.Services.Compatibility.Entries;

        var lightEntries = entries
            .Where(e => e.LightProfileArguments.Count > 0
                || e.LightProfileStatus is CompatibilityStatus.Unverified or CompatibilityStatus.Partial or CompatibilityStatus.Verified)
            .ToList();

        Assert.NotEmpty(lightEntries);
        foreach (var entry in lightEntries)
        {
            Assert.NotEmpty(entry.LightProfileArguments);
            Assert.Contains(entry.LightProfileArguments, arg => arg.Contains("{profileDir}", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void NoCompatibilityEntry_ClaimsVerified_WhenTestedVersionsIsEmpty()
    {
        using var ws = new TestWorkspace();

        foreach (var entry in ws.Services.Compatibility.Entries)
        {
            if (entry.LightProfileStatus == CompatibilityStatus.Verified)
            {
                Assert.NotEmpty(entry.TestedVersions);
            }
        }
    }

    [Fact]
    public void Antigravity_HasSharesSignIn_AndIsNeverRecommendedAsLightProfile()
    {
        using var ws = new TestWorkspace();

        var entry = ws.Services.Compatibility.FindByExecutable(@"C:\Fake\antigravity.exe");
        Assert.NotNull(entry);
        Assert.Equal("antigravity", entry.Id);
        Assert.True(entry.SharesSignIn);

        var recommendation = ws.Services.Advisor.Recommend(@"C:\Fake\Antigravity.exe");
        Assert.Equal(entry, recommendation.Compatibility);
        Assert.NotEqual(IsolationMethod.LightProfile, recommendation.Recommended);
        Assert.NotEqual(IsolationMethod.IsolatedClone, recommendation.Recommended);
        Assert.NotNull(recommendation.Uncertainty);

        var sandboxAvailable = ws.Services.Sandbox.CheckAvailability().State == SandboxState.Ready;
        if (sandboxAvailable)
            Assert.Equal(IsolationMethod.WindowsSandbox, recommendation.Recommended);
        else
            Assert.Null(recommendation.Recommended);
    }

    [Fact]
    public void UnknownExecutable_GivesNoLightProfile()
    {
        using var ws = new TestWorkspace();
        const string unknownPath = @"C:\Fake\CompletelyUnknownApp9876.exe";

        Assert.Null(ws.Services.Compatibility.FindByExecutable(unknownPath));

        var recommendation = ws.Services.Advisor.Recommend(unknownPath);
        Assert.Null(recommendation.Compatibility);
        Assert.NotEqual(IsolationMethod.LightProfile, recommendation.Recommended);

        var lightOption = Assert.Single(recommendation.Options, o => o.Method == IsolationMethod.LightProfile);
        Assert.False(lightOption.Available);
    }

    [Fact]
    public void KnownExecutableWithUnknownLightStatus_Discord_GivesNoLightProfile()
    {
        using var ws = new TestWorkspace();
        var recommendation = ws.Services.Advisor.Recommend(@"C:\Fake\Discord.exe");

        Assert.NotNull(recommendation.Compatibility);
        Assert.Equal("discord", recommendation.Compatibility.Id);
        Assert.NotEqual(IsolationMethod.LightProfile, recommendation.Recommended);

        var lightOption = Assert.Single(recommendation.Options, o => o.Method == IsolationMethod.LightProfile);
        Assert.False(lightOption.Available);
    }

    [Theory]
    [InlineData(@"C:\Fake\Antigravity.exe")]
    [InlineData(@"C:\Fake\Cursor.exe")]
    [InlineData(@"C:\Fake\chrome.exe")]
    [InlineData(@"C:\Fake\msedge.exe")]
    [InlineData(@"C:\Fake\Code.exe")]
    [InlineData(@"C:\Fake\Discord.exe")]
    [InlineData(@"C:\Fake\UnknownApp.exe")]
    public void IsolatedClone_NeedsTheSandbox(string executablePath)
    {
        using var ws = new TestWorkspace();

        var recommendation = ws.Services.Advisor.Recommend(executablePath);

        var ready = ws.Services.Sandbox.CheckAvailability().State == SandboxState.Ready;
        var isolatedOption = Assert.Single(recommendation.Options, o => o.Method == IsolationMethod.IsolatedClone);
        Assert.Equal(ready, isolatedOption.Available);
        Assert.True(isolatedOption.KeepsSession);
        // Only apps without a catalog entry have no better way to keep their data.
        Assert.Equal(ready && recommendation.Compatibility is null, recommendation.Recommended == IsolationMethod.IsolatedClone);
    }

    [Fact]
    public void Cursor_RecommendsLightProfile_WithUncertaintyBecauseUnverified()
    {
        using var ws = new TestWorkspace();

        var recommendation = ws.Services.Advisor.Recommend(@"C:\Fake\cursor.exe");

        Assert.Equal(IsolationMethod.LightProfile, recommendation.Recommended);
        Assert.NotNull(recommendation.Compatibility);
        Assert.Equal("cursor", recommendation.Compatibility.Id);
        Assert.NotNull(recommendation.Uncertainty);

        var lightOption = Assert.Single(recommendation.Options, o => o.Method == IsolationMethod.LightProfile);
        Assert.True(lightOption.Available);
    }
}
