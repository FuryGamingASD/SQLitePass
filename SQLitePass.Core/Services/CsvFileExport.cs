using System.Text;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public static partial class ImportExportService
{
    // Own a stable snapshot of the supplied entries until this task completes.
    // Stream KeePass-escaped CSV rows off the UI thread and replace only after flush and cancellation checks.
    public static Task ExportToKeePassCsvFileAsync(string path, IEnumerable<PwEntry> entries,
        IDictionary<Guid, string> groupNames, CancellationToken cancellationToken = default,
        IProgress<int>? progress = null, KeePassCsvExportOptions? options = null) =>
        Task.Run(() => WriteCsvFile(path, entries, groupNames, options, cancellationToken, progress), cancellationToken);

    // Called only on a worker, including when the records are streamed from a SQLite read transaction.
    internal static void WriteCsvFile(string path, IEnumerable<PwEntry> entries, IDictionary<Guid, string> groupNames,
        KeePassCsvExportOptions? options, CancellationToken cancellationToken, IProgress<int>? progress)
        {
            options ??= new KeePassCsvExportOptions();
            cancellationToken.ThrowIfCancellationRequested();
            string destination = Path.GetFullPath(path);
            // Checking content also catches an existing vault reached through a drive/path alias.
            FileExportSafety.RejectDatabaseDestination(destination);
            string temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".SQLitePass-export-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                using (var stream = new FileStream(temporary, FileExportSafety.PrivateFileOptions()))
                {
                    using (var writer = new StreamWriter(stream, new UTF8Encoding(false), 65536, leaveOpen: true))
                    {
                        string[] headers = [.. (options.IncludeGroupPath ? new[] { "Group" } : []), "Account", "Login Name", "Password",
                            .. (options.IncludeUrl ? new[] { "Web Site" } : []), .. (options.IncludeNotes ? new[] { "Comments" } : []),
                            .. (options.IncludeCustomFields ? new[] { KeePassCsvCustomFieldCodec.ColumnName } : [])];
                        writer.WriteLine(string.Join(',', headers.Select(EscapeKeePassCsvQuoted)));
                        int count = 0;
                        foreach (var entry in entries)
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            var values = new List<string>(headers.Length);
                            if (options.IncludeGroupPath) values.Add(groupNames.TryGetValue(entry.GroupId, out var name) ? name : "General");
                            values.Add(entry.Title); values.Add(entry.UserName); values.Add(entry.Password);
                            if (options.IncludeUrl) values.Add(entry.Url);
                            if (options.IncludeNotes) values.Add(entry.Notes);
                            if (options.IncludeCustomFields) values.Add(KeePassCsvCustomFieldCodec.Encode(entry));
                            string row = string.Join(',', values.Select(EscapeKeePassCsvQuoted));
                            writer.WriteLine(row);
                            count++; if (count == 1 || count % 100 == 0) progress?.Report(count);
                        }
                        progress?.Report(count);
                        cancellationToken.ThrowIfCancellationRequested();
                        writer.Flush();
                    }
                    stream.Flush(flushToDisk: true);
                }
                cancellationToken.ThrowIfCancellationRequested();
                FileExportSafety.RejectDatabaseDestination(destination);
                if (File.Exists(destination)) File.Replace(temporary, destination, null);
                else File.Move(temporary, destination);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
        }

}
