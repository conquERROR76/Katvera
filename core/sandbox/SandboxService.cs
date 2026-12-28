using System.Diagnostics;
using System.Xml.Linq;
using Microsoft.Win32;

namespace Katvera.Core;

internal sealed partial class SandboxService(KatveraPaths paths) : ISandboxService
{
    private static string Executable => Path.Combine(Environment.SystemDirectory, "WindowsSandbox.exe");
    private record Download(string File, string Url, string Arguments);
    private static readonly Dictionary<string, Download> Downloads = new()
    {
        ["dotnet-desktop-8"] = new("windowsdesktop-runtime-8-win-x64.exe", "https://aka.ms/dotnet/8.0/windowsdesktop-runtime-win-x64.exe", "/install /quiet /norestart"),
        ["dotnet-desktop-10"] = new("windowsdesktop-runtime-10-win-x64.exe", "https://aka.ms/dotnet/10.0/windowsdesktop-runtime-win-x64.exe", "/install /quiet /norestart"),
        ["webview2"] = new("MicrosoftEdgeWebview2Setup.exe", "https://go.microsoft.com/fwlink/p/?LinkId=2124703", "/silent /install"),
        ["vcredist-x64"] = new("VC_redist.x64.exe", "https://aka.ms/vs/17/release/vc_redist.x64.exe", "/install /quiet /norestart")
    };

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

    public LaunchResult Launch(string wsbPath)
    {
        var status = CheckAvailability();
        if (status.State != SandboxState.Ready) return new(false, status.Message);
        if (!File.Exists(wsbPath) || !IgnoreCase.Equals(Path.GetExtension(wsbPath), ".wsb"))
            return new(false, new("Sandbox yapılandırması bulunamadı.", "Sandbox configuration not found."));
        try
        {
            using var process = Process.Start(new ProcessStartInfo(Executable) { UseShellExecute = false, ArgumentList = { Path.GetFullPath(wsbPath) } });
            return process == null ? new(false, new("Sandbox başlatılamadı.", "Could not start the sandbox.")) : new(true);
        }
        catch (Exception ex) { return new(false, new($"Sandbox başlatılamadı. {ex.Message}", $"Could not start the sandbox. {ex.Message}")); }
    }

    public string Prepare(CloneProfile? profile, EnvironmentTemplate template)
    {
        var error = Validate(template).FirstOrDefault(i => i.Severity == IssueSeverity.Error);
        if (error != null) throw new InvalidOperationException(error.Message.Tr).WithText(error.Message.Tr, error.Message.En);
        if (profile != null && (!Path.IsPathFullyQualified(profile.ExecutablePath) || !File.Exists(profile.ExecutablePath)
            || !SafeFolder(Path.GetDirectoryName(Path.GetFullPath(profile.ExecutablePath))!)))
            throw new InvalidOperationException("Uygulama veya klasörü geçersiz.").WithText("Uygulama veya klasörü geçersiz.", "Invalid application or folder.");

        var run = Path.Combine(paths.SandboxRuns, Guid.NewGuid().ToString("N"));
        var setup = Directory.CreateDirectory(Path.Combine(run, "Setup")).FullName;
        var folders = new XElement("MappedFolders");
        void Map(string host, string guest, bool readOnly = true) => folders.Add(new XElement("MappedFolder",
            new XElement("HostFolder", Normalize(host)), new XElement("SandboxFolder", guest), new XElement("ReadOnly", readOnly)));
        Map(setup, @"C:\Katvera\Setup");
        int index = 0;
        foreach (var folder in template.SharedFolders) Map(folder.HostPath, $@"C:\Katvera\Shared\{++index}", folder.ReadOnly);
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
        if (profile != null) Map(Path.GetDirectoryName(Path.GetFullPath(profile.ExecutablePath))!, @"C:\Katvera\App");
        JsonStore.Write(Path.Combine(setup, "setup.json"), new
        {
            template.Theme, Dependencies = template.Dependencies.Select(id => Downloads[id]), Apps = apps,
            Profile = profile == null ? null : new { File = Path.Combine(@"C:\Katvera\App", Path.GetFileName(profile.ExecutablePath)), Arguments = Arguments(profile.ExtraArguments) }
        });
        File.WriteAllText(Path.Combine(setup, "setup.ps1"), Script, System.Text.Encoding.UTF8);
        static XElement Toggle(string name, bool enabled) => new(name, enabled ? "Enable" : "Disable");
        var document = new XDocument(new XElement("Configuration",
            Toggle("vGPU", template.VirtualGpu), Toggle("Networking", template.Networking),
            Toggle("AudioInput", template.Microphone), Toggle("VideoInput", template.Camera),
            Toggle("ClipboardRedirection", template.Clipboard), Toggle("PrinterRedirection", false),
            new XElement("MemoryInMB", Math.Max(2048, template.MemoryInMB ?? 4096)), folders,
            new XElement("LogonCommand", new XElement("Command",
                @"powershell.exe -NoProfile -ExecutionPolicy Bypass -File C:\Katvera\Setup\setup.ps1"))));
        var path = Path.Combine(run, "Katvera.wsb");
        document.Save(path);
        return path;
    }

    // Windows PowerShell 5 joins Start-Process arguments with spaces.
    private static string Arguments(IEnumerable<string> args) => string.Join(" ", args.Select(arg =>
    {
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
