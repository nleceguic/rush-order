using System.Text.Json;
using Microsoft.Data.Sqlite;
using RushOrder.Desktop.Core.Http;
using RushOrder.Desktop.Core.Storage;

namespace RushOrder.Desktop.Core.Offline;

/// <summary>The terminal's own database: the changes waiting to be sent and the last data read from
/// the API, per restaurant.</summary>
public sealed class OfflineStore : IDisposable
{
    public const string FileName = "offline.db";

    private readonly Lock _gate = new();
    private readonly SqliteConnection _connection;

    public OfflineStore(AppDataPaths paths)
    {
        var connection = new SqliteConnectionStringBuilder { DataSource = Path.Combine(paths.Root, FileName), Pooling = false };
        _connection = new SqliteConnection(connection.ToString());
        _connection.Open();
        Execute("""
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS changes (
                seq INTEGER PRIMARY KEY AUTOINCREMENT,
                id TEXT NOT NULL UNIQUE,
                body TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS cache (
                restaurant_id TEXT NOT NULL,
                key TEXT NOT NULL,
                body TEXT NOT NULL,
                PRIMARY KEY (restaurant_id, key));
            """);
    }

    /// <summary>In the order they were made.</summary>
    public IReadOnlyList<PendingChange> LoadChanges()
    {
        lock (_gate)
        {
            using var command = Command("SELECT body FROM changes ORDER BY seq");
            using var reader = command.ExecuteReader();
            var changes = new List<PendingChange>();
            while (reader.Read())
                changes.Add(JsonSerializer.Deserialize<PendingChange>(reader.GetString(0), ApiClientBase.JsonOptions)!);
            return changes;
        }
    }

    public void Add(PendingChange change) =>
        Execute("INSERT INTO changes (id, body) VALUES ($id, $body)", ("$id", Key(change.Id)), ("$body", Write(change)));

    /// <summary>Deletes and rewrites changes, all or nothing.</summary>
    public void Apply(IEnumerable<Guid> deleted, IEnumerable<PendingChange> updated)
    {
        lock (_gate)
        {
            using var transaction = _connection.BeginTransaction();
            foreach (var id in deleted) Execute("DELETE FROM changes WHERE id = $id", ("$id", Key(id)));
            foreach (var change in updated)
                Execute("UPDATE changes SET body = $body WHERE id = $id", ("$id", Key(change.Id)), ("$body", Write(change)));
            transaction.Commit();
        }
    }

    public void Cache<T>(Guid restaurantId, string key, T value) => Execute(
        "INSERT INTO cache (restaurant_id, key, body) VALUES ($r, $k, $b) ON CONFLICT (restaurant_id, key) DO UPDATE SET body = $b",
        ("$r", Key(restaurantId)), ("$k", key), ("$b", Write(value)));

    /// <summary>What was last read, or null: nothing yet, or in a shape an older version wrote.</summary>
    public T? Cached<T>(Guid restaurantId, string key) where T : class
    {
        lock (_gate)
        {
            using var command = Command(
                "SELECT body FROM cache WHERE restaurant_id = $r AND key = $k", ("$r", Key(restaurantId)), ("$k", key));
            if (command.ExecuteScalar() is not string body) return null;
            try
            {
                return JsonSerializer.Deserialize<T>(body, ApiClientBase.JsonOptions);
            }
            catch (JsonException)
            {
                return null;
            }
        }
    }

    private static string Key(Guid id) => id.ToString("N");

    private static string Write<T>(T value) => JsonSerializer.Serialize(value, ApiClientBase.JsonOptions);

    private void Execute(string sql, params (string Name, object Value)[] parameters)
    {
        lock (_gate)
        {
            using var command = Command(sql, parameters);
            command.ExecuteNonQuery();
        }
    }

    private SqliteCommand Command(string sql, params (string Name, object Value)[] parameters)
    {
        var command = _connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return command;
    }

    public void Dispose()
    {
        lock (_gate) _connection.Dispose();
    }
}
