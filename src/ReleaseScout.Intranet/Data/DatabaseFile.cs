using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace ReleaseScout.Intranet.Data;

/// <summary>Ort, Sperre, Sicherung und Wiederherstellung der SQLite-Datei.</summary>
public sealed class DatabaseFile(string path)
{
    public string FullPath { get; } = Path.GetFullPath(path);

    public string ConnectionString => new SqliteConnectionStringBuilder { DataSource = FullPath, ForeignKeys = true }.ToString();

    public static DatabaseFile From(IConfiguration configuration) =>
        configuration["Database:Path"] is { Length: > 0 } path
            ? new(path)
            : throw new InvalidOperationException("Database:Path ist nicht konfiguriert.");

    public ScoutDb Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FullPath)!);
        var db = new ScoutDb(new DbContextOptionsBuilder<ScoutDb>().UseSqlite(ConnectionString).Options);
        db.Database.Migrate();
        return db;
    }

    /// <summary>Wird vom laufenden Dienst gehalten, damit niemand unter ihm wiederherstellt.</summary>
    public FileStream Lock()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FullPath)!);
        try
        {
            return new FileStream(FullPath + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException ex)
        {
            throw new InvalidOperationException("Die Datenbank wird gerade vom Dienst verwendet. Bitte den Dienst zuerst beenden.", ex);
        }
    }

    /// <summary>Schreibt einen geprüften, in sich stimmigen Stand. Auch bei laufendem Dienst möglich.</summary>
    public void Backup(string target)
    {
        target = Path.GetFullPath(target);
        if (File.Exists(target))
            throw new InvalidOperationException($"Die Sicherungsdatei existiert bereits: {target}");
        if (!File.Exists(FullPath))
            throw new InvalidOperationException($"Die Datenbank fehlt: {FullPath}");
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Copy(FullPath, target);
        Check(target);
    }

    /// <summary>Ersetzt die Datenbank. Der bisherige Stand bleibt als Datei daneben erhalten.</summary>
    /// <returns>Pfad des bisherigen Stands oder null.</returns>
    public string? Restore(string source)
    {
        source = Path.GetFullPath(source);
        if (!File.Exists(source))
            throw new InvalidOperationException($"Die Sicherungsdatei fehlt: {source}");
        using var exclusive = Lock();
        Check(source);

        var incoming = FullPath + ".incoming";
        File.Delete(incoming);
        Copy(source, incoming);
        Check(incoming);

        string? previous = null;
        if (File.Exists(FullPath))
        {
            // Über die Sicherungsfunktion, damit auch noch nicht übertragene WAL-Inhalte enthalten sind.
            previous = $"{FullPath}.vor-{DateTime.Now:yyyyMMdd-HHmmss-fff}";
            Copy(FullPath, previous);
        }

        File.Delete(FullPath + "-wal");
        File.Delete(FullPath + "-shm");
        File.Move(incoming, FullPath, overwrite: true);
        return previous;
    }

    private static void Copy(string source, string target)
    {
        using var from = Connect(source, SqliteOpenMode.ReadWrite);
        using var to = Connect(target, SqliteOpenMode.ReadWriteCreate);
        from.BackupDatabase(to);
        // Eigenständige Datei ohne begleitendes WAL.
        Execute(to, "PRAGMA journal_mode = DELETE");
    }

    private static void Check(string file)
    {
        try
        {
            using var connection = Connect(file, SqliteOpenMode.ReadWrite);
            if (Execute(connection, "PRAGMA integrity_check") as string != "ok"
                || Execute(connection, "PRAGMA foreign_key_check") is not null
                || Execute(connection, "SELECT COUNT(*) FROM __EFMigrationsHistory") is not > 0L)
                throw new InvalidOperationException($"Die Datei ist beschädigt: {file}");
        }
        catch (SqliteException ex)
        {
            throw new InvalidOperationException($"Die Datei ist keine gültige Release-Scout-Datenbank: {file}", ex);
        }
    }

    private static SqliteConnection Connect(string file, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = file,
            Mode = mode,
            Pooling = false,
        }.ToString());
        connection.Open();
        return connection;
    }

    private static object? Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
