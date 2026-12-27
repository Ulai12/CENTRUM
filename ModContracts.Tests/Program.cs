using System.Text.Json;
using Centrum.Mods.Contracts;

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException($"Échec du test : {message}");
}

static bool IsWithinRange(int value, int minimum, int maximum)
    => value >= minimum && value <= maximum;

var request = new ModServiceRequest(
    "agent.heartbeat",
    ProcessId: 1234,
    SessionId: 2);

string requestJson = JsonSerializer.Serialize(request);
var restoredRequest = JsonSerializer.Deserialize<ModServiceRequest>(requestJson);

Check(restoredRequest is not null, "désérialisation de la requête");
Check(restoredRequest!.Type == request.Type, "type de requête conservé");
Check(restoredRequest.ProcessId == request.ProcessId, "PID conservé");
Check(restoredRequest.SessionId == request.SessionId, "session conservée");
Check(restoredRequest.ProtocolVersion == ModServiceContract.ProtocolVersion, "version par défaut de la requête");

var response = new ModServiceResponse("ok", "running", 4321, 1, "Service opérationnel.");
string responseJson = JsonSerializer.Serialize(response);
var restoredResponse = JsonSerializer.Deserialize<ModServiceResponse>(responseJson);

Check(restoredResponse is not null, "désérialisation de la réponse");
Check(restoredResponse!.Status == "ok", "statut de réponse conservé");
Check(restoredResponse.ServiceProcessId == 4321, "PID du service conservé");
Check(restoredResponse.ProtocolVersion == ModServiceContract.ProtocolVersion, "version par défaut de la réponse");

Check(ModServiceContract.SupportsProtocolVersion(ModServiceContract.ProtocolVersion), "version courante acceptée");
Check(!ModServiceContract.SupportsProtocolVersion(ModServiceContract.ProtocolVersion + 1), "version future rejetée");
Check(!ModServiceContract.SupportsProtocolVersion(0), "version nulle rejetée");
Check(ModServiceContract.MaximumMessageCharacters > 0, "limite de taille définie");
Check(IsWithinRange(ModServiceContract.MaximumConcurrentClients, 1, 32), "quota de clients borné");
Check(IsWithinRange(ModServiceContract.ClientResponseTimeoutSeconds, 1, 10), "délai client borné");

Console.WriteLine("ModContracts: tous les tests sont passés.");
