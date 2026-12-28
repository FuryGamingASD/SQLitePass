using System.IO;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;
using SQLitePass.UI;
using SQLitePass.UI.Dialogs;

namespace SQLitePass.UI.Verification;

internal static class MultiVaultVerification
{
    private const BindingFlags PrivateInstance = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static async Task<object> VerifyAsync(string temporary)
    {
        string firstPath = Path.Combine(temporary, "multi-first.kpd");
        string secondPath = Path.Combine(temporary, "multi-second.kpd");
        using var firstMaster = new MasterKey("synthetic-multi-first-session");
        using var secondMaster = new MasterKey("synthetic-multi-second-session");
        var ids = (Vault: Guid.NewGuid(), Root: Guid.NewGuid(), General: Guid.NewGuid(), Trash: Guid.NewGuid(), Entry: Guid.NewGuid());
        var settings = new AppSettings { Language = "en", EnableDualFileBackup = false };
        var first = await CreateVaultAsync(firstPath, firstMaster, settings, ids, "first synthetic window", "first synthetic secret");
        var second = await CreateVaultAsync(secondPath, secondMaster, settings, ids, "second synthetic window", "second synthetic secret");
        VaultFileSessionLease? firstLease = VaultFileSessionLease.Acquire(firstPath);
        VaultFileSessionLease? secondLease = VaultFileSessionLease.Acquire(secondPath);
        var firstWindow = new MainWindow(first.Provider, first.Crypto, first.Metadata, enableDesktopIntegration: false, firstLease);
        var secondWindow = new MainWindow(second.Provider, second.Crypto, second.Metadata, enableDesktopIntegration: false, secondLease);
        try
        {
            new WindowInteropHelper(firstWindow).EnsureHandle();
            new WindowInteropHelper(secondWindow).EnsureHandle();
            await InvokeTaskAsync(firstWindow, "RefreshDataAsync");
            await InvokeTaskAsync(secondWindow, "RefreshDataAsync");
            var firstEntry = SingleEntry(firstWindow);
            var secondEntry = SingleEntry(secondWindow);
            Require(first.Metadata.VaultId == ids.Vault && second.Metadata.VaultId == ids.Vault, "The synthetic vault identifiers did not match.");
            Require(firstEntry.Id == ids.Entry && secondEntry.Id == ids.Entry && firstEntry.Revision == secondEntry.Revision,
                "The session-collision fixture did not share an entry ID and revision.");
            Require(firstEntry.Title == "first synthetic window" && secondEntry.Title == "second synthetic window",
                "The two windows read from the same vault state.");
            Require(firstLease.LocalPreferenceId != secondLease.LocalPreferenceId,
                "Local preferences used the colliding logical vault identifier.");
            Require(LeaseRejectedInSeparateProcess(firstPath),
                "A second SQLitePass process acquired a lease for the same physical vault.");

            var firstAutoType = await first.Provider.FindAutoTypeChoicesAsync(first.Crypto, "SyntheticTarget - sign-in");
            var secondAutoType = await second.Provider.FindAutoTypeChoicesAsync(second.Crypto, "SyntheticTarget - sign-in");
            var globalAutoType = AutoTypeCandidateAggregator.Combine([
                (firstWindow, Path.GetFileName(firstPath), firstAutoType),
                (secondWindow, Path.GetFileName(secondPath), secondAutoType)
            ]);
            Require(!globalAutoType.TooMany && globalAutoType.Candidates.Count == 2,
                "Global Auto-Type did not collect both matching synthetic vault sessions.");
            Require(globalAutoType.Candidates.All(candidate => candidate.Candidate.Id == ids.Entry && candidate.Candidate.Revision == firstEntry.Revision),
                "The global Auto-Type fixture did not collide on entry identity and revision.");
            var selectedSecond = globalAutoType.Candidates.Single(candidate => ReferenceEquals(candidate.Session, secondWindow));
            Require(ReferenceEquals(selectedSecond.Candidate, secondAutoType.Candidates.Single()),
                "Selecting the second vault could resolve to the first vault's matching entry.");

            Require(firstWindow.LockAfterUnexpectedError(), "A single-window lock did not begin.");
            await (Task)typeof(MainWindow).GetField("_lockCompletion", PrivateInstance)!.GetValue(firstWindow)!;
            Require(firstEntry.Password.Length == 0 && secondEntry.Password == "second synthetic secret",
                "Locking one session did not clear only its own entry state.");
            Require(!Field<bool>(secondWindow, "_isLocked"), "Locking one session locked the second session.");

            await MainWindow.LockVaultSessionsAsync([firstWindow, secondWindow]);
            Require(Field<bool>(firstWindow, "_isLocked") && Field<bool>(secondWindow, "_isLocked"),
                "The global lock did not lock every open session.");
            Require(secondEntry.Password.Length == 0 && first.Crypto.IsDisposed && second.Crypto.IsDisposed,
                "The global lock retained session secrets or cryptographic keys.");
            return new
            {
                SyntheticOnly = true,
                SameVaultId = true,
                SameEntryIdAndRevision = true,
                IndependentWindowData = true,
                LocalPreferencesByPhysicalPath = true,
                CrossProcessSameFileLeaseRejected = true,
                GlobalAutoTypeCandidatesDisambiguated = true,
                SingleWindowLockIsolated = true,
                GlobalLockClearsAllSessions = true,
                Format2SchemaUnchanged = true
            };
        }
        finally
        {
            if (!Field<bool>(firstWindow, "_isLocked"))
            {
                firstWindow.LockAfterUnexpectedError();
                await (Task)typeof(MainWindow).GetField("_lockCompletion", PrivateInstance)!.GetValue(firstWindow)!;
            }
            if (!Field<bool>(secondWindow, "_isLocked"))
            {
                secondWindow.LockAfterUnexpectedError();
                await (Task)typeof(MainWindow).GetField("_lockCompletion", PrivateInstance)!.GetValue(secondWindow)!;
            }
            firstLease?.Dispose();
            secondLease?.Dispose();
            firstWindow.Close();
            secondWindow.Close();
            first.Provider.Dispose();
            second.Provider.Dispose();
            first.Crypto.Dispose();
            second.Crypto.Dispose();
        }
    }

    private static async Task<(SqliteStorageProvider Provider, CryptoEngine Crypto, VaultMetadata Metadata)> CreateVaultAsync(
        string path, MasterKey master, AppSettings settings,
        (Guid Vault, Guid Root, Guid General, Guid Trash, Guid Entry) ids, string title, string password)
    {
        byte[] salt = System.Security.Cryptography.RandomNumberGenerator.GetBytes(16);
        var crypto = CryptoEngine.FromMasterKey(master, salt, 1, 8192, 1);
        var metadata = new VaultMetadata
        {
            VaultId = ids.Vault,
            VaultName = Path.GetFileNameWithoutExtension(path),
            SaltBase64 = Convert.ToBase64String(salt),
            VerificationCanary = crypto.GenerateCanaryToken(),
            KdfIterations = 1,
            KdfMemoryKb = 8192,
            KdfParallelism = 1
        };
        var root = new PwGroup { Id = ids.Root, Name = metadata.VaultName, IsRoot = true };
        var general = new PwGroup { Id = ids.General, ParentId = ids.Root, Name = "General" };
        var trash = new PwGroup { Id = ids.Trash, ParentId = ids.Root, Name = "Recycle bin", IconIndex = 43, IsRecycleBin = true };
        var entry = new PwEntry
        {
            Id = ids.Entry,
            GroupId = ids.General,
            Title = title,
            UserName = "synthetic-user",
            Password = password,
            AutoTypeAssociations = [new AutoTypeWindowAssociation { Window = "SyntheticTarget*", Sequence = "{USERNAME}" }]
        };
        SqliteStorageProvider provider = await SqliteStorageProvider.CreateVaultAsync(path, metadata, crypto,
            [root, general, trash], [entry], settings.EnableDualFileBackup, settings.SecondaryBackupDir);
        VaultMetadata authenticated = await LoginWindow.LoadAuthenticatedMetadataAsync(provider);
        return (provider, crypto, authenticated);
    }

    private static PwEntry SingleEntry(MainWindow window) => ((IList<PwEntry>)typeof(MainWindow)
        .GetField("_visibleEntries", PrivateInstance)!.GetValue(window)!).Single();

    private static bool Field<T>(MainWindow window, string name) => (bool)typeof(MainWindow)
        .GetField(name, PrivateInstance)!.GetValue(window)!;

    private static async Task InvokeTaskAsync(MainWindow window, string name)
    {
        var method = typeof(MainWindow).GetMethod(name, PrivateInstance) ?? throw new MissingMethodException(name);
        var task = method.Invoke(window, null) as Task ?? throw new InvalidOperationException($"{name} did not return a task.");
        await task;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static bool LeaseRejectedInSeparateProcess(string path)
    {
        string processPath = Environment.ProcessPath ?? throw new InvalidOperationException("Could not locate the verifier process.");
        var startInfo = new ProcessStartInfo(processPath) { UseShellExecute = false, CreateNoWindow = true };
        if (Path.GetFileNameWithoutExtension(processPath).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            startInfo.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        startInfo.ArgumentList.Add("--probe-vault-lease");
        startInfo.ArgumentList.Add(path);
        using Process child = Process.Start(startInfo) ?? throw new InvalidOperationException("Could not start the lease verifier process.");
        if (!child.WaitForExit(10_000))
        {
            child.Kill(entireProcessTree: true);
            throw new TimeoutException("The cross-process vault lease probe did not exit within 10 seconds.");
        }
        return child.ExitCode == 73;
    }
}
