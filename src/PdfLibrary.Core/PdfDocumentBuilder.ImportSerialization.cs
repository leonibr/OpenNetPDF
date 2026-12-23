namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Borrowed from the guarded save inventory; never a serialized PDF fragment.
    // A negative cursor result carries one ordinary PDF string or typed reference.
    private readonly record struct SaveStringValue(string? Text = null, bool Ascii = false, byte[]? Bytes = null,
        int ReferenceNumber = 0);

    private static SaveStringValue TakeSaveString(ref SaveStringValue value)
    { var result = value; value = default; return result; }

    private void EmitSaveFragment(int count, ReadOnlySpan<char> syntax, SaveStringValue value,
        TextFragment emit, Action<long> charge)
    {
        if (count >= 0) { charge(count); emit(syntax[..count]); }
        else if (value.ReferenceNumber > 0)
        {
            EmitLinearizationCursorReference(value.ReferenceNumber, emit, charge);
            charge(4); emit(" 0 R");
        }
        else if (value.Bytes is { } bytes) EmitStructureBytes(bytes, emit, charge);
        else EmitNavigationText(value.Text!, value.Ascii, emit, charge);
    }

    private async ValueTask WriteSaveFragmentAsync(int count, SaveStringValue value, BlankAsyncWriter writer)
    {
        try
        {
            if (count >= 0)
            {
                writer.ChargeGeometry(count);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
            }
            else if (value.ReferenceNumber > 0)
            {
                await WriteLinearizationReferenceAsync(writer, value.ReferenceNumber).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, " 0 R").ConfigureAwait(false);
            }
            else if (value.Bytes is not null) await WriteStructureBytesAsync(value.Bytes, writer).ConfigureAwait(false);
            else await WriteNavigationTextAsync(value.Text!, value.Ascii, writer).ConfigureAwait(false);
        }
        finally { value = default; writer = null!; }
    }

    private long CountSaveString(SaveStringValue value, Action<long> charge)
    {
        long bytes = 0;
        bool dryRun = saveLinearizationDryRun;
        saveLinearizationDryRun = true;
        try { EmitSaveFragment(-1, default, value, Count, charge); }
        finally { saveLinearizationDryRun = dryRun; }
        return bytes;
        void Count(ReadOnlySpan<char> fragment) { bytes = checked(bytes + fragment.Length); }
    }

    // Source admission caps direct nesting at 64. References emit identities,
    // not their targets, so indirect closure depth does not grow this workspace.
    private const int CopiedEmitFrameCapacity = 65;
    private struct CopiedEmitFrame
    {
        internal CopiedPdfValue? Value;
        internal int Index, ByteOffset;
        internal byte Stage;
    }

    private void EmitCopiedValue(CopiedPdfValue value, int objectBase, TextFragment emit,
        Action<long> charge, CopiedEmitFrame[] frames)
    {
        if (frames.Length < CopiedEmitFrameCapacity) throw new InvalidOperationException("Copied writer workspace is too small.");
        Span<char> buffer = stackalloc char[1024];
        var depth = 0;
        frames[0] = new CopiedEmitFrame { Value = value };
        try
        {
            while (depth >= 0)
            {
                var count = NextCopiedFragment(frames, ref depth, objectBase, buffer, charge, out var text);
                if (count < 0) EmitSaveFragment(count, buffer, TakeSaveString(ref text), emit, charge);
                else if (count != 0) emit(buffer[..count]);
            }
        }
        finally { if (depth >= 0) Array.Clear(frames, 0, depth + 1); }
    }

    private async ValueTask WriteCopiedValueAsync(BlankAsyncWriter writer, CopiedPdfValue value,
        int objectBase, CopiedEmitFrame[] frames, Action<long> charge)
    {
        if (frames.Length < CopiedEmitFrameCapacity || writer.Characters is not { Length: >= 384 })
            throw new InvalidOperationException("Copied writer workspace is too small.");
        var depth = 0;
        frames[0] = new CopiedEmitFrame { Value = value };
        try
        {
            while (depth >= 0)
            {
                var count = NextCopiedFragment(frames, ref depth, objectBase,
                    writer.Characters.AsSpan(0, Math.Min(1024, writer.Characters.Length)), charge, out var text);
                if (count < 0) await WriteSaveFragmentAsync(count, TakeSaveString(ref text), writer).ConfigureAwait(false);
                else if (count != 0)
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer,
                        writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
            }
        }
        finally { if (depth >= 0) Array.Clear(frames, 0, depth + 1); }
    }

    private int NextCopiedFragment(CopiedEmitFrame[] frames, ref int depth,
        int objectBase, Span<char> buffer, Action<long> charge, out SaveStringValue text)
    {
        text = default;
        var length = 0;
        while (depth >= 0)
        {
            // Leave room for the largest expanded finite double. Names stream
            // in chunks; strings yield a borrowed typed event without serialization.
            if (length != 0 && buffer.Length - length < 384) break;
            charge(1);
            ref var frame = ref frames[depth];
            var value = frame.Value ?? throw new InvalidOperationException("Missing copied writer value.");
            if(frame.Stage==0){value=OptimizationValue(value);frame.Value=value;}
            switch (value.Kind)
            {
                case CopiedPdfKind.Null:
                    length = Append(buffer, length, "null"); PopCopiedFrame(frames, ref depth); break;
                case CopiedPdfKind.Boolean:
                    if (value.Integer is not 0 and not 1) throw new InvalidOperationException("Invalid copied boolean.");
                    length = Append(buffer, length, value.Integer == 1 ? "true" : "false");
                    PopCopiedFrame(frames, ref depth); break;
                case CopiedPdfKind.Number:
                    if (value.Bytes.Length != 0)
                    {
                        while (frame.ByteOffset < value.Bytes.Length && length < buffer.Length)
                        { charge(1); buffer[length++] = (char)value.Bytes[frame.ByteOffset++]; }
                        if (frame.ByteOffset == value.Bytes.Length) PopCopiedFrame(frames, ref depth);
                        break;
                    }
                    if (value.Integer is { } integer) length = AppendNumber(buffer, length, integer);
                    else
                    {
                        if (!double.IsFinite(value.Real)) throw new InvalidOperationException("Invalid copied number.");
                        length = AppendCoordinate(buffer, length, value.Real, charge);
                    }
                    PopCopiedFrame(frames, ref depth); break;
                case CopiedPdfKind.Reference:
                    var target = value.Target ?? throw new InvalidOperationException("Missing copied reference target.");
                    var number = CopiedOutputNumber(target, objectBase);
                    if (number <= 0) throw new InvalidOperationException("Invalid copied reference number.");
                    if (saveLinearization is not null)
                    {
                        if (length != 0) return length;
                        text = new(ReferenceNumber: number);
                        PopCopiedFrame(frames, ref depth);
                        return -1;
                    }
                    length = AppendNumber(buffer, length, number);
                    length = Append(buffer, length, " 0 R");
                    PopCopiedFrame(frames, ref depth); break;
                case CopiedPdfKind.Name:
                    if (frame.Stage == 0) { buffer[length++] = '/'; frame.Stage = 1; }
                    WriteCopiedBytes(value.Bytes, ref frame.ByteOffset, buffer, ref length, name: true, charge);
                    if (frame.ByteOffset == value.Bytes.Length) PopCopiedFrame(frames, ref depth);
                    break;
                case CopiedPdfKind.String:
                    if (length != 0) return length;
                    text = new(Bytes: value.Bytes);
                    PopCopiedFrame(frames, ref depth);
                    return -1;
                case CopiedPdfKind.Array:
                    if (frame.Stage == 0) { buffer[length++] = '['; frame.Stage = 1; }
                    else if (frame.Index == value.Items.Length)
                    { buffer[length++] = ']'; PopCopiedFrame(frames, ref depth); }
                    else
                    {
                        if (frame.Index != 0) buffer[length++] = ' ';
                        var child = value.Items[frame.Index++];
                        PushCopiedFrame(frames, ref depth, child);
                    }
                    break;
                case CopiedPdfKind.Dictionary:
                    if (frame.Stage == 0) { length = Append(buffer, length, "<<"); frame.Stage = 1; }
                    else if (frame.Stage == 1)
                    {
                        while (frame.Index < value.Entries.Length && OmitRemovedOptionalProperty(value, value.Entries[frame.Index].Value, charge))
                            frame.Index++;
                        if (frame.Index == value.Entries.Length)
                        { length = Append(buffer, length, ">>"); PopCopiedFrame(frames, ref depth); }
                        else
                        {
                            length = Append(buffer, length, " /"); frame.Stage = 2; frame.ByteOffset = 0;
                        }
                    }
                    else if (frame.Stage == 2)
                    {
                        WriteCopiedBytes(value.Entries[frame.Index].Name, ref frame.ByteOffset,
                            buffer, ref length, name: true, charge);
                        if (frame.ByteOffset == value.Entries[frame.Index].Name.Length)
                        { buffer[length++] = ' '; frame.Stage = 3; }
                    }
                    else
                    {
                        var child = value.Entries[frame.Index++].Value; frame.Stage = 1;
                        PushCopiedFrame(frames, ref depth, child);
                    }
                    break;
                default: throw new InvalidOperationException("Unknown copied writer value kind.");
            }
        }
        return length;
    }

    private static void WriteCopiedBytes(byte[] bytes, ref int offset, Span<char> buffer,
        ref int length, bool name, Action<long> charge)
    {
        // Reserve one following delimiter. At most 1024 input bytes are visited
        // between charge/check boundaries, even if a larger caller buffer is used.
        var count = Math.Min(1024, Math.Min(bytes.Length - offset, (buffer.Length - length - 1) / (name ? 3 : 2)));
        charge(count);
        const string hex = "0123456789ABCDEF";
        for (var i = 0; i < count; i++)
        {
            var value = bytes[offset++];
            if (name && value is >= 33 and <= 126 && value is not (byte)'(' and not (byte)')'
                and not (byte)'<' and not (byte)'>' and not (byte)'[' and not (byte)']'
                and not (byte)'{' and not (byte)'}' and not (byte)'/' and not (byte)'%' and not (byte)'#')
                buffer[length++] = (char)value;
            else
            {
                if (name) buffer[length++] = '#';
                buffer[length++] = hex[value >> 4]; buffer[length++] = hex[value & 15];
            }
        }
    }

    private static void PushCopiedFrame(CopiedEmitFrame[] frames, ref int depth, CopiedPdfValue value)
    {
        if (depth + 1 >= CopiedEmitFrameCapacity) throw new InvalidOperationException("Copied direct nesting exceeds admitted depth.");
        frames[++depth] = new CopiedEmitFrame { Value = value };
    }
    private static void PopCopiedFrame(CopiedEmitFrame[] frames, ref int depth)
    { frames[depth--] = default; }
}
