using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;

namespace Katvera.Core;

/// <summary>
/// Installs the selected apps once in a hidden sandbox and keeps their folders. Later sandboxes get the folders read-only,
/// so the apps are there at once. No installer ever runs on the host.
/// </summary>
internal sealed partial class SandboxService
{
    private static readonly string Wsb = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\WindowsApps\wsb.exe");
    private string PreparationId => Path.Combine(paths.Ready, "preparing.txt");

    private string[] AlwaysWanted()
    {
        return (GeneralSettings().ReadyApps ?? []).Where(id => Downloads.TryGetValue(id, out var d) && d.AppName != null).Distinct().ToArray();
    }

    /// <summary>Older Windows versions have no wsb.exe.</summary>
    internal static bool CanPrepare => File.Exists(Wsb);

    private bool IsReady(string id) => Downloads.TryGetValue(id, out var d) && (d.Web != null || d.Program != null && File.Exists(Path.Combine(paths.Ready, id, d.Program)));

    public bool ReadyAppsPrepared => AlwaysWanted().All(IsReady);

    public bool PrepareReadyApps(IProgress<PrepareProgress>? progress = null)
    {
        var wanted = AlwaysWanted().Where(id => Downloads[id].Web == null).ToArray();
        // Without a usable sandbox a download of more than 1 GB would help nobody.
        if (wanted.Length == 0 || CheckAvailability().State != SandboxState.Ready) return true;
        // The setup and the app may both do this. The second one waits and then finds everything ready.
        using var turn = Enter(@"Local\Katvera-ready-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(paths.Ready.ToUpperInvariant())))[..16]);
        lock (Http)
        {
            var parts = new Dictionary<string, double>();
            int shown = -1;
            // Downloads take most of the time, so they get 70 percent.
            var downloaded = FillCache(wanted, (id, part) =>
            {
                lock (parts)
                {
                    parts[id] = part;
                    int percent = (int)(70 * parts.Values.Sum() / wanted.Length);
                    if (percent <= shown) return;
                    shown = percent;
                    progress?.Report(new(percent, false));
                }
            });
            // A newer download replaces the prepared folder.
            var old = wanted.Where(id => !IsReady(id)
                || File.GetLastWriteTimeUtc(Path.Combine(paths.Cache, Downloads[id].File)) > Directory.GetCreationTimeUtc(Path.Combine(paths.Ready, id))).ToArray();
            return downloaded & InstallOnce(old, (done, all) => progress?.Report(new(70 + 30 * done / all, true)));
        }
    }

    private sealed class Preparation(Mutex mutex) : IDisposable
    {
        public void Dispose()
        {
            mutex.ReleaseMutex();
            mutex.Dispose();
        }
    }

    // Machine-wide for this user, because all data folders share the one sandbox.
    private Preparation EnterPreparation()
    {
        var entered = Enter(@"Local\Katvera-preparation");
        try
        {
            // Katvera was closed during a preparation. Its sandbox has no window that the user could close.
            if (File.Exists(PreparationId))
            {
                Stop(File.ReadAllText(PreparationId).Trim());
                foreach (var left in Directory.GetDirectories(paths.Ready, "work-*")) Directory.Delete(left, true);
                File.Delete(PreparationId);
            }
        }
        catch (Exception) { } // The normal "already running" message covers this.
        return entered;
    }

    private static Preparation Enter(string name)
    {
        var mutex = new Mutex(false, name);
        try { mutex.WaitOne(); }
        catch (AbandonedMutexException) { }
        return new(mutex);
    }

    private static EventWaitHandle InterruptSignal() => new(false, EventResetMode.ManualReset, @"Local\Katvera-interrupt");

    public void InterruptPreparation()
    {
        using var signal = InterruptSignal();
        signal.Set();
    }

    private static (int Code, string Output) RunWsb(TimeSpan limit, params string[] args) => RunWsb(limit, null, args);

    private static (int Code, string Output) RunWsb(TimeSpan limit, WaitHandle? interrupt, params string[] args)
    {
        using var process = Process.Start(new ProcessStartInfo(Wsb, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        var output = process.StandardOutput.ReadToEndAsync();
        using var exited = new ManualResetEvent(false);
        process.Exited += (_, _) => { try { exited.Set(); } catch (ObjectDisposedException) { } };
        process.EnableRaisingEvents = true;
        if (interrupt == null ? process.WaitForExit(limit) : WaitHandle.WaitAny([exited, interrupt], limit) == 0) return (process.ExitCode, output.Result);
        process.Kill();
        return (-1, "");
    }

    /// <summary>False when one of the apps could not be prepared. Those are then installed in each sandbox, as before.</summary>
    private bool InstallOnce(string[] ids, Action<int, int>? progress = null)
    {
        ids = ids.Where(id => Downloads[id].Program != null && File.Exists(Path.Combine(paths.Cache, Downloads[id].File))).ToArray();
        if (ids.Length == 0) return true;
        if (!CanPrepare || CheckAvailability().State != SandboxState.Ready) return false;
        using var entered = EnterPreparation();
        if (AnyProcess()) return false;
        using var interrupt = InterruptSignal();
        interrupt.Reset();
        var work = Path.Combine(paths.Ready, "work-" + Guid.NewGuid().ToString("N"));
        string? sandbox = null;
        try
        {
            var setup = Directory.CreateDirectory(Path.Combine(work, "Setup")).FullName;
            var output = Directory.CreateDirectory(Path.Combine(work, "Output")).FullName;
            JsonStore.Write(Path.Combine(setup, "prepare.json"), ids.Select(id => new { Id = id, App = Downloads[id] }));
            File.WriteAllText(Path.Combine(setup, "prepare.ps1"), PrepareScript, Encoding.UTF8);
            XElement Map(string host, string guest, bool readOnly) => new("MappedFolder",
                new XElement("HostFolder", host), new XElement("SandboxFolder", guest), new XElement("ReadOnly", readOnly));
            var config = new XElement("Configuration", new XElement("Networking", "Disable"), new XElement("ClipboardRedirection", "Disable"),
                new XElement("AudioInput", "Disable"), new XElement("VideoInput", "Disable"), new XElement("MemoryInMB", 4096),
                new XElement("MappedFolders", Map(setup, @"C:\Katvera\Setup", true), Map(paths.Cache, @"C:\Katvera\Cache", true), Map(output, @"C:\Katvera\Output", false)));
            sandbox = Guid.NewGuid().ToString();
            File.WriteAllText(PreparationId, sandbox);
            if (RunWsb(TimeSpan.FromMinutes(2), "start", "--id", sandbox, "--config", config.ToString(SaveOptions.DisableFormatting)).Code != 0) return false;
            progress?.Invoke(0, ids.Length);
            using var watch = new Timer(_ =>
            {
                try { progress?.Invoke(Directory.GetFiles(output, "*.ok").Length, ids.Length); } catch (IOException) { }
            }, null, 1000, 1000);
            RunWsb(TimeSpan.FromMinutes(30), interrupt, "exec", "--id", sandbox, "-r", "System", "-c",
                @"powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\Katvera\Setup\prepare.ps1");
            Stop(sandbox);
            sandbox = null;
            bool complete = true;
            foreach (var id in ids)
            {
                // The guest writes this file last, so a half copied folder is never used.
                var made = Path.Combine(output, id);
                if (!File.Exists(made + ".ok") || !File.Exists(Path.Combine(made, Downloads[id].Program!))) { complete = false; continue; }
                var target = Path.Combine(paths.Ready, id);
                if (Directory.Exists(target)) Directory.Move(target, Path.Combine(work, "old-" + id));
                Directory.Move(made, target);
                Directory.SetCreationTimeUtc(target, DateTime.UtcNow);
            }
            return complete;
        }
        catch (Exception) { return false; }
        finally
        {
            if (sandbox != null) Stop(sandbox);
            try { File.Delete(PreparationId); if (Directory.Exists(work)) Directory.Delete(work, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static void Stop(string sandbox)
    {
        RunWsb(TimeSpan.FromSeconds(30), "stop", "--id", sandbox);
        for (var waited = Stopwatch.StartNew(); AnyProcess() && waited.Elapsed < TimeSpan.FromSeconds(20);) Thread.Sleep(200);
    }

    private const string PrepareScript = Functions + """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        if ($PSScriptRoot -ne 'C:\Katvera\Setup' -or !(Test-Path 'C:\Users\WDAGUtilityAccount')) { throw 'This script must run inside Windows Sandbox.' }
        Disable-SmartAppControl
        # Windows PowerShell 5 passes a JSON array on as one object, so loop over the variable.
        $items = Get-Content -LiteralPath "$PSScriptRoot\prepare.json" -Encoding UTF8 -Raw | ConvertFrom-Json
        foreach ($item in $items) {
            try {
                $file = Join-Path 'C:\Katvera\Cache' $item.app.file
                if (!(Test-Download $file $item.app.signer)) { throw "Invalid $($item.app.signer) signature." }
                if (!$item.app.portable) { Start-Program $file $item.app.arguments $true }
                if ($item.app.take) {
                    $out = (New-Item -ItemType Directory -Path "C:\Katvera\Output\$($item.id)" -Force).FullName
                    . ([scriptblock]::Create($item.app.take))
                    Set-Content -LiteralPath "$out.ok" -Value 'ok'
                    continue
                }
                $folder = [Environment]::ExpandEnvironmentVariables($item.app.folder)
                # Chrome keeps a second copy of itself in Installer.
                robocopy.exe $folder "C:\Katvera\Output\$($item.id)" /E /XD Installer /MT:16 /R:2 /W:1 /NFL /NDL /NP | Out-Null
                if ($LASTEXITCODE -ge 8) { throw "robocopy $LASTEXITCODE" }
                Set-Content -LiteralPath "C:\Katvera\Output\$($item.id).ok" -Value 'ok'
            } catch {
                Add-Content -LiteralPath 'C:\Katvera\Output\error.log' -Value "$($item.id): $($_.Exception.Message)" -Encoding UTF8
            }
        }
        """;
}
