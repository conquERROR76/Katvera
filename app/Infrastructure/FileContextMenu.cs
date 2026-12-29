using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Katvera.App.Infrastructure;

/// <summary>Right-click entries for files, folders and programs, only for this Windows user.</summary>
public static class FileContextMenu
{
    private const string Open = "Katvera.OpenInSandbox", Clone = "Katvera.Clone";

    // Explorer shows a verb name only once per file, so the archive text replaces the general one.
    private static readonly (string Class, string Verb, string Label, string Argument)[] Entries =
    [
        (@"*", Open, "Shell_OpenInSandbox", "--open-file"),
        (@"Directory", Open, "Shell_OpenInSandbox", "--open-file"),
        .. new[] { ".zip", ".rar", ".7z", ".tar", ".gz" }.Select(t => ($@"SystemFileAssociations\{t}", Open, "Shell_OpenArchive", "--open-file")),
        (@"SystemFileAssociations\.exe", Clone, "Shell_Clone", "--clone"),
        (@"lnkfile", Clone, "Shell_Clone", "--clone"),
        (@"Directory", Clone, "Shell_CloneFolder", "--clone")
    ];

    private static string KeyPath(string type, string verb) => $@"Software\Classes\{type}\shell\{verb}";

    public static bool IsEnabled
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath("*", Open));
            return key is not null;
        }
    }

    public static void Set(bool enabled, LocalizationService localization)
    {
        var executable = Environment.ProcessPath ?? throw new InvalidOperationException("Process path is unknown.");
        foreach (var (type, verb, label, argument) in Entries)
        {
            if (!enabled)
            {
                Registry.CurrentUser.DeleteSubKeyTree(KeyPath(type, verb), false);
                continue;
            }

            using var key = Registry.CurrentUser.CreateSubKey(KeyPath(type, verb));
            key.SetValue("MUIVerb", localization.GetString(label));
            key.SetValue("Icon", $"\"{executable}\"");
            using var command = key.CreateSubKey("command");
            command.SetValue("", $"\"{executable}\" {argument} \"%1\"");
        }

        // Explorer keeps old menus until it hears about the change.
        SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);
}
