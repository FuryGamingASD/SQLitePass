param(
    [ValidateSet("Release")][string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$repositoryRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repositoryRoot "SQLitePass.BrowserNativeHost/SQLitePass.BrowserNativeHost.csproj"
$extensionId = "ahopbmjjdohbgmkgicjllehiiklajlkg"
$firefoxExtensionId = "sqlitepass-browser@sqlitepass.local"
$hostName = "org.sqlitepass.browser"
$installRoot = Join-Path $env:LOCALAPPDATA "SQLitePass/BrowserNativeHost"
$packagedHost = Join-Path $PSScriptRoot "native-host/SQLitePass.BrowserNativeHost.exe"
$extensionSource = Join-Path $PSScriptRoot "extension"
$extensionInstall = Join-Path $env:LOCALAPPDATA "SQLitePass/BrowserExtension"
$chromiumExtensionInstall = Join-Path $extensionInstall "Chromium"
$firefoxExtensionInstall = Join-Path $extensionInstall "Firefox"

if (Test-Path -LiteralPath $packagedHost -PathType Leaf) {
    New-Item -ItemType Directory -Path $installRoot -Force | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot "native-host") -Force |
        Copy-Item -Destination $installRoot -Recurse -Force
} else {
    dotnet publish $project --configuration $Configuration --runtime win-x64 --self-contained true `
        --output $installRoot
    if ($LASTEXITCODE -ne 0) { throw "Publishing the SQLitePass browser native host failed." }
}
if (-not (Test-Path -LiteralPath $extensionSource -PathType Container)) { throw "Browser extension sources are missing: $extensionSource" }
function Copy-BrowserExtensionPackage([string] $Destination, [string] $ManifestName) {
    New-Item -ItemType Directory -Path $Destination -Force | Out-Null
    Get-ChildItem -LiteralPath $extensionSource -Force |
        Where-Object { $_.Name -notin @("manifest.json", "manifest.firefox.json", "test") } |
        Copy-Item -Destination $Destination -Recurse -Force
    $manifestSource = Join-Path $extensionSource $ManifestName
    if (-not (Test-Path -LiteralPath $manifestSource -PathType Leaf)) {
        throw "Browser extension manifest is missing: $manifestSource"
    }
    Copy-Item -LiteralPath $manifestSource -Destination (Join-Path $Destination "manifest.json") -Force
}

Copy-BrowserExtensionPackage -Destination $chromiumExtensionInstall -ManifestName "manifest.json"
Copy-BrowserExtensionPackage -Destination $firefoxExtensionInstall -ManifestName "manifest.firefox.json"

$hostPath = Join-Path $installRoot "SQLitePass.BrowserNativeHost.exe"
$chromiumManifestPath = Join-Path $installRoot "$hostName.chromium.json"
$chromiumManifest = @{
    name = $hostName
    description = "SQLitePass user-confirmed browser fill"
    path = $hostPath
    type = "stdio"
    allowed_origins = @("chrome-extension://$extensionId/")
} | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText($chromiumManifestPath, $chromiumManifest, [System.Text.UTF8Encoding]::new($false))
$firefoxManifestPath = Join-Path $installRoot "$hostName.firefox.json"
$firefoxManifest = @{
    name = $hostName
    description = "SQLitePass user-confirmed browser fill"
    path = $hostPath
    type = "stdio"
    allowed_extensions = @($firefoxExtensionId)
} | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText($firefoxManifestPath, $firefoxManifest, [System.Text.UTF8Encoding]::new($false))

foreach ($browserKey in @(
    "HKCU:\Software\Google\Chrome\NativeMessagingHosts\$hostName",
    "HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\$hostName"
)) {
    New-Item -Path $browserKey -Force | Out-Null
    Set-Item -Path $browserKey -Value $chromiumManifestPath
}
$firefoxKey = "HKCU:\Software\Mozilla\NativeMessagingHosts\$hostName"
New-Item -Path $firefoxKey -Force | Out-Null
Set-Item -Path $firefoxKey -Value $firefoxManifestPath

Write-Host "Installed the per-user SQLitePass native host for Chrome, Edge and Firefox."
Write-Host "Load the unpacked extension from $chromiumExtensionInstall in Chrome or Edge."
Write-Host "Load the unpacked extension from $firefoxExtensionInstall in Firefox."
