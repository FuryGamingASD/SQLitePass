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
    [switch]$RequireDisabledRecycleBin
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

$keepassPath = (Resolve-Path -LiteralPath $KeePassExePath).ProviderPath
$sourcePath = (Resolve-Path -LiteralPath $KeePassKdbxPath).ProviderPath
$script:KeePassVersion = [Diagnostics.FileVersionInfo]::GetVersionInfo($keepassPath).ProductVersion
[Reflection.Assembly]::LoadFrom($keepassPath) | Out-Null

$results = [System.Collections.Generic.List[object]]::new()
$sourceDatabase = $null
try {
    $sourceDatabase = Open-KeePassDatabase $sourcePath $KeePassPassword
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
