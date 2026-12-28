using System.Buffers;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private Dictionary? textResources;
    private Dictionary? rootTextResources;
    private int extractionPage = -1;
    private bool extractCurrentPage;
    private PdfTextExtractionOptions extractionLimits = new();
    private PdfTextGlyph[] textGlyphs = [];
    private char[] textCharacters = [];
    private int glyphCapacity, characterCapacity;
    private int glyphCount, characterCount;
    private Action? mappingConsumer;
    private sealed record LiveTextDecoder(DecodedVectorTokenCursor Cursor, long Origin, LiveTextDecoder? Parent);
    private LiveTextDecoder? liveTextDecoder;

    private void DebitLiveTextDecoders()
    {
        for (var frame = liveTextDecoder; frame is not null; frame = frame.Parent)
        {
            budget.Work(1, frame.Origin);
            lifetimeContentBytes += frame.Cursor.DebitAccepted();
        }
    }

    private void RefreshLiveTextAllowances()
    {
        // Scalar cleanup bookkeeping only: do not replace a primary cancellation/source failure.
        for (var frame = liveTextDecoder; frame is not null; frame = frame.Parent)
            frame.Cursor.SetLifetimeAllowance(budget.Limits.MaxLifetimeContentBytes - lifetimeContentBytes + frame.Cursor.Accepted);
    }

    internal void SelectTextPage(int pageIndex, PdfTextExtractionOptions limits, object? identity = null)
    {
        if (limits.OptionalContentState is { } state && !ReferenceEquals(state.IdentityToken, identity))
            throw new ArgumentException("The optional-content state belongs to another document graph.", "options");
        (extractionPage, extractionLimits, extractionOptionalIdentity) = (pageIndex, limits, identity);
    }

    internal PdfPageText FinishText()
    {
        budget.Check();
        budget.Storage(256L + 256L * glyphCount + 128L + 2L * characterCount);
        var glyphs = new PdfTextGlyph[glyphCount];
        for (var i = 0; i < glyphCount; i++) { budget.Work(1); glyphs[i] = textGlyphs[i]; }
        var text = string.Create(characterCount, (textCharacters, budget), static (output, state) =>
        {
            for (var i = 0; i < output.Length; i++) { state.budget.Work(1); output[i] = state.textCharacters[i]; }
        });
        if (extractedCompatibility is not null) budget.Storage(128);
        return new PdfPageText(text, glyphs).WithCompatibility(extractedCompatibility);
    }

    private void GrowTextBuffer<T>(ref T[] buffer, int capacity, int count, long origin)
    {
        var next = RecycleAsyncSyntax ? ArrayPool<T>.Shared.Rent(capacity) : new T[capacity];
        try
        {
            for (var i = 0; i < count; i++) { budget.Work(1, origin); next[i] = buffer[i]; }
        }
        catch
        {
            if (RecycleAsyncSyntax) ArrayPool<T>.Shared.Return(next, clearArray: true);
            throw;
        }
        if (RecycleAsyncSyntax && buffer.Length != 0) ArrayPool<T>.Shared.Return(buffer, clearArray: true);
        buffer = next;
    }

    private void ClearTextOutputScratch()
    {
        if (RecycleAsyncSyntax)
        {
            if (textGlyphs.Length != 0) ArrayPool<PdfTextGlyph>.Shared.Return(textGlyphs, clearArray: true);
            if (textCharacters.Length != 0) ArrayPool<char>.Shared.Return(textCharacters, clearArray: true);
        }
        textGlyphs = []; textCharacters = [];
        glyphCount = characterCount = glyphCapacity = characterCapacity = 0;
    }

    private void EnsureTextCapacity(int units, long origin)
    {
        if (units <= characterCapacity - characterCount) return;
        var capacity = (int)Math.Min(extractionLimits.MaxTextCodeUnits,
            Math.Max(characterCount + (long)units, Math.Max(16L, 2L * characterCapacity)));
        budget.Storage((64L + 2L * capacity + 7) & ~7L, origin);
        GrowTextBuffer(ref textCharacters, capacity, characterCount, origin);
        characterCapacity = capacity;
    }

    private PdfException UnsupportedText(long? offset = null)
        => new("UnsupportedFeature", importCopier is not null ? budget.OperationName
            : extractionPage < 0 ? "Open" : "GetPageText", featureId: "PDF-030", sourceOffset: offset);

    private Value ResolveTextValue(Value value, bool allowStreamHeader = false)
    {
        if (value is not Reference reference) return value;
        DebitLiveTextDecoders();
        var end = lexer.End;
        var cursor = objectCursor;
        try { objectCursor = null; lexer.End = eof; return Resolve(reference, 0, allowStreamHeader); }
        finally { lexer.End = end; objectCursor = cursor; RefreshLiveTextAllowances(); }
    }

    private Dictionary? ReadTextResources(Value? value)
    {
        if (value is null or Null) return null;
        var dictionary = RequireDictionary(ResolveTextValue(value));
        BindTransparencyResourceScope(dictionary, value);
        ReadSourceDefaultColorSpaces(dictionary, 0);
        ReadPatternResources(dictionary, 0);
        ReadOptionalPropertyResources(dictionary, 0);
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1);
            if (pair.Value is Null) continue;
            if (Matches(pair.Key, "Pattern") || Matches(pair.Key, "Shading") || Matches(pair.Key, "Properties")) continue;
            if (Matches(pair.Key, "XObject"))
            {
                var objects = RequireDictionary(ResolveTextValue(pair.Value));
                foreach (var item in objects.Items)
                {
                    budget.Work(1);
                    if (item.Value is not Reference reference || !index.TryGetValue(reference.Object, out var entry)
                        || !entry.InUse || entry.Generation != reference.Generation) throw budget.Malformed();
                    QueueTransparencyResource(reference, dictionary, false, entry.Offset);
                }
                continue;
            }
            if (Matches(pair.Key, "ColorSpace"))
            { ReadTransparencyColorResources(RequireDictionary(ResolveTextValue(pair.Value)), dictionary, 0); continue; }
            if (Matches(pair.Key, "ExtGState"))
            {
                var states = RequireDictionary(ResolveTextValue(pair.Value));
                foreach (var state in states.Items) { budget.Work(1); _ = ReadTransparencyState(state.Value, SourceTransparency.Initial, TextMatrix.Identity, 0, TransparencyStateIdentity(state.Value, dictionary, state.Key, 0, pair.Value)); }
                continue;
            }
            if (Matches(pair.Key, "ProcSet"))
            {
                if (ResolveTextValue(pair.Value) is not Array names) throw budget.Malformed();
                foreach (var item in names.Items) { budget.Work(1); if (item is not Name) throw budget.Malformed(); }
                continue;
            }
            if (!Matches(pair.Key, "Font")) throw budget.Unsupported();
            var fonts = RequireDictionary(ResolveTextValue(pair.Value));
            foreach (var font in fonts.Items)
            {
                budget.Work(1);
                var definition = RequireDictionary(ResolveTextValue(font.Value));
                if (currentTransparencyResource is not null && importCopier is null) _ = ReadSimpleTextFont(definition);
            }
        }
        return dictionary.Items.Count == 0 ? null : dictionary;
    }

    private void ReadRawMappingStream(Reference reference, Action consume)
    {
        DebitLiveTextDecoders();
        var previous = mappingConsumer;
        var cursor = objectCursor;
        var end = lexer.End;
        try
        {
            objectCursor = null;
            lexer.End = eof;
            mappingConsumer = consume;
            ReadContents(reference);
        }
        finally { mappingConsumer = previous; objectCursor = cursor; lexer.End = end; RefreshLiveTextAllowances(); }
    }

    private void ConsumeSelectedStream(IVectorTokenCursor cursor, Reference reference, long origin)
    {
        var saved = objectCursor;
        var previousDecoder = liveTextDecoder;
        ForwardObjectCursor? adapter = null;
        var admitted = false;
        try
        {
            if (cursor is DecodedVectorTokenCursor decoded)
            {
                budget.Storage(4096, origin); admitted = true;
                adapter = new ForwardObjectCursor(budget, lexer, origin, 0, decoded, untilDecodedEnd: true);
                objectCursor = adapter;
                liveTextDecoder = new LiveTextDecoder(decoded, origin, previousDecoder);
            }
            else objectCursor = null;
            if (mappingConsumer is { } consume) consume();
            else ReadRawTextContent(reference);
        }
        finally
        {
            objectCursor = saved; adapter = null;
            liveTextDecoder = previousDecoder;
            if (admitted) budget.ReleaseStorage(4096);
        }
    }

}
