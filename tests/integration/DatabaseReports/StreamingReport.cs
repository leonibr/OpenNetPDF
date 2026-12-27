using System.Buffers.Text;
using System.Diagnostics;
using Microsoft.Data.Sqlite;
using OpenNetPdf;

internal static class StreamingReport
{
    // Reopening the same incremental SQLite handle avoids allocating a stream
    // wrapper per row. The connection and active statement outlive this cursor.
    private sealed class Cursor(SqliteConnection db, string table) : IDisposable
    {
        private SQLitePCL.sqlite3_blob? handle;
        private int position, size;

        internal void Open(long row)
        {
            int rc = handle is null
                ? SQLitePCL.raw.sqlite3_blob_open(db.Handle, "main", table, "html", row, 0, out handle)
                : SQLitePCL.raw.sqlite3_blob_reopen(handle, row);
            SqliteException.ThrowExceptionForRC(rc, db.Handle);
            size = SQLitePCL.raw.sqlite3_blob_bytes(handle);
            position = 0;
        }

        internal bool HasData => position < size;

        internal int Read(Span<byte> buffer)
        {
            int count = Math.Min(buffer.Length, size - position);
            int rc = SQLitePCL.raw.sqlite3_blob_read(handle, buffer[..count], position);
            SqliteException.ThrowExceptionForRC(rc, db.Handle);
            position += count;
            return count;
        }

        public void Dispose() => handle?.Dispose();
    }

    // Same 8 KiB SQLite read buffer and cache size as the preceding Linux trial.
    // Concurrent requests get independent slots. Only one cleared slot is retained.
    internal sealed class InputBuffers
    {
        private byte[]? spare = new byte[8192];
        internal byte[] Take() => Interlocked.Exchange(ref spare, null) ?? new byte[8192];
        internal void Return(byte[] bytes)
        {
            Array.Clear(bytes);
            Interlocked.CompareExchange(ref spare, bytes, null);
        }
    }

    internal static async Task Serve(HttpContext context, string connection, string table,
        PdfDocumentBuilder.ForwardText.Template template, InputBuffers? buffers, Task? firstPageRead, CancellationToken token)
    {
        long start = GC.GetTotalAllocatedBytes(true);
        var clock = Stopwatch.StartNew();
        int rows = 0, input = 0, lines = 0;
        byte[]? rented = null;
        double layout = 0, first = 0;
        try
        {
            await using var db = new SqliteConnection(connection);
            await db.OpenAsync(token);
            await using var cmd = db.CreateCommand();
            // This sequential scan has little reuse. Bound the connection page cache.
            cmd.CommandText = buffers is null ? "PRAGMA cache_size=-256" : "PRAGMA cache_size=-16";
            await cmd.ExecuteNonQueryAsync(token);
            // Selecting just rowid avoids SQLite materializing a large TEXT value.
            cmd.CommandText = $"SELECT rowid FROM {table} ORDER BY rowid";
            await using var reader = await cmd.ExecuteReaderAsync(token);
            var response = context.Response;
            response.ContentType = "application/pdf";
            response.Headers.ContentDisposition = "attachment; filename=inventory.pdf";
            using var writer = new PdfDocumentBuilder.ForwardText(response.Body,
                new PdfBuildOptions { MaxLifetimeTextCodeUnits = 8_000_000, MaxWorkPerOperation = 500_000_000,
                    MaxLifetimeWork = 1_000_000_000, MaxAccountedStorageBytes = 512L << 20 },
                new PdfSaveOptions { LeaveOpen = true }, template);
            using var cursor = new Cursor(db, table);
            var buffer = rented = buffers?.Take() ?? new byte[8192];
            var paragraph = new byte[256];
            int length = 0;
            while (await reader.ReadAsync(token))
            {
                rows++;
                cursor.Open(reader.GetInt64(0));
                if (rows == 1) await writer.BeginAsync(token);
                // SQLite performs synchronous native reads. Check the token on
                // each bounded chunk, and await HTTP writes before advancing.
                while (cursor.HasData)
                {
                    token.ThrowIfCancellationRequested();
                    int count = cursor.Read(buffer);
                    if (count == 0) throw new EndOfStreamException();
                    input = checked(input + count);
                    for (int i = 0; i < count; i++)
                    {
                        int end = buffer.AsSpan(i, count - i).IndexOf((byte)'>');
                        int take = end < 0 ? count - i : end + 1;
                        if (take > paragraph.Length - length) throw new InvalidDataException("Paragraph too long.");
                        buffer.AsSpan(i, take).CopyTo(paragraph.AsSpan(length));
                        length += take;
                        i += take - 1;
                        if (end < 0 || length <= 3) continue;
                        if (length <= 7 || !paragraph.AsSpan(0, 3).SequenceEqual("<p>"u8) ||
                            !paragraph.AsSpan(length - 4, 4).SequenceEqual("</p>"u8) ||
                            paragraph.AsSpan(3, length - 7).IndexOfAny((byte)'<', (byte)'&') >= 0)
                            throw new InvalidDataException("Expected plain ASCII paragraphs.");
                        if (lines == 0)
                        {
                            writer.BeginPage(612, 792);
                            writer.DrawLine("Inventory report"u8, 35, 750, 10);
                        }
                        writer.DrawLine(paragraph.AsSpan(3, length - 7), 35, 750 - 17 * ++lines, 10);
                        length = 0;
                        if (lines < 40) continue;
                        Footer(writer);
                        if (writer.Pages == 0) layout = clock.Elapsed.TotalMilliseconds;
                        await writer.EndPageAsync(token);
                        lines = 0;
                        if (writer.Pages == 1)
                        {
                            first = clock.Elapsed.TotalMilliseconds;
                            Console.WriteLine(FormattableString.Invariant($"FIRST {rows} {input} {writer.Written}"));
                            if (firstPageRead is not null)
                                await firstPageRead.WaitAsync(TimeSpan.FromSeconds(15), token);
                        }
                    }
                }
                if (length != 0) throw new InvalidDataException("Truncated paragraph.");
            }
            if (lines > 0)
            {
                Footer(writer);
                await writer.EndPageAsync(token);
            }
            await writer.CompleteAsync(token);
            await response.CompleteAsync();
            Console.WriteLine(FormattableString.Invariant($"RESULT {rows} {writer.Pages} {input} {layout:F2} {first:F2} {clock.Elapsed.TotalMilliseconds:F2} {GC.GetTotalAllocatedBytes(true)-start} {writer.Written}"));
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            Console.WriteLine($"ERROR {rows} {input} {error.GetType().Name} {error.Message.ReplaceLineEndings(" ")}");
            if (context.Response.HasStarted) context.Abort();
            throw;
        }
        finally
        {
            if (rented is not null) buffers?.Return(rented);
        }
    }

    private static void Footer(PdfDocumentBuilder.ForwardText writer)
    {
        Span<byte> text = stackalloc byte[16];
        "Page "u8.CopyTo(text);
        if (!Utf8Formatter.TryFormat(writer.Pages + 1, text[5..], out int count)) throw new InvalidOperationException();
        writer.DrawLine(text[..(count + 5)], 35, 53, 10);
    }
}
