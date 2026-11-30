$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$env:DOTNET_CLI_HOME = Join-Path $repo '.tools\cli'
$env:NUGET_PACKAGES = Join-Path $repo '.tools\packages'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$local = Join-Path $repo '.tools\dotnet\dotnet.exe'
if (Test-Path -LiteralPath $local) {
    $script:DotNet = $local
    # Compiler and test apphosts must use the same runtime as the local SDK.
    $env:DOTNET_ROOT = Split-Path -Parent $local
    $env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
} else { $script:DotNet = (Get-Command dotnet -ErrorAction Stop).Source }
