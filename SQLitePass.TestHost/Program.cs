using Microsoft.Data.Sqlite;
using System.Linq.Expressions;
using System.Reflection;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Database;

if (args.Length == 1 && args[0] == "--benchmark") return await SQLitePass.TestHost.VaultBenchmark.RunAsync();
if (args.Length == 1 && args[0] == "--benchmark-many") return await SQLitePass.TestHost.VaultBenchmark.RunAsync(manyEntries: true);

if (args.Length == 2 && args[0] == "--logger-probe")
{
    string directory = Path.GetFullPath(args[1]);
    string temporary = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
    if (Path.GetDirectoryName(directory) != temporary || !Path.GetFileName(directory).StartsWith("SQLitePass-logger-", StringComparison.Ordinal) ||
        !Directory.Exists(directory) || File.Exists(Path.Combine(directory, "sqlitepass.log"))) return 3;
    AppContext.SetData("SQLitePass.LogDirectory", directory);
    SQLitePass.TestHost.LoggerProbe.WriteSyntheticMessages();
    return 0;
}

if (args.Length == 1 && args[0] == "--sqlite-version")
{
    using var probe = new SqliteConnection("Data Source=:memory:"); probe.Open();
    using var command = probe.CreateCommand(); command.CommandText = "SELECT sqlite_version()";
    Console.WriteLine(command.ExecuteScalar()); return 0;
}

if (args.Length == 4 && args[0] == "--commit-boundary-pause")
{
    string boundary = args[1];
    string commitPath = Path.GetFullPath(args[2]);
    string signal = Path.GetFullPath(args[3]);
    if (boundary is not ("before-commit" or "after-commit") || !TestHostPath.IsTestVault(commitPath) ||
        !TestHostPath.IsSiblingSignal(commitPath, signal)) return 3;

    using var walAnchor = TestHostPath.OpenWalAnchor(commitPath);
    using var preCommitReader = boundary == "after-commit" ? walAnchor.BeginTransaction(deferred: true) : null;
    if (preCommitReader is not null)
    {
        using var establishReadSnapshot = walAnchor.CreateCommand();
        establishReadSnapshot.Transaction = preCommitReader;
        establishReadSnapshot.CommandText = "SELECT COUNT(*) FROM sp_entries";
        _ = establishReadSnapshot.ExecuteScalar();
    }
    var storage = new SqliteStorageProvider(commitPath, enableBackup: false);
    var metadata = (await storage.LoadVaultMetadataAsync()) ?? throw new InvalidDataException("Synthetic vault metadata is missing.");
    using var master = new MasterKey("test-only-password");
    using var crypto = CryptoEngine.FromMasterKey(master, Convert.FromBase64String(metadata.SaltBase64),
        metadata.KdfIterations, metadata.KdfMemoryKb, metadata.KdfParallelism);
    await storage.AuthenticateAsync(crypto);

    if (boundary == "before-commit")
    {
        Type stageType = typeof(SqliteStorageProvider).Assembly.GetType("SQLitePass.Core.Database.VaultIoStage", throwOnError: true)!;
        Type callbackType = typeof(Action<>).MakeGenericType(stageType);
        MethodInfo callbackMethod = typeof(CommitBoundaryPause).GetMethod(nameof(CommitBoundaryPause.OnStage))!;
        var stage = Expression.Parameter(stageType, "stage");
        Delegate callback = Expression.Lambda(callbackType,
            Expression.Call(callbackMethod, Expression.Convert(stage, typeof(object)), Expression.Constant(signal)), stage).Compile();
        typeof(SqliteStorageProvider).GetProperty("SimulateIoFailure", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(storage, callback);
    }

    Guid rootId = metadata.RootGroupId ?? throw new InvalidDataException("Synthetic vault root is missing.");
    var entry = new SQLitePass.Core.Models.PwEntry
    {
        GroupId = rootId,
        Title = "Synthetic process-boundary commit",
        Password = "synthetic-process-boundary-value"
    };
    if (boundary == "after-commit")
    {
        await storage.SaveEntryAsync(entry, crypto);
        File.WriteAllText(signal, "after-commit");
    }
    else
    {
        await storage.SaveEntryAsync(entry, crypto);
    }
    Thread.Sleep(Timeout.Infinite);
    return 0;
}

if (args.Length == 3 && args[0] == "--checkpoint-pause")
{
    string checkpointPath = Path.GetFullPath(args[1]);
    string signal = Path.GetFullPath(args[2]);
    if (!TestHostPath.IsTestVault(checkpointPath) || !TestHostPath.IsSiblingSignal(checkpointPath, signal)) return 3;

    using var checkpointConnection = new SqliteConnection(new SqliteConnectionStringBuilder
        { DataSource = checkpointPath, Mode = SqliteOpenMode.ReadWrite, Pooling = false, DefaultTimeout = 30 }.ToString());
    checkpointConnection.Open();
    using (var timeout = checkpointConnection.CreateCommand())
    {
        timeout.CommandText = "PRAGMA busy_timeout=30000";
        timeout.ExecuteNonQuery();
    }

    using var checkpointStarted = new ManualResetEventSlim();
    Task<long[]> checkpoint = Task.Factory.StartNew(() =>
    {
        using var command = checkpointConnection.CreateCommand();
        command.CommandText = "PRAGMA wal_checkpoint(RESTART)";
        checkpointStarted.Set();
        using var reader = command.ExecuteReader();
        var values = new long[3];
        if (reader.Read()) for (int index = 0; index < values.Length; index++) values[index] = reader.GetInt64(index);
        return values;
    }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);

    if (!checkpointStarted.Wait(TimeSpan.FromSeconds(5))) return 4;
    if (checkpoint.Wait(TimeSpan.FromMilliseconds(250)))
    {
        File.WriteAllText(signal, "checkpoint-completed");
        _ = checkpoint.GetAwaiter().GetResult();
        return 5;
    }

    File.WriteAllText(signal, "checkpoint-in-flight");
    _ = checkpoint.GetAwaiter().GetResult();
    return 0;
}

if (args.Length == 4 && args[0] == "--recover-copy-pause")
{
    string backup = Path.GetFullPath(args[1]);
    string destination = Path.GetFullPath(args[2]);
    string signal = Path.GetFullPath(args[3]);
    string temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
    string? signalParent = Path.GetDirectoryName(signal);
    if (!backup.StartsWith(temp, StringComparison.OrdinalIgnoreCase) ||
        !destination.StartsWith(temp, StringComparison.OrdinalIgnoreCase) || signalParent == null ||
        !signalParent.StartsWith(temp, StringComparison.OrdinalIgnoreCase) ||
        !Path.GetFileName(signalParent).StartsWith("SQLitePass-tests-", StringComparison.Ordinal)) return 3;

    Type storageType = typeof(SqliteStorageProvider);
    Type stageType = storageType.Assembly.GetType("SQLitePass.Core.Database.VaultIoStage", throwOnError: true)!;
    Type callbackType = typeof(Action<>).MakeGenericType(stageType);
    MethodInfo callbackMethod = typeof(RecoveryCopyPause).GetMethod(nameof(RecoveryCopyPause.OnStage))!;
    var stage = Expression.Parameter(stageType, "stage");
    Delegate callback = Expression.Lambda(callbackType,
        Expression.Call(callbackMethod, Expression.Convert(stage, typeof(object)), Expression.Constant(signal)), stage).Compile();
    MethodInfo recovery = storageType.GetMethods(BindingFlags.Static | BindingFlags.NonPublic)
        .Single(method => method.Name == "RecoverBackupCopyAsync" && method.GetParameters().Length == 5);
    using var master = new MasterKey("test-only-password");
    var operation = (Task)recovery.Invoke(null, [backup, destination, master, CancellationToken.None, callback])!;
    await operation;
    return 0;
}

if (args.Length != 1) return 2;
string path = Path.GetFullPath(args[0]);
string? parent = Path.GetDirectoryName(path);
if (parent == null || !parent.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) ||
    !Path.GetFileName(parent).StartsWith("SQLitePass-tests-", StringComparison.Ordinal) || Path.GetFileName(path) != "vault.kpd") return 3;

// Only synthetic fixtures. No UI, SendInput, network, or credential material.
var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
connection.Open();
using (var command = connection.CreateCommand())
{
    command.CommandText = "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0; PRAGMA wal_checkpoint(TRUNCATE); UPDATE sp_entries SET payload=zeroblob(length(payload));";
    command.ExecuteNonQuery();
}
GC.KeepAlive(connection);
// An OS process exit without sqlite3_close leaves a real WAL for the recovery test.
Environment.Exit(0);
return 0;

namespace SQLitePass.TestHost { public static class Marker { } }

internal static class TestHostPath
{
    public static bool IsTestVault(string path)
    {
        string? parent = Path.GetDirectoryName(path);
        return parent != null && parent.StartsWith(Path.GetFullPath(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase) &&
            Path.GetFileName(parent).StartsWith("SQLitePass-tests-", StringComparison.Ordinal) &&
            Path.GetFileName(path) == "vault.kpd";
    }

    public static bool IsSiblingSignal(string path, string signal) =>
        string.Equals(Path.GetDirectoryName(path), Path.GetDirectoryName(signal),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) &&
        Path.GetFileName(signal).EndsWith(".signal", StringComparison.Ordinal);

    public static SqliteConnection OpenWalAnchor(string path)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
            { DataSource = path, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA wal_autocheckpoint=0";
        command.ExecuteNonQuery();
        return connection;
    }
}

internal static class RecoveryCopyPause
{
    public static void OnStage(object stage, string signalPath)
    {
        if (!string.Equals(stage.ToString(), "BeforeRecoveryCopyPublication", StringComparison.Ordinal)) return;
        File.WriteAllText(signalPath, "validated");
        Thread.Sleep(Timeout.Infinite);
    }
}

internal static class CommitBoundaryPause
{
    public static void OnStage(object stage, string signalPath)
    {
        if (!string.Equals(stage.ToString(), "BeforeCommit", StringComparison.Ordinal)) return;
        File.WriteAllText(signalPath, "before-commit");
        Thread.Sleep(Timeout.Infinite);
    }
}
