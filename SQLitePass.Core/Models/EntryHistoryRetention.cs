using System.Buffers;
using System.Security.Cryptography;
using System.Text.Json;

namespace SQLitePass.Core.Models;

/// <summary>Applies KeePass-style per-entry history item and serialized-size limits.</summary>
internal static class EntryHistoryRetention
{
    public static HashSet<Guid> Prune(PwEntry entry, int maxItems, long maxSizeBytes)
    {
        ArgumentNullException.ThrowIfNull(entry);
        HashSet<Guid> retained = SelectRetainedHistoryIds(entry, maxItems, maxSizeBytes);
        foreach (PwEntryHistory history in entry.History.Where(history => !retained.Contains(history.Id)).ToArray())
        {
            history.ClearSensitiveValues();
            if (!entry.History.Remove(history))
                throw new InvalidDataException("Non è stato possibile rimuovere una revisione storica.");
        }
        return retained;
    }

    internal static int CountPruned(PwEntry entry, int maxItems, long maxSizeBytes)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return entry.History.Count - SelectRetainedHistoryIds(entry, maxItems, maxSizeBytes).Count;
    }

    private static HashSet<Guid> SelectRetainedHistoryIds(PwEntry entry, int maxItems, long maxSizeBytes)
    {
        VaultMetadata.ValidateHistoryRetention(maxItems, maxSizeBytes);
        var indexed = entry.History.Select((history, index) => new IndexedHistory(history, index)).ToArray();
        if (indexed.Select(item => item.History.Id).Distinct().Count() != indexed.Length)
            throw new InvalidDataException("La cronologia della voce contiene identificatori duplicati.");

        var retained = indexed.Select(item => item.History.Id).ToHashSet();
        var oldestFirst = indexed.OrderBy(item => item.History.SavedAt).ThenBy(item => item.Index).ToArray();
        int nextOldest = 0;
        while (maxItems >= 0 && retained.Count > maxItems)
            retained.Remove(oldestFirst[nextOldest++].History.Id);

        if (maxSizeBytes < 0) return retained;
        long totalSize = 0;
        var sizes = new Dictionary<Guid, long>();
        foreach (IndexedHistory item in indexed)
        {
            if (!retained.Contains(item.History.Id)) continue;
            long size = GetSerializedSizeBytes(item.History, maxSizeBytes);
            sizes.Add(item.History.Id, size);
            try { totalSize = checked(totalSize + size); }
            catch (OverflowException error) { throw new InvalidDataException("La cronologia supera l’intervallo di dimensione supportato.", error); }
        }

        while (totalSize > maxSizeBytes && nextOldest < oldestFirst.Length)
        {
            Guid oldestId = oldestFirst[nextOldest++].History.Id;
            if (!retained.Remove(oldestId)) continue;
            totalSize -= sizes[oldestId];
        }
        return retained;
    }

    internal static long GetSerializedSizeBytes(PwEntryHistory history, long maximumSizeBytes = long.MaxValue)
    {
        if (maximumSizeBytes >= 0 && maximumSizeBytes < long.MaxValue &&
            (history.SnapshotJson?.Length ?? 0) > maximumSizeBytes)
            return maximumSizeBytes + 1;

        using var buffer = new CountingBufferWriter();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            JsonSerializer.Serialize(writer, history, EntrySerialization.Options);
            writer.Flush();
        }
        return buffer.Length;
    }

    private sealed record IndexedHistory(PwEntryHistory History, int Index);

    private sealed class CountingBufferWriter : IBufferWriter<byte>, IDisposable
    {
        private byte[] _buffer = ArrayPool<byte>.Shared.Rent(16 * 1024);
        private bool _disposed;
        private long _length;
        private int _available;
        public long Length => _length;

        public void Advance(int count)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (count < 0 || count > _available) throw new ArgumentOutOfRangeException(nameof(count));
            _length = checked(_length + count);
            CryptographicOperations.ZeroMemory(_buffer.AsSpan(0, count));
            _available = 0;
        }

        public Memory<byte> GetMemory(int sizeHint = 0)
        {
            Prepare(sizeHint);
            return _buffer;
        }

        public Span<byte> GetSpan(int sizeHint = 0)
        {
            Prepare(sizeHint);
            return _buffer;
        }

        private void Prepare(int sizeHint)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (sizeHint < 0) throw new ArgumentOutOfRangeException(nameof(sizeHint));
            sizeHint = Math.Max(sizeHint, 1);
            if (sizeHint > _buffer.Length)
            {
                CryptographicOperations.ZeroMemory(_buffer);
                ArrayPool<byte>.Shared.Return(_buffer);
                _buffer = ArrayPool<byte>.Shared.Rent(sizeHint);
            }
            _available = _buffer.Length;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            CryptographicOperations.ZeroMemory(_buffer);
            ArrayPool<byte>.Shared.Return(_buffer);
            _buffer = [];
            _available = 0;
        }
    }
}
