using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Notch.Core;

namespace Notch.Infrastructure.Windows;

public sealed class LocalStore : IContentRepository, IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    public string Root { get; }
    public string DatabasePath => Path.Combine(Root, "notch.db");
    public string ShelfRoot => Path.Combine(Root, "Shelf");
    public string EventRoot => Path.Combine(Root, "CodexEvents");
    public LocalStore(string? root = null)
    {
        Root = root ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Notch");
        foreach (var path in new[] { Root, ShelfRoot, EventRoot, Path.Combine(Root, "Backups"), Path.Combine(Root, "Logs") }) Directory.CreateDirectory(path);
    }
    private SqliteConnection Open()
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabasePath, ForeignKeys = true, DefaultTimeout = 5 }.ToString());
        c.Open();
        return c;
    }
    public async Task InitializeAsync()
    {
        await gate.WaitAsync();
        try
        {
            using var c = Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA user_version;";
            cmd.ExecuteNonQuery();
            cmd.CommandText = "PRAGMA user_version";
            var version = Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
            if (version > 1) throw new InvalidOperationException("This database requires a newer Notch version.");
            if (version == 0)
            {
                if (new FileInfo(DatabasePath).Length > 4096) Backup(c, "before-migration-1-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss"));
                using var tx = c.BeginTransaction(); cmd.Transaction = tx;
                cmd.CommandText = """
                CREATE TABLE notes(id TEXT PRIMARY KEY,title TEXT NOT NULL,body TEXT NOT NULL,pinned INTEGER NOT NULL,modified TEXT NOT NULL);
                CREATE TABLE tasks(id TEXT PRIMARY KEY,body TEXT NOT NULL,completed INTEGER NOT NULL,position INTEGER NOT NULL,modified TEXT NOT NULL);
                CREATE TABLE snippets(id TEXT PRIMARY KEY,title TEXT NOT NULL,value TEXT NOT NULL,pinned INTEGER NOT NULL,modified TEXT NOT NULL);
                CREATE TABLE tags(id TEXT PRIMARY KEY,name TEXT UNIQUE NOT NULL);
                CREATE TABLE snippet_tags(snippet_id TEXT REFERENCES snippets(id) ON DELETE CASCADE,tag_id TEXT REFERENCES tags(id) ON DELETE CASCADE,PRIMARY KEY(snippet_id,tag_id));
                CREATE TABLE shelf(id TEXT PRIMARY KEY,name TEXT NOT NULL,relative_path TEXT NOT NULL,size INTEGER NOT NULL,added TEXT NOT NULL);
                CREATE TABLE weather_cache(key TEXT PRIMARY KEY,json TEXT NOT NULL);
                CREATE TABLE codex_events(id TEXT PRIMARY KEY,consumed TEXT NOT NULL);
                CREATE TABLE usage_cache(scope TEXT PRIMARY KEY,json TEXT NOT NULL);
                CREATE TABLE warning_state(scope TEXT PRIMARY KEY,json TEXT NOT NULL);
                PRAGMA user_version=1;
                """;
                cmd.ExecuteNonQuery(); tx.Commit(); cmd.Transaction = null;
            }
            Backup(c, DateTime.UtcNow.ToString("yyyy-MM-dd"));
            foreach (var old in Directory.GetFiles(Path.Combine(Root, "Backups"), "????-??-??.db").OrderByDescending(x => x).Skip(7)) File.Delete(old);
            cmd.CommandText = "DELETE FROM codex_events WHERE consumed < $cut";
            cmd.Parameters.AddWithValue("$cut", DateTimeOffset.UtcNow.AddDays(-7).ToString("O")); cmd.ExecuteNonQuery();
        }
        finally { gate.Release(); }
    }
    private void Backup(SqliteConnection c, string name)
    {
        var path = Path.Combine(Root, "Backups", name + ".db");
        if (File.Exists(path)) return;
        using var target = new SqliteConnection($"Data Source={path};Pooling=False"); target.Open(); c.BackupDatabase(target);
    }
    private async Task<T> Read<T>(Func<SqliteConnection, T> action)
    {
        await gate.WaitAsync();
        try { return await Task.Run(() => { using var c = Open(); return action(c); }); }
        finally { gate.Release(); }
    }
    public async Task WriteAsync(string sql, params (string, object?)[] args)
    {
        await Read(c => { using var cmd = Command(c, sql, args); return cmd.ExecuteNonQuery(); });
    }
    private static SqliteCommand Command(SqliteConnection c, string sql, params (string, object?)[] args)
    {
        var cmd = c.CreateCommand(); cmd.CommandText = sql;
        foreach (var (name, value) in args) cmd.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return cmd;
    }
    private static DateTimeOffset Date(string s) => DateTimeOffset.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
    public Task<IReadOnlyList<Note>> NotesAsync() => Read<IReadOnlyList<Note>>(c =>
    {
        using var cmd = Command(c, "SELECT id,title,body,pinned,modified FROM notes ORDER BY pinned DESC,modified DESC");
        using var r = cmd.ExecuteReader(); var list = new List<Note>();
        while (r.Read()) list.Add(new(Guid.Parse(r.GetString(0)), r.GetString(1), r.GetString(2), r.GetBoolean(3), Date(r.GetString(4))));
        return list;
    });
    public Task SaveAsync(Note note) => WriteAsync("INSERT INTO notes VALUES($id,$title,$text,$pin,$at) ON CONFLICT(id) DO UPDATE SET title=$title,body=$text,pinned=$pin,modified=$at", ("$id", note.Id.ToString()), ("$title", note.Title), ("$text", note.Text), ("$pin", note.Pinned), ("$at", note.ModifiedUtc.ToString("O")));
    public Task DeleteNoteAsync(Guid id) => WriteAsync("DELETE FROM notes WHERE id=$id", ("$id", id.ToString()));
    public Task<IReadOnlyList<Todo>> TasksAsync() => Read<IReadOnlyList<Todo>>(c =>
    {
        using var cmd = Command(c, "SELECT id,body,completed,position,modified FROM tasks ORDER BY completed,position,modified DESC");
        using var r = cmd.ExecuteReader(); var list = new List<Todo>();
        while (r.Read()) list.Add(new(Guid.Parse(r.GetString(0)), r.GetString(1), r.GetBoolean(2), r.GetInt32(3), Date(r.GetString(4))));
        return list;
    });
    public Task SaveAsync(Todo task) => WriteAsync("INSERT INTO tasks VALUES($id,$text,$done,$pos,$at) ON CONFLICT(id) DO UPDATE SET body=$text,completed=$done,position=$pos,modified=$at", ("$id", task.Id.ToString()), ("$text", task.Text), ("$done", task.Completed), ("$pos", task.Position), ("$at", task.ModifiedUtc.ToString("O")));
    public Task DeleteTaskAsync(Guid id) => WriteAsync("DELETE FROM tasks WHERE id=$id", ("$id", id.ToString()));
    public Task<IReadOnlyList<Snippet>> SnippetsAsync() => Read<IReadOnlyList<Snippet>>(c =>
    {
        var tags = new Dictionary<string, List<string>>();
        using (var cmd = Command(c, "SELECT st.snippet_id,t.name FROM snippet_tags st JOIN tags t ON t.id=st.tag_id ORDER BY t.name"))
        using (var r = cmd.ExecuteReader()) while (r.Read()) { var key = r.GetString(0); if (!tags.ContainsKey(key)) tags[key] = []; tags[key].Add(r.GetString(1)); }
        using var query = Command(c, "SELECT id,title,value,pinned,modified FROM snippets ORDER BY pinned DESC,modified DESC");
        using var row = query.ExecuteReader(); var list = new List<Snippet>();
        while (row.Read()) list.Add(new(Guid.Parse(row.GetString(0)), row.GetString(1), row.GetString(2), tags.GetValueOrDefault(row.GetString(0), []).ToArray(), row.GetBoolean(3), Date(row.GetString(4))));
        return list;
    });
    public async Task SaveAsync(Snippet snippet)
    {
        await Read(c =>
        {
            using var tx = c.BeginTransaction();
            using (var cmd = Command(c, "INSERT INTO snippets VALUES($id,$title,$value,$pin,$at) ON CONFLICT(id) DO UPDATE SET title=$title,value=$value,pinned=$pin,modified=$at", ("$id", snippet.Id.ToString()), ("$title", snippet.Title), ("$value", snippet.Value), ("$pin", snippet.Pinned), ("$at", snippet.ModifiedUtc.ToString("O")))) { cmd.Transaction = tx; cmd.ExecuteNonQuery(); }
            using (var cmd = Command(c, "DELETE FROM snippet_tags WHERE snippet_id=$id", ("$id", snippet.Id.ToString()))) { cmd.Transaction = tx; cmd.ExecuteNonQuery(); }
            foreach (var tag in snippet.Tags.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                using var cmd = Command(c, "INSERT OR IGNORE INTO tags VALUES($id,$name); INSERT INTO snippet_tags SELECT $snippet,id FROM tags WHERE name=$name;", ("$id", Guid.NewGuid().ToString()), ("$name", tag), ("$snippet", snippet.Id.ToString())); cmd.Transaction = tx; cmd.ExecuteNonQuery();
            }
            tx.Commit(); return true;
        });
    }
    public Task DeleteSnippetAsync(Guid id) => WriteAsync("DELETE FROM snippets WHERE id=$id", ("$id", id.ToString()));
    public Task<IReadOnlyList<ShelfItem>> ShelfAsync() => Read<IReadOnlyList<ShelfItem>>(c =>
    {
        using var cmd = Command(c, "SELECT id,name,relative_path,size,added FROM shelf ORDER BY added DESC");
        using var r = cmd.ExecuteReader(); var list = new List<ShelfItem>();
        while (r.Read())
        {
            var path = Path.GetFullPath(Path.Combine(ShelfRoot, r.GetString(2)));
            if (!path.StartsWith(ShelfRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Invalid shelf path in database.");
            list.Add(new(Guid.Parse(r.GetString(0)), r.GetString(1), path, r.GetInt64(3), Date(r.GetString(4))));
        }
        return list;
    });
    public Task AddShelfAsync(ShelfItem item) => WriteAsync("INSERT INTO shelf VALUES($id,$name,$path,$size,$at)", ("$id", item.Id.ToString()), ("$name", item.Name), ("$path", Path.GetRelativePath(ShelfRoot, item.StoredPath)), ("$size", item.Size), ("$at", item.AddedUtc.ToString("O")));
    public Task DeleteShelfAsync(Guid id) => WriteAsync("DELETE FROM shelf WHERE id=$id", ("$id", id.ToString()));
    private static readonly HashSet<string> CacheTables = ["weather_cache", "usage_cache", "warning_state"];
    public Task<string?> GetCacheAsync(string table, string key) => Read(c =>
    {
        if (!CacheTables.Contains(table)) throw new ArgumentException("Invalid cache");
        var column = table == "weather_cache" ? "key" : "scope";
        using var cmd = Command(c, $"SELECT json FROM {table} WHERE {column}=$key", ("$key", key)); return cmd.ExecuteScalar() as string;
    });
    public Task SetCacheAsync(string table, string key, string json)
    {
        if (!CacheTables.Contains(table)) throw new ArgumentException("Invalid cache");
        var column = table == "weather_cache" ? "key" : "scope";
        return WriteAsync($"INSERT INTO {table} VALUES($key,$json) ON CONFLICT({column}) DO UPDATE SET json=$json", ("$key", key), ("$json", json));
    }
    public Task<bool> ConsumeEventAsync(string id) => Read(c =>
    {
        using var cmd = Command(c, "INSERT OR IGNORE INTO codex_events VALUES($id,$at)", ("$id", id), ("$at", DateTimeOffset.UtcNow.ToString("O"))); return cmd.ExecuteNonQuery() == 1;
    });
    public async Task ExportAsync(string destination)
    {
        await gate.WaitAsync();
        var stage = Path.Combine(Root, "export-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(stage);
            using (var source = Open()) using (var copy = new SqliteConnection($"Data Source={Path.Combine(stage, "notch.db")};Pooling=False")) { copy.Open(); source.BackupDatabase(copy); }
            CopyDirectory(ShelfRoot, Path.Combine(stage, "Shelf"));
            var settings = Path.Combine(Root, "settings.json"); if (File.Exists(settings)) File.Copy(settings, Path.Combine(stage, "settings.json"));
            await Task.Run(() => ZipFile.CreateFromDirectory(stage, destination, CompressionLevel.Optimal, false));
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); gate.Release(); }
    }
    public async Task ImportAsync(string archive)
    {
        await gate.WaitAsync();
        var stage = Path.Combine(Root, "import-" + Guid.NewGuid().ToString("N"));
        var safety = Path.Combine(Root, "Backups", "before-import-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + ".zip");
        try
        {
            await Task.Run(() => ZipFile.ExtractToDirectory(archive, stage)); // .NET rejects path traversal.
            var db = Path.Combine(stage, "notch.db");
            if (!File.Exists(db)) throw new InvalidDataException("Backup has no notch.db.");
            using (var check = new SqliteConnection($"Data Source={db};Mode=ReadOnly;Pooling=False"))
            {
                check.Open(); using var cmd = check.CreateCommand(); cmd.CommandText = "PRAGMA integrity_check";
                if (cmd.ExecuteScalar() as string != "ok") throw new InvalidDataException("Backup database failed integrity check.");
                cmd.CommandText = "PRAGMA user_version"; if (Convert.ToInt32(cmd.ExecuteScalar()) != 1) throw new InvalidDataException("Unsupported backup version.");
                cmd.CommandText = "SELECT relative_path FROM shelf"; using var rows = cmd.ExecuteReader();
                var stageShelf = Path.Combine(stage, "Shelf") + Path.DirectorySeparatorChar;
                while (rows.Read()) { var p = Path.GetFullPath(Path.Combine(stageShelf, rows.GetString(0))); if (!p.StartsWith(stageShelf, StringComparison.OrdinalIgnoreCase) || !File.Exists(p)) throw new InvalidDataException("Backup shelf is incomplete or invalid."); }
            }
            // Retain a complete automatic recovery copy before replacing local content.
            var backupStage = Path.Combine(stage, "previous"); Directory.CreateDirectory(backupStage);
            using (var source = Open()) using (var target = new SqliteConnection($"Data Source={Path.Combine(backupStage, "notch.db")};Pooling=False")) { target.Open(); source.BackupDatabase(target); }
            CopyDirectory(ShelfRoot, Path.Combine(backupStage, "Shelf"));
            ZipFile.CreateFromDirectory(backupStage, safety);
            SqliteConnection.ClearAllPools();
            // Replace via SQLite backup rather than copying over an open WAL database.
            using (var source = new SqliteConnection($"Data Source={db};Pooling=False")) { source.Open(); using var target = Open(); source.BackupDatabase(target); }
            foreach (var entry in Directory.GetDirectories(Path.Combine(stage, "Shelf"))) CopyDirectory(entry, Path.Combine(ShelfRoot, Path.GetFileName(entry)));
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); gate.Release(); }
    }
    private static void CopyDirectory(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (var path in Directory.GetFiles(source)) File.Copy(path, Path.Combine(target, Path.GetFileName(path)), true);
        foreach (var path in Directory.GetDirectories(source)) CopyDirectory(path, Path.Combine(target, Path.GetFileName(path)));
    }
    public void Dispose() { SqliteConnection.ClearAllPools(); gate.Dispose(); }
}

public sealed class SettingsStore(LocalStore store)
{
    public AppSettings Value { get; private set; } = new();
    private readonly SemaphoreSlim gate = new(1, 1);
    public string? LoadWarning { get; private set; }
    public async Task LoadAsync()
    {
        var path = Path.Combine(store.Root, "settings.json");
        if (!File.Exists(path)) return;
        try
        {
            Value = JsonSerializer.Deserialize<AppSettings>(await File.ReadAllTextAsync(path)) ?? new();
            if (!(Value.WarningThreshold > 0 && Value.WarningThreshold < Value.CriticalThreshold && Value.CriticalThreshold < 100)) { Value.WarningThreshold = 75; Value.CriticalThreshold = 90; }
            if (Value.SelectedTab is < 0 or > 6) Value.SelectedTab = 0;
            Value.MusicSection = Math.Clamp(Value.MusicSection, 0, 2);
            if (!Enum.IsDefined(Value.WeatherLocationMode)) Value.WeatherLocationMode = WeatherLocationMode.Automatic;
            if (!Enum.IsDefined(Value.MotionMode)) Value.MotionMode = MotionMode.FollowWindows;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { LoadWarning = "Settings could not be read. Defaults are active; the original file is retained."; }
    }
    public async Task SaveAsync()
    {
        await gate.WaitAsync();
        var temp = Path.Combine(store.Root, "settings-" + Guid.NewGuid().ToString("N") + ".tmp");
        try { await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(Value, new JsonSerializerOptions { WriteIndented = true })); File.Move(temp, Path.Combine(store.Root, "settings.json"), true); }
        finally { if (File.Exists(temp)) File.Delete(temp); gate.Release(); }
    }
}
