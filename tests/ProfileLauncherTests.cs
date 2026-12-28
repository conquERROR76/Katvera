using System.Diagnostics;
using System.Text.Json;
using Katvera.Core;

namespace Katvera.Tests;

[CollectionDefinition("LauncherProcessEnv", DisableParallelization = true)]
public sealed class LauncherProcessEnvCollection;

[Collection("LauncherProcessEnv")]
public sealed class ProfileLauncherTests
{
    private sealed record HelperReport(int Pid, string[] Args, Dictionary<string, string> Environment);

    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static HelperReport WaitForReport(string reportPath, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (File.Exists(reportPath))
            {
                try
                {
                    var text = File.ReadAllText(reportPath);
                    var report = JsonSerializer.Deserialize<HelperReport>(text, ReportJsonOptions);
                    if (report != null) return report;
                }
                catch (IOException)
                {
                    // File move still completing; retry briefly.
                }
            }
            Thread.Sleep(50);
        }
        throw new TimeoutException($"Helper report was not written to '{reportPath}' within {timeout.TotalSeconds:F1}s.");
    }

    private static void KillProcesses(IEnumerable<int> pids)
    {
        foreach (var pid in pids)
        {
            try
            {
                using var process = Process.GetProcessById(pid);
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    process.WaitForExit(5_000);
                }
            }
            catch (ArgumentException)
            {
                // Process already exited.
            }
            catch (InvalidOperationException)
            {
                // Process already exited.
            }
        }
    }

    private sealed class EnvScope : IDisposable
    {
        private readonly Dictionary<string, string?> _previous = new(StringComparer.OrdinalIgnoreCase);

        public void Set(string name, string? value)
        {
            if (!_previous.ContainsKey(name))
                _previous[name] = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
        }

        public void Dispose()
        {
            foreach (var (name, value) in _previous)
                Environment.SetEnvironmentVariable(name, value);
        }
    }

    [Fact]
    public void Launch_MissingExecutable_ReturnsFailure_AndDoesNotCreateProfileData()
    {
        using var ws = new TestWorkspace();
        var missingExe = Path.Combine(ws.BaseDir, "does-not-exist", "Cursor.exe");
        var profile = new CloneProfile
        {
            Name = "Missing",
            AppName = "Cursor",
            ExecutablePath = missingExe,
            Method = IsolationMethod.LightProfile
        };

        var result = ws.Services.Launcher.Launch(profile);

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.False(Directory.Exists(ws.Services.Paths.ProfileData(profile.Id)));
        Assert.Empty(ws.Services.Profiles.GetAll());
    }

    [Fact]
    public void Launch_RelativeExecutablePath_ReturnsFailure()
    {
        using var ws = new TestWorkspace();
        var profile = new CloneProfile
        {
            Name = "Relative",
            AppName = "Cursor",
            ExecutablePath = "Cursor.exe",
            Method = IsolationMethod.LightProfile
        };

        var result = ws.Services.Launcher.Launch(profile);

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.Empty(ws.Services.Profiles.GetAll());
    }

    [Fact]
    public void Launch_UnavailableMethod_IsolatedClone_ReturnsFailure_AndStartsNothing()
    {
        using var ws = new TestWorkspace();
        using var env = new EnvScope();
        var helperExe = ws.CopyHelperExecutable("iso-helper", "Cursor.exe");
        var reportPath = Path.Combine(ws.CreateSiblingDir("iso-report"), "should-not-start.json");
        env.Set("KATVERA_TEST_REPORT_FILE", reportPath);

        var profile = new CloneProfile
        {
            Name = "Isolated",
            AppName = "Cursor",
            ExecutablePath = helperExe,
            Method = IsolationMethod.IsolatedClone
        };

        var result = ws.Services.Launcher.Launch(profile);

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.False(File.Exists(reportPath));
        Assert.False(Directory.Exists(ws.Services.Paths.ProfileData(profile.Id)));
        Assert.Empty(ws.Services.Profiles.GetAll());
    }

    [Theory]
    [InlineData("UnknownApp.exe")]
    [InlineData("Discord.exe")]
    public void Launch_UnavailableLightProfileMethod_ReturnsFailure_AndStartsNothing(string exeName)
    {
        using var ws = new TestWorkspace();
        using var env = new EnvScope();
        var helperExe = ws.CopyHelperExecutable("unavail-helper", exeName);
        var reportPath = Path.Combine(ws.CreateSiblingDir("unavail-report"), "should-not-start.json");
        env.Set("KATVERA_TEST_REPORT_FILE", reportPath);

        var profile = new CloneProfile
        {
            Name = "Unsupported",
            AppName = Path.GetFileNameWithoutExtension(exeName),
            ExecutablePath = helperExe,
            Method = IsolationMethod.LightProfile
        };

        var result = ws.Services.Launcher.Launch(profile);

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.False(File.Exists(reportPath));
        Assert.False(Directory.Exists(ws.Services.Paths.ProfileData(profile.Id)));
    }

    [Theory]
    [InlineData("--user-data-dir=C:\\override")]
    [InlineData("--user-data-dir")]
    [InlineData("--USER-DATA-DIR=C:\\override")]
    [InlineData("/user-data-dir:C:\\override")]
    [InlineData("  --user-data-dir=C:\\override")]
    [InlineData("--profile-directory=Default")]
    [InlineData("--data-dir=C:\\override")]
    [InlineData("--extensions-dir=C:\\override")]
    public void Launch_ForbiddenProfileOverrideExtraArgument_ReturnsFailure_AndStartsNothing(string forbiddenArg)
    {
        using var ws = new TestWorkspace();
        using var env = new EnvScope();
        var helperExe = ws.CopyHelperExecutable("forbidden-helper", "Cursor.exe");
        var reportPath = Path.Combine(ws.CreateSiblingDir("forbidden-report"), "should-not-start.json");
        env.Set("KATVERA_TEST_REPORT_FILE", reportPath);

        var profile = new CloneProfile
        {
            Name = "Forbidden",
            AppName = "Cursor",
            ExecutablePath = helperExe,
            Method = IsolationMethod.LightProfile,
            ExtraArguments = ["--safe-flag", forbiddenArg]
        };

        var result = ws.Services.Launcher.Launch(profile);

        Assert.False(result.Success);
        Assert.NotNull(result.Error);
        Assert.False(File.Exists(reportPath));
        Assert.False(Directory.Exists(ws.Services.Paths.ProfileData(profile.Id)));
    }

    [Fact]
    public async Task Launch_RealLightProfileHelper_IsolatesDirsStripsEnvPreservesArgsTracksRunningAndBlocksDelete()
    {
        using var ws = new TestWorkspace();
        using var env = new EnvScope();
        var startedPids = new List<int>();

        try
        {
            var helperExe = ws.CopyHelperExecutable("light-helper", "Cursor.exe");

            env.Set("KATVERA_TEST_REPORT_FILE", null);
            env.Set("VSCODE_TEST_VAR", "leak-1");
            env.Set("VSCODE_IPC_HOOK", "pipe-leak");
            env.Set("ELECTRON_RUN_AS_NODE", "1");
            env.Set("KATVERA_TEST_KEEP", "preserved-value");

            string[] extraArgs1 =
            [
                "--custom-flag",
                "arg with spaces",
                "arg with \"quotes\"",
                "Türkçe & <arg> 'ok'"
            ];

            var profile1 = new CloneProfile
            {
                Id = Guid.NewGuid(),
                Name = "Profil 1",
                AppName = "Cursor",
                ExecutablePath = helperExe,
                Method = IsolationMethod.LightProfile,
                ExtraArguments = extraArgs1
            };
            var profile2 = new CloneProfile
            {
                Id = Guid.NewGuid(),
                Name = "Profil 2",
                AppName = "Cursor",
                ExecutablePath = helperExe,
                Method = IsolationMethod.LightProfile,
                ExtraArguments = ["--second-profile"]
            };

            var launch1 = ws.Services.Launcher.Launch(profile1);
            Assert.True(launch1.Success, launch1.Error?.En);
            var saved1 = Assert.Single(ws.Services.Profiles.GetAll(), p => p.Id == profile1.Id);
            Assert.NotNull(saved1.LastLaunchedAt);

            var profile1Dir = ws.Services.Paths.ProfileData(profile1.Id);
            var report1 = WaitForReport(Path.Combine(profile1Dir, "helper-report.json"), TimeSpan.FromSeconds(10));
            startedPids.Add(report1.Pid);

            // Profile directory argument is right.
            Assert.Equal($"--user-data-dir={profile1Dir}", report1.Args[0]);

            // Spaces, quotes, and special characters in extra arguments survive verbatim.
            Assert.Equal(extraArgs1, report1.Args.Skip(1).ToArray());

            // VSCODE_* and ELECTRON_RUN_AS_NODE are removed; unrelated env vars survive.
            Assert.DoesNotContain(report1.Environment.Keys, k => k.StartsWith("VSCODE_", StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(report1.Environment.Keys, k => k.Equals("ELECTRON_RUN_AS_NODE", StringComparison.OrdinalIgnoreCase));
            Assert.Equal("preserved-value", report1.Environment["KATVERA_TEST_KEEP"]);

            // Launch second profile and verify distinct profile directory.
            var launch2 = ws.Services.Launcher.Launch(profile2);
            Assert.True(launch2.Success, launch2.Error?.En);

            var profile2Dir = ws.Services.Paths.ProfileData(profile2.Id);
            var report2 = WaitForReport(Path.Combine(profile2Dir, "helper-report.json"), TimeSpan.FromSeconds(10));
            startedPids.Add(report2.Pid);

            Assert.NotEqual(profile1Dir, profile2Dir);
            Assert.NotEqual(report1.Pid, report2.Pid);
            Assert.Equal($"--user-data-dir={profile2Dir}", report2.Args[0]);
            Assert.Equal(["--second-profile"], report2.Args.Skip(1).ToArray());

            // GetRunningAsync sees both running profiles.
            var running = await ws.Services.Launcher.GetRunningAsync();
            Assert.Contains(profile1.Id, running);
            Assert.Contains(profile2.Id, running);

            // Remove(deleteData: true) refuses while profile is running.
            Assert.Throws<InvalidOperationException>(() => ws.Services.Profiles.Remove(profile1.Id, deleteData: true));
            Assert.Contains(ws.Services.Profiles.GetAll(), p => p.Id == profile1.Id);
            Assert.True(Directory.Exists(profile1Dir));

            // Kill only our helper processes and confirm GetRunningAsync clears.
            KillProcesses(startedPids);
            startedPids.Clear();

            var runningAfterStop = await ws.Services.Launcher.GetRunningAsync();
            Assert.DoesNotContain(profile1.Id, runningAfterStop);
            Assert.DoesNotContain(profile2.Id, runningAfterStop);
        }
        finally
        {
            KillProcesses(startedPids);
        }
    }
}
