using System.IO.Compression;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Diagnostics;
using System.Text;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Experimental forward-only text document. The caller owns the output stream.
    // The font is declared once. Only one page and a bounded offset table survive a write.
    internal sealed class ForwardText : IDisposable
    {
        private readonly PdfDocumentBuilder owner;
        private readonly Stream output;
        private readonly PdfSaveOptions save;
        private readonly long started = Stopwatch.GetTimestamp();
        internal sealed class Workspace
        {
            internal readonly byte[] Buffer = new byte[131072];
            internal byte[]? Compressed;
            internal MemoryStream? Destination;
            internal ManagedReportDeflater? Deflater;
            internal readonly long[] Offsets = new long[20009];
        }

        private readonly Workspace workspace;
        private readonly Template? template;
        private readonly byte[] buffer;
        private readonly char[] scratch = new char[256];
        private readonly long[] offsets;
        private int used, lengthSlot, body;
        private int previousX, previousY, previousSize, leading;
        private readonly int managed;
        private int Round => template?.Round ?? 0;
        private const int CompressedCapacity = 150000;
        private long work, characters;
        private bool active, failed, completed, disposed;
        internal int Pages { get; private set; }
        internal long Written { get; private set; }

        internal ForwardText(Stream output, PdfBuildOptions limits, PdfSaveOptions save, Template? template = null, int managedTrial = 0)
        {
            if (!output.CanWrite || !save.LeaveOpen || save.MaxOutputBytes <= 0 || save.Deadline <= TimeSpan.Zero)
                throw new ArgumentException("Expected writable, caller-owned output with positive limits.");
            if (template?.Round > 0 && limits.MaxAccountedStorageBytes < 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits));
            if (limits.MaxPages is < 1 or > 10000 || limits.MaxAccountedStorageBytes < 512 * 1024)
                throw new ArgumentOutOfRangeException(nameof(limits));
            managed = template?.ManagedTrial ?? managedTrial;
            if (managed is < 0 or > 10) throw new ArgumentOutOfRangeException(nameof(managedTrial));
            this.output = output;
            this.save = save;
            owner = Create(limits);
            this.template = template;
            workspace = template?.Take() ?? new Workspace();
            buffer = workspace.Buffer;
            offsets = workspace.Offsets;
        }

        // The catalog and font objects are identical across all reports
        // using the same validated font. No page or user data enters this cache.
        internal enum FontMode { Identity, ABeeZeeHex, ABeeZeeLiteral, Helvetica }

        internal sealed class Template
        {
            // The template retains at most one cleared workspace. Each concurrent
            // writer owns its buffers until every outstanding write has completed.
            private Workspace? spare;
            internal Workspace Take() => Interlocked.Exchange(ref spare, null) ?? new Workspace();
            internal void Return(Workspace slot) => Interlocked.CompareExchange(ref spare, slot, null);

            private readonly byte[] prefix;
            private readonly long[] positions;

            internal readonly FontMode Mode;
            internal readonly int ManagedTrial;
            internal readonly int Round;
            internal bool UseRelativeMoves { get; private init; }
            internal int FirstPage => positions.Length;

            private Template(ForwardText writer, FontMode mode, int round)
            {
                prefix = writer.buffer[..writer.used];
                Mode = mode;
                ManagedTrial = writer.managed;
                Round = round;
                positions = writer.offsets[..(mode switch { FontMode.Identity => 9, FontMode.Helvetica => 4, _ => 6 })];
                // PrepareAsync disposes the seed writer before returning this template.
                spare = writer.workspace;
            }

            internal static async Task<Template> PrepareAsync(Stream? input, FontMode mode, int round, bool useRelativeMoves, int managedTrial, CancellationToken cancellationToken)
            {
                if (round is < 0 or > 10 || (round != 0 && mode != FontMode.ABeeZeeLiteral))
                    throw new ArgumentOutOfRangeException(nameof(round));
                using var writer = new ForwardText(Stream.Null, new PdfBuildOptions { MaxPages = 1 },
                    new PdfSaveOptions { LeaveOpen = true }, managedTrial: managedTrial);
                writer.AppendBytes("%PDF-1.7\n"u8);
                writer.offsets[1] = writer.used;
                writer.AppendBytes("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n"u8);
                cancellationToken.ThrowIfCancellationRequested();
                if (mode == FontMode.Helvetica)
                {
                    writer.offsets[3] = writer.used;
                    writer.AppendBytes("3 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>\nendobj\n"u8);
                    return new Template(writer, mode, round) { UseRelativeMoves = useRelativeMoves };
                }
                var font = await writer.owner.EmbedTrueTypeFontAsync(input ?? throw new ArgumentNullException(nameof(input)), new PdfFontOptions { MaxInputBytes = 65536 }, cancellationToken).ConfigureAwait(false);
                if (font.Metrics is not { IsCff: false }) throw new NotSupportedException();
                if (mode is FontMode.ABeeZeeHex or FontMode.ABeeZeeLiteral)
                {
                    // This experiment only accepts the repository's validated Latin fixture.
                    var m = font.Metrics;
                    if (m.Name != "ABeeZee-Regular" || m.Widths.Length != 95) throw new NotSupportedException();
                    void Metric(decimal value)
                    {
                        Span<char> chars = stackalloc char[32];
                        writer.AppendAscii(chars[..Scalar(value, chars)]);
                    }
                    writer.offsets[3] = writer.used;
                    writer.AppendBytes("3 0 obj\n<< /Type /Font /Subtype /TrueType /BaseFont /ABeeZee-Regular /Encoding /WinAnsiEncoding /FirstChar 32 /LastChar 126 /Widths ["u8);
                    foreach (var width in m.Widths)
                    {
                        Metric(width);
                        writer.AppendBytes(" "u8);
                    }
                    writer.AppendBytes("] /FontDescriptor 4 0 R >>\nendobj\n"u8);
                    writer.offsets[4] = writer.used;
                    writer.AppendBytes("4 0 obj\n<< /Type /FontDescriptor /FontName /ABeeZee-Regular /Flags 32 /FontBBox ["u8);
                    Metric(m.XMin); writer.AppendBytes(" "u8); Metric(m.YMin);
                    writer.AppendBytes(" "u8); Metric(m.XMax); writer.AppendBytes(" "u8); Metric(m.YMax);
                    writer.AppendBytes("] /ItalicAngle "u8); Metric(m.ItalicAngle);
                    writer.AppendBytes(" /Ascent "u8); Metric(m.Ascent);
                    writer.AppendBytes(" /Descent "u8); Metric(m.Descent);
                    writer.AppendBytes(" /CapHeight "u8); Metric(m.CapHeight);
                    writer.AppendBytes(" /StemV "u8); Metric(m.StemV);
                    writer.AppendBytes(" /FontFile2 5 0 R >>\nendobj\n"u8);
                    writer.offsets[5] = writer.used;
                    int stored = round >= 6 ? writer.Compress(font.Program[..font.Length], CompressionLevel.SmallestSize, cancellationToken) : font.Length;
                    writer.AppendBytes("5 0 obj\n<< /Length "u8); writer.Number(stored);
                    if (round >= 6) writer.AppendBytes(" /Filter /FlateDecode"u8);
                    writer.AppendBytes(" /Length1 "u8); writer.Number(font.Length);
                    writer.AppendBytes(" >>\nstream\n"u8);
                    writer.AppendBytes(round >= 6 ? writer.workspace.Compressed.AsSpan(0, stored) : font.Program[..font.Length]);
                    writer.AppendBytes("\nendstream\nendobj\n"u8);
                    return new Template(writer, mode, round) { UseRelativeMoves = useRelativeMoves };
                }
                writer.owner.EmitFontObjects(new SavedFont(new FontUse(font, 1), 3), writer.offsets, () => writer.used,
                    writer.AppendAscii, writer.AppendBytes, amount =>
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        writer.owner.ChargeContentWork(amount, ref writer.work, "SaveAsync");
                    }, "SaveAsync");
                return new Template(writer, mode, round) { UseRelativeMoves = useRelativeMoves };
            }

            internal void CopyTo(ForwardText writer)
            {
                writer.AppendBytes(prefix);
                positions.CopyTo(writer.offsets, 0);
            }
        }

        internal async ValueTask BeginAsync(CancellationToken cancellationToken)
        {
            if (template is null || used != 0 || active || failed || completed) throw new InvalidOperationException();
            failed = true;
            template.CopyTo(this);
            await FlushAsync(cancellationToken).ConfigureAwait(false);
            active = true;
            failed = false;
        }

        internal void BeginPage(int width, int height)
        {
            if (!active || failed || completed || body != 0 || width is < 1 or > 14400 || height is < 1 or > 14400)
                throw new InvalidOperationException();
            if (Round >= 8 && (width != 612 || height != 792)) throw new InvalidDataException();
            if (Pages >= owner.options.MaxPages) throw ContentLimit("MaxPages", "SaveAsync");
            var page = template!.FirstPage + 2 * Pages;
            offsets[page] = Written;
            Number(page);
            if (Round >= 9) AppendBytes(" 0 obj\n<</Type/Page/Parent 2 0 R/Contents "u8);
            else
            {
                AppendBytes(" 0 obj\n<< /Type /Page /Parent 2 0 R "u8);
                if (Round < 8)
                {
                    AppendBytes("/MediaBox [0 0 "u8);
                    Number(width);
                    AppendBytes(" "u8);
                    Number(height);
                    AppendBytes("] "u8);
                }
                if (Round < 7) AppendBytes("/Resources << /Font << /F1 3 0 R >> >> "u8);
                AppendBytes("/Contents "u8);
            }
            Number(page + 1);
            AppendBytes(" 0 R >>\nendobj\n"u8);
            offsets[page + 1] = Written + used;
            Number(page + 1);
            AppendBytes(Round >= 9 ? " 0 obj\n<</Filter/FlateDecode/Length "u8 :
                Round > 0 ? " 0 obj\n<< /Filter /FlateDecode /Length "u8 : " 0 obj\n<< /Length "u8);
            lengthSlot = used;
            AppendBytes(Round >= 9 ? "      >>\nstream\n"u8 : "          >>\nstream\n"u8);
            body = used;
        }

        // Each printable CID becomes four ASCII hex digits in the content stream.
        private static readonly uint[] codes = MakeCodes();

        private static uint[] MakeCodes()
        {
            ReadOnlySpan<byte> hex = "0123456789ABCDEF"u8;
            var result = new uint[127];
            for (int i = 32; i < result.Length; i++)
                result[i] = 0x3030u | ((uint)hex[i >> 4] << 16) | ((uint)hex[i & 15] << 24);
            return result;
        }

        internal void DrawLine(ReadOnlySpan<byte> ascii, int x, int y, int size)
        {
            if (body == 0 || failed || ascii.IsEmpty || ascii.ContainsAnyExceptInRange((byte)32, (byte)126))
                throw new InvalidDataException("Expected a printable ASCII line inside a page.");
            if (ascii.Length > owner.options.MaxTextCodeUnitsPerRun || ascii.Length > owner.options.MaxLifetimeTextCodeUnits - characters)
                throw new InvalidDataException("Text limit exceeded.");
            characters += ascii.Length;
            if (buffer.Length - used < 128) throw new InvalidDataException("Page buffer exhausted.");
            bool nextLine = false;
            if (Round < 4 || used == body)
            {
                AppendBytes(managed >= 8 ? "BT\n/F1 "u8 : "q\nBT\n/F1 "u8);
                Number(size);
                AppendBytes(managed >= 8 ? " Tf\n"u8 : " Tf\n1 0 0 1 "u8);
                Number(x);
                AppendBytes(" "u8);
                Number(y);
                AppendBytes(managed >= 8 ? " Td\n"u8 : " Tm\n"u8);
                leading = 0;
            }
            else
            {
                if (previousSize != size)
                {
                    AppendBytes("/F1 "u8);
                    Number(size);
                    AppendBytes(" Tf\n"u8);
                }
                int dy = checked(previousY - y);
                if (Round >= 5 && !template!.UseRelativeMoves && previousX == x)
                {
                    if (dy != leading)
                    {
                        Number(dy);
                        AppendBytes(" TL\n"u8);
                        leading = dy;
                    }
                    nextLine = true;
                }
                else
                {
                    Number(checked(x - previousX));
                    AppendBytes(" "u8);
                    Number(checked(-dy));
                    AppendBytes(" Td\n"u8);
                }
            }
            previousSize = size;
            previousX = x;
            previousY = y;
            if (ascii.Length > (buffer.Length - used - 32) / 4) throw new InvalidDataException("Page buffer exhausted.");
            if (template!.Mode is FontMode.Helvetica or FontMode.ABeeZeeLiteral)
            {
                AppendBytes("("u8);
                if (managed >= 9 && ascii.IndexOfAny((byte)'(', (byte)')', (byte)'\\') < 0)
                    AppendBytes(ascii);
                else
                {
                    foreach (var c in ascii)
                    {
                        if (c is (byte)'(' or (byte)')' or (byte)'\\') buffer[used++] = (byte)'\\';
                        buffer[used++] = c;
                    }
                }
                AppendBytes(nextLine ? ") '\n"u8 : ") Tj\n"u8);
                if (Round < 4) AppendBytes("ET\nQ\n"u8);
                return;
            }
            AppendBytes("<"u8);
            foreach (var c in ascii)
            {
                if (template.Mode == FontMode.ABeeZeeHex)
                {
                    System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(used), (ushort)(codes[c] >> 16));
                    used += 2;
                    continue;
                }
                System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(used), codes[c]);
                used += 4;
            }
            AppendBytes("> Tj\nET\nQ\n"u8);
        }

        internal async ValueTask EndPageAsync(CancellationToken cancellationToken)
        {
            if (body == 0 || failed) throw new InvalidOperationException();
            failed = true;
            if (Round >= 4 && used != body) AppendBytes(managed >= 8 ? "ET\n"u8 : "ET\nQ\n"u8);
            if (used - body > owner.options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", "SaveAsync");
            if (Round > 0)
            {
                CheckBoundary(cancellationToken, started, save.Deadline, "SaveAsync");
                var length = Compress(buffer.AsSpan(body, used - body), Round switch
                {
                    1 => CompressionLevel.Fastest,
                    2 => CompressionLevel.Optimal,
                    _ => CompressionLevel.SmallestSize
                }, cancellationToken);
                if (length > buffer.Length - body - 32) throw new InvalidDataException("Compressed page too large.");
                used = body;
                AppendBytes(workspace.Compressed.AsSpan(0, length));
            }
            if (!Utf8Formatter.TryFormat(used - body, buffer.AsSpan(lengthSlot, Round >= 9 ? 6 : 9), out _)) throw new InvalidOperationException();
            AppendBytes("\nendstream\nendobj\n"u8);
            await FlushAsync(cancellationToken).ConfigureAwait(false);
            Pages++;
            body = 0;
            failed = false;
        }

        internal async ValueTask CompleteAsync(CancellationToken cancellationToken)
        {
            if (body != 0 || failed || completed || Pages == 0) throw new InvalidOperationException();
            failed = true;
            offsets[2] = Written;
            AppendBytes("2 0 obj\n<< /Type /Pages /Kids ["u8);
            for (int i = 0; i < Pages; i++)
            {
                Number(template!.FirstPage + 2 * i);
                AppendBytes(" 0 R "u8);
                if (used >= 65536) await FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            AppendBytes("] /Count "u8);
            Number(Pages);
            if (Round >= 7) AppendBytes(" /Resources << /Font << /F1 3 0 R >> >>"u8);
            if (Round >= 8) AppendBytes(" /MediaBox [0 0 612 792]"u8);
            AppendBytes(" >>\nendobj\n"u8);
            var xref = Written + used;
            var count = template!.FirstPage + 2 * Pages;
            if (Round == 10)
            {
                await FlushAsync(cancellationToken).ConfigureAwait(false);
                WriteCrossReference(count, xref, cancellationToken);
                await FlushAsync(cancellationToken).ConfigureAwait(false);
                completed = true;
                failed = false;
                return;
            }
            AppendBytes("xref\n0 "u8);
            Number(count);
            AppendBytes("\n0000000000 65535 f \n"u8);
            for (int i = 1; i < count; i++)
            {
                AppendAscii(scratch.AsSpan(0, FormatAsyncOffset(scratch, offsets[i])));
                if (used >= 65536) await FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            AppendAscii(scratch.AsSpan(0, FormatAsyncMultiTrailer(scratch, count, xref)));
            await FlushAsync(cancellationToken).ConfigureAwait(false);
            completed = true;
            failed = false;
        }

        // This fixed-size memory stream never owns external resources. It stays with the
        // workspace so every page gets a fresh zlib member without a new output array.
        private MemoryStream Destination()
        {
            workspace.Compressed ??= new byte[CompressedCapacity];
            var outputBuffer = workspace.Destination ??= new MemoryStream(workspace.Compressed, writable: true);
            outputBuffer.SetLength(0);
            return outputBuffer;
        }

        private int Compress(ReadOnlySpan<byte> data, CompressionLevel level, CancellationToken token)
        {
            owner.ChargeContentWork(data.Length, ref work, "SaveAsync");
            if (managed != 0) return EncodeManaged(data, token);
            var destination = Destination();
            using (var encoder = new ZLibStream(destination, level, leaveOpen: true))
                encoder.Write(data);
            return checked((int)destination.Length);
        }

        private int EncodeManaged(ReadOnlySpan<byte> data, CancellationToken token)
        {
            workspace.Deflater ??= new ManagedReportDeflater();
            workspace.Compressed ??= new byte[CompressedCapacity];
            return workspace.Deflater.Encode(data, workspace.Compressed, managed, token);
        }

        private void WriteCrossReference(int id, long position, CancellationToken token)
        {
            offsets[id] = position;
            owner.ChargeContentWork(7L * (id + 1), ref work, "SaveAsync");
            int length;
            if (managed != 0)
            {
                // Final operation only. Pack seven-byte entries over the eight-byte
                // offset table, reading each offset before overwriting its bytes.
                var packed = System.Runtime.InteropServices.MemoryMarshal.AsBytes(offsets.AsSpan())[..(7 * (id + 1))];
                packed[..7].Clear();
                packed[5] = packed[6] = 255;
                for (int i = 1; i <= id; i++)
                {
                    if ((i & 255) == 0) token.ThrowIfCancellationRequested();
                    uint offset = checked((uint)offsets[i]);
                    var entry = packed.Slice(i * 7, 7);
                    entry[0] = 1;
                    BinaryPrimitives.WriteUInt32BigEndian(entry[1..], offset);
                    entry[5] = entry[6] = 0;
                }
                length = EncodeManaged(packed, token);
            }
            else
            {
                var destination = Destination();
                using (var encoder = new ZLibStream(destination, CompressionLevel.SmallestSize, leaveOpen: true))
                {
                    Span<byte> entry = stackalloc byte[7];
                    entry.Clear();
                    entry[5] = entry[6] = 255;
                    encoder.Write(entry);
                    entry.Clear();
                    entry[0] = 1;
                    for (int i = 1; i <= id; i++)
                    {
                        if ((i & 255) == 0) token.ThrowIfCancellationRequested();
                        BinaryPrimitives.WriteUInt32BigEndian(entry[1..], checked((uint)offsets[i]));
                        encoder.Write(entry);
                    }
                }
                length = checked((int)destination.Length);
            }
            if (length > buffer.Length - 256) throw new InvalidDataException();
            Number(id);
            AppendBytes(" 0 obj\n<< /Type /XRef /Root 1 0 R /W [1 4 2] /Size "u8);
            Number(id + 1);
            AppendBytes(" /Filter /FlateDecode /Length "u8);
            Number(length);
            AppendBytes(" >>\nstream\n"u8);
            AppendBytes(workspace.Compressed.AsSpan(0, length));
            AppendBytes("\nendstream\nendobj\nstartxref\n"u8);
            if (!Utf8Formatter.TryFormat(position, buffer.AsSpan(used), out var digits)) throw new InvalidDataException();
            used += digits;
            AppendBytes("\n%%EOF\n"u8);
        }

        private void Number(int n)
        {
            if (!Utf8Formatter.TryFormat(n, buffer.AsSpan(used), out var length)) throw new InvalidDataException();
            used += length;
        }

        private void AppendAscii(ReadOnlySpan<char> text) => used += Encoding.ASCII.GetBytes(text, buffer.AsSpan(used));

        private void AppendBytes(ReadOnlySpan<byte> bytes)
        {
            bytes.CopyTo(buffer.AsSpan(used));
            used += bytes.Length;
        }

        private async ValueTask FlushAsync(CancellationToken cancellationToken)
        {
            CheckBoundary(cancellationToken, started, save.Deadline, "SaveAsync");
            if (used > save.MaxOutputBytes - Written) throw ContentLimit("MaxOutputBytes", "SaveAsync");
            owner.ChargeContentWork(used, ref work, "SaveAsync");
            await output.WriteAsync(buffer.AsMemory(0, used), cancellationToken).ConfigureAwait(false);
            Written += used;
            used = 0;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = failed = true;
            workspace.Deflater?.Clear();
            Array.Clear(buffer);
            Array.Clear(offsets);
            if (workspace.Compressed is { } compressed) Array.Clear(compressed);
            template?.Return(workspace);
            owner.Dispose();
        }
    }
}
