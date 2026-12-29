using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Katvera.Core;

internal sealed class ProfileLauncher(KatveraPaths paths, ISettingsStore settings, ProfileStore profiles,
    IMethodAdvisor advisor, ISandboxService sandbox, ITemplateStore templates, IVmService vm) : IProfileLauncher
{
    public LaunchResult Launch(CloneProfile profile, bool? withApps = null)
    {
        try
        {
            if (profile.Method == IsolationMethod.PersistentVm)
            {
                var opened = vm.Open(profile);
                if (opened.Success) profiles.MarkLaunched(profile);
                return opened;
            }
            // Updates move some apps to a new folder.
            var current = AppProbe.Current(profile.ExecutablePath);
            if (current != profile.ExecutablePath) profile = profiles.MarkMoved(profile, current);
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
                case IsolationMethod.WindowsSandbox or IsolationMethod.IsolatedClone:
                    // A clone that keeps its data is for daily use, and most apps need the network for that.
                    var id = profile.TemplateId ?? settings.Load().DefaultTemplateId ?? (profile.Method == IsolationMethod.IsolatedClone ? SandboxModes.Normal : null);
                    var template = id == null ? new EnvironmentTemplate { Id = "minimal", Name = new("Asgari", "Minimal") }
                        : templates.GetAll().FirstOrDefault(t => t.Id == id);
                    if (template == null) return new(false, new("Seçilen şablon bulunamadı.", "Selected template not found."));
                    if (profile.Method == IsolationMethod.IsolatedClone)
                    {
                        profiles.EnsureSafe(paths.ProfileData(profile.Id));
                        Directory.CreateDirectory(paths.ProfileData(profile.Id));
                    }
                    sandbox.InterruptPreparation();
                    if (sandbox.IsRunning()) return new(false, SandboxService.AlreadyRunning);
                    sandbox.RefreshCache(template, withApps);
                    var result = sandbox.Launch(sandbox.Prepare(profile, template, withApps));
                    if (!result.Success) return result;
                    break;
                default:
                    return new(false, option.Reason);
            }
            profiles.MarkLaunched(profile);
            return new(true);
        }
        catch (Exception ex)
        {
            var text = ex.GetLocalizedText() ?? new(ex.Message, ex.Message);
            return new(false, new($"Başlatma işlemi tamamlanamadı. {text.Tr}", $"Launch could not be completed. {text.En}"));
        }
    }

    private static bool OverridesProfile(string arg) => Regex.IsMatch(arg.TrimStart(),
        @"^[-/]+(?:user[-_]?data[-_]?dir(?:ectory)?|profile(?:[-_]?directory)?|extensions-dir|data-dir|workdir)(?:[=:\s]|$)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public Task<IReadOnlySet<Guid>> GetRunningAsync(CancellationToken cancellationToken = default) =>
        Task.Run(() => profiles.Running(profiles.GetAll().Select(p => p.Id), cancellationToken), cancellationToken);
}
