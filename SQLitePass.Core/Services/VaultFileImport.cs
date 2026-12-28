using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using SQLitePass.Core.Models;

namespace SQLitePass.Core.Services;

public enum VaultImportFormat { KeePassCsv, KeePassXml, KeePassXml1, CodeWalletTxt, PasswordSafeXml, BitwardenJson, BrowserCsv, EnpassJson, MozillaBookmarksJson, FirefoxPasswordExporterCsv, GenericCsv, OnePasswordProTsv, LastPassCsv, OnePasswordCsv, DashlaneCsv, KeeperCsv, NortonIdentitySafeCsv, PasswordAgentXml, KeePassXXml, FlexWalletXml, PasswordTresorXml, DesktopKnoxXml, KeyFolderXml, AnyPasswordCsv, DataVaultCsv, PasswordKeeperCsv, SteganosCsv, TrueKeyCsv, PasswordsPlusCsv, TurboPasswordsCsv, Whisper32Csv, AlleMeinePassworteXml, PasswordSaverXml, PasswordDepotXml, PasswordExporterXml, PasswordMemoryXml, RevelationXml, SafeWalletXml, StickyPasswordXml, KasperskyPasswordXml, HandySafeProXml, KeeperJson, DashlaneJson, EnpassTxt, HandySafeTxt, KasperskyPasswordTxt, PinsTxt, PersonalVaultTxt, SecurityTxt, VisKeeperTxt, ZdnetPasswordProTxt, MozillaBookmarksHtml, PassphraseKeeperHtml, RoboFormHtml, MSecureCsv, NetworkPasswordCsv, OnePasswordProCsv, SplashIdCsv, OnePasswordPux, NPasswordNpw, PasswordPrompterDat, KeePassKdb, PassKeeperUi, SteganosUi }

public static partial class ImportExportService
{
    public static Task<List<PwEntry>> ImportFromFileAsync(string path, VaultImportFormat format, Guid destination,
        CancellationToken token = default) => TakeImportedEntriesAsync(path, format, destination, token);

    private static async Task<List<PwEntry>> TakeImportedEntriesAsync(string path, VaultImportFormat format,
        Guid destination, CancellationToken token)
    {
        using var plan = await ImportFromFilePlanAsync(path, format, destination, token).ConfigureAwait(false);
        return plan.TakeEntries();
    }

    public static Task<VaultFileImportPlan> ImportFromFilePlanAsync(string path, VaultImportFormat format,
        Guid destination, CancellationToken token = default, string? sourcePassword = null, string? sourceKeyFile = null) => Task.Run(() =>
    {
        const int maximumBytes = 32 * 1024 * 1024;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = stream.Length;
        if (length > maximumBytes) throw new InvalidDataException("The import file exceeds 32 MB.");
        byte[] bytes = new byte[(int)length];
        List<PwEntry>? items = null;
        List<PwEntry>? recycleBinEntries = null;
        int unsupportedXml1Fields = 0;
        int unsupportedXml2Fields = 0;
        string rootGroupNotes = string.Empty;
        IReadOnlyList<VaultImportGroup>? groups = null;
        IReadOnlyList<VaultImportGroup>? recycleBinGroups = null;
        List<PwCustomIcon>? customIcons = null;
        KeePassXmlImportMetadata? sourceMetadata = null;
        string rootGroupTags = string.Empty;
        IReadOnlyDictionary<string, string>? rootGroupCustomData = null;
        try
        {
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw new InvalidDataException("The import file changed while reading it.");
            token.ThrowIfCancellationRequested();
            if (format == VaultImportFormat.KeePassKdb)
            {
                if (sourcePassword == null) throw new ArgumentException("Credenziali sorgente richieste.", nameof(sourcePassword));
                var kdb = KeePassImportProfiles.ImportKdb(bytes, sourcePassword, sourceKeyFile, destination, token);
                items = kdb.Entries; groups = kdb.Groups;
                token.ThrowIfCancellationRequested();
                return new VaultFileImportPlan(items, groups: groups, sourceDatabaseSettingsNotApplied: kdb.SettingsNotApplied);
            }
            if (format == VaultImportFormat.PasswordPrompterDat)
            {
                if (sourcePassword == null) throw new ArgumentException("Password sorgente richiesta.", nameof(sourcePassword));
                items = KeePassImportProfiles.ImportPasswordPrompter(bytes, sourcePassword, destination, token);
                token.ThrowIfCancellationRequested();
                return new VaultFileImportPlan(items);
            }
            if (format == VaultImportFormat.OnePasswordPux)
            {
                var archive = KeePassImportProfiles.ImportOnePasswordArchive(bytes, destination, token);
                items = archive.Entries; groups = archive.Groups;
                token.ThrowIfCancellationRequested();
                return new VaultFileImportPlan(items, groups: groups);
            }
            string content;
            if (format is VaultImportFormat.KeePassXml or VaultImportFormat.KeePassXml1)
            {
                ReadOnlySpan<byte> prefix = bytes.AsSpan();
                bool utf16Or32 = prefix.Length >= 2 &&
                    (prefix[0] == 0xFF && prefix[1] == 0xFE || prefix[0] == 0xFE && prefix[1] == 0xFF ||
                     prefix.Length >= 4 && prefix[0] == 0x00 && prefix[1] == 0x00 && prefix[2] == 0xFE && prefix[3] == 0xFF ||
                     prefix.Length >= 4 && prefix[0] == 0xFF && prefix[1] == 0xFE && prefix[2] == 0x00 && prefix[3] == 0x00);
                if (utf16Or32)
                    throw new InvalidDataException("I file XML KeePass devono usare UTF-8.");
                int offset = prefix.Length >= 3 && prefix[0] == 0xEF && prefix[1] == 0xBB && prefix[2] == 0xBF ? 3 : 0;
                try { content = new UTF8Encoding(false, true).GetString(bytes, offset, bytes.Length - offset); }
                catch (DecoderFallbackException exception)
                {
                    throw new InvalidDataException("Il file XML KeePass contiene byte UTF-8 non validi.", exception);
                }
                Match declaration = Regex.Match(content, "^<\\?xml\\s+[^?]*?\\bencoding\\s*=\\s*['\\\"]([^'\\\"]+)['\\\"]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                if (declaration.Success && !declaration.Groups[1].Value.Equals("utf-8", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("I file XML KeePass devono dichiarare la codifica UTF-8.");
            }
            else if (format == VaultImportFormat.CodeWalletTxt)
            {
                content = DecodeCodeWalletText(bytes);
            }
            else
            {
                using var data = new MemoryStream(bytes, writable: false);
                using var reader = new StreamReader(data);
                content = reader.ReadToEnd();
            }
            IReadOnlyList<string>? templatesGroupPath = null;
            bool templatesGroupReferenceUnsupported = false;
            bool? rootEnableAutoType = null;
            bool? rootEnableSearching = null;
            if (format == VaultImportFormat.KeePassXml)
            {
                using var xmlPlan = ImportKeePassXmlWithMetadata(content, destination, token);
                unsupportedXml2Fields = xmlPlan.UnsupportedXml2Fields;
                items = xmlPlan.TakeEntries();
                recycleBinEntries = xmlPlan.TakeRecycleBinEntries();
                sourceMetadata = xmlPlan.TakeSourceMetadata();
                customIcons = xmlPlan.TakeCustomIcons();
                templatesGroupPath = xmlPlan.TemplatesGroupPath;
                templatesGroupReferenceUnsupported = xmlPlan.TemplatesGroupReferenceUnsupported;
                rootEnableAutoType = xmlPlan.RootEnableAutoType;
                rootEnableSearching = xmlPlan.RootEnableSearching;
                rootGroupNotes = xmlPlan.RootGroupNotes;
                rootGroupTags = xmlPlan.RootGroupTags;
                rootGroupCustomData = new Dictionary<string, string>(xmlPlan.RootGroupCustomData, StringComparer.Ordinal);
                groups = xmlPlan.Groups.Select(group => group.DeepClone()).ToArray();
                recycleBinGroups = xmlPlan.RecycleBinGroups.Select(group => group.DeepClone()).ToArray();
            }
            else if (format == VaultImportFormat.KeePassXml1)
                items = ImportFromKeePassXml1(content, destination, out unsupportedXml1Fields, token);
            else
                items = format switch
                {
                    VaultImportFormat.KeePassCsv => ImportFromKeePassCsv(content, destination),
                    VaultImportFormat.CodeWalletTxt => ImportFromCodeWalletTxt(content, destination),
                    VaultImportFormat.PasswordSafeXml => ImportFromPasswordSafeXml(content, destination),
                    VaultImportFormat.BitwardenJson => ImportFromBitwardenJson(content, destination),
                    VaultImportFormat.BrowserCsv => ImportFromBrowserCsv(content, destination),
                    VaultImportFormat.EnpassJson => ImportFromEnpassJson(content, destination),
                    VaultImportFormat.MozillaBookmarksJson => ImportFromMozillaBookmarksJson(content, destination),
                    VaultImportFormat.FirefoxPasswordExporterCsv => ImportFromFirefoxPasswordExporterCsv(content, destination),
                    VaultImportFormat.GenericCsv or VaultImportFormat.OnePasswordProTsv => throw new ArgumentException("L’import CSV generico richiede opzioni e associazioni delle colonne.", nameof(format)),
                    VaultImportFormat.LastPassCsv or VaultImportFormat.OnePasswordCsv or VaultImportFormat.DashlaneCsv or VaultImportFormat.KeeperCsv or VaultImportFormat.NortonIdentitySafeCsv =>
                        ExternalImportAdapterRegistry.Get(format).Import(content, destination),
                    _ when KeePassImportProfiles.Supports(format) => KeePassImportProfiles.Import(content, format, destination, token),
                    _ => throw new ArgumentOutOfRangeException(nameof(format))
                };
            token.ThrowIfCancellationRequested();
            return new VaultFileImportPlan(items, templatesGroupPath, templatesGroupReferenceUnsupported,
                rootEnableAutoType, rootEnableSearching, groups, rootGroupNotes, customIcons, rootGroupTags,
                sourceMetadata, rootGroupCustomData, recycleBinEntries, recycleBinGroups, unsupportedXml1Fields, unsupportedXml2Fields);
        }
        catch
        {
            if (items != null) foreach (var entry in items) entry.ClearSecrets();
            if (recycleBinEntries != null) foreach (var entry in recycleBinEntries) entry.ClearSecrets();
            if (groups != null) foreach (VaultImportGroup group in groups) { group.ClearNotes(); group.ClearTags(); group.ClearCustomData(); }
            if (recycleBinGroups != null) foreach (VaultImportGroup group in recycleBinGroups) { group.ClearNotes(); group.ClearTags(); group.ClearCustomData(); }
            if (customIcons != null) foreach (PwCustomIcon icon in customIcons) icon.Clear();
            customIcons?.Clear();
            sourceMetadata?.Dispose();
            rootGroupNotes = string.Empty;
            rootGroupTags = string.Empty;
            rootGroupCustomData = null;
            throw;
        }
        finally { CryptographicOperations.ZeroMemory(bytes); }
    }, token);
}
