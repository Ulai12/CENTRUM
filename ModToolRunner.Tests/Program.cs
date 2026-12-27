using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Centrum.Mods;

namespace Centrum.ModToolRunner.Tests;

internal static class Program
{
    private const string ModId = "centrum.sample.test";

    private static int Main()
    {
        int failures = 0;
        Run("action show_message valide", TestValidAction, ref failures);
        Run("action inconnue refusée", TestUnknownActionRejected, ref failures);
        Run("empreinte modifiée refusée", TestTamperedActionRejected, ref failures);
        Run("propriété inconnue refusée", TestUnknownPropertyRejected, ref failures);
        Run("chemin traversant refusé", TestTraversalRejected, ref failures);
        Run("permissions non vides refusées", TestPermissionsRejected, ref failures);

        Console.WriteLine($"Résultat ModToolRunner : {6 - failures}/6 tests réussis.");
        return failures == 0 ? 0 : 1;
    }

    private static void Run(string name, Action test, ref int failures)
    {
        try
        {
            test();
            Console.WriteLine($"PASS {name}");
        }
        catch (Exception exception)
        {
            failures++;
            Console.Error.WriteLine($"FAIL {name}: {exception}");
        }
    }

    private static void TestValidAction()
    {
        using var package = new TestPackage(ValidActionJson);
        IReadOnlyList<global::Centrum.Mods.ModToolRunner.ModToolAction> actions =
            global::Centrum.Mods.ModToolRunner.LoadActions(package.Root, ModId);
        Assert(actions.Count == 1, "Une action était attendue.");
        Assert(actions[0].Title == "Test CENTRUM", "Titre inattendu.");
    }

    private static void TestUnknownActionRejected()
    {
        using var package = new TestPackage("""{"schemaVersion":1,"actions":[{"type":"run_process","title":"x","message":"y"}]}""");
        Expect<InvalidDataException>(() => global::Centrum.Mods.ModToolRunner.LoadActions(package.Root, ModId));
    }

    private static void TestTamperedActionRejected()
    {
        using var package = new TestPackage(ValidActionJson);
        File.WriteAllText(package.ActionPath, """{"schemaVersion":1,"actions":[{"type":"show_message","title":"Altéré","message":"contenu modifié"}]}""");
        Expect<InvalidDataException>(() => global::Centrum.Mods.ModToolRunner.LoadActions(package.Root, ModId));
    }

    private static void TestUnknownPropertyRejected()
    {
        using var package = new TestPackage("""{"schemaVersion":1,"actions":[{"type":"show_message","title":"Test","message":"OK","command":"calc"}]}""");
        Expect<InvalidDataException>(() => global::Centrum.Mods.ModToolRunner.LoadActions(package.Root, ModId));
    }

    private static void TestTraversalRejected()
    {
        using var package = new TestPackage(ValidActionJson, entryPoint: "../outside.json");
        Expect<InvalidDataException>(() => global::Centrum.Mods.ModToolRunner.LoadActions(package.Root, ModId));
    }

    private static void TestPermissionsRejected()
    {
        using var package = new TestPackage(ValidActionJson, permissions: new[] { "network.client" });
        Expect<InvalidDataException>(() => global::Centrum.Mods.ModToolRunner.LoadActions(package.Root, ModId));
    }

    private const string ValidActionJson =
        """{"schemaVersion":1,"actions":[{"type":"show_message","title":"Test CENTRUM","message":"Action déclarative validée."}]}""";

    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Expect<TException>(Action action) where TException : Exception
    {
        try { action(); }
        catch (TException) { return; }
        throw new InvalidOperationException($"Exception {typeof(TException).Name} attendue.");
    }

    private sealed class TestPackage : IDisposable
    {
        public string Root { get; }
        public string ActionPath { get; }

        public TestPackage(string actionJson, string entryPoint = "payload/actions.json", string[]? permissions = null)
        {
            Root = Path.Combine(Path.GetTempPath(), "centrum-tool-tests-" + Guid.NewGuid().ToString("N"));
            string packageDirectory = Path.Combine(Root, ModId);
            Directory.CreateDirectory(Path.Combine(packageDirectory, "payload"));
            ActionPath = Path.Combine(packageDirectory, "payload", "actions.json");
            File.WriteAllText(ActionPath, actionJson, new UTF8Encoding(false));

            string hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(ActionPath))).ToLowerInvariant();
            var manifest = new
            {
                schemaVersion = 1,
                id = ModId,
                name = "Test Tool",
                publisher = "CENTRUM tests",
                version = "1.0.0",
                description = "Fixture de test",
                executionModel = "tool",
                entryPoint,
                architectures = new[] { "x64" },
                permissions = permissions ?? Array.Empty<string>(),
                processTargets = Array.Empty<string>(),
                files = new[] { new { path = entryPoint, sha256 = hash } }
            };
            File.WriteAllText(
                Path.Combine(packageDirectory, "manifest.json"),
                JsonSerializer.Serialize(manifest),
                new UTF8Encoding(false));
        }

        public void Dispose()
        {
            if (Directory.Exists(Root))
                Directory.Delete(Root, true);
        }
    }
}
