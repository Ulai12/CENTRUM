using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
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
                using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };

                var request = new AgentMessage(
                    "agent.heartbeat",
                    Environment.ProcessId,
                    Process.GetCurrentProcess().SessionId);
                await writer.WriteLineAsync(JsonSerializer.Serialize(request));
                _ = await reader.ReadLineAsync(cancellation.Token);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { break; }
            catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
            {
                // Le service peut être arrêté ou en cours de mise à jour : réessayer calmement.
            }

            try { await Task.Delay(TimeSpan.FromSeconds(10), cancellation.Token); }
            catch (OperationCanceledException) { break; }
        }
    }

    private sealed record AgentMessage(string Type, int ProcessId, int SessionId, string? Payload = null);
}
