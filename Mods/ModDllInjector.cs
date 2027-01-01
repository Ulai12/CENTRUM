using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Centrum.Mods;

public sealed class NativeModDescriptor
{
    public int SchemaVersion { get; set; } = 1;
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Version { get; set; } = "1.0.0";
    public string Publisher { get; set; } = "Local";
    public string Summary { get; set; } = string.Empty;
    public string DllRelativePath { get; set; } = string.Empty;
    public string? SourceRelativePath { get; set; }
    public string Sha256 { get; set; } = string.Empty;
    public List<string> TargetProcesses { get; set; } = ["explorer.exe"];
    public string RepositoryUrl { get; set; } = string.Empty;
    public string ReleaseUrl { get; set; } = string.Empty;
    public DateTimeOffset InstalledAtUtc { get; set; } = DateTimeOffset.UtcNow;
}

public sealed record DllInjectionRecord(string ModId, int ProcessId, string ProcessName, string DllPath);

public sealed record NativeModRuntimeState(
    IReadOnlyList<DllInjectionRecord> ActiveInjections,
    string LastStatus,
    IReadOnlyList<string> Logs);

public static class ModDllInjector
{
    private const uint ProcessCreateThread = 0x0002;
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessVmOperation = 0x0008;
    private const uint ProcessVmRead = 0x0010;
    private const uint ProcessVmWrite = 0x0020;
    private const uint MemCommit = 0x1000;
    private const uint MemReserve = 0x2000;
    private const uint MemRelease = 0x8000;
    private const uint PageReadWrite = 0x04;
    private const uint Th32csSnapModule = 0x00000008;
    private const uint Th32csSnapModule32 = 0x00000010;
    private const uint WaitObject0 = 0x00000000;

    public static bool Is64BitDll(string dllPath)
    {
        try
        {
            using var fs = File.OpenRead(dllPath);
            using var br = new BinaryReader(fs);
            if (fs.Length < 64 || br.ReadUInt16() != 0x5A4D) return false; // MZ
            fs.Seek(0x3C, SeekOrigin.Begin);
            int peOffset = br.ReadInt32();
            if (peOffset <= 0 || peOffset + 6 >= fs.Length) return false;
            fs.Seek(peOffset, SeekOrigin.Begin);
            if (br.ReadUInt32() != 0x00004550) return false; // PE\0\0
            ushort machine = br.ReadUInt16();
            return machine == 0x8664; // IMAGE_FILE_MACHINE_AMD64
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public static (bool Success, string Message) InjectDll(int processId, string dllPath)
    {
        string fullPath = Path.GetFullPath(dllPath);
        if (!File.Exists(fullPath))
            return (false, $"DLL introuvable : {fullPath}");

        if (!Is64BitDll(fullPath))
            return (false, "La DLL n'est pas un binaire x64 valide (IMAGE_FILE_MACHINE_AMD64).");

        if (FindRemoteModuleHandle(processId, fullPath) != 0)
            return (true, $"Déjà injectée dans PID {processId}.");

        nint hProcess = OpenProcess(
            ProcessCreateThread | ProcessQueryInformation | ProcessVmOperation | ProcessVmWrite | ProcessVmRead,
            false,
            (uint)processId);
        if (hProcess == 0)
        {
            int err = Marshal.GetLastWin32Error();
            return (false, $"Accès refusé au processus PID {processId} (code Win32 {err}).");
        }

        nint remoteMem = 0;
        nint hThread = 0;
        try
        {
            if (IsWow64Process(hProcess, out bool isWow64) && isWow64)
                return (false, $"Processus PID {processId} est 32-bit (WOW64) ; injection x64 ignorée.");

            nint hKernel32 = GetModuleHandleW("kernel32.dll");
            nint loadLibraryAddr = GetProcAddress(hKernel32, "LoadLibraryW");
            if (loadLibraryAddr == 0)
                return (false, "Impossible de résoudre kernel32!LoadLibraryW.");

            byte[] pathBytes = Encoding.Unicode.GetBytes(fullPath + '\0');
            remoteMem = VirtualAllocEx(hProcess, 0, (nuint)pathBytes.Length, MemCommit | MemReserve, PageReadWrite);
            if (remoteMem == 0)
                return (false, $"VirtualAllocEx a échoué (code {Marshal.GetLastWin32Error()}).");

            if (!WriteProcessMemory(hProcess, remoteMem, pathBytes, (nuint)pathBytes.Length, out _))
                return (false, $"WriteProcessMemory a échoué (code {Marshal.GetLastWin32Error()}).");

            hThread = CreateRemoteThread(hProcess, 0, 0, loadLibraryAddr, remoteMem, 0, out _);
            if (hThread == 0)
                return (false, $"CreateRemoteThread a échoué (code {Marshal.GetLastWin32Error()}).");

            uint wait = WaitForSingleObject(hThread, 5000);
            if (wait != WaitObject0)
                return (false, $"Délai d'attente dépassé lors du chargement dans PID {processId}.");

            nint loadedModule = FindRemoteModuleHandle(processId, fullPath);
            return loadedModule != 0
                ? (true, $"Injectée dans PID {processId} (HMODULE 0x{loadedModule:X}).")
                : (false, $"LoadLibraryW n'a pas chargé la DLL dans PID {processId}.");
        }
        finally
        {
            if (hThread != 0) CloseHandle(hThread);
            if (remoteMem != 0) VirtualFreeEx(hProcess, remoteMem, 0, MemRelease);
            CloseHandle(hProcess);
        }
    }

    public static (bool Success, string Message) EjectDll(int processId, string dllPath)
    {
        string fullPath = Path.GetFullPath(dllPath);
        nint remoteModule = FindRemoteModuleHandle(processId, fullPath);
        if (remoteModule == 0)
            return (true, $"DLL déjà absente de PID {processId}.");

        nint hProcess = OpenProcess(ProcessCreateThread | ProcessQueryInformation | ProcessVmOperation, false, (uint)processId);
        if (hProcess == 0)
            return (false, $"Accès refusé pour décharger de PID {processId} (code {Marshal.GetLastWin32Error()}).");

        nint hThread = 0;
        try
        {
            nint hKernel32 = GetModuleHandleW("kernel32.dll");
            nint freeLibraryAddr = GetProcAddress(hKernel32, "FreeLibrary");
            if (freeLibraryAddr == 0)
                return (false, "Impossible de résoudre kernel32!FreeLibrary.");

            hThread = CreateRemoteThread(hProcess, 0, 0, freeLibraryAddr, remoteModule, 0, out _);
            if (hThread == 0)
                return (false, $"CreateRemoteThread(FreeLibrary) a échoué (code {Marshal.GetLastWin32Error()}).");

            WaitForSingleObject(hThread, 5000);
            return (true, $"Déchargée de PID {processId}.");
        }
        finally
        {
            if (hThread != 0) CloseHandle(hThread);
            CloseHandle(hProcess);
        }
    }

    public static nint FindRemoteModuleHandle(int processId, string fullDllPath)
    {
        nint snapshot = CreateToolhelp32Snapshot(Th32csSnapModule | Th32csSnapModule32, (uint)processId);
        if (snapshot == new nint(-1)) return 0;

        try
        {
            var entry = new ModuleEntry32 { dwSize = (uint)Marshal.SizeOf<ModuleEntry32>() };
            if (!Module32FirstW(snapshot, ref entry)) return 0;

            do
            {
                if (string.Equals(entry.szExePath, fullDllPath, StringComparison.OrdinalIgnoreCase))
                    return entry.modBaseAddr;
            }
            while (Module32NextW(snapshot, ref entry));

            return 0;
        }
        finally
        {
            CloseHandle(snapshot);
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ModuleEntry32
    {
        public uint dwSize;
        public uint th32ModuleID;
        public uint th32ProcessID;
        public uint GlblcntUsage;
        public uint ProccntUsage;
        public nint modBaseAddr;
        public uint modBaseSize;
        public nint hModule;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string szModule;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szExePath;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint dwDesiredAccess, [MarshalAs(UnmanagedType.Bool)] bool bInheritHandle, uint dwProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(nint hObject);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint VirtualAllocEx(nint hProcess, nint lpAddress, nuint dwSize, uint flAllocationType, uint flProtect);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool VirtualFreeEx(nint hProcess, nint lpAddress, nuint dwSize, uint dwFreeType);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WriteProcessMemory(nint hProcess, nint lpBaseAddress, byte[] lpBuffer, nuint nSize, out nuint lpNumberOfBytesWritten);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint CreateRemoteThread(nint hProcess, nint lpThreadAttributes, nuint dwStackSize, nint lpStartAddress, nint lpParameter, uint dwCreationFlags, out uint lpThreadId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint WaitForSingleObject(nint hHandle, uint dwMilliseconds);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint GetModuleHandleW(string lpModuleName);

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
    private static extern nint GetProcAddress(nint hModule, string lpProcName);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Module32FirstW(nint hSnapshot, ref ModuleEntry32 lpme);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Module32NextW(nint hSnapshot, ref ModuleEntry32 lpme);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWow64Process(nint hProcess, [MarshalAs(UnmanagedType.Bool)] out bool wow64Process);
}

public static class NativeModManager
{
    public const string DescriptorFileName = "centrum-native-mod.json";
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };
    private static readonly ConcurrentDictionary<string, List<DllInjectionRecord>> ActiveByMod = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, string> LastStatusByMod = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, List<string>> LogsByMod = new(StringComparer.OrdinalIgnoreCase);
    private static readonly object SyncLock = new();

    private static void AppendLog(string modId, string message)
    {
        var list = LogsByMod.GetOrAdd(modId, _ => []);
        list.Add($"[{DateTime.Now:HH:mm:ss}] {message}");
        if (list.Count > 25)
            list.RemoveRange(0, list.Count - 25);
    }

    public static string GetInstallRoot() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CENTRUM", "Mods");

    public static NativeModDescriptor InstallLocalDll(string dllPath, IReadOnlyList<string> targetProcesses, string? summary = null)
    {
        string fullSource = Path.GetFullPath(dllPath);
        if (!File.Exists(fullSource) || !string.Equals(Path.GetExtension(fullSource), ".dll", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Sélectionnez un fichier .dll valide.");

        var (isValidX64, rustSha, _) = ModCoreBridge.InspectPeX64(fullSource);
        if (!isValidX64)
            throw new InvalidOperationException("La DLL sélectionnée n'est pas une DLL Windows x64 valide.");

        string name = Path.GetFileNameWithoutExtension(fullSource);
        string id = SanitizeId($"local.{name}");
        string installRoot = GetInstallRoot();
        Directory.CreateDirectory(installRoot);

        string stagingDir = Path.Combine(installRoot, $".staging-{id}-{Guid.NewGuid():N}");
        string targetDir = Path.Combine(installRoot, id);

        try
        {
            Directory.CreateDirectory(stagingDir);
            string fileName = Path.GetFileName(fullSource);
            string destDll = Path.Combine(stagingDir, fileName);
            File.Copy(fullSource, destDll, overwrite: true);

            string sha256 = !string.IsNullOrWhiteSpace(rustSha)
                ? rustSha
                : Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(destDll)));

            var descriptor = new NativeModDescriptor
            {
                Id = id,
                Name = name,
                Version = "1.0.0",
                Publisher = "Local",
                Summary = string.IsNullOrWhiteSpace(summary) ? "Mod natif DLL injecté dans les processus cibles." : summary,
                DllRelativePath = fileName,
                Sha256 = sha256,
                TargetProcesses = NormalizeTargets(targetProcesses),
                InstalledAtUtc = DateTimeOffset.UtcNow
            };

            File.WriteAllText(Path.Combine(stagingDir, DescriptorFileName), JsonSerializer.Serialize(descriptor, JsonOptions));

            if (Directory.Exists(targetDir))
                ModLifecycleStore.RemovePackage(installRoot, id);

            Directory.Move(stagingDir, targetDir);
            ModLifecycleStore.SetEnabled(id, true);
            return descriptor;
        }
        finally
        {
            try { if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, recursive: true); } catch { }
        }
    }

    public static IReadOnlyList<NativeModDescriptor> LoadInstalledMods(string installRoot)
    {
        var list = new List<NativeModDescriptor>();
        if (!Directory.Exists(installRoot)) return list;

        foreach (string dir in Directory.EnumerateDirectories(installRoot))
        {
            try
            {
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
                    continue;

                string path = Path.Combine(dir, DescriptorFileName);
                if (!File.Exists(path)) continue;

                var desc = JsonSerializer.Deserialize<NativeModDescriptor>(File.ReadAllText(path), JsonOptions);
                if (desc is null || string.IsNullOrWhiteSpace(desc.Id)) continue;
                list.Add(desc);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
            }
        }

        return list.OrderBy(m => m.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static void SaveDescriptor(string installRoot, NativeModDescriptor descriptor)
    {
        descriptor.TargetProcesses = NormalizeTargets(descriptor.TargetProcesses);
        string dir = Path.Combine(installRoot, descriptor.Id);
        if (!Directory.Exists(dir))
            throw new DirectoryNotFoundException($"Dossier du mod introuvable : {descriptor.Id}");

        string path = Path.Combine(dir, DescriptorFileName);
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(descriptor, JsonOptions));
        File.Move(tmp, path, overwrite: true);
    }

    public static NativeModRuntimeState GetRuntimeState(string modId)
    {
        lock (SyncLock)
        {
            IReadOnlyList<DllInjectionRecord> records = ActiveByMod.TryGetValue(modId, out var list)
                ? list.ToArray()
                : Array.Empty<DllInjectionRecord>();
            string status = LastStatusByMod.TryGetValue(modId, out var msg) ? msg : "En attente";
            IReadOnlyList<string> logs = LogsByMod.TryGetValue(modId, out var logList)
                ? logList.ToArray()
                : Array.Empty<string>();
            return new(records, status, logs);
        }
    }

    public static bool HasEnabledNativeMods()
    {
        foreach (var mod in LoadInstalledMods(GetInstallRoot()))
        {
            if (ModLifecycleStore.IsEnabled(mod.Id))
                return true;
        }
        return false;
    }

    public static void ReconcileAll()
    {
        lock (SyncLock)
        {
            string root = GetInstallRoot();
            IReadOnlyList<NativeModDescriptor> mods = LoadInstalledMods(root);
            var activeModIds = new HashSet<string>(mods.Select(m => m.Id), StringComparer.OrdinalIgnoreCase);

            // Décharger les mods supprimés
            foreach (string trackedId in ActiveByMod.Keys.ToArray())
            {
                if (!activeModIds.Contains(trackedId))
                    EjectModInternal(trackedId);
            }

            foreach (NativeModDescriptor mod in mods)
            {
                bool enabled = ModLifecycleStore.IsEnabled(mod.Id);
                if (!enabled)
                {
                    EjectModInternal(mod.Id);
                    LastStatusByMod[mod.Id] = "En pause";
                    continue;
                }

                string dllPath = ResolveDllPath(root, mod);
                if (string.IsNullOrEmpty(dllPath) || !File.Exists(dllPath))
                {
                    LastStatusByMod[mod.Id] = "DLL introuvable";
                    continue;
                }

                var currentList = ActiveByMod.GetOrAdd(mod.Id, _ => []);
                PruneExitedProcesses(currentList);

                int injectedCount = 0;
                string? lastError = null;
                foreach (string target in mod.TargetProcesses)
                {
                    string procName = Path.GetFileNameWithoutExtension(target);
                    if (string.IsNullOrWhiteSpace(procName)) continue;

                    Process[] procs = Process.GetProcessesByName(procName);
                    foreach (Process proc in procs)
                    {
                        try
                        {
                            if (proc.Id == Environment.ProcessId) continue;
                            if (currentList.Any(r => r.ProcessId == proc.Id && string.Equals(r.DllPath, dllPath, StringComparison.OrdinalIgnoreCase)))
                            {
                                injectedCount++;
                                continue;
                            }

                            var (ok, msg) = ModDllInjector.InjectDll(proc.Id, dllPath);
                            if (!ok && msg.Contains("code Win32 5", StringComparison.Ordinal))
                            {
                                var svcResult = ModServiceClient.InjectDllViaServiceAsync(proc.Id, dllPath).GetAwaiter().GetResult();
                                if (svcResult.Success)
                                {
                                    ok = true;
                                    msg = svcResult.Message;
                                }
                                else
                                {
                                    msg = $"{msg} · {svcResult.Message}";
                                }
                            }
                            if (ok)
                            {
                                currentList.Add(new DllInjectionRecord(mod.Id, proc.Id, proc.ProcessName, dllPath));
                                injectedCount++;
                                AppendLog(mod.Id, $"Injecté dans {proc.ProcessName}.exe (PID {proc.Id})");
                            }
                            else
                            {
                                lastError = msg;
                                AppendLog(mod.Id, $"Échec sur {proc.ProcessName}.exe (PID {proc.Id}) : {msg}");
                            }
                        }
                        finally
                        {
                            proc.Dispose();
                        }
                    }
                }

                LastStatusByMod[mod.Id] = currentList.Count > 0
                    ? $"Injecté dans {currentList.Count} processus"
                    : lastError ?? $"En attente de {string.Join(", ", mod.TargetProcesses)}";
            }
        }
    }

    public static void EjectMod(string modId)
    {
        lock (SyncLock)
        {
            EjectModInternal(modId);
        }
    }

    public static void EjectAll()
    {
        lock (SyncLock)
        {
            foreach (string modId in ActiveByMod.Keys.ToArray())
                EjectModInternal(modId);
        }
    }

    private static void EjectModInternal(string modId)
    {
        if (!ActiveByMod.TryRemove(modId, out var records)) return;
        foreach (DllInjectionRecord rec in records)
        {
            try
            {
                using var proc = Process.GetProcessById(rec.ProcessId);
                if (!proc.HasExited)
                {
                    var (ok, msg) = ModDllInjector.EjectDll(rec.ProcessId, rec.DllPath);
                    if (!ok && msg.Contains("code 5", StringComparison.Ordinal))
                    {
                        var svcResult = ModServiceClient.EjectDllViaServiceAsync(rec.ProcessId, rec.DllPath).GetAwaiter().GetResult();
                        ok = svcResult.Success;
                        msg = svcResult.Message;
                    }
                    AppendLog(modId, ok ? $"Déchargé de {rec.ProcessName}.exe (PID {rec.ProcessId})" : msg);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
            {
            }
        }
    }

    private static void PruneExitedProcesses(List<DllInjectionRecord> records)
    {
        records.RemoveAll(rec =>
        {
            try
            {
                using var proc = Process.GetProcessById(rec.ProcessId);
                return proc.HasExited || ModDllInjector.FindRemoteModuleHandle(rec.ProcessId, rec.DllPath) == 0;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
            {
                return true;
            }
        });
    }

    private static string ResolveDllPath(string root, NativeModDescriptor mod)
    {
        string modDir = Path.GetFullPath(Path.Combine(root, mod.Id));
        string prefix = modDir.EndsWith(Path.DirectorySeparatorChar) ? modDir : modDir + Path.DirectorySeparatorChar;
        string full = Path.GetFullPath(Path.Combine(modDir, mod.DllRelativePath.Replace('/', Path.DirectorySeparatorChar)));
        return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? full : string.Empty;
    }

    public static List<string> NormalizeTargets(IEnumerable<string> targets)
    {
        var list = targets
            .Select(t => t.Trim())
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? t : t + ".exe")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (list.Count == 0) list.Add("explorer.exe");
        return list;
    }

    private static string SanitizeId(string raw)
    {
        string clean = Regex.Replace(raw.Trim().ToLowerInvariant(), @"[^a-z0-9._-]", "-");
        return clean.Length >= 3 ? clean[..Math.Min(clean.Length, 120)] : $"native-{Guid.NewGuid():N}"[..12];
    }
}
