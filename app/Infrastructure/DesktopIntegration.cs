using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Katvera.Core;

namespace Katvera.App.Infrastructure;

/// <summary>Notification area icon and the global Ctrl+Alt+K key.</summary>
public sealed class DesktopIntegration : IDisposable
{
    private const int HotkeyId = 0x4B41, WmHotkey = 0x0312;
    private const uint AltControlNoRepeat = 0x4003, KeyK = 0x4B;
    private readonly HwndSource _source;
    private readonly Action<bool> _showQuickLaunch;
    private readonly Action _showMainWindow;
    private System.Windows.Forms.NotifyIcon? _icon;
    private bool _hotkey;

    /// <param name="showQuickLaunch">True when opened from the notification area.</param>
    public DesktopIntegration(Window window, Action<bool> showQuickLaunch, Action showMainWindow)
    {
        _showQuickLaunch = showQuickLaunch;
        _showMainWindow = showMainWindow;
        _source = HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle())!;
        _source.AddHook(OnMessage);
    }

    public bool HasTray => _icon is not null;

    /// <summary>False when another program owns the key.</summary>
    public bool Apply(AppSettings settings)
    {
        if (settings.Tray && _icon is null)
        {
            using var stream = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/katvera.ico")).Stream;
            _icon = new System.Windows.Forms.NotifyIcon { Icon = new System.Drawing.Icon(stream), Text = "Katvera", Visible = true };
            _icon.MouseUp += (_, _) => _showQuickLaunch(true);
            _icon.MouseDoubleClick += (_, _) => _showMainWindow();
        }
        else if (!settings.Tray)
        {
            RemoveIcon();
        }

        if (settings.Hotkey == _hotkey) return true;
        if (settings.Hotkey) return _hotkey = RegisterHotKey(_source.Handle, HotkeyId, AltControlNoRepeat, KeyK);
        UnregisterHotKey(_source.Handle, HotkeyId);
        _hotkey = false;
        return true;
    }

    private nint OnMessage(nint window, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == WmHotkey && wParam == HotkeyId)
        {
            handled = true;
            _showQuickLaunch(false);
        }

        return 0;
    }

    private void RemoveIcon()
    {
        if (_icon is null) return;
        _icon.Visible = false;
        _icon.Icon?.Dispose();
        _icon.Dispose();
        _icon = null;
    }

    public void Dispose()
    {
        RemoveIcon();
        if (_hotkey) UnregisterHotKey(_source.Handle, HotkeyId);
        _hotkey = false;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(nint window, int id);
}
