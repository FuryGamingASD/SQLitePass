using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using SQLitePass.Core.Services;
using SQLitePass.Desktop.Services;

namespace SQLitePass.Desktop;

public sealed partial class App : Application
{
    internal static TaskCompletionSource<string?>? UnexpectedErrorRecoveryProbe { get; set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = Avalonia.Controls.ShutdownMode.OnLastWindowClose;
            if (AppContext.GetData("SQLitePass.AutoTypeProbePeer") is string[] { Length: 2 } peer)
            {
                desktop.MainWindow = NativeAutoTypeVerification.CreatePeerWindow(peer[0], peer[1]);
                base.OnFrameworkInitializationCompleted();
                return;
            }
            var settings = AppSettingsManager.Load();
            var machinePolicy = MachinePolicyManager.LoadSystemPolicy();
            if (AppContext.GetData("SQLitePass.TrayProbe") is true && NativeTrayVerification.UsesXWaylandCloseProbe)
                settings.CloseToTray = true;
            bool sessionLockProbe = AppContext.GetData("SQLitePass.InteractiveSessionLockProbe") is true;
            if (sessionLockProbe)
            {
                settings.AutoLockMinutes = 0;
                settings.EnableDualFileBackup = false;
            }
            AppLogger.Configure(settings.EnableDiagnosticLogging);
            if (!machinePolicy.IsValid)
                AppLogger.LogWarning("The machine policy is invalid; vault access and restricted actions are disabled.");
            RequestedThemeVariant = settings.DarkMode ? ThemeVariant.Dark : ThemeVariant.Light;
            var window = new VaultWindow(settings, useNativeSession: true, clipboard: null, machinePolicy: machinePolicy);
            desktop.MainWindow = window;
            RegisterUnexpectedErrorHandlers(desktop);
            if (OperatingSystem.IsWindows() && Program.WindowsInstance is { } instance)
            {
                instance.RegisterActivationHandler(() => Dispatcher.UIThread.Post(ActivateVaultWindow));
                instance.RegisterShutdownHandler(() => Dispatcher.UIThread.Post(RequestExitForAllVaultWindows));
            }
            if (desktop.Args?.Contains("--minimized", StringComparer.OrdinalIgnoreCase) == true)
                window.StartInTray();
            var updateProbe = AppContext.GetData("SQLitePass.AppImageUpdateProbe") as string[];
            if (AppContext.GetData("SQLitePass.StartupProbe") is true || updateProbe != null)
            {
                window.Opened += StartProbe;
                void StartProbe(object? sender, EventArgs args)
                {
                    window.Opened -= StartProbe;
                    Dispatcher.UIThread.Post(async () =>
                    {
                        try
                        {
                            if (!window.IsVisible || window.TryGetPlatformHandle() is not { Handle: var handle } || handle == IntPtr.Zero)
                                throw new InvalidOperationException("The native window did not open.");
                            if (updateProbe != null)
                            {
                                await NativeAppImageUpdateVerification.VerifyAsync(window, updateProbe);
                                return;
                            }
                            if (sessionLockProbe)
                            {
                                bool passed = await NativeDesktopSessionVerification.VerifySessionLockInteractivelyAsync(window);
                                if (OperatingSystem.IsLinux()) desktop.Shutdown(passed ? 0 : 1);
                                return;
                            }
                            if (AppContext.GetData("SQLitePass.WindowsClipboardSyncGuardProbe") is true)
                            {
                                bool passed = await NativeClipboardVerification.VerifyWindowsClipboardSyncGuardAsync(window);
                                desktop.Shutdown(passed ? 0 : 1);
                                return;
                            }
                            if (AppContext.GetData("SQLitePass.LinuxClipboardManagerGuardProbe") is true)
                            {
                                bool passed = await NativeClipboardVerification.VerifyLinuxClipboardManagerGuardAsync(window);
                                desktop.Shutdown(passed ? 0 : 1);
                                return;
                            }
                            if (AppContext.GetData("SQLitePass.ClipboardProbe") is true) await NativeClipboardVerification.VerifyAsync(window);
                            if (AppContext.GetData("SQLitePass.TrayProbe") is true) await NativeTrayVerification.VerifyAsync(window);
                            if (AppContext.GetData("SQLitePass.AutoTypeProbe") is true) await NativeAutoTypeVerification.VerifyAsync(window);
                            if (OperatingSystem.IsWindows() && AppContext.GetData("SQLitePass.AutoTypeProbe") is true)
                                await NativeWorkspaceVerification.VerifyAsync(window);
                            if (AppContext.GetData("SQLitePass.TrayProbe") is true)
                            {
                                await NativeDesktopSessionVerification.VerifyAsync(window);
                                await NativeDesktopSessionVerification.VerifyUnexpectedDispatcherErrorAsync(window);
                            }
                            window.Close();
                        }
                        catch (Exception error)
                        {
                            Console.Error.WriteLine(error);
                            await window.LockVaultAsync();
                            desktop.Shutdown(1);
                        }
                    }, DispatcherPriority.Background);
                }
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    internal void OpenAdditionalVaultWindow()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        var settings = AppSettingsManager.Load();
        var window = new VaultWindow(settings, useNativeSession: true, clipboard: null,
            machinePolicy: MachinePolicyManager.LoadSystemPolicy());
        window.Show();
    }

    internal IReadOnlyList<VaultWindow> GetOpenVaultWindows() =>
        ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop
            ? desktop.Windows.OfType<VaultWindow>().Where(window => window.CurrentSession is not null).ToArray()
            : [];

    internal async Task LockAllVaultWindowsAsync()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        await VaultWindow.LockVaultSessionsAsync(desktop.Windows.OfType<VaultWindow>());
    }

    private void ActivateVaultWindow()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        VaultWindow? window = desktop.Windows.OfType<VaultWindow>().FirstOrDefault(candidate => candidate.IsVisible)
            ?? desktop.Windows.OfType<VaultWindow>().FirstOrDefault();
        window?.ShowFromTray();
    }

    private void RequestExitForAllVaultWindows()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop) return;
        foreach (VaultWindow window in desktop.Windows.OfType<VaultWindow>().ToArray()) window.RequestExit();
    }

    private static void RegisterUnexpectedErrorHandlers(IClassicDesktopStyleApplicationLifetime desktop)
    {
        bool recovering = false;
        bool exiting = false;
        Dispatcher.UIThread.UnhandledException += OnDispatcherError;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskError;
        desktop.Exit += (_, _) =>
        {
            Volatile.Write(ref exiting, true);
            Dispatcher.UIThread.UnhandledException -= OnDispatcherError;
            TaskScheduler.UnobservedTaskException -= OnUnobservedTaskError;
        };

        void OnDispatcherError(object? sender, DispatcherUnhandledExceptionEventArgs args)
        {
            args.Handled = true;
            if (recovering)
            {
                string diagnostic = $"A second dispatcher error interrupted vault recovery: {args.Exception}";
                AppLogger.LogError("A second dispatcher error occurred during vault recovery", args.Exception);
                if (UnexpectedErrorRecoveryProbe is { } probe)
                {
                    probe.TrySetResult(diagnostic);
                    return;
                }
                desktop.Shutdown(1);
                return;
            }
            _ = RecoverAsync(args.Exception);
        }

        void OnUnobservedTaskError(object? sender, UnobservedTaskExceptionEventArgs args)
        {
            if (Volatile.Read(ref exiting)) return;
            var error = args.Exception;
            Dispatcher.UIThread.Post(() => _ = RecoverAsync(error), DispatcherPriority.Send);
            args.SetObserved();
        }

        async Task RecoverAsync(Exception error)
        {
            if (recovering) return;
            recovering = true;
            bool recovered = false;
            string? recoveryFailure = null;
            var probe = UnexpectedErrorRecoveryProbe;
            try
            {
                AppLogger.LogError("Unexpected desktop error", error);
                foreach (VaultWindow window in desktop.Windows.OfType<VaultWindow>().ToArray())
                    recovered |= await window.LockAfterUnexpectedErrorAsync();
                if (!recovered) recoveryFailure = "No open vault session could be locked after the unexpected desktop error.";
            }
            catch (Exception lockError)
            {
                AppLogger.LogError("Could not lock the vault after an unexpected desktop error", lockError);
                recoveryFailure = lockError.ToString();
            }
            finally
            {
                recovering = false;
                probe?.TrySetResult(recovered ? null : recoveryFailure ?? "Vault recovery did not complete.");
            }

            if (!recovered && probe is null) desktop.Shutdown(1);
        }
    }
}
