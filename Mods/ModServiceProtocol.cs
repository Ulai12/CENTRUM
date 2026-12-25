namespace Centrum.Mods;

public static class ModServiceProtocol
{
    public const string PipeName = "CENTRUM.ModService.v1";
    public const string ServiceName = "CentrumModService";
    public const string AgentExecutableName = "CENTRUM.ModAgent.exe";
    public const string ServiceExecutableName = "CENTRUM.ModService.exe";
}

public sealed record ModServiceRequest(string Type, int ProcessId, int SessionId, string? Payload = null);
public sealed record ModServiceResponse(string Status, string ServiceState, int ServiceProcessId, int ConnectedAgents, string? Message = null);
