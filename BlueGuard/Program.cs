// Copyright (C) 2026 Niclas Rogulski. All rights reserved.
// SPDX-License-Identifier: MPL-2.0

using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;

namespace BlueGuard;

// Replaces the XAML-generated Main (DISABLE_XAML_GENERATED_MAIN) so a second launch hands its
// activation to the running instance instead of adding a second tray icon.
public static class Program
{
    [STAThread]
    private static void Main()
    {
        WinRT.ComWrappersSupport.InitializeComWrappers();

        var main = AppInstance.FindOrRegisterForKey("BlueGuard");
#if DEBUG
        // Captures run on their own, beside a running instance.
        if (!main.IsCurrent && !Views.StoreCapture.Requested)
#else
        if (!main.IsCurrent)
#endif
        {
            // ponytail: blocking wait is fine here — no window or message loop exists yet on this STA.
            var args = AppInstance.GetCurrent().GetActivatedEventArgs();
            Task.Run(() => main.RedirectActivationToAsync(args).AsTask()).Wait();
            return;
        }

        Application.Start(p =>
        {
            SynchronizationContext.SetSynchronizationContext(
                new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread()));
            _ = new App();
        });
    }
}
