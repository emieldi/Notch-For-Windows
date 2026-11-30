param(
    [Parameter(Mandatory)][string]$ReleaseFolder,
    [string]$CodexConfigRoot = (Join-Path $env:USERPROFILE '.codex'),
    [string]$NotchDataRoot = (Join-Path $env:LOCALAPPDATA 'Notch'),
    [switch]$Preview
)
$ErrorActionPreference='Stop'
$NotchDataRoot=[IO.Path]::GetFullPath($NotchDataRoot)
$release=(Resolve-Path -LiteralPath $ReleaseFolder).Path
$bridgeSource=Join-Path $release 'activity-bridge'
if(!(Test-Path -LiteralPath (Join-Path $bridgeSource 'Notch.CodexBridge.exe'))) { throw 'Publish the release with its activity-bridge folder first.' }
$bridgeFolder=Join-Path $NotchDataRoot 'CodexBridge'
$bridgeExe=Join-Path $bridgeFolder 'Notch.CodexBridge.exe'
$forwardPath=Join-Path $bridgeFolder 'previous-notify.json'
$configPath=Join-Path $CodexConfigRoot 'config.toml'
$hooksPath=Join-Path $CodexConfigRoot 'hooks.json'
$settingsPath=Join-Path $NotchDataRoot 'settings.json'
$config=if(Test-Path -LiteralPath $configPath){[IO.File]::ReadAllText($configPath)}else{''}
# Refuse unfamiliar TOML before changing any configuration.
$notifyMatch=[regex]::Match($config,'(?m)^notify\s*=\s*(\[[^\r\n]*\])\s*(?:#[^\r\n]*)?$')
$previous=@()
$alreadyWrapped=$false
function Test-BridgeRoute([string[]]$Candidate,[int]$Depth=0) {
    if(!$Candidate.Count -or $Depth -gt 4){return $false}
    if([string]::Equals($Candidate[0],$bridgeExe,[StringComparison]::OrdinalIgnoreCase)){return $true}
    $index=[Array]::IndexOf($Candidate,'--previous-notify')
    if($index -ge 0 -and $index+1 -lt $Candidate.Count) {
        try {
            $nested=@(ConvertFrom-Json -InputObject $Candidate[$index+1])
            if(!@($nested | Where-Object {$_ -isnot [string]}).Count){return (Test-BridgeRoute $nested ($Depth+1))}
        } catch { }
    }
    return $false
}
if($notifyMatch.Success) {
    try { $previous=@(ConvertFrom-Json -InputObject $notifyMatch.Groups[1].Value) } catch { throw 'Existing notify syntax is unsupported; no configuration was changed.' }
    if(@($previous | Where-Object { $_ -isnot [string] }).Count){throw 'Invalid notify command; no configuration was changed.'}
    if(Test-BridgeRoute $previous) {
        $alreadyWrapped=![string]::Equals($previous[0],$bridgeExe,[StringComparison]::OrdinalIgnoreCase)
        if(!(Test-Path -LiteralPath $forwardPath)){throw 'Existing Notch callback has no forwarding configuration.'}
        $previous=@(ConvertFrom-Json -InputObject ([IO.File]::ReadAllText($forwardPath)))
    }
} elseif($config -match '(?m)^notify\s*=') { throw 'Multiline notify syntax needs manual setup; no configuration was changed.' }
$command=@($bridgeExe,'--forward-config',$forwardPath) | ConvertTo-Json -Compress
$notifyLine='notify = '+$command
$newConfig=if($alreadyWrapped){$config}elseif($notifyMatch.Success){$config.Remove($notifyMatch.Index,$notifyMatch.Length).Insert($notifyMatch.Index,$notifyLine)}else{$notifyLine+"`r`n"+$config}
$hooks=if(Test-Path -LiteralPath $hooksPath){ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText($hooksPath))}else{@{hooks=@{}}}
if(!$hooks.Contains('hooks')){$hooks['hooks']=@{}}
$legacyHookCommand='"'+$bridgeExe+'"'
# A quoted path alone is a string expression in PowerShell. Invoke it explicitly.
$hookCommand='& '+$legacyHookCommand
$events=@('UserPromptSubmit','PreModelRequest','PreToolUse','PostToolUse','PreCompact','PostCompact','PermissionRequest','Stop','Interrupt')
foreach($eventName in $events) {
    $entries=@($hooks.hooks[$eventName] | Where-Object { $null -ne $_ })
    foreach($entry in $entries) {
        foreach($handler in @($entry.hooks)) {
            if($handler.command -eq $legacyHookCommand){$handler.command=$hookCommand}
        }
    }
    $exists=@($entries | Where-Object { @($_.hooks | Where-Object { $_.command -eq $hookCommand }).Count -gt 0 }).Count -gt 0
    if(!$exists){$entries+=@{hooks=@(@{type='command';command=$hookCommand;timeout=3})}}
    $hooks.hooks[$eventName]=$entries
}
$settings=if(Test-Path -LiteralPath $settingsPath){ConvertFrom-Json -AsHashtable -InputObject ([IO.File]::ReadAllText($settingsPath))}else{@{}}
$settings['CompletionVerified']=$true
if($Preview) {
    [pscustomobject]@{Bridge=$bridgeExe;HookEvents=$events;PreservesNotify=($previous.Count -gt 0);TrustRequired=$true;WouldChange=@($configPath,$hooksPath,$settingsPath)}
    return
}
function Write-BackedUp([string]$Path,[string]$Content) {
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($Path)) | Out-Null
    if((Test-Path -LiteralPath $Path) -and [IO.File]::ReadAllText($Path) -eq $Content){return}
    if(Test-Path -LiteralPath $Path){Copy-Item -LiteralPath $Path -Destination ($Path+'.notch-'+[Guid]::NewGuid().ToString('N')+'.bak')}
    $temporary=$Path+'.notch-'+[Guid]::NewGuid().ToString('N')+'.tmp'
    [IO.File]::WriteAllText($temporary,$Content,[Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath $temporary -Destination $Path -Force
}
[IO.Directory]::CreateDirectory($bridgeFolder) | Out-Null
Get-ChildItem -LiteralPath $bridgeSource -File | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $bridgeFolder -Force }
Write-BackedUp $forwardPath (ConvertTo-Json -InputObject @($previous) -Compress)
Write-BackedUp (Join-Path $bridgeFolder 'event-directory.txt') (Join-Path $NotchDataRoot 'CodexEvents')
Write-BackedUp $settingsPath (ConvertTo-Json -InputObject $settings -Depth 50)
Write-BackedUp $configPath $newConfig
Write-BackedUp $hooksPath (ConvertTo-Json -InputObject $hooks -Depth 50)
Write-Output 'Notch activity integration installed. Review the new hooks in Codex Settings > Hooks; restart Codex if they are not listed yet.'
