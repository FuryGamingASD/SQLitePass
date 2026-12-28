[CmdletBinding()]
param([Parameter(Mandatory)][string]$KeePassExePath)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -ne 'Desktop') { throw 'Run this verifier with Windows PowerShell 5.1.' }
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $KeePassExePath).ProviderPath)

# Synthetic groups and entries exist only in memory.
$root = [KeePassLib.PwGroup]::new($true, $true, 'Root', [KeePassLib.PwIcon]::Folder)
$parent = [KeePassLib.PwGroup]::new($true, $true, 'Parent', [KeePassLib.PwIcon]::Folder)
$parent.Tags.Add('fleet')
$root.AddGroup($parent, $true)
$child = [KeePassLib.PwGroup]::new($true, $true, 'Child', [KeePassLib.PwIcon]::Folder)
$parent.AddGroup($child, $true)
$direct = [KeePassLib.PwEntry]::new($true, $true)
$direct.Strings.Set('Title', [KeePassLib.Security.ProtectedString]::new($false, 'Direct'))
$parent.AddEntry($direct, $true)
$nested = [KeePassLib.PwEntry]::new($true, $true)
$nested.Strings.Set('Title', [KeePassLib.Security.ProtectedString]::new($false, 'Nested'))
$nested.Tags.Add('local')
$child.AddEntry($nested, $true)

$cases = @(
    @{ Field = 'SearchInGroupNames'; Text = 'Parent'; Expected = @('Direct') }
    @{ Field = 'SearchInGroupPaths'; Text = 'Parent'; Expected = @('Direct', 'Nested') }
    @{ Field = 'SearchInTags'; Text = 'fleet'; Expected = @('Direct', 'Nested') }
    @{ Field = 'SearchInTags'; Text = 'local'; Expected = @('Nested') }
    @{ Field = 'SearchInUuids'; Text = $nested.Uuid.ToHexString(); Expected = @('Nested') }
)
foreach ($case in $cases) {
    $parameters = [KeePassLib.SearchParameters]::new()
    $parameters.SearchMode = [KeePassLib.PwSearchMode]::Simple
    $parameters.SearchString = $case.Text
    foreach ($field in @('SearchInTitles', 'SearchInUserNames', 'SearchInPasswords', 'SearchInUrls', 'SearchInNotes',
        'SearchInOther', 'SearchInStringNames', 'SearchInTags', 'SearchInUuids', 'SearchInGroupPaths',
        'SearchInGroupNames', 'SearchInHistory')) { $parameters.$field = $false }
    $parameters.($case.Field) = $true
    $results = [KeePassLib.Collections.PwObjectList[KeePassLib.PwEntry]]::new()
    $root.SearchEntries($parameters, $results)
    $actual = @($results | ForEach-Object { $_.Strings.Get('Title').ReadString() } | Sort-Object)
    if (($actual -join '|') -ne (($case.Expected | Sort-Object) -join '|')) {
        throw "Unexpected KeePass result for $($case.Field)."
    }
}
[pscustomobject]@{ KeePassVersion = $assembly.GetName().Version.ToString(); CasesPassed = $cases.Count }
