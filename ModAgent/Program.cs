using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Centrum.ModAgent;

internal static class Program
{
    private static async Task Main()
    {
        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cancellation.Cancel();
        };

        while (!cancellation.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", "CENTRUM.ModService.v1", PipeDirection.InOut, PipeOptions.Asynchronous);
                await pipe.ConnectAsync(2500, cancellation.Token);
                if (!IsTrustedServiceServer(pipe)) throw new IOException("L'identité du serveur Mods n'a pas pu être vérifiée.");
                using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };

                var request = new AgentMessage(
                    "agent.heartbeat",
                    Environment.ProcessId,
                    Process.GetCurrentProcess().SessionId);
                await writer.WriteLineAsync(JsonSerializer.Serialize(request));
                using var responseTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation.Token);
                responseTimeout.CancelAfter(TimeSpan.FromSeconds(3));
                _ = await reader.ReadLineAsync(responseTimeout.Token);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { break; }
            catch (OperationCanceledException) { /* Le serveur n'a pas répondu dans le délai IPC. */ }
            catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
            {
                // Le service peut être arrêté ou en cours de mise à jour : réessayer calmement.
            }

            try { await Task.Delay(TimeSpan.FromSeconds(10), cancellation.Token); }
            catch (OperationCanceledException) { break; }
        }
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
                "CENTRUM", "Mods", "Service", "CENTRUM.ModService.exe"));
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

    private sealed record AgentMessage(string Type, int ProcessId, int SessionId, string? Payload = null);
}
