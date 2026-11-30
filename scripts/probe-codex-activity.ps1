$ErrorActionPreference='Stop'
$exe=(Get-Command codex).Source
$start=[Diagnostics.ProcessStartInfo]::new($exe)
$start.ArgumentList.Add('app-server'); $start.ArgumentList.Add('proxy')
$start.UseShellExecute=$false; $start.CreateNoWindow=$true; $start.RedirectStandardInput=$true; $start.RedirectStandardOutput=$true; $start.RedirectStandardError=$true
$process=[Diagnostics.Process]::Start($start)
$errors=$process.StandardError.ReadToEndAsync()
function ReadReply($id,$method,$parameters) {
 $process.StandardInput.WriteLine((@{id=$id;method=$method;params=$parameters}|ConvertTo-Json -Depth 20 -Compress))
 $until=[DateTime]::UtcNow.AddSeconds(5)
 while([DateTime]::UtcNow -lt $until) {
  $read=$process.StandardOutput.ReadLineAsync(); if(-not $read.Wait(5000)){throw 'Timeout'}
  if($null -eq $read.Result){throw 'Proxy unavailable'}
  $value=$read.Result|ConvertFrom-Json -Depth 100
  if($value.id -eq $id){return $value}
 }
 throw 'Timeout'
}
try {
 $init=ReadReply 1 'initialize' @{clientInfo=@{name='notch_activity_probe';version='1.0.0'}}
 $process.StandardInput.WriteLine('{"method":"initialized","params":{}}')
 $loaded=ReadReply 2 'thread/loaded/list' @{}
 $threads=ReadReply 3 'thread/list' @{limit=20}
 [ordered]@{connected=($null-ne $init.result);loadedCount=@($loaded.result.data).Count;loadedError=$loaded.error.code;threadCount=@($threads.result.data).Count;statuses=@($threads.result.data|Group-Object {$_.status.type}|ForEach-Object{@{state=$_.Name;count=$_.Count}});error=$threads.error.code}|ConvertTo-Json -Depth 6
} catch { [ordered]@{connected=$false;reason=$_.Exception.Message}|ConvertTo-Json } finally {if(-not $process.HasExited){$process.Kill()};$process.Dispose()}
