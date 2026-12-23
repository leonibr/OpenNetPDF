namespace PdfLibrary;

// A decoder for the already admitted, independently owned font closure. It owns
// mapping tables, but never owns the caller's decoded stream or returned strings.
internal sealed partial class ContentEditFontData : IDisposable
{
    private readonly Action<long> work, signedStorage;
    private readonly Action checkpoint;
    private readonly string operation;
    private readonly long maxTextCodeUnits;
    private readonly SortedDictionary<int, byte[]> map;
    private byte[] covered = [];
    private ReadOnlyMemory<byte> input;
    private int position, untilCheckpoint = 1024;
    private long storage = 512;
    private bool disposed;

    private sealed class CodeComparer(ContentEditFontData owner) : IComparer<int>
    {
        public int Compare(int left, int right) { owner.Charge(1); return left.CompareTo(right); }
    }

    private ContentEditFontData(Action<long> work, Action<long> signedStorage,
        Action checkpoint, string operation, long maxTextCodeUnits)
    {
        this.work = work; this.signedStorage = signedStorage; this.checkpoint = checkpoint;
        this.operation = operation; this.maxTextCodeUnits = maxTextCodeUnits;
        map = new(new CodeComparer(this));
    }

    internal int CodeBytes { get; private set; }

    internal static ContentEditFontData Open(CopiedPdfValue font,
        Func<CopiedPdfObject, ReadOnlyMemory<byte>> decodeOwnedStream,
        Action<long> work, Action<long> signedStorage, Action checkpoint,
        string operation, long maxTextCodeUnits)
    {
        checkpoint(); signedStorage(512);
        ContentEditFontData? result = null;
        Exception? primary = null;
        try
        {
            result = new(work, signedStorage, checkpoint, operation, maxTextCodeUnits);
            result.ReadFont(font, decodeOwnedStream);
            result.BindEditing(font);
            result.input = default; result.position = 0;
            checkpoint(); return result;
        }
        catch (Exception failure) { primary = failure; throw; }
        finally
        {
            if (primary is not null)
            {
                try { if (result is null) signedStorage(-512); else result.Dispose(); }
                catch { primary.Data["PdfLibrary.CleanupFailed"] = true; }
            }
        }
    }

    internal string Decode(ReadOnlyMemory<byte> codes)
    {
        ObjectDisposedException.ThrowIf(disposed, this); checkpoint();
        if (codes.Length % CodeBytes != 0) throw Malformed();
        long length = 0;
        for (int at = 0; at < codes.Length; at += CodeBytes)
        {
            Charge(CodeBytes);
            int code = CodeBytes == 1 ? codes.Span[at] : (codes.Span[at] << 8) | codes.Span[at + 1];
            if (!map.TryGetValue(code, out var unicode)) throw Unsupported();
            length += unicode.Length / 2;
            if (length > maxTextCodeUnits || length > int.MaxValue)
                throw new PdfException("ResourceLimitExceeded", operation, "MaxTextCodeUnitsPerRun", "PDF-080");
        }
        if (length == 0) return string.Empty;
        long bytes = checked((32L + length * 2L + 7L) & ~7L);
        signedStorage(bytes); // Ownership transfers with the returned immutable string.
        try
        {
            return string.Create((int)length, (Owner: this, Codes: codes), static (target, state) =>
            {
                var owner = state.Owner; int written = 0;
                for (int at = 0; at < state.Codes.Length; at += owner.CodeBytes)
                {
                    owner.Charge(owner.CodeBytes);
                    int code = owner.CodeBytes == 1 ? state.Codes.Span[at]
                        : (state.Codes.Span[at] << 8) | state.Codes.Span[at + 1];
                    if (!owner.map.TryGetValue(code, out var unicode)) throw owner.Unsupported();
                    for (int i = 0; i < unicode.Length; i += 2)
                    { owner.Charge(1); target[written++] = (char)((unicode[i] << 8) | unicode[i + 1]); }
                }
                owner.checkpoint();
            });
        }
        catch (Exception primary)
        {
            try { signedStorage(-bytes); }
            catch { primary.Data["PdfLibrary.CleanupFailed"] = true; }
            throw;
        }
    }

    private void ReadFont(CopiedPdfValue font, Func<CopiedPdfObject, ReadOnlyMemory<byte>> decode)
    {
        font = Dictionary(font);
        var subtype = Required(font, "Subtype");
        if (Name(subtype, "Type0"))
        {
            if (!Name(Required(font, "Encoding"), "Identity-H")) throw Unsupported();
            var descendants = Resolve(Required(font, "DescendantFonts"));
            if (descendants.Kind != CopiedPdfKind.Array || descendants.Items.Length != 1) throw Malformed();
            if (!Name(Required(Dictionary(descendants.Items[0]), "Subtype"), "CIDFontType2")) throw Unsupported();
            CodeBytes = 2;
        }
        else
        {
            if (!Name(subtype, "TrueType") && !Name(subtype, "Type1")) throw Unsupported();
            CodeBytes = 1;
        }
        var value = Required(font, "ToUnicode");
        // The import boundary already admitted the font program, encoding, widths,
        // glyph closure and this stream role. Never guess a missing Unicode map.
        if (value.Kind != CopiedPdfKind.Reference || value.Target is not { Stream: not null } stream
            || stream.StreamKind != CopiedPdfStreamKind.UnicodeMap) throw Malformed();
        input = decode(stream); position = 0;
        int codeCount = CodeBytes == 1 ? 256 : 65536;
        Reserve(ArrayStorage(codeCount)); Charge(codeCount); covered = new byte[codeCount];
        ReadMap();
        byte[]? coverage = covered; covered = [];
        ReleaseBytes(ref coverage);
    }

    private CopiedPdfValue Resolve(CopiedPdfValue value)
    {
        var slow = value; var fast = value;
        while (value.Kind == CopiedPdfKind.Reference)
        {
            value = Step(value);
            slow = Step(slow); fast = Step(Step(fast));
            if (slow.Kind == CopiedPdfKind.Reference && ReferenceEquals(slow, fast)) throw Malformed();
        }
        return value;

        CopiedPdfValue Step(CopiedPdfValue current)
        {
            Charge(1);
            if (current.Kind != CopiedPdfKind.Reference) return current;
            if (current.Target is not { Stream: null } target) throw Malformed();
            return target.Value;
        }
    }

    private CopiedPdfValue Dictionary(CopiedPdfValue value)
    { value = Resolve(value); return value.Kind == CopiedPdfKind.Dictionary ? value : throw Malformed(); }

    private CopiedPdfValue Required(CopiedPdfValue dictionary, string name)
    {
        foreach (var entry in dictionary.Entries)
        {
            Charge(1);
            if (Equal(entry.Name, name)) return entry.Value;
        }
        throw Malformed();
    }

    private bool Name(CopiedPdfValue value, string text)
    { value = Resolve(value); return value.Kind == CopiedPdfKind.Name ? Equal(value.Bytes, text) : throw Malformed(); }

    private bool Equal(ReadOnlySpan<byte> bytes, string text)
    {
        Charge(1); if (bytes.Length != text.Length) return false;
        for (int i = 0; i < bytes.Length; i++) { Charge(1); if (bytes[i] != text[i]) return false; }
        return true;
    }

    private void Reserve(long amount)
    { long next = checked(storage + amount); checkpoint(); signedStorage(amount); storage = next; }
    private void ReleaseBytes(ref byte[]? bytes)
    {
        if (bytes is null) return;
        long amount = ArrayStorage(bytes.Length); bytes = null;
        storage -= amount; signedStorage(-amount);
    }
    private static long ArrayStorage(int count) => checked((64L + count + 7L) & ~7L);
    private void Charge(long amount)
    {
        while (amount > 0)
        {
            int part = (int)Math.Min(amount, untilCheckpoint);
            work(part); amount -= part; untilCheckpoint -= part;
            if (untilCheckpoint == 0) { checkpoint(); untilCheckpoint = 1024; }
        }
    }
    private PdfException Malformed() => new("MalformedInput", operation, featureId: "PDF-024");
    private PdfException Unsupported() => new("UnsupportedFeature", operation, featureId: "PDF-024");

    public void Dispose()
    {
        if (disposed) return;
        disposed = true; ReleaseEditing(); map.Clear(); covered = []; input = default;
        long released = storage; storage = 0; signedStorage(-released);
    }
}
