namespace Centrum.Mods.Contracts;

/// <summary>
/// Contrat IPC unique partagé par l'application, le service Windows et l'agent utilisateur.
/// Toute évolution incompatible doit incrémenter ProtocolVersion et le nom du canal.
/// </summary>
public static class ModServiceContract
{
    public const int ProtocolVersion = 1;
    public const string PipeName = "CENTRUM.ModService.v1";
    public const string ServiceName = "CentrumModService";
    public const string AgentExecutableName = "CENTRUM.ModAgent.exe";
    public const string ServiceExecutableName = "CENTRUM.ModService.exe";
    public const int MaximumMessageCharacters = 4096;
    public const int MaximumConcurrentClients = 8;
    public const int MaximumRequestsPerConnection = 32;
    public const int ClientResponseTimeoutSeconds = 3;

    public static bool SupportsProtocolVersion(int version) => version == ProtocolVersion;
}

public sealed record ModServiceRequest(
    string Type,
    int ProcessId,
    int SessionId,
    string? Payload = null,
    int ProtocolVersion = ModServiceContract.ProtocolVersion);

public sealed record ModServiceResponse(
    string Status,
    string ServiceState,
    int ServiceProcessId,
    int ConnectedAgents,
    string? Message = null,
    int ProtocolVersion = ModServiceContract.ProtocolVersion);
