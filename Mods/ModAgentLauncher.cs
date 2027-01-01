using System.Diagnostics;

namespace Centrum.Mods;

public static class ModAgentLauncher
{
    public static bool IsAgentPackagePresent()
    {
        string executable = Path.Combine(AppContext.BaseDirectory, "Mods", "Agent", ModServiceProtocol.AgentExecutableName);
        return File.Exists(executable);
    }

    public static bool IsAgentRunning()
    {
        try
        {
            using var current = Process.GetCurrentProcess();
            using var existing = Mutex.OpenExisting($"Local\\CENTRUM.ModAgent.{current.SessionId}");
            return true;
        }
        catch (WaitHandleCannotBeOpenedException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return true;
        }
    }

    /// <summary>Lance l'agent de session ; son mutex nommé garantit l'unicité par session.</summary>
    public static Task<bool> StartAsync()
    {
        try
        {
            string executable = Path.Combine(AppContext.BaseDirectory, "Mods", "Agent", ModServiceProtocol.AgentExecutableName);
            if (!File.Exists(executable)) return Task.FromResult(false);

            using var process = Process.Start(new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(executable)!
            });
            return Task.FromResult(process is not null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return Task.FromResult(false);
        }
    }
}
