using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class TextRun(FontUse use, ushort[] codes, decimal size, string? resourceKey = null)
    {
        internal readonly FontUse Use = use;
        internal readonly ushort[] Codes = codes;
        internal readonly decimal Size = size;
        internal readonly string? ResourceKey = resourceKey;
        internal ShapedPaint? Shaped;
        internal string? EditShow, EditedText;
        internal long EditStorage;
    }
    private sealed class FontUse(PdfFont font, int id)
    {
        internal readonly PdfFont Font = font;
        internal int Id = id;
        internal FontUse? Next;
        internal bool Shaped;
    }
    private sealed class PageFont(FontUse use, string? resourceKey = null)
    {
        internal readonly FontUse Use = use;
        internal readonly string? ResourceKey = resourceKey;
        internal PageFont? Next;
    }
    private FontUse? usedFonts, lastUsedFont;
    private int usedFontCount, usedFontObjectCount;
    private static int FontObjectCount(PdfFont font) => font.Metrics!.IsCff ? 4 : 6;
    private long lifetimeTextUnits;

    internal void AppendText(object identity, PdfFont font, string text, decimal x, decimal y, decimal size, CancellationToken token)
    {
        EnterOperation("DrawText", AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0;
        try
        {
            ThrowIfDisposed();
            var surface = ResolveDrawingSurface(identity);
            ArgumentNullException.ThrowIfNull(font); ArgumentNullException.ThrowIfNull(text);
            if (!ReferenceEquals(font.Owner, this)) throw new ArgumentException("Font belongs to a different builder.", nameof(font));
            Validate(x, nameof(x), false); Validate(y, nameof(y), false); Validate(size, nameof(size), true);
            Check(); Charge(1);
            var content = surface.Content;
            if (content?.HasPath == true) throw new InvalidOperationException("Text requires a terminated path.");
            if (text.Length == 0) return;
            if ((content?.Depth ?? 0) + (surface is Page page ? PageOriginalWrapperDepth(page) : 0) >= options.MaxGraphicsStateDepth)
                throw ContentLimit("MaxGraphicsStateDepth", "DrawText");
            if (text.Length > options.MaxTextCodeUnitsPerRun) throw ContentLimit("MaxTextCodeUnitsPerRun", "DrawText");
            if (text.Length > options.MaxLifetimeTextCodeUnits - lifetimeTextUnits) throw ContentLimit("MaxLifetimeTextCodeUnits", "DrawText");
            if (DrawingCommandCount(surface) + 7 > options.MaxContentCommandsPerPage) throw ContentLimit("MaxContentCommandsPerPage", "DrawText");
            var metrics = font.Metrics ?? throw new PdfException("UnsupportedFeature", "DrawText", featureId: "PDF-012");
            for (var i = 0; i < text.Length; i++)
            {
                Charge(1);
                var code = text[i];
                if (code is < ' ' or > '~' || metrics.Glyphs[code - 32] == 0)
                    throw new PdfException("UnsupportedFeature", "DrawText", featureId: "PDF-012");
            }
            FontUse? use = null;
            for (var entry = usedFonts; entry is not null; entry = entry.Next)
            { Charge(1); if (!entry.Shaped && ReferenceEquals(entry.Font, font)) { use = entry; break; } }
            PageFont? lastPage = null; PageFont? existingMembership = null; var pageHasFont = false;
            for (var entry = surface.Fonts; entry is not null; entry = entry.Next)
            { Charge(1); lastPage = entry; if (!entry.Use.Shaped && ReferenceEquals(entry.Use.Font, font)) { pageHasFont = true; existingMembership = entry; } }
            var newGlobal = use is null;
            var newPage = !pageHasFont;
            RequireCapacity(options.MaxFonts, (long)usedFontCount + copiedFontCount + (newGlobal ? 1 : 0),
                "MaxFonts", "DrawText");
            var needsChunk = content?.Last is null || content.Last.Count == 32;
            var objects = 2L + pageCount + (documentInfo is null ? 0 : 1) + contentPageCount + (content is null ? 1 : 0) + (usedFontObjectCount + (newGlobal ? FontObjectCount(font) : 0)) + usedImageObjectCount + copiedObjectCount + ScaleObjectCount;
            if (objects > options.MaxIndirectObjects) throw ContentLimit("MaxIndirectObjects", "DrawText");
            var reservation = 128 + ArrayStorage(text.Length, 2) + (content is null ? 512 : 0) + (needsChunk ? 8192 : 0) + (newGlobal ? 256 : 0) + (newPage ? 512 : 0);
            Check();
            if (reservation > options.MaxAccountedStorageBytes - liveStorage) throw ContentLimit("MaxAccountedStorageBytes", "DrawText");
            liveStorage += reservation;
            ushort[]? codes = null; TextRun? run = null; PageContent? next = null;
            CommandChunk? chunk = null; FontUse? nextUse = null; PageFont? pageUse = null;
            var committed = false;
            try
            {
                Charge(text.Length);
                codes = new ushort[text.Length];
                for (var i = 0; i < text.Length; i++) { Charge(1); codes[i] = text[i]; }
                nextUse = use ?? new FontUse(font, usedFontCount + 1);
                var key = newPage && surface is Page copiedPage && copiedPage.Copied is not null ? UniqueStampFontKey(copiedPage, Charge)
                    : newPage && surface is PatternDefinition ? PatternFontKey(surface, Charge) : existingMembership?.ResourceKey;
                pageUse = newPage ? new PageFont(nextUse, key) : null;
                next = content ?? new PageContent();
                chunk = needsChunk ? new CommandChunk() : next.Last!;
                run = new TextRun(nextUse, codes, size, key);
                Charge(1); Check();
                var candidate = new VectorCommand(VectorOperator.Text, x, y, default, 0, 0, 0, 0, run);
                candidate = PreparePatternCommand(surface, candidate, Charge, "DrawText");
                AdmitAuthoredPatternAppend(surface, candidate, Charge, "DrawText");
                using var revisions=StageStructureContentRevision(surface,Charge,Check,"DrawText");
                chunk.Commands[chunk.Count] = candidate;
                chunk.Count++;
                if (needsChunk) { if (next.Last is null) next.First = chunk; else next.Last.Next = chunk; next.Last = chunk; }
                next.Count++; next.NativeExtraCommands += 6;
                next.MaximumDepth = Math.Max(next.MaximumDepth, next.Depth + 1); // Emitted text uses an isolated q/Q pair.
                if (newGlobal) { if (lastUsedFont is null) usedFonts = nextUse; else lastUsedFont.Next = nextUse; lastUsedFont = nextUse; usedFontCount++; usedFontObjectCount += FontObjectCount(font); }
                if (newPage) { if (lastPage is null) surface.Fonts = pageUse; else lastPage.Next = pageUse; }
                if (content is null && surface is Page) contentPageCount++;
                surface.Content = next; CommitPatternCellData(surface, candidate);
                revisions?.Apply();
                lifetimeTextUnits += text.Length;
                committed = true;
            }
            finally
            {
                if (!committed) { codes = null; run = null; next = null; chunk = null; nextUse = null; pageUse = null; liveStorage -= reservation; }
            }
        }
        finally { ExitOperation(); }
        void Check() => CheckBoundary(token, started, options.Deadline, "DrawText");
        void Charge(long amount) { Check(); ChargeContentWork(amount, ref work, "DrawText"); }
        static void Validate(decimal value, string name, bool positive)
        {
            if (value < -1000000m || value > 1000000m || decimal.Round(value, 6) != value || (positive && value <= 0)) throw new ArgumentOutOfRangeException(name);
        }
    }
}
