[CmdletBinding()]
param([Parameter(Mandatory)][string]$KeePassExePath)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop') { throw 'Run this verifier with Windows PowerShell 5.1.' }
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $KeePassExePath).ProviderPath)

# Synthetic groups and entries exist only in memory.
$root = [KeePassLib.PwGroup]::new($true, $true, 'Root', [KeePassLib.PwIcon]::Folder)
$parent = [KeePassLib.PwGroup]::new($true, $true, 'Parent', [KeePassLib.PwIcon]::Folder)
$parent.Notes = 'ancestor note'
$parent.Tags.Add('fleet')
$root.AddGroup($parent, $true)
$child = [KeePassLib.PwGroup]::new($true, $true, 'Child', [KeePassLib.PwIcon]::Folder)
$parent.AddGroup($child, $true)
$direct = [KeePassLib.PwEntry]::new($true, $true)
$direct.Strings.Set('Title', [KeePassLib.Security.ProtectedString]::new($false, 'Direct'))
$parent.AddEntry($direct, $true)
$nested = [KeePassLib.PwEntry]::new($true, $true)
$nested.Strings.Set('Title', [KeePassLib.Security.ProtectedString]::new($false, 'Nested'))
$child.AddEntry($nested, $true)

$cases = @(
    @{ XPath = "//Group[Name='Parent' and Notes='ancestor note']/descendant::Entry"; Expected = @('Direct', 'Nested') }
    @{ XPath = "//Group[Name='Parent']/Entry"; Expected = @('Direct') }
    @{ XPath = "//Group[Name='Parent']/Group[Name='Child']/Entry"; Expected = @('Nested') }
    @{ XPath = "//Group[Tags='fleet']/descendant::Entry"; Expected = @('Direct', 'Nested') }
    @{ XPath = "//Group[Name='Parent']"; Expected = @() }
    @{ XPath = "//Group[Name='Missing']/descendant::Entry"; Expected = @() }
)
foreach ($case in $cases) {
    $parameters = [KeePassLib.SearchParameters]::new()
    $parameters.SearchMode = [KeePassLib.PwSearchMode]::XPath
    $parameters.SearchString = $case.XPath
    $parameters.SearchInTitles = $true
    $parameters.SearchInNotes = $true
    $parameters.SearchInGroupNames = $true
    $parameters.SearchInTags = $true
    $parameters.SearchInHistory = $true
    $results = [KeePassLib.Collections.PwObjectList[KeePassLib.PwEntry]]::new()
    $root.SearchEntries($parameters, $results)
    $actual = @($results | ForEach-Object { $_.Strings.Get('Title').ReadString() } | Sort-Object)
    if (($actual -join '|') -ne (($case.Expected | Sort-Object) -join '|')) {
        throw "Unexpected KeePass result for $($case.XPath)."
    }
}
[pscustomobject]@{ KeePassVersion = $assembly.GetName().Version.ToString(); CasesPassed = $cases.Count }
