using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Katvera.Core;
using Microsoft.Win32;

namespace Katvera.App.Infrastructure;

/// <summary>
/// Desktop shortcut of a clone. Windows draws its arrow over the lower left corner of every .lnk file, exactly where the
/// Katvera mark is. So this is a file type of its own: an .ico image with the profile ID at the end, shown without extension.
/// </summary>
public static class CloneShortcut
{
    public const string Extension = ".katvera";
    private const string TypeName = "Katvera.Shortcut", Marker = "KATVERA:";
    private const int TailLength = 44; // Marker and a GUID in "D" format.

    private static string Desktop => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

    /// <summary>Call on the UI thread, because WPF draws the icon. Returns the path of the new file.</summary>
    public static string Create(CloneProfile profile)
    {
        Register();
        var name = KatveraPaths.SafeName(profile.Name);
        for (var i = 1; ; i++)
        {
            var path = Path.Combine(Desktop, name + (i == 1 ? "" : $" ({i})") + Extension);
            if (File.Exists(path) || Directory.Exists(path)) continue;
            Write(profile, path);
            return path;
        }
    }

    /// <summary>Redraws the clone's shortcuts after a change of its program.</summary>
    public static void Refresh(CloneProfile profile)
    {
        foreach (var path in Find(profile.Id)) Write(profile, path);
    }

    /// <summary>Removes the shortcuts of a clone that no longer exists.</summary>
    public static void Remove(Guid id)
    {
        foreach (var path in Find(id))
        {
            File.Delete(path);
            SHChangeNotify(0x4, 0x5, path, 0); // SHCNE_DELETE
        }
    }

    /// <summary>The profile that a shortcut opens. Null when the file is something else.</summary>
    public static Guid? Read(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length < TailLength) return null;
            stream.Seek(-TailLength, SeekOrigin.End);
            var tail = new byte[TailLength];
            stream.ReadExactly(tail);
            var text = Encoding.ASCII.GetString(tail);
            return text.StartsWith(Marker, StringComparison.Ordinal) && Guid.TryParseExact(text[Marker.Length..], "D", out var id) ? id : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static IEnumerable<string> Find(Guid id) => Directory.EnumerateFiles(Desktop, "*" + Extension).Where(p => Read(p) == id).ToList();

    private static void Write(CloneProfile profile, string path)
    {
        File.WriteAllBytes(path, [.. ProfileIcon.Build(profile), .. Encoding.ASCII.GetBytes($"{Marker}{profile.Id:D}")]);
        SHChangeNotify(0x2000, 0x5, path, 0); // SHCNE_UPDATEITEM, so Explorer redraws it.
    }

    public static void Unregister()
    {
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + Extension, false);
        Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + TypeName, false);
        SHChangeNotify(0x08000000, 0, null, 0);
    }

    private static void Register()
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Process path is unknown.");
        using (var extension = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Extension)) extension.SetValue("", TypeName);
        using var type = Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + TypeName);
        type.SetValue("", "Katvera");
        type.SetValue("NeverShowExt", "");
        using (var icon = type.CreateSubKey("DefaultIcon")) icon.SetValue("", "%1");
        using (var command = type.CreateSubKey(@"shell\open\command")) command.SetValue("", $"\"{executable}\" --launch \"%1\"");
        SHChangeNotify(0x08000000, 0, null, 0); // SHCNE_ASSOCCHANGED
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern void SHChangeNotify(int eventId, uint flags, string? item, nint other);
}
