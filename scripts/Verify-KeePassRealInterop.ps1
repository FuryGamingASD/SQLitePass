[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$KeePassExePath,
    [Parameter(Mandatory)][string]$KeePassKdbxPath,
    [Parameter(Mandatory)][string]$KeePassPassword,
    [string]$SQLitePassKdbxPath,
    [string]$SQLitePassPassword,
    [string]$ExpectedTitle = 'SQLitePass interop fixture',
    [string]$ExpectedTag = 'synthetic',
    [switch]$RequireAttachment,
    [switch]$RequireHistory,
    [switch]$RequireRecycleBin,
    [long]$ExpectedSourceHistoryBytes = -1,
    [switch]$RequireDisabledRecycleBin,
    [switch]$RequireSystemNavigation,
    [switch]$RequireTemplates,
    [switch]$RequireMasterKeyPolicy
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
    [bool]$requireAttachment, [bool]$requireHistory, [bool]$requireRecycleBin, [long]$expectedSize = -1) {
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

$keepassPath = (Resolve-Path -LiteralPath $KeePassExePath).ProviderPath
$sourcePath = (Resolve-Path -LiteralPath $KeePassKdbxPath).ProviderPath
$script:KeePassVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($keepassPath).ProductVersion
[Reflection.Assembly]::LoadFrom($keepassPath) | Out-Null

$results = [System.Collections.Generic.List[object]]::new()
$sourceDatabase = $null
try {
    $sourceDatabase = Open-KeePassDatabase $sourcePath $KeePassPassword
    if ($RequireSystemNavigation) { Assert-SystemNavigation $sourceDatabase 'KeePass source' }
    if ($RequireTemplates) { Assert-Templates $sourceDatabase 'KeePass source' }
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
    $results.Add((Assert-KeePassPayload $sourceDatabase 'KeePass source -> KeePassLib' $ExpectedTitle $ExpectedTag $RequireAttachment.IsPresent $RequireHistory.IsPresent $RequireRecycleBin.IsPresent $ExpectedSourceHistoryBytes))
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
        if ($RequireMasterKeyPolicy) { Assert-MasterKeyPolicy $exportDatabase 'SQLitePass export' }
        $results.Add((Assert-KeePassPayload $exportDatabase 'SQLitePass KDBX -> KeePassLib' $ExpectedTitle $ExpectedTag $RequireAttachment.IsPresent $RequireHistory.IsPresent $RequireRecycleBin.IsPresent))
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
    $(if ($RequireRecycleBin -or $RequireDisabledRecycleBin) { '1' } else { '0' })
)
$importOutput = @($KeePassPassword | & dotnet $verifierArgs)
if ($LASTEXITCODE -ne 0) { throw 'SQLitePass import verification failed. See the verifier diagnostic above; no password is printed.' }
$results.Add(($importOutput -join [Environment]::NewLine | ConvertFrom-Json))

$results | ConvertTo-Json -Depth 4
