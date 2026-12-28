param(
    [Parameter(Mandatory)][string]$KeePassExePath,
    [string]$ExpectedVersion = '2.61.1.0'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).ProviderPath
$exe = (Resolve-Path -LiteralPath $KeePassExePath).ProviderPath
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo($exe).ProductVersion
if ($version -ne $ExpectedVersion) { throw "Expected KeePass $ExpectedVersion, received $version." }
$directory = Join-Path ([IO.Path]::GetTempPath()) ('sqlitepass-xml-interop-' + [Guid]::NewGuid().ToString('N'))
[IO.Directory]::CreateDirectory($directory) | Out-Null
try {
    & dotnet run --project (Join-Path $root 'SQLitePass.InteropVerifier') --no-restore -- create-xml-fixtures $directory
    if ($LASTEXITCODE -ne 0) { throw 'Synthetic fixture creation failed.' }
    $assembly = [Reflection.Assembly]::LoadFrom($exe)
    foreach ($profile in @('xml1', 'xml2')) {
        $database = New-Object KeePassLib.PwDatabase
        $key = New-Object KeePassLib.Keys.CompositeKey
        $key.AddUserKey((New-Object KeePassLib.Keys.KcpPassword('synthetic XML verification only')))
        $connection = [KeePassLib.Serialization.IOConnectionInfo]::FromPath((Join-Path $directory 'unused.kdbx'))
        $database.New($connection, $key)
        try {
            $typeName = if ($profile -eq 'xml1') { 'KeePass.DataExchange.Formats.KeePassXml1' } else { 'KeePass.DataExchange.Formats.KeePassXml2' }
            $provider = [Activator]::CreateInstance($assembly.GetType($typeName), $true)
            $input = [IO.File]::OpenRead((Join-Path $directory ($profile + '.xml')))
            try { $provider.Import($database, $input, $null) } finally { $input.Dispose() }
            $entry = @($database.RootGroup.GetEntries($true) | Where-Object { $_.Strings.ReadSafe('Title') -eq 'Synthetic XML entry' })
            if ($entry.Count -ne 1 -or $entry[0].Strings.ReadSafe('UserName') -ne 'synthetic-user' -or
                $entry[0].Strings.ReadSafe('Password') -ne 'synthetic-password' -or
                $entry[0].Strings.ReadSafe('URL') -ne 'https://example.invalid' -or
                $entry[0].Strings.ReadSafe('Notes') -ne 'Synthetic XML notes') {
                throw "KeePass did not import the expected synthetic $profile fields."
            }
            $exporter = [Activator]::CreateInstance($assembly.GetType('KeePass.DataExchange.Formats.KeePassXml2'), $true)
            $info = New-Object KeePass.DataExchange.PwExportInfo($database.RootGroup, $database)
            $outputPath = Join-Path $directory ($profile + '-keepass.xml')
            $output = [IO.File]::Create($outputPath)
            try { if (-not $exporter.Export($info, $output, $null)) { throw 'KeePass XML export failed.' } }
            finally { $output.Dispose() }
            # KeePass XML 1.x cannot represent tags, so verify common fields after conversion.
            $verifyFormat = if ($profile -eq 'xml1') { 'xml2-no-tags' } else { 'xml2' }
            & dotnet run --project (Join-Path $root 'SQLitePass.InteropVerifier') --no-restore -- verify-xml-fixture $verifyFormat $outputPath
            if ($LASTEXITCODE -ne 0) { throw "SQLitePass verification failed for $profile." }
            Write-Output "KeePass $version verified $profile synthetic fields."
        }
        finally { $database.Close() }
    }
}
finally {
    foreach ($name in @('synthetic.kpd','synthetic.kpd.lock','synthetic.kpd-wal','synthetic.kpd-shm','xml1.xml','xml2.xml','xml1-keepass.xml','xml2-keepass.xml','unused.kdbx')) {
        $path = Join-Path $directory $name
        if (Test-Path -LiteralPath $path -PathType Leaf) { Remove-Item -LiteralPath $path -Force }
    }
    if ((Get-ChildItem -LiteralPath $directory -Force | Measure-Object).Count -eq 0) {
        [IO.Directory]::Delete($directory)
    }
}
