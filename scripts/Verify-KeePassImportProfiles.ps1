param([Parameter(Mandatory)][string]$KeePassExePath, [string]$ExpectedVersion = '2.61.1.0')

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $KeePassExePath).ProviderPath
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion
if ($version -ne $ExpectedVersion) { throw "Expected KeePass $ExpectedVersion, received $version." }
$assembly = [Reflection.Assembly]::LoadFrom($exe)
$fixtures = Join-Path (Split-Path $PSScriptRoot -Parent) 'SQLitePass.Tests/Fixtures/keepass-profiles'
$manifest = Get-Content -LiteralPath (Join-Path $fixtures 'manifest.json') -Raw | ConvertFrom-Json
foreach ($fixture in $manifest) {
    $type = $assembly.GetType("KeePass.DataExchange.Formats.$($fixture.provider)", $true)
    $provider = [Activator]::CreateInstance($type, $true)
    $database = New-Object KeePassLib.PwDatabase
    $key = New-Object KeePassLib.Keys.CompositeKey
    $key.AddUserKey((New-Object KeePassLib.Keys.KcpPassword('synthetic adapter verification only')))
    $connection = [KeePassLib.Serialization.IOConnectionInfo]::FromPath((Join-Path ([IO.Path]::GetTempPath()) 'unused-synthetic.kdbx'))
    $database.New($connection, $key)
    try {
        if ($fixture.format -eq 'SafeWalletXml') {
            # KeePass reads this legacy format as UTF-16. Fixtures remain reviewable UTF-8.
            $text = [IO.File]::ReadAllText((Join-Path $fixtures $fixture.file))
            $encoding = [Text.Encoding]::Unicode
            $input = New-Object IO.MemoryStream(,([byte[]]($encoding.GetPreamble() + $encoding.GetBytes($text))))
        }
        else { $input = [IO.File]::OpenRead((Join-Path $fixtures $fixture.file)) }
        try { $provider.Import($database, $input, $null) } finally { $input.Dispose() }
        $entries = @($database.RootGroup.GetEntries($true))
        if ($entries.Count -ne 1) { throw "Unexpected entry count for $($fixture.provider)." }
        if ($fixture.format -ne 'PasswordExporterXml' -and $entries[0].Strings.ReadSafe('Title') -ne 'Portal') {
            throw "Unexpected title for $($fixture.provider)."
        }
        if ($fixture.format -ne 'DesktopKnoxXml' -and
            ($entries[0].Strings.ReadSafe('UserName') -ne 'synthetic-user' -or
             $entries[0].Strings.ReadSafe('Password') -ne 'synthetic-pass')) {
            throw "Unexpected credential mapping for $($fixture.provider)."
        }
        Write-Output "KeePass $version verified $($fixture.provider)."
    }
    finally { $database.Close() }
}
