using System.Text;
using System.Text.Json;
using Katvera.Core;

namespace Katvera.Tests;

public sealed class TemplateStoreTests
{
    private static EnvironmentTemplate ValidTemplate(string id = "custom-env") => new()
    {
        SchemaVersion = 1,
        Id = id,
        Name = new("Özel Ortam", "Custom Environment"),
        Description = new("Açıklama", "Description"),
        Version = "1.0.0",
        Method = IsolationMethod.WindowsSandbox,
        Theme = AppTheme.Dark,
        MemoryInMB = 4096,
        Networking = false,
        Clipboard = false,
        Camera = false,
        Microphone = false,
        VirtualGpu = false
    };

    [Theory]
    [InlineData("../evil")]
    [InlineData(@"..\evil")]
    [InlineData("dir/sub")]
    [InlineData(@"dir\sub")]
    [InlineData("..")]
    [InlineData("UpperCase")]
    [InlineData("Mixed-Case")]
    [InlineData("")]
    [InlineData("-leading-hyphen")]
    [InlineData("has space")]
    [InlineData("has_underscore")]
    [InlineData("has.dot")]
    public void SaveAndRemove_RejectInvalidTemplateIds(string badId)
    {
        using var ws = new TestWorkspace();
        var template = ValidTemplate(badId);

        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Save(template));
        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Remove(badId));
    }

    [Fact]
    public void SaveAndRemove_RejectTemplateIdLongerThan64Chars_Allow64Chars()
    {
        using var ws = new TestWorkspace();
        var tooLong = new string('a', 65);
        var maxValid = new string('a', 64);

        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Save(ValidTemplate(tooLong)));
        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Remove(tooLong));

        ws.Services.Templates.Save(ValidTemplate(maxValid));
        Assert.Contains(ws.Services.Templates.GetAll(), t => t.Id == maxValid);

        ws.Services.Templates.Remove(maxValid);
        Assert.DoesNotContain(ws.Services.Templates.GetAll(), t => t.Id == maxValid);
    }

    [Theory]
    [InlineData("minimal-windows")]
    [InlineData("gelistirici")]
    public void BuiltInTemplates_CannotBeSavedOverOrRemoved(string builtInId)
    {
        using var ws = new TestWorkspace();

        Assert.True(ws.Services.Templates.IsBuiltIn(builtInId));
        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Save(ValidTemplate(builtInId)));
        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Remove(builtInId));

        Assert.Contains(ws.Services.Templates.GetAll(), t => t.Id == builtInId);
    }

    [Fact]
    public void UserTemplates_SaveAndRemove_AndBuiltInsAppearFirst()
    {
        using var ws = new TestWorkspace();
        var custom = ValidTemplate("aaa-first-alpha");

        ws.Services.Templates.Save(custom);

        var all = ws.Services.Templates.GetAll();
        Assert.True(ws.Services.Templates.IsBuiltIn(all[0].Id));
        Assert.False(ws.Services.Templates.IsBuiltIn(all[^1].Id));
        Assert.Equal("aaa-first-alpha", all[^1].Id);

        ws.Services.Templates.Remove("aaa-first-alpha");
        Assert.DoesNotContain(ws.Services.Templates.GetAll(), t => t.Id == "aaa-first-alpha");
    }

    [Fact]
    public void PreviewImport_WritesNothing_AndListsChanges_ForNewAndUpdatedTemplates()
    {
        using var ws = new TestWorkspace();
        var importDir = ws.CreateSiblingDir("imports");

        // 1. Preview a brand-new template: UserTemplates directory must not even be created.
        var initialJson = """
        {
          "schemaVersion": 1,
          "id": "team-dev",
          "name": { "tr": "Takım", "en": "Team" },
          "description": { "tr": "İlk", "en": "First" },
          "version": "1.0.0",
          "method": "windowsSandbox",
          "apps": [],
          "dependencies": [],
          "windowsFeatures": [],
          "theme": "dark",
          "language": null,
          "memoryInMB": 4096,
          "cpuCount": null,
          "networking": false,
          "clipboard": false,
          "camera": false,
          "microphone": false,
          "virtualGpu": false,
          "sharedFolders": [],
          "persistent": false
        }
        """;
        var file1 = Path.Combine(importDir, "team-dev-v1.json");
        File.WriteAllText(file1, initialJson, Encoding.UTF8);

        var previewNew = ws.Services.Templates.PreviewImport(file1);

        Assert.False(Directory.Exists(ws.Services.Paths.UserTemplates));
        Assert.False(previewNew.ReplacesExisting);
        Assert.True(previewNew.CanImport);
        Assert.NotEmpty(previewNew.Changes);
        Assert.All(previewNew.Changes, c => Assert.Null(c.Before));

        // Now actually import it.
        ws.Services.Templates.Import(previewNew);
        var savedFile = Path.Combine(ws.Services.Paths.UserTemplates, "team-dev.json");
        Assert.True(File.Exists(savedFile));
        var savedContentBefore = File.ReadAllText(savedFile);

        // 2. Preview an update to the existing template: disk file must remain unchanged!
        var updatedJson = """
        {
          "schemaVersion": 1,
          "id": "team-dev",
          "name": { "tr": "Takım", "en": "Team" },
          "description": { "tr": "İlk", "en": "First" },
          "version": "2.0.0",
          "method": "windowsSandbox",
          "apps": [],
          "dependencies": [],
          "windowsFeatures": [],
          "theme": "light",
          "language": null,
          "memoryInMB": 6144,
          "cpuCount": null,
          "networking": true,
          "clipboard": false,
          "camera": false,
          "microphone": false,
          "virtualGpu": false,
          "sharedFolders": [],
          "persistent": false
        }
        """;
        var file2 = Path.Combine(importDir, "team-dev-v2.json");
        File.WriteAllText(file2, updatedJson, Encoding.UTF8);

        var previewUpdate = ws.Services.Templates.PreviewImport(file2);

        Assert.Equal(savedContentBefore, File.ReadAllText(savedFile));
        Assert.True(previewUpdate.ReplacesExisting);
        Assert.True(previewUpdate.CanImport);

        var changedSettings = previewUpdate.Changes.Select(c => c.Setting).ToHashSet();
        Assert.Contains("Version", changedSettings);
        Assert.Contains("Theme", changedSettings);
        Assert.Contains("MemoryInMB", changedSettings);
        Assert.Contains("Networking", changedSettings);
        Assert.DoesNotContain("Id", changedSettings);
        Assert.DoesNotContain("Clipboard", changedSettings);

        var memChange = Assert.Single(previewUpdate.Changes, c => c.Setting == "MemoryInMB");
        Assert.Equal("4096", memChange.Before);
        Assert.Equal("6144", memChange.After);
    }

    [Fact]
    public void PreviewImport_RejectsUnknownMembers()
    {
        using var ws = new TestWorkspace();
        var file = ws.CreateSiblingFile("imports", "unknown-member.json", """
        {
          "schemaVersion": 1,
          "id": "extra-prop",
          "name": { "tr": "Ad", "en": "Name" },
          "unexpectedField": true
        }
        """);

        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.PreviewImport(file));
        Assert.False(Directory.Exists(ws.Services.Paths.UserTemplates));
    }

    [Fact]
    public void PreviewImport_RejectsNestedUnknownMembers()
    {
        using var ws = new TestWorkspace();
        var file = ws.CreateSiblingFile("imports", "nested-unknown.json", """
        {
          "schemaVersion": 1,
          "id": "nested-extra",
          "name": { "tr": "Ad", "en": "Name", "de": "Name" }
        }
        """);

        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.PreviewImport(file));
    }

    [Theory]
    [InlineData("""{"schemaVersion": 2, "id": "bad-ver", "name": {"tr":"a","en":"a"}}""")]
    [InlineData("""{"schemaVersion": 0, "id": "bad-ver", "name": {"tr":"a","en":"a"}}""")]
    [InlineData("""{"schemaVersion": "1", "id": "bad-ver", "name": {"tr":"a","en":"a"}}""")]
    [InlineData("""{"id": "missing-ver", "name": {"tr":"a","en":"a"}}""")]
    public void PreviewImport_RejectsWrongOrMissingSchemaVersion(string json)
    {
        using var ws = new TestWorkspace();
        var file = ws.CreateSiblingFile("imports", "bad-schema.json", json);

        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.PreviewImport(file));
    }

    [Fact]
    public void PreviewImport_RejectsFilesLargerThan1MB()
    {
        using var ws = new TestWorkspace();
        var dir = ws.CreateSiblingDir("imports");
        var file = Path.Combine(dir, "oversized.json");

        // Create valid-looking JSON strictly exceeding 1 MB (1,048,576 bytes).
        const int oneMb = 1024 * 1024;
        var padding = new string('x', oneMb + 100);
        File.WriteAllText(file, JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            id = "huge",
            name = new { tr = "a", en = "a" },
            description = new { tr = padding, en = "a" }
        }));
        Assert.True(new FileInfo(file).Length > oneMb);

        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.PreviewImport(file));
    }

    [Theory]
    [InlineData("password=supersecret")]
    [InlineData("api_key=12345")]
    [InlineData("my_token_value")]
    [InlineData("ghp_1234567890abcdefghij")]
    [InlineData("sk-1234567890abcdef123456")]
    [InlineData("Bearer abc.def.ghi")]
    [InlineData("https://alice:hunter2@example.com/pkg")]
    [InlineData("eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxMjM0In0.sig")]
    public void PreviewImport_AndImport_AndSave_RejectSecrets(string secretText)
    {
        using var ws = new TestWorkspace();
        var json = JsonSerializer.Serialize(new
        {
            schemaVersion = 1,
            id = "has-secret",
            name = new { tr = "Gizli", en = "Secret" },
            description = new { tr = secretText, en = "desc" },
            version = "1.0.0",
            method = "windowsSandbox"
        });
        var file = ws.CreateSiblingFile("imports", "secret.json", json);

        var preview = ws.Services.Templates.PreviewImport(file);

        Assert.False(preview.CanImport);
        Assert.Contains(preview.Issues, i => i.Severity == IssueSeverity.Error);
        Assert.False(Directory.Exists(ws.Services.Paths.UserTemplates));
        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Import(preview));

        var directTemplate = ValidTemplate("direct-secret") with
        {
            Description = new(secretText, "desc")
        };
        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Save(directTemplate));

        var appArgTemplate = ValidTemplate("app-arg-secret") with
        {
            Apps = [new TemplateApp("Installer", @"C:\Apps\setup.exe", [secretText])]
        };
        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Save(appArgTemplate));
    }

    [Fact]
    public void PreviewImport_OfBuiltInId_BlocksImport()
    {
        using var ws = new TestWorkspace();
        var file = ws.CreateSiblingFile("imports", "minimal-override.json", """
        {
          "schemaVersion": 1,
          "id": "minimal-windows",
          "name": { "tr": "Değiştirilmiş", "en": "Modified" },
          "method": "windowsSandbox"
        }
        """);

        var preview = ws.Services.Templates.PreviewImport(file);

        Assert.True(preview.ReplacesExisting);
        Assert.False(preview.CanImport);
        Assert.Contains(preview.Issues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.Id));
        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Import(preview));
    }

    [Fact]
    public void Export_ValidTemplate_RoundTripsCleanly()
    {
        using var ws = new TestWorkspace();
        var template = ValidTemplate("exportable") with { MemoryInMB = 6144, VirtualGpu = true };
        ws.Services.Templates.Save(template);

        var outFile = Path.Combine(ws.CreateSiblingDir("exports"), "exportable.json");
        ws.Services.Templates.Export("exportable", outFile);

        Assert.True(File.Exists(outFile));

        using var ws2 = new TestWorkspace();
        var preview = ws2.Services.Templates.PreviewImport(outFile);
        Assert.True(preview.CanImport);
        Assert.Equal("exportable", preview.Template.Id);
        Assert.Equal(6144, preview.Template.MemoryInMB);
        Assert.True(preview.Template.VirtualGpu);
    }

    [Fact]
    public void Export_RefusesTemplateContainingSecrets_AndWritesNoFile()
    {
        using var ws = new TestWorkspace();
        Directory.CreateDirectory(ws.Services.Paths.UserTemplates);

        // Simulate a template edited directly on disk to include a secret.
        var diskTemplatePath = Path.Combine(ws.Services.Paths.UserTemplates, "leaky-env.json");
        File.WriteAllText(diskTemplatePath, """
        {
          "schemaVersion": 1,
          "id": "leaky-env",
          "name": { "tr": "Sızdıran", "en": "Leaky" },
          "description": { "tr": "ghp_1234567890abcdefghijklmnop", "en": "contains token" },
          "version": "1.0.0",
          "method": "windowsSandbox"
        }
        """);

        var exportPath = Path.Combine(ws.CreateSiblingDir("exports"), "should-not-exist.json");

        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Export("leaky-env", exportPath));
        Assert.False(File.Exists(exportPath));
    }

    [Fact]
    public void Export_UnknownId_ThrowsInvalidDataException()
    {
        using var ws = new TestWorkspace();
        var exportPath = Path.Combine(ws.CreateSiblingDir("exports"), "missing.json");

        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Export("does-not-exist", exportPath));
        Assert.False(File.Exists(exportPath));
    }
}
