using System.Text.Json;

namespace Centrum.Mods;

public sealed record ModCoreValidationResult(bool IsAvailable, bool IsValid, int ErrorCode, string Message);

public static class ModCoreBridge
{
    public static ModCoreValidationResult ValidateManifestJson(string json)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            bool valid = root.ValueKind == JsonValueKind.Object
                && root.TryGetProperty("id", out JsonElement id)
                && id.ValueKind == JsonValueKind.String
                && root.TryGetProperty("executionModel", out JsonElement model)
                && model.ValueKind == JsonValueKind.String;
            return new ModCoreValidationResult(true, valid, valid ? 0 : -1,
                valid ? "Manifeste de test valide." : "Manifeste de test invalide.");
        }
        catch (JsonException exception)
        {
            return new ModCoreValidationResult(true, false, -1, exception.Message);
        }
    }
}
