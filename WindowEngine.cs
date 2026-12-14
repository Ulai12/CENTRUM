using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.UI.Xaml;

namespace Centrum;

internal sealed class WindowEngine : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 3, EVENT_OBJECT_SHOW = 0x8002, GA_ROOT = 2;
    private const int OBJID_WINDOW = 0, CHILDID_SELF = 0, GW_STYLE = -16, GW_EXSTYLE = -20;
    private const int WS_CHILD = unchecked((int)0x40000000), WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private const int SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_NOSIZE = 1;
    private readonly nint _owner;
    private readonly Action<string> _status;
    private readonly WinEventProc _callback;
    private nint _foregroundHook, _showHook, _lastForeground;
    private bool _automatic;
    private int _centerModifiers = 2 | 4, _autoModifiers = 2 | 4;
    private uint _centerKey = 0x78, _autoKey = 0x79;

    internal delegate nint SubclassProc(nint hwnd, uint msg, nuint wParam, nint lParam, nuint id, nuint data);
    private delegate void WinEventProc(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint time);
    internal event Action<nint>? ForegroundWindowChanged;

    internal WindowEngine(nint owner, Action<string> status) { _owner = owner; _status = status; _callback = OnWinEvent; _foregroundHook = Native.SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, _callback, 0, 0, 0); }
    internal void RegisterHotkeys()
    {
        bool centerOk = Native.RegisterHotKey(_owner, 1, _centerModifiers, _centerKey);
        bool autoOk = Native.RegisterHotKey(_owner, 2, _autoModifiers, _autoKey);
        if (!centerOk || !autoOk) _status("A shortcut is already in use. Customize it below.");
    }
    internal bool ChangeHotkey(int id, int modifiers, uint key)
    {
        int oldMods = id == 1 ? _centerModifiers : _autoModifiers; uint oldKey = id == 1 ? _centerKey : _autoKey;
        Native.UnregisterHotKey(_owner, id);
        if (!Native.RegisterHotKey(_owner, id, modifiers, key)) { Native.RegisterHotKey(_owner, id, oldMods, oldKey); return false; }
        if (id == 1) { _centerModifiers = modifiers; _centerKey = key; } else { _autoModifiers = modifiers; _autoKey = key; }
        return true;
    }
    internal void RememberForeground(nint hwnd) { if (CanMove(hwnd)) _lastForeground = hwnd; }
    internal void PrimeForegroundTarget()
    {
        var candidate = Native.GetWindow(_owner, 2);
        for (int i = 0; candidate != 0 && i < 100; i++, candidate = Native.GetWindow(candidate, 2))
            if (CanMove(candidate)) { _lastForeground = candidate; return; }
    }
    internal void CenterLastForeground() { if (_lastForeground != 0 && Center(_lastForeground)) _status("Window centered."); else _status("No compatible window to center."); }
    internal void SetAutomatic(bool enabled)
    {
        _automatic = enabled;
        if (enabled && _showHook == 0) _showHook = Native.SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, 0, _callback, 0, 0, 0);
        if (!enabled && _showHook != 0) { Native.UnhookWinEvent(_showHook); _showHook = 0; }
    }
    private void OnWinEvent(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint time)
    {
        if (evt == EVENT_SYSTEM_FOREGROUND && hwnd != _owner) { ForegroundWindowChanged?.Invoke(hwnd); return; }
        if (evt == EVENT_OBJECT_SHOW && _automatic && obj == OBJID_WINDOW && child == CHILDID_SELF)
        {
            var root = Native.GetAncestor(hwnd, GA_ROOT);
            if (CanMove(root) && (uint)Process.GetCurrentProcess().Id != ProcessId(root)) Center(root);
        }
    }
    private bool CanMove(nint hwnd)
    {
        if (hwnd == 0 || hwnd == _owner || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd)) return false;
        int style = Native.GetWindowLong(hwnd, GW_STYLE), ex = Native.GetWindowLong(hwnd, GW_EXSTYLE);
        if ((style & WS_CHILD) != 0 || (ex & WS_EX_TOOLWINDOW) != 0 || (ex & WS_EX_NOACTIVATE) != 0) return false;
        uint pid = ProcessId(hwnd); if (pid == 0 || pid == (uint)Process.GetCurrentProcess().Id) return false;
        string cls = ClassName(hwnd);
        if (cls is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow" or "TopLevelWindowForOverflowXamlIsland" or "XamlExplorerHostIslandWindow" or "Windows.UI.Input.InputSite.WindowClass") return false;
        try { string p = Process.GetProcessById((int)pid).ProcessName; if (p is "ShellExperienceHost" or "StartMenuExperienceHost" or "SearchHost" or "Widgets" or "WidgetService" or "WidgetBoard" or "TextInputHost" or "LockApp") return false; } catch { return false; }
        RECT r; return Native.GetWindowRect(hwnd, out r) && r.Right - r.Left >= 120 && r.Bottom - r.Top >= 80;
    }
    private bool Center(nint hwnd)
    {
        hwnd = Native.GetAncestor(hwnd, GA_ROOT); if (!CanMove(hwnd)) return false;
        RECT r; if (!Native.GetWindowRect(hwnd, out r)) return false;
        var monitor = Native.MonitorFromWindow(hwnd, 2);
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == 0 || !Native.GetMonitorInfo(monitor, ref info)) return false;
        int areaWidth = info.Work.Right - info.Work.Left, areaHeight = info.Work.Bottom - info.Work.Top;
        int x = info.Work.Left + (areaWidth - (r.Right-r.Left))/2, y = info.Work.Top + (areaHeight - (r.Bottom-r.Top))/2;
        if (!Native.SetWindowPos(hwnd, 0, x, y, 0, 0, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOSIZE)) return false;
        RECT moved; return Native.GetWindowRect(hwnd, out moved) && Math.Abs(moved.Left-x) <= 2 && Math.Abs(moved.Top-y) <= 2;
    }
    private static uint ProcessId(nint hwnd) { Native.GetWindowThreadProcessId(hwnd, out uint pid); return pid; }
    private static string ClassName(nint hwnd) { var b = new StringBuilder(256); Native.GetClassName(hwnd, b, b.Capacity); return b.ToString(); }
    public void Dispose() { if (_foregroundHook != 0) Native.UnhookWinEvent(_foregroundHook); if (_showHook != 0) Native.UnhookWinEvent(_showHook); Native.UnregisterHotKey(_owner, 1); Native.UnregisterHotKey(_owner, 2); }
    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int Size; public RECT Monitor; public RECT Work; public uint Flags; }
    private static class Native
    {
        [DllImport("user32.dll")] internal static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc callback, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(nint hook);
        [DllImport("user32.dll")] internal static extern nint GetAncestor(nint hwnd, uint flags);
        [DllImport("user32.dll")] internal static extern nint GetWindow(nint hwnd, uint command);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint hwnd);
        [DllImport("user32.dll")] internal static extern bool IsIconic(nint hwnd);
        [DllImport("user32.dll")] internal static extern int GetWindowLong(nint hwnd, int index);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern int GetClassName(nint hwnd, StringBuilder name, int max);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint hwnd, out RECT rect);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, int flags);
        [DllImport("user32.dll")] internal static extern nint MonitorFromWindow(nint hwnd, uint flags);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] internal static extern bool GetMonitorInfo(nint monitor, ref MONITORINFO info);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(nint hwnd, int id, int modifiers, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint hwnd, int id);
    }
}

