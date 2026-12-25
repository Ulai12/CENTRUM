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

            var existingProcesses = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ModServiceProtocol.AgentExecutableName));
            bool alreadyRunning = existingProcesses.Length > 0;
            foreach (var existingProcess in existingProcesses) existingProcess.Dispose();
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
