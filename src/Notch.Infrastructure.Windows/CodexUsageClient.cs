using System.Collections.Concurrent;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Notch.Core;

namespace Notch.Infrastructure.Windows;

/// <summary>One private stdio account connection. No thread or credit-changing methods are permitted.</summary>
public sealed class CodexUsageClient(SettingsStore settings, LocalStore store) : ICodexUsageClient
{
    private Process? process;
    private readonly SemaphoreSlim refreshGate = new(1, 1);
    private readonly SemaphoreSlim sendGate = new(1, 1);
    private readonly ConcurrentDictionary<long, TaskCompletionSource<JsonElement>> pending = new();
    private readonly CancellationTokenSource lifetime = new();
    private long requestId;
    private int generation;
    private bool initialized;
    private bool disposed;
    private DateTimeOffset attempted;
    public UsageSnapshot Snapshot { get; private set; } = UsageSnapshot.Empty("Connecting to Codex usage…");
    public event Action<UsageSnapshot>? Changed;
    public string? Executable { get; private set; }
    private void Publish(UsageSnapshot snapshot) { Snapshot = snapshot; Changed?.Invoke(snapshot); }
    public static string? Discover(string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return File.Exists(configured) && Path.GetExtension(configured).Equals(".exe", StringComparison.OrdinalIgnoreCase) ? configured : null;
        foreach (var path in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        { var candidate = Path.Combine(path, "codex.exe"); if (File.Exists(candidate)) return candidate; }
        var bin = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "OpenAI", "Codex", "bin");
        if (Directory.Exists(bin)) return Directory.GetFiles(bin, "codex.exe", SearchOption.AllDirectories).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        return null;
    }
    private async Task EnsureStarted(CancellationToken ct)
    {
        if (process is { HasExited: false } && initialized) return;
        StopProcess();
        Executable = Discover(settings.Value.CodexPath);
        if (Executable is null) throw new InvalidOperationException("Codex executable unavailable. Choose codex.exe in Settings.");
        var start = new ProcessStartInfo(Executable) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        start.ArgumentList.Add("app-server"); start.ArgumentList.Add("--stdio");
        process = Process.Start(start) ?? throw new IOException("Could not start Codex account helper.");
        var current = process;
        _ = Task.Run(async () => { try { while (await current.StandardError.ReadLineAsync(lifetime.Token) != null) { /* Never log provider output. */ } } catch (Exception ex) when (ex is IOException or OperationCanceledException or InvalidOperationException) { } });
        _ = ReadLoop(current);
        await Request("initialize", new { clientInfo = new { name = "windows_notch", title = "Windows Notch", version = "1.0.0" } }, ct);
        await Send(new { method = "initialized", @params = new { } }, ct);
        initialized = true;
    }
    private async Task ReadLoop(Process current)
    {
        try
        {
            while (await current.StandardOutput.ReadLineAsync(lifetime.Token) is { } line)
            {
                if (line.Length > 4 * 1024 * 1024) continue;
                using var doc = JsonDocument.Parse(line); var root = doc.RootElement;
                if (root.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number && id.TryGetInt64(out var number) && pending.TryRemove(number, out var waiter))
                {
                    if (root.TryGetProperty("error", out var error))
                        waiter.TrySetException(new InvalidOperationException("Codex account method unavailable (" + (UsageParser.Number(error, "code")?.ToString() ?? "error") + ")."));
                    else if (root.TryGetProperty("result", out var result)) waiter.TrySetResult(result.Clone());
                    else waiter.TrySetException(new InvalidDataException("Malformed Codex response."));
                }
                else if (UsageParser.Text(root, "method") == "account/updated")
                {
                    Interlocked.Increment(ref generation);
                    Publish(UsageSnapshot.Empty("Account changed · refreshing…"));
                }
                else if (root.TryGetProperty("id", out var serverId) && root.TryGetProperty("method", out _))
                {
                    // Never approve tools, supply credentials or run work on this connection.
                    await Send(new { id = serverId.Clone(), error = new { code = -32601, message = "Not supported by read-only Notch account client" } }, lifetime.Token);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or JsonException or OperationCanceledException or InvalidOperationException) { }
        finally
        {
            foreach (var pair in pending.ToArray()) if (pending.TryRemove(pair.Key, out var waiter)) waiter.TrySetException(new IOException("Codex account helper disconnected."));
        }
    }
    private async Task Send(object message, CancellationToken ct)
    {
        await sendGate.WaitAsync(ct);
        try { if (process is null || process.HasExited) throw new IOException("Codex helper unavailable."); await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(message).AsMemory(), ct); await process.StandardInput.FlushAsync(ct); }
        finally { sendGate.Release(); }
    }
    private async Task<JsonElement> Request(string method, object parameters, CancellationToken ct)
    {
        if (method is not ("initialize" or "account/read" or "account/rateLimits/read" or "account/usage/read" or "account/login/start")) throw new InvalidOperationException("Read-only account client blocked method.");
        var id = Interlocked.Increment(ref requestId);
        var waiter = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously); pending[id] = waiter;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct, lifetime.Token); timeout.CancelAfter(TimeSpan.FromSeconds(18));
        try { await Send(new { id, method, @params = parameters }, timeout.Token); return await waiter.Task.WaitAsync(timeout.Token); }
        finally { pending.TryRemove(id, out _); }
    }
    public async Task RefreshAsync(bool includeTokens = false, CancellationToken ct = default)
    {
        if (!settings.Value.UsageEnabled) { StopProcess(); Publish(UsageSnapshot.Empty("Usage monitoring is off")); return; }
        if (!await refreshGate.WaitAsync(0, ct)) return;
        try
        {
            if (DateTimeOffset.UtcNow - attempted < TimeSpan.FromSeconds(3)) return;
            attempted = DateTimeOffset.UtcNow;
            await EnsureStarted(ct);
            var gen = generation;
            var accountResponse = await Request("account/read", new { refreshToken = false }, ct);
            if (!accountResponse.TryGetProperty("account", out var account) || account.ValueKind != JsonValueKind.Object)
            { Publish(UsageSnapshot.Empty("Connect Codex usage · managed sign-in required")); return; }
            if (UsageParser.Text(account, "type") != "chatgpt") { Publish(UsageSnapshot.Empty("Subscription usage unavailable for this authentication type")); return; }
            var email = UsageParser.Text(account, "email"); var workspace = UsageParser.Text(account, "workspaceName");
            var identityKey = email + "|" + workspace;
            var preliminaryScope = Hash(identityKey);
            if (Snapshot.Identity != null && Snapshot.Identity != string.Join(" · ", new[] { email, workspace }.Where(x => !string.IsNullOrEmpty(x)) ))
                Publish(UsageSnapshot.Empty("Account changed · refreshing…"));
            var limits = await Request("account/rateLimits/read", new { }, ct);
            var id = UsageParser.Text(limits, "accountId");
            var scope = !string.IsNullOrEmpty(id) ? Hash(id + "|" + workspace) : !string.IsNullOrEmpty(email) ? preliminaryScope : null;
            if (gen != generation) return;
            var now = DateTimeOffset.UtcNow;
            var tokens = Snapshot.AccountScope == scope ? Snapshot.Tokens : new TokenActivity(null, null, null);
            if (tokens.FetchedUtc is null && scope is not null)
            {
                try { var json = await store.GetCacheAsync("usage_cache", scope); if (json != null) tokens = JsonSerializer.Deserialize<UsageSnapshot>(json)?.Tokens ?? tokens; } catch (JsonException) { }
            }
            var tokenStatus = "";
            if (includeTokens || tokens.FetchedUtc is null || now - tokens.FetchedUtc > TimeSpan.FromMinutes(5))
            {
                try { tokens = UsageParser.ParseTokens(await Request("account/usage/read", new { }, ct), now); }
                catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException or IOException) { tokenStatus = " · token activity unavailable"; }
            }
            if (gen != generation) return;
            var identity = string.Join(" · ", new[] { email, workspace }.Where(x => !string.IsNullOrEmpty(x)));
            var snapshot = new UsageSnapshot(scope, identity.Length > 0 ? identity : "Connected account", UsageParser.ParseLimits(limits), tokens, now, "Connected" + tokenStatus, true);
            if (scope is not null) await store.SetCacheAsync("usage_cache", scope, JsonSerializer.Serialize(snapshot));
            Publish(snapshot);
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or OperationCanceledException or JsonException or System.ComponentModel.Win32Exception)
        {
            var status = ex is OperationCanceledException ? "Codex usage request timed out" : "Codex usage unavailable · " + ex.Message;
            Publish(Snapshot with { Status = status });
        }
        finally { refreshGate.Release(); }
    }
    public async Task<string?> ConnectAsync(CancellationToken ct = default)
    {
        await refreshGate.WaitAsync(ct);
        try
        {
            await EnsureStarted(ct);
            var reply = await Request("account/login/start", new { type = "chatgpt" }, ct);
            var url = UsageParser.Text(reply, "authUrl");
            if (Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == "https" && (uri.Host.EndsWith(".openai.com", StringComparison.OrdinalIgnoreCase) || uri.Host == "auth.openai.com" || uri.Host == "chatgpt.com")) return uri.ToString();
            return null;
        }
        finally { refreshGate.Release(); }
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private void StopProcess()
    {
        initialized = false;
        if (process is { } p) { try { if (!p.HasExited) p.Kill(true); } catch (InvalidOperationException) { } p.Dispose(); process = null; }
    }
    public ValueTask DisposeAsync() { if (disposed) return ValueTask.CompletedTask; disposed = true; lifetime.Cancel(); StopProcess(); lifetime.Dispose(); return ValueTask.CompletedTask; }
}
