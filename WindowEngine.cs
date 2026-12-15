using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Centrum;

internal sealed class WindowEngine : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 3, EVENT_OBJECT_SHOW = 0x8002, GA_ROOT = 2;
    private const int OBJID_WINDOW = 0, CHILDID_SELF = 0, GW_STYLE = -16, GW_EXSTYLE = -20;
    private const int WS_CHILD = unchecked((int)0x40000000), WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
    private const int SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_NOSIZE = 1;
    private const int CenterHotkeyId = 1, AutomaticHotkeyId = 2;
    private static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Centrum", "settings.json");
    private readonly nint _owner;
    private readonly Action<string> _status;
    private readonly WinEventProc _callback;
    private readonly object _showGate = new();
    private readonly Dictionary<nint, long> _recentlyScheduled = new();
    private readonly List<AppRule> _appRules = new();
    private nint _foregroundHook, _showHook, _lastForeground;
    private volatile bool _automatic;
    private bool _centerRegistered, _autoRegistered;
    private int _centerModifiers = 2 | 4, _autoModifiers = 2 | 4;
    private uint _centerKey = 0x78, _autoKey = 0x79;

    internal delegate nint SubclassProc(nint hwnd, uint msg, nuint wParam, nint lParam, nuint id, nuint data);
    private delegate void WinEventProc(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint time);
    internal event Action<nint>? ForegroundWindowChanged;

    internal string CenterShortcutLabel => FormatShortcut(_centerModifiers, _centerKey);
    internal string AutomaticShortcutLabel => FormatShortcut(_autoModifiers, _autoKey);
    internal bool SettingsSaved { get; private set; } = true;
    internal IReadOnlyList<AppRule> AppRules => _appRules;
    internal int GetShortcutModifiers(int id) => id == CenterHotkeyId ? _centerModifiers : _autoModifiers;
    internal int GetShortcutKeyIndex(int id) => (int)(id == CenterHotkeyId ? _centerKey : _autoKey) - 0x70;

    internal WindowEngine(nint owner, Action<string> status)
    {
        _owner = owner;
        _status = status;
        _callback = OnWinEvent;
        LoadSettings();
        _foregroundHook = Native.SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, _callback, 0, 0, 0);
    }

    internal void RegisterHotkeys()
    {
        _centerRegistered = Native.RegisterHotKey(_owner, CenterHotkeyId, _centerModifiers, _centerKey);
        _autoRegistered = Native.RegisterHotKey(_owner, AutomaticHotkeyId, _autoModifiers, _autoKey);
        if (!_centerRegistered && !_autoRegistered) _status("Aucun des deux raccourcis n’a pu être enregistré. Modifie-les ci-dessous.");
        else if (!_centerRegistered) _status("Le raccourci de centrage est indisponible. Modifie-le ci-dessous.");
        else if (!_autoRegistered) _status("Le raccourci automatique est indisponible. Modifie-le ci-dessous.");
    }

    internal bool ChangeHotkey(int id, int modifiers, uint key)
    {
        if (id is not (CenterHotkeyId or AutomaticHotkeyId) || modifiers == 0) return false;

        int oldMods = id == CenterHotkeyId ? _centerModifiers : _autoModifiers;
        uint oldKey = id == CenterHotkeyId ? _centerKey : _autoKey;
        Native.UnregisterHotKey(_owner, id);
        if (!Native.RegisterHotKey(_owner, id, modifiers, key))
        {
            bool restored = Native.RegisterHotKey(_owner, id, oldMods, oldKey);
            if (id == CenterHotkeyId) _centerRegistered = restored; else _autoRegistered = restored;
            return false;
        }

        if (id == CenterHotkeyId)
        {
            _centerModifiers = modifiers;
            _centerKey = key;
            _centerRegistered = true;
        }
        else
        {
            _autoModifiers = modifiers;
            _autoKey = key;
            _autoRegistered = true;
        }

        SettingsSaved = SaveSettings();
        return true;
    }

    internal void CenterMainWindow()
    {
        RECT window;
        if (!Native.GetWindowRect(_owner, out window)) return;
        nint monitor = Native.MonitorFromWindow(_owner, 2);
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == 0 || !Native.GetMonitorInfo(monitor, ref info)) return;
        int width = window.Right - window.Left, height = window.Bottom - window.Top;
        int x = info.Work.Left + (info.Work.Right - info.Work.Left - width) / 2;
        int y = info.Work.Top + (info.Work.Bottom - info.Work.Top - height) / 2;
        Native.SetWindowPos(_owner, 0, x, y, 0, 0, SWP_NOZORDER | SWP_NOACTIVATE | SWP_NOSIZE);
    }
    internal void SetAppRule(string processName, bool centerAutomatically)
    {
        string normalized = Path.GetFileNameWithoutExtension(processName.Trim());
        if (string.IsNullOrWhiteSpace(normalized)) return;
        _appRules.RemoveAll(rule => rule.ProcessName.Equals(normalized, StringComparison.OrdinalIgnoreCase));
        _appRules.Add(new AppRule(normalized, centerAutomatically));
        SettingsSaved = SaveSettings();
    }

    internal void RememberForeground(nint hwnd) { if (CanMove(hwnd)) _lastForeground = hwnd; }

    internal void PrimeForegroundTarget()
    {
        var candidate = Native.GetWindow(_owner, 2);
        for (int i = 0; candidate != 0 && i < 100; i++, candidate = Native.GetWindow(candidate, 2))
            if (CanMove(candidate)) { _lastForeground = candidate; return; }
    }

    internal void CenterLastForeground()
    {
        if (_lastForeground != 0 && Center(_lastForeground)) _status("Fenêtre centrée.");
        else _status("Aucune fenêtre compatible à centrer.");
    }

    internal bool SetAutomatic(bool enabled)
    {
        _automatic = enabled;
        if (enabled && _showHook == 0)
        {
            _showHook = Native.SetWinEventHook(EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, 0, _callback, 0, 0, 0);
            if (_showHook == 0) { _automatic = false; _status("Le centrage automatique n’a pas pu démarrer."); }
        }
        else if (!enabled && _showHook != 0)
        {
            Native.UnhookWinEvent(_showHook);
            _showHook = 0;
        }
        return _automatic;
    }

    private void OnWinEvent(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint time)
    {
        try
        {
            if (evt == EVENT_SYSTEM_FOREGROUND && hwnd != _owner)
            {
                ForegroundWindowChanged?.Invoke(hwnd);
                return;
            }
            if (evt != EVENT_OBJECT_SHOW || !_automatic || obj != OBJID_WINDOW || child != CHILDID_SELF) return;

            nint root = Native.GetAncestor(hwnd, GA_ROOT);
            if (root == 0 || !CanMove(root) || ProcessId(root) == (uint)Environment.ProcessId || !ShouldCenterAutomatically(root)) return;

            long now = Environment.TickCount64;
            lock (_showGate)
            {
                if (_recentlyScheduled.TryGetValue(root, out long previous) && now - previous < 1500) return;
                _recentlyScheduled[root] = now;
                if (_recentlyScheduled.Count > 128)
                {
                    foreach (var stale in _recentlyScheduled.Where(pair => now - pair.Value >= 1500).Select(pair => pair.Key).ToArray())
                        _recentlyScheduled.Remove(stale);
                }
            }
            _ = CenterShownWindowAsync(root);
        }
        catch
        {
            _status("Un événement de fenêtre n’a pas pu être traité.");
        }
    }

    private async Task CenterShownWindowAsync(nint hwnd)
    {
        await Task.Delay(250).ConfigureAwait(false);
        if (!_automatic || !CanMove(hwnd)) return;
        Center(hwnd);
    }

    private bool ShouldCenterAutomatically(nint hwnd)
    {
        try
        {
            string processName = Process.GetProcessById((int)ProcessId(hwnd)).ProcessName;
            var rule = _appRules.FirstOrDefault(item => item.ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase));
            return rule?.CenterAutomatically ?? true;
        }
        catch { return false; }
    }

    private bool CanMove(nint hwnd)
    {
        if (hwnd == 0 || hwnd == _owner || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd)) return false;
        int style = Native.GetWindowLong(hwnd, GW_STYLE), ex = Native.GetWindowLong(hwnd, GW_EXSTYLE);
        if ((style & WS_CHILD) != 0 || (ex & WS_EX_TOOLWINDOW) != 0 || (ex & WS_EX_NOACTIVATE) != 0) return false;
        uint pid = ProcessId(hwnd); if (pid == 0 || pid == (uint)Environment.ProcessId) return false;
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

    private void LoadSettings()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var settings = JsonSerializer.Deserialize<ShortcutSettings>(File.ReadAllText(SettingsPath));
            if (settings is null) return;
            if (IsValidShortcut(settings.CenterModifiers, settings.CenterKey)) { _centerModifiers = settings.CenterModifiers; _centerKey = settings.CenterKey; }
            if (IsValidShortcut(settings.AutomaticModifiers, settings.AutomaticKey)) { _autoModifiers = settings.AutomaticModifiers; _autoKey = settings.AutomaticKey; }
            if (settings.AppRules is not null) _appRules.AddRange(settings.AppRules.Where(rule => !string.IsNullOrWhiteSpace(rule.ProcessName)).Take(100));
        }
        catch { _status("Les raccourcis enregistrés n’ont pas pu être chargés. Les raccourcis par défaut sont affichés."); }
    }

    private bool SaveSettings()
    {
        try
        {
            string? directory = Path.GetDirectoryName(SettingsPath);
            if (directory is null) return false;
            Directory.CreateDirectory(directory);
            string tempPath = SettingsPath + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(new ShortcutSettings(_centerModifiers, _centerKey, _autoModifiers, _autoKey, _appRules)));
            File.Move(tempPath, SettingsPath, true);
            return true;
        }
        catch { return false; }
    }

    private static bool IsValidShortcut(int modifiers, uint key) => modifiers != 0 && (modifiers & ~7) == 0 && key is >= 0x70 and <= 0x7B;
    private static string FormatShortcut(int modifiers, uint key)
    {
        var parts = new List<string>();
        if ((modifiers & 2) != 0) parts.Add("Ctrl");
        if ((modifiers & 4) != 0) parts.Add("Shift");
        if ((modifiers & 1) != 0) parts.Add("Alt");
        parts.Add("F" + (key - 0x6F));
        return string.Join(" + ", parts);
    }

    internal sealed record AppRule(string ProcessName, bool CenterAutomatically);
    private sealed record ShortcutSettings(int CenterModifiers, uint CenterKey, int AutomaticModifiers, uint AutomaticKey, List<AppRule>? AppRules = null);
    private static uint ProcessId(nint hwnd) { Native.GetWindowThreadProcessId(hwnd, out uint pid); return pid; }
    private static string ClassName(nint hwnd) { var b = new StringBuilder(256); Native.GetClassName(hwnd, b, b.Capacity); return b.ToString(); }
    public void Dispose() { if (_foregroundHook != 0) Native.UnhookWinEvent(_foregroundHook); if (_showHook != 0) Native.UnhookWinEvent(_showHook); Native.UnregisterHotKey(_owner, CenterHotkeyId); Native.UnregisterHotKey(_owner, AutomaticHotkeyId); }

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









