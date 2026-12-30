using Microsoft.Data.Sqlite;

namespace NewERA.POS.Server;

/// <summary>Backup and restore. SQLite's own copy is used, so changes not yet folded into the file are included.</summary>
public static class DatabaseFiles
{
    private static SqliteConnection Open(string path, SqliteOpenMode mode)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false }.ToString());
        connection.Open();
        return connection;
    }

    public static void Copy(string from, string to)
    {
        using var source = Open(from, SqliteOpenMode.ReadWrite);
        using var destination = Open(to, SqliteOpenMode.ReadWriteCreate);
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                source.BackupDatabase(destination);
                return;
            }
            // Busy or locked: the running server has the database for a moment. The copy does not wait by itself.
            catch (SqliteException ex) when (ex.SqliteErrorCode is 5 or 6 && attempt < 50)
            {
                Thread.Sleep(100);
            }
        }
    }

    /// <summary>Returns where the replaced database was kept, or null if there was none.</summary>
    public static string? Restore(string backup, string database)
    {
        if (!File.Exists(backup)) throw new InvalidOperationException($"There is no file {backup}");
        using (var source = Open(backup, SqliteOpenMode.ReadOnly))
        {
            using var check = source.CreateCommand();
            check.CommandText = "PRAGMA integrity_check";
            var integrity = (string?)check.ExecuteScalar();
            check.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name IN ('orders', 'order_lines', 'menu_items')";
            if (integrity != "ok" || (long)check.ExecuteScalar()! != 3)
                throw new InvalidOperationException($"{backup} is not a good NewERA POS backup. Nothing was changed.");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(database))!);
        string? kept = null;
        if (File.Exists(database))
        {
            kept = $"{database}.{DateTime.Now:yyyyMMdd-HHmmss}.before-restore";
            Copy(database, kept);
        }
        SqliteConnection.ClearAllPools();
        foreach (var suffix in new[] { "", "-wal", "-shm" })
            File.Delete(database + suffix);
        Copy(backup, database);
        return kept;
    }
}
