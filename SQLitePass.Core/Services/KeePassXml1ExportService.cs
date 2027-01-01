using System.Globalization;
using System.Text;
using System.Xml;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

/// <summary>Exports a bounded, plaintext KeePass 1.x XML exchange file.</summary>
public static class KeePassXml1ExportService
{
    private const long MaximumOutputBytes = 32L * 1024 * 1024;
    private const int MaximumEntries = 100_000;
    private const int MaximumGroups = 10_000;
    private const int MaximumDepth = 32;
    private const int MaximumTextLength = 1_048_576;

    public static Task ExportAsync(string destinationPath, VaultSnapshot snapshot,
        CancellationToken cancellationToken = default, IProgress<int>? progress = null) =>
        Task.Run(() => Export(destinationPath, snapshot, cancellationToken, progress), cancellationToken);

    private static void Export(string destinationPath, VaultSnapshot snapshot, CancellationToken token, IProgress<int>? progress)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        token.ThrowIfCancellationRequested();
        string destination = Path.GetFullPath(destinationPath);
        FileExportSafety.RejectDatabaseDestination(destination);

        Guid rootId = snapshot.Metadata.RootGroupId ?? throw new InvalidDataException("Il vault non contiene l’identificatore della radice.");
        Dictionary<Guid, PwGroup> groups = snapshot.Groups.ToDictionary(group => group.Id);
        if (!groups.TryGetValue(rootId, out PwGroup? root) || !root.IsRoot || root.ParentId.HasValue)
            throw new InvalidDataException("La gerarchia del vault non contiene una radice valida.");
        if (snapshot.Entries.Count > MaximumEntries || groups.Count is < 1 or > MaximumGroups + 1)
            throw new InvalidDataException("Il file XML KeePass 1.x supporta al massimo 100.000 voci e 10.000 gruppi più la radice.");

        Dictionary<Guid, PwGroup[]> children = snapshot.Groups.Where(group => group.ParentId.HasValue)
            .GroupBy(group => group.ParentId!.Value)
            .ToDictionary(group => group.Key, group => group.OrderBy(item => item.SortOrder)
                .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToArray());
        Guid? recycleBinId = snapshot.Metadata.RecycleBinGroupId ?? snapshot.Groups.FirstOrDefault(group => group.IsRecycleBin)?.Id;
        if (recycleBinId == rootId) throw new InvalidDataException("La radice del vault non può essere il cestino.");

        var reached = new HashSet<Guid>();
        var activeIds = new HashSet<Guid>();
        var groupPaths = new Dictionary<Guid, string[]>();

        void Visit(PwGroup group, int depth, bool excluded, string[] path)
        {
            token.ThrowIfCancellationRequested();
            if (depth > MaximumDepth) throw new InvalidDataException("La gerarchia XML KeePass 1.x supera i 32 livelli supportati.");
            if (!reached.Add(group.Id)) throw new InvalidDataException("La gerarchia del vault contiene gruppi duplicati o ciclici.");
            bool isExcluded = excluded || group.Id == recycleBinId || group.IsRecycleBin;
            if (!isExcluded)
            {
                ValidateGroupName(group.Name, allowEmpty: group.IsRoot);
                activeIds.Add(group.Id);
                groupPaths[group.Id] = path;
            }
            if (!children.TryGetValue(group.Id, out PwGroup[]? descendants)) return;
            foreach (PwGroup child in descendants)
            {
                if (!isExcluded) ValidateGroupName(child.Name, allowEmpty: false);
                Visit(child, depth + 1, isExcluded, group.IsRoot ? [child.Name] : [.. path, child.Name]);
            }
        }

        ValidateGroupName(root.Name, allowEmpty: true);
        Visit(root, 0, excluded: false, []);
        if (reached.Count != groups.Count)
            throw new InvalidDataException("Il vault contiene gruppi orfani o non raggiungibili dalla radice.");

        foreach (PwEntry entry in snapshot.Entries)
        {
            token.ThrowIfCancellationRequested();
            if (!groups.ContainsKey(entry.GroupId)) throw new InvalidDataException("Una voce del vault non appartiene a un gruppo valido.");
            if (activeIds.Contains(entry.GroupId)) ValidateEntry(entry);
        }

        string temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".SQLitePass-keepass-xml1-export-" + Guid.NewGuid().ToString("N") + ".tmp");
        int writtenEntries = 0;
        try
        {
            using (var file = new FileStream(temporary, FileExportSafety.PrivateFileOptions(FileOptions.WriteThrough)))
            using (var output = new BoundedOutputStream(file, MaximumOutputBytes, token))
            using (XmlWriter writer = XmlWriter.Create(output, new XmlWriterSettings
            {
                Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
                Indent = true,
                CheckCharacters = true,
                CloseOutput = false,
                NewLineHandling = NewLineHandling.Entitize
            }))
            {
                writer.WriteStartDocument(standalone: true);
                writer.WriteStartElement("pwlist");
                foreach (PwEntry entry in snapshot.Entries.Where(item => activeIds.Contains(item.GroupId))
                    .GroupBy(item => item.GroupId).SelectMany(KeePassEntryOrder.DirectEntries))
                {
                    token.ThrowIfCancellationRequested();
                    WriteEntry(writer, entry, groupPaths[entry.GroupId]);
                    writtenEntries++;
                    if (writtenEntries == 1 || writtenEntries % 100 == 0) progress?.Report(writtenEntries);
                }
                progress?.Report(writtenEntries);
                writer.WriteEndElement();
                writer.WriteEndDocument();
                writer.Flush();
                file.Flush(flushToDisk: true);
            }

            token.ThrowIfCancellationRequested();
            FileExportSafety.RejectDatabaseDestination(destination);
            if (File.Exists(destination)) File.Replace(temporary, destination, null);
            else File.Move(temporary, destination);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static void WriteEntry(XmlWriter writer, PwEntry entry, string[] groupPath)
    {
        ValidateEntry(entry);
        writer.WriteStartElement("pwentry");
        writer.WriteElementString("title", entry.Title);
        writer.WriteElementString("username", entry.UserName);
        writer.WriteElementString("password", entry.Password);
        writer.WriteElementString("url", entry.Url);
        writer.WriteElementString("notes", entry.Notes);
        string leaf = groupPath.Length == 0 ? "General" : groupPath[^1];
        writer.WriteStartElement("group");
        if (groupPath.Length > 1) writer.WriteAttributeString("tree", string.Join('/', groupPath[..^1]));
        writer.WriteString(leaf);
        writer.WriteEndElement();
        writer.WriteElementString("uuid", entry.Id.ToString("N"));
        writer.WriteElementString("image", (entry.IconIndex is >= 0 and <= 68 ? entry.IconIndex : 0).ToString(CultureInfo.InvariantCulture));
        writer.WriteElementString("creationtime", Date(entry.CreatedAt));
        writer.WriteElementString("lastmodtime", Date(entry.UpdatedAt));
        writer.WriteElementString("lastaccesstime", Date(entry.LastAccessAt));
        writer.WriteStartElement("expiretime");
        writer.WriteAttributeString("expires", XmlConvert.ToString(entry.ExpiryDate.HasValue));
        writer.WriteString(Date(entry.ExpiryDate ?? entry.UpdatedAt));
        writer.WriteEndElement();
        writer.WriteEndElement();
    }

    private static void ValidateEntry(PwEntry entry)
    {
        if (entry.Id == Guid.Empty) throw new InvalidDataException("Una voce del vault non contiene un UUID valido.");
        ValidateText("title", entry.Title); ValidateText("username", entry.UserName); ValidateText("password", entry.Password);
        ValidateText("url", entry.Url); ValidateText("notes", entry.Notes);
    }

    private static void ValidateGroupName(string name, bool allowEmpty)
    {
        if ((!allowEmpty && string.IsNullOrWhiteSpace(name)) || name.Length > 256 || name.Any(char.IsControl) || name.Contains('/') || name.Contains('\\'))
            throw new InvalidDataException("Il vault contiene un nome di cartella non valido per l’esportazione XML KeePass 1.x.");
    }

    private static void ValidateText(string field, string? value)
    {
        value ??= string.Empty;
        if (value.Length > MaximumTextLength || value.Any(character => !XmlConvert.IsXmlChar(character)))
            throw new InvalidDataException($"Il campo {field} non è valido per l’esportazione XML KeePass 1.x.");
    }

    private static string Date(DateTime value) => Utc(value).ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture);

    private static DateTime Utc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private sealed class BoundedOutputStream(Stream inner, long maximumBytes, CancellationToken token) : Stream
    {
        private long _written;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { token.ThrowIfCancellationRequested(); inner.Flush(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            token.ThrowIfCancellationRequested();
            if (buffer.Length > maximumBytes - _written) throw new InvalidDataException("Il file KeePass XML 1.x supera il limite di esportazione di 32 MiB.");
            inner.Write(buffer); _written += buffer.Length;
        }
    }
}
