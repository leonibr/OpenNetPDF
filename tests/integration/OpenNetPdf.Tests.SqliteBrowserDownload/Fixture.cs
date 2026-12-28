using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

internal sealed record Fixture(long Length, string Sha256, long PageSize)
{
    internal const long Size = 500_000_000;
    internal const string FileName = "sqlite-500mb.pdf";
    internal const string ContentType = "application/pdf";
    internal const long RowId = 1;

    internal static Fixture Create(string path, int pageSize)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
        try
        {
            Fixture fixture;
            using (var connection = Open(temporary, SqliteOpenMode.ReadWriteCreate))
            using (var command = connection.CreateCommand())
            {
                command.CommandText = $"PRAGMA page_size = {pageSize}";
                command.ExecuteNonQuery();
                using var transaction = connection.BeginTransaction();
                command.Transaction = transaction;
                command.CommandText = """
                    CREATE TABLE payload (id INTEGER PRIMARY KEY, content BLOB NOT NULL);
                    CREATE TABLE metadata (id INTEGER PRIMARY KEY, sha256 TEXT NOT NULL);
                    INSERT INTO payload (id, content) VALUES (1, zeroblob($size));
                    """;
                command.Parameters.AddWithValue("$size", Size);
                command.ExecuteNonQuery();

                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                using (var blob = new SqliteBlob(connection, "payload", "content", RowId))
                {
                    PdfFixture.Write(blob, hash, Size);
                }

                var digest = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
                command.Parameters.Clear();
                command.CommandText = "INSERT INTO metadata (id, sha256) VALUES (1, $sha256)";
                command.Parameters.AddWithValue("$sha256", digest);
                command.ExecuteNonQuery();
                transaction.Commit();
                fixture = new Fixture(Size, digest, pageSize);
            }

            File.Move(temporary, path);
            return fixture;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    internal static Fixture Load(string path)
    {
        using var connection = Open(path);
        using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT length(content), sha256, page_size
            FROM payload JOIN metadata USING (id) CROSS JOIN pragma_page_size
            WHERE id = 1
            """;
        using var row = command.ExecuteReader();
        if (!row.Read() || row.GetInt64(0) != Size)
            throw new InvalidDataException("Expected one 500 MB fixture.");

        var digest = row.GetString(1);
        if (digest.Length != 64 || !digest.All(Uri.IsHexDigit))
            throw new InvalidDataException("Invalid fixture digest.");
        long pageSize = row.GetInt64(2);
        row.Close();

        using var blob = new SqliteBlob(connection, "payload", "content", RowId, readOnly: true);
        Span<byte> prefix = stackalloc byte[8];
        blob.ReadExactly(prefix);
        if (!prefix.SequenceEqual("%PDF-1.7"u8))
            throw new InvalidDataException("Expected a PDF fixture. Seed a new database for this test.");
        return new Fixture(Size, digest, pageSize);
    }

    internal static SqliteConnection Open(string path, SqliteOpenMode mode = SqliteOpenMode.ReadOnly)
    {
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Mode = mode,
            Pooling = false
        }.ToString());
        try
        {
            connection.Open();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }
}
