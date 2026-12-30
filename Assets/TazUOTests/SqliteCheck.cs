using System;
using System.IO;
using Microsoft.Data.Sqlite;

namespace MobileUO.TazUOTests
{
    /// <summary>Writes a small database, reopens it and reads it back, the way TazUO stores player data.</summary>
    internal static class SqliteCheck
    {
        public static string Run(string folder)
        {
            string path = Path.Combine(folder, "sqlite-check.db");
            File.Delete(path);

            try
            {
                using (var connection = new SqliteConnection("Data Source=" + path))
                {
                    connection.Open();
                    Execute(connection, "CREATE TABLE things (id INTEGER PRIMARY KEY, name TEXT NOT NULL, data BLOB)");

                    using SqliteTransaction transaction = connection.BeginTransaction();
                    for (int i = 0; i < 100; i++)
                    {
                        using SqliteCommand insert = connection.CreateCommand();
                        insert.Transaction = transaction;
                        insert.CommandText = "INSERT OR REPLACE INTO things VALUES ($id, $name, $data)";
                        insert.Parameters.AddWithValue("$id", i);
                        insert.Parameters.AddWithValue("$name", "thing é " + i);
                        insert.Parameters.AddWithValue("$data", new byte[] { (byte)i, 0, 255 });
                        insert.ExecuteNonQuery();
                    }
                    transaction.Commit();
                }

                SqliteConnection.ClearAllPools();

                using (var connection = new SqliteConnection("Data Source=" + path))
                {
                    connection.Open();
                    using SqliteCommand select = connection.CreateCommand();
                    select.CommandText = "SELECT id, name, data, sqlite_version() FROM things ORDER BY id";
                    using SqliteDataReader reader = select.ExecuteReader();

                    int rows = 0;
                    string version = "";
                    while (reader.Read())
                    {
                        var data = (byte[])reader[2];
                        if (reader.GetInt32(0) != rows || reader.GetString(1) != "thing é " + rows || data.Length != 3 || data[0] != rows)
                            throw new InvalidDataException("Row " + rows + " came back changed");
                        version = reader.GetString(3);
                        rows++;
                    }

                    return rows == 100 ? "sqlite ok, version " + version : throw new InvalidDataException(rows + " rows, expected 100");
                }
            }
            finally
            {
                SqliteConnection.ClearAllPools();
                File.Delete(path);
            }
        }

        private static void Execute(SqliteConnection connection, string sql)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = sql;
            command.ExecuteNonQuery();
        }
    }
}
