[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$KeePassExePath,
    [Parameter(Mandatory)][string]$OutputPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# Only extend the checked-in synthetic KeePass 2.62 database.
$source = Join-Path $PSScriptRoot 'real-keepass-2.62-fixture.kdbx'
if ((Get-FileHash -LiteralPath $source).Hash -ne 'B77DE8F32998CE628C9B9C571F3F7149439E23A06121E438AA8539387AC20426') {
    throw 'Unexpected source fixture.'
}
$destination = [IO.Path]::GetFullPath($OutputPath)
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $KeePassExePath).ProviderPath)
$key = New-Object KeePassLib.Keys.CompositeKey
$key.AddUserKey((New-Object KeePassLib.Keys.KcpPassword('synthetic KeePass 2.62 fixture only')))
$database = New-Object KeePassLib.PwDatabase
try {
    $database.Open([KeePassLib.Serialization.IOConnectionInfo]::FromPath($source), $key, $null)
    $group = $database.RootGroup.Groups.GetAt(0)
    $entry = $group.Entries.GetAt(0)
    $group.Tags.Add('fixture-group')
    $group.IsExpanded = $false
    $png = [Convert]::FromBase64String('iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNk+A8AAQUBAScY42YAAAAASUVORK5CYII=')
    $icon = [KeePassLib.PwCustomIcon]::new([KeePassLib.PwUuid]::new($true), $png)
    $icon.Name = 'Synthetic pixel'
    $database.CustomIcons.Add($icon)
    $entry.CustomIconUuid = $icon.Uuid
    $group.CustomIconUuid = $icon.Uuid

    $writer = New-Object KeePassLib.Serialization.KdbxFile($database)
    $stream = [IO.File]::Open($destination, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try { $writer.Save($stream, $database.RootGroup, [KeePassLib.Serialization.KdbxFormat]::Default, $null) }
    finally { $stream.Dispose() }
}
finally { $database.Close() }

if ([BitConverter]::ToUInt32([IO.File]::ReadAllBytes($destination), 8) -ne 0x00040001) {
    throw 'KeePass did not produce KDBX 4.1.'
}
[pscustomobject]@{
    Producer = $assembly.GetName().Version.ToString()
    SHA256 = (Get-FileHash -LiteralPath $destination).Hash
}
