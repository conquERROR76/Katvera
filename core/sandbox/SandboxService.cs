using System.Diagnostics;
using System.Security.Cryptography;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Katvera.Core;

internal sealed partial class SandboxService(KatveraPaths paths, ISettingsStore settings) : ISandboxService
{
    private static string Executable => Path.Combine(Environment.SystemDirectory, "WindowsSandbox.exe");
    internal static readonly LocalizedText AlreadyRunning = new(
        "Windows aynı anda tek sandbox açabiliyor. Önce açık olan Windows Sandbox penceresini kapatın.",
        "Windows can open only one sandbox at a time. Close the open Windows Sandbox window first.");
    public IReadOnlyList<ReadyApp> ReadyApps { get; } =
        Downloads.Where(d => d.Value.AppName != null).Select(d => new ReadyApp(d.Key, d.Value.AppName!)).ToArray();

    /// <summary>What the template asks for plus the apps that the user wants everywhere.</summary>
    private string[] Wanted(EnvironmentTemplate template, bool withApps) =>
        template.Dependencies.Concat(withApps ? AlwaysWanted() : []).Distinct().ToArray();

    /// <summary>
    /// The part that has to be installed now. An app from the settings that is not prepared yet is left out,
    /// because installing all of them would delay every sandbox. Windows versions that cannot prepare have no other way.
    /// </summary>
    private string[] Installs(EnvironmentTemplate template, bool withApps) => Wanted(template, withApps)
        .Where(id => !IsReady(id) && (template.Dependencies.Contains(id) || (!CanPrepare && !Downloads[id].Portable))).ToArray();

    private AppSettings GeneralSettings()
    {
        try { return settings.Load(); }
        catch (Exception) { return new(); } // Unreadable settings must not block the sandbox.
    }

    private bool WithApps(bool? choice)
    {
        return choice ?? GeneralSettings().SandboxStart != SandboxStart.Empty;
    }

    public SandboxAvailability CheckAvailability()
    {
        var edition = Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "EditionID", "") as string ?? "";
        if (edition.StartsWith("Core", StringComparison.OrdinalIgnoreCase) || edition.StartsWith("Home", StringComparison.OrdinalIgnoreCase))
            return new(SandboxState.UnsupportedEdition, new("Windows Home, Windows Sandbox'ı desteklemez.", "Windows Home does not support Windows Sandbox."));
        if (!File.Exists(Executable))
            return new(SandboxState.NotInstalled, new("Windows Sandbox kurulu değil. Windows Özellikleri'nden Windows Sandbox'ı etkinleştirip bilgisayarı yeniden başlatın.",
                "Windows Sandbox is not installed. Turn it on in Windows Features, then restart your PC."));
        return new(SandboxState.Ready, new("Windows Sandbox hazır. Kapatınca oturum sıfırlanır.", "Windows Sandbox is ready. Closing it resets the session."));
    }

    /// <summary>Waits for a hidden preparation, because it uses the only sandbox that Windows allows.</summary>
    public bool IsRunning()
    {
        using (EnterPreparation()) return AnyProcess();
    }

    // The last name is the VM itself. It also covers sandboxes started without a window by wsb.exe.
    private static bool AnyProcess() => new[] { "WindowsSandboxRemoteSession", "WindowsSandboxClient", "vmmemWindowsSandbox" }.Any(name =>
    {
        var found = Process.GetProcessesByName(name);
        foreach (var process in found) process.Dispose();
        return found.Length > 0;
    });

    public LaunchResult Launch(string wsbPath)
    {
        var status = CheckAvailability();
        if (status.State != SandboxState.Ready) return new(false, status.Message);
        if (!File.Exists(wsbPath) || !IgnoreCase.Equals(Path.GetExtension(wsbPath), ".wsb"))
            return new(false, new("Sandbox yapılandırması bulunamadı.", "Sandbox configuration not found."));
        if (IsRunning()) return new(false, AlreadyRunning);
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Executable) { UseShellExecute = false, ArgumentList = { Path.GetFullPath(wsbPath) } });
            if (process == null) return new(false, new("Sandbox başlatılamadı.", "Could not start the sandbox."));
            // Wait for the window so that a quick second launch sees this one.
            for (var waited = Stopwatch.StartNew(); waited.Elapsed < TimeSpan.FromSeconds(20); Thread.Sleep(200))
                if (IsRunning()) return new(true);
            return new(false, new("Windows Sandbox 20 saniye içinde açılmadı.", "Windows Sandbox did not open within 20 seconds."));
        }
        catch (Exception ex) { return new(false, new($"Sandbox başlatılamadı. {ex.Message}", $"Could not start the sandbox. {ex.Message}")); }
    }

    public string Prepare(CloneProfile? profile, EnvironmentTemplate template, bool? withApps = null) => Prepare(profile, template, WithApps(withApps), null);

    /// <summary>Programs that Smart App Control would stop, although trying them is the point here.</summary>
    private static readonly string[] Programs = [".exe", ".msi", ".com", ".scr"];

    public LaunchResult Open(EnvironmentTemplate template, bool? withApps = null)
    {
        try
        {
            var status = CheckAvailability();
            if (status.State != SandboxState.Ready) return new(false, status.Message);
            InterruptPreparation();
            if (IsRunning()) return new(false, AlreadyRunning);
            RefreshCache(template, withApps);
            return Launch(Prepare(null, template, withApps));
        }
        catch (Exception ex)
        {
            var text = ex.GetLocalizedText() ?? new(ex.Message, ex.Message);
            return new(false, new($"Sandbox başlatılamadı. {text.Tr}", $"Could not start the sandbox. {text.En}"));
        }
    }

    public LaunchResult OpenFile(string file, EnvironmentTemplate template, bool? withApps = null)
    {
        try
        {
            file = Path.TrimEndingDirectorySeparator(file);
            bool isFolder = Directory.Exists(file);
            if (!isFolder && !File.Exists(file)) return new(false, new("Dosya bulunamadı.", "File not found."));
            if (isFolder && !SafeFolder(file)) return new(false, new("Bu klasör korunuyor. Bir alt klasör seçin.", "This folder is protected. Choose a subfolder."));
            var status = CheckAvailability();
            if (status.State != SandboxState.Ready) return new(false, status.Message);
            InterruptPreparation();
            if (IsRunning()) return new(false, AlreadyRunning);
            // A copy, so neither the original nor its neighbours are reachable. The last copy is no longer needed.
            var folder = Path.Combine(paths.SandboxRun(FileRun), "File");
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
            var copy = Path.Combine(Directory.CreateDirectory(folder).FullName, Path.GetFileName(file));
            if (isFolder) CopyFolder(file, copy);
            else
            {
                File.Copy(file, copy);
                File.SetAttributes(copy, FileAttributes.Normal);
            }
            RefreshCache(template, withApps);
            return Launch(Prepare(null, template, WithApps(withApps), copy));
        }
        catch (Exception ex)
        {
            var text = ex.GetLocalizedText() ?? new(ex.Message, ex.Message);
            return new(false, new($"Dosya sandbox'ta açılamadı. {text.Tr}", $"Could not open the file in a sandbox. {text.En}"));
        }
    }

    // Links are skipped. They could lead out of the chosen folder.
    private static void CopyFolder(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var entry in new DirectoryInfo(source).EnumerateFileSystemInfos())
        {
            if (entry.LinkTarget != null) continue;
            var copy = Path.Combine(target, entry.Name);
            if (entry is FileInfo info) info.CopyTo(copy).Attributes = FileAttributes.Normal;
            else CopyFolder(entry.FullName, copy);
        }
    }

    private static readonly Guid FileRun = new("00000000-0000-0000-0000-00000000f11e");
    private static readonly HttpClient Http = CreateHttp();

    private static HttpClient CreateHttp()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Katvera");
        return http;
    }

    public bool RefreshCache(EnvironmentTemplate template, bool? withApps = null)
    {
        if (Installs(template, WithApps(withApps)).Length == 0) return true;
        // One at a time, so opening a sandbox waits for a running download instead of starting it again.
        lock (Http)
        {
            var ids = Installs(template, WithApps(withApps));
            return FillCache(ids) & InstallOnce(ids);
        }
    }

    private bool FillCache(string[] ids, Action<string, double>? progress = null)
    {
        int missing = 0;
        Parallel.ForEach(ids, new() { MaxDegreeOfParallelism = 4 }, id =>
        {
            // Entries with an installed key are already part of the sandbox image.
            if (!Downloads.TryGetValue(id, out var download) || download.InstalledKey != null || download.Web != null) return;
            var target = Path.Combine(paths.Cache, download.File);
            if (!File.Exists(target) || DateTime.UtcNow - File.GetLastWriteTimeUtc(target) >= TimeSpan.FromDays(30))
            {
                var temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
                try { Fetch(download, target, temp, part => progress?.Invoke(id, part)); }
                catch (Exception)
                {
                    // Offline or blocked. An older copy still works, and the sandbox downloads what is missing.
                    try { File.Delete(temp); } catch (IOException) { }
                    if (!File.Exists(target)) Interlocked.Increment(ref missing);
                }
            }
            progress?.Invoke(id, 1);
        });
        return missing == 0;
    }

    private void Fetch(Download download, string target, string temp, Action<double> progress)
    {
        var (url, sha) = (download.Url, (string?)null);
        if (download.Latest is { } latest)
            (url, sha) = latest.Find(Http.GetStringAsync(latest.Page).GetAwaiter().GetResult()) ?? throw new InvalidDataException(latest.Page);
        if (download.Signer == null && sha == null) throw new InvalidDataException(download.File);
        Directory.CreateDirectory(paths.Cache);
        using (var response = Http.Send(new(HttpMethod.Get, url), HttpCompletionOption.ResponseHeadersRead))
        {
            response.EnsureSuccessStatusCode();
            using var body = response.Content.ReadAsStream();
            using var stream = File.Create(temp);
            var length = response.Content.Headers.ContentLength;
            var buffer = new byte[1 << 20];
            // A connection that stops without an error would otherwise wait forever.
            using var stalled = new CancellationTokenSource();
            int Next()
            {
                stalled.CancelAfter(TimeSpan.FromMinutes(1));
                return body.ReadAsync(buffer, stalled.Token).AsTask().GetAwaiter().GetResult();
            }
            for (int read; (read = Next()) > 0;)
            {
                stream.Write(buffer, 0, read);
                if (length > 0) progress((double)stream.Length / length.Value);
            }
            if (length != null && length != stream.Length) throw new IOException(download.File);
            stream.Position = 0;
            if (sha != null && !Convert.ToHexString(SHA256.HashData(stream)).Equals(sha, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(download.File);
        }
        // The sandbox checks unsigned files against this. Its view of the cache is read-only.
        if (download.Signer == null) File.WriteAllText(target + ".sha256", sha!.ToUpperInvariant());
        File.Move(temp, target, true);
    }

    private string Prepare(CloneProfile? profile, EnvironmentTemplate template, bool withApps, string? openFile)
    {
        var general = GeneralSettings();
        if (template.Id == SandboxModes.Shared) template = template with { SharedFolders = general.SharedFolders };
        var error = Validate(template).FirstOrDefault(i => i.Severity == IssueSeverity.Error);
        if (error != null) throw new InvalidOperationException(error.Message.Tr).WithText(error.Message.Tr, error.Message.En);
        if (profile != null && (!Path.IsPathFullyQualified(profile.ExecutablePath) || !File.Exists(profile.ExecutablePath)
            || !SafeFolder(Path.GetDirectoryName(Path.GetFullPath(profile.ExecutablePath))!)))
            throw new InvalidOperationException("Uygulama veya klasörü geçersiz.").WithText("Uygulama veya klasörü geçersiz.", "Invalid application or folder.");

        var run = paths.SandboxRun(openFile != null ? FileRun : profile?.Id);
        var setup = Directory.CreateDirectory(Path.Combine(run, "Setup")).FullName;
        var folders = new XElement("MappedFolders");
        void Map(string host, string guest, bool readOnly = true) => folders.Add(new XElement("MappedFolder",
            new XElement("HostFolder", Normalize(host)), new XElement("SandboxFolder", guest), new XElement("ReadOnly", readOnly)));
        Map(setup, @"C:\Katvera\Setup");
        int index = 0;
        var shared = template.SharedFolders.Select(folder =>
        {
            var guest = $@"C:\Katvera\Shared\{++index}";
            Map(folder.HostPath, guest, folder.ReadOnly);
            return new { Name = Path.GetFileName(Normalize(folder.HostPath)), Folder = guest };
        }).ToArray();
        var installerFolders = new Dictionary<string, string>(IgnoreCase);
        var apps = template.Apps.Select(app =>
        {
            string host = Path.GetDirectoryName(Path.GetFullPath(app.InstallerPath))!;
            if (!installerFolders.TryGetValue(host, out var guest))
            {
                guest = installerFolders[host] = $@"C:\Katvera\Installers\{installerFolders.Count}";
                Map(host, guest);
            }
            return new { app.Name, File = Path.Combine(guest, Path.GetFileName(app.InstallerPath)), Arguments = Arguments(app.Arguments) };
        }).ToArray();
        // Read-only, so nothing inside the sandbox can change what later sessions install.
        var installs = Installs(template, withApps);
        if (installs.Length > 0 && Directory.Exists(paths.Cache)) Map(paths.Cache, @"C:\Katvera\Cache");
        var ready = Wanted(template, withApps).Where(IsReady).ToArray();
        foreach (var id in ready.Where(id => Downloads[id].Web == null)) Map(Path.Combine(paths.Ready, id), $@"C:\Katvera\Ready\{id}");
        if (profile?.KeepOutput == true)
            Map(Directory.CreateDirectory(paths.OutputFolder(profile)).FullName, @"C:\Users\WDAGUtilityAccount\Desktop\Katvera Çıktılar", false);
        if (openFile != null)
            Map(Path.GetDirectoryName(openFile)!, @"C:\Katvera\File");
        bool persistent = profile?.Method == IsolationMethod.IsolatedClone;
        if (persistent) Map(paths.ProfileData(profile!.Id), @"C:\Katvera\Data", false);
        if (profile != null) Map(Path.GetDirectoryName(Path.GetFullPath(profile.ExecutablePath))!, @"C:\Katvera\App");
        JsonStore.Write(Path.Combine(setup, "setup.json"), new
        {
            Shared = shared, Persistent = persistent, IsFolder = openFile != null && Directory.Exists(openFile),
            OpenFile = openFile == null ? null : Path.GetFileName(openFile),
            template.Theme, Dependencies = installs.Select(id => Downloads[id]), Apps = apps,
            RunsProgram = openFile != null && Programs.Contains(Path.GetExtension(openFile), IgnoreCase),
            Ready = ready.Select(id => (Id: id, App: Downloads[id])).Select(r => new
            {
                r.Id, Name = r.App.AppName, Folder = $@"C:\Katvera\Ready\{r.Id}", File = $@"C:\Katvera\Ready\{r.Id}\{r.App.Program}",
                r.App.Group, r.App.Types, r.App.After, r.App.Web
            }),
            Keyboards = HostKeyboards(),
            Profile = profile == null ? null : new { File = Path.Combine(@"C:\Katvera\App", Path.GetFileName(profile.ExecutablePath)), Arguments = Arguments(profile.ExtraArguments) }
        });
        File.WriteAllText(Path.Combine(setup, "setup.ps1"), Script, System.Text.Encoding.UTF8);
        static XElement Toggle(string name, bool enabled) => new(name, enabled ? "Enable" : "Disable");
        // Logon commands run hidden. Installs take minutes, so give them a window that shows progress.
        var command = @"powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\Katvera\Setup\setup.ps1";
        if (installs.Length + template.Apps.Count > 0) command = "cmd.exe /c start \"Katvera\" " + command;
        // The strongest settings that Windows Sandbox has. Only useful when nothing is shared anyway.
        bool isolated = !template.Networking && !template.Clipboard && template.SharedFolders.Count == 0;
        var document = new XDocument(new XElement("Configuration",
            Toggle("vGPU", template.VirtualGpu), Toggle("Networking", template.Networking),
            Toggle("AudioInput", template.Microphone), Toggle("VideoInput", template.Camera),
            Toggle("ClipboardRedirection", template.Clipboard), Toggle("PrinterRedirection", false), Toggle("ProtectedClient", isolated),
            new XElement("MemoryInMB", Math.Max(2048, template.MemoryInMB ?? general.MemoryInMB)), folders,
            new XElement("LogonCommand", new XElement("Command", command))));
        var path = Path.Combine(run, "Katvera.wsb");
        document.Save(path);
        return path;
    }

    /// <summary>The user's keyboard layouts in their order, so typing in the sandbox feels the same.</summary>
    private static object[] HostKeyboards()
    {
        try
        {
            using var preload = Registry.CurrentUser.OpenSubKey(@"Keyboard Layout\Preload");
            using var substitutes = Registry.CurrentUser.OpenSubKey(@"Keyboard Layout\Substitutes");
            return (preload?.GetValueNames() ?? []).OrderBy(n => int.TryParse(n, out var i) ? i : int.MaxValue)
                .Select(n => preload!.GetValue(n) as string).Where(k => k?.Length == 8).Select(k =>
                {
                    int language = Convert.ToInt32(k![4..], 16);
                    var layout = substitutes?.GetValue(k) as string ?? k;
                    return (object)new { Language = System.Globalization.CultureInfo.GetCultureInfo(language).Name, Tip = $"{language:X4}:{layout.ToUpperInvariant()}" };
                }).ToArray();
        }
        catch (Exception) { return []; } // The sandbox then keeps its own layout.
    }

    // Windows PowerShell 5 joins Start-Process arguments with spaces.
    private static string Arguments(IEnumerable<string> args) => string.Join(" ", args.Select(arg =>
    {
        // msiexec rejects quoted switches, so quote only when needed.
        if (arg.Length > 0 && !arg.Any(c => c == '"' || char.IsWhiteSpace(c))) return arg;
        var result = new System.Text.StringBuilder("\"");
        int slashes = 0;
        foreach (char c in arg)
        {
            if (c == '\\') { slashes++; continue; }
            result.Append('\\', c == '"' ? 2 * slashes + 1 : slashes).Append(c);
            slashes = 0;
        }
        return result.Append('\\', 2 * slashes).Append('"').ToString();
    }));
}
