using System;
using System.Threading;

namespace CustomReminder;

/// <summary>
/// Custom entry point. The single-instance check must run BEFORE the XAML
/// runtime starts: a process that initializes XAML and then exits during
/// startup crashes inside CoreMessaging.dll (fail-fast 0xc0000602), which is
/// what users saw when launching the app while it was already running.
/// </summary>
public static class Program
{
    private static Mutex? _singleInstance;

    [STAThread]
    private static void Main(string[] args)
    {
        _singleInstance = new Mutex(true, @"Local\CustomReminder.PaulSwann", out var createdNew);
        if (!createdNew)
        {
            // Another instance owns the app — ask it to come forward, then
            // return. No XAML has been initialized, so exiting is safe.
            try
            {
                using var request = EventWaitHandle.OpenExisting(@"Local\CustomReminder.Show");
                request.Set();
            }
            catch (WaitHandleCannotBeOpenedException) { }
            return;
        }

        WinRT.ComWrappersSupport.InitializeComWrappers();
        Microsoft.UI.Xaml.Application.Start(p =>
        {
            var context = new Microsoft.UI.Dispatching.DispatcherQueueSynchronizationContext(
                Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());
            SynchronizationContext.SetSynchronizationContext(context);
            _ = new App();
        });
    }
}
