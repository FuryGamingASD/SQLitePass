param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+-[a-f0-9]{32}$')]
    [string]$BuildId,
    [string]$TestResults = 'editing-tests.trx',
    [string]$UiResultsDirectory = 'ui-editing',
    [string]$VulnerabilityResults = 'editing-nuget-vulnerabilities.json',
      # Keep aligned with the regression suite; the exact count also detects test discovery drift.
      # The master-key policy batch adds KeePass boolean serialization coverage.
      # Argon2 compatibility adds v1.0/v1.3 import-export cases for both KDF types.
      # Multi-vault sessions add lease, duplicate-file, copy-isolation, Auto-Type aggregation and clipboard-owner checks.
      # Newly-created leases also bind the physical file identity after creation.
      # External-change handling adds session attribution, dirty-editor, integrity and replaced-file checks.
      # Phase 4 reliability adds merge-audit rekey, bidirectional nested recycle conflicts, re-decisions and WebDAV GET/HEAD binding.
      # WebDAV adds 12 provider cases and one Avalonia login/transfer action test.
      # Phase 5.2 adds bounded trigger service and rule-manager regressions.
      # Phase 5 review corrections add six CLI and trigger regression cases.
      # Phase 6.2 adds before/after-commit process interruption and a blocked WAL checkpoint interruption case.
      # Phase 6.3 adds three KDBX profile round-trip cases, DeletedObjects schema compatibility and producer OTP checks.
      # The external KeePass interop verifier is a manual boundary harness and is intentionally not part of this test count.
      # Phase 6.5 search adds bounded XPath field-selection and sensitive search-projection regressions.
      # Phase 6.5 clipboard adds revision-checked custom-field name/value projection and dialog regressions.
      # Phase 6.5 generator adds shared bounded previews and WPF-derived profile coverage.
      # Phase 6.5 browser/URL and KeePass CSV export add URL and standard-header regressions.
      # Active-tab direct-fill lifecycle adds 39 Node cases; the xUnit count remains 1,155.
      # Phase 6 review diagnostics extend existing process-boundary recovery tests without changing the test count.
      # WPF attachment lifecycle remains in UI Verification and does not change the xUnit count.
      # WPF browser-pipe startup lifecycle remains in UI Verification and does not change the xUnit count.
      # Native Auto-Type peer readiness and clipboard restoration remain in the isolated desktop verifier, not the xUnit count.
      # Full authenticated-document XPath adds sibling, Format 2 compatibility and KDBX/XML ordering regressions.
      # Review311 adds eight independent mixed-order regression cases and the permanent batch suite adds four more.
      # Browser extension manifest coverage lives in the separate Node suite.
      # KeePass API interoperability runs separately from the xUnit count.
      [ValidateRange(1, 100000)][int]$ExpectedTests = 1192,
    [ValidateRange(1, 100000)][int]$ExpectedUiCases = 1860,
    [ValidateRange(1, 100000)][int]$ExpectedContrastPairs = 105
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).ProviderPath
$output = Join-Path $root 'artifacts\verification'
$release = Join-Path $root "artifacts\releases\$BuildId"
$publish = Join-Path $root "artifacts\publish\$BuildId"
$checksums = @(Get-Content (Join-Path $release 'checksums.json') -Raw | ConvertFrom-Json)
foreach ($checksum in $checksums) {
    if ((Get-FileHash -LiteralPath (Join-Path $release $checksum.File) -Algorithm SHA256).Hash -ne $checksum.Hash) { throw "Checksum mismatch: $($checksum.File)" }
}
$archive = [IO.Compression.ZipFile]::OpenRead((Join-Path $release 'SQLitePass-win-Portable.zip'))
function Read-PackageText([string]$Name) {
    $entries = @($archive.Entries | Where-Object Name -eq $Name)
    if ($entries.Count -ne 1) { throw "Expected exactly one package file: $Name" }
    $reader = [IO.StreamReader]::new($entries[0].Open())
    try { return $reader.ReadToEnd() } finally { $reader.Dispose() }
}
try {
    foreach ($file in @('SQLitePass.exe','SQLitePass.dll','SQLitePass.Core.dll','LICENSE','SECURITY.md','THIRD_PARTY_NOTICES.md','e_sqlite3.dll','coreclr.dll','dependency-metadata.json','Konscious-LICENSE.txt','Velopack-LICENSE.txt','Hardcodet.NotifyIcon.Wpf-LICENSE.txt','Apache-2.0.txt','Microsoft-EFCore-LICENSE.txt','LICENSE-SOURCES.md')) {
        if (-not @($archive.Entries | Where-Object Name -eq $file).Count) { throw "Missing shipped file: $file" }
    }
    if ($archive.Entries.FullName -match 'SQLitePass\.(Tests|TestHost|UI\.Verification)|xunit|testhost\.dll|coverlet') { throw 'Test components must not be shipped.' }
    $runtime = Read-PackageText 'SQLitePass.runtimeconfig.json' | ConvertFrom-Json
    foreach ($framework in $runtime.runtimeOptions.includedFrameworks) { if ($framework.version -ne '10.0.15') { throw 'Unexpected bundled runtime.' } }
    $dependencies = Read-PackageText 'SQLitePass.deps.json' | ConvertFrom-Json -AsHashtable
    $licenses = @(Read-PackageText 'dependency-metadata.json' | ConvertFrom-Json)
    $packageNames = @($dependencies.libraries.Keys | Where-Object { $dependencies.libraries[$_].type -eq 'package' -and $_ -notmatch '^Microsoft\.(NETCore|WindowsDesktop)\.App\.Runtime\.' })
    $licenseNames = @($licenses | ForEach-Object { $_.Package + '/' + $_.Version })
    if (@(Compare-Object ($packageNames | Sort-Object) ($licenseNames | Sort-Object)).Count -ne 0) { throw 'License inventory differs from shipped application packages.' }
    if (@($licenses | Where-Object { [string]::IsNullOrWhiteSpace($_.License) -or [string]::IsNullOrWhiteSpace($_.Copyright) }).Count -ne 0) { throw 'A package license/copyright declaration is missing.' }
    $entryCount = $archive.Entries.Count
} finally { $archive.Dispose() }
$version = [Reflection.AssemblyName]::GetAssemblyName((Join-Path $publish 'SQLitePass.dll')).Version.ToString()
$releaseVersion = ($BuildId -split '-', 2)[0]
$expectedAssemblyVersion = "$releaseVersion.0"
if ($version -ne $expectedAssemblyVersion) { throw 'Unexpected application assembly version.' }
$scan = Get-Content (Join-Path $output $VulnerabilityResults) -Raw | ConvertFrom-Json -AsHashtable
if ($scan.ContainsKey('problems') -and $scan.problems.Count -gt 0) { throw 'Vulnerability scan failed.' }
$vulnerabilities = 0
foreach ($project in $scan.projects) {
    if (-not $project.ContainsKey('frameworks')) { continue }
    foreach ($framework in $project.frameworks) {
        foreach ($kind in @('topLevelPackages','transitivePackages')) {
            if (-not $framework.ContainsKey($kind)) { continue }
            foreach ($package in $framework[$kind]) { if ($package.ContainsKey('vulnerabilities')) { $vulnerabilities += $package.vulnerabilities.Count } }
        }
    }
}
$solution = [xml](Get-Content -LiteralPath (Join-Path $root 'SQLitePass.LegacyWpf.slnx') -Raw)
$expectedProjects = @($solution.SelectNodes('//Project[@Path]') | ForEach-Object { [IO.Path]::GetFullPath($_.Path, $root) })
$scannedProjects = @($scan.projects | ForEach-Object { [IO.Path]::GetFullPath($_.path, $root) })
if ($vulnerabilities -ne 0 -or @((Compare-Object $expectedProjects $scannedProjects)).Count -ne 0) {
    throw 'Unexpected vulnerability scan result.'
}
[xml]$trx = Get-Content (Join-Path $output $TestResults) -Raw
$counters = $trx.TestRun.ResultSummary.Counters
if ([int]$counters.total -ne $ExpectedTests -or [int]$counters.passed -ne $ExpectedTests -or [int]$counters.failed -ne 0) { throw 'Unexpected regression suite result.' }
$uiOutput = Join-Path $output $UiResultsDirectory
$ui = Get-Content (Join-Path $uiOutput 'ui-render-results.json') -Raw | ConvertFrom-Json
$session = Get-Content (Join-Path $uiOutput 'session-lock-results.json') -Raw | ConvertFrom-Json
$editor = Get-Content (Join-Path $uiOutput 'editor-results.json') -Raw | ConvertFrom-Json
$browserLock = Get-Content (Join-Path $uiOutput 'browser-lock-results.json') -Raw | ConvertFrom-Json
$urlOverride = Get-Content (Join-Path $uiOutput 'url-override-results.json') -Raw | ConvertFrom-Json
$browserLockPass = $browserLock.SyntheticOnly -and $browserLock.PickerOpenAtLock -and
    $browserLock.PickerClosedByLock -and $browserLock.ConfirmationOpenAtLock -and
    $browserLock.ConfirmationClosedByLock -and $browserLock.NoCredentialFrameReturned -and
    $browserLock.PipeStoppedAfterPickerLock -and $browserLock.PipeStoppedAfterConfirmationLock -and
    $browserLock.BusySingleInstancePipeWasNotReportedStopped -and
    $browserLock.PipeAcceptedAfterControlledReconnect
if (-not $browserLockPass) { throw 'WPF browser-lock lifecycle verification failed.' }
$urlOverridePass = $urlOverride.SyntheticOnly -and $urlOverride.ConfirmedTargetPreviewed -and
    $urlOverride.ConfirmedDialogAccepted -and $urlOverride.CancelledTargetPreviewed -and
    $urlOverride.CancelledDialogRejected -and $urlOverride.ProtectedPreviewAffinityEnabled -and
    $urlOverride.UnprotectedPreviewAffinityDisabled -and $urlOverride.PreviewClearedOnClose
if (-not $urlOverridePass) { throw 'WPF URL override confirmation preview or cleanup verification failed.' }
if ($ui.Cases -ne $ExpectedUiCases -or $ui.WindowsShown -or -not $ui.PagedMainWindowIncluded -or -not $session.EditorCleared -or -not $session.KeyDisposed -or -not $session.OwnedDialogsClosed) { throw 'Unexpected WPF verification result.' }
if (-not $session.MinimizeCancelsAutoType -or -not $session.MinimizeDoesNotLockVault -or -not $session.UnexpectedUiErrorLocksSession) { throw 'Auto-Type minimize or fail-closed session regression failed.' }
if (-not $session.ProviderLoadingTested -or -not $session.UiFiltersTested -or -not $session.RevealsAndFiltersCleared -or
    -not $editor.MonotonicRevealDeadline -or -not $editor.InlineTitleExpiryAndAutoTypeValidation -or -not $editor.BoundHistoryPreparedOnDispatcher) { throw 'Editor/filter/reveal verification failed.' }
$contrasts = @(Get-Content (Join-Path $uiOutput 'theme-contrast-results.json') -Raw | ConvertFrom-Json)
if ($contrasts.Count -ne $ExpectedContrastPairs -or @($contrasts | Where-Object Ratio -lt 4.5).Count -ne 0) { throw 'Theme text contrast verification failed.' }
$sourceFiles = @(& git -c 'safe.directory=*' -C $root -c core.quotePath=false ls-files --cached --others --exclude-standard)
if ($LASTEXITCODE -ne 0) { throw 'Could not inventory source files.' }
$sourceHashes = @($sourceFiles | Sort-Object -Unique | ForEach-Object {
    $file = Join-Path $root $_
    if (Test-Path -LiteralPath $file -PathType Leaf) { [ordered]@{ File=$_; Sha256=(Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash } }
})
$sourceHashes | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $output 'editing-source-files-sha256.json') -Encoding utf8
$result = [ordered]@{
    BuildId=$BuildId; ApplicationVersion=$version; BundledFrameworks=@($runtime.runtimeOptions.includedFrameworks);
    PortableEntryCount=$entryCount; ArtifactHashesChecked=$checksums.Count; ApplicationDependenciesWithNotices=$licenses.Count;
    TestsPassed=[int]$counters.passed; NugetProjectsScanned=$scan.projects.Count; KnownNugetVulnerabilities=$vulnerabilities;
    InMemoryWpfCases=$ui.Cases; ThemeTextContrastPairs=$contrasts.Count; SessionEditorCleared=$session.EditorCleared; SessionKeyDisposed=$session.KeyDisposed;
    ProviderLoadingVerified=$session.ProviderLoadingTested; UiFiltersVerified=$session.UiFiltersTested; TimedRevealVerified=$editor.MonotonicRevealDeadline; InlineEditorValidationVerified=$editor.InlineTitleExpiryAndAutoTypeValidation;
    ApplicationSignature=(Get-AuthenticodeSignature (Join-Path $publish 'SQLitePass.exe')).Status.ToString();
    SetupSignature=(Get-AuthenticodeSignature (Join-Path $release 'SQLitePass-win-Setup.exe')).Status.ToString();
    SigningWaivedByUser=$true; RealVaultOpened=$false; Published=$false; SourceFilesRecorded=$sourceHashes.Count;
    NativeDpiAndNarratorVerified=$false
}
$result | ConvertTo-Json -Depth 8 | Set-Content (Join-Path $output 'editing-artifact-verification.json') -Encoding utf8
$result | ConvertTo-Json -Depth 8
