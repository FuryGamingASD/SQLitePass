param([Parameter(Mandatory)][string]$KeePassExePath, [string]$ExpectedVersion = '2.61.1.0')

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $KeePassExePath).ProviderPath
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion
if ($version -ne $ExpectedVersion) { throw "Expected KeePass $ExpectedVersion, received $version." }
$assembly = [Reflection.Assembly]::LoadFrom($exe)
$fixtures = Join-Path (Split-Path $PSScriptRoot -Parent) 'SQLitePass.Tests/Fixtures/keepass-profiles'
$manifest = Get-Content -LiteralPath (Join-Path $fixtures 'manifest.json') -Raw | ConvertFrom-Json
$manifest += [pscustomobject]@{ format = 'KeePassKdb'; provider = 'KeePassKdb1'; file = 'KeePassKdb1Metadata.kdb' }
foreach ($fixture in $manifest) {
    $type = $assembly.GetType("KeePass.DataExchange.Formats.$($fixture.provider)", $true)
    $provider = [Activator]::CreateInstance($type, $true)
    $database = New-Object KeePassLib.PwDatabase
    $key = New-Object KeePassLib.Keys.CompositeKey
    $password = if ($fixture.format -eq 'KeePassKdb') { 'synthetic-fixture' } else { 'synthetic adapter verification only' }
    $key.AddUserKey((New-Object KeePassLib.Keys.KcpPassword($password)))
    $connection = [KeePassLib.Serialization.IOConnectionInfo]::FromPath((Join-Path ([IO.Path]::GetTempPath()) 'unused-synthetic.kdbx'))
    $database.New($connection, $key)
    try {
        if ($fixture.format -in @('SafeWalletXml', 'RoboFormHtml')) {
            # KeePass reads this legacy format as UTF-16. Fixtures remain reviewable UTF-8.
            $text = [IO.File]::ReadAllText((Join-Path $fixtures $fixture.file))
            $encoding = [Text.Encoding]::Unicode
            $input = New-Object IO.MemoryStream(,([byte[]]($encoding.GetPreamble() + $encoding.GetBytes($text))))
        }
        else { $input = [IO.File]::OpenRead((Join-Path $fixtures $fixture.file)) }
        try {
            if ($fixture.format -eq 'PasswordPrompterDat') {
                $reader = New-Object IO.BinaryReader($input)
                $method = $type.GetMethod('Import', [Reflection.BindingFlags]'NonPublic,Instance', $null,
                    [Type[]]@([KeePassLib.PwDatabase], [IO.BinaryReader], [byte[]]), $null)
                                $arguments = New-Object object[] 3
                $arguments[0] = $database.PSObject.BaseObject
                $arguments[1] = $reader.PSObject.BaseObject
                $arguments[2] = [Text.Encoding]::ASCII.GetBytes('synthetic-fixture')
                $null = $method.Invoke($provider.PSObject.BaseObject, $arguments)
            }
            else { $provider.Import($database, $input, $null) }
        } finally { $input.Dispose() }
        $entries = @($database.RootGroup.GetEntries($true))
        if ($entries.Count -ne 1) { throw "Unexpected entry count for $($fixture.provider)." }
        if ($fixture.format -ne 'PasswordExporterXml' -and $entries[0].Strings.ReadSafe('Title') -ne 'Portal') {
            throw "Unexpected title for $($fixture.provider)."
        }
        if ($fixture.format -notin @('DesktopKnoxXml', 'SecurityTxt', 'MozillaBookmarksHtml') -and
            ($entries[0].Strings.ReadSafe('UserName') -ne 'synthetic-user' -or
             $entries[0].Strings.ReadSafe('Password') -ne 'synthetic-pass')) {
            throw "Unexpected credential mapping for $($fixture.provider)."
        }
        if ($fixture.file -eq 'KeePassKdb1Metadata.kdb' -and
            ($database.DefaultUserName -ne 'synthetic-default' -or
             $entries[0].Binaries.Get('synthetic.txt') -eq $null)) {
            throw 'Unexpected KDB metadata or attachment mapping.'
        }
        Write-Output "KeePass $version verified $($fixture.provider)."

    }
    finally { $database.Close() }
}
