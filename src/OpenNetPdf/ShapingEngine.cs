using System.Runtime.CompilerServices;

namespace OpenNetPdf;

// The owner validates/snapshots public enums, text lifetime and font ownership before
// entering this CPU-only seam. Callbacks are trusted builder budget operations only.
internal sealed record ShapingEngineSettings
{
    internal bool Arabic { get; init; }
    // Set only by the private paragraph composer. I28 public guards/defaults
    // remain independent of paragraph direction and expanded repertoire.
    internal bool Paragraph { get; init; }
    internal ParagraphShapingProfile ParagraphProfile { get; init; }
    internal uint ScriptTag { get; init; }
    internal bool RightToLeft { get; init; }
    internal bool ExplicitLanguage { get; init; }
    internal bool StandardLigatures { get; init; } = true;
    internal bool Kerning { get; init; } = true;
    internal ReadOnlyMemory<int> LigatureBoundaries {get;init;}
    internal int MaxInputCodeUnits { get; init; } = 4096;
    internal int MaxOutputGlyphs { get; init; } = 8192;
    internal int MaxLookupApplications { get; init; } = 256;
    internal int MaxContextGlyphs { get; init; } = 64;
    internal int MaxContextDepth { get; init; } = 16;
    internal int MaxMarksPerCluster { get; init; } = 64;
    internal long MaxWork { get; init; } = 10_000_000;
    internal long MaxAccountedStorageBytes { get; init; } = 16_777_216;
}

internal readonly record struct ShapingEngineGlyph(ushort GlyphId, int Utf16Start,
    int Utf16Length, decimal XAdvance, decimal YAdvance, decimal XOffset, decimal YOffset);

internal sealed class ShapingEngineResult : IDisposable
{
    private ShapingEngineGlyph[]? glyphs;
    private Action<long>? release;
    private readonly long storage;
    internal int UnitsPerEm { get; }
    internal decimal Advance { get; }
    internal ReadOnlySpan<ShapingEngineGlyph> Glyphs => glyphs ?? throw new ObjectDisposedException(nameof(ShapingEngineResult));
    internal ShapingEngineResult(ShapingEngineGlyph[] glyphs, int unitsPerEm, decimal advance,
        long storage, Action<long> release)
    { this.glyphs = glyphs; UnitsPerEm = unitsPerEm; Advance = advance; this.storage = storage; this.release = release; }
    public void Dispose()
    {
        if (glyphs is null) return;
        glyphs = null;
        var callback = release; release = null;
        callback!(storage);
    }
}

internal sealed partial class ShapingEngine
{
    private bool Rtl => options.Paragraph ? options.RightToLeft : options.Arabic;
    private readonly byte[] data;
    private readonly ShapingEngineSettings options;
    private readonly Action<long> ownerWork, ownerReserve, ownerRelease;
    private readonly Action checkpoint;
    private long work, storage;
    private int applications, count, serial, glyphCount, unitsPerEm, hMetrics;
    private Range cmap, hmtx, gdef;
    private int glyphClasses, markClasses, markSets;
    private Glyph[] glyphs = [];
    private Frame[] frames = [];
    private int[] contexts = [];
    private int[] visit = [];
    private int[] path = [];
    private int stack;
    private int[] validationQueue = [];
    private byte[] validationSeen = [];
    private int validationHead, validationTail;
    private bool validating;

    private readonly record struct Range(int Start, int Length)
    { internal int End => checked(Start + Length); }
    private struct Glyph
    {
        internal ushort Id;
        internal int Start, Length, Identity, Ligature, Component, Components, Parent, Scalar;
        internal byte Ccc, Mask;
        internal bool InputMark, Attached, Cursive;
        internal decimal Xa, Ya, Xo, Yo, AttachX, AttachY, OriginX, OriginY;
    }
    private struct Frame
    {
        internal Range Table;
        internal int Lookup, Position, Subtable, Type, Flags, Filter, ExtensionDepth;
        internal int RecordOffset, RecordCount, RecordIndex, ContextCount, ContextNonInput, ResumeIdentity;
        internal byte Mask;
        internal bool Positioning, Started, Matched;
    }

    private ShapingEngine(byte[] data, ShapingEngineSettings options, Action<long> work,
        Action<long> reserve, Action<long> release, Action checkpoint)
    { this.data = data; this.options = options; ownerWork = work; ownerReserve = reserve; ownerRelease = release; this.checkpoint = checkpoint; }

    internal static ShapingEngineResult Shape(byte[] validatedOwnedProgram, string logicalText,
        ShapingEngineSettings settings, Action<long> work, Action<long> reserve,
        Action<long> release, Action checkpoint)
    {
        ArgumentNullException.ThrowIfNull(validatedOwnedProgram); ArgumentNullException.ThrowIfNull(logicalText);
        ArgumentNullException.ThrowIfNull(settings); ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(reserve); ArgumentNullException.ThrowIfNull(release); ArgumentNullException.ThrowIfNull(checkpoint);
        ValidateSettings(settings);
        var engine = new ShapingEngine(validatedOwnedProgram, settings, work, reserve, release, checkpoint);
        Exception? failure = null;
        try { return engine.Run(logicalText); }
        catch (Exception error) { failure = error; throw; }
        finally
        {
            try { engine.ReleaseTemporary(); }
            catch when (failure is not null) { failure.Data["PdfLibrary.CleanupFailed"] = true; }
        }
    }

    private static void ValidateSettings(ShapingEngineSettings s)
    {
        if (s.MaxInputCodeUnits <= 0 || s.MaxOutputGlyphs is <= 0 or > 8192 ||
            s.MaxLookupApplications is <= 0 or > 256 || s.MaxContextGlyphs is <= 0 or > 64 ||
            s.MaxContextDepth is <= 0 or > 16 || s.MaxMarksPerCluster is <= 0 or > 64 ||
            s.MaxWork is <= 0 or > 10_000_000 || s.MaxAccountedStorageBytes is <= 0 or > 16_777_216)
            throw new ArgumentOutOfRangeException(nameof(s));
    }

    private ShapingEngineResult Run(string text)
    {
        checkpoint();
        ReserveBytes(224); // Engine reference/value fields plus object header, aligned.
        if (text.Length > options.MaxInputCodeUnits) throw Limit("MaxTextCodeUnitsPerRun");
        for (var i = 0; i < text.Length; i++)
        {
            Charge(1);
            if (char.IsHighSurrogate(text[i]))
            {
                if (++i >= text.Length || !char.IsLowSurrogate(text[i])) throw new ArgumentException("Ill-formed UTF16.", nameof(text));
            }
            else if (char.IsLowSurrogate(text[i])) throw new ArgumentException("Ill-formed UTF16.", nameof(text));
        }
        ParseFont();
        if (text.Length == 0)
        {
            var empty = Allocate<ShapingEngineGlyph>(0); ReserveBytes(64);
            var bytes = ArrayStorage<ShapingEngineGlyph>(0) + 64; checkpoint();
            var emptyResult = new ShapingEngineResult(empty, unitsPerEm, 0, bytes, ownerRelease);
            storage -= bytes; return emptyResult;
        }
        glyphs = Allocate<Glyph>(options.MaxOutputGlyphs);
        frames = Allocate<Frame>(options.MaxContextDepth);
        contexts = Allocate<int>(checked(options.MaxContextDepth * options.MaxContextGlyphs));
        visit = Allocate<int>(options.MaxOutputGlyphs);
        path = Allocate<int>(options.MaxOutputGlyphs);
        MapInput(text);
        if (count != 0) ApplyLayout(Table(0x47535542, false), false);
        for (var i = 0; i < count; i++)
        {
            Charge(1);
            glyphs[i].Xa = glyphs[i].InputMark ? 0 : Advance(glyphs[i].Id);
            glyphs[i].Parent = -1;
        }
        if (count != 0) ApplyLayout(Table(0x47504F53, false), true);
        ResolveAttachments();
        var result = Allocate<ShapingEngineGlyph>(count);
        ReserveBytes(64); // Result owner object, including decimal Advance and callbacks.
        var resultStorage = ArrayStorage<ShapingEngineGlyph>(count) + 64;
        decimal total = 0;
        for (var i = 0; i < count; i++) { Charge(1); total = Bound(total + glyphs[i].Xa); }
        decimal pen = 0, penY = 0;
        // RTL emission walks the logical buffer backwards. Each origin was already
        // resolved in absolute design coordinates; offsets compensate the new pen.
        for (var output = 0; output < count; output++)
        {
            Charge(1);
            var i = Rtl ? count - 1 - output : output;
            ref var g = ref glyphs[i];
            result[output] = new(g.Id, g.Start, g.Length, g.Xa, g.Ya,
                Bound(g.OriginX - pen), Bound(g.OriginY - penY));
            pen = Bound(pen + g.Xa);
            penY = Bound(penY + g.Ya);
        }
        checkpoint();
        var owned = new ShapingEngineResult(result, unitsPerEm, total, resultStorage, ownerRelease);
        storage -= resultStorage; // Ownership, including the reservation, escapes together.
        return owned;
    }

    private void Charge(long amount)
    {
        // Split large moves/scans so the owner checks cancellation/deadline within
        // 1024 charged units. Cancellation/deadline take precedence over local quotas.
        while (amount > 0)
        {
            var step = Math.Min(amount, 1024);
            ownerWork(step); checkpoint();
            if (step > options.MaxWork - work) throw Limit("MaxWork");
            work += step; amount -= step;
        }
    }
    private T[] Allocate<T>(int n) where T : struct
    {
        checkpoint();
        Charge(n);
        var bytes = ArrayStorage<T>(n);
        ReserveBytes(bytes);
        return new T[n];
    }
    private void ReserveBytes(long bytes)
    {
        checkpoint();
        if (bytes > options.MaxAccountedStorageBytes - storage) throw Limit("MaxAccountedStorageBytes");
        ownerReserve(bytes); storage += bytes;
    }
    private static long ArrayStorage<T>(int n) where T : struct
        => checked(((24L + (long)n * Unsafe.SizeOf<T>() + 7) / 8) * 8);
    private void ReleaseTemporary()
    { if (storage != 0) { var amount = storage; storage = 0; ownerRelease(amount); } }
    private static PdfException Bad() => new("MalformedInput", "ShapeText", featureId: "PDF-013");
    private static PdfException Unsupported() => new("UnsupportedFeature", "ShapeText", featureId: "PDF-013");
    private static PdfException RequiredSemantics() => new("UnsupportedFeature", "ShapeText", featureId: "PDF-013")
    { ShapingFailure = ShapingTrialFailure.RequiredFontSemantics };
    private static PdfException MissingGlyph() => new("UnsupportedFeature", "ShapeText", featureId: "PDF-013")
    { ShapingFailure = ShapingTrialFailure.MissingGlyph };
    private static PdfException Limit(string name) => new("ResourceLimitExceeded", "ShapeText", name, "PDF-013");
    private static decimal Bound(decimal value)
    { if (value is < -16777216m or > 16777216m) throw Limit("ShapingCoordinateLimit"); return value; }

    private void Extent(Range r, int p, long length)
    { if (p < r.Start || length < 0 || length > (long)r.End - p) throw Bad(); }
    private int U16(Range r, int p)
    { Extent(r, p, 2); Charge(2); return (data[p] << 8) | data[p + 1]; }
    private int S16(Range r, int p) => unchecked((short)U16(r, p));
    private uint U32(Range r, int p)
    { Extent(r, p, 4); Charge(4); return ((uint)data[p] << 24) | ((uint)data[p + 1] << 16) | ((uint)data[p + 2] << 8) | data[p + 3]; }
    private int Offset(Range r, int owner, int field, bool wide = false, bool nullable = false)
    {
        var offset = wide ? U32(r, field) : (uint)U16(r, field);
        if (offset == 0) { if (nullable) return 0; throw Bad(); }
        if (offset > int.MaxValue || offset > (long)r.End - owner) throw Bad();
        var target = owner + (int)offset; Extent(r, target, 2); return target;
    }
    private int Gid(int id) { Charge(1); if ((uint)id >= glyphCount) throw Bad(); return id; }

    private Range Table(uint tag, bool required)
    {
        var all = new Range(0, data.Length);
        var n = U16(all, 4); Extent(all, 12, (long)n * 16);
        Range found = default;
        uint previous = 0;
        for (var i = 0; i < n; i++)
        {
            var p = 12 + i * 16; var t = U32(all, p);
            if (i != 0 && t <= previous) throw Bad(); previous = t;
            var start = U32(all, p + 8); var length = U32(all, p + 12);
            if (start > int.MaxValue || length > int.MaxValue) throw Bad();
            Extent(all, (int)start, length);
            if (t == tag) found = new((int)start, (int)length);
        }
        if (required && found.Length == 0) throw Bad();
        return found;
    }
    private void ParseFont()
    {
        var all = new Range(0, data.Length);
        if (U32(all, 0) != 0x00010000) throw Unsupported();
        _ = Table(0x676C7966, true);
        var maxp = Table(0x6D617870, true); glyphCount = U16(maxp, maxp.Start + 4);
        if (glyphCount == 0) throw Bad();
        var head = Table(0x68656164, true); unitsPerEm = U16(head, head.Start + 18);
        if (unitsPerEm is < 16 or > 16384) throw Bad();
        var hhea = Table(0x68686561, true); hMetrics = U16(hhea, hhea.Start + 34);
        if (hMetrics == 0 || hMetrics > glyphCount) throw Bad();
        hmtx = Table(0x686D7478, true); Extent(hmtx, hmtx.Start, (long)hMetrics * 4 + (glyphCount - hMetrics) * 2L);
        cmap = Table(0x636D6170, true); ValidateCmap();
        gdef = Table(0x47444546, false); ParseGdef();
    }
    private int Advance(ushort id) => U16(hmtx, hmtx.Start + Math.Min(id, hMetrics - 1) * 4);
}
