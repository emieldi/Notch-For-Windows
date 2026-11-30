param([Parameter(Mandatory)][string]$ReleaseFolder)
$ErrorActionPreference='Stop'
$release=(Resolve-Path -LiteralPath $ReleaseFolder).Path
$testRoot=Join-Path (Split-Path -Parent $PSScriptRoot) ('artifacts/activity-test-'+[Guid]::NewGuid().ToString('N'))
$configRoot=Join-Path $testRoot 'config';$dataRoot=Join-Path $testRoot 'data';$eventRoot=Join-Path $testRoot 'events'
New-Item -ItemType Directory -Path $configRoot,$dataRoot,$eventRoot -Force | Out-Null
$callback=Join-Path $testRoot 'existing callback.ps1';$marker=Join-Path $testRoot 'callback result.txt'
[IO.File]::WriteAllText($callback,'param([string]$Result,[string]$Payload) [IO.File]::WriteAllText($Result,($Payload | ConvertFrom-Json).type)')
$original=@((Get-Process -Id $PID).Path,'-NoProfile','-File',$callback,$marker)
[IO.File]::WriteAllText((Join-Path $configRoot 'config.toml'),('notify = '+(ConvertTo-Json -InputObject $original -Compress)+"`r`nmodel = `"keep-me`"`r`n"))
$legacyCommand='"'+(Join-Path $dataRoot 'CodexBridge/Notch.CodexBridge.exe')+'"'
$existingHooks=@{description='Keep existing hooks';hooks=@{PreToolUse=@(@{hooks=@(@{type='command';command='existing-handler'})},@{hooks=@(@{type='command';command=$legacyCommand;timeout=3})})}}
[IO.File]::WriteAllText((Join-Path $configRoot 'hooks.json'),(ConvertTo-Json -InputObject $existingHooks -Depth 10))
[IO.File]::WriteAllText((Join-Path $dataRoot 'settings.json'),'{"SelectedTab":6,"MusicSection":0}')
& "$PSScriptRoot/install-codex-activity.ps1" -ReleaseFolder $release -CodexConfigRoot $configRoot -NotchDataRoot $dataRoot | Out-Null
$firstConfig=[IO.File]::ReadAllText((Join-Path $configRoot 'config.toml'))
& "$PSScriptRoot/install-codex-activity.ps1" -ReleaseFolder $release -CodexConfigRoot $configRoot -NotchDataRoot $dataRoot | Out-Null
if([IO.File]::ReadAllText((Join-Path $configRoot 'config.toml')) -ne $firstConfig){throw 'Repeated setup changed notify configuration.'}
if($firstConfig -notmatch 'model = "keep-me"'){throw 'Other configuration lost.'}
$hooks=Get-Content -LiteralPath (Join-Path $configRoot 'hooks.json') -Raw | ConvertFrom-Json
if(@($hooks.hooks.PreToolUse).Count -ne 2 -or $hooks.description -ne 'Keep existing hooks'){throw 'Hook merge duplicated or discarded existing handlers.'}
$configuredHook=@($hooks.hooks.PreToolUse | ForEach-Object {$_.hooks} | Where-Object {$_.command -ne 'existing-handler'})[0].command
if($configuredHook -ne ('& '+$legacyCommand)){throw 'Legacy PowerShell hook was not repaired.'}
$settings=Get-Content -LiteralPath (Join-Path $dataRoot 'settings.json') -Raw | ConvertFrom-Json
if($settings.SelectedTab -ne 6 -or !$settings.CompletionVerified){throw 'Settings compatibility failed.'}
$forward=Join-Path $dataRoot 'CodexBridge/previous-notify.json'
if((Get-Content -LiteralPath $forward -Raw | ConvertFrom-Json | ConvertTo-Json -Compress) -ne ($original | ConvertTo-Json -Compress)){throw 'Original callback arguments lost.'}
$bridge=Join-Path $dataRoot 'CodexBridge/Notch.CodexBridge.exe'
function Invoke-Bridge([string]$Payload,[bool]$Notify) {
    $start=[Diagnostics.ProcessStartInfo]::new($bridge);$start.UseShellExecute=$false;$start.CreateNoWindow=$true
    $start.RedirectStandardInput=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
    $start.Environment['NOTCH_EVENT_DIRECTORY']=$eventRoot
    if($Notify){$start.ArgumentList.Add('--forward-config');$start.ArgumentList.Add($forward);$start.ArgumentList.Add($Payload)}
    $process=[Diagnostics.Process]::Start($start)
    if(!$Notify){$process.StandardInput.Write($Payload)};$process.StandardInput.Close()
    $stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
    if(!$process.WaitForExit(10000)){throw 'Bridge did not exit.'}
    $result=$stdout.GetAwaiter().GetResult();$errorText=$stderr.GetAwaiter().GetResult()
    if($process.ExitCode -ne 0 -or $errorText){throw 'Bridge failed.'};$process.Dispose();return $result
}
$null=Invoke-Bridge '{"hook_event_name":"PreToolUse","session_id":"test-session","turn_id":"test-turn","tool_name":"apply_patch","tool_input":{"patch":"SYNTHETIC SECRET"}}' $false
$stop=Invoke-Bridge '{"hook_event_name":"Stop","session_id":"test-session","turn_id":"test-turn"}' $false
if($stop -ne '{}'){throw 'Stop hook did not return harmless JSON.'}
$null=Invoke-Bridge '{"type":"agent-turn-complete","thread-id":"test-session","turn-id":"test-turn","last-assistant-message":"SYNTHETIC SECRET"}' $true
if([IO.File]::ReadAllText($marker) -ne 'agent-turn-complete'){throw 'Original notify callback was not invoked.'}
$events=@(Get-ChildItem -LiteralPath $eventRoot -Filter '*.json')
if($events.Count -ne 3){throw 'Bridge did not write all expected events.'}
foreach($eventFile in $events){if([IO.File]::ReadAllText($eventFile.FullName) -match 'SYNTHETIC SECRET|tool_input|last-assistant-message'){throw 'Raw payload retained.'}}
$configuredEvents=Join-Path $dataRoot 'CodexEvents'
if([IO.File]::ReadAllText((Join-Path $dataRoot 'CodexBridge/event-directory.txt')) -ne $configuredEvents){throw 'Installed event destination is missing.'}
$start=[Diagnostics.ProcessStartInfo]::new($bridge);$start.UseShellExecute=$false;$start.CreateNoWindow=$true;$start.RedirectStandardInput=$true
$start.Environment.Remove('NOTCH_EVENT_DIRECTORY') | Out-Null
$process=[Diagnostics.Process]::Start($start)
$process.StandardInput.Write('{"hook_event_name":"UserPromptSubmit","session_id":"configured-session","turn_id":"configured-turn"}');$process.StandardInput.Close()
if(!$process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Installed-destination bridge failed.'};$process.Dispose()
if(@(Get-ChildItem -LiteralPath $configuredEvents -Filter '*.json').Count -ne 1){throw 'Bridge did not use its installed event destination.'}
$start=[Diagnostics.ProcessStartInfo]::new((Get-Process -Id $PID).Path);$start.UseShellExecute=$false;$start.CreateNoWindow=$true
$start.RedirectStandardInput=$true;$start.RedirectStandardOutput=$true;$start.RedirectStandardError=$true
$start.ArgumentList.Add('-NoProfile');$start.ArgumentList.Add('-NonInteractive');$start.ArgumentList.Add('-Command');$start.ArgumentList.Add($configuredHook)
$start.Environment.Remove('NOTCH_EVENT_DIRECTORY') | Out-Null
$process=[Diagnostics.Process]::Start($start)
$process.StandardInput.Write('{"hook_event_name":"PreToolUse","session_id":"shell-session","turn_id":"shell-turn","tool_name":"apply_patch"}');$process.StandardInput.Close()
$stdout=$process.StandardOutput.ReadToEndAsync();$stderr=$process.StandardError.ReadToEndAsync()
if(!$process.WaitForExit(10000) -or $process.ExitCode -ne 0){throw 'Configured PowerShell hook failed.'}
if($stdout.GetAwaiter().GetResult() -or $stderr.GetAwaiter().GetResult()){throw 'Configured hook emitted unexpected shell output.'};$process.Dispose()
if(@(Get-ChildItem -LiteralPath $configuredEvents -Filter '*.json').Count -ne 2){throw 'Configured PowerShell hook did not execute the bridge.'}
$wrapped=@('existing-wrapper.exe','--previous-notify',(ConvertTo-Json -InputObject @($bridge,'--forward-config',$forward) -Compress))
$wrappedConfig='notify = '+(ConvertTo-Json -InputObject $wrapped -Compress)+"`r`nmodel = `"keep-me`"`r`n"
[IO.File]::WriteAllText((Join-Path $configRoot 'config.toml'),$wrappedConfig)
& "$PSScriptRoot/install-codex-activity.ps1" -ReleaseFolder $release -CodexConfigRoot $configRoot -NotchDataRoot $dataRoot | Out-Null
if([IO.File]::ReadAllText((Join-Path $configRoot 'config.toml')) -ne $wrappedConfig){throw 'Existing notification wrapper was changed.'}
if((Get-Content -LiteralPath $forward -Raw | ConvertFrom-Json | ConvertTo-Json -Compress) -ne ($original | ConvertTo-Json -Compress)){throw 'Reinstall created a notification forwarding loop.'}
$invalidRoot=Join-Path $testRoot 'invalid';New-Item -ItemType Directory -Path $invalidRoot | Out-Null
$invalid="notify = [`r`n `"a`"`r`n]";[IO.File]::WriteAllText((Join-Path $invalidRoot 'config.toml'),$invalid)
$refused=$false
try { & "$PSScriptRoot/install-codex-activity.ps1" -ReleaseFolder $release -CodexConfigRoot $invalidRoot -NotchDataRoot (Join-Path $testRoot 'invalid-data') | Out-Null } catch {$refused=$true}
if(!$refused -or [IO.File]::ReadAllText((Join-Path $invalidRoot 'config.toml')) -ne $invalid -or (Test-Path -LiteralPath (Join-Path $testRoot 'invalid-data'))){throw 'Unfamiliar configuration was not safely refused.'}
[pscustomobject]@{Passed=$true;InstallerIdempotent=$true;ExistingNotifyPreserved=$true;HookMergePreserved=$true;PowerShellHookExecuted=$true;WrappedNotifyPreserved=$true;SanitizedEvents=$events.Count;UnsupportedTomlRefused=$true;TestRoot=$testRoot}
