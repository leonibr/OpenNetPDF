using System.Collections;

namespace OpenNetPdf;

public enum PdfShapingScript { Latin = 0, Arabic = 1 }
public enum PdfShapingDirection { LeftToRight = 0, RightToLeft = 1 }
public enum PdfShapingLanguage { Default = 0, English = 1, Arabic = 2 }

public sealed class PdfShapingOptions
{
    public required PdfShapingScript Script { get; init; }
    public required PdfShapingDirection Direction { get; init; }
    public PdfShapingLanguage Language { get; init; } = PdfShapingLanguage.Default;
    public bool StandardLigatures { get; init; } = true;
    public bool Kerning { get; init; } = true;
    public int MaxOutputGlyphs { get; init; } = 8192;
    public int MaxLookupApplications { get; init; } = 256;
    public int MaxContextGlyphs { get; init; } = 64;
    public int MaxContextDepth { get; init; } = 16;
    public int MaxMarksPerCluster { get; init; } = 64;
    public long MaxWork { get; init; } = 10_000_000;
    public long MaxAccountedStorageBytes { get; init; } = 16_777_216;
    public TimeSpan Deadline { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>A shaped glyph with source indices in original UTF16 and metrics in font design units.</summary>
public readonly record struct PdfShapedGlyph(ushort GlyphId,
    int Utf16Start, int Utf16Length, decimal XAdvance, decimal YAdvance,
    decimal XOffset, decimal YOffset);

/// <summary>An immutable shaping result whose views remain bound to its lifetime and builder.</summary>
public sealed class PdfShapedTextRun : IDisposable
{
    private readonly ShapedResultLifetime lifetime;
    private readonly ShapedResultList<PdfShapedGlyph> glyphs;
    private PdfFont? font;
    private string? logicalText;
    private readonly PdfShapingScript script;
    private readonly PdfShapingDirection direction;
    private readonly PdfShapingLanguage language;
    private readonly int unitsPerEm;
    private readonly decimal advance;

    // Arrays and the string are admitted by the builder before construction and
    // transferred exclusively to this result. The producer must retain no mutable alias.
    internal PdfShapedTextRun(PdfDocumentBuilder owner, PdfFont font, string logicalText,
        PdfShapingScript script, PdfShapingDirection direction, PdfShapingLanguage language,
        int unitsPerEm, PdfShapedGlyph[] glyphs, decimal advance,
        Action<long> release, long storage)
    {
        lifetime = new(owner, nameof(PdfShapedTextRun), release, storage);
        this.font = font; this.logicalText = logicalText; this.script = script;
        this.direction = direction; this.language = language;
        this.unitsPerEm = unitsPerEm; this.advance = advance;
        this.glyphs = new(lifetime, glyphs);
    }

    public PdfFont Font { get { EnsureAlive(); return font!; } }
    public string LogicalText { get { EnsureAlive(); return logicalText!; } }
    public PdfShapingScript Script { get { EnsureAlive(); return script; } }
    public PdfShapingDirection Direction { get { EnsureAlive(); return direction; } }
    public PdfShapingLanguage Language { get { EnsureAlive(); return language; } }
    public int UnitsPerEm { get { EnsureAlive(); return unitsPerEm; } }
    public IReadOnlyList<PdfShapedGlyph> Glyphs { get { EnsureAlive(); return glyphs; } }
    public decimal Advance { get { EnsureAlive(); return advance; } }

    internal PdfDocumentBuilder Owner { get { EnsureAlive(); return lifetime.Owner; } }
    internal ReadOnlySpan<PdfShapedGlyph> GlyphSpan => glyphs.Span;
    internal void EnsureAlive() => lifetime.EnsureAlive();

    public void Dispose()
    {
        // Clearing happens even if a faulty accounting callback throws. Disposing
        // an already disposed result never invokes that callback a second time.
        try { lifetime.Dispose(); }
        finally { font = null; logicalText = null; glyphs.Release(); }
    }
}

// One shared lifetime per result, rather than one closure per exposed collection.
// Callers account this object and each list together with the owned array/string
// capacities. The release callback is nonthrowing accounting, usable after cancel.
internal sealed class ShapedResultLifetime : IDisposable
{
    internal readonly PdfDocumentBuilder Owner;
    private readonly string objectName;
    private readonly long storage;
    private Action<long>? release;
    private bool disposed;

    internal ShapedResultLifetime(PdfDocumentBuilder owner, string objectName,
        Action<long> release, long storage)
    { Owner = owner; this.objectName = objectName; this.release = release; this.storage = storage; }

    internal void EnsureAlive()
    {
        if (disposed) throw new ObjectDisposedException(objectName);
        Owner.EnsureShapedResultOwnerAlive();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        var callback = release; release = null;
        callback!(storage);
    }
}

// Views and enumerators never retain an array independently of this list. A
// previously retrieved view therefore neither exposes nor retains disposed data.
internal sealed class ShapedResultList<T> : IReadOnlyList<T>
{
    private readonly ShapedResultLifetime lifetime;
    private T[]? values;

    internal ShapedResultList(ShapedResultLifetime lifetime, T[] values)
    { this.lifetime = lifetime; this.values = values; }

    public int Count { get { lifetime.EnsureAlive(); return values!.Length; } }
    public T this[int index] { get { lifetime.EnsureAlive(); return values![index]; } }
    internal ReadOnlySpan<T> Span { get { lifetime.EnsureAlive(); return values; } }
    internal void Release() => values = null;

    public IEnumerator<T> GetEnumerator()
    { lifetime.EnsureAlive(); return new Enumerator(this); }
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private sealed class Enumerator(ShapedResultList<T> owner) : IEnumerator<T>
    {
        private int index = -1;
        public T Current
        {
            get
            {
                var count = owner.Count;
                if (index < 0 || index >= count) throw new InvalidOperationException();
                return owner[index];
            }
        }
        object? IEnumerator.Current => Current;
        public bool MoveNext()
        {
            var count = owner.Count;
            if (index < count) index++;
            return index < count;
        }
        public void Reset() { _ = owner.Count; index = -1; }
        public void Dispose() { }
    }
}
