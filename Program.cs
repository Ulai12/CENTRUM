using Centrum.Mods;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Velopack;

namespace Centrum;

public static class Program
{
    internal const string ActivateEventName = @"Local\\Centrum.Activate.Event";
    private const string SingleInstanceMutexName = @"Local\\Centrum.SingleInstance.Mutex";

    [STAThread]
    public static void Main(string[] args)
    {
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
}
