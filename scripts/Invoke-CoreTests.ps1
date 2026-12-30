param([string]$ResultsDirectory = 'artifacts/verification')

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).ProviderPath
Push-Location -LiteralPath $root
try {
    $resultsPath = [IO.Path]::GetFullPath($ResultsDirectory, $root)
    $null = New-Item -ItemType Directory -Path $resultsPath -Force
    $previousCoveragePaths = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($report in Get-ChildItem -LiteralPath $resultsPath -Recurse -File -Filter 'coverage.json') {
        $null = $previousCoveragePaths.Add([IO.Path]::GetFullPath($report.FullName))
    }

    dotnet test SQLitePass.Tests/SQLitePass.Tests.csproj -c Release --no-build --no-restore `
        --logger 'trx;LogFileName=ci-tests.trx' --collect 'XPlat Code Coverage;Format=json' --results-directory $ResultsDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Core regression tests failed.' }

    $coverageCandidates = @(
        Get-ChildItem -LiteralPath $resultsPath -Recurse -File -Filter 'coverage.json' |
            Where-Object { -not $previousCoveragePaths.Contains([IO.Path]::GetFullPath($_.FullName)) }
    )
    if ($coverageCandidates.Count -eq 0) {
        throw 'The test runner completed, but Coverlet did not create a new JSON coverage report.'
    }
    $coverageReports = @()
    $seenCoverageHashes = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($candidate in $coverageCandidates) {
        $hash = (Get-FileHash -LiteralPath $candidate.FullName -Algorithm SHA256).Hash
        if ($seenCoverageHashes.Add($hash)) { $coverageReports += $candidate }
    }

    $lineHits = [Collections.Generic.Dictionary[string, long]]::new([StringComparer]::Ordinal)
    $branchHits = [Collections.Generic.Dictionary[string, long]]::new([StringComparer]::Ordinal)
    foreach ($coverageReport in $coverageReports) {
        try {
            $modules = Get-Content -LiteralPath $coverageReport.FullName -Raw | ConvertFrom-Json -AsHashtable
            if ($modules -isnot [System.Collections.IDictionary] -or $modules.Count -eq 0) {
                throw 'The report does not contain a module object.'
            }

            foreach ($moduleName in $modules.Keys) {
                $documents = $modules[$moduleName]
                if ($documents -isnot [System.Collections.IDictionary]) { throw 'A module has an invalid document map.' }
                foreach ($documentPath in $documents.Keys) {
                    $classes = $documents[$documentPath]
                    if ($classes -isnot [System.Collections.IDictionary]) { throw 'A document has an invalid class map.' }
                    foreach ($className in $classes.Keys) {
                        $methods = $classes[$className]
                        if ($methods -isnot [System.Collections.IDictionary]) { throw 'A class has an invalid method map.' }
                        foreach ($methodName in $methods.Keys) {
                            $method = $methods[$methodName]
                            if ($method -isnot [System.Collections.IDictionary] -or
                                $method['Lines'] -isnot [System.Collections.IDictionary] -or
                                $method['Branches'] -isnot [System.Collections.IEnumerable]) {
                                throw 'A method has an invalid line or branch collection.'
                            }

                            foreach ($lineNumber in $method['Lines'].Keys) {
                                [long]$hits = $method['Lines'][$lineNumber]
                                $lineKey = "$moduleName`0$documentPath`0$lineNumber"
                                if (-not $lineHits.ContainsKey($lineKey) -or $hits -gt $lineHits[$lineKey]) {
                                    $lineHits[$lineKey] = $hits
                                }
                            }

                            foreach ($branch in $method['Branches']) {
                                if ($branch -isnot [System.Collections.IDictionary]) { throw 'A branch has an invalid object shape.' }
                                if ($branch['IsReachable'] -ne $true) { continue }
                                [long]$hits = $branch['Hits']
                                $branchKey = "$moduleName`0$documentPath`0$className`0$methodName`0$($branch['Line'])`0$($branch['Offset'])`0$($branch['EndOffset'])`0$($branch['Path'])`0$($branch['Ordinal'])"
                                if (-not $branchHits.ContainsKey($branchKey) -or $hits -gt $branchHits[$branchKey]) {
                                    $branchHits[$branchKey] = $hits
                                }
                            }
                        }
                    }
                }
            }
        } catch {
            throw "Could not read Coverlet JSON report '$($coverageReport.FullName)': $($_.Exception.Message)"
        }
    }

    if ($lineHits.Count -eq 0) { throw 'Coverlet JSON reports contain no instrumented source lines.' }
    [long]$linesCovered = 0
    foreach ($hits in $lineHits.Values) { if ($hits -gt 0) { $linesCovered++ } }
    [long]$branchesCovered = 0
    foreach ($hits in $branchHits.Values) { if ($hits -gt 0) { $branchesCovered++ } }

    $lineRate = '{0:P1}' -f ($linesCovered / $lineHits.Count)
    $branchRate = if ($branchHits.Count -gt 0) { '{0:P1}' -f ($branchesCovered / $branchHits.Count) } else { 'n/a' }
    $coverageReportPaths = @($coverageReports | ForEach-Object {
        [IO.Path]::GetRelativePath($root, [IO.Path]::GetFullPath($_.FullName)).Replace('\', '/')
    })
    $coverageDetails = @(
        '| Measure | Covered | Total | Rate |'
        '| --- | ---: | ---: | ---: |'
        "| Lines | $linesCovered | $($lineHits.Count) | $lineRate |"
        "| Reachable branches | $branchesCovered | $($branchHits.Count) | $branchRate |"
    )
    $coverageSummary = @(
        '## Regression test coverage'
        ''
        $coverageDetails
        ''
        "JSON reports found: $($coverageReports.Count). No percentage gate is applied until a reviewed baseline is established."
        "Reports: $($coverageReportPaths -join ', ')"
    ) -join "`n"
    if ($env:GITHUB_STEP_SUMMARY) {
        [IO.File]::AppendAllText($env:GITHUB_STEP_SUMMARY, "$coverageSummary`n", [Text.UTF8Encoding]::new($false))
    }
    Write-Output $coverageSummary
} finally { Pop-Location }
