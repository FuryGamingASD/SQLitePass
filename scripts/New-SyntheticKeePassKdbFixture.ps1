param([Parameter(Mandatory)][string]$KeePassExePath, [Parameter(Mandatory)][string]$OutputPath, [switch]$WithMetadata)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $KeePassExePath).ProviderPath
if ([Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion -ne '2.61.1.0') { throw 'Unexpected KeePass version.' }
$assembly = [Reflection.Assembly]::LoadFrom($exe)
$type = $assembly.GetType('KeePass.DataExchange.Formats.KeePassKdb1', $true)
$provider = [Activator]::CreateInstance($type, $true)
$db = New-Object KeePassLib.PwDatabase
$key = New-Object KeePassLib.Keys.CompositeKey
$key.AddUserKey((New-Object KeePassLib.Keys.KcpPassword('synthetic-fixture')))
$connection = [KeePassLib.Serialization.IOConnectionInfo]::FromPath((Join-Path ([IO.Path]::GetTempPath()) 'unused-synthetic.kdb'))
$db.New($connection, $key)
try {
    if ($WithMetadata) {
        $db.DefaultUserName = 'synthetic-default'
        $db.Color = [Drawing.Color]::FromArgb(20, 40, 60)
    }
    $db.RootGroup.Name = 'Root'
    $group = New-Object KeePassLib.PwGroup($true, $true)
    $group.Name = 'Outer'; $group.IsExpanded = $false
    $group.CreationTime = [DateTime]::SpecifyKind([DateTime]'2020-01-02T03:04:05', [DateTimeKind]::Utc)
    $db.RootGroup.AddGroup($group, $true)
    $entry = New-Object KeePassLib.PwEntry($true, $true)
    foreach ($pair in @(@('Title','Portal'), @('UserName','synthetic-user'), @('Password','synthetic-pass'),
                        @('URL','https://example.invalid'), @('Notes','Synthetic note'))) {
        $entry.Strings.Set($pair[0], (New-Object KeePassLib.Security.ProtectedString($true, $pair[1])))
    }
    if ($WithMetadata) {
        $binary = New-Object KeePassLib.Security.ProtectedBinary($true, ([Text.Encoding]::UTF8.GetBytes('synthetic attachment')))
        $entry.Binaries.Set('synthetic.txt', $binary)
    }
    $group.AddEntry($entry, $true)
    $info = New-Object KeePass.DataExchange.PwExportInfo($db.RootGroup, $db)
    $stream = [IO.File]::Create($OutputPath)
    try { if (-not $provider.Export($info, $stream, $null)) { throw 'KDB export failed.' } }
    finally { $stream.Dispose() }
}
finally { $db.Close() }
