[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$KeePassExePath,
    [Parameter(Mandatory)][string]$ExpectedVersion,
    [Parameter(Mandatory)][string]$VerifierPath,
    [Parameter(Mandatory)][string]$OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7 -or !$IsWindows) { throw 'Use PowerShell 7 on Windows.' }
$verifier = (Resolve-Path -LiteralPath $VerifierPath).ProviderPath
$exe = (Resolve-Path -LiteralPath $KeePassExePath).ProviderPath
$dir = (New-Item -ItemType Directory -Path $OutputDirectory).FullName
# KeePassLib uses .NET Framework APIs unavailable in PowerShell Core. Isolate
# each assembly in a new directory and process, without writing into its install.
$library = Join-Path $dir 'KeePass.exe'
Copy-Item -LiteralPath $exe -Destination $library
$probe = Join-Path $dir 'KeePassOrderedOverrideProbe.exe'
$compiler = Join-Path $env:windir 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler /nologo /warnaserror "/r:$library" "/out:$probe" (Join-Path $PSScriptRoot 'KeePassOrderedOverrideProbe.cs')
if ($LASTEXITCODE -ne 0) { throw 'Cannot compile the KeePassLib probe.' }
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

    $password | & $probe $ExpectedVersion $source $copy
    if ($LASTEXITCODE -ne 0) { throw "KeePassLib verification failed for $profile." }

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
