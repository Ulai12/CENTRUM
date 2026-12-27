using Centrum.Mods;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Velopack;
using System.Runtime.InteropServices;

namespace Centrum;

public static class Program
{
    internal const string ActivateEventName = @"Local\Centrum.Activate.Event";
    private const string SingleInstanceMutexName = @"Local\Centrum.SingleInstance.Mutex";

    [STAThread]
    public static void Main(string[] args)
    {
        // Identité Windows stable pour conserver le même regroupement shell entre versions.
        SetCurrentProcessExplicitAppUserModelID("Ulai12.CENTRUM");

        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ => ModServiceInstaller.UninstallBeforeApplicationRemoval())
            .Run();

        using var instanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out bool isPrimaryInstance);
        if (!isPrimaryInstance)
        {
            if (EventWaitHandle.TryOpenExisting(ActivateEventName, out var activateEvent))
            {
                using (activateEvent)
                    activateEvent.Set();
            }
            return;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(p =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
    }
    
    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
}
