using System.Collections.Concurrent;
using System.ComponentModel;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Centrum.Mods.Contracts;
using System.Text;
using System.Text.Json;
using System.Security.Principal;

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
    private static readonly ConcurrentDictionary<int, Task> ClientTasks = new();
    private static int _nextClientTaskId;
    private static int _uninstallRequested;
    private static readonly object LogLock = new();
    private static readonly string ServiceDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "CENTRUM", "Mods", "Service");
    private static readonly string InstallOwnerSidPath = Path.Combine(ServiceDirectory, ".centrum-install-owner");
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

        DrainClientTasks(TimeSpan.FromSeconds(5));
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

                TrackClient(pipe, cancellationToken);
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

    private static void TrackClient(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        int taskId = Interlocked.Increment(ref _nextClientTaskId);
        Task task = HandleClientAsync(pipe, cancellationToken);
        ClientTasks[taskId] = task;
        _ = task.ContinueWith(
            completed => ClientTasks.TryRemove(taskId, out Task? ignored),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static void DrainClientTasks(TimeSpan timeout)
    {
        Task[] activeTasks = ClientTasks.Values.ToArray();
        if (activeTasks.Length == 0) return;

        try
        {
            if (!Task.WhenAll(activeTasks).Wait(timeout))
                Log($"Shutdown drain timed out with {ClientTasks.Count} IPC client handler(s) still active.");
        }
        catch (AggregateException ex)
        {
            Log($"IPC client handler fault during shutdown: {ex.Flatten()}");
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

                        if (request.Type == "service.uninstall")
                        {
                            if (clientSessionId == 0 || !IsAuthorizedUninstallClient(pipe, out string callerSid))
                            {
                                Log($"Rejected unauthorized service uninstall request. PID={clientProcessId}; Session={clientSessionId}.");
                                await writer.WriteLineAsync(JsonSerializer.Serialize(
                                    new ModServiceResponse("rejected", "running", Environment.ProcessId, Agents.Count,
                                        "Seul le compte propriétaire de l'installation peut désinstaller le service.")));
                                break;
                            }

                            if (Interlocked.CompareExchange(ref _uninstallRequested, 1, 0) != 0)
                            {
                                await writer.WriteLineAsync(JsonSerializer.Serialize(
                                    new ModServiceResponse("busy", "running", Environment.ProcessId, Agents.Count,
                                        "Une désinstallation du service est déjà en cours.")));
                                break;
                            }

                            if (!TryMarkServiceForDeletion(out int deleteError))
                            {
                                Interlocked.Exchange(ref _uninstallRequested, 0);
                                Log($"Self-uninstall SCM request failed for owner SID={callerSid}; Win32Error={deleteError}.");
                                await writer.WriteLineAsync(JsonSerializer.Serialize(
                                    new ModServiceResponse("error", "running", Environment.ProcessId, Agents.Count,
                                        $"Le gestionnaire de services a refusé la suppression (code {deleteError}).")));
                                break;
                            }

                            Log($"Service self-uninstall authorized for owner SID={callerSid}; SCM deletion marked.");
                            await writer.WriteLineAsync(JsonSerializer.Serialize(
                                new ModServiceResponse("ok", "stopping", Environment.ProcessId, Agents.Count,
                                    "Suppression du service enregistrée ; arrêt en cours.")));
                            StopSignal.Set();
                            return;
                        }
                        else if (request.Type == "agent.heartbeat")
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

    private static bool IsAuthorizedUninstallClient(NamedPipeServerStream pipe, out string callerSid)
    {
        callerSid = string.Empty;
        try
        {
            string? clientSid = null;
            pipe.RunAsClient(() =>
            {
                using WindowsIdentity? identity = WindowsIdentity.GetCurrent(ifImpersonating: true);
                clientSid = identity?.User?.Value;
            });

            if (string.IsNullOrWhiteSpace(clientSid) || !File.Exists(InstallOwnerSidPath))
                return false;

            if ((File.GetAttributes(InstallOwnerSidPath) & FileAttributes.ReparsePoint) != 0)
                return false;

            string ownerSid = File.ReadAllText(InstallOwnerSidPath).Trim();
            _ = new SecurityIdentifier(ownerSid);
            if (!string.Equals(clientSid, ownerSid, StringComparison.OrdinalIgnoreCase))
                return false;

            callerSid = clientSid;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException
            or System.Security.SecurityException or InvalidOperationException)
        {
            Log($"Uninstall caller identity validation failed: {ex.Message}");
            return false;
        }
    }

    private static bool TryMarkServiceForDeletion(out int error)
    {
        nint manager = OpenSCManager(null, null, 0x0001); // SC_MANAGER_CONNECT
        if (manager == 0)
        {
            error = Marshal.GetLastWin32Error();
            return false;
        }

        try
        {
            nint service = OpenService(manager, ServiceName, 0x00010000); // DELETE
            if (service == 0)
            {
                error = Marshal.GetLastWin32Error();
                return false;
            }

            try
            {
                if (!DeleteService(service))
                {
                    error = Marshal.GetLastWin32Error();
                    return false;
                }

                error = 0;
                return true;
            }
            finally
            {
                CloseServiceHandle(service);
            }
        }
        finally
        {
            CloseServiceHandle(manager);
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
    private static extern nint OpenSCManager(string? machineName, string? databaseName, uint desiredAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint OpenService(nint serviceManager, string serviceName, uint desiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DeleteService(nint serviceHandle);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseServiceHandle(nint handle);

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
}
