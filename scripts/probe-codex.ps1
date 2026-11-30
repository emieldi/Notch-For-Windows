$ErrorActionPreference = 'Stop'
$codexPath = (Get-Command codex -ErrorAction Stop).Source
$start = [Diagnostics.ProcessStartInfo]::new($codexPath)
$start.ArgumentList.Add('app-server')
$start.ArgumentList.Add('--stdio')
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.RedirectStandardInput = $true
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
$proc = [Diagnostics.Process]::Start($start)
$stderr = $proc.StandardError.ReadToEndAsync()
function Request($id, $method, $parameters) {
    $message = @{ id = $id; method = $method }
    if ($null -ne $parameters) { $message.params = $parameters }
    $proc.StandardInput.WriteLine(($message | ConvertTo-Json -Depth 10 -Compress))
    $until = [DateTime]::UtcNow.AddSeconds(25)
    while ([DateTime]::UtcNow -lt $until) {
        $read = $proc.StandardOutput.ReadLineAsync()
        if (-not $read.Wait(25000)) { throw "Timeout: $method" }
        if ($null -eq $read.Result) { throw 'App-server closed stdout' }
        $reply = $read.Result | ConvertFrom-Json
        if ($reply.id -eq $id) { return $reply }
    }
    throw "Timeout: $method"
}
try {
    $init = Request 1 'initialize' @{ clientInfo = @{name='windows_notch';title='Windows Notch';version='0.1.0'} }
    $proc.StandardInput.WriteLine('{"method":"initialized","params":{}}')
    $account = Request 2 'account/read' @{refreshToken=$false}
    $limits = Request 3 'account/rateLimits/read' @{}
    $usage = Request 4 'account/usage/read' @{}
    # Record capabilities only. Never persist raw account responses, credentials or transcripts.
    [ordered]@{
        executable = $codexPath
        initialize = ($null -ne $init.result)
        accountRead = ($null -ne $account.result)
        accountType = $account.result.account.type
        rateLimits = ($null -ne $limits.result)
        rateLimitsError = $limits.error.message
        quotaGroups = @($limits.result.rateLimitsByLimitId.PSObject.Properties).Count
        tokenUsage = ($null -ne $usage.result)
        tokenUsageError = $usage.error.message
        dailyBucketsReported = ($null -ne $usage.result.dailyUsageBuckets)
        lifetimeReported = ($null -ne $usage.result.summary.lifetimeTokens)
    } | ConvertTo-Json
} finally {
    if (-not $proc.HasExited) { $proc.Kill($true) }
    $proc.Dispose()
}
