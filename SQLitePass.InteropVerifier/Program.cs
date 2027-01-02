using System.Text.Json;
using DgNet.Keepass;
using SQLitePass.Core.Crypto;
using SQLitePass.Core.Models;
using SQLitePass.Core.Services;

if (args.Length == 3 && string.Equals(args[0], "verify-xml-fixture", StringComparison.Ordinal))
{
    var format = args[1] switch
    {
        "xml1" => VaultImportFormat.KeePassXml1,
        "xml2" or "xml2-no-tags" => VaultImportFormat.KeePassXml,
        _ => throw new ArgumentException("Expected xml1 or xml2.")
    };
    using var xmlPlan = await ImportExportService.ImportFromFilePlanAsync(args[2], format, Guid.NewGuid());
    var entry = xmlPlan.Entries.Single(item => item.Title == "Synthetic XML entry");
    if (entry.UserName != "synthetic-user" || entry.Password != "synthetic-password" ||
        entry.Url != "https://example.invalid" || entry.Notes != "Synthetic XML notes")
        throw new InvalidDataException("The synthetic XML fields did not round-trip.");
    if (args[1] == "xml2" && !entry.Tags.Contains("synthetic", StringComparison.Ordinal))
        throw new InvalidDataException("The synthetic XML tag did not round-trip.");
    return 0;
}

if (args.Length == 2 && string.Equals(args[0], "create-xml-fixtures", StringComparison.Ordinal))
{
    string directory = Path.GetFullPath(args[1]);
    if (!Directory.Exists(directory) || Directory.EnumerateFileSystemEntries(directory).Any())
        throw new IOException("The XML verifier requires an existing empty directory.");
    using var master = new MasterKey("synthetic XML verification only");
    await using var session = await VaultSession.CreateAsync(Path.Combine(directory, "synthetic.kpd"), master,
        new AppSettings { EnableDualFileBackup = false }, "General", "Recycle Bin");
    var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
    var general = groups.Single(group => group.Name == "General" && !group.IsRoot);
    var entry = new PwEntry { GroupId = general.Id, Title = "Synthetic XML entry", UserName = "synthetic-user",
        Password = "synthetic-password", Url = "https://example.invalid", Notes = "Synthetic XML notes", Tags = "synthetic" };
    try
    {
        await session.Storage.SaveEntryAsync(entry, session.Crypto);
        await session.Storage.ExportKeePassXml1Async(Path.Combine(directory, "xml1.xml"), session.Crypto);
        await session.Storage.ExportKeePassXmlAsync(Path.Combine(directory, "xml2.xml"), session.Crypto);
    }
    finally { entry.ClearSecrets(); }
    return 0;
}

if (args.Length == 2 && string.Equals(args[0], "verify-kdbx41-residuals", StringComparison.Ordinal))
{
    string path = Path.GetFullPath(args[1]);
    string residualPassword = Console.ReadLine() ?? throw new InvalidDataException("The KDBX password must be supplied on stdin.");
    using var residualPlan = await KdbxImportService.ReadAsync(path, residualPassword);
    Guid previousParentUuid = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    DateTime expectedTime = new(2026, 12, 23, 10, 11, 12, DateTimeKind.Utc);
    PwEntry entry = residualPlan.Entries.Single(item => item.Title == "SQLitePass interop fixture");
    if (entry.KeePassQualityCheck != false || entry.KeePassPreviousParentGroupUuid != previousParentUuid ||
        entry.CustomData.GetValueOrDefault("SQLitePass.Interop.Entry") != "synthetic entry value")
        throw new InvalidDataException("SQLitePass KDBX 4.1 import did not preserve the synthetic entry properties.");
    PwEntry history = EntrySerialization.Deserialize(entry.History.Single().SnapshotJson);
    try
    {
        if (history.KeePassQualityCheck != false || history.KeePassPreviousParentGroupUuid != previousParentUuid ||
            history.CustomData.GetValueOrDefault("SQLitePass.Interop.Entry") != "synthetic entry value")
            throw new InvalidDataException("SQLitePass KDBX 4.1 import did not preserve historical properties.");
    }
    finally { history.ClearSecrets(); }
    VaultImportGroup group = residualPlan.Groups.Single(item => item.Path[^1] == "KDBX 4.1 residual fixture");
    if (group.PreviousParentGroupSourceKeePassUuid != previousParentUuid ||
        residualPlan.MetadataCustomDataModificationTimes.GetValueOrDefault("SQLitePass.Interop.Metadata") != expectedTime)
        throw new InvalidDataException("SQLitePass KDBX 4.1 import did not preserve group or metadata properties.");
    Console.WriteLine(JsonSerializer.Serialize(new { Label = "KeePass KDBX 4.1 residual properties -> SQLitePass", Profile = residualPlan.Report.FormatVersion }));
    return 0;
}

if (args.Length == 3 && args[0] == "verify-ordered-override")
{
    string syntheticPassword = Console.ReadLine() ?? throw new InvalidDataException("A synthetic password is required on stdin.");
    using var imported = await KdbxImportService.ReadAsync(Path.GetFullPath(args[1]), syntheticPassword);
    await OrderedOverrideFixture.VerifyImportAsync(imported, Path.GetFullPath(args[2]), syntheticPassword);
    Console.WriteLine(JsonSerializer.Serialize(new { Profile = imported.Report.FormatVersion, OrderAndOverrideVerified = true }));
    return 0;
}

if (args.Length > 0 && string.Equals(args[0], "create-export", StringComparison.Ordinal))
{
    bool orderedOverride = args.Skip(3).Contains("--ordered-override");
    if (args.Length < 3 || args.Skip(3).Any(arg => arg is not ("--disabled-recycle-bin" or "--templates" or "--kdbx40" or "--kdbx31" or "--residual-properties" or "--argon2-v10" or "--interop-payload" or "--ordered-override")) ||
        (orderedOverride && (!args.Contains("--interop-payload") || !args.Contains("--templates") ||
            args.Contains("--residual-properties") || args.Contains("--disabled-recycle-bin"))) ||
        args.Skip(3).Distinct(StringComparer.Ordinal).Count() != args.Length - 3 ||
        (args.Contains("--kdbx40") && args.Contains("--kdbx31")) ||
        (args.Contains("--residual-properties") && (args.Contains("--kdbx40") || args.Contains("--kdbx31"))) ||
        (args.Contains("--argon2-v10") && args.Contains("--kdbx31")))
    {
        Console.Error.WriteLine("Usage: SQLitePass.InteropVerifier create-export <sqlite-vault> <kdbx-output> [--disabled-recycle-bin] [--templates] [--kdbx40 | --kdbx31] [--residual-properties] [--argon2-v10] [--interop-payload] [--ordered-override (requires --interop-payload --templates)]");
        return 2;
    }

    string vaultPath = Path.GetFullPath(args[1]);
    string exportPath = Path.GetFullPath(args[2]);
    string exportPassword = Console.ReadLine() ?? throw new InvalidDataException("The export password must be supplied on stdin.");
    await CreateSyntheticExportAsync(vaultPath, exportPath, exportPassword, args.Contains("--disabled-recycle-bin"), args.Contains("--templates"),
        args.Contains("--kdbx40") ? 40 : args.Contains("--kdbx31") ? 31 : 41, args.Contains("--residual-properties"),
        args.Contains("--argon2-v10"), args.Contains("--interop-payload"), orderedOverride);
    Console.WriteLine(JsonSerializer.Serialize(new { Label = "SQLitePass synthetic export", Path = exportPath }));
    return 0;
}

if (args.Length is not (6 or 8))
{
    Console.Error.WriteLine("Usage: SQLitePass.InteropVerifier <kdbx> <title> <tag> <requireAttachment> <requireHistory> <requireRecycleBin> [requireInteropPayload requireCustomIcons]");
    return 2;
}

string sourcePath = Path.GetFullPath(args[0]);
string expectedTitle = args[1];
string expectedTag = args[2];
bool requireAttachment = args[3] == "1";
bool requireHistory = args[4] == "1";
bool requireRecycleBin = args[5] == "1";
bool requireInteropPayload = args.Length == 8 && args[6] == "1";
bool requireCustomIcons = args.Length == 8 && args[7] == "1";
string password = Console.ReadLine() ?? throw new InvalidDataException("The KDBX password must be supplied on stdin.");

KdbxImportPlan? plan = null;
try
{
    plan = await KdbxImportService.ReadAsync(sourcePath, password);
    var entries = plan.Entries;
    var recycleBinEntries = plan.RecycleBinEntries;
    var groups = plan.Groups;

    PwEntry entry = entries.SingleOrDefault(item => item.Title == expectedTitle)
        ?? throw new InvalidDataException($"SQLitePass import did not produce the expected entry '{expectedTitle}'.");
    if (!entry.Tags.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Contains(expectedTag, StringComparer.Ordinal))
        throw new InvalidDataException($"SQLitePass import lost the expected tag '{expectedTag}'.");
    if (string.IsNullOrWhiteSpace(entry.AutoTypeSequence))
        throw new InvalidDataException("SQLitePass import lost Auto-Type.");
    if (requireAttachment && entry.Attachments.Count == 0)
        throw new InvalidDataException("SQLitePass import lost attachments.");
    if (requireHistory && entry.History.Count == 0)
        throw new InvalidDataException("SQLitePass import lost history.");
    if (requireRecycleBin && recycleBinEntries.Count == 0)
        throw new InvalidDataException("SQLitePass import lost recycle-bin entries.");
    if (requireInteropPayload)
    {
        string expectedReference = $"{{REF:U@T:{expectedTitle}}}";
        string? otpSecret = entry.CustomFields.SingleOrDefault(field => field.Key == "TimeOtp-Secret-Base32")?.Value;
        bool otpProtected = entry.CustomFields.SingleOrDefault(field => field.Key == "TimeOtp-Secret-Base32")?.IsProtected == true;
        string? groupSequence = entry.SourceGroupDefaultAutoTypeSequences?.FirstOrDefault(sequence => sequence is not null);
        if (otpSecret != "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ" || !otpProtected ||
            entry.CustomFields.SingleOrDefault(field => field.Key == "TimeOtp-Period")?.Value != "30" ||
            entry.CustomFields.SingleOrDefault(field => field.Key == "TimeOtp-Length")?.Value != "6" ||
            entry.CustomFields.SingleOrDefault(field => field.Key == "TimeOtp-Algorithm")?.Value != "HMAC-SHA-1" ||
            TimeOtpService.Generate(entry, DateTimeOffset.FromUnixTimeSeconds(59)).Value != "287082" ||
            entry.CustomFields.SingleOrDefault(field => field.Key == "reference-template")?.Value != expectedReference ||
            groupSequence != "{USERNAME}{TAB}{PASSWORD}{ENTER}" || plan.DeletedObjects.Count == 0)
            throw new InvalidDataException("SQLitePass import lost synthetic OTP, reference, inherited Auto-Type or DeletedObjects data.");
    }
    if (requireCustomIcons && (plan.CustomIcons.Count == 0 || entry.CustomIconUuid == Guid.Empty ||
        !plan.CustomIcons.Any(icon => icon.Uuid == entry.CustomIconUuid)))
        throw new InvalidDataException("SQLitePass import lost the custom icon or its entry reference.");

    Console.WriteLine(JsonSerializer.Serialize(new
    {
        Label = "KeePass KDBX -> SQLitePass import plan",
        Entry = entry.Title,
        Groups = groups.Count,
        Attachments = entry.Attachments.Count,
        History = entry.History.Count,
        HasRecycleBin = recycleBinEntries.Count > 0,
        Tags = entry.Tags.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length,
        DeletedObjects = plan.DeletedObjects.Count,
        CustomIcons = plan.CustomIcons.Count,
        InteropPayload = requireInteropPayload,
        AutoType = entry.AutoTypeSequence,
        CreationTimeUtc = entry.CreatedAt.ToUniversalTime().ToString("O")
    }));
    return 0;
}
finally
{
    plan?.Dispose();
}

static async Task CreateSyntheticExportAsync(string vaultPath, string exportPath, string password, bool disableRecycleBin,
    bool includeTemplates, int profile, bool includeResidualProperties, bool useArgon2Version10, bool includeInteropPayload,
    bool orderedOverride)
{
    if (File.Exists(vaultPath) || File.Exists(exportPath))
        throw new IOException("The verifier refuses to overwrite an existing file.");

    using var master = new MasterKey(password);
    await using var session = await VaultSession.CreateAsync(
        vaultPath,
        master,
        new AppSettings { EnableDualFileBackup = false },
        "General",
        "Recycle Bin");
    // The operator must be able to save the synthetic copy without changing its test key.
    if (!orderedOverride)
        await session.Storage.SaveMasterKeyChangePolicyAsync(365, 730, forceOnce: true, crypto: session.Crypto);
    if (includeResidualProperties)
    {
        DateTime customDataTime = new(2026, 12, 23, 10, 11, 12, DateTimeKind.Utc);
        await session.Storage.SaveKeePassDatabaseProvenanceAsync(null, null, null,
            customData: new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["SQLitePass.Interop.Metadata"] = "synthetic metadata value"
            },
            customDataModificationTimes: new Dictionary<string, DateTime>(StringComparer.Ordinal)
            {
                ["SQLitePass.Interop.Metadata"] = customDataTime
            });
        await session.Storage.SaveMasterKeyChangePolicyAsync(365, 730, forceOnce: true, crypto: session.Crypto);
    }
    var groups = await session.Storage.LoadAllGroupsAsync(session.Crypto);
    PwGroup general = groups.Single(group => !group.IsRoot && !group.IsRecycleBin);
    PwGroup recycleBin = groups.Single(group => group.IsRecycleBin);
    if (includeInteropPayload)
    {
        general.EnableAutoType = true;
        general.DefaultAutoTypeSequence = "{USERNAME}{TAB}{PASSWORD}{ENTER}";
        if (profile == 41)
        {
            var icon = new PwCustomIcon
            {
                Name = "Synthetic interop icon",
                Data = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=")
            };
            await session.Storage.SaveCustomIconsAsync([icon]);
            session.Metadata.CustomIcons.Add(icon.DeepClone());
            general.CustomIconUuid = icon.Uuid;
        }
        await session.Storage.SaveGroupAsync(general, session.Crypto);
    }
    if (disableRecycleBin)
    {
        await session.Storage.SaveKeePassRecycleBinEnabledAsync(false);
        session.Metadata.KeePassRecycleBinEnabled = false;
        recycleBin.Tags = "synthetic-trash";
        recycleBin.IsExpanded = false;
        await session.Storage.SaveGroupAsync(recycleBin, session.Crypto);
    }
    Guid entryGroupId = general.Id;
    Guid previousParentUuid = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
    if (includeResidualProperties)
    {
        var residualGroup = new PwGroup
        {
            Name = "KDBX 4.1 residual fixture",
            ParentId = general.Id,
            KeePassPreviousParentGroupUuid = previousParentUuid,
            CustomData = { ["SQLitePass.Interop.Group"] = "synthetic group value" }
        };
        await session.Storage.SaveGroupAsync(residualGroup, session.Crypto, preserveUpdatedAt: true);
        entryGroupId = residualGroup.Id;
    }
    var entry = new PwEntry
    {
        GroupId = entryGroupId,
        Title = "SQLitePass interop fixture",
        UserName = "synthetic-user",
        Password = "synthetic-password",
        Url = "https://example.invalid/sqlitepass-interop",
        Notes = "synthetic interoperability fixture",
        Tags = "synthetic;interop",
        AutoTypeSequence = "{USERNAME}{TAB}{PASSWORD}{ENTER}",
        CreatedAt = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc),
        UpdatedAt = new DateTime(2026, 12, 24, 12, 1, 0, DateTimeKind.Utc),
        KeePassPreviousParentGroupUuid = includeResidualProperties ? previousParentUuid : null,
        KeePassQualityCheck = includeResidualProperties ? false : null
    };
    if (includeResidualProperties)
        entry.CustomData["SQLitePass.Interop.Entry"] = "synthetic entry value";
    if (includeInteropPayload)
    {
        entry.CustomIconUuid = profile == 41 ? general.CustomIconUuid : Guid.Empty;
        entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Secret-Base32", Value = "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ", IsProtected = true });
        entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Period", Value = "30" });
        entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Length", Value = "6" });
        entry.CustomFields.Add(new PwCustomField { Key = "TimeOtp-Algorithm", Value = "HMAC-SHA-1" });
        entry.CustomFields.Add(new PwCustomField { Key = "reference-template", Value = "{REF:U@T:SQLitePass interop fixture}" });
        var deletedObject = new KeePassDeletedObject
        {
            Uuid = Guid.Parse("44444444-4444-4444-4444-444444444444"),
            DeletedAt = new DateTime(2026, 12, 24, 10, 14, 15, DateTimeKind.Utc)
        };
        await session.Storage.SaveKeePassDatabaseProvenanceAsync(null, null, null, deletedObjects: [deletedObject]);
        if (!orderedOverride)
            await session.Storage.SaveMasterKeyChangePolicyAsync(365, 730, forceOnce: true, crypto: session.Crypto);
    }
    entry.Attachments.Add(new PwAttachment
    {
        FileName = "synthetic-attachment.txt",
        Data = "synthetic attachment"u8.ToArray(),
        IsProtected = true
    });
    entry.History.Add(entry.CreateHistorySnapshot());
    try
    {
        if (orderedOverride) await OrderedOverrideFixture.SaveAsync(session, entry);
        else await session.Storage.SaveEntryAsync(entry, session.Crypto);
    }
    finally { entry.ClearSecrets(); }

    var deleted = new PwEntry
    {
        GroupId = recycleBin.Id,
        Title = "SQLitePass deleted interop fixture",
        Password = "synthetic-deleted-password"
    };
    try { await session.Storage.SaveEntryAsync(deleted, session.Crypto); }
    finally { deleted.ClearSecrets(); }

    var folder = new PwGroup { Name = "Deleted folder fixture", ParentId = general.Id };
    await session.Storage.SaveGroupAsync(folder, session.Crypto);
    var nested = new PwGroup { Name = "Nested deleted fixture", ParentId = folder.Id };
    await session.Storage.SaveGroupAsync(nested, session.Crypto);
    await session.Storage.SaveGroupAsync(new PwGroup { Name = "Empty deleted fixture", ParentId = folder.Id }, session.Crypto);
    var nestedEntry = new PwEntry { GroupId = nested.Id, Title = "Nested deleted entry fixture", Password = "synthetic" };
    try { await session.Storage.SaveEntryAsync(nestedEntry, session.Crypto); }
    finally { nestedEntry.ClearSecrets(); }
    nested.KeePassLastTopVisibleEntryId = includeResidualProperties ? null : nestedEntry.Id;
    general.KeePassLastTopVisibleEntryId = includeResidualProperties ? null : entry.Id;
    recycleBin.KeePassLastTopVisibleEntryId = includeResidualProperties ? null : deleted.Id;
    await session.Storage.SaveGroupsBatchAsync([nested, general, recycleBin], session.Crypto);
    await session.Storage.TrashGroupAsync(folder.Id, session.Crypto);
    await session.Storage.SaveKeePassNavigationAsync(nested.Id, recycleBin.Id);
    if (!includeResidualProperties)
        await session.Storage.SaveKeePassEntryNavigationAsync(nestedEntry.Id, entry.Id);

    if (includeTemplates)
    {
        var templates = new PwGroup { Name = "Templates fixture", ParentId = general.Id };
        await session.Storage.SaveGroupAsync(templates, session.Crypto);
        await session.Storage.SetEntryTemplatesGroupAsync(templates.Id, templates.Revision, null, session.Crypto);
        var template = new PwEntry { GroupId = templates.Id, Title = "Synthetic template fixture", UserName = "synthetic-user" };
        try { await session.Storage.SaveEntryAsync(template, session.Crypto); }
        finally { template.ClearSecrets(); }
    }

    KdbxExportOptions? exportOptions = profile switch
    {
        31 => new KdbxExportOptions { Format = DgNet.Keepass.KdbxFormat.Kdbx3,
            Cipher = DgNet.Keepass.CipherAlgorithm.Aes256Cbc,
            InnerStreamAlgorithm = DgNet.Keepass.ProtectedStreamAlgorithm.Salsa20,
            KeyDerivation = KdbxExportKeyDerivation.Aes },
        40 => new KdbxExportOptions { Kdbx4MinorVersion = 0 },
        _ => null
    };
    if (useArgon2Version10)
        exportOptions = (exportOptions ?? new KdbxExportOptions()) with { Argon2Version = Argon2Version.Version10 };
    await session.Storage.ExportKdbxAsync(exportPath, session.Crypto, password, options: exportOptions);
    using var exportedPolicy = await KdbxImportService.ReadAsync(exportPath, password);
    if (orderedOverride) OrderedOverrideFixture.CheckEntries(exportedPolicy.Entries);
    if (!orderedOverride && profile == 41 && (exportedPolicy.MasterKeyChangeRec != 365 || exportedPolicy.MasterKeyChangeForce != 730 ||
        !exportedPolicy.MasterKeyChangeForceOnce))
        throw new InvalidDataException("SQLitePass KDBX export did not preserve the synthetic master-key policy.");
    if (includeResidualProperties)
    {
        using var residuals = await KdbxImportService.ReadAsync(exportPath, password);
        PwEntry imported = residuals.Entries.Single(item => item.Title == "SQLitePass interop fixture");
        if (imported.KeePassQualityCheck != false || imported.KeePassPreviousParentGroupUuid != previousParentUuid ||
            imported.CustomData.GetValueOrDefault("SQLitePass.Interop.Entry") != "synthetic entry value")
            throw new InvalidDataException("SQLitePass KDBX 4.1 export failed its residual-property readback.");
    }
    if (includeInteropPayload)
    {
        using var interop = await KdbxImportService.ReadAsync(exportPath, password);
        PwEntry imported = interop.Entries.Single(item => item.Title == "SQLitePass interop fixture");
        string? otpSecret = imported.CustomFields.SingleOrDefault(field => field.Key == "TimeOtp-Secret-Base32")?.Value;
        bool otpProtected = imported.CustomFields.SingleOrDefault(field => field.Key == "TimeOtp-Secret-Base32")?.IsProtected == true;
        if (otpSecret != "GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ" || !otpProtected ||
            TimeOtpService.Generate(imported, DateTimeOffset.FromUnixTimeSeconds(59)).Value != "287082" ||
            imported.CustomFields.SingleOrDefault(field => field.Key == "reference-template")?.Value != "{REF:U@T:SQLitePass interop fixture}" ||
            interop.DeletedObjects.Count != 1 ||
            interop.Groups.Single(group => group.Path[^1] == "General").DefaultAutoTypeSequence != "{USERNAME}{TAB}{PASSWORD}{ENTER}" ||
            profile == 41 && !interop.CustomIcons.Any(icon => icon.Uuid == imported.CustomIconUuid))
            throw new InvalidDataException("SQLitePass KDBX export failed the synthetic OTP, reference, inherited Auto-Type, icon or DeletedObjects readback.");
    }
}
