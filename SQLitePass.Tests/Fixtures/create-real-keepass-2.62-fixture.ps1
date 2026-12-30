[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$KeePassExePath,
    [Parameter(Mandatory)][string]$OutputPath,
    [ValidateSet('4.0', '3.1')][string]$FormatVersion = '4.0',
    [switch]$IncludeRichPayload
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$assemblyPath = (Resolve-Path -LiteralPath $KeePassExePath).ProviderPath
$output = [IO.Path]::GetFullPath($OutputPath)
if (Test-Path -LiteralPath $output) {
    throw 'Refusing to overwrite an existing output file.'
}

[Reflection.Assembly]::LoadFrom($assemblyPath) | Out-Null
$omega = [char]0x03A9
$database = New-Object KeePassLib.PwDatabase
$key = New-Object KeePassLib.Keys.CompositeKey
$key.AddUserKey((New-Object KeePassLib.Keys.KcpPassword('synthetic KeePass 2.62 fixture only')))
$database.New([KeePassLib.Serialization.IOConnectionInfo]::FromPath($output), $key)
try {
    $database.RootGroup.Name = 'SQLitePass independent KDBX fixture'
    $group = New-Object KeePassLib.PwGroup($true, $true, "Accounts $omega", [KeePassLib.PwIcon]::FolderOpen)
    $group.Notes = "Synthetic group notes $omega"
    $group.IsExpanded = $true
    $group.EnableAutoType = $true
    $group.EnableSearching = $true
    $group.DefaultAutoTypeSequence = '{USERNAME}{TAB}{PASSWORD}{ENTER}'
    $database.RootGroup.AddGroup($group, $true)

    $entry = New-Object KeePassLib.PwEntry($true, $true)
    $entry.Strings.Set('Title', (New-Object KeePassLib.Security.ProtectedString($false, "KeePass 2.62 $omega fixture")))
    $entry.Strings.Set('UserName', (New-Object KeePassLib.Security.ProtectedString($false, 'synthetic-user')))
    $entry.Strings.Set('Password', (New-Object KeePassLib.Security.ProtectedString($true, 'synthetic-password-2.62')))
    $entry.Strings.Set('URL', (New-Object KeePassLib.Security.ProtectedString($false, 'https://example.invalid/keepass-2.62')))
    $entry.Strings.Set('TimeOtp-Secret-Base32', (New-Object KeePassLib.Security.ProtectedString($true, 'GEZDGNBVGY3TQOJQGEZDGNBVGY3TQOJQ')))
    $entry.Strings.Set('TimeOtp-Period', (New-Object KeePassLib.Security.ProtectedString($false, '30')))
    $entry.Strings.Set('TimeOtp-Length', (New-Object KeePassLib.Security.ProtectedString($false, '6')))
    $entry.Strings.Set('TimeOtp-Algorithm', (New-Object KeePassLib.Security.ProtectedString($false, 'HMAC-SHA-1')))
    $reference = "{REF:U@T:KeePass 2.62 $omega fixture}"
    $entry.Strings.Set('reference-template', (New-Object KeePassLib.Security.ProtectedString($false, $reference)))
    $notes = if ($FormatVersion -eq '3.1') { 'Synthetic independent KDBX 3.1 producer fixture' } else { 'Synthetic independent KDBX 4.0 producer fixture' }
    $entry.Strings.Set('Notes', (New-Object KeePassLib.Security.ProtectedString($false, $notes)))
    $entry.Tags.Add('synthetic')
    $entry.AutoType.Enabled = $true
    $entry.AutoType.DefaultSequence = '{USERNAME}{TAB}{PASSWORD}{ENTER}'
    $entry.AutoType.Add((New-Object KeePassLib.Collections.AutoTypeAssociation('KeePass synthetic window', '{USERNAME}{TAB}{PASSWORD}{ENTER}')))
    $database.DeletedObjects.Add([KeePassLib.PwDeletedObject]::new([KeePassLib.PwUuid]::new($true), [DateTime]::UtcNow))
    if ($FormatVersion -eq '4.0' -or $IncludeRichPayload) {
        $entry.Binaries.Set('synthetic-fixture.txt', (New-Object KeePassLib.Security.ProtectedBinary($true,
            [Text.Encoding]::UTF8.GetBytes('Synthetic attachment payload only.'))))
        $history = $entry.CloneDeep()
        $history.Strings.Set('Notes', (New-Object KeePassLib.Security.ProtectedString($false, "$notes historical revision")))
        $entry.History.Add($history)
    }
    $group.AddEntry($entry, $true)
    if ($FormatVersion -eq '3.1') {
        $aes = New-Object KeePassLib.Cryptography.KeyDerivation.AesKdf
        $database.KdfParameters = $aes.GetDefaultParameters()
        $writer = New-Object KeePassLib.Serialization.KdbxFile($database)
        $writer.GetType().GetProperty('ForceVersion', [Reflection.BindingFlags]'Public,NonPublic,Instance').SetValue(
            $writer, [uint32]196609, $null)
        $stream = [IO.File]::Create($output)
        try {
            $writer.Save($stream, $database.RootGroup, [KeePassLib.Serialization.KdbxFormat]::Default, $null)
        }
        finally {
            $stream.Dispose()
        }
    }
    else {
        $database.Save($null)
    }
}
finally {
    $database.Close()
}

$bytes = [IO.File]::ReadAllBytes($output)
[pscustomobject]@{
    Path = $output
    Length = $bytes.Length
    Major = [BitConverter]::ToUInt32($bytes, 8) -shr 16
    Minor = [BitConverter]::ToUInt32($bytes, 8) -band 0xFFFF
    SHA256 = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash
}
