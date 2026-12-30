[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$KeePassExePath,
    [Parameter(Mandatory)][string]$KeePassKdbxPath,
    [Parameter(Mandatory)][string]$KeePassPassword,
    [string]$SQLitePassKdbxPath,
    [string]$SQLitePassPassword,
    [string]$ExpectedTitle = 'SQLitePass interop fixture',
    [string]$ExpectedTag = 'synthetic',
    [string]$ExpectedExportTitle,
    [string]$ExpectedExportTag,
    [switch]$RequireAttachment,
    [switch]$RequireHistory,
    [switch]$RequireRecycleBin,
    [switch]$RequireExportRecycleBin,
    [long]$ExpectedSourceHistoryBytes = -1,
    [switch]$RequireDisabledRecycleBin,
    [switch]$RequireSystemNavigation,
    [switch]$RequireTemplates,
    [switch]$RequireExportTemplates,
    [switch]$RequireMasterKeyPolicy,
    [switch]$RequireKdbx41Residuals,
    [switch]$RequireInteropPayload,
    [switch]$RequireCustomIcons
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Assert-Interop([bool]$condition, [string]$message) {
    if (-not $condition) { throw "KeePass interop verification failed: $message" }
}

function Read-KeePassString($entry, [string]$key) {
    $value = $entry.Strings.Get($key)
    if ($null -eq $value) { return '' }
    return [string]$value.ReadString()
}

function Open-KeePassDatabase([string]$path, [string]$password) {
    $database = New-Object KeePassLib.PwDatabase
    $key = New-Object KeePassLib.Keys.CompositeKey
    $key.AddUserKey((New-Object KeePassLib.Keys.KcpPassword($password)))
    $database.Open(
        [KeePassLib.Serialization.IOConnectionInfo]::FromPath((Resolve-Path -LiteralPath $path).ProviderPath),
        $key,
        $null)
    return $database
}

function Assert-KeePassPayload($database, [string]$label, [string]$title, [string]$tag,
    [bool]$requireAttachment, [bool]$requireHistory, [bool]$requireRecycleBin, [long]$expectedSize = -1,
    [bool]$requireInteropPayload = $false, [bool]$requireCustomIcons = $false) {
    $entries = @($database.RootGroup.GetEntries($true))
    $entry = $entries | Where-Object { (Read-KeePassString $_ 'Title') -eq $title } | Select-Object -First 1
    Assert-Interop ($null -ne $entry) "${label}: entry '$title' was not found"

    $groups = @($database.RootGroup.GetGroups($true))
    Assert-Interop ($groups.Count -gt 0) "${label}: no group was imported"
    Assert-Interop ($entry.ParentGroup -ne $null) "${label}: entry has no parent group"
    Assert-Interop ((Read-KeePassString $entry 'Password').Length -gt 0) "${label}: password is empty"
    Assert-Interop $entry.Strings.Get('Password').IsProtected "${label}: password is not protected"
    Assert-Interop ($entry.Tags -contains $tag) "${label}: expected tag '$tag' is missing"
    Assert-Interop ($entry.CreationTime -ne [DateTime]::MinValue) "${label}: creation time is missing"
    Assert-Interop $entry.AutoType.Enabled "${label}: Auto-Type is disabled"
    Assert-Interop (-not [string]::IsNullOrWhiteSpace($entry.AutoType.DefaultSequence)) "${label}: Auto-Type sequence is missing"

    if ($requireAttachment) {
        Assert-Interop (@($entry.Binaries).Count -gt 0) "${label}: attachment is missing"
    }
    if ($requireHistory) {
        Assert-Interop (@($entry.History).Count -gt 0) "${label}: history is missing"
    }
    if ($expectedSize -ge 0) {
        $history = @($entry.History)
        Assert-Interop ($history.Count -eq 1) "expected one source revision for size verification"
        Assert-Interop ($history[0].GetSize() -eq $expectedSize) "unexpected source history size"
    }
    if ($requireRecycleBin) {
        $recycleBin = $groups | Where-Object { $_.Uuid.Equals($database.RecycleBinUuid) } | Select-Object -First 1
        Assert-Interop ($null -ne $recycleBin) "${label}: recycle bin group is missing"
        Assert-Interop (@($recycleBin.GetEntries($true)).Count -gt 0) "${label}: recycle bin entry is missing"
    }
    if ($requireInteropPayload) {
        $otpSecret = Read-KeePassString $entry 'TimeOtp-Secret-Base32'
        $expectedReference = "{REF:U@T:$title}"
        Assert-Interop ($otpSecret -eq 'GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ') "${label}: protected OTP secret changed"
        Assert-Interop $entry.Strings.Get('TimeOtp-Secret-Base32').IsProtected "${label}: OTP secret is not protected"
        Assert-Interop ((Read-KeePassString $entry 'TimeOtp-Period') -eq '30') "${label}: OTP period changed"
        Assert-Interop ((Read-KeePassString $entry 'TimeOtp-Length') -eq '6') "${label}: OTP length changed"
        Assert-Interop ((Read-KeePassString $entry 'TimeOtp-Algorithm') -eq 'HMAC-SHA-1') "${label}: OTP algorithm changed"
        Assert-Interop ((Read-KeePassString $entry 'reference-template') -ceq $expectedReference) "${label}: reference template changed"
        Assert-Interop ($entry.ParentGroup.DefaultAutoTypeSequence -ceq '{USERNAME}{TAB}{PASSWORD}{ENTER}') "${label}: inherited group sequence changed"
        Assert-Interop (@($database.DeletedObjects).Count -gt 0) "${label}: DeletedObjects tombstone is missing"
    }
    if ($requireCustomIcons) {
        Assert-Interop (@($database.CustomIcons).Count -eq 1) "${label}: expected one custom icon"
        Assert-Interop ($database.GetCustomIconIndex($entry.CustomIconUuid) -ge 0) "${label}: entry custom icon is unresolved"
        Assert-Interop ($database.GetCustomIconIndex($entry.ParentGroup.CustomIconUuid) -ge 0) "${label}: group custom icon is unresolved"
    }

    [pscustomobject]@{
        Label = $label
        KeePassVersion = $script:KeePassVersion
        Entry = $title
        Groups = $groups.Count
        Attachments = @($entry.Binaries).Count
        History = @($entry.History).Count
        HasRecycleBin = [bool]($groups | Where-Object { $_.Uuid.Equals($database.RecycleBinUuid) } | Select-Object -First 1)
        Tags = @($entry.Tags).Count
        AutoType = $entry.AutoType.DefaultSequence
        PasswordProtected = [bool]$entry.Strings.Get('Password').IsProtected
        HasInteropPayload = $requireInteropPayload
        DeletedObjects = @($database.DeletedObjects).Count
        CustomIcons = @($database.CustomIcons).Count
        CreationTimeUtc = ([DateTime]$entry.CreationTime).ToUniversalTime().ToString('O')
    }
}

function Assert-SystemNavigation($database, [string]$label) {
    $groups = @($database.RootGroup.GetGroups($true))
    $bin = @($groups | Where-Object { $_.Uuid.Equals($database.RecycleBinUuid) })
    $folder = @($groups | Where-Object { $_.Name -eq 'Deleted folder fixture' })
    $nested = @($groups | Where-Object { $_.Name -eq 'Nested deleted fixture' })
    $empty = @($groups | Where-Object { $_.Name -eq 'Empty deleted fixture' })
    $general = @($groups | Where-Object { $_.Name -eq 'General' })
    Assert-Interop ($bin.Count -eq 1 -and $folder.Count -eq 1 -and $nested.Count -eq 1 -and $empty.Count -eq 1 -and $general.Count -eq 1) "${label}: system groups are missing or ambiguous"
    Assert-Interop ($folder[0].ParentGroup.Uuid.Equals($bin[0].Uuid) -and $nested[0].ParentGroup.Uuid.Equals($folder[0].Uuid) -and $empty[0].ParentGroup.Uuid.Equals($folder[0].Uuid)) "${label}: recycled hierarchy changed"
    Assert-Interop ($empty[0].Entries.UCount -eq 0) "${label}: empty group changed"
    Assert-Interop ($database.LastSelectedGroup.Equals($nested[0].Uuid) -and $database.LastTopVisibleGroup.Equals($bin[0].Uuid)) "${label}: group navigation changed"
    foreach ($group in @($general[0], $bin[0], $nested[0])) {
        Assert-Interop ($group.Entries.UCount -eq 1 -and $group.LastTopVisibleEntry.Equals($group.Entries.GetAt(0).Uuid)) "${label}: entry navigation changed"
    }
    if (-not $database.RecycleBinEnabled) {
        Assert-Interop (-not $nested[0].GetSearchingEnabledInherited() -and -not $nested[0].GetAutoTypeEnabledInherited()) "${label}: disabled recycle subtree permits search or Auto-Type"
    }
}

function Assert-Templates($database, [string]$label) {
    $groups = @($database.RootGroup.GetGroups($true) | Where-Object { $_.Uuid.Equals($database.EntryTemplatesGroup) })
    Assert-Interop ($groups.Count -eq 1 -and $groups[0].Name -eq 'Templates fixture') "${label}: templates group is missing"
    $entries = @($groups[0].Entries | Where-Object { (Read-KeePassString $_ 'Title') -eq 'Synthetic template fixture' })
    Assert-Interop ($entries.Count -eq 1 -and (Read-KeePassString $entries[0] 'UserName') -eq 'synthetic-user') "${label}: template data changed"
}

function Assert-MasterKeyPolicy($database, [string]$label) {
    Assert-Interop ($database.MasterKeyChangeRec -eq 365) "${label}: master-key recommendation interval changed"
    Assert-Interop ($database.MasterKeyChangeForce -eq 730) "${label}: forced master-key interval changed"
    Assert-Interop $database.MasterKeyChangeForceOnce "${label}: one-time force flag changed"
}

function Assert-KeePassUuid($actual, [string]$expected, [string]$label) {
    Assert-Interop ($null -ne $actual) "${label}: previous-parent UUID is missing"
    $expectedBytes = [Guid]::Parse($expected).ToByteArray()
    $expectedHex = [BitConverter]::ToString($expectedBytes).Replace('-', '')
    $actualHex = [BitConverter]::ToString([byte[]]$actual.UuidBytes).Replace('-', '')
    Assert-Interop ($actualHex -eq $expectedHex) "${label}: previous-parent UUID changed"
}

function Assert-CustomDataItemTime($owner, [string]$key, [string]$expectedValue,
    [DateTime]$expected, [string]$label) {
    Assert-Interop ($owner.CustomData.Get($key) -ne $null) "${label}: custom data item is missing"
    Assert-Interop ($owner.CustomData.Get($key) -ceq $expectedValue) "${label}: custom data value changed"
    $dictionary = [KeePassLib.Collections.StringDictionaryEx]$owner.CustomData
    $method = $dictionary.GetType().GetMethod('GetLastModificationTime',
        [Reflection.BindingFlags]'Instance,NonPublic,Public')
    Assert-Interop ($null -ne $method) "${label}: KeePassLib does not expose custom data modification-time inspection"
    $actual = $method.Invoke($dictionary, [object[]]@($key))
    Assert-Interop ($null -ne $actual) "${label}: custom data modification time is missing"
    Assert-Interop (([DateTime]$actual).ToUniversalTime() -eq $expected) "${label}: custom data modification time changed"
}

function Assert-Kdbx41Residuals($database, [string]$label) {
    $expectedParent = 'dddddddd-dddd-dddd-dddd-dddddddddddd'
    $expectedTime = [DateTime]::new(2026, 12, 23, 10, 11, 12, [DateTimeKind]::Utc)
    $entry = @($database.RootGroup.GetEntries($true) | Where-Object { (Read-KeePassString $_ 'Title') -eq 'SQLitePass interop fixture' } | Select-Object -First 1)[0]
    Assert-Interop ($null -ne $entry) "${label}: residual-property entry is missing"
    Assert-Interop (-not $entry.QualityCheck) "${label}: QualityCheck=False was not preserved"
    Assert-KeePassUuid $entry.PreviousParentGroup $expectedParent $label
    Assert-Interop ($entry.CustomData.Get('SQLitePass.Interop.Entry') -ceq 'synthetic entry value') "${label}: entry CustomData value changed"

    $group = $entry.ParentGroup
    Assert-Interop ($null -ne $group -and $group.Name -eq 'KDBX 4.1 residual fixture') "${label}: residual-property group is missing"
    Assert-KeePassUuid $group.PreviousParentGroup $expectedParent $label
    Assert-Interop ($group.CustomData.Get('SQLitePass.Interop.Group') -ceq 'synthetic group value') "${label}: group CustomData value changed"
    Assert-CustomDataItemTime $database 'SQLitePass.Interop.Metadata' 'synthetic metadata value' $expectedTime $label

    $history = @($entry.History)
    Assert-Interop ($history.Count -eq 1) "${label}: residual-property history is missing"
    Assert-Interop (-not $history[0].QualityCheck) "${label}: historical QualityCheck=False was not preserved"
    Assert-KeePassUuid $history[0].PreviousParentGroup $expectedParent "$label history"
    Assert-Interop ($history[0].CustomData.Get('SQLitePass.Interop.Entry') -ceq 'synthetic entry value') "${label}: history CustomData value changed"
}

$keepassPath = (Resolve-Path -LiteralPath $KeePassExePath).ProviderPath
$sourcePath = (Resolve-Path -LiteralPath $KeePassKdbxPath).ProviderPath
$script:KeePassVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($keepassPath).ProductVersion
[string]$effectiveExportTitle = if ([string]::IsNullOrWhiteSpace($ExpectedExportTitle)) { $ExpectedTitle } else { $ExpectedExportTitle }
[string]$effectiveExportTag = if ([string]::IsNullOrWhiteSpace($ExpectedExportTag)) { $ExpectedTag } else { $ExpectedExportTag }
[Reflection.Assembly]::LoadFrom($keepassPath) | Out-Null

$results = [System.Collections.Generic.List[object]]::new()
$sourceDatabase = $null
try {
    $sourceDatabase = Open-KeePassDatabase $sourcePath $KeePassPassword
    if ($RequireSystemNavigation) { Assert-SystemNavigation $sourceDatabase 'KeePass source' }
    if ($RequireTemplates) { Assert-Templates $sourceDatabase 'KeePass source' }
    if ($RequireKdbx41Residuals) { Assert-Kdbx41Residuals $sourceDatabase 'KeePass source' }
    if ($RequireDisabledRecycleBin) {
        Assert-Interop (-not $sourceDatabase.RecycleBinEnabled) 'source recycling must be disabled'
        $bin = @($sourceDatabase.RootGroup.GetGroups($true) |
            Where-Object { $_.Uuid.Equals($sourceDatabase.RecycleBinUuid) })
        Assert-Interop ($bin.Count -eq 1) 'expected a unique recycle bin'
        Assert-Interop ($bin[0].Entries.UCount -eq 1) 'expected one deleted entry'
        Assert-Interop (-not $bin[0].GetSearchingEnabledInherited()) 'recycle bin permits searching'
        Assert-Interop (-not $bin[0].GetAutoTypeEnabledInherited()) 'recycle bin permits Auto-Type'
        Assert-Interop (-not $bin[0].IsExpanded) 'expected a collapsed recycle bin'
        Assert-Interop ($bin[0].Tags -contains 'synthetic-trash') 'missing recycle bin tag'
    }
    $results.Add((Assert-KeePassPayload $sourceDatabase 'KeePass source -> KeePassLib' $ExpectedTitle $ExpectedTag $RequireAttachment.IsPresent $RequireHistory.IsPresent $RequireRecycleBin.IsPresent $ExpectedSourceHistoryBytes $RequireInteropPayload.IsPresent $RequireCustomIcons.IsPresent))
}
finally {
    if ($null -ne $sourceDatabase) { $sourceDatabase.Close() }
}

if (-not [string]::IsNullOrWhiteSpace($SQLitePassKdbxPath)) {
    Assert-Interop (-not [string]::IsNullOrWhiteSpace($SQLitePassPassword)) 'SQLitePassPassword is required with SQLitePassKdbxPath'
    $exportDatabase = $null
    try {
        $exportDatabase = Open-KeePassDatabase $SQLitePassKdbxPath $SQLitePassPassword
        if ($RequireSystemNavigation) { Assert-SystemNavigation $exportDatabase 'SQLitePass export' }
        if ($RequireTemplates) { Assert-Templates $exportDatabase 'SQLitePass export' }
        if ($RequireExportTemplates) { Assert-Templates $exportDatabase 'SQLitePass export' }
        if ($RequireMasterKeyPolicy) { Assert-MasterKeyPolicy $exportDatabase 'SQLitePass export' }
        if ($RequireKdbx41Residuals) { Assert-Kdbx41Residuals $exportDatabase 'SQLitePass export' }
        $results.Add((Assert-KeePassPayload $exportDatabase 'SQLitePass KDBX -> KeePassLib' $effectiveExportTitle $effectiveExportTag $RequireAttachment.IsPresent $RequireHistory.IsPresent ($RequireRecycleBin.IsPresent -or $RequireExportRecycleBin.IsPresent) -1 $RequireInteropPayload.IsPresent $RequireCustomIcons.IsPresent))
    }
    finally {
        if ($null -ne $exportDatabase) { $exportDatabase.Close() }
    }
}

$verifierPath = Join-Path $PSScriptRoot '..\SQLitePass.InteropVerifier\bin\Debug\net10.0\SQLitePass.InteropVerifier.dll'
Assert-Interop (Test-Path -LiteralPath $verifierPath) "build output not found: $verifierPath"
$verifierArgs = @(
    $verifierPath,
    $sourcePath,
    $ExpectedTitle,
    $ExpectedTag,
    $(if ($RequireAttachment) { '1' } else { '0' }),
    $(if ($RequireHistory) { '1' } else { '0' }),
    $(if ($RequireRecycleBin -or $RequireDisabledRecycleBin) { '1' } else { '0' }),
    $(if ($RequireInteropPayload) { '1' } else { '0' }),
    $(if ($RequireCustomIcons) { '1' } else { '0' })
)
$importOutput = @($KeePassPassword | & dotnet $verifierArgs)
if ($LASTEXITCODE -ne 0) { throw 'SQLitePass import verification failed. See the verifier diagnostic above; no password is printed.' }
$results.Add(($importOutput -join [Environment]::NewLine | ConvertFrom-Json))
if (-not [string]::IsNullOrWhiteSpace($SQLitePassKdbxPath)) {
    $exportVerifierArgs = @(
        $verifierPath,
        (Resolve-Path -LiteralPath $SQLitePassKdbxPath).ProviderPath,
        $effectiveExportTitle,
        $effectiveExportTag,
        $(if ($RequireAttachment) { '1' } else { '0' }),
        $(if ($RequireHistory) { '1' } else { '0' }),
        $(if ($RequireRecycleBin -or $RequireExportRecycleBin -or $RequireDisabledRecycleBin) { '1' } else { '0' }),
        $(if ($RequireInteropPayload) { '1' } else { '0' }),
        $(if ($RequireCustomIcons) { '1' } else { '0' })
    )
    $exportImportOutput = @($SQLitePassPassword | & dotnet $exportVerifierArgs)
    if ($LASTEXITCODE -ne 0) { throw 'SQLitePass reimport verification failed. See the verifier diagnostic above; no password is printed.' }
    $results.Add(($exportImportOutput -join [Environment]::NewLine | ConvertFrom-Json))
}
if ($RequireKdbx41Residuals) {
    $residualOutput = @($KeePassPassword | & dotnet $verifierPath verify-kdbx41-residuals $sourcePath)
    if ($LASTEXITCODE -ne 0) { throw 'SQLitePass KDBX 4.1 residual-property import verification failed. See the verifier diagnostic above; no password is printed.' }
    $results.Add(($residualOutput -join [Environment]::NewLine | ConvertFrom-Json))
}

$results | ConvertTo-Json -Depth 4
