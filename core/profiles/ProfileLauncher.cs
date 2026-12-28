using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Katvera.Core;

internal sealed class ProfileLauncher(KatveraPaths paths, ISettingsStore settings, ProfileStore profiles,
    IMethodAdvisor advisor, ISandboxService sandbox, ITemplateStore templates) : IProfileLauncher
{
    public LaunchResult Launch(CloneProfile profile)
    {
        try
        {
            var recommendation = advisor.Recommend(profile.ExecutablePath);
            var option = recommendation.Options.FirstOrDefault(o => o.Method == profile.Method);
            if (option == null || !option.Available)
                return new(false, option?.Reason ?? new("Bilinmeyen yöntem.", "Unknown method."));
            if (!Path.IsPathFullyQualified(profile.ExecutablePath) || !File.Exists(profile.ExecutablePath))
                return new(false, new("Uygulama dosyası bulunamadı.", "Application file not found."));
            switch (profile.Method)
            {
                case IsolationMethod.LightProfile:
                    var entry = recommendation.Compatibility!;
                    if (profile.ExtraArguments.Any(OverridesProfile))
                        return new(false, new("Ek bağımsız değişkenler profil klasörünü değiştiremez.", "Extra arguments cannot override the profile folder."));
                    var folder = paths.ProfileData(profile.Id);
                    profiles.EnsureSafe(folder);
                    Directory.CreateDirectory(folder);
                    var info = new ProcessStartInfo(profile.ExecutablePath)
                    {
                        UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(profile.ExecutablePath)!
                    };
                    foreach (var arg in entry.LightProfileArguments) info.ArgumentList.Add(arg.Replace("{profileDir}", folder));
                    foreach (var arg in profile.ExtraArguments) info.ArgumentList.Add(arg);
                    foreach (var key in info.Environment.Keys.ToArray())
                        if (key.Equals("ELECTRON_RUN_AS_NODE", StringComparison.OrdinalIgnoreCase)
                            || key.StartsWith("VSCODE_", StringComparison.OrdinalIgnoreCase)) info.Environment.Remove(key);
                    using (var process = Process.Start(info))
                        if (process == null) return new(false, new("Uygulama başlatılamadı.", "Could not start the app."));
                    break;
                case IsolationMethod.WindowsSandbox:
                    var id = profile.TemplateId ?? settings.Load().DefaultTemplateId;
                    var template = id == null ? new EnvironmentTemplate { Id = "minimal", Name = new("Asgari", "Minimal") }
                        : templates.GetAll().FirstOrDefault(t => t.Id == id);
                    if (template == null) return new(false, new("Seçilen şablon bulunamadı.", "Selected template not found."));
                    var result = sandbox.Launch(sandbox.Prepare(profile, template));
                    if (!result.Success) return result;
                    break;
                default:
                    return new(false, option.Reason);
            }
            profiles.Save(profile with { LastLaunchedAt = DateTimeOffset.Now });
            return new(true);
        }
        catch (Exception ex)
        {
            return new(false, new($"Başlatma işlemi tamamlanamadı. {ex.Message}", $"Launch could not be completed. {ex.Message}"));
        }
    }

    private static bool OverridesProfile(string arg) => Regex.IsMatch(arg.TrimStart(),
        @"^[-/]+(?:user[-_]?data[-_]?dir(?:ectory)?|profile(?:[-_]?directory)?|extensions-dir|data-dir)(?:[=:\s]|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public Task<IReadOnlySet<Guid>> GetRunningAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => profiles.Running(profiles.GetAll().Where(p => p.Method == IsolationMethod.LightProfile)
            .Select(p => p.Id), cancellationToken), cancellationToken);

    public string CreateShortcut(CloneProfile profile, string katveraExecutable)
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (!Directory.Exists(desktop)) throw new DirectoryNotFoundException("Masaüstü bulunamadı.").WithText("Masaüstü bulunamadı.", "Desktop not found.");
        var name = string.Join("_", profile.Name.Split(Path.GetInvalidFileNameChars())).Trim().TrimEnd('.');
        if (name.Length > 100) name = name[..100];
        string temp = Path.Combine(desktop, Guid.NewGuid().ToString("N") + ".lnk");
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        try
        {
            dynamic shortcut = shell.CreateShortcut(temp);
            try
            {
                shortcut.TargetPath = Path.GetFullPath(katveraExecutable);
                shortcut.Arguments = $"--launch {profile.Id:D}";
                shortcut.WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(katveraExecutable));
                shortcut.IconLocation = profile.ExecutablePath + ",0";
                shortcut.Save();
            }
            finally { Marshal.FinalReleaseComObject(shortcut); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
        for (int i = 1; ; i++)
        {
            string suffix = i == 1 ? "" : $" ({i})";
            string path = Path.Combine(desktop, $"Katvera - {name}{suffix}.lnk");
            if (File.Exists(path) || Directory.Exists(path)) continue;
            File.Move(temp, path);
            return path;
        }
    }
}
