param([switch]$Locked, [string]$ArtifactsPath)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/dotnet.ps1"
if (!$ArtifactsPath) { $ArtifactsPath = Join-Path $repo 'artifacts/build' }
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    if ($Locked) { & $DotNet restore Notch.sln --locked-mode --artifacts-path $ArtifactsPath } else { & $DotNet restore Notch.sln --artifacts-path $ArtifactsPath }
    if ($LASTEXITCODE) { throw 'Restore failed' }
    & $DotNet build Notch.sln -c Release --no-restore --artifacts-path $ArtifactsPath
    if ($LASTEXITCODE) { throw 'Build failed' }
    & $DotNet test Notch.sln -c Release --no-build --no-restore --artifacts-path $ArtifactsPath --logger 'trx;LogFilePrefix=notch'
    if ($LASTEXITCODE) { throw 'Tests failed' }
} finally { Pop-Location }
