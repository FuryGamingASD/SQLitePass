[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$KeePassExePath,
    [Parameter(Mandatory)][string]$ExpectedVersion,
    [Parameter(Mandatory)][string]$VerifierPath,
    [Parameter(Mandatory)][string]$OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop') { throw 'Use Windows PowerShell 5.1.' }
$verifier = (Resolve-Path -LiteralPath $VerifierPath).ProviderPath
$exe = (Resolve-Path -LiteralPath $KeePassExePath).ProviderPath
$assembly = [Reflection.Assembly]::LoadFrom($exe)
if ($assembly.Location -ne $exe -or $assembly.GetName().Version.ToString() -ne $ExpectedVersion) {
    throw 'Unexpected KeePass assembly. Start a clean process for each version.'
}
$dir = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
# The runner can supply an encoding with a BOM. Console.ReadLine must see the
# same ASCII characters as the in-process KeePassLib key constructor.
$OutputEncoding = [Text.UTF8Encoding]::new($false)
$password = [Guid]::NewGuid().ToString('N')

foreach ($profile in '3.1', '4.0', '4.1') {
    $source = Join-Path $dir "input-$profile.kdbx"
    $copy = Join-Path $dir "saved-$profile.kdbx"
    $options = @('--templates', '--interop-payload', '--ordered-override')
    if ($profile -eq '3.1') { $options += '--kdbx31' }
    if ($profile -eq '4.0') { $options += '--kdbx40' }
    $password | & dotnet $verifier create-export (Join-Path $dir "source-$profile.kpd") $source @options | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "Cannot create synthetic $profile export." }

    $header = [IO.File]::ReadAllBytes($source)
    $version = '{0}.{1}' -f [BitConverter]::ToUInt16($header, 10), [BitConverter]::ToUInt16($header, 8)
    if ($version -ne $profile) { throw "Incorrect source profile for $profile." }

    $db = [KeePassLib.PwDatabase]::new()
    try {
        $key = [KeePassLib.Keys.CompositeKey]::new()
        $key.AddUserKey([KeePassLib.Keys.KcpPassword]::new($password))
        $db.Open([KeePassLib.Serialization.IOConnectionInfo]::FromPath($source), $key, $null)
        $groups = @($db.RootGroup.Groups | Where-Object { $_.Name -ceq 'General' })
        if ($groups.Count -ne 1) { throw 'Missing or ambiguous source group.' }
        $entries = @($groups[0].Entries)
        $titles = @($entries | ForEach-Object { $_.Strings.ReadSafe('Title') })
        if ($entries.Count -ne 3 -or $titles[0] -cne 'Synthetic first sibling' -or
            $titles[1] -cne 'SQLitePass interop fixture' -or $titles[2] -cne 'Synthetic last sibling' -or
            $entries[1].OverrideUrl -cne 'https://example.invalid/synthetic/{URL:HOST}' -or
            $entries[1].Strings.ReadSafe('URL') -cne 'https://example.invalid/sqlitepass-interop') {
            throw "Unexpected order or override in KeePassLib for $profile."
        }

        $stream = [IO.File]::Open($copy, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            $writer = [KeePassLib.Serialization.KdbxFile]::new($db)
            $writer.Save($stream, $null, [KeePassLib.Serialization.KdbxFormat]::Default, $null)
        }
        finally { $stream.Dispose() }
    }
    finally { $db.Close() }

    $output = @($password | & dotnet $verifier verify-ordered-override $copy (Join-Path $dir "reimport-$profile.kpd"))
    if ($LASTEXITCODE -ne 0) { throw "Core reimport failed for $profile." }
    $result = $output -join [Environment]::NewLine | ConvertFrom-Json
    if ($result.OrderAndOverrideVerified -ne $true) { throw 'Core verification was inconclusive.' }
    [pscustomobject]@{
        KeePassVersion = $ExpectedVersion
        SourceProfile = $profile
        SavedProfile = $result.Profile
        InputSha256 = (Get-FileHash -LiteralPath $source).Hash
        SavedSha256 = (Get-FileHash -LiteralPath $copy).Hash
        CoreReimport = $true
        GuiObserved = $false
    }
}
