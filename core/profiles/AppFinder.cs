using System.Runtime.InteropServices;

namespace Katvera.Core;

/// <summary>Turns what the user right-clicked into the program that a clone starts.</summary>
public static class AppFinder
{
    private static readonly string[] Helpers = ["unins", "setup", "install", "update", "crash", "report", "helper", "elevat", "service", "squirrel"];

    /// <summary>Follows a shortcut. In a folder, finds its main program. Null when there is none or no clear one.</summary>
    public static string? Find(string path)
    {
        path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        if (path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)) path = Target(path);
        if (Directory.Exists(path)) return MainProgram(path);
        if (!File.Exists(path) || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;
        // Squirrel shortcuts start Update.exe, and the app itself is in the newest version folder next to it.
        var folder = Path.GetDirectoryName(path)!;
        if (!Path.GetFileName(path).Equals("Update.exe", StringComparison.OrdinalIgnoreCase)) return path;
        return Directory.GetDirectories(folder, "app-*").OrderByDescending(d => Version.TryParse(Path.GetFileName(d)[4..], out var v) ? v : new Version(0, 0))
            .Select(MainProgram).FirstOrDefault(p => p != null);
    }

    private static string? MainProgram(string folder)
    {
        var programs = new DirectoryInfo(folder).GetFiles("*.exe")
            .Where(f => !Helpers.Any(h => f.Name.Contains(h, StringComparison.OrdinalIgnoreCase))).ToArray();
        if (programs.Length <= 1) return programs.FirstOrDefault()?.FullName;
        static string Plain(string text) => new(text.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
        var name = Plain(Path.GetFileName(folder));
        // "Mozilla Firefox" holds firefox.exe. The closest name wins.
        return (programs.Select(f => (File: f, Plain: Plain(Path.GetFileNameWithoutExtension(f.Name))))
                .Where(p => p.Plain.Length > 2 && (name.Contains(p.Plain) || p.Plain.Contains(name))).OrderBy(p => Math.Abs(p.Plain.Length - name.Length)).FirstOrDefault().File
            ?? (File.Exists(Path.Combine(folder, "resources", "app.asar")) ? programs.MaxBy(f => f.Length) : null))?.FullName;
    }

    private static string Target(string shortcut)
    {
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        try
        {
            dynamic link = shell.CreateShortcut(shortcut);
            try { return (string)link.TargetPath is { Length: > 0 } target ? target : shortcut; }
            finally { Marshal.FinalReleaseComObject(link); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }
}
