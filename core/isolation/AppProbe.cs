using Microsoft.Win32;

namespace Katvera.Core;

/// <summary>Recognises apps that the catalog does not list, and finds them again after an update moved them.</summary>
internal static class AppProbe
{
    private const string Packages = @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    /// <summary>Chromium and Electron apps keep all their data in the folder given by --user-data-dir.</summary>
    internal static CompatibilityEntry? Detect(string executablePath)
    {
        try
        {
            if (!Path.IsPathFullyQualified(executablePath) || !File.Exists(executablePath)) return null;
            var folder = Path.GetDirectoryName(executablePath)!;
            bool electron = File.Exists(Path.Combine(folder, "resources", "app.asar")) || Directory.Exists(Path.Combine(folder, "resources", "app"));
            if (!electron) return null;
            var name = Path.GetFileNameWithoutExtension(executablePath);
            return new()
            {
                Id = "electron", Name = name, Executables = [Path.GetFileName(executablePath)],
                LightProfileStatus = CompatibilityStatus.Unverified, LightProfileArguments = ["--user-data-dir={profileDir}"],
                Notes = new("Electron tabanlı bir uygulama. Ayrı veri klasörüyle açılır. Bu uygulamada ayrıca denenmedi.",
                    "An Electron app. It opens with a separate data folder. This app was not tested by itself.")
            };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>
    /// Store apps and some installers put the version in the folder name, so an update removes the old path.
    /// Returns the path in the newest version, or the given path when nothing better exists.
    /// </summary>
    internal static string Current(string path)
    {
        if (File.Exists(path)) return path;
        try
        {
            var parts = path.Split('\\');
            int store = Array.FindIndex(parts, p => p.Equals("WindowsApps", StringComparison.OrdinalIgnoreCase));
            if (store > 0 && store + 1 < parts.Length && parts[store + 1].Split('_') is { Length: >= 5 } id)
            {
                var rest = string.Join('\\', parts[(store + 2)..]);
                return StoreFolders().Where(f => Path.GetFileName(f).Split('_') is { Length: >= 5 } other
                        && other[0].Equals(id[0], StringComparison.OrdinalIgnoreCase) && other[^1].Equals(id[^1], StringComparison.OrdinalIgnoreCase))
                    .Select(f => Path.Combine(f, rest)).FirstOrDefault(File.Exists) ?? path;
            }
            // Squirrel: ...\app-1.2.3\App.exe
            int app = Array.FindLastIndex(parts, p => p.StartsWith("app-", StringComparison.OrdinalIgnoreCase));
            if (app <= 0) return path;
            var tail = string.Join('\\', parts[(app + 1)..]);
            return Directory.GetDirectories(string.Join('\\', parts[..app]), "app-*")
                .OrderByDescending(d => Version.TryParse(Path.GetFileName(d)[4..], out var v) ? v : new Version(0, 0))
                .Select(d => Path.Combine(d, tail)).FirstOrDefault(File.Exists) ?? path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return path; }
    }

    private static IEnumerable<string> StoreFolders()
    {
        using var packages = Registry.CurrentUser.OpenSubKey(Packages);
        foreach (var name in packages?.GetSubKeyNames() ?? [])
        {
            using var package = packages!.OpenSubKey(name);
            if (package?.GetValue("PackageRootFolder") is string folder) yield return folder;
        }
    }

    /// <summary>Electron apps from the Microsoft Store. They have no file that the user could right-click.</summary>
    internal static IEnumerable<(CompatibilityEntry Entry, string Path)> StoreApps()
    {
        foreach (var folder in StoreFolders())
        {
            List<(CompatibilityEntry, string)> found = [];
            try
            {
                var manifest = System.Xml.Linq.XDocument.Load(Path.Combine(folder, "AppxManifest.xml"));
                var title = manifest.Descendants().FirstOrDefault(e => e.Name.LocalName == "DisplayName")?.Value;
                foreach (var app in manifest.Descendants().Where(e => e.Name.LocalName == "Application"))
                    if (app.Attribute("Executable")?.Value is { } file && Detect(Path.Combine(folder, file)) is { } entry)
                        found.Add((title is null || title.StartsWith("ms-resource", StringComparison.OrdinalIgnoreCase) ? entry : entry with { Name = title }, Path.Combine(folder, file)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException) { continue; }
            foreach (var pair in found) yield return pair;
        }
    }
}
