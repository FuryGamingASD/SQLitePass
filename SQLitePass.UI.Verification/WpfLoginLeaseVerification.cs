using System.Reflection;
using System.IO;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Services;
using SQLitePass.UI.Dialogs;

namespace SQLitePass.UI.Verification;

internal static class WpfLoginLeaseVerification
{
    internal static async Task<object> VerifyAsync(string temporary)
    {
        string path = Path.Combine(temporary, "wpf-login-lease.kpd");
        const string password = "synthetic-wpf-login-lease-verification-only";
        using (var master = new MasterKey(password))
        await using (await VaultSession.CreateAsync(path, master,
                         new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin",
                         kdfParameters: new KdfParameters(1, 8192, 1)))
        {
        }

        var login = new LoginWindow();
        if (login.FindName("CmbRecentVaults") is not ComboBox recentVaults ||
            login.FindName("TxtMasterPassword") is not PasswordBox passwordBox)
            throw new InvalidDataException("The WPF login dialog is missing its vault path or master-password control.");

        recentVaults.Text = path;
        passwordBox.Password = password;
        Button unlock = Descendants(login).OfType<Button>().Single(button => button.IsDefault);
        bool clickSent = false;
        bool loginRemainedOpenAfterUnlock = false;
        bool closeWasCancelledWhileBusy = false;
        bool timedOut = false;
        var clickTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        var probeTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(100)
        };
        DateTime deadline = DateTime.UtcNow.AddSeconds(15);
        CancelEventHandler closingHandler = (_, cancel) =>
        {
            if (cancel.Cancel)
                closeWasCancelledWhileBusy = true;
        };
        login.Closing += closingHandler;
        clickTimer.Tick += (_, _) =>
        {
            clickTimer.Stop();
            clickSent = true;
            unlock.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        };
        probeTimer.Tick += (_, _) =>
        {
            if (!clickSent) return;
            if (!login.IsVisible)
            {
                probeTimer.Stop();
                return;
            }
            if (unlock.IsEnabled)
            {
                loginRemainedOpenAfterUnlock = true;
                probeTimer.Stop();
                login.Close();
                return;
            }
            if (DateTime.UtcNow < deadline) return;

            timedOut = true;
            probeTimer.Stop();
            typeof(LoginWindow).GetField("_busy", BindingFlags.Instance | BindingFlags.NonPublic)?.SetValue(login, false);
            login.Close();
        };

        clickTimer.Start();
        probeTimer.Start();
        bool? dialogResult;
        try
        {
            dialogResult = login.ShowDialog();
        }
        finally
        {
            clickTimer.Stop();
            probeTimer.Stop();
            login.Closing -= closingHandler;
        }

        bool authenticated = login.StorageProvider is not null && login.AuthenticatedCrypto is not null;
        VaultFileSessionLease? sessionLease = login.TakeSessionLease();
        try
        {
            if (dialogResult != true || !authenticated || sessionLease is null ||
                loginRemainedOpenAfterUnlock || closeWasCancelledWhileBusy || timedOut)
                throw new InvalidDataException($"The WPF login did not close cleanly after successful synthetic authentication. result={dialogResult}; authenticated={authenticated}; leaseTransferred={sessionLease is not null}; remainedOpen={loginRemainedOpenAfterUnlock}; closeCancelled={closeWasCancelledWhileBusy}; timedOut={timedOut}.");

            bool duplicateLeaseRejected = false;
            try { using var duplicate = VaultFileSessionLease.Acquire(path); }
            catch (VaultAlreadyOpenException) { duplicateLeaseRejected = true; }
            if (!duplicateLeaseRejected)
                throw new InvalidDataException("A second WPF vault session was not rejected while the authenticated session owned its lease.");

            return new
            {
                SyntheticOnly = true,
                AuthenticationSucceeded = true,
                LoginDialogClosed = true,
                SessionLeaseTransferred = true,
                DuplicateSessionRejected = true
            };
        }
        finally
        {
            if (login.StorageProvider is not null) await login.StorageProvider.CloseAsync();
            login.AuthenticatedCrypto?.Dispose();
            sessionLease?.Dispose();
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        yield return parent;
        foreach (object child in LogicalTreeHelper.GetChildren(parent))
            if (child is DependencyObject dependency)
                foreach (DependencyObject descendant in Descendants(dependency))
                    yield return descendant;
    }
}
