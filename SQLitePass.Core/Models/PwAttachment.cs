using System;

namespace SQLitePass.Core.Models
{
    public class PwAttachment
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid EntryId { get; set; }
        public string FileName { get; set; } = string.Empty;
        public long FileSize { get; set; }
        public byte[] Data { get; set; } = Array.Empty<byte>(); // Decrypted in memory
    /// <summary>KeePass KDBX binary-pool protection flag; the native SQLite vault is encrypted independently.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool IsProtected { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
