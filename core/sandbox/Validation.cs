namespace Katvera.Core;

internal sealed partial class SandboxService
{
    private static readonly StringComparer IgnoreCase = StringComparer.OrdinalIgnoreCase;

    private bool SafeFolder(string folder)
    {
        if (!Path.IsPathFullyQualified(folder)) return false;
        // Normalize first. "//server/share" is a network path too.
        folder = Normalize(folder);
        if (!Directory.Exists(folder) || folder.StartsWith(@"\\", StringComparison.Ordinal))
            return false;
        var directory = new DirectoryInfo(folder);
        if (directory.Parent == null) return false;
        for (var current = directory; current != null; current = current.Parent)
            if (current.LinkTarget != null) return false;

        string[] protectedPaths =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetEnvironmentVariable("ProgramW6432") ?? "", paths.Root
        ];
        // A parent such as C:\Users would expose the protected folder inside it.
        return !protectedPaths.Where(p => p.Length > 0).Any(p => Contains(folder, p))
            && !Contains(Environment.GetFolderPath(Environment.SpecialFolder.Windows), folder)
            && !Contains(paths.Root, folder);
    }

    private static bool Contains(string parent, string path) =>
        (Normalize(path) + Path.DirectorySeparatorChar).StartsWith(Normalize(parent) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    public IReadOnlyList<TemplateIssue> Validate(EnvironmentTemplate template)
    {
        var issues = new List<TemplateIssue>();
        void Error(string setting, string tr, string en) => issues.Add(new(IssueSeverity.Error, setting, new(tr, en)));
        void Warn(string setting, string tr, string en) => issues.Add(new(IssueSeverity.Warning, setting, new(tr, en)));
        void Duplicate(string setting, string value) => Error(setting, $"Aynı öğe birden çok kez eklenmiş: {value}", $"Duplicate item: {value}");

        if (template.Method != IsolationMethod.WindowsSandbox)
            Error(nameof(template.Method), "Bu şablon Windows Sandbox için yapılandırılmamış.", "This template is not configured for Windows Sandbox.");
        if (template.SchemaVersion != 1)
            Error(nameof(template.SchemaVersion), "Yalnızca şema sürümü 1 destekleniyor.", "Only schema version 1 is supported.");
        if (!template.Networking && template.Dependencies.Count > 0)
            Error(nameof(template.Networking), "Bağımlılıkları indirmek için ağı açın.", "Enable networking to download dependencies.");
        var ids = new HashSet<string>(IgnoreCase);
        foreach (var id in template.Dependencies)
        {
            if (!ids.Add(id)) Duplicate(nameof(template.Dependencies), id);
            if (!Downloads.ContainsKey(id))
                Error(nameof(template.Dependencies), $"Bilinmeyen bağımlılık: {id}", $"Unknown dependency: {id}");
        }

        var folders = new HashSet<string>(IgnoreCase);
        foreach (var folder in template.SharedFolders)
        {
            if (!SafeFolder(folder.HostPath))
                Error(nameof(template.SharedFolders), $"Var olan, mutlak bir alt klasör seçin. Kök ve korunan klasörler paylaşılamaz: {folder.HostPath}",
                    $"Choose an existing absolute subfolder. Root and protected folders cannot be shared: {folder.HostPath}");
            else if (!folders.Add(Normalize(folder.HostPath))) Duplicate(nameof(template.SharedFolders), folder.HostPath);
            if (!folder.ReadOnly)
                Warn(nameof(template.SharedFolders), "Sandbox bu klasördeki ana bilgisayar dosyalarını değiştirebilir.", "The sandbox can modify host files in this folder.");
        }
        var files = new HashSet<string>(IgnoreCase);
        foreach (var app in template.Apps)
        {
            if (!Path.IsPathFullyQualified(app.InstallerPath) || !File.Exists(app.InstallerPath)
                || !SafeFolder(Path.GetDirectoryName(Path.GetFullPath(app.InstallerPath))!))
                Error(nameof(template.Apps), $"Yükleyici bulunamadı veya klasörü paylaşılamıyor: {app.InstallerPath}",
                    $"Installer is missing or its folder cannot be shared: {app.InstallerPath}");
            else if (!files.Add(Path.GetFullPath(app.InstallerPath))) Duplicate(nameof(template.Apps), app.InstallerPath);
            if (ids.Contains(app.Name) || ids.Any(id => Downloads.TryGetValue(id, out var download)
                && IgnoreCase.Equals(Path.GetFileName(app.InstallerPath), download.File)))
                Error(nameof(template.Apps), $"Bu bileşen bağımlılıklara zaten eklenmiş: {app.Name}", $"This component is already listed as a dependency: {app.Name}");
            if (!template.Networking && (app.InstallerPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                || app.InstallerPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase)))
                Error(nameof(template.Networking), "İndirme için ağ erişimi gerekir.", "Downloads require networking.");
        }
        if (template.Apps.Count > 0)
            Warn(nameof(template.Apps), "Yükleyicinin bulunduğu klasörün tamamı sandbox içinden okunabilir. Yükleyiciyi ayrı bir klasörde tutun.",
                "The sandbox can read the installer's entire folder. Keep the installer in a folder of its own.");
        if (template.Dependencies.Count + template.Apps.Count > 0)
            issues.Add(new(IssueSeverity.Info, template.Dependencies.Count > 0 ? nameof(template.Dependencies) : nameof(template.Apps), new(
                "Kurulumlar takılmasın diye sandbox içindeki Akıllı Uygulama Denetimi kapatılır. Bilgisayarınızdaki ayar değişmez.",
                "Smart App Control is turned off inside the sandbox so installs do not stall. The setting on your PC stays unchanged.")));
        foreach (var feature in template.WindowsFeatures.GroupBy(f => f, IgnoreCase).Where(g => g.Count() > 1))
            Duplicate(nameof(template.WindowsFeatures), feature.Key);

        if (template.Persistent) Warn(nameof(template.Persistent), "Windows Sandbox kapanınca tüm oturum verileri sıfırlanır.", "Windows Sandbox discards session data on close.");
        if (template.CpuCount.HasValue) Warn(nameof(template.CpuCount), "Windows Sandbox işlemci sayısını ayarlamayı desteklemez.", "Windows Sandbox has no CPU count setting.");
        if (template.WindowsFeatures.Count > 0) Warn(nameof(template.WindowsFeatures), "Bu sürüm Windows özelliklerini kurmaz.", "This version does not install Windows features.");
        if (template.Language != null) Warn(nameof(template.Language), "Bu sürüm dil ve bölge ayarlarını değiştirmez.", "This version leaves language and region settings unchanged.");
        if (template.MemoryInMB < 2048) Warn(nameof(template.MemoryInMB), "Windows belleği en az 2048 MB'a yükseltir.", "Windows raises memory to at least 2048 MB.");
        if (template.Networking) Warn(nameof(template.Networking), "Sandbox yerel ağa ve internete erişebilir.", "The sandbox can access the local network and the internet.");
        if (template.Clipboard) Warn(nameof(template.Clipboard), "Pano içeriği ana bilgisayarla paylaşılır.", "The clipboard is shared with the host.");
        if (template.Camera) Warn(nameof(template.Camera), "Sandbox kamerayı kullanabilir.", "The sandbox can access your camera.");
        if (template.Microphone) Warn(nameof(template.Microphone), "Sandbox mikrofonu kullanabilir.", "The sandbox can access your microphone.");
        return issues;
    }
}
