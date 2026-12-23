namespace PdfLibrary;

// Rows is the finite expected image/block height, including when the PDF Rows
// entry was zero. Container-specific options are never inferred from PDF flags.
internal sealed record CcittDecodeParameters(int Columns, int Rows, int K = 0,
    bool EndOfLine = false, bool EncodedByteAlign = false, bool EndOfBlock = true,
    bool BlackIs1 = false, bool TiffModifiedHuffman = false,
    bool ReverseFillOrder = false, bool TiffEolByteAlign = false);

// Original managed implementation of ITU T.4 4.1/4.2 and T.6 2.2/2.4.
// Only one decoded row and reference changing-element positions are retained.
// Samples are canonical visual Gray1 (black 0, white 1); BlackIs1 is an
// encoded PDF dictionary convention, not an extra inversion of these samples.
internal sealed partial class CcittDecoder : IImageRowDecoder
{
    private ReadOnlyMemory<byte> data;
    private readonly CcittDecodeParameters parameters;
    private readonly ImageCodecBudget budget;
    private byte[]? row;
    private int[]? reference;
    private long bitPosition;
    private long reserved;
    private int referenceCount, rowNumber;
    private bool completed, disposed, failed;

    public int Width => parameters.Columns;
    public int Height => parameters.Rows;
    public int Components => 1;
    public int Precision => 1;
    public bool HasAlpha => false;

    internal static CcittDecoder Open(ReadOnlyMemory<byte> encoded,
        CcittDecodeParameters parameters, ImageCodecBudget budget)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(budget);
        budget.Check();
        if (parameters.Columns <= 0 || parameters.Rows <= 0) throw budget.Malformed();
        if (parameters.Columns > budget.Limits.MaxImageDimension ||
            parameters.Rows > budget.Limits.MaxImageDimension)
            throw budget.Limit("MaxImageDimension");
        if ((long)parameters.Columns * parameters.Rows > budget.Limits.MaxImagePixels)
            throw budget.Limit("MaxImagePixels");
        if (parameters.Columns > budget.Limits.MaxImageRowBytes)
            throw budget.Limit("MaxImageRowBytes");
        if (parameters.Columns > Array.MaxLength)
            throw budget.Limit("MaxImageDimension");
        if (encoded.Length > budget.Limits.MaxImageEncodedBytes)
            throw budget.Limit("MaxImageEncodedBytes");
        if (parameters.TiffModifiedHuffman && (parameters.K != 0 ||
            parameters.EndOfLine || parameters.EndOfBlock || parameters.TiffEolByteAlign))
            throw new ArgumentException("Modified Huffman requires its TIFF row framing.", nameof(parameters));
        if (parameters.TiffEolByteAlign && (!parameters.EndOfLine ||
            parameters.K < 0 || parameters.EncodedByteAlign))
            throw new ArgumentException("TIFF EOL alignment requires T.4 EOL framing.", nameof(parameters));
        // Include CLR array headers and the retained cursor/parameter handles.
        var bytes = checked(512L + 32 + parameters.Columns + 32 + 4L * parameters.Columns);
        budget.Reserve(bytes);
        try { return new CcittDecoder(encoded, parameters, budget, bytes); }
        catch { budget.Release(bytes); throw; }
    }

    private CcittDecoder(ReadOnlyMemory<byte> data, CcittDecodeParameters parameters,
        ImageCodecBudget budget, long reserved)
    {
        this.data = data; this.parameters = parameters; this.budget = budget;
        this.reserved = reserved;
        // Checkpoints bracket allocation initialization; initialization work is
        // charged in <=1024-byte chunks through the shared budget.
        budget.Work(parameters.Columns);
        row = new byte[parameters.Columns];
        budget.Work(checked(4L * parameters.Columns));
        reference = new int[parameters.Columns];
        budget.Check();
    }

    public bool ReadRow(Span<byte> destination)
    {
        EnsureUsable();
        if (destination.Length < Width) throw new ArgumentException("The row buffer is too short.", nameof(destination));
        if (rowNumber == Height) { Complete(); return false; }
        var rowStart=bitPosition;
        try
        {
            budget.Check();
            if (parameters.EncodedByteAlign) Align(false);
            var eol = !parameters.TiffModifiedHuffman && TryEol();
            if (parameters.EndOfLine && !eol) throw Malformed();
            var oneDimensional = parameters.K == 0;
            if (parameters.K > 0)
            {
                oneDimensional = ReadBit() != 0;
                if (rowNumber == 0 && !oneDimensional) throw Malformed();
            }
            if (oneDimensional) DecodeOneDimensional();
            else DecodeTwoDimensional();
            if (parameters.TiffModifiedHuffman) Align(true);
            BuildReference();
            for (var start = 0; start < Width;)
            {
                var count = Math.Min(512, Width - start);
                budget.Work(count);
                row!.AsSpan(start, count).CopyTo(destination.Slice(start, count));
                start += count;
            }
            rowNumber++;
            return true;
        }
        catch(InlineNeedInput) when(inlineInput){bitPosition=rowStart;throw;}
        catch { failed = true; throw; }
    }

    private void DecodeOneDimensional()
    {
        var position = 0;
        var white = true;
        var first = true;
        while (position < Width)
        {
            budget.Work();
            var length = ReadRun(white, Width - position);
            if (length == 0 && !(first && white)) throw Malformed();
            WriteRun(position, length, white);
            position += length;
            white = !white;
            first = false;
        }
    }

    private void DecodeTwoDimensional()
    {
        var position = 0;
        var white = true;
        var first = true;
        while (position < Width)
        {
            budget.Work();
            ReferencePair(position, white, first, out var b1, out var b2);
            var mode = ReadMode();
            if (mode == 10) // Pass changes neither the coding color nor its run.
            {
                if (b2 <= position || b2 >= Width) throw Malformed();
                WriteRun(position, b2 - position, white);
                position = b2;
            }
            else if (mode == 11) // Horizontal contains two complete MH runs.
            {
                var firstLength = ReadRun(white, Width - position);
                if (firstLength == 0 && !(first && white)) throw Malformed();
                WriteRun(position, firstLength, white);
                position += firstLength;
                var secondLength = ReadRun(!white, Width - position);
                if (secondLength == 0 && position != Width) throw Malformed();
                WriteRun(position, secondLength, !white);
                position += secondLength;
            }
            else
            {
                var next = checked(b1 + mode);
                if (next < position || next > Width ||
                    (next == position && !(first && white))) throw Malformed();
                WriteRun(position, next - position, white);
                position = next;
                white = !white;
            }
            first = false;
        }
    }

    private void ReferencePair(int position, bool white, bool first, out int b1, out int b2)
    {
        // First a0 is the imaginary white element before pixel zero; later a0
        // lies on an actual changing element. Reference changes alternate color.
        var low = 0; var high = referenceCount;
        while (low < high)
        {
            budget.Work();
            var middle = low + (high - low) / 2;
            if (reference![middle] < position || (!first && reference[middle] == position)) low = middle + 1;
            else high = middle;
        }
        var desiredParity = white ? 0 : 1;
        if ((low & 1) != desiredParity) low++;
        b1 = low < referenceCount ? reference![low] : Width;
        b2 = low + 1 < referenceCount ? reference![low + 1] : Width;
    }

    private void BuildReference()
    {
        referenceCount = 0;
        byte previous = 1;
        for (var start = 0; start < Width;)
        {
            var end = start + Math.Min(256, Width - start);
            budget.Work(end - start);
            for (var i = start; i < end; i++)
            {
                var pixel = row![i];
                if (pixel == previous) continue;
                reference![referenceCount++] = i;
                previous = pixel;
            }
            start = end;
        }
    }

    private void WriteRun(int start, int length, bool white)
    {
        while (length != 0)
        {
            var count = Math.Min(512, length);
            budget.Work(count);
            row!.AsSpan(start, count).Fill(white ? (byte)1 : (byte)0);
            budget.Produced(count);
            start += count; length -= count;
        }
    }

    private int ReadRun(bool white, int remaining)
    {
        var total = 0;
        while (true)
        {
            var code = 0; var run = -1;
            for (var length = 1; length <= 13; length++)
            {
                code = (code << 1) | ReadBit();
                budget.Work(); // Huffman lookup is work independently of input.
                run = white ? WhiteCode((length << 13) | code) : BlackCode((length << 13) | code);
                if (run == -2) throw budget.Unsupported(bitPosition / 8);
                if (run >= 0) break;
            }
            if (run < 0 || run > remaining - total) throw Malformed();
            total += run;
            if (run < 64) return total;
        }
    }

    private int ReadMode()
    {
        var code = 0;
        for (var length = 1; length <= 7; length++)
        {
            code = (code << 1) | ReadBit();
            budget.Work();
            switch ((length << 13) | code)
            {
                case (1 << 13) | 1: return 0;
                case (3 << 13) | 3: return 1;
                case (3 << 13) | 2: return -1;
                case (3 << 13) | 1: return 11;
                case (4 << 13) | 1: return 10;
                case (6 << 13) | 3: return 2;
                case (6 << 13) | 2: return -2;
                case (7 << 13) | 3: return 3;
                case (7 << 13) | 2: return -3;
                case (7 << 13) | 1:
                    var extension = (ReadBit() << 2) | (ReadBit() << 1) | ReadBit();
                    if (extension == 7) throw budget.Unsupported(bitPosition / 8);
                    throw Malformed();
            }
        }
        throw Malformed();
    }

    private int ReadBit()
    {
        budget.Work();
        if (bitPosition >= (long)data.Length * 8)
        {if(inlineInput)throw inlineDemand!;throw Malformed();}
        var offset = (int)(bitPosition & 7);
        var value = data.Span[(int)(bitPosition >> 3)];
        bitPosition++;
        return (value >> (parameters.ReverseFillOrder ? offset : 7 - offset)) & 1;
    }

    private bool TryEol()
    {
        var saved = bitPosition;
        var zeros = 0L;
        while (bitPosition < (long)data.Length * 8)
        {
            if (ReadBit() == 0) { zeros++; continue; }
            if (zeros >= 11)
            {
                if (parameters.TiffEolByteAlign && (bitPosition & 7) != 0) throw Malformed();
                return true;
            }
            break;
        }
        if(inlineInput&&bitPosition>=(long)data.Length*8&&bitPosition-saved==zeros)throw inlineDemand!;
        bitPosition = saved;
        return false;
    }

    private void Align(bool ignored)
    {
        while ((bitPosition & 7) != 0)
        {
            var value = ReadBit();
            if (!ignored && value != 0) throw Malformed();
        }
    }

    private bool TryExactEol()
    {
        var saved = bitPosition;
        if ((long)data.Length * 8 - saved < 12)
        {if(inlineInput)throw inlineDemand!;return false;}
        for (var i = 0; i < 12; i++)
        {
            if (ReadBit() == (i == 11 ? 1 : 0)) continue;
            bitPosition = saved;
            return false;
        }
        return true;
    }

    public void Complete()
    {
        EnsureUsable();
        if (completed) return;
        try
        {
            if (rowNumber != Height) throw Malformed();
            if (parameters.TiffModifiedHuffman)
            {
                if (bitPosition != (long)data.Length * 8) throw Malformed();
            }
            else if (parameters.K < 0)
            {
                if (parameters.EncodedByteAlign) Align(false);
                var first = TryExactEol();
                if (first)
                {
                    // EOFB is exactly two 12-bit words; no intervening fill.
                    if (!TryExactEol()) throw Malformed();
                }
                else if (parameters.EndOfBlock) throw Malformed();
                ZeroTail();
            }
            else
            {
                if (parameters.EncodedByteAlign) Align(false);
                var markers = 0;
                while (TryEol())
                {
                    if (++markers > 7) throw Malformed();
                    if (parameters.K > 0 && ReadBit() != 1) throw Malformed();
                }
                // T.4 permits the final line synchronization followed by RTC;
                // RTC itself is six EOLs (EOL+1 in mixed coding).
                if (parameters.EndOfBlock ? markers is not (6 or 7) : markers is not (0 or 1 or 6 or 7))
                    throw Malformed();
                ZeroTail();
            }
            budget.Check();
            completed = true;
        }
        catch { failed = true; throw; }
    }

    // T.88 embeds byte-delimited MMR prefixes. Its final-byte padding is inert;
    // the enclosing segment/plane parser owns the remaining payload extent.
    internal int CompleteMmrPrefix(bool requireEndOfBlock)
    {
        EnsureUsable();
        if (parameters.K >= 0 || rowNumber != Height || completed) throw new InvalidOperationException("An unfinished MMR prefix is required.");
        try
        {
            var first = TryExactEol();
            if (first) { if (!TryExactEol()) throw Malformed(); }
            else if (requireEndOfBlock) throw Malformed();
            var rounded = (bitPosition + 7) & ~7L;
            if (rounded > (long)data.Length * 8) throw Malformed();
            budget.Work(rounded - bitPosition); bitPosition = rounded;
            budget.Check(); completed = true; return checked((int)(bitPosition / 8));
        }
        catch { failed = true; throw; }
    }

    private void ZeroTail()
    {
        while (bitPosition < (long)data.Length * 8)
            if (ReadBit() != 0) throw Malformed();
    }

    private PdfException Malformed() => budget.Malformed(bitPosition / 8);

    private void EnsureUsable()
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (failed) throw new InvalidOperationException("The fax decode attempt has failed.");
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        data = default; row = null; reference = null;inlineDemand=null;
        var charge = reserved; reserved = 0;
        budget.Release(charge);
    }
}
