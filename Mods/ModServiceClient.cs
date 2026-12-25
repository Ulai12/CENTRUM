using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Centrum.Mods;

public static class ModServiceClient
{
    public static async Task<bool> IsAvailableAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", ModServiceProtocol.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(1200, cancellationToken);
            using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };

            var request = new ModServiceRequest("status", Environment.ProcessId, Process.GetCurrentProcess().SessionId);
            await writer.WriteLineAsync(JsonSerializer.Serialize(request));
            string? responseLine = await reader.ReadLineAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(responseLine)) return false;

            var response = JsonSerializer.Deserialize<ModServiceResponse>(responseLine);
            return response?.Status == "ok" && response.ServiceState == "running";
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException or JsonException or OperationCanceledException)
        {
            return false;
        }
    }
}
