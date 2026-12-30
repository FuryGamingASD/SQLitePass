param([ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).ProviderPath
Push-Location -LiteralPath $root
try {
    $sharedVersion = & dotnet msbuild SQLitePass.Desktop/SQLitePass.Desktop.csproj -nologo -getProperty:Version
    if ($LASTEXITCODE -ne 0 -or $sharedVersion -notmatch '^\d+\.\d+\.\d+$') { throw 'Cannot resolve the shared application version.' }
    if ($Version -and $Version -cne $sharedVersion) { throw 'The requested version differs from Directory.Build.props.' }

    & (Join-Path $PSScriptRoot 'Test-ReleasePublication.ps1')
    New-Item -ItemType Directory -Path 'artifacts/verification' -Force | Out-Null
    dotnet restore SQLitePass.slnx --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'Locked restore failed.' }
    dotnet build SQLitePass.slnx -c Release --no-restore --warnaserror
    if ($LASTEXITCODE -ne 0) { throw 'Shared application build failed.' }
    & (Join-Path $PSScriptRoot 'Invoke-CoreTests.ps1')

    $testHost = Join-Path $root 'SQLitePass.TestHost/bin/Release/net10.0/SQLitePass.TestHost.dll'
    if (-not (Test-Path -LiteralPath $testHost -PathType Leaf)) { throw 'The synthetic storage benchmark host was not built.' }
    $benchmarkDirectory = Join-Path $root 'artifacts/verification/storage-benchmark'
    New-Item -ItemType Directory -Path $benchmarkDirectory -Force | Out-Null
    foreach ($profile in @(
        @{ Name = 'ordinary-attachment-history'; Argument = '--benchmark'; ExpectedEntries = 96 },
        @{ Name = 'large-entry-count'; Argument = '--benchmark-many'; ExpectedEntries = 10000 }
    )) {
        $benchmarkLines = @(& dotnet $testHost $profile.Argument)
        if ($LASTEXITCODE -ne 0) { throw "The synthetic $($profile.Name) storage benchmark failed." }
        $benchmarkJson = $benchmarkLines -join [Environment]::NewLine
        $benchmark = $benchmarkJson | ConvertFrom-Json
        if ($benchmark.SyntheticOnly -ne $true -or $benchmark.Fixture.EntryCount -ne $profile.ExpectedEntries -or
            $benchmark.Full.Entries -ne $profile.ExpectedEntries -or $benchmark.ReopenedEntryCount -ne $profile.ExpectedEntries -or
            $benchmark.Cancellation.CancelledAfterFirstRead -ne $true -or $benchmark.Cancellation.VaultRemainedReadable -ne $true) {
            throw "The synthetic $($profile.Name) benchmark did not preserve its fixture and cancellation checks."
        }
        $benchmarkPath = Join-Path $benchmarkDirectory "$($profile.Name).json"
        [System.IO.File]::WriteAllText($benchmarkPath, $benchmarkJson + [Environment]::NewLine, [System.Text.UTF8Encoding]::new($false))
        Write-Output "Verified synthetic storage benchmark $($profile.Name) with $($profile.ExpectedEntries) entries."
    }

    $cliRuntime = if ($IsWindows) { 'win-x64' } else { 'linux-x64' }
    $cliOutput = Join-Path $root "artifacts/verification/cli-package-$cliRuntime"
    dotnet publish 'SQLitePass.Cli/SQLitePass.Cli.csproj' -c Release -r $cliRuntime `
        --self-contained true --no-restore -o $cliOutput -warnaserror
    if ($LASTEXITCODE -ne 0) { throw 'The self-contained CLI could not be published.' }
    $cliExecutable = Join-Path $cliOutput $(if ($IsWindows) { 'SQLitePass.Cli.exe' } else { 'SQLitePass.Cli' })
    if (-not (Test-Path -LiteralPath $cliExecutable -PathType Leaf)) { throw 'The published CLI apphost is missing.' }
    $cliVersionOutput = & $cliExecutable --version
    if ($LASTEXITCODE -ne 0) { throw 'The published CLI could not report its version.' }
    $cliVersion = $cliVersionOutput | ConvertFrom-Json
    if ($cliVersion.version -cne $sharedVersion) { throw 'The published CLI version differs from the shared application.' }

    $extensionRuntime = if ($IsWindows) { 'win-x64' } else { 'linux-x64' }
    $extensionOutput = Join-Path $root "artifacts/verification/extension-sandbox-$extensionRuntime"
    dotnet publish 'SQLitePass.Extension.SampleClient/SQLitePass.Extension.SampleClient.csproj' -c Release `
        -r $extensionRuntime --self-contained true --no-restore -o $extensionOutput -warnaserror
    if ($LASTEXITCODE -ne 0) { throw 'The self-contained extension sample could not be published.' }
    $extensionClient = Join-Path $extensionOutput $(if ($IsWindows) { 'SQLitePass.Extension.SampleClient.exe' } else { 'SQLitePass.Extension.SampleClient' })
    $extensionVerifier = Join-Path $root 'SQLitePass.Extension.Verification/bin/Release/net10.0/SQLitePass.Extension.Verification.dll'
    if (-not (Test-Path -LiteralPath $extensionClient -PathType Leaf) -or -not (Test-Path -LiteralPath $extensionVerifier -PathType Leaf)) {
        throw 'The extension sandbox verifier or published sample was not produced.'
    }
    dotnet $extensionVerifier $extensionClient
    if ($LASTEXITCODE -ne 0) { throw 'The extension client sandbox verification failed.' }

    $nodeVersion = & node --version
    if ($LASTEXITCODE -ne 0 -or $nodeVersion -notmatch '^v(?<major>\d+)\.' -or [int]$Matches.major -lt 18) {
        throw 'Node.js 18 or later is required for browser-extension tests.'
    }
    $extensionTests = @(Get-ChildItem -LiteralPath 'browser/extension/test' -Filter '*.test.js' -File | ForEach-Object FullName)
    if ($extensionTests.Count -eq 0) { throw 'Browser extension tests were not found.' }
    & node --test @extensionTests
    if ($LASTEXITCODE -ne 0) { throw 'Browser extension tests failed.' }

    $auditPath = Join-Path $root 'artifacts/verification/ci-nuget-vulnerabilities.json'
    dotnet list SQLitePass.slnx package --vulnerable --include-transitive --format json --no-restore > $auditPath
    if ($LASTEXITCODE -ne 0) { throw 'NuGet vulnerability query failed.' }
    $audit = Get-Content -LiteralPath $auditPath -Raw | ConvertFrom-Json -AsHashtable
    if ($audit.ContainsKey('problems') -and $audit.problems.Count -gt 0) { throw 'NuGet audit reported problems.' }
    foreach ($project in $audit.projects) {
        if (-not $project.ContainsKey('frameworks')) { continue }
        foreach ($framework in $project.frameworks) {
            foreach ($kind in @('topLevelPackages', 'transitivePackages')) {
                if (-not $framework.ContainsKey($kind)) { continue }
                foreach ($package in $framework[$kind]) {
                    if ($package.ContainsKey('vulnerabilities') -and $package.vulnerabilities.Count -gt 0) {
                        throw "Known vulnerabilities reported for $($package.id)."
                    }
                }
            }
        }
    }
    $solution = [xml](Get-Content -LiteralPath (Join-Path $root 'SQLitePass.slnx') -Raw)
    $expected = @($solution.SelectNodes('//Project[@Path]') | ForEach-Object { [IO.Path]::GetFullPath($_.Path, $root) })
    $scanned = @($audit.projects | ForEach-Object { [IO.Path]::GetFullPath($_.path, $root) })
    if (@(Compare-Object $expected $scanned).Count -ne 0) { throw 'NuGet audit did not cover every shared solution project.' }
    Write-Output "Verified the shared Avalonia application $sharedVersion and the self-contained CLI package for $cliRuntime. Desktop native packaging runs in each platform job."
} finally { Pop-Location }
