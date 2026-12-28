using System;
using System.Threading.Tasks;
using System.Windows;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;

namespace SQLitePass.UI
{
    public partial class App : System.Windows.Application
    {
        private SQLitePass.UI.Services.SystemTrayCoordinator? _startupTray;
        private LoginWindow? _loginWindow;
        internal SQLitePass.UI.Services.SingleInstanceCoordinator? InstanceCoordinator { get; set; }
        private bool _openingVault;
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            AppLogger.LogInfo("=== SQLitePass starting ===");

            DispatcherUnhandledException += (s, args) =>
            {
                AppLogger.LogError("DispatcherUnhandledException caught", args.Exception);
                MainWindow[] openWindows = Windows.OfType<MainWindow>().ToArray();
                if (openWindows.Length == 0)
                {
                    args.Handled = true;
                    Shutdown(1);
                    return;
                }

                try
                {
                    bool recovered = false;
                    foreach (MainWindow window in openWindows) recovered |= window.LockAfterUnexpectedError();
                    if (!recovered)
                    {
                        args.Handled = true;
                        Shutdown(1);
                        return;
                    }

                    MessageBox.Show(SQLitePass.UI.Services.LocalizationManager.GetString("ErrorUnexpected"), SQLitePass.UI.Services.LocalizationManager.GetString("ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
                    args.Handled = true;
                }
                catch (Exception recoveryException)
                {
                    AppLogger.LogError("Failed to fail closed after a dispatcher exception", recoveryException);
                    args.Handled = true;
                    Shutdown(1);
                }
            };

            AppDomain.CurrentDomain.UnhandledException += (s, args) =>
            {
                if (args.ExceptionObject is Exception ex)
                {
                    AppLogger.LogError("AppDomain.UnhandledException caught", ex);
                }
            };

            TaskScheduler.UnobservedTaskException += (s, args) =>
            {
                AppLogger.LogError("TaskScheduler.UnobservedTaskException caught", args.Exception);
                try
                {
                    if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
                    Dispatcher.BeginInvoke(new Action(() =>
                    {
                        bool recovered = false;
                        foreach (MainWindow window in Windows.OfType<MainWindow>().ToArray())
                            recovered |= window.LockAfterUnexpectedError();
                        if (recovered) return;
                        Shutdown(1);
                    }));
                    args.SetObserved();
                }
                catch (Exception recoveryException)
                {
                    AppLogger.LogError("Failed to schedule fail-closed handling for an unobserved task", recoveryException);
                }
            };

            ShutdownMode = ShutdownMode.OnExplicitShutdown;

            var settings = SQLitePass.Core.Services.AppSettingsManager.Load();
            AppLogger.Configure(settings.EnableDiagnosticLogging);
            SQLitePass.UI.Services.WindowPresentationService.Register();
            SQLitePass.UI.Services.LocalizationManager.ApplyLanguage(settings.Language);
            SQLitePass.UI.Services.ThemeManager.ApplyTheme(settings.DarkMode);
            InstanceCoordinator?.RegisterActivationHandler(RequestWindowActivation);
            InstanceCoordinator?.RegisterShutdownHandler(RequestApplicationShutdown);

            if (Environment.GetCommandLineArgs().Contains("--minimized", StringComparer.OrdinalIgnoreCase))
            {
                _startupTray = new SQLitePass.UI.Services.SystemTrayCoordinator(
                    () => OpenVaultWindow(),
                    () => new PasswordGeneratorDialog().ShowDialog(),
                    () => { },
                    () => Shutdown());
                return;
            }
            OpenVaultWindow();
        }

        private async void OpenVaultWindow(Window? owner = null)
        {
            if (_openingVault) return;
            _openingVault = true;
            try
            {

            var login = new LoginWindow();
            if (owner?.IsVisible == true) login.Owner = owner;
            _loginWindow = login;
            bool? result;
            try { result = login.ShowDialog(); }
            finally { _loginWindow = null; }

            if (result == true && login.StorageProvider != null && login.AuthenticatedCrypto != null && login.Metadata != null)
            {
                var mainWin = new MainWindow(login.StorageProvider, login.AuthenticatedCrypto, login.Metadata,
                    enableDesktopIntegration: true, sessionLease: login.TakeSessionLease());
                if (!await mainWin.EnforceMasterKeyChangePolicyAsync())
                {
                    await mainWin.DiscardSessionAfterRequiredKeyChangeAsync();
                    mainWin.CloseAfterRequiredKeyChangeFailure();
                    if (_startupTray == null && !Windows.OfType<MainWindow>().Any()) Shutdown();
                    return;
                }
                _startupTray?.Dispose(); _startupTray = null;
                if (MainWindow is not MainWindow current || !current.IsLoaded) MainWindow = mainWin;
                ShutdownMode = ShutdownMode.OnLastWindowClose;
                mainWin.Show();
            }
            else
            {
                if (_startupTray == null && !Windows.OfType<MainWindow>().Any()) Shutdown();
            }
            }
            finally { _openingVault = false; }
        }

        internal void OpenAdditionalVaultWindow(MainWindow owner) => OpenVaultWindow(owner);

        internal async Task LockAllVaultWindowsAsync()
        {
            await SQLitePass.UI.MainWindow.LockVaultSessionsAsync(Windows.OfType<MainWindow>());
        }

        private void RequestWindowActivation()
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                var login = Windows.OfType<LoginWindow>().FirstOrDefault(window => window.IsVisible);
                if (login != null)
                {
                    RestoreAndActivate(login);
                    return;
                }

                MainWindow? main = Windows.OfType<MainWindow>().FirstOrDefault(window => window.IsVisible)
                    ?? Windows.OfType<MainWindow>().FirstOrDefault();
                if (main != null)
                {
                    main.ShowAndRestoreWindow();
                    return;
                }

                if (!_openingVault) OpenVaultWindow();
            }));
        }

        private void RequestApplicationShutdown()
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                MainWindow[] windows = Windows.OfType<MainWindow>().ToArray();
                if (windows.Length == 0) Shutdown();
                else windows[0].ExitForUpdateOrUninstall();
            }));
        }

        private static void RestoreAndActivate(Window window)
        {
            if (!window.IsVisible) window.Show();
            if (window.WindowState == WindowState.Minimized)
                window.WindowState = WindowState.Normal;
            window.ShowInTaskbar = true;
            window.Activate();
            window.Focus();
        }

        protected override void OnExit(ExitEventArgs e)
        {
            SQLitePass.UI.Services.WindowPresentationService.Flush();
            _startupTray?.Dispose();
            SQLitePass.UI.Services.ClipboardCoordinator.Shared.Dispose();
            base.OnExit(e);
        }
    }
}
