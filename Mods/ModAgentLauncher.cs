using System.Diagnostics;

namespace Centrum.Mods;

public static class ModAgentLauncher
{
    public static Task<bool> StartAsync()
    {
        try
        {
            string executable = Path.Combine(AppContext.BaseDirectory, "Mods", "Agent", ModServiceProtocol.AgentExecutableName);
            if (!File.Exists(executable)) return Task.FromResult(false);

            using var currentProcess = Process.GetCurrentProcess();
            int currentSessionId = currentProcess.SessionId;
            var existingProcesses = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ModServiceProtocol.AgentExecutableName));
            bool alreadyRunning = false;

            foreach (var existingProcess in existingProcesses)
            {
                try
                {
                    if (existingProcess.Id != currentProcess.Id && existingProcess.SessionId == currentSessionId)
                        alreadyRunning = true;
                }
                catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
                {
                    // Le processus a pu se terminer pendant l'inspection ; il ne bloque pas le lancement.
                }
                finally
                {
                    existingProcess.Dispose();
                }

                if (alreadyRunning) break;
            }

            if (alreadyRunning) return Task.FromResult(true);

            var process = Process.Start(new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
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
