using System.Buffers;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace SQLitePass.Core.Models;

public static class EntrySerialization
{
    internal static readonly JsonSerializerOptions Options = new()
    {
        PreferredObjectCreationHandling = JsonObjectCreationHandling.Populate,
        MaxDepth = 32
    };
    internal static readonly JsonSerializerOptions OverviewOptions = WithProperties(IsOverviewProperty);
    internal static readonly JsonSerializerOptions CustomIconReferenceOptions = CreateCustomIconReferenceOptions();
    internal static readonly JsonSerializerOptions EditorOptions = WithProperties(
        name => name is not (nameof(PwEntry.Attachments) or nameof(PwEntry.History)));
    internal static readonly JsonSerializerOptions AttachmentOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.Attachments));
    internal static readonly JsonSerializerOptions HistoryOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.History));
    internal static readonly JsonSerializerOptions GridOptions = GridProjection(sortByPassword: false);
    internal static readonly JsonSerializerOptions PasswordSortedGridOptions = GridProjection(sortByPassword: true);
    internal static readonly JsonSerializerOptions SearchGridOptions = GridProjection(sortByPassword: true, includeCustomFields: true);
    internal static readonly JsonSerializerOptions CustomSearchGridOptions = GridProjection(sortByPassword: false, includeCustomFields: true);
    internal static readonly JsonSerializerOptions SearchOverviewOptions = WithProperties(
        name => name is not (nameof(PwEntry.Attachments) or nameof(PwEntry.History)));
    internal static readonly JsonSerializerOptions UserNameOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.UserName));
    internal static readonly JsonSerializerOptions PasswordOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.Password));
    internal static readonly JsonSerializerOptions EntryOrderOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.KeePassSortOrder));
    internal static readonly JsonSerializerOptions CustomFieldNameOptions = CustomFieldProjection(includeSelectedValue: false);
    internal static readonly JsonSerializerOptions BrowserBindingOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.Url));
    internal static readonly JsonSerializerOptions BrowserCandidateOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.Title),
        nameof(PwEntry.UserName), nameof(PwEntry.Url));
    internal static readonly JsonSerializerOptions BrowserCredentialOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.UserName),
        nameof(PwEntry.Password), nameof(PwEntry.Url));
    internal static readonly JsonSerializerOptions ExtensionCountOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision));
    internal static readonly JsonSerializerOptions ExtensionCountGroupOptions = GroupProjection(
        nameof(PwGroup.Id), nameof(PwGroup.ParentId), nameof(PwGroup.Revision), nameof(PwGroup.IsEntryTemplatesGroup));
    internal static readonly JsonSerializerOptions RecycleBinAncestryOptions = GroupProjection(
        nameof(PwGroup.Id), nameof(PwGroup.ParentId), nameof(PwGroup.Revision), nameof(PwGroup.IsEntryTemplatesGroup));
    internal static readonly JsonSerializerOptions BrowserGroupOptions = GroupProjection(
        nameof(PwGroup.Id), nameof(PwGroup.ParentId), nameof(PwGroup.Revision), nameof(PwGroup.Name),
        nameof(PwGroup.IsEntryTemplatesGroup));
    internal static readonly JsonSerializerOptions UrlOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.Title),
        nameof(PwEntry.UserName), nameof(PwEntry.Url), nameof(PwEntry.OverrideUrl));
    internal static readonly JsonSerializerOptions UrlSensitiveOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.Title),
        nameof(PwEntry.UserName), nameof(PwEntry.Url), nameof(PwEntry.OverrideUrl), nameof(PwEntry.Password),
        nameof(PwEntry.Notes), nameof(PwEntry.CustomFields));
    internal static readonly JsonSerializerOptions TemplateChoiceOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.Title), nameof(PwEntry.UserName));
    internal static readonly JsonSerializerOptions AutoTypeMatchOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision),
        nameof(PwEntry.Title), nameof(PwEntry.UserName), nameof(PwEntry.Url), nameof(PwEntry.AutoTypeEnabled),
        nameof(PwEntry.AutoTypeAssociations));
    internal static readonly JsonSerializerOptions AutoTypeChoiceOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.Title), nameof(PwEntry.UserName),
        nameof(PwEntry.Url), nameof(PwEntry.AutoTypeEnabled), nameof(PwEntry.AutoTypeAssociations));
    internal static readonly JsonSerializerOptions AutoTypeExecutionOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.Title), nameof(PwEntry.UserName),
        nameof(PwEntry.Password), nameof(PwEntry.Url), nameof(PwEntry.Notes), nameof(PwEntry.AutoTypeEnabled),
        nameof(PwEntry.AutoTypeSequence), nameof(PwEntry.AutoTypeDataTransferObfuscation), nameof(PwEntry.AutoTypeUseKeePassModifiers),
        nameof(PwEntry.AutoTypeUseKeePassEnterAlias),
        nameof(PwEntry.CustomFields), nameof(PwEntry.AutoTypeAssociations));
    internal static readonly JsonSerializerOptions AutoTypeReferenceOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.Title), nameof(PwEntry.UserName),
        nameof(PwEntry.Password), nameof(PwEntry.Url), nameof(PwEntry.Notes), nameof(PwEntry.CustomFields));
    internal static readonly JsonSerializerOptions TimeOtpOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.CustomFields));
    internal static readonly JsonSerializerOptions HmacOtpOptions = Only(
        nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.CustomFields));
    private static readonly JsonSerializerOptions SnapshotOptions = WithProperties(name => name != nameof(PwEntry.History));

    private static bool IsOverviewProperty(string name) =>
        name is not (nameof(PwEntry.Attachments) or nameof(PwEntry.History) or nameof(PwEntry.CustomFields) or nameof(PwEntry.AutoTypeAssociations));
    private static JsonSerializerOptions Only(params string[] properties) => WithProperties(properties.Contains);

    private static JsonSerializerOptions CreateCustomIconReferenceOptions()
    {
        var options = Only(nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision),
            nameof(PwEntry.CustomIconUuid), nameof(PwEntry.History));
        options.Converters.Add(new CustomIconHistoryReferenceConverter());
        return options;
    }

    private static JsonSerializerOptions WithProperties(Func<string, bool> include, Action<JsonTypeInfo>? configure = null)
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Type != typeof(PwEntry)) return;
            foreach (var property in info.Properties.Where(p => !include(p.Name)).ToArray()) info.Properties.Remove(property);
            configure?.Invoke(info);
        });
        return new(Options) { TypeInfoResolver = resolver };
    }

    private static JsonSerializerOptions GroupProjection(params string[] properties)
    {
        var allowed = properties.ToHashSet(StringComparer.Ordinal);
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Type != typeof(PwGroup)) return;
            foreach (var property in info.Properties.Where(property => !allowed.Contains(property.Name)).ToArray())
                info.Properties.Remove(property);
        });
        return new JsonSerializerOptions(Options) { TypeInfoResolver = resolver };
    }

    internal static JsonSerializerOptions CreateSearchProjection(EntrySearchFields fields, bool sortByPassword,
        bool includeOverrideUrl = false)
    {
        bool includeCustomFields = (fields & (EntrySearchFields.CustomNames | EntrySearchFields.CustomValues |
            EntrySearchFields.ProtectedCustomValues)) != 0;
        bool includeAttachments = (fields & (EntrySearchFields.AttachmentNames | EntrySearchFields.AttachmentContents)) != 0;
        bool includeHistory = fields.HasFlag(EntrySearchFields.History);
        bool includePassword = sortByPassword || fields.HasFlag(EntrySearchFields.Password);
        bool includeEntryCustomData = fields.HasFlag(EntrySearchFields.EntryCustomData);
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Type == typeof(PwEntry))
            {
                foreach (var property in info.Properties.Where(property =>
                    !IncludeEntryProperty(property.Name, includeCustomFields, includeAttachments, includeHistory,
                        includeOverrideUrl, includeEntryCustomData)).ToArray())
                    info.Properties.Remove(property);
                if (!includePassword) ReplaceWithLength(info, nameof(PwEntry.Password),
                    (entry, length) => entry.GridPasswordLength = length);
            }
            else if (info.Type == typeof(PwCustomField))
            {
                if (!fields.HasFlag(EntrySearchFields.CustomNames))
                {
                    var key = info.Properties.FirstOrDefault(property => property.Name == nameof(PwCustomField.Key));
                    if (key != null) info.Properties.Remove(key);
                }
                if ((fields & (EntrySearchFields.CustomValues | EntrySearchFields.ProtectedCustomValues)) == 0)
                {
                    var value = info.Properties.FirstOrDefault(property => property.Name == nameof(PwCustomField.Value));
                    if (value != null) info.Properties.Remove(value);
                }
            }
            else if (info.Type == typeof(PwAttachment))
            {
                foreach (var property in info.Properties.Where(property =>
                    !IncludeAttachmentProperty(property.Name, fields)).ToArray())
                {
                    info.Properties.Remove(property);
                }
            }
        });
        var options = new JsonSerializerOptions(Options) { TypeInfoResolver = resolver };
        if (includeCustomFields) options.Converters.Add(new SearchCustomFieldConverter(fields));
        return options;
    }

    internal static JsonSerializerOptions CreateCustomFieldValueOptions(string selectedKey)
    {
        ArgumentException.ThrowIfNullOrEmpty(selectedKey);
        var options = CustomFieldProjection(includeSelectedValue: true);
        options.Converters.Add(new SelectedCustomFieldValueConverter(selectedKey));
        return options;
    }

    private static JsonSerializerOptions CustomFieldProjection(bool includeSelectedValue)
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Type == typeof(PwEntry))
            {
                var allowed = new HashSet<string>(StringComparer.Ordinal)
                {
                    nameof(PwEntry.Id), nameof(PwEntry.GroupId), nameof(PwEntry.Revision), nameof(PwEntry.CustomFields)
                };
                foreach (var property in info.Properties.Where(property => !allowed.Contains(property.Name)).ToArray())
                    info.Properties.Remove(property);
            }
            else if (info.Type == typeof(PwCustomField))
            {
                var allowed = includeSelectedValue
                    ? new HashSet<string>([nameof(PwCustomField.Key), nameof(PwCustomField.Value), nameof(PwCustomField.IsProtected)], StringComparer.Ordinal)
                    : new HashSet<string>([nameof(PwCustomField.Key), nameof(PwCustomField.IsProtected)], StringComparer.Ordinal);
                foreach (var property in info.Properties.Where(property => !allowed.Contains(property.Name)).ToArray())
                    info.Properties.Remove(property);
            }
        });
        return new JsonSerializerOptions(Options) { TypeInfoResolver = resolver };
    }

    private sealed class SelectedCustomFieldValueConverter(string selectedKey) : JsonConverter<PwCustomField>
    {
        public override PwCustomField Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("Expected a custom field object.");
            Utf8JsonReader metadataScan = reader;
            string key = string.Empty;
            bool isProtected = false;
            while (metadataScan.Read())
            {
                if (metadataScan.TokenType == JsonTokenType.EndObject) break;
                if (metadataScan.TokenType != JsonTokenType.PropertyName) throw new JsonException("Invalid custom field object.");
                string? name = metadataScan.GetString();
                if (!metadataScan.Read()) throw new JsonException("Incomplete custom field object.");
                if (name == nameof(PwCustomField.Key)) key = metadataScan.GetString() ?? string.Empty;
                else if (name == nameof(PwCustomField.IsProtected)) isProtected = metadataScan.TokenType == JsonTokenType.True;
                else metadataScan.Skip();
            }
            if (metadataScan.TokenType != JsonTokenType.EndObject) throw new JsonException("Incomplete custom field object.");

            string value = string.Empty;
            if (string.Equals(key, selectedKey, StringComparison.Ordinal))
            {
                Utf8JsonReader valueScan = reader;
                while (valueScan.Read())
                {
                    if (valueScan.TokenType == JsonTokenType.EndObject) break;
                    if (valueScan.TokenType != JsonTokenType.PropertyName) throw new JsonException("Invalid custom field object.");
                    string? name = valueScan.GetString();
                    if (!valueScan.Read()) throw new JsonException("Incomplete custom field object.");
                    if (name == nameof(PwCustomField.Value)) value = valueScan.GetString() ?? string.Empty;
                    else valueScan.Skip();
                }
                if (valueScan.TokenType != JsonTokenType.EndObject) throw new JsonException("Incomplete custom field object.");
            }

            reader = metadataScan;
            return new PwCustomField { Key = key, Value = value, IsProtected = isProtected };
        }

        public override void Write(Utf8JsonWriter writer, PwCustomField value, JsonSerializerOptions options) =>
            throw new NotSupportedException("Custom field clipboard projections are read-only.");
    }

    private static bool IncludeEntryProperty(string name, bool includeCustomFields, bool includeAttachments,
        bool includeHistory, bool includeOverrideUrl, bool includeCustomData)
    {
        if (name == nameof(PwEntry.CustomFields)) return includeCustomFields;
        if (name == nameof(PwEntry.Attachments)) return includeAttachments;
        if (name == nameof(PwEntry.History)) return includeHistory;
        if (name == nameof(PwEntry.OverrideUrl)) return includeOverrideUrl;
        if (name == nameof(PwEntry.CustomData)) return includeCustomData;
        if (name == nameof(PwEntry.Password)) return true;
        return IsOverviewProperty(name);
    }

    private static bool IncludeAttachmentProperty(string name, EntrySearchFields fields) =>
        name == nameof(PwAttachment.FileName) && fields.HasFlag(EntrySearchFields.AttachmentNames) ||
        name == nameof(PwAttachment.Data) && fields.HasFlag(EntrySearchFields.AttachmentContents);

    private sealed class SearchCustomFieldConverter(EntrySearchFields fields) : JsonConverter<PwCustomField>
    {
        public override PwCustomField Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.StartObject) throw new JsonException("Expected a custom field object.");
            Utf8JsonReader protectedScan = reader;
            bool isProtected = false;
            while (protectedScan.Read())
            {
                if (protectedScan.TokenType == JsonTokenType.EndObject) break;
                if (protectedScan.TokenType != JsonTokenType.PropertyName) throw new JsonException("Invalid custom field object.");
                string? name = protectedScan.GetString();
                if (!protectedScan.Read()) throw new JsonException("Incomplete custom field object.");
                if (name == nameof(PwCustomField.IsProtected))
                    isProtected = protectedScan.TokenType == JsonTokenType.True;
                else protectedScan.Skip();
            }
            if (protectedScan.TokenType != JsonTokenType.EndObject) throw new JsonException("Incomplete custom field object.");

            bool includeValue = isProtected
                ? fields.HasFlag(EntrySearchFields.ProtectedCustomValues)
                : fields.HasFlag(EntrySearchFields.CustomValues);
            var result = new PwCustomField { IsProtected = isProtected };
            Utf8JsonReader valueScan = reader;
            while (valueScan.Read())
            {
                if (valueScan.TokenType == JsonTokenType.EndObject) break;
                if (valueScan.TokenType != JsonTokenType.PropertyName) throw new JsonException("Invalid custom field object.");
                string? name = valueScan.GetString();
                if (!valueScan.Read()) throw new JsonException("Incomplete custom field object.");
                if (name == nameof(PwCustomField.Key) && fields.HasFlag(EntrySearchFields.CustomNames))
                    result.Key = valueScan.GetString() ?? string.Empty;
                else if (name == nameof(PwCustomField.Value) && includeValue)
                    result.Value = valueScan.GetString() ?? string.Empty;
                else valueScan.Skip();
            }
            reader = protectedScan;
            return result;
        }

        public override void Write(Utf8JsonWriter writer, PwCustomField value, JsonSerializerOptions options) =>
            throw new NotSupportedException("Search projections are read-only.");
    }

    private static JsonSerializerOptions GridProjection(bool sortByPassword, bool includeCustomFields = false,
        bool includeAttachments = false, bool includeHistory = false, bool includeOverrideUrl = false) => WithProperties(
        name => (includeOverrideUrl || name != nameof(PwEntry.OverrideUrl)) && (IsOverviewProperty(name) ||
            includeCustomFields && name == nameof(PwEntry.CustomFields) ||
            includeAttachments && name == nameof(PwEntry.Attachments) ||
            includeHistory && name == nameof(PwEntry.History)), info =>
        {
            if (!sortByPassword)
                ReplaceWithLength(info, nameof(PwEntry.Password), (entry, length) => entry.GridPasswordLength = length);
            ReplaceWithLength(info, nameof(PwEntry.AutoTypeSequence), (entry, length) => entry.GridAutoTypeSequenceLength = length);
        });

    private static void ReplaceWithLength(JsonTypeInfo info, string name, Action<PwEntry, int> setLength)
    {
        info.Properties.Remove(info.Properties.Single(property => property.Name == name));
        var property = info.CreateJsonPropertyInfo(typeof(int), name);
        property.CustomConverter = new StringLengthConverter();
        property.Set = (entry, value) => setLength((PwEntry)entry, (int)value!);
        info.Properties.Add(property);
    }

    private sealed class StringLengthConverter : JsonConverter<int>
    {
        public override int Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Null) return 0;
            if (reader.TokenType != JsonTokenType.String) throw new JsonException("Expected a string in the vault entry.");
            if (!reader.HasValueSequence && !reader.ValueIsEscaped && Ascii.IsValid(reader.ValueSpan))
                return reader.ValueSpan.Length;

            int bytes = reader.HasValueSequence ? checked((int)reader.ValueSequence.Length) : reader.ValueSpan.Length;
            char[]? rented = null;
            Span<char> chars = bytes <= 256 ? stackalloc char[bytes] : (rented = ArrayPool<char>.Shared.Rent(bytes)).AsSpan(0, bytes);
            try { return reader.CopyString(chars); }
            catch (InvalidOperationException ex) { throw new JsonException("Invalid text in the vault entry.", ex); }
            finally
            {
                CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(chars));
                if (rented != null) ArrayPool<char>.Shared.Return(rented);
            }
        }

        public override void Write(Utf8JsonWriter writer, int value, JsonSerializerOptions options) =>
            throw new NotSupportedException("Grid projections are read-only.");
    }

    public static string Serialize(PwEntry entry, bool includeHistory = true)
    {
        if (!entry.HasLoadedDetails) throw new InvalidOperationException("Caricare i dettagli completi prima di copiare o salvare una voce.");
        return JsonSerializer.Serialize(entry, includeHistory ? Options : SnapshotOptions);
    }

    internal static bool SnapshotEquals(PwEntry entry, string snapshotJson)
    {
        if (!entry.HasLoadedDetails) throw new InvalidOperationException("Caricare i dettagli completi prima di confrontare una voce.");
        byte[] current = JsonSerializer.SerializeToUtf8Bytes(entry, SnapshotOptions);
        byte[] original = Encoding.UTF8.GetBytes(snapshotJson);
        try { return current.AsSpan().SequenceEqual(original); }
        finally
        {
            CryptographicOperations.ZeroMemory(current);
            CryptographicOperations.ZeroMemory(original);
        }
    }

    public static PwEntry Deserialize(string json) => JsonSerializer.Deserialize<PwEntry>(json, Options)
        ?? throw new InvalidDataException("Record del vault vuoto.");
}
