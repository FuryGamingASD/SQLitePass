param(
    [Parameter(Mandatory)][string]$KeePassExePath,
    [Parameter(Mandatory)][string]$SourceKdbxPath,
    [Parameter(Mandatory)][string]$OutputPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

# This script can only open the checked-in synthetic KDBX producer fixture.
$expectedSourceHash = 'CCC350E5BB2D7A48F40E6198C5557650E0767B51D6DCAAE131158749AD99FE7F'
$source = (Resolve-Path -LiteralPath $SourceKdbxPath).ProviderPath
$sourceHash = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
if ($sourceHash -ne $expectedSourceHash) { throw 'The source is not the checked-in synthetic fixture.' }

$keepass = (Resolve-Path -LiteralPath $KeePassExePath).ProviderPath
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($keepass).ProductVersion
if ($version -ne '2.61.1.0') { throw "Expected KeePass 2.61.1.0, received $version." }

$output = [IO.Path]::GetFullPath($OutputPath)
if ([string]::Equals($output, $source, [StringComparison]::OrdinalIgnoreCase)) { throw 'The XML destination must differ from the KDBX source.' }
if (Test-Path -LiteralPath $output) { throw 'Refusing to overwrite an existing XML file.' }

[Reflection.Assembly]::LoadFrom($keepass) | Out-Null
$database = New-Object KeePassLib.PwDatabase
$key = New-Object KeePassLib.Keys.CompositeKey
$key.AddUserKey((New-Object KeePassLib.Keys.KcpPassword('synthetic KeePass 2.62 fixture only')))
$created = $false
try {
    $connection = [KeePassLib.Serialization.IOConnectionInfo]::FromPath($source)
    $database.Open($connection, $key, $null)
    $provider = [Activator]::CreateInstance([Reflection.Assembly]::GetAssembly($database.GetType()).GetType('KeePass.DataExchange.Formats.KeePassXml2'), $true)
    $exportInfo = New-Object KeePass.DataExchange.PwExportInfo($database.RootGroup, $database)
    $stream = New-Object IO.FileStream($output, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    $created = $true
    try {
        if (-not $provider.Export($exportInfo, $stream, $null)) { throw 'KeePass XML export failed.' }
    }
    finally { $stream.Dispose() }
}
catch {
    if ($created -and (Test-Path -LiteralPath $output)) { Remove-Item -LiteralPath $output -Force }
    throw
}
finally { $database.Close() }

[pscustomobject]@{
    KeePassVersion = $version
    Path = $output
    Length = (Get-Item -LiteralPath $output).Length
    SHA256 = (Get-FileHash -LiteralPath $output -Algorithm SHA256).Hash
    Warning = 'This plaintext test fixture contains only synthetic data.'
}
