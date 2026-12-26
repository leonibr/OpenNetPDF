using System.Diagnostics;

namespace OpenNetPdf;

internal static partial class TextRegionAnalysis
{
    internal static PdfTextRegion Select(PdfTextLayout source, PdfPageBox region,
        PdfTextRegionOptions? options, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(region);
        if (!Finite(region) || region.Right <= region.Left || region.Top <= region.Bottom
            || !double.IsFinite(region.Right - region.Left) || !double.IsFinite(region.Top - region.Bottom))
            throw new ArgumentException("Region must have finite coordinates and positive finite dimensions.", nameof(region));
        var settings = options ?? new PdfTextRegionOptions();
        var selection = settings.Selection;
        var maxFragments = settings.MaxFragments; var maxGlyphs = settings.MaxGlyphs;
        var maxText = settings.MaxTextCodeUnits;
        var budget = new Budget(settings.MaxWork, settings.MaxAccountedStorageBytes, settings.Deadline, token);
        if ((uint)selection > (uint)PdfTextRegionSelection.Contained)
            throw new ArgumentException("Selection is not defined.", nameof(options));
        if (maxFragments <= 0 || maxGlyphs <= 0 || maxText <= 0)
            throw new ArgumentOutOfRangeException(nameof(options), "Region limits must be positive.");
        budget.Check();
        var fragments = source.Fragments; var glyphCount = source.Source.Glyphs.Count;
        if (fragments.Count > maxFragments) throw budget.Limit("MaxFragments");
        if (glyphCount > maxGlyphs) throw budget.Limit("MaxGlyphs");
        if (source.Source.Text.Length > maxText) throw budget.Limit("MaxTextCodeUnits");
        var classifications = budget.Allocate<byte>(fragments.Count, 1);
        int selectedCount = 0, partialCount = 0, excludedCount = 0;
        for (var i = 0; i < fragments.Count; i++)
        {
            budget.Work(20); var fragment = fragments[i];
            if (fragment.Index != i) throw InvalidSource();
            var box = fragment.Bounds;
            if (box is not null && !Finite(box)) throw InvalidSource();
            if (box is null || box.Right <= box.Left || box.Top <= box.Bottom)
            { classifications[i] = 3; excludedCount++; continue; }
            var contained = box.Left >= region.Left && box.Right <= region.Right
                && box.Bottom >= region.Bottom && box.Top <= region.Top;
            var intersects = Math.Max(box.Left, region.Left) < Math.Min(box.Right, region.Right)
                && Math.Max(box.Bottom, region.Bottom) < Math.Min(box.Top, region.Top);
            if (selection == PdfTextRegionSelection.Contained ? !contained : !intersects) continue;
            classifications[i] = contained ? (byte)1 : (byte)2;
            selectedCount++; if (!contained) partialCount++;
        }
        var selected = budget.Allocate<int>(selectedCount, 4);
        var partial = budget.Allocate<int>(partialCount, 4);
        var excluded = budget.Allocate<int>(excludedCount, 4);
        var spanScratch = budget.Allocate<PdfTextSourceSpan>(selectedCount, 8);
        var fragmentByGlyph = budget.Allocate<int>(glyphCount, 4);
        var localByGlyph = budget.Allocate<int>(glyphCount, 4);
        int selectedCursor = 0, partialCursor = 0, excludedCursor = 0, selectedGlyphs = 0;
        bool hasBounds = false; double left = 0, bottom = 0, right = 0, top = 0;
        for (var i = 0; i < fragments.Count; i++)
        {
            budget.Work(4); var kind = classifications[i];
            if (kind == 3) { excluded[excludedCursor++] = i; continue; }
            if (kind == 0) continue;
            var fragment = fragments[i]; var box = fragment.Bounds!;
            var span = fragment.SourceSpan;
            if (span.Utf16Start < 0 || span.Utf16Length < 0
                || (long)span.Utf16Start + span.Utf16Length > source.Source.Text.Length)
                throw InvalidSource();
            selected[selectedCursor] = i; spanScratch[selectedCursor++] = span;
            if (kind == 2) partial[partialCursor++] = i;
            if (!hasBounds) { left = box.Left; bottom = box.Bottom; right = box.Right; top = box.Top; hasBounds = true; }
            else { left = Math.Min(left, box.Left); bottom = Math.Min(bottom, box.Bottom);
                right = Math.Max(right, box.Right); top = Math.Max(top, box.Top); }
            budget.Work(16);
            if (fragment.GlyphIndices.Count != fragment.MetricQuads.Count) throw InvalidSource();
            for (var j = 0; j < fragment.GlyphIndices.Count; j++)
            {
                budget.Work(8); var index = fragment.GlyphIndices[j];
                if ((uint)index >= (uint)glyphCount) throw InvalidSource();
                if (fragmentByGlyph[index] != 0) continue;
                fragmentByGlyph[index] = i + 1; localByGlyph[index] = j; selectedGlyphs++;
            }
        }
        PdfPageBox? bounds = null;
        if (hasBounds)
        {
            if (!double.IsFinite(right - left) || !double.IsFinite(top - bottom)) throw Unsupported();
            budget.Storage(56); bounds = new(left, bottom, right, top);
        }
        var glyphs = budget.Allocate<int>(selectedGlyphs, 4);
        var quads = budget.Allocate<PdfTextQuad>(selectedGlyphs, 64);
        for (int i = 0, cursor = 0; i < glyphCount; i++)
        {
            budget.Work(4); if (fragmentByGlyph[i] == 0) continue;
            glyphs[cursor] = i;
            quads[cursor++] = fragments[fragmentByGlyph[i] - 1].MetricQuads[localByGlyph[i]];
        }
        var spans = UnionSpans(spanScratch, budget);
        var text = CopyText(source.Source.Text, spans, maxText, budget);
        budget.Storage(384); budget.Work(16); budget.Check();
        return new(source, region, selection, text, selected, spans, glyphs, quads, partial, excluded, bounds);
    }

    private static bool Finite(PdfPageBox box)
        => double.IsFinite(box.Left) && double.IsFinite(box.Bottom)
            && double.IsFinite(box.Right) && double.IsFinite(box.Top);

    private static InvalidOperationException InvalidSource()
        => new("The immutable layout has inconsistent fragment associations or geometry.");
    private static PdfException Unsupported()
        => new("UnsupportedFeature", "SelectRegion", featureId: "PDF-031");

    private sealed class Budget
    {
        private readonly long maxWork, maxStorage, started = Stopwatch.GetTimestamp();
        private readonly TimeSpan deadline;
        private readonly CancellationToken token;
        private long work, storage;
        private int sinceCheck;
        internal Budget(long maxWork, long maxStorage, TimeSpan deadline, CancellationToken token)
        {
            if (maxWork <= 0 || maxStorage <= 0 || deadline <= TimeSpan.Zero)
                throw new ArgumentOutOfRangeException("options", "Region limits and deadline must be positive.");
            this.maxWork = maxWork; this.maxStorage = maxStorage; this.deadline = deadline; this.token = token;
            Storage(512);
        }
        internal PdfException Limit(string name) => new("ResourceLimitExceeded", "SelectRegion", name, "PDF-080");
        internal void Check()
        {
            token.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(started) > deadline) throw Limit("Deadline");
        }
        internal void Work(long amount)
        {
            if (amount < 0 || amount > maxWork - work) throw Limit("MaxWork");
            while (amount != 0)
            {
                int part = (int)Math.Min(amount, 1024 - sinceCheck);
                amount -= part; work += part; sinceCheck += part;
                if (sinceCheck == 1024) { Check(); sinceCheck = 0; }
            }
        }
        internal void Storage(long amount)
        {
            if (amount < 0 || amount > maxStorage - storage) throw Limit("MaxAccountedStorageBytes");
            storage += amount;
        }
        internal T[] Allocate<T>(int count, int size)
        {
            if ((uint)count > Array.MaxLength) throw Limit("MaxAccountedStorageBytes");
            if (count == 0) return Array.Empty<T>();
            Storage(32L + (long)count * size); Work(count); return new T[count];
        }
    }
}
