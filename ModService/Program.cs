using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Centrum.ModService;

internal static class Program
{
    private const string ServiceName = "CentrumModService";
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
    private static readonly ConcurrentDictionary<int, DateTimeOffset> Agents = new();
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
        ReportStatus(ServiceStartPending, 0, 3000);
        ReportStatus(ServiceRunning, AcceptStop | AcceptShutdown, 0);

        Task server = RunPipeServerAsync(_cancellation.Token);
        StopSignal.Wait();
        _cancellation.Cancel();

        try { server.GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { }
        catch (IOException) { }

        ReportStatus(ServiceStopped, 0, 0);
    }

    private static uint HandleControl(uint control, uint eventType, nint eventData, nint context)
    {
        if (control is ControlStop or ControlShutdown)
        {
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

    private static async Task RunPipeServerAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            var pipe = new NamedPipeServerStream(
                "CENTRUM.ModService.v1",
                PipeDirection.InOut,
                NamedPipeServerStream.MaxAllowedServerInstances,
                PipeTransmissionMode.Byte,
                PipeOptions.Asynchronous,
                4096,
                4096);

            try
            {
                ApplyPipeAccessPolicy(pipe);
                await pipe.WaitForConnectionAsync(cancellationToken);
                _ = HandleClientAsync(pipe, cancellationToken);
            }
            catch
            {
                pipe.Dispose();
                if (cancellationToken.IsCancellationRequested) break;
                await Task.Delay(500, cancellationToken);
            }
        }
    }

    private static async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken cancellationToken)
    {
        using (pipe)
        using (var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true))
        using (var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true })
        {
            try
            {
                while (pipe.IsConnected && !cancellationToken.IsCancellationRequested)
                {
                    string? line = await reader.ReadLineAsync(cancellationToken);
                    if (line is null) break;
                    var request = JsonSerializer.Deserialize<ServiceRequest>(line);
                    if (request is null) continue;

                    if (request.Type == "agent.heartbeat" && request.ProcessId > 0)
                        Agents[request.ProcessId] = DateTimeOffset.UtcNow;
                    else if (request.Type == "agent.bye")
                        Agents.TryRemove(request.ProcessId, out _);

                    PruneInactiveAgents();
                    var response = new ServiceResponse(
                        "ok", "running", Environment.ProcessId, Agents.Count,
                        request.Type == "status" ? "Service opérationnel." : "Message reçu.");
                    await writer.WriteLineAsync(JsonSerializer.Serialize(response));
                }
            }
            catch (IOException) { }
            catch (JsonException) { }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        }
    }

    private static void PruneInactiveAgents()
    {
        DateTimeOffset cutoff = DateTimeOffset.UtcNow.AddSeconds(-35);
        foreach (var entry in Agents)
            if (entry.Value < cutoff)
                Agents.TryRemove(entry.Key, out _);
    }

    private static void ApplyPipeAccessPolicy(NamedPipeServerStream pipe)
    {
        const string sddl = "D:(A;;GA;;;SY)(A;;GA;;;BA)(A;;GA;;;LS)(A;;GRGW;;;AU)";
        if (!ConvertStringSecurityDescriptorToSecurityDescriptor(sddl, 1, out nint descriptor, out _))
            throw new InvalidOperationException("Impossible de créer la politique d'accès du canal local.");

        try
        {
            if (!GetSecurityDescriptorDacl(descriptor, out bool present, out nint dacl, out _) || !present)
                throw new InvalidOperationException("La liste de contrôle d'accès du canal est invalide.");

            uint result = SetSecurityInfo(
                pipe.SafePipeHandle.DangerousGetHandle(), 1, 0x00000004 | 0x80000000,
                0, 0, dacl, 0);
            if (result != 0)
                throw new InvalidOperationException($"Impossible de sécuriser le canal local (code {result}).");
        }
        finally { LocalFree(descriptor); }
    }

    private sealed record ServiceRequest(string Type, int ProcessId, int SessionId, string? Payload);
    private sealed record ServiceResponse(string Status, string ServiceState, int ServiceProcessId, int ConnectedAgents, string? Message);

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

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetSecurityDescriptorDacl(nint descriptor, out bool present, out nint dacl, out bool defaulted);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern uint SetSecurityInfo(nint handle, uint objectType, uint securityInformation, nint owner, nint group, nint dacl, nint sacl);

    [DllImport("kernel32.dll")]
    private static extern nint LocalFree(nint memory);
}
