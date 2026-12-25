using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Centrum;

internal enum AutoCenterPolicy
{
    AllExceptExcluded = 0,
    OnlyAllowedApps = 1
}

internal enum CenterMonitorMode
{
    CurrentWindowMonitor = 0,
    CursorMonitor = 1,
    PrimaryMonitor = 2
}

internal enum CenterResult
{
    Centered,
    Maximized,
    Fullscreen,
    Unavailable
}

internal sealed class WindowEngine : IDisposable
{
    private const uint EVENT_SYSTEM_FOREGROUND = 3, EVENT_OBJECT_SHOW = 0x8002, GA_ROOT = 2;
    private const uint WINEVENT_SKIPOWNPROCESS = 0x0002, WM_QUIT = 0x0012;
    private const uint WM_KEYDOWN = 0x0100, WM_KEYUP = 0x0101, WM_SYSKEYDOWN = 0x0104, WM_SYSKEYUP = 0x0105;
    private const uint WM_APP = 0x8000, WM_SYNC_AUTO_HOOK = WM_APP + 1, WM_RUN_THREAD_ACTION = WM_APP + 2, WM_TRIGGER_HOTKEY = WM_APP + 3;
    private const uint PM_NOREMOVE = 0x0000, DWMWA_EXTENDED_FRAME_BOUNDS = 9, DWMWA_CLOAKED = 14;
    private const uint MONITOR_DEFAULTTOPRIMARY = 1, MONITOR_DEFAULTTONEAREST = 2;
    private const int OBJID_WINDOW = 0, CHILDID_SELF = 0, GW_STYLE = -16, GW_EXSTYLE = -20, SW_MINIMIZE = 6, SW_RESTORE = 9;
    private const int WS_CHILD = unchecked((int)0x40000000), WS_THICKFRAME = 0x00040000;
    private const int WS_EX_TOOLWINDOW = 0x00000080, WS_EX_APPWINDOW = 0x00040000, WS_EX_NOACTIVATE = 0x08000000;
    private const int SWP_NOZORDER = 4, SWP_NOACTIVATE = 0x10, SWP_NOSIZE = 1;
    private const int WH_KEYBOARD_LL = 13, MOD_NOREPEAT = 0x4000;
    private const int VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C;

    internal const int CenterHotkeyId = 1, AutomaticHotkeyId = 2, CenterAllHotkeyId = 3, NextMonitorHotkeyId = 4;
    internal static readonly int[] AllHotkeyIds = [CenterHotkeyId, AutomaticHotkeyId, CenterAllHotkeyId, NextMonitorHotkeyId];

    internal static readonly IReadOnlyList<ShortcutKeyOption> SupportedShortcutKeys = BuildSupportedShortcutKeys();

    private static readonly HashSet<string> ExcludedWindowClasses = new(StringComparer.OrdinalIgnoreCase)
    {
        "Progman", "WorkerW", "SHELLDLL_DefView", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
        "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow",
        "Windows.UI.Input.InputSite.WindowClass", "Shell_InputSwitchTopLevelWindow"
    };

    private static readonly HashSet<string> ExcludedShellProcesses = new(StringComparer.OrdinalIgnoreCase)
    {
        "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost", "Widgets", "WidgetService",
        "WidgetBoard", "TextInputHost", "LockApp", "ScreenClippingHost"
    };

    // Les données utilisateur doivent rester hors du dossier racine Velopack (%LocalAppData%\\Centrum),
    // qui est supprimé lors d'une désinstallation. %AppData%\\Centrum survit à ce cycle de vie.
    private static readonly string AppDataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Centrum");
    private static readonly string LegacyAppDataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Centrum");
    private static readonly string SettingsPath = Path.Combine(AppDataDir, "settings.json");
    private static readonly string LegacyAppearancePath = Path.Combine(AppDataDir, "appearance.txt");
    private static readonly string LegacySettingsPath = Path.Combine(LegacyAppDataDir, "settings.json");
    private static readonly string LegacyAppearanceSourcePath = Path.Combine(LegacyAppDataDir, "appearance.txt");

    private readonly nint _owner;
    private readonly uint _ownerProcessId;
    private readonly Action<string> _status;
    private readonly WinEventProc _callback;
    private readonly LowLevelKeyboardProc _keyboardCallback;
    private readonly Lock _stateGate = new();
    private readonly ConcurrentDictionary<nint, byte> _pendingCenters = new();
    private readonly ConcurrentQueue<Action> _threadActions = new();
    private readonly List<AppRule> _appRules = new();
    private readonly List<WindowSizeRule> _windowSizeRules = new();
    private readonly List<CenterHistoryEntry> _history = new();
    private readonly ManualResetEventSlim _loopReady = new(false);
    private readonly Thread _windowEventThread;

    private nint _foregroundHook, _showHook, _keyboardHook, _lastForeground;
    private volatile bool _automatic, _disposed;
    private volatile uint _windowEventThreadId;
    private bool _centerRegistered, _autoRegistered, _centerAllRegistered, _nextMonitorRegistered;
    private uint _lastHookKeyDown;
    private long _lastHookTriggerTick;

    private int _centerModifiers = 2 | 4, _autoModifiers = 2 | 4, _centerAllModifiers = 2 | 4, _nextMonitorModifiers = 2 | 4;
    private uint _centerKey = 0x78, _autoKey = 0x79, _centerAllKey = 0x7A, _nextMonitorKey = 0x7B;

    private AutoCenterPolicy _autoPolicy = AutoCenterPolicy.AllExceptExcluded;
    private CenterMonitorMode _monitorMode = CenterMonitorMode.CurrentWindowMonitor;
    private int _themeIndex;
    private int _backdropIndex;
    private bool _animationsEnabled = true;
    private bool _windowMotionEnabled;
    private bool _centerMainOnLaunch = true;
    private bool _autoOnLaunch;
    private bool _startMinimizedToTray;
    private bool _minimizeToTrayOnClose = true;
    private bool _restoreMaximizedOnManualCenter;
    private bool _skipFullscreenWindows = true;
    private int _autoDelayMs = 220;
    private int _sessionCenteredCount;

    internal delegate nint SubclassProc(nint hwnd, uint msg, nuint wParam, nint lParam, nuint id, nuint data);
    private delegate void WinEventProc(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint time);
    private delegate nint LowLevelKeyboardProc(int nCode, nuint wParam, nint lParam);
    private delegate bool EnumWindowsProc(nint hwnd, nint data);
    private delegate bool MonitorEnumProc(nint hMonitor, nint hdcMonitor, ref RECT lprcMonitor, nint dwData);

    internal event Action<nint>? ForegroundWindowChanged;
    internal event Action<bool>? AutomaticStateChanged;
    internal event Action<int>? HotkeyTriggered;
    internal event Action? WindowCentered;

    internal string CenterShortcutLabel => FormatShortcut(_centerModifiers, _centerKey);
    internal string AutomaticShortcutLabel => FormatShortcut(_autoModifiers, _autoKey);
    internal string CenterAllShortcutLabel => FormatShortcut(_centerAllModifiers, _centerAllKey);
    internal string NextMonitorShortcutLabel => FormatShortcut(_nextMonitorModifiers, _nextMonitorKey);
    internal bool SettingsSaved { get; private set; } = true;
    internal int SessionCenteredCount => Volatile.Read(ref _sessionCenteredCount);
    internal string SettingsDirectory => AppDataDir;
    internal AutoCenterPolicy AutoPolicy
    {
        get { lock (_stateGate) return _autoPolicy; }
        set { lock (_stateGate) { _autoPolicy = value; SettingsSaved = SaveSettingsLocked(); } }
    }

    internal CenterMonitorMode MonitorMode
    {
        get { lock (_stateGate) return _monitorMode; }
        set { lock (_stateGate) { _monitorMode = value; SettingsSaved = SaveSettingsLocked(); } }
    }

    internal int ThemeIndex
    {
        get { lock (_stateGate) return _themeIndex; }
        set { lock (_stateGate) { _themeIndex = Math.Clamp(value, 0, 2); SettingsSaved = SaveSettingsLocked(); } }
    }

    internal int BackdropIndex
    {
        get { lock (_stateGate) return _backdropIndex; }
        set { lock (_stateGate) { _backdropIndex = Math.Clamp(value, 0, 2); SettingsSaved = SaveSettingsLocked(); } }
    }

    internal bool AnimationsEnabled
    {
        get { lock (_stateGate) return _animationsEnabled; }
        set { lock (_stateGate) { _animationsEnabled = value; SettingsSaved = SaveSettingsLocked(); } }
    }

    internal bool WindowMotionEnabled
    {
        get { lock (_stateGate) return _windowMotionEnabled; }
        set { lock (_stateGate) { _windowMotionEnabled = value; SettingsSaved = SaveSettingsLocked(); } }
    }

    internal bool CenterMainOnLaunch
    {
        get { lock (_stateGate) return _centerMainOnLaunch; }
        set { lock (_stateGate) { _centerMainOnLaunch = value; SettingsSaved = SaveSettingsLocked(); } }
    }

    internal bool AutoOnLaunch
    {
        get { lock (_stateGate) return _autoOnLaunch; }
        set { lock (_stateGate) { _autoOnLaunch = value; SettingsSaved = SaveSettingsLocked(); } }
    }

    internal bool StartMinimizedToTray
    {
        get { lock (_stateGate) return _startMinimizedToTray; }
        set { lock (_stateGate) { _startMinimizedToTray = value; SettingsSaved = SaveSettingsLocked(); } }
    }

    internal bool MinimizeToTrayOnClose
    {
        get { lock (_stateGate) return _minimizeToTrayOnClose; }
        set { lock (_stateGate) { _minimizeToTrayOnClose = value; SettingsSaved = SaveSettingsLocked(); } }
    }

    internal bool RestoreMaximizedOnManualCenter
    {
        get { lock (_stateGate) return _restoreMaximizedOnManualCenter; }
        set { lock (_stateGate) { _restoreMaximizedOnManualCenter = value; SettingsSaved = SaveSettingsLocked(); } }
    }

    internal bool SkipFullscreenWindows
    {
        get { lock (_stateGate) return _skipFullscreenWindows; }
        set { lock (_stateGate) { _skipFullscreenWindows = value; SettingsSaved = SaveSettingsLocked(); } }
    }

    internal int AutoDelayMs
    {
        get { lock (_stateGate) return _autoDelayMs; }
        set { lock (_stateGate) { _autoDelayMs = Math.Clamp(value, 50, 1500); SettingsSaved = SaveSettingsLocked(); } }
    }

    internal IReadOnlyList<AppRule> AppRules
    {
        get
        {
            lock (_stateGate)
                return _appRules.OrderBy(r => r.ProcessName, StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }

    internal IReadOnlyList<CenterHistoryEntry> RecentHistory
    {
        get
        {
            lock (_stateGate)
                return _history.ToArray();
        }
    }

    internal bool IsHotkeyRegistered(int id) => id switch
    {
        CenterHotkeyId => _centerRegistered,
        AutomaticHotkeyId => _autoRegistered,
        CenterAllHotkeyId => _centerAllRegistered,
        NextMonitorHotkeyId => _nextMonitorRegistered,
        _ => false
    };

    internal bool IsHotkeyFallbackActive(int id) => !IsHotkeyRegistered(id) && _keyboardHook != 0;

    internal int ActiveHotkeyCount =>
        (_centerRegistered ? 1 : 0) +
        (_autoRegistered ? 1 : 0) +
        (_centerAllRegistered ? 1 : 0) +
        (_nextMonitorRegistered ? 1 : 0);

    internal int GetShortcutModifiers(int id) => id switch
    {
        CenterHotkeyId => _centerModifiers,
        AutomaticHotkeyId => _autoModifiers,
        CenterAllHotkeyId => _centerAllModifiers,
        NextMonitorHotkeyId => _nextMonitorModifiers,
        _ => 2 | 4
    };

    internal uint GetShortcutKey(int id) => id switch
    {
        CenterHotkeyId => _centerKey,
        AutomaticHotkeyId => _autoKey,
        CenterAllHotkeyId => _centerAllKey,
        NextMonitorHotkeyId => _nextMonitorKey,
        _ => 0x78
    };

    internal string GetShortcutLabel(int id) => FormatShortcut(GetShortcutModifiers(id), GetShortcutKey(id));

    internal WindowEngine(nint owner, Action<string> status)
    {
        _owner = owner;
        _ownerProcessId = ProcessId(owner);
        _status = status;
        _callback = OnWinEvent;
        _keyboardCallback = OnLowLevelKeyboard;
        LoadSettings();
        _windowEventThread = new Thread(WindowEventMessageLoop)
        {
            IsBackground = true,
            Name = "Centrum window events"
        };
        _windowEventThread.Start();
        _loopReady.Wait(TimeSpan.FromSeconds(2));
    }

    private T InvokeOnEventThread<T>(Func<T> action)
    {
        if (_disposed) return default!;
        if (Thread.CurrentThread == _windowEventThread) return action();

        // Une TaskCompletionSource reste sûre si le délai expire alors que l'action est
        // encore en file : contrairement à un wait handle, elle ne peut pas être disposée
        // avant que le thread d'événements tente de signaler sa fin.
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _threadActions.Enqueue(() =>
        {
            try
            {
                completion.TrySetResult(action());
            }
            catch (Exception exception)
            {
                _status($"Une opération du thread Windows a échoué : {exception.Message}");
                completion.TrySetResult(default!);
            }
        });

        uint tid = _windowEventThreadId;
        if (tid == 0 || !Native.PostThreadMessage(tid, WM_RUN_THREAD_ACTION, 0, 0))
            return default!;

        if (!completion.Task.Wait(TimeSpan.FromSeconds(2)))
            return default!;

        return completion.Task.GetAwaiter().GetResult();
    }

    internal void RegisterHotkeys()
    {
        InvokeOnEventThread(() =>
        {
            foreach (int id in AllHotkeyIds)
            {
                bool ok = Native.RegisterHotKey(_owner, id, GetShortcutModifiers(id) | MOD_NOREPEAT, GetShortcutKey(id));
                SetHotkeyRegistered(id, ok);
            }
            SyncKeyboardFallbackHook();
            return true;
        });

        int active = ActiveHotkeyCount;
        if (active < AllHotkeyIds.Length && _keyboardHook == 0)
            _status($"{active}/{AllHotkeyIds.Length} raccourcis globaux actifs. Ouvre l’onglet Raccourcis pour corriger.");
        else if (active < AllHotkeyIds.Length)
            _status($"Conflit système détecté sur {AllHotkeyIds.Length - active} raccourci(s) — relais clavier actif.");
    }

    internal int RetryFailedHotkeys()
    {
        int active = InvokeOnEventThread(() =>
        {
            foreach (int id in AllHotkeyIds)
            {
                if (IsHotkeyRegistered(id)) continue;
                bool ok = Native.RegisterHotKey(_owner, id, GetShortcutModifiers(id) | MOD_NOREPEAT, GetShortcutKey(id));
                SetHotkeyRegistered(id, ok);
            }
            SyncKeyboardFallbackHook();
            return ActiveHotkeyCount;
        });
        return active;
    }

    internal bool ChangeHotkey(int id, int modifiers, uint key)
    {
        if (!AllHotkeyIds.Contains(id) || !IsValidShortcut(modifiers, key))
            return false;

        foreach (int otherId in AllHotkeyIds)
        {
            if (otherId != id && GetShortcutModifiers(otherId) == modifiers && GetShortcutKey(otherId) == key)
                return false;
        }

        return InvokeOnEventThread(() =>
        {
            int oldMods = GetShortcutModifiers(id);
            uint oldKey = GetShortcutKey(id);

            Native.UnregisterHotKey(_owner, id);
            if (!Native.RegisterHotKey(_owner, id, modifiers | MOD_NOREPEAT, key))
            {
                bool restored = Native.RegisterHotKey(_owner, id, oldMods | MOD_NOREPEAT, oldKey);
                SetHotkeyRegistered(id, restored);
                SyncKeyboardFallbackHook();
                return false;
            }

            lock (_stateGate)
            {
                SetHotkeyValues(id, modifiers, key);
                SetHotkeyRegistered(id, true);
                SettingsSaved = SaveSettingsLocked();
            }
            SyncKeyboardFallbackHook();
            return true;
        });
    }

    internal bool FindAvailableShortcut(int id)
    {
        // Préférer Ctrl+Maj, puis les autres combinaisons utiles, en explorant
        // toutes les touches supportées (F-keys, lettres, chiffres, navigation).
        int[] modifierCandidates =
        [
            2 | 4,       // Ctrl + Maj
            2 | 1,       // Ctrl + Alt
            4 | 1,       // Maj + Alt
            2 | 4 | 1,   // Ctrl + Maj + Alt
            2,           // Ctrl
            4,           // Maj
            1            // Alt
        ];

        // Ordre de préférence des touches : F1–F12 d'abord, puis lettres fréquentes.
        uint[] preferredKeys =
        [
            0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x7B, // F1–F12
            (uint)'C', (uint)'K', (uint)'M', (uint)'W', (uint)'Q', (uint)'E',
            (uint)'R', (uint)'T', (uint)'Y', (uint)'U', (uint)'I', (uint)'O',
            (uint)'P', (uint)'A', (uint)'S', (uint)'D', (uint)'F', (uint)'G',
            (uint)'H', (uint)'J', (uint)'L', (uint)'Z', (uint)'X', (uint)'V',
            (uint)'B', (uint)'N',
            (uint)'1', (uint)'2', (uint)'3', (uint)'4', (uint)'5',
            (uint)'6', (uint)'7', (uint)'8', (uint)'9', (uint)'0',
            0x20, 0x2D, 0x2E, 0x24, 0x23, 0x21, 0x22, 0x25, 0x26, 0x27, 0x28
        ];

        var tried = new HashSet<(int, uint)>();
        foreach (int mods in modifierCandidates)
        {
            foreach (uint key in preferredKeys)
            {
                if (!IsValidShortcut(mods, key))
                    continue;
                if (!tried.Add((mods, key)))
                    continue;
                if (ChangeHotkey(id, mods, key))
                    return true;
            }
        }

        // Dernier recours : toutes les touches supportées restantes.
        foreach (int mods in modifierCandidates)
        {
            foreach (var option in SupportedShortcutKeys)
            {
                uint key = option.VirtualKey;
                if (!tried.Add((mods, key)))
                    continue;
                if (ChangeHotkey(id, mods, key))
                    return true;
            }
        }

        return false;
    }

    internal bool ResetHotkey(int id)
    {
        (int defaultMods, uint defaultKey) = id switch
        {
            CenterHotkeyId => (2 | 4, 0x78u),
            AutomaticHotkeyId => (2 | 4, 0x79u),
            CenterAllHotkeyId => (2 | 4, 0x7Au),
            NextMonitorHotkeyId => (2 | 4, 0x7Bu),
            _ => (0, 0u)
        };
        if (defaultMods == 0) return false;
        if (GetShortcutModifiers(id) == defaultMods && GetShortcutKey(id) == defaultKey && IsHotkeyRegistered(id))
            return true;
        return ChangeHotkey(id, defaultMods, defaultKey);
    }

    internal void TriggerRegisteredHotkey(int id)
    {
        if (AllHotkeyIds.Contains(id))
            HotkeyTriggered?.Invoke(id);
    }

    private void SetHotkeyValues(int id, int modifiers, uint key)
    {
        switch (id)
        {
            case CenterHotkeyId: _centerModifiers = modifiers; _centerKey = key; break;
            case AutomaticHotkeyId: _autoModifiers = modifiers; _autoKey = key; break;
            case CenterAllHotkeyId: _centerAllModifiers = modifiers; _centerAllKey = key; break;
            case NextMonitorHotkeyId: _nextMonitorModifiers = modifiers; _nextMonitorKey = key; break;
        }
    }

    private void SetHotkeyRegistered(int id, bool registered)
    {
        switch (id)
        {
            case CenterHotkeyId: _centerRegistered = registered; break;
            case AutomaticHotkeyId: _autoRegistered = registered; break;
            case CenterAllHotkeyId: _centerAllRegistered = registered; break;
            case NextMonitorHotkeyId: _nextMonitorRegistered = registered; break;
        }
    }

    internal void CenterMainWindow()
    {
        nint monitor = Native.MonitorFromWindow(_owner, MONITOR_DEFAULTTONEAREST);
        // Le centrage de démarrage doit être terminé avant l’affichage, sans animation ni flash.
        MoveToMonitorCenter(_owner, monitor, scaleFraction: null, animate: false);
    }

    internal bool MinimizeWindow(nint hwnd)
    {
        if (_disposed || hwnd == 0 || !Native.IsWindow(hwnd))
            return false;

        hwnd = Native.GetAncestor(hwnd, GA_ROOT);
        if (hwnd == 0 || !Native.IsWindow(hwnd))
            return false;

        if (Native.IsIconic(hwnd))
            return true;

        // SW_MINIMIZE laisse le Shell Windows gérer l’animation native et sa destination.
        // Le Shell associe chaque fenêtre à son propre bouton de barre des tâches,
        // y compris lorsque plusieurs fenêtres appartiennent au même processus.
        Native.ShowWindow(hwnd, SW_MINIMIZE);
        return Native.IsWindow(hwnd) && Native.IsIconic(hwnd);
    }

    internal void SetAppRule(string processName, bool centerAutomatically)
    {
        string normalized = NormalizeProcessName(processName);
        if (string.IsNullOrWhiteSpace(normalized)) return;
        lock (_stateGate)
        {
            _appRules.RemoveAll(rule => rule.ProcessName.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            _appRules.Add(new AppRule(normalized, centerAutomatically));
            SettingsSaved = SaveSettingsLocked();
        }
    }

    internal bool RemoveAppRule(string processName)
    {
        string normalized = NormalizeProcessName(processName);
        lock (_stateGate)
        {
            int removed = _appRules.RemoveAll(rule => rule.ProcessName.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            if (removed == 0) return false;
            SettingsSaved = SaveSettingsLocked();
            return true;
        }
    }

    internal void ClearAllAppRules()
    {
        lock (_stateGate)
        {
            if (_appRules.Count == 0) return;
            _appRules.Clear();
            SettingsSaved = SaveSettingsLocked();
        }
    }

    internal bool? GetAppRule(string processName)
    {
        string normalized = NormalizeProcessName(processName);
        lock (_stateGate)
            return _appRules.FirstOrDefault(rule => rule.ProcessName.Equals(normalized, StringComparison.OrdinalIgnoreCase))?.CenterAutomatically;
    }

    internal WindowSizeRule? GetWindowSizeRule(string processName)
    {
        string normalized = NormalizeProcessName(processName);
        lock (_stateGate)
            return _windowSizeRules.FirstOrDefault(rule => rule.ProcessName.Equals(normalized, StringComparison.OrdinalIgnoreCase));
    }

    internal void SetWindowSizeRule(string processName, int width, int height)
    {
        string normalized = NormalizeProcessName(processName);
        if (string.IsNullOrWhiteSpace(normalized)) return;
        width = Math.Clamp(width, 320, 16384);
        height = Math.Clamp(height, 220, 16384);
        lock (_stateGate)
        {
            _windowSizeRules.RemoveAll(rule => rule.ProcessName.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            _windowSizeRules.Add(new WindowSizeRule(normalized, width, height));
            SettingsSaved = SaveSettingsLocked();
        }
    }

    internal bool RemoveWindowSizeRule(string processName)
    {
        string normalized = NormalizeProcessName(processName);
        lock (_stateGate)
        {
            int removed = _windowSizeRules.RemoveAll(rule => rule.ProcessName.Equals(normalized, StringComparison.OrdinalIgnoreCase));
            if (removed == 0) return false;
            SettingsSaved = SaveSettingsLocked();
            return true;
        }
    }

    internal int GetMonitorCount() => GetOrderedMonitors().Count;

    internal IReadOnlyList<OpenWindow> GetOpenWindows()
    {
        var windows = new List<OpenWindow>();
        Native.EnumWindows((hwnd, _) =>
        {
            if (!CanMove(hwnd, allowMaximized: true, allowFullscreen: true)) return true;
            try
            {
                uint processId = ProcessId(hwnd);
                using var process = Process.GetProcessById((int)processId);
                string title = ReadWindowTitle(hwnd);
                if (string.IsNullOrWhiteSpace(title)) title = process.ProcessName;
                bool isMaximized = Native.IsZoomed(hwnd);
                bool isFullscreen = !isMaximized && IsFullscreenWindow(hwnd);
                windows.Add(new OpenWindow(hwnd, title, process.ProcessName, GetAppRule(process.ProcessName), isMaximized, isFullscreen));
            }
            catch
            {
                // A process can exit between the window enumeration and lookup.
            }
            return true;
        }, 0);

        return windows
            .OrderBy(window => window.ProcessName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(window => window.Title, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    internal int CenterAllOpenWindows()
    {
        if (_disposed) return 0;

        int centered = 0;
        foreach (var window in GetOpenWindows())
        {
            if (_disposed) break;
            if (window.IsMaximized || (SkipFullscreenWindows && window.IsFullscreen)) continue;
            WindowSizeRule? customSize = GetWindowSizeRule(window.ProcessName);
            if (Center(window.Handle, allowRestoreMaximized: false, scaleFraction: null, monitorOverride: 0,
                actionLabel: customSize is null ? "Tout centrer" : "Tout centrer · profil personnalisé",
                customWidth: customSize?.Width, customHeight: customSize?.Height) == CenterResult.Centered)
                centered++;
        }
        return centered;
    }

    internal CenterResult CenterWindow(nint hwnd, double? scaleFraction = null)
    {
        WindowSizeRule? customSize = scaleFraction.HasValue ? null : GetWindowSizeRule(ProcessName(hwnd));
        string actionLabel = scaleFraction.HasValue
            ? $"Centrée ({(int)Math.Round(scaleFraction.Value * 100)} %)"
            : customSize is null ? "Centrée" : "Centrée · profil personnalisé";
        var result = Center(hwnd, allowRestoreMaximized: RestoreMaximizedOnManualCenter,
            scaleFraction: scaleFraction, monitorOverride: 0, actionLabel: actionLabel,
            customWidth: customSize?.Width, customHeight: customSize?.Height);
        _status(result switch
        {
            CenterResult.Centered => scaleFraction.HasValue
                ? $"Fenêtre ajustée à {(int)Math.Round(scaleFraction.Value * 100)} % et centrée."
                : "Fenêtre centrée.",
            CenterResult.Maximized => "Fenêtre maximisée — active la restauration dans Paramètres pour la centrer.",
            CenterResult.Fullscreen => "Fenêtre en plein écran ignorée.",
            _ => "Cette fenêtre n’est plus disponible pour le centrage."
        });
        return result;
    }

    internal CenterResult CenterWindowCustom(nint hwnd, int width, int height)
    {
        width = Math.Clamp(width, 320, 16384);
        height = Math.Clamp(height, 220, 16384);
        var result = Center(hwnd, allowRestoreMaximized: RestoreMaximizedOnManualCenter,
            scaleFraction: null, monitorOverride: 0, actionLabel: $"Profil personnalisé · {width} × {height}",
            customWidth: width, customHeight: height);
        _status(result switch
        {
            CenterResult.Centered => $"Fenêtre ajustée à {width} × {height} px et centrée.",
            CenterResult.Maximized => "Fenêtre maximisée — active la restauration dans Paramètres pour la redimensionner.",
            CenterResult.Fullscreen => "Fenêtre en plein écran ignorée.",
            _ => "Impossible d’appliquer ces dimensions à cette fenêtre."
        });
        return result;
    }

    internal void RememberForeground(nint hwnd)
    {
        if (hwnd == Native.GetForegroundWindow() &&
            CanMove(hwnd, allowMaximized: true, allowFullscreen: true))
            _lastForeground = hwnd;
    }

    internal void PrimeForegroundTarget()
    {
        nint foreground = Native.GetForegroundWindow();
        if (foreground != 0 &&
            CanMove(foreground, allowMaximized: true, allowFullscreen: true))
        {
            _lastForeground = foreground;
            return;
        }

        var candidate = Native.GetWindow(_owner, 2);
        for (int i = 0; candidate != 0 && i < 120; i++, candidate = Native.GetWindow(candidate, 2))
        {
            if (CanMove(candidate, allowMaximized: true, allowFullscreen: true))
            {
                _lastForeground = candidate;
                return;
            }
        }
    }

    internal TargetWindowInfo? GetLastForegroundInfo()
    {
        nint hwnd = _lastForeground;
        if (hwnd == 0 || !Native.IsWindow(hwnd) || !CanMove(hwnd, allowMaximized: true, allowFullscreen: true))
        {
            PrimeForegroundTarget();
            hwnd = _lastForeground;
        }
        if (hwnd == 0 || !CanMove(hwnd, allowMaximized: true, allowFullscreen: true)) return null;

        try
        {
            using var process = Process.GetProcessById((int)ProcessId(hwnd));
            string title = ReadWindowTitle(hwnd);
            if (string.IsNullOrWhiteSpace(title)) title = process.ProcessName;
            bool isMaximized = Native.IsZoomed(hwnd);
            bool isFullscreen = !isMaximized && IsFullscreenWindow(hwnd);
            return new TargetWindowInfo(hwnd, title, process.ProcessName, isMaximized, isFullscreen, GetAppRule(process.ProcessName));
        }
        catch
        {
            return null;
        }
    }

    internal void CenterLastForeground(double? scaleFraction = null, CenterMonitorMode? modeOverride = null)
    {
        if (_lastForeground == 0 || !Native.IsWindow(_lastForeground) || !CanMove(_lastForeground, allowMaximized: true, allowFullscreen: true))
            PrimeForegroundTarget();

        if (_lastForeground == 0)
        {
            _status("Aucune fenêtre compatible à centrer.");
            return;
        }

        nint monitorOverride = modeOverride.HasValue ? ResolveTargetMonitor(_lastForeground, modeOverride.Value) : 0;
        string actionLabel = scaleFraction.HasValue
            ? $"Centrée ({(int)Math.Round(scaleFraction.Value * 100)} %)"
            : modeOverride == CenterMonitorMode.PrimaryMonitor
                ? "Centrée (écran principal)"
                : "Centrée";

        var result = Center(_lastForeground, allowRestoreMaximized: RestoreMaximizedOnManualCenter, scaleFraction: scaleFraction, monitorOverride: monitorOverride, actionLabel: actionLabel);
        _status(result switch
        {
            CenterResult.Centered => scaleFraction.HasValue
                ? $"Fenêtre active ajustée à {(int)Math.Round(scaleFraction.Value * 100)} % et centrée."
                : "Fenêtre active centrée.",
            CenterResult.Maximized => "La fenêtre active est maximisée (restauration désactivée dans Paramètres).",
            CenterResult.Fullscreen => "La fenêtre active est en plein écran et n’a pas été déplacée.",
            _ => "Aucune fenêtre compatible à centrer."
        });
    }

    internal void MoveLastForegroundToNextMonitor()
    {
        if (_lastForeground == 0 || !Native.IsWindow(_lastForeground) || !CanMove(_lastForeground, allowMaximized: true, allowFullscreen: true))
            PrimeForegroundTarget();

        if (_lastForeground == 0)
        {
            _status("Aucune fenêtre compatible à déplacer.");
            return;
        }

        var monitors = GetOrderedMonitors();
        if (monitors.Count == 0)
        {
            _status("Aucun écran détecté.");
            return;
        }

        nint currentMonitor = Native.MonitorFromWindow(_lastForeground, MONITOR_DEFAULTTONEAREST);
        int idx = monitors.FindIndex(m => m.Handle == currentMonitor);
        nint nextMonitor = monitors[(idx + 1) % monitors.Count].Handle;

        var result = Center(_lastForeground, allowRestoreMaximized: RestoreMaximizedOnManualCenter, scaleFraction: null, monitorOverride: nextMonitor, actionLabel: monitors.Count > 1 ? "Écran suivant" : "Centrée");
        _status(result switch
        {
            CenterResult.Centered => monitors.Count > 1 ? "Fenêtre déplacée et centrée sur l’écran suivant." : "Un seul écran détecté — fenêtre centrée.",
            CenterResult.Maximized => "La fenêtre active est maximisée (restauration désactivée dans Paramètres).",
            CenterResult.Fullscreen => "La fenêtre est en plein écran et n’a pas été déplacée.",
            _ => "Impossible de déplacer cette fenêtre."
        });
    }

    internal bool SetAutomatic(bool enabled)
    {
        if (_disposed) return false;
        _automatic = enabled;
        uint threadId = _windowEventThreadId;
        if (threadId != 0) Native.PostThreadMessage(threadId, WM_SYNC_AUTO_HOOK, 0, 0);
        return enabled;
    }

    private void WindowEventMessageLoop()
    {
        _windowEventThreadId = Native.GetCurrentThreadId();
        Native.PeekMessage(out _, 0, 0, 0, PM_NOREMOVE);
        _foregroundHook = Native.SetWinEventHook(
            EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, 0, _callback, 0, 0, 0);
        if (_foregroundHook == 0)
            _status("Le suivi de la fenêtre active n’a pas pu démarrer.");
        SyncAutomaticHook();
        _loopReady.Set();

        try
        {
            while (!_disposed && Native.GetMessage(out var message, 0, 0, 0) > 0)
            {
                if (message.Message == WM_SYNC_AUTO_HOOK)
                {
                    SyncAutomaticHook();
                    continue;
                }
                if (message.Message == WM_RUN_THREAD_ACTION)
                {
                    while (_threadActions.TryDequeue(out var action))
                        action();
                    continue;
                }
                if (message.Message == WM_TRIGGER_HOTKEY)
                {
                    int hotkeyId = (int)message.WParam;
                    ThreadPool.QueueUserWorkItem(_ => HotkeyTriggered?.Invoke(hotkeyId));
                    continue;
                }
                Native.TranslateMessage(ref message);
                Native.DispatchMessage(ref message);
            }
        }
        finally
        {
            foreach (int id in AllHotkeyIds)
                Native.UnregisterHotKey(_owner, id);
            if (_keyboardHook != 0) Native.UnhookWindowsHookEx(_keyboardHook);
            if (_showHook != 0) Native.UnhookWinEvent(_showHook);
            if (_foregroundHook != 0) Native.UnhookWinEvent(_foregroundHook);
            _keyboardHook = 0;
            _showHook = 0;
            _foregroundHook = 0;
            _windowEventThreadId = 0;
        }
    }

    private void SyncKeyboardFallbackHook()
    {
        bool needsFallback = ActiveHotkeyCount < AllHotkeyIds.Length;
        if (needsFallback && _keyboardHook == 0)
        {
            _keyboardHook = Native.SetWindowsHookEx(WH_KEYBOARD_LL, _keyboardCallback, 0, 0);
        }
        else if (!needsFallback && _keyboardHook != 0)
        {
            Native.UnhookWindowsHookEx(_keyboardHook);
            _keyboardHook = 0;
        }
    }

    private nint OnLowLevelKeyboard(int nCode, nuint wParam, nint lParam)
    {
        if (nCode >= 0)
        {
            uint msg = (uint)wParam;
            if (msg is WM_KEYUP or WM_SYSKEYUP)
            {
                var up = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                if (up.VkCode == _lastHookKeyDown) _lastHookKeyDown = 0;
            }
            else if (msg is WM_KEYDOWN or WM_SYSKEYDOWN)
            {
                var info = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
                if ((info.Flags & 0x10) == 0)
                {
                    int mods = GetCurrentAsyncModifiers();
                    if (mods > 0)
                    {
                        foreach (int id in AllHotkeyIds)
                        {
                            if (!IsHotkeyRegistered(id) &&
                                GetShortcutModifiers(id) == mods &&
                                GetShortcutKey(id) == info.VkCode)
                            {
                                long now = Environment.TickCount64;
                                if (_lastHookKeyDown != info.VkCode || now - _lastHookTriggerTick > 350)
                                {
                                    _lastHookKeyDown = info.VkCode;
                                    _lastHookTriggerTick = now;
                                    uint tid = _windowEventThreadId;
                                    if (tid != 0) Native.PostThreadMessage(tid, WM_TRIGGER_HOTKEY, (nuint)id, 0);
                                }
                                break;
                            }
                        }
                    }
                }
            }
        }
        return Native.CallNextHookEx(_keyboardHook, nCode, wParam, lParam);
    }

    private static int GetCurrentAsyncModifiers()
    {
        int mods = 0;
        if ((Native.GetAsyncKeyState(VK_LWIN) & 0x8000) != 0 || (Native.GetAsyncKeyState(VK_RWIN) & 0x8000) != 0)
            mods |= 8;
        if ((Native.GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0) mods |= 2;
        if ((Native.GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0) mods |= 4;
        if ((Native.GetAsyncKeyState(VK_MENU) & 0x8000) != 0) mods |= 1;
        return mods;
    }

    private void SyncAutomaticHook()
    {
        if (_automatic && _showHook == 0)
        {
            _showHook = Native.SetWinEventHook(
                EVENT_OBJECT_SHOW, EVENT_OBJECT_SHOW, 0, _callback, 0, 0, WINEVENT_SKIPOWNPROCESS);
            if (_showHook == 0)
            {
                _automatic = false;
                _status("Le centrage automatique n’a pas pu démarrer.");
                AutomaticStateChanged?.Invoke(false);
            }
        }
        else if (!_automatic && _showHook != 0)
        {
            Native.UnhookWinEvent(_showHook);
            _showHook = 0;
        }
    }

    private void OnWinEvent(nint hook, uint evt, nint hwnd, int obj, int child, uint thread, uint time)
    {
        try
        {
            if (evt == EVENT_SYSTEM_FOREGROUND)
            {
                if (!IsOwnProcessWindow(hwnd) && hwnd == Native.GetForegroundWindow())
                    ThreadPool.QueueUserWorkItem(_ => ForegroundWindowChanged?.Invoke(hwnd));
                return;
            }
            if (evt != EVENT_OBJECT_SHOW || obj != OBJID_WINDOW || child != CHILDID_SELF) return;

            nint root = Native.GetAncestor(hwnd, GA_ROOT);
            if (!_automatic || hook != _showHook || root == 0 || root == _owner || !_pendingCenters.TryAdd(root, 0)) return;
            _ = Task.Run(() => CenterShownWindowAsync(root));
        }
        catch
        {
            _status("Un événement de fenêtre n’a pas pu être traité.");
        }
    }

    private bool IsOwnProcessWindow(nint hwnd) =>
        hwnd != 0 && ProcessId(hwnd) == _ownerProcessId;

    private async Task CenterShownWindowAsync(nint hwnd)
    {
        try
        {
            await Task.Delay(AutoDelayMs).ConfigureAwait(false);
            if (!_disposed && _automatic && CanMove(hwnd, allowMaximized: false, allowFullscreen: !SkipFullscreenWindows) && ShouldCenterAutomatically(hwnd))
            {
                string processName = Process.GetProcessById((int)ProcessId(hwnd)).ProcessName;
                WindowSizeRule? customSize = GetWindowSizeRule(processName);
                Center(hwnd, allowRestoreMaximized: false, scaleFraction: null, monitorOverride: 0,
                    actionLabel: customSize is null ? "Automatique" : "Automatique · profil personnalisé",
                    customWidth: customSize?.Width, customHeight: customSize?.Height);
            }
        }
        catch
        {
            // A window can disappear while its first frame is being shown.
        }
        finally
        {
            _pendingCenters.TryRemove(hwnd, out _);
        }
    }

    private bool ShouldCenterAutomatically(nint hwnd)
    {
        try
        {
            string processName = Process.GetProcessById((int)ProcessId(hwnd)).ProcessName;
            bool? rule = GetAppRule(processName);
            return AutoPolicy == AutoCenterPolicy.AllExceptExcluded
                ? rule ?? true
                : rule ?? false;
        }
        catch { return false; }
    }

    private bool CanMove(nint hwnd, bool allowMaximized, bool allowFullscreen)
    {
        if (hwnd == 0 || hwnd == _owner || !Native.IsWindow(hwnd) || !Native.IsWindowVisible(hwnd) || Native.IsIconic(hwnd))
            return false;
        if (!allowMaximized && Native.IsZoomed(hwnd))
            return false;

        int style = Native.GetWindowLong(hwnd, GW_STYLE);
        int ex = Native.GetWindowLong(hwnd, GW_EXSTYLE);
        if ((style & WS_CHILD) != 0 || (ex & WS_EX_NOACTIVATE) != 0)
            return false;
        if ((ex & WS_EX_TOOLWINDOW) != 0 && (ex & WS_EX_APPWINDOW) == 0)
            return false;

        if (Native.DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0)
            return false;

        string cls = ClassName(hwnd);
        if (ExcludedWindowClasses.Contains(cls)) return false;

        uint pid = ProcessId(hwnd);
        if (pid == 0 || pid == (uint)Environment.ProcessId) return false;
        try
        {
            using var process = Process.GetProcessById((int)pid);
            if (ExcludedShellProcesses.Contains(process.ProcessName)) return false;
        }
        catch { return false; }

        if (!Native.GetWindowRect(hwnd, out RECT r) || r.Right - r.Left < 120 || r.Bottom - r.Top < 80)
            return false;

        if (!allowFullscreen && IsFullscreenWindow(hwnd))
            return false;

        return true;
    }

    private static bool IsFullscreenWindow(nint hwnd)
    {
        if (Native.IsZoomed(hwnd)) return false;
        if (!Native.GetWindowRect(hwnd, out RECT outer)) return false;
        nint monitor = Native.MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
        var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
        if (monitor == 0 || !Native.GetMonitorInfo(monitor, ref info)) return false;

        return outer.Left <= info.Monitor.Left &&
               outer.Top <= info.Monitor.Top &&
               outer.Right >= info.Monitor.Right &&
               outer.Bottom >= info.Monitor.Bottom;
    }

    private CenterResult Center(nint hwnd, bool allowRestoreMaximized, double? scaleFraction, nint monitorOverride, string actionLabel, int? customWidth = null, int? customHeight = null)
    {
        if (_disposed) return CenterResult.Unavailable;

        hwnd = Native.GetAncestor(hwnd, GA_ROOT);
        if (!CanMove(hwnd, allowMaximized: true, allowFullscreen: true)) return CenterResult.Unavailable;

        if (SkipFullscreenWindows && IsFullscreenWindow(hwnd))
            return CenterResult.Fullscreen;

        if (Native.IsZoomed(hwnd))
        {
            if (!allowRestoreMaximized) return CenterResult.Maximized;
            Native.ShowWindow(hwnd, SW_RESTORE);
            if (!CanMove(hwnd, allowMaximized: false, allowFullscreen: !SkipFullscreenWindows))
                return CenterResult.Unavailable;
        }

        nint targetMonitor = monitorOverride != 0 ? monitorOverride : ResolveTargetMonitor(hwnd, MonitorMode);
        if (!MoveToMonitorCenter(hwnd, targetMonitor, scaleFraction, customWidth, customHeight, ShouldAnimateWindowMotion())) return CenterResult.Unavailable;

        Interlocked.Increment(ref _sessionCenteredCount);
        RecordHistory(hwnd, actionLabel);
        WindowCentered?.Invoke();
        return CenterResult.Centered;
    }

    private void RecordHistory(nint hwnd, string actionLabel)
    {
        try
        {
            using var process = Process.GetProcessById((int)ProcessId(hwnd));
            string title = ReadWindowTitle(hwnd);
            if (string.IsNullOrWhiteSpace(title)) title = process.ProcessName;

            lock (_stateGate)
            {
                _history.Insert(0, new CenterHistoryEntry(DateTimeOffset.Now, process.ProcessName, title, actionLabel, hwnd));
                if (_history.Count > 10)
                    _history.RemoveRange(10, _history.Count - 10);
            }
        }
        catch
        {
            // History recording must never fail window placement.
        }
    }

    private bool MoveToMonitorCenter(nint hwnd, nint targetMonitor, double? scaleFraction, int? customWidth = null, int? customHeight = null, bool animate = false)
    {
        if (targetMonitor == 0) return false;

        bool canResize = (Native.GetWindowLong(hwnd, GW_STYLE) & WS_THICKFRAME) != 0;
        bool hasCustomSize = customWidth.HasValue && customHeight.HasValue;
        bool shouldResize = (scaleFraction.HasValue || hasCustomSize) && canResize;
        double fraction = Math.Clamp(scaleFraction ?? 1d, 0.35d, 0.98d);

        // Deux passes corrigent les écarts de dimensions lors d'un déplacement entre écrans DPI différents.
        for (int pass = 0; pass < 2; pass++)
        {
            if (_disposed || !Native.IsWindow(hwnd) || !Native.GetWindowRect(hwnd, out RECT outer))
                return false;
            RECT visible = GetVisibleBounds(hwnd, outer);
            var info = new MONITORINFO { Size = Marshal.SizeOf<MONITORINFO>() };
            if (!Native.GetMonitorInfo(targetMonitor, ref info)) return false;

            int areaWidth = info.Work.Right - info.Work.Left;
            int areaHeight = info.Work.Bottom - info.Work.Top;
            if (areaWidth <= 0 || areaHeight <= 0) return false;

            int visibleWidth = Math.Max(1, visible.Right - visible.Left);
            int visibleHeight = Math.Max(1, visible.Bottom - visible.Top);
            int frameExtraW = (outer.Right - outer.Left) - visibleWidth;
            int frameExtraH = (outer.Bottom - outer.Top) - visibleHeight;

            int targetVisibleWidth = visibleWidth;
            int targetVisibleHeight = visibleHeight;
            if (shouldResize)
            {
                if (hasCustomSize)
                {
                    // Une taille explicite conserve ses proportions si elle doit être réduite pour tenir à l'écran.
                    double requestedWidth = Math.Clamp(customWidth!.Value, 320, 16384);
                    double requestedHeight = Math.Clamp(customHeight!.Value, 220, 16384);
                    double fit = Math.Min(1d, Math.Min((areaWidth * 0.98d) / requestedWidth, (areaHeight * 0.98d) / requestedHeight));
                    targetVisibleWidth = Math.Max(1, (int)Math.Round(requestedWidth * fit));
                    targetVisibleHeight = Math.Max(1, (int)Math.Round(requestedHeight * fit));
                }
                else
                {
                    // Le pourcentage définit une boîte maximale : le ratio initial de la fenêtre est conservé.
                    double maxWidth = areaWidth * fraction;
                    double maxHeight = areaHeight * fraction;
                    double scale = Math.Min(maxWidth / visibleWidth, maxHeight / visibleHeight);
                    scale = Math.Max(scale, Math.Max(320d / visibleWidth, 220d / visibleHeight));
                    targetVisibleWidth = Math.Max(1, (int)Math.Round(visibleWidth * scale));
                    targetVisibleHeight = Math.Max(1, (int)Math.Round(visibleHeight * scale));
                }
            }

            int offsetX = visible.Left - outer.Left;
            int offsetY = visible.Top - outer.Top;
            int centeredVisibleLeft = targetVisibleWidth >= areaWidth
                ? info.Work.Left
                : info.Work.Left + (areaWidth - targetVisibleWidth) / 2;
            int centeredVisibleTop = targetVisibleHeight >= areaHeight
                ? info.Work.Top
                : info.Work.Top + (areaHeight - targetVisibleHeight) / 2;

            int x = centeredVisibleLeft - offsetX;
            int y = centeredVisibleTop - offsetY;
            int outerWidth = targetVisibleWidth + frameExtraW;
            int outerHeight = targetVisibleHeight + frameExtraH;

            int flags = SWP_NOZORDER | SWP_NOACTIVATE | (shouldResize ? 0 : SWP_NOSIZE);
            bool positioned = animate
                ? SetWindowPosAnimated(hwnd, x, y, outerWidth, outerHeight, flags, shouldResize)
                : Native.SetWindowPos(hwnd, 0, x, y, outerWidth, outerHeight, flags);
            if (!positioned)
                return false;

            if (!Native.GetWindowRect(hwnd, out RECT movedOuter)) return false;
            RECT movedVisible = GetVisibleBounds(hwnd, movedOuter);
            int actualWidth = movedVisible.Right - movedVisible.Left;
            int actualHeight = movedVisible.Bottom - movedVisible.Top;

            bool sizeChangedByDpi = !shouldResize &&
                (Math.Abs(actualWidth - visibleWidth) > 4 || Math.Abs(actualHeight - visibleHeight) > 4);
            if (sizeChangedByDpi && pass == 0) continue;

            long targetCenterX2 = info.Work.Left + (long)info.Work.Right;
            long targetCenterY2 = info.Work.Top + (long)info.Work.Bottom;
            return Math.Abs((movedVisible.Left + (long)movedVisible.Right) - targetCenterX2) <= 6 &&
                   Math.Abs((movedVisible.Top + (long)movedVisible.Bottom) - targetCenterY2) <= 6;
        }
        return false;
    }

    private bool ShouldAnimateWindowMotion()
    {
        if (!WindowMotionEnabled) return false;
        try
        {
            return new Windows.UI.ViewManagement.UISettings().AnimationsEnabled;
        }
        catch
        {
            // En cas d'indisponibilité de l'état système, privilégier le comportement accessible sans animation.
            return false;
        }
    }

    private bool SetWindowPosAnimated(nint hwnd, int targetX, int targetY, int targetWidth, int targetHeight, int flags, bool resize)
    {
        if (_disposed || !Native.IsWindow(hwnd) || !Native.GetWindowRect(hwnd, out RECT start))
            return false;

        int startWidth = start.Right - start.Left;
        int startHeight = start.Bottom - start.Top;
        const int durationMs = 220;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        while (true)
        {
            if (_disposed || !Native.IsWindow(hwnd)) return false;
            double progress = Math.Clamp(stopwatch.Elapsed.TotalMilliseconds / durationMs, 0d, 1d);
            // Courbe cubic-out : départ vif, arrivée douce, sans dépassement.
            double eased = 1d - Math.Pow(1d - progress, 3d);

            int x = (int)Math.Round(start.Left + (targetX - start.Left) * eased);
            int y = (int)Math.Round(start.Top + (targetY - start.Top) * eased);
            int width = resize ? (int)Math.Round(startWidth + (targetWidth - startWidth) * eased) : targetWidth;
            int height = resize ? (int)Math.Round(startHeight + (targetHeight - startHeight) * eased) : targetHeight;

            if (_disposed || !Native.SetWindowPos(hwnd, 0, x, y, width, height, flags))
                return false;

            if (progress >= 1d) break;
            if (Native.DwmFlush() != 0)
                Thread.Sleep(8);
        }

        // Garantit la position et les dimensions exactes malgré les arrondis intermédiaires.
        return !_disposed && Native.IsWindow(hwnd) &&
               Native.SetWindowPos(hwnd, 0, targetX, targetY, targetWidth, targetHeight, flags);
    }

    private static List<(nint Handle, RECT Bounds)> GetOrderedMonitors()
    {
        var list = new List<(nint Handle, RECT Bounds)>();
        Native.EnumDisplayMonitors(0, 0, (nint hMon, nint _, ref RECT rect, nint _) =>
        {
            list.Add((hMon, rect));
            return true;
        }, 0);
        return list.OrderBy(m => m.Bounds.Left).ThenBy(m => m.Bounds.Top).ToList();
    }

    private static nint ResolveTargetMonitor(nint hwnd, CenterMonitorMode mode)
    {
        return mode switch
        {
            CenterMonitorMode.CursorMonitor when Native.GetCursorPos(out POINT pt) =>
                Native.MonitorFromPoint(pt, MONITOR_DEFAULTTONEAREST),
            CenterMonitorMode.PrimaryMonitor =>
                Native.MonitorFromPoint(new POINT { X = 0, Y = 0 }, MONITOR_DEFAULTTOPRIMARY),
            _ => Native.MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST)
        };
    }

    private static RECT GetVisibleBounds(nint hwnd, RECT fallback)
    {
        if (Native.DwmGetWindowAttribute(hwnd, DWMWA_EXTENDED_FRAME_BOUNDS, out RECT visible, (uint)Marshal.SizeOf<RECT>()) == 0 &&
            visible.Right > visible.Left && visible.Bottom > visible.Top)
            return visible;
        return fallback;
    }

    private static string ReadWindowTitle(nint hwnd)
    {
        int length = Math.Clamp(Native.GetWindowTextLength(hwnd), 0, 2047);
        if (length == 0) return string.Empty;
        var title = new StringBuilder(length + 1);
        Native.GetWindowText(hwnd, title, title.Capacity);
        return title.ToString().Trim();
    }

    private static string ProcessName(nint hwnd)
    {
        try { return Process.GetProcessById((int)ProcessId(hwnd)).ProcessName; }
        catch { return string.Empty; }
    }

    private static string NormalizeProcessName(string processName) =>
        Path.GetFileNameWithoutExtension(processName.Trim());

    private void LoadSettings()
    {
        try
        {
            MigrateLegacySettings();

            if (File.Exists(LegacyAppearancePath))
            {
                if (int.TryParse(File.ReadAllText(LegacyAppearancePath).Trim(), out int legacyTheme) && legacyTheme is >= 0 and <= 2)
                    _themeIndex = legacyTheme;
            }

            if (!File.Exists(SettingsPath)) return;
            var settings = JsonSerializer.Deserialize<ShortcutSettings>(File.ReadAllText(SettingsPath));
            if (settings is null) return;

            if (IsValidShortcut(settings.CenterModifiers, settings.CenterKey))
            {
                _centerModifiers = settings.CenterModifiers;
                _centerKey = settings.CenterKey;
            }
            if (IsValidShortcut(settings.AutomaticModifiers, settings.AutomaticKey))
            {
                _autoModifiers = settings.AutomaticModifiers;
                _autoKey = settings.AutomaticKey;
            }
            if (IsValidShortcut(settings.CenterAllModifiers, settings.CenterAllKey))
            {
                _centerAllModifiers = settings.CenterAllModifiers;
                _centerAllKey = settings.CenterAllKey;
            }
            if (IsValidShortcut(settings.NextMonitorModifiers, settings.NextMonitorKey))
            {
                _nextMonitorModifiers = settings.NextMonitorModifiers;
                _nextMonitorKey = settings.NextMonitorKey;
            }
            if (settings.AppRules is not null)
            {
                lock (_stateGate)
                    _appRules.AddRange(settings.AppRules
                        .Where(rule => !string.IsNullOrWhiteSpace(rule.ProcessName))
                        .Select(rule => rule with { ProcessName = NormalizeProcessName(rule.ProcessName) })
                        .DistinctBy(rule => rule.ProcessName, StringComparer.OrdinalIgnoreCase)
                        .Take(100));
            }
            if (settings.WindowSizeRules is not null)
            {
                lock (_stateGate)
                    _windowSizeRules.AddRange(settings.WindowSizeRules
                        .Where(rule => !string.IsNullOrWhiteSpace(rule.ProcessName) && rule.Width >= 320 && rule.Height >= 220)
                        .Select(rule => rule with
                        {
                            ProcessName = NormalizeProcessName(rule.ProcessName),
                            Width = Math.Clamp(rule.Width, 320, 16384),
                            Height = Math.Clamp(rule.Height, 220, 16384)
                        })
                        .DistinctBy(rule => rule.ProcessName, StringComparer.OrdinalIgnoreCase)
                        .Take(100));
            }

            if (settings.AutoPolicy is 0 or 1) _autoPolicy = (AutoCenterPolicy)settings.AutoPolicy;
            if (settings.MonitorMode is >= 0 and <= 2) _monitorMode = (CenterMonitorMode)settings.MonitorMode;
            if (settings.ThemeIndex is >= 0 and <= 2) _themeIndex = settings.ThemeIndex.Value;
            if (settings.BackdropIndex is >= 0 and <= 2) _backdropIndex = settings.BackdropIndex.Value;
            if (settings.AnimationsEnabled.HasValue) _animationsEnabled = settings.AnimationsEnabled.Value;
            if (settings.WindowMotionEnabled.HasValue) _windowMotionEnabled = settings.WindowMotionEnabled.Value;
            if (settings.CenterMainOnLaunch.HasValue) _centerMainOnLaunch = settings.CenterMainOnLaunch.Value;
            if (settings.AutoOnLaunch.HasValue) _autoOnLaunch = settings.AutoOnLaunch.Value;
            if (settings.StartMinimizedToTray.HasValue) _startMinimizedToTray = settings.StartMinimizedToTray.Value;
            if (settings.MinimizeToTrayOnClose.HasValue) _minimizeToTrayOnClose = settings.MinimizeToTrayOnClose.Value;
            if (settings.RestoreMaximizedOnManualCenter.HasValue) _restoreMaximizedOnManualCenter = settings.RestoreMaximizedOnManualCenter.Value;
            if (settings.SkipFullscreenWindows.HasValue) _skipFullscreenWindows = settings.SkipFullscreenWindows.Value;
            if (settings.AutoDelayMs.HasValue) _autoDelayMs = Math.Clamp(settings.AutoDelayMs.Value, 50, 1500);
        }
        catch
        {
            _status("Les paramètres enregistrés n’ont pas pu être chargés. Les réglages par défaut sont actifs.");
        }
    }

    private static void MigrateLegacySettings()
    {
        // Copie les anciens fichiers sans supprimer la source : une migration interrompue
        // ou un retour arrière ne doit jamais faire perdre les préférences existantes.
        bool hasLegacySettings = File.Exists(LegacySettingsPath);
        bool hasLegacyAppearance = File.Exists(LegacyAppearanceSourcePath);
        if (!hasLegacySettings && !hasLegacyAppearance) return;

        Directory.CreateDirectory(AppDataDir);

        if (hasLegacySettings && !File.Exists(SettingsPath))
            File.Copy(LegacySettingsPath, SettingsPath, overwrite: false);

        if (hasLegacyAppearance && !File.Exists(LegacyAppearancePath))
            File.Copy(LegacyAppearanceSourcePath, LegacyAppearancePath, overwrite: false);
    }

    private bool SaveSettingsLocked()
    {
        try
        {
            Directory.CreateDirectory(AppDataDir);
            string tempPath = SettingsPath + ".tmp";
            var payload = new ShortcutSettings(
                _centerModifiers,
                _centerKey,
                _autoModifiers,
                _autoKey,
                _appRules.ToList(),
                _centerAllModifiers,
                _centerAllKey,
                _nextMonitorModifiers,
                _nextMonitorKey,
                (int)_autoPolicy,
                (int)_monitorMode,
                _themeIndex,
                _backdropIndex,
                _centerMainOnLaunch,
                _autoOnLaunch,
                _startMinimizedToTray,
                _minimizeToTrayOnClose,
                _restoreMaximizedOnManualCenter,
                _skipFullscreenWindows,
                _autoDelayMs,
                _animationsEnabled,
                _windowSizeRules.ToList(),
                _windowMotionEnabled);
            string serialized = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(tempPath, serialized);
            File.Move(tempPath, SettingsPath, true);
            return true;
        }
        catch { return false; }
    }

    internal static bool IsValidShortcut(int modifiers, uint key) =>
        modifiers != 0 && (modifiers & ~15) == 0 && SupportedShortcutKeys.Any(k => k.VirtualKey == key);

    internal static string FormatShortcut(int modifiers, uint key)
    {
        var parts = new List<string>(4);
        if ((modifiers & 2) != 0) parts.Add("Ctrl");
        if ((modifiers & 4) != 0) parts.Add("Maj");
        if ((modifiers & 1) != 0) parts.Add("Alt");
        if ((modifiers & 8) != 0) parts.Add("Win");
        parts.Add(FormatKeyLabel(key));
        return string.Join(" + ", parts);
    }

    internal static string FormatKeyLabel(uint key)
    {
        var found = SupportedShortcutKeys.FirstOrDefault(k => k.VirtualKey == key);
        return found is not null ? found.Label : $"0x{key:X2}";
    }

    private static IReadOnlyList<ShortcutKeyOption> BuildSupportedShortcutKeys()
    {
        var list = new List<ShortcutKeyOption>();
        for (uint i = 1; i <= 12; i++)
            list.Add(new ShortcutKeyOption(0x6F + i, $"F{i}"));
        for (char c = 'A'; c <= 'Z'; c++)
            list.Add(new ShortcutKeyOption(c, c.ToString()));
        for (char c = '0'; c <= '9'; c++)
            list.Add(new ShortcutKeyOption(c, c.ToString()));
        list.Add(new ShortcutKeyOption(0x20, "Espace"));
        list.Add(new ShortcutKeyOption(0x24, "Origine"));
        list.Add(new ShortcutKeyOption(0x23, "Fin"));
        list.Add(new ShortcutKeyOption(0x25, "Gauche"));
        list.Add(new ShortcutKeyOption(0x26, "Haut"));
        list.Add(new ShortcutKeyOption(0x27, "Droite"));
        list.Add(new ShortcutKeyOption(0x28, "Bas"));
        list.Add(new ShortcutKeyOption(0x2D, "Inser"));
        list.Add(new ShortcutKeyOption(0x2E, "Suppr"));
        list.Add(new ShortcutKeyOption(0x21, "Page précédente"));
        list.Add(new ShortcutKeyOption(0x22, "Page suivante"));
        for (uint i = 0; i <= 9; i++) list.Add(new ShortcutKeyOption(0x60 + i, $"Pavé numérique {i}"));
        list.Add(new ShortcutKeyOption(0x6A, "Pavé numérique ×"));
        list.Add(new ShortcutKeyOption(0x6B, "Pavé numérique +"));
        list.Add(new ShortcutKeyOption(0x6D, "Pavé numérique −"));
        list.Add(new ShortcutKeyOption(0x6E, "Pavé numérique ,"));
        list.Add(new ShortcutKeyOption(0x6F, "Pavé numérique ÷"));
        return list;
    }

    internal sealed record ShortcutKeyOption(uint VirtualKey, string Label);
    internal sealed record AppRule(string ProcessName, bool CenterAutomatically);
    internal sealed record WindowSizeRule(string ProcessName, int Width, int Height);
    internal sealed record OpenWindow(nint Handle, string Title, string ProcessName, bool? CenterAutomatically, bool IsMaximized, bool IsFullscreen);
    internal sealed record TargetWindowInfo(nint Handle, string Title, string ProcessName, bool IsMaximized, bool IsFullscreen, bool? AppRule);
    internal sealed record CenterHistoryEntry(DateTimeOffset Timestamp, string ProcessName, string Title, string ActionLabel, nint Handle);
    private sealed record ShortcutSettings(
        int CenterModifiers,
        uint CenterKey,
        int AutomaticModifiers,
        uint AutomaticKey,
        List<AppRule>? AppRules = null,
        int CenterAllModifiers = 2 | 4,
        uint CenterAllKey = 0x7A,
        int NextMonitorModifiers = 2 | 4,
        uint NextMonitorKey = 0x7B,
        int AutoPolicy = 0,
        int MonitorMode = 0,
        int? ThemeIndex = null,
        int? BackdropIndex = null,
        bool? CenterMainOnLaunch = null,
        bool? AutoOnLaunch = null,
        bool? StartMinimizedToTray = null,
        bool? MinimizeToTrayOnClose = null,
        bool? RestoreMaximizedOnManualCenter = null,
        bool? SkipFullscreenWindows = null,
        int? AutoDelayMs = null,
        bool? AnimationsEnabled = null,
        List<WindowSizeRule>? WindowSizeRules = null,
        bool? WindowMotionEnabled = null);

    private static uint ProcessId(nint hwnd) { Native.GetWindowThreadProcessId(hwnd, out uint pid); return pid; }
    private static string ClassName(nint hwnd) { var b = new StringBuilder(256); Native.GetClassName(hwnd, b, b.Capacity); return b.ToString(); }

    public void Dispose()
    {
        if (_disposed) return;
        _automatic = false;
        _disposed = true;
        uint threadId = _windowEventThreadId;
        if (threadId != 0) Native.PostThreadMessage(threadId, WM_QUIT, 0, 0);
        if (Thread.CurrentThread != _windowEventThread) _windowEventThread.Join(TimeSpan.FromSeconds(1));
        _loopReady.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MONITORINFO { public int Size; public RECT Monitor; public RECT Work; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X; public int Y; }
    [StructLayout(LayoutKind.Sequential)] private struct KBDLLHOOKSTRUCT { public uint VkCode; public uint ScanCode; public uint Flags; public uint Time; public nuint ExtraInfo; }
    [StructLayout(LayoutKind.Sequential)] private struct MSG
    {
        public nint Hwnd;
        public uint Message;
        public nuint WParam;
        public nint LParam;
        public uint Time;
        public POINT Point;
        public uint Private;
    }

    private static class Native
    {
        [DllImport("user32.dll")] internal static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc callback, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] internal static extern bool UnhookWinEvent(nint hook);
        [DllImport("user32.dll")] internal static extern nint GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern nint SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, nint hMod, uint dwThreadId);
        [DllImport("user32.dll")] internal static extern bool UnhookWindowsHookEx(nint hhk);
        [DllImport("user32.dll")] internal static extern nint CallNextHookEx(nint hhk, int nCode, nuint wParam, nint lParam);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int vKey);
        [DllImport("user32.dll")] internal static extern nint GetAncestor(nint hwnd, uint flags);
        [DllImport("user32.dll")] internal static extern nint GetWindow(nint hwnd, uint command);
        [DllImport("user32.dll")] internal static extern bool IsWindow(nint hwnd);
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(nint hwnd);
        [DllImport("user32.dll")] internal static extern bool IsIconic(nint hwnd);
        [DllImport("user32.dll")] internal static extern bool IsZoomed(nint hwnd);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(nint hwnd, int command);
        [DllImport("user32.dll")] internal static extern int GetWindowLong(nint hwnd, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetClassName(nint hwnd, StringBuilder name, int max);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetWindowTextLength(nint hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetWindowText(nint hwnd, StringBuilder text, int maxCount);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(nint hwnd, out RECT rect);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(nint hwnd, nint after, int x, int y, int cx, int cy, int flags);
        [DllImport("user32.dll")] internal static extern nint MonitorFromWindow(nint hwnd, uint flags);
        [DllImport("user32.dll")] internal static extern nint MonitorFromPoint(POINT point, uint flags);
        [DllImport("user32.dll")] internal static extern bool EnumDisplayMonitors(nint hdc, nint lprcClip, MonitorEnumProc lpfnEnum, nint dwData);
        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out POINT point);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern bool GetMonitorInfo(nint monitor, ref MONITORINFO info);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
        [DllImport("user32.dll")] internal static extern bool EnumWindows(EnumWindowsProc callback, nint data);
        [DllImport("kernel32.dll")] internal static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] internal static extern bool PeekMessage(out MSG message, nint hwnd, uint min, uint max, uint remove);
        [DllImport("user32.dll")] internal static extern int GetMessage(out MSG message, nint hwnd, uint min, uint max);
        [DllImport("user32.dll")] internal static extern bool TranslateMessage(ref MSG message);
        [DllImport("user32.dll")] internal static extern nint DispatchMessage(ref MSG message);
        [DllImport("user32.dll")] internal static extern bool PostThreadMessage(uint threadId, uint message, nuint wParam, nint lParam);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(nint hwnd, int id, int modifiers, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(nint hwnd, int id);
        [DllImport("dwmapi.dll")] internal static extern int DwmFlush();
        [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(nint hwnd, uint attribute, out int value, uint size);
        [DllImport("dwmapi.dll")] internal static extern int DwmGetWindowAttribute(nint hwnd, uint attribute, out RECT value, uint size);
    }
}
