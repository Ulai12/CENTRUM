using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using Centrum.Mods.Contracts;

namespace Centrum.Mods;

public sealed record ModServiceStatusInfo(bool IsAvailable, int? ServiceProcessId, int ConnectedAgents, string Message);

public static class ModServiceClient
{
    public static async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        var status = await GetStatusAsync(cancellationToken);
        return status.IsAvailable;
    }

    public static async Task<ModServiceStatusInfo> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(ModServiceContract.ClientResponseTimeoutSeconds));
            using var pipe = new NamedPipeClientStream(".", ModServiceProtocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(1200, timeout.Token);
            if (!IsTrustedServiceServer(pipe))
                return new(false, null, 0, "Identité du service non vérifiée.");
            using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };

            var request = new ModServiceRequest("status", Environment.ProcessId, Process.GetCurrentProcess().SessionId);
            await writer.WriteLineAsync(JsonSerializer.Serialize(request));
            string? responseLine = await reader.ReadLineAsync(timeout.Token);
            if (string.IsNullOrWhiteSpace(responseLine))
                return new(false, null, 0, "Le service a fermé le canal sans réponse.");

            var response = JsonSerializer.Deserialize<ModServiceResponse>(responseLine);
            bool ok = response is not null
                && ModServiceContract.SupportsProtocolVersion(response.ProtocolVersion)
                && response.Status == "ok"
                && response.ServiceState == "running";

            return ok
                ? new(true, response!.ServiceProcessId, response.ConnectedAgents, response.Message ?? "Service opérationnel.")
                : new(false, null, 0, response?.Message ?? "Réponse du service incompatible.");
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or JsonException or OperationCanceledException)
        {
            return new(false, null, 0, "Canal local indisponible.");
        }
    }

    public static Task<(bool Success, string Message)> InjectDllViaServiceAsync(int processId, string dllPath, CancellationToken cancellationToken = default) =>
        SendDllIpcAsync("dll.inject", processId, dllPath, cancellationToken);

    public static Task<(bool Success, string Message)> EjectDllViaServiceAsync(int processId, string dllPath, CancellationToken cancellationToken = default) =>
        SendDllIpcAsync("dll.eject", processId, dllPath, cancellationToken);

    private static async Task<(bool Success, string Message)> SendDllIpcAsync(string type, int processId, string dllPath, CancellationToken cancellationToken)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
            using var pipe = new NamedPipeClientStream(".", ModServiceProtocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(1500, timeout.Token);
            if (!IsTrustedServiceServer(pipe))
                return (false, "Identité du service non vérifiée.");

            using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };

            string payload = JsonSerializer.Serialize(new { ProcessId = processId, DllPath = dllPath });
            var request = new ModServiceRequest(type, Environment.ProcessId, Process.GetCurrentProcess().SessionId, payload);
            await writer.WriteLineAsync(JsonSerializer.Serialize(request));
            string? responseLine = await reader.ReadLineAsync(timeout.Token);
            if (string.IsNullOrWhiteSpace(responseLine))
                return (false, "Le service n'a pas répondu.");

            var response = JsonSerializer.Deserialize<ModServiceResponse>(responseLine);
            if (response is null || !ModServiceContract.SupportsProtocolVersion(response.ProtocolVersion))
                return (false, "Réponse IPC incompatible.");

            return (response.Status == "ok", response.Message ?? "Opération terminée.");
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or JsonException or OperationCanceledException)
        {
            return (false, $"Service indisponible : {ex.Message}");
        }
    }

    public static async Task<bool> RequestUninstallAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(6));
            using var pipe = await ConnectToServicePipeAsync(timeout.Token);
            if (pipe is null || !IsTrustedServiceServer(pipe)) return false;

            using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
            var request = new ModServiceRequest("service.uninstall", Environment.ProcessId, Process.GetCurrentProcess().SessionId);
            await writer.WriteLineAsync(JsonSerializer.Serialize(request));
            string? responseLine = await reader.ReadLineAsync(timeout.Token);
            if (string.IsNullOrWhiteSpace(responseLine)) return false;

            var response = JsonSerializer.Deserialize<ModServiceResponse>(responseLine);
            return response is not null
                && ModServiceContract.SupportsProtocolVersion(response.ProtocolVersion)
                && response.Status == "ok"
                && response.ServiceState == "stopping";
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException
            or JsonException or OperationCanceledException or InvalidOperationException)
        {
            return false;
        }
    }


    private static async Task<NamedPipeClientStream?> ConnectToServicePipeAsync(CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();
        const int totalTimeoutMilliseconds = 5500;
        const int attemptTimeoutMilliseconds = 500;

        while (stopwatch.ElapsedMilliseconds < totalTimeoutMilliseconds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var pipe = new NamedPipeClientStream(
                ".", ModServiceProtocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);

            try
            {
                await pipe.ConnectAsync(attemptTimeoutMilliseconds, cancellationToken);
                return pipe;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException)
            {
                pipe.Dispose();
                int remaining = totalTimeoutMilliseconds - (int)stopwatch.ElapsedMilliseconds;
                if (remaining <= 0) break;
                await Task.Delay(Math.Min(150, remaining), cancellationToken);
            }
        }

        return null;
    }

    private static bool IsTrustedServiceServer(NamedPipeClientStream pipe)
    {
        if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle.DangerousGetHandle(), out uint processId) || processId == 0)
            return false;

        nint process = OpenProcess(0x1000, false, processId);
        if (process == 0) return false;

        try
        {
            var imagePath = new StringBuilder(32768);
            int length = imagePath.Capacity;
            if (!QueryFullProcessImageName(process, 0, imagePath, ref length))
                return false;

            string expectedPath = Path.GetFullPath(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                "CENTRUM", "Mods", "Service", ModServiceProtocol.ServiceExecutableName));
            return string.Equals(Path.GetFullPath(imagePath.ToString()), expectedPath, StringComparison.OrdinalIgnoreCase);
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

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeServerProcessId(nint pipe, out uint serverProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern nint OpenProcess(uint desiredAccess, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool QueryFullProcessImageName(nint process, uint flags, StringBuilder imageName, ref int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(nint handle);
}
