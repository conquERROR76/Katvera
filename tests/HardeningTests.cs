using System.Xml.Linq;
using Katvera.Core;

namespace Katvera.Tests;

/// <summary>Regressions found while running real sandboxes and reviewing the core.</summary>
public sealed class HardeningTests
{
    private static EnvironmentTemplate Template(string id = "sertlestirme") => new() { Id = id, Name = new("Deneme", "Trial") };

    private static CloneProfile Profile(string exe, IsolationMethod method = IsolationMethod.WindowsSandbox) =>
        new() { Name = "P", AppName = "App", ExecutablePath = exe, Method = method };

    [Theory]
    [InlineData("//localhost/c$/Windows")]
    [InlineData(@"/\localhost/c$/Windows")]
    [InlineData(@"\\localhost\c$\Windows")]
    public void Validate_RejectsNetworkPaths_WhateverTheSlashes(string path)
    {
        using var ws = new TestWorkspace();
        var issues = ws.Services.Sandbox.Validate(Template() with { SharedFolders = [new SharedFolder(path, false)] });
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Setting == nameof(EnvironmentTemplate.SharedFolders));
    }

    [Fact]
    public void Prepare_ReusesOneFolderPerProfile()
    {
        using var ws = new TestWorkspace();
        var profile = Profile(ws.CreateSiblingFile("app", "a.exe"));
        var first = ws.Services.Sandbox.Prepare(profile, Template());
        var second = ws.Services.Sandbox.Prepare(profile, Template());
        var trial = ws.Services.Sandbox.Prepare(null, Template());

        Assert.Equal(first, second);
        Assert.NotEqual(first, trial);
        Assert.Equal(2, Directory.GetDirectories(ws.Services.Paths.SandboxRuns).Length);
    }

    [Fact]
    public void Prepare_OpensProgressWindow_OnlyWhenSomethingIsInstalled()
    {
        using var ws = new TestWorkspace();
        string Command(EnvironmentTemplate t) => XDocument.Load(ws.Services.Sandbox.Prepare(null, t)).Root!.Element("LogonCommand")!.Value;

        Assert.StartsWith("powershell.exe", Command(Template()));
        Assert.StartsWith("cmd.exe /c start", Command(Template() with { Networking = true, Dependencies = ["vcredist-x64"] }));
    }

    [Fact]
    public void Validate_TellsThatSmartAppControlIsTurnedOff_OnlyWhenInstalling()
    {
        using var ws = new TestWorkspace();
        bool Told(EnvironmentTemplate t) => ws.Services.Sandbox.Validate(t).Any(i => i.Severity == IssueSeverity.Info && i.Message.En.Contains("Smart App Control"));

        Assert.False(Told(Template()));
        Assert.True(Told(Template() with { Networking = true, Dependencies = ["vcredist-x64"] }));
    }

    [Fact]
    public void Save_AcceptsHarmlessNames_ThatOnlyLookLikeSecrets()
    {
        using var ws = new TestWorkspace();
        ws.Services.Templates.Save(Template("task-scheduler-installer-kit") with
        {
            Name = new("1Password ortamı", "1Password environment"),
            Apps =
            [
                new TemplateApp("KeePass Password Safe", @"C:\Dev\pwd\1PasswordSetup.exe", ["/S"]),
                new TemplateApp("Flask", @"C:\Dev\flask-development-setup.exe", [])
            ]
        });
        Assert.Contains(ws.Services.Templates.GetAll(), t => t.Id == "task-scheduler-installer-kit");
    }

    [Theory]
    [InlineData("password=hunter2")]
    [InlineData("ghp_1234567890abcdefghij")]
    public void Save_StillRejectsRealSecretsInNames(string secret)
    {
        using var ws = new TestWorkspace();
        Assert.Throws<InvalidDataException>(() => ws.Services.Templates.Save(Template() with { Name = new(secret, "x") }));
    }

    [Fact]
    public void Import_ReplacesDamagedExistingTemplate_AndKeepsTheOldFile()
    {
        using var ws = new TestWorkspace();
        ws.Services.Templates.Save(Template());
        var export = Path.Combine(ws.CreateSiblingDir("disari"), "t.json");
        ws.Services.Templates.Export("sertlestirme", export);
        var stored = Path.Combine(ws.Services.Paths.UserTemplates, "sertlestirme.json");
        File.WriteAllText(stored, "{ bozuk");

        var preview = ws.Services.Templates.PreviewImport(export);
        Assert.True(preview.ReplacesExisting);
        Assert.True(preview.CanImport);
        ws.Services.Templates.Import(preview);

        Assert.Contains(ws.Services.Templates.GetAll(), t => t.Id == "sertlestirme");
        Assert.Single(Directory.GetFiles(ws.Services.Paths.UserTemplates, "*.corrupt-*"));
    }

    [Fact]
    public void Save_FromSeveralStoresAtOnce_LosesNoProfile()
    {
        using var ws = new TestWorkspace();
        // Separate service instances share no in-process lock, like the app and a desktop shortcut.
        Parallel.For(0, 24, new ParallelOptions { MaxDegreeOfParallelism = 6 }, _ =>
        {
            var services = KatveraServices.CreateDefault(ws.Root);
            services.Profiles.Save(Profile(@"C:\x\a.exe"));
            services.Profiles.GetAll();
        });
        Assert.Equal(24, ws.Services.Profiles.GetAll().Count);
        Assert.Empty(Directory.GetFiles(ws.Root, "*.tmp"));
    }

    [Fact]
    public void Launch_KeepsEditsMadeAfterTheProfileWasRead()
    {
        using var ws = new TestWorkspace();
        var stale = Profile(ws.CopyHelperExecutable(), IsolationMethod.LightProfile);
        ws.Services.Profiles.Save(stale with { Name = "Yeni ad" });
        try
        {
            Assert.True(ws.Services.Launcher.Launch(stale).Success);
            var saved = Assert.Single(ws.Services.Profiles.GetAll());
            Assert.Equal("Yeni ad", saved.Name);
            Assert.NotNull(saved.LastLaunchedAt);
        }
        finally
        {
            foreach (var p in System.Diagnostics.Process.GetProcessesByName("Cursor"))
                using (p)
                    if (p.MainModule?.FileName.StartsWith(ws.BaseDir, StringComparison.OrdinalIgnoreCase) == true) { p.Kill(); p.WaitForExit(5000); }
        }
    }
}
