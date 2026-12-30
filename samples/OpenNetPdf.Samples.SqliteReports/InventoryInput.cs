using System.Text;
using Microsoft.Data.Sqlite;

internal static class InventoryInput
{
    // The browser benchmark fixture consists of consecutive ASCII <p>...</p>
    // lines. Each field is independently framed. SQLite BLOB reads are native
    // synchronous calls, so the sample bounds each read and checks cancellation.
    internal static void Read(bool single, bool bufferInput, string connectionString, Action<string> addLine,
        CancellationToken cancellationToken)
    {
        const int maxInputBytes = 3_240_000;
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = single
            ? "SELECT rowid FROM whole ORDER BY rowid"
            : "SELECT rowid FROM items ORDER BY rowid";
        using var rows = command.ExecuteReader();
        var buffer = new byte[8192];
        var paragraph = new byte[256];
        List<byte[]>? buffered = bufferInput ? new() : null;
        long bytes = 0;
        int fields = 0;
        while (rows.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (++fields > (single ? 1 : 500))
                throw new InvalidDataException("Unexpected number of inventory fields.");

            using var field = new SqliteBlob(connection, single ? "whole" : "items", "html", rows.GetInt64(0), readOnly: true);
            if (field.Length <= 0 || field.Length > maxInputBytes - bytes)
                throw new InvalidDataException("The inventory fixture exceeds its input budget.");
            bytes += field.Length;
            if (buffered is null)
            {
                ParseField(field, buffer, paragraph, addLine, cancellationToken);
                continue;
            }

            // Control only. Retain all fields in order before starting layout.
            var data = new byte[field.Length];
            for (int offset = 0; offset < data.Length; offset += buffer.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                field.ReadExactly(data, offset, Math.Min(buffer.Length, data.Length - offset));
            }
            buffered.Add(data);
        }

        if (fields != (single ? 1 : 500) || bytes != maxInputBytes)
            throw new InvalidDataException("Unexpected inventory fixture size.");

        if (buffered is null)
            return;
        foreach (var data in buffered)
        {
            using var input = new MemoryStream(data, writable: false);
            ParseField(input, buffer, paragraph, addLine, cancellationToken);
        }
    }

    private static void ParseField(Stream input, byte[] buffer, byte[] paragraph,
        Action<string> addLine, CancellationToken cancellationToken)
    {
        int length = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = input.Read(buffer);
            if (count == 0)
                break;

            for (int index = 0; index < count; index++)
            {
                if (length == paragraph.Length)
                    throw new InvalidDataException("Inventory paragraph exceeds its byte budget.");
                paragraph[length++] = buffer[index];
                if (length < 4 || !paragraph.AsSpan(length - 4, 4).SequenceEqual("</p>"u8))
                    continue;

                if (length <= 7 || !paragraph.AsSpan(0, 3).SequenceEqual("<p>"u8))
                    throw new InvalidDataException("Expected a nonempty inventory paragraph.");
                var text = paragraph.AsSpan(3, length - 7);
                foreach (byte value in text)
                    if (value is < 32 or > 126 or (byte)'<' or (byte)'>' or (byte)'&')
                        throw new InvalidDataException("Expected plain ASCII inventory text.");
                addLine(Encoding.ASCII.GetString(text));
                length = 0;
            }
        }

        if (length != 0)
            throw new InvalidDataException("Incomplete inventory paragraph.");
    }
}
