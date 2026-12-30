using Microsoft.Data.Sqlite;

namespace NewERA.POS.Server;

/// <summary>One open connection and transaction.</summary>
internal sealed class Db(SqliteConnection connection, SqliteTransaction transaction)
{
    private SqliteCommand Command(string sql, object?[] values)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = sql;
        for (var index = 0; index < values.Length; index++)
            command.Parameters.AddWithValue($"@p{index}", values[index] ?? DBNull.Value);
        return command;
    }

    public int Execute(string sql, params object?[] values)
    {
        using var command = Command(sql, values);
        return command.ExecuteNonQuery();
    }

    /// <summary>Runs an insert and returns the number given to the new row.</summary>
    public long Insert(string sql, params object?[] values)
    {
        using var command = Command(sql + "; SELECT last_insert_rowid()", values);
        return (long)command.ExecuteScalar()!;
    }

    public long Number(string sql, params object?[] values)
    {
        using var command = Command(sql, values);
        return Convert.ToInt64(command.ExecuteScalar() ?? 0L);
    }

    public List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params object?[] values)
    {
        using var command = Command(sql, values);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }
}
