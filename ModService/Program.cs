using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Centrum.Mods.Contracts;
using System.Text;
using System.Text.Json;

namespace Centrum.ModService;

internal static class Program
{
    private const string ServiceName = ModServiceContract.ServiceName;
    private const string PipeName = ModServiceContract.PipeName;
    private const int MaxMessageCharacters = ModServiceContract.MaximumMessageCharacters;
    private const int MaxConcurrentClients = ModServiceContract.MaximumConcurrentClients;
    private const uint ServiceWin32OwnProcess = 0x00000010;
    private const uint ServiceStartPending = 0x00000002;
    private const uint ServiceRunning = 0x00000004;
    private const uint ServiceStopPending = 0x00000003;
    private const uint ServiceStopped = 0x00000001;
    private const uint AcceptStop = 0x00000001;
    private const uint AcceptShutdown = 0x00000004;
    private const uint ControlStop = 0x00000001;
    private const uint ControlShutdown = 0x00000005;
    private const int ErrorFailedServiceControllerConnect = 1063;
    private static readonly ConcurrentDictionary<uint, AgentPresence> Agents = new();
    private static readonly object LogLock = new();
    private static readonly string LogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CENTRUM", "Logs", "Mods", "ModService.log");
    private static readonly SemaphoreSlim ClientSlots = new(MaxConcurrentClients, MaxConcurrentClients);
    private static readonly ServiceMainDelegate ServiceMainCallback = ServiceMain;
    private static readonly HandlerDelegate HandlerCallback = HandleControl;
    private static readonly ManualResetEventSlim StopSignal = new(false);
    private static CancellationTokenSource? _cancellation;
    private static nint _statusHandle;

    private static void Main()
    {
        var table = new[]
        {
            new ServiceTableEntry { ServiceName = ServiceName, ServiceProc = ServiceMainCallback },
            new ServiceTableEntry { ServiceName = null, ServiceProc = null }
        };

        if (!StartServiceCtrlDispatcher(table))
        {
            int error = Marshal.GetLastWin32Error();
            if (error != ErrorFailedServiceControllerConnect)
                Environment.ExitCode = error;
        }
    }

    private static void ServiceMain(uint argumentCount, nint arguments)
    {
        _statusHandle = RegisterServiceCtrlHandlerEx(ServiceName, HandlerCallback, 0);
        if (_statusHandle == 0) return;

        _cancellation = new CancellationTokenSource();
        Log($"ServiceMain entered. PID={Environment.ProcessId}.");
        ReportStatus(ServiceStartPending, 0, 10000);

        var ready = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task server = RunPipeServerAsync(_cancellation.Token, ready);
        if (!ready.Task.Wait(TimeSpan.FromSeconds(10)))
        {
            Log("Service startup failed: named pipe did not become ready within 10 seconds.");
            _cancellation.Cancel();
            try { server.GetAwaiter().GetResult(); } catch (OperationCanceledException) { }
            ReportStatus(ServiceStopped, 0, 0);
            return;
        }

        ReportStatus(ServiceRunning, AcceptStop | AcceptShutdown, 0);
        StopSignal.Wait();
        _cancellation.Cancel();

        try { server.GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { }
        catch (IOException) { }

        ReportStatus(ServiceStopped, 0, 0);
        Log("Service stopped cleanly.");
    }

    private static uint HandleControl(uint control, uint eventType, nint eventData, nint context)
    {
        if (control is ControlStop or ControlShutdown)
        {
            Log($"SCM stop/shutdown control received: {control}.");
            ReportStatus(ServiceStopPending, 0, 3000);
            StopSignal.Set();
        }
        return 0;
    }

    private static void ReportStatus(uint state, uint acceptedControls, uint waitHint)
    {
        if (_statusHandle == 0) return;
        var status = new ServiceStatus
        {
            ServiceType = ServiceWin32OwnProcess,
            CurrentState = state,
            ControlsAccepted = acceptedControls,
            Win32ExitCode = 0,
            ServiceSpecificExitCode = 0,
            CheckPoint = state is ServiceStartPending or ServiceStopPending ? 1u : 0u,
            WaitHint = waitHint
        };
        SetServiceStatus(_statusHandle, ref status);
    }

    private static async Task RunPipeServerAsync(CancellationToken cancellationToken, TaskCompletionSource<bool> ready)
    {
        bool firstPipeInstance = true;
        while (!cancellationToken.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try
            {
                pipe = CreateSecurePipe(firstPipeInstance);
                firstPipeInstance = false;
                ready.TrySetResult(true);
            }
            catch (Exception ex)
            {
                Log($"Named pipe creation failed: {ex}");
                if (cancellationToken.IsCancellationRequested) break;
                await Task.Delay(500, cancellationToken);
                continue;
            }

            try
            {
                await pipe.WaitForConnectionAsync(cancellationToken);

                if (!ClientSlots.Wait(0))
                {
                    pipe.Dispose();
                    continue;
                }

                _ = HandleClientAsync(pipe, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                pipe.Dispose();
                break;
            }
            catch (Exception ex)
            {
                pipe.Dispose();
                Log($"Named pipe accept failed: {ex}");
                if (cancellationToken.IsCancellationRequested) break;
                await Task.Delay(500, cancellationToken);
            }
        }
    }

    private static async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        try
        {
            using (pipe)
            using (var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true))
            using (var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true })
            {
                using var idleTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                idleTimeout.CancelAfter(TimeSpan.FromSeconds(15));

                try
                {
                    int requestCount = 0;
                    if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out uint clientProcessId)
                        || clientProcessId == 0
                        || !ProcessIdToSessionId(clientProcessId, out uint clientSessionId))
                        return;

                    var boundedReader = new BoundedLineReader(reader, MaxMessageCharacters);

                    while (pipe.IsConnected && !cancellationToken.IsCancellationRequested && requestCount < ModServiceContract.MaximumRequestsPerConnection)
                    {
                        string? line = await boundedReader.ReadLineAsync(idleTimeout.Token);
                        if (line is null) break;
                        requestCount++;

                        ModServiceRequest? request;
                        try
                        {
                            request = JsonSerializer.Deserialize<ModServiceRequest>(line);
                        }
                        catch (JsonException ex)
                        {
                            Log($"Rejected malformed IPC JSON from PID={clientProcessId}: {ex.Message}");
                            break;
                        }

                        if (request is null
                            || request.ProcessId != clientProcessId
                            || request.SessionId != clientSessionId
                            || !ModServiceContract.SupportsProtocolVersion(request.ProtocolVersion))
                        {
                            Log($"Rejected IPC identity/protocol mismatch. ClientPID={clientProcessId}; Session={clientSessionId}.");
                            break;
                        }

                        if (request.Type == "agent.heartbeat")
                        {
                            if (clientSessionId == 0 || !IsTrustedAgentProcess(clientProcessId, clientSessionId))
                            {
                                Log($"Rejected untrusted agent heartbeat. PID={clientProcessId}; Session={clientSessionId}.");
                                await writer.WriteLineAsync(JsonSerializer.Serialize(
                                    new ModServiceResponse("rejected", "running", Environment.ProcessId, Agents.Count,
                                        "Identité ou session de l'agent non autorisée.")));
                                break;
                            }

                            DateTimeOffset now = DateTimeOffset.UtcNow;
                            if (Agents.TryGetValue(clientProcessId, out AgentPresence? previous)
                                && previous.LastHeartbeat > now.AddSeconds(-2))
                            {
                                await writer.WriteLineAsync(JsonSerializer.Serialize(
                                    new ModServiceResponse("rate_limited", "running", Environment.ProcessId, Agents.Count,
                                        "Heartbeat reçu trop fréquemment.")));
                                break;
                            }

                            Agents[clientProcessId] = new AgentPresence(clientSessionId, now);
                        }
                        else if (request.Type == "agent.bye")
                        {
                            Agents.TryRemove(clientProcessId, out _);
                        }
                        else if (request.Type is "dll.inject" or "dll.eject")
                        {
                            if (clientSessionId == 0 || !IsTrustedCentrumAppProcess(clientProcessId, clientSessionId))
                            {
                                Log($"Rejected untrusted DLL IPC from PID={clientProcessId}; Session={clientSessionId}.");
                                await writer.WriteLineAsync(JsonSerializer.Serialize(
                                    new ModServiceResponse("rejected", "running", Environment.ProcessId, Agents.Count,
                                        "Client non autorisé pour l'opération DLL.")));
                                break;
                            }

                            var (ok, msg) = HandleDllIpcRequest(request.Type, request.Payload);
                            var dllResp = new ModServiceResponse(
                                ok ? "ok" : "error", "running", Environment.ProcessId, Agents.Count, msg);
                            await writer.WriteLineAsync(JsonSerializer.Serialize(dllResp));
                            idleTimeout.CancelAfter(TimeSpan.FromSeconds(15));
                            continue;
                        }
                        else if (request.Type != "status")
                        {
                            Log($"Rejected unsupported IPC message type from PID={clientProcessId}.");
                            await writer.WriteLineAsync(JsonSerializer.Serialize(
                                new ModServiceResponse("rejected", "running", Environment.ProcessId, Agents.Count,
                                    "Type de message non autorisé.")));
                            break;
                        }

                        PruneInactiveAgents();
                        var response = new ModServiceResponse(
                            "ok", "running", Environment.ProcessId, Agents.Count,
                            request.Type == "status" ? "Service opérationnel." : "Message reçu.");
                        await writer.WriteLineAsync(JsonSerializer.Serialize(response));
                        idleTimeout.CancelAfter(TimeSpan.FromSeconds(15));
                    }
                }
                catch (IOException) { }
                catch (JsonException) { }
                catch (InvalidDataException) { }
                catch (OperationCanceledException) { }
                catch (Exception ex) { Log($"Unhandled IPC client error: {ex}"); }
            }
        }
        finally
        {
            ClientSlots.Release();
        }
    }

    private static bool IsTrustedCentrumAppProcess(uint processId, uint expectedSessionId)
    {
        if (!ProcessIdToSessionId(processId, out uint actualSessionId) || actualSessionId != expectedSessionId)
            return false;

        nint process = OpenProcess(0x1000, false, processId);
        if (process == 0) return false;

        try
        {
            var imagePath = new StringBuilder(32768);
            int length = imagePath.Capacity;
            if (!QueryFullProcessImageName(process, 0, imagePath, ref length))
                return false;

            return string.Equals(
                Path.GetFileName(imagePath.ToString()),
                "CENTRUM.exe",
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private sealed record ServiceDllPayload(int ProcessId, string DllPath);

    private static (bool Success, string Message) HandleDllIpcRequest(string type, string? payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
            return (false, "Paramètres DLL manquants.");

        ServiceDllPayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<ServiceDllPayload>(payloadJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (JsonException)
        {
            return (false, "Format JSON DLL invalide.");
        }

        if (payload is null || payload.ProcessId <= 0 || string.IsNullOrWhiteSpace(payload.DllPath))
            return (false, "PID ou chemin DLL invalide.");

        string fullDll = Path.GetFullPath(payload.DllPath);
        if (!File.Exists(fullDll) || !string.Equals(Path.GetExtension(fullDll), ".dll", StringComparison.OrdinalIgnoreCase))
            return (false, "Fichier DLL introuvable.");

        return type == "dll.inject"
            ? ServiceInjectDll(payload.ProcessId, fullDll)
            : ServiceEjectDll(payload.ProcessId, fullDll);
    }

    private static (bool Success, string Message) ServiceInjectDll(int processId, string fullDllPath)
    {
        nint hProcess = OpenProcess(0x0002 | 0x0400 | 0x0008 | 0x0020 | 0x0010, false, (uint)processId);
        if (hProcess == 0)
            return (false, $"Service : accès refusé au processus PID {processId} (code {Marshal.GetLastWin32Error()}).");

        nint remoteMem = 0;
        nint hThread = 0;
        try
        {
            nint hKernel32 = GetModuleHandleW("kernel32.dll");
            nint loadLibraryAddr = GetProcAddress(hKernel32, "LoadLibraryW");
            if (loadLibraryAddr == 0)
                return (false, "Service : kernel32!LoadLibraryW introuvable.");

            byte[] pathBytes = Encoding.Unicode.GetBytes(fullDllPath + '\0');
            remoteMem = VirtualAllocEx(hProcess, 0, (nuint)pathBytes.Length, 0x3000, 0x04);
            if (remoteMem == 0)
                return (false, $"Service : VirtualAllocEx a échoué (code {Marshal.GetLastWin32Error()}).");

            if (!WriteProcessMemory(hProcess, remoteMem, pathBytes, (nuint)pathBytes.Length, out _))
                return (false, $"Service : WriteProcessMemory a échoué (code {Marshal.GetLastWin32Error()}).");

            hThread = CreateRemoteThread(hProcess, 0, 0, loadLibraryAddr, remoteMem, 0, out _);
            if (hThread == 0)
                return (false, $"Service : CreateRemoteThread a échoué (code {Marshal.GetLastWin32Error()}).");

            WaitForSingleObject(hThread, 5000);
            Log($"Service injected {fullDllPath} into PID={processId}.");
            return (true, $"Injectée via service dans PID {processId}.");
        }
        finally
        {
            if (hThread != 0) CloseHandle(hThread);
            if (remoteMem != 0) VirtualFreeEx(hProcess, remoteMem, 0, 0x8000);
            CloseHandle(hProcess);
        }
    }

    private static (bool Success, string Message) ServiceEjectDll(int processId, string fullDllPath)
    {
        nint snapshot = CreateToolhelp32Snapshot(0x00000008 | 0x00000010, (uint)processId);
        if (snapshot == new nint(-1))
            return (false, $"Service : snapshot impossible sur PID {processId}.");

        nint targetModule = 0;
        try
        {
            var entry = new ModuleEntry32 { dwSize = (uint)Marshal.SizeOf<ModuleEntry32>() };
            if (Module32FirstW(snapshot, ref entry))
            {
                do
                {
                    if (string.Equals(entry.szExePath, fullDllPath, StringComparison.OrdinalIgnoreCase))
                    {
                        targetModule = entry.modBaseAddr;
                        break;
                    }
                }
                while (Module32NextW(snapshot, ref entry));
            }
        }
        finally
        {
            CloseHandle(snapshot);
        }

        if (targetModule == 0)
            return (true, $"Service : DLL déjà absente de PID {processId}.");

        nint hProcess = OpenProcess(0x0002 | 0x0400 | 0x0008, false, (uint)processId);
        if (hProcess == 0)
            return (false, $"Service : accès refusé pour décharger de PID {processId}.");

        nint hThread = 0;
        try
        {
            nint freeLibraryAddr = GetProcAddress(GetModuleHandleW("kernel32.dll"), "FreeLibrary");
            if (freeLibraryAddr == 0)
                return (false, "Service : kernel32!FreeLibrary introuvable.");

            hThread = CreateRemoteThread(hProcess, 0, 0, freeLibraryAddr, targetModule, 0, out _);
            if (hThread == 0)
                return (false, $"Service : CreateRemoteThread(FreeLibrary) a échoué.");

            WaitForSingleObject(hThread, 5000);
            return (true, $"Déchargée via service de PID {processId}.");
        }
        finally
        {
            if (hThread != 0) CloseHandle(hThread);
            CloseHandle(hProcess);
        }
    }

    private static bool IsTrustedAgentProcess(uint processId, uint expectedSessionId)
    {
        if (!ProcessIdToSessionId(processId, out uint actualSessionId) || actualSessionId != expectedSessionId)
            return false;

        nint process = OpenProcess(0x1000, false, processId);
        if (process == 0) return false;

        try
        {
            var imagePath = new StringBuilder(32768);
            int length = imagePath.Capacity;
            if (!QueryFullProcessImageName(process, 0, imagePath, ref length))
                return false;

            return string.Equals(
                Path.GetFileName(imagePath.ToString()),
                ModServiceContract.AgentExecutableName,
                StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
        finally
        {
            CloseHandle(process);
        }
    }

    private static void PruneInactiveAgents()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-35);
        foreach (var entry in Agents)
            if (entry.Value.LastHeartbeat < cutoff && Agents.TryRemove(entry.Key, out _))
                Log($"Expired inactive agent registration. PID={entry.Key}; Session={entry.Value.SessionId}.");
    }

    private static NamedPipeServerStream CreateSecurePipe(bool firstPipeInstance)
    {
        const string sddl = "D:(A;;GA;;;SY)(A;;GA;;;BA)(A;;GA;;;LS)(A;;GRGW;;;AU)";
        const uint pipeAccessDuplex = 0x00000003;
        const uint fileFlagFirstPipeInstance = 0x00080000;
        const uint fileFlagOverlapped = 0x40000000;
        const uint pipeTypeByte = 0x00000000;
        const uint pipeReadModeByte = 0x00000000;
        const uint pipeWait = 0x00000000;
        const uint pipeRejectRemoteClients = 0x00000008;

        if (!ConvertStringSecurityDescriptorToSecurityDescriptor(sddl, 1, out nint descriptor, out _))
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible de créer la politique d'accès du canal local.");

        try
        {
            var security = new SecurityAttributes
            {
                Length = Marshal.SizeOf<SecurityAttributes>(),
                SecurityDescriptor = descriptor,
                InheritHandle = false
            };

            uint openMode = pipeAccessDuplex | fileFlagOverlapped;
            if (firstPipeInstance)
                openMode |= fileFlagFirstPipeInstance;

            nint rawHandle = CreateNamedPipe(
                @"\\.\pipe\" + PipeName,
                openMode,
                pipeTypeByte | pipeReadModeByte | pipeWait | pipeRejectRemoteClients,
                MaxConcurrentClients,
                4096,
                4096,
                0,
                ref security);

            if (rawHandle == new nint(-1))
                throw new Win32Exception(Marshal.GetLastWin32Error(), "La création sécurisée du canal local a échoué.");

            var safeHandle = new SafePipeHandle(rawHandle, ownsHandle: true);
            return new NamedPipeServerStream(PipeDirection.InOut, isAsync: true, isConnected: false, safeHandle);
        }
        finally
        {
            LocalFree(descriptor);
        }
    }

    private static void Log(string message)
    {
        try
        {
            lock (LogLock)
            {
                string? directory = Path.GetDirectoryName(LogPath);
                if (string.IsNullOrWhiteSpace(directory)) return;
                Directory.CreateDirectory(directory);

                var current = new FileInfo(LogPath);
                if (current.Exists && current.Length > 1_048_576)
                {
                    string previous = LogPath + ".1";
                    if (File.Exists(previous)) File.Delete(previous);
                    File.Move(LogPath, previous);
                }

                File.AppendAllText(
                    LogPath,
                    $"{DateTimeOffset.UtcNow:O} {message}{Environment.NewLine}",
                    Encoding.UTF8);
            }
        }
        catch
        {
            // La journalisation ne doit jamais empêcher le service de répondre au SCM.
        }
    }

    private sealed record AgentPresence(uint SessionId, DateTimeOffset LastHeartbeat);

    private sealed class BoundedLineReader
    {
        private readonly StreamReader _reader;
        private readonly int _maximumCharacters;
        private readonly char[] _buffer = new char[512];
        private int _position;
        private int _length;

        public BoundedLineReader(StreamReader reader, int maximumCharacters)
        {
            _reader = reader;
            _maximumCharacters = maximumCharacters;
        }

        public async Task<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            var line = new StringBuilder();
            while (true)
            {
                if (_position >= _length)
                {
                    _length = await _reader.ReadAsync(_buffer.AsMemory(), cancellationToken);
                    _position = 0;
                    if (_length == 0)
                    {
                        if (line.Length == 0) return null;
                        throw new InvalidDataException("Message IPC terminé sans délimiteur.");
                    }
                }

                char value = _buffer[_position++];
                if (value == '\n')
                    return line.ToString().TrimEnd('\r');

                if (line.Length >= _maximumCharacters)
                    throw new InvalidDataException("Message IPC trop volumineux.");

                line.Append(value);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ServiceTableEntry
    {
        [MarshalAs(UnmanagedType.LPWStr)] public string? ServiceName;
        public ServiceMainDelegate? ServiceProc;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public uint ServiceType, CurrentState, ControlsAccepted, Win32ExitCode, ServiceSpecificExitCode, CheckPoint, WaitHint;
    }

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate void ServiceMainDelegate(uint argumentCount, nint arguments);

    [UnmanagedFunctionPointer(CallingConvention.Winapi)]
    private delegate uint HandlerDelegate(uint control, uint eventType, nint eventData, nint context);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool StartServiceCtrlDispatcher([In] ServiceTableEntry[] serviceTable);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint RegisterServiceCtrlHandlerEx(string serviceName, HandlerDelegate handler, nint context);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetServiceStatus(nint statusHandle, ref ServiceStatus status);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptor(string sddl, uint revision, out nint descriptor, out uint size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateNamedPipe(string pipeName, uint openMode, uint pipeMode, uint maxInstances, uint outBufferSize, uint inBufferSize, uint defaultTimeout, ref SecurityAttributes securityAttributes);

    [StructLayout(LayoutKind.Sequential)]
    private struct SecurityAttributes
    {
        public int Length;
        public nint SecurityDescriptor;
        [MarshalAs(UnmanagedType.Bool)] public bool InheritHandle;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(nint pipe, out uint clientProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ProcessIdToSessionId(uint processId, out uint sessionId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder imageName, ref int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint handle);

    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);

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
}
