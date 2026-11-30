param([string]$OutputName = 'Notch-motion-win-x64')
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/dotnet.ps1"
if ($OutputName -notmatch '^[a-zA-Z0-9_-]+$') { throw 'OutputName must be a simple folder name.' }
$releaseFolder = Join-Path $repo "artifacts/$OutputName"
Push-Location $repo
try {
    & $DotNet publish src/Notch.App/Notch.App.csproj -c Release -r win-x64 --self-contained true --artifacts-path (Join-Path $repo 'artifacts/publish-build') -p:PublishSingleFile=false -p:PublishTrimmed=false -o $releaseFolder
    if ($LASTEXITCODE) { throw 'App publish failed' }
    & $DotNet publish src/Notch.CodexBridge/Notch.CodexBridge.csproj -c Release -r win-x64 --self-contained true --artifacts-path (Join-Path $repo 'artifacts/publish-build') -p:PublishSingleFile=false -p:PublishTrimmed=false -o (Join-Path $releaseFolder 'activity-bridge')
    if ($LASTEXITCODE) { throw 'Bridge publish failed' }
    Copy-Item -LiteralPath (Join-Path $repo 'README.md') -Destination $releaseFolder
    $docsFolder = Join-Path $releaseFolder 'docs'
    New-Item -ItemType Directory -Path $docsFolder -Force | Out-Null
    Copy-Item -LiteralPath (Join-Path $repo 'docs/validation/INTEGRATIONS.md') -Destination $docsFolder
    Copy-Item -LiteralPath (Join-Path $repo 'docs/CODEX_SETUP.md') -Destination $docsFolder
    Copy-Item -LiteralPath (Join-Path $repo 'scripts/install-codex-activity.ps1') -Destination $releaseFolder
    Compress-Archive -Path (Join-Path $releaseFolder '*') -DestinationPath "$releaseFolder.zip" -Force
    Write-Output "Portable release: $releaseFolder.zip"
} finally { Pop-Location }
