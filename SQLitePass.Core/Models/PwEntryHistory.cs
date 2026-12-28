using System;
using System.Text.Json.Serialization;

namespace SQLitePass.Core.Models
{
    public class PwEntryHistory
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public Guid EntryId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string UserName { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public string SnapshotJson { get; set; } = string.Empty;
        // Populated only by the read-only custom-icon maintenance projection.
        [JsonIgnore]
        internal Guid ProjectedCustomIconUuid { get; set; }
        // Preserve the original footprint even when an imported revision omitted standard keys.
        [JsonInclude, JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        internal long? KeePassSourceSize { get; set; }
        public DateTime SavedAt { get; set; } = DateTime.UtcNow;

        public void ClearSensitiveValues()
        {
            KeePassSourceSize = null;
            ProjectedCustomIconUuid = Guid.Empty;
            Title = UserName = Password = Url = Notes = SnapshotJson = string.Empty;
        }
    }
}
