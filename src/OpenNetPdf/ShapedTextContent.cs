using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace OpenNetPdf;

public sealed partial class PdfPageBuilder
{
    public void DrawShapedText(PdfShapedTextRun run, decimal x, decimal y, decimal fontSize,
        CancellationToken cancellationToken = default) => owner.AppendShapedText(identity, run, x, y, fontSize, cancellationToken);
}

public sealed partial class PdfDocumentBuilder
{
    private sealed record ShapedPaint(string LogicalText, PdfShapedGlyph[] Glyphs, int UnitsPerEm);

    internal void AppendShapedText(object identity, PdfShapedTextRun result, decimal x, decimal y, decimal size, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(result); ShapedScalar(x, nameof(x)); ShapedScalar(y, nameof(y)); ShapedScalar(size, nameof(size), true);
        EnterOperation("DrawShapedText", AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0, reserved = 0;
        try
        {
            ThrowIfDisposed(); Check(); result.EnsureAlive();
            if (!ReferenceEquals(result.Owner, this)) throw new ArgumentException("Result belongs to a different builder.", nameof(result));
            var surface = ResolveDrawingSurface(identity); var content = surface.Content;
            if (content?.HasPath == true) throw new InvalidOperationException("Text requires a terminated path.");
            var text = result.LogicalText; if (text.Length == 0) return;
            var placement = ShapedPlacementMatrix(surface, Charge, "DrawShapedText");
            if (text.Length > options.MaxLifetimeTextCodeUnits - lifetimeTextUnits) throw ContentLimit("MaxLifetimeTextCodeUnits", "DrawShapedText");
            var glyphs = result.GlyphSpan;
            var commands = 12L + 2L * glyphs.Length;
            RequireCapacity(options.MaxContentCommandsPerPage, DrawingCommandCount(surface) + commands, "MaxContentCommandsPerPage", "DrawShapedText");
            RequireCapacity(options.MaxGraphicsStateDepth, (content?.Depth ?? 0) + (surface is Page p ? PageOriginalWrapperDepth(p) : 0) + 1L, "MaxGraphicsStateDepth", "DrawShapedText");
            var font = result.Font; FontUse? use = null; PageFont? member = null;
            for (var item = usedFonts; item is not null; item = item.Next) { Charge(1); if (item.Shaped && ReferenceEquals(item.Font, font)) { use = item; break; } }
            for (var item = surface.Fonts; item is not null; item = item.Next) { Charge(1); if (item.Use.Shaped && ReferenceEquals(item.Use.Font, font)) { member = item; break; } }
            var newGlobal = use is null; var newPage = member is null;
            RequireCapacity(options.MaxFonts, usedFontCount + copiedFontCount + (newGlobal ? 1L : 0), "MaxFonts", "DrawShapedText");
            RequireCapacity(options.MaxIndirectObjects, 2L + pageCount + (documentInfo is null ? 0 : 1) + contentPageCount + (content is null ? 1 : 0)
                + usedFontObjectCount + (newGlobal ? 6 : 0) + usedImageObjectCount + copiedObjectCount + ScaleObjectCount, "MaxIndirectObjects", "DrawShapedText");
            var chunkNeeded = content?.Last is null || content.Last.Count == 32;
            var candidateStorage = 512 + ArrayStorage(text.Length + 1, 2) + ArrayStorage(glyphs.Length, Unsafe.SizeOf<PdfShapedGlyph>()) + ArrayStorage(glyphs.Length, 2)
                + (content is null ? 512 : 0) + (chunkNeeded ? 8192 : 0) + (newGlobal ? 256 : 0) + (newPage ? 512 : 0);
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, candidateStorage, "MaxAccountedStorageBytes", "DrawShapedText"); liveStorage += candidateStorage; reserved = candidateStorage;
            var snapshot = new PdfShapedGlyph[glyphs.Length]; var gids = new ushort[glyphs.Length]; decimal penX = 0, penY = 0;
            for (var i = 0; i < glyphs.Length; i++)
            {
                Charge(1); var g = glyphs[i];
                var px = x + (penX + g.XOffset) * size / result.UnitsPerEm;
                var py = y + (penY + g.YOffset) * size / result.UnitsPerEm;
                if (px < -1_000_000 || px > 1_000_000 || py < -1_000_000 || py > 1_000_000) throw ContentLimit("ShapingCoordinateLimit", "DrawShapedText");
                AdmitShapedPlacement(placement, px, py, Charge, "DrawShapedText");
                snapshot[i] = g; gids[i] = g.GlyphId; penX += g.XAdvance; penY += g.YAdvance;
            }
            Charge(text.Length); var logical = new string(text.AsSpan());
            var nextUse = use ?? new FontUse(font, usedFontCount + 1) { Shaped = true };
            var key = member?.ResourceKey ?? (newPage && surface is Page copied && copied.Copied is not null ? UniqueStampFontKey(copied, Charge)
                : newPage && surface is PatternDefinition ? PatternFontKey(surface, Charge) : null);
            var nextMember = member ?? new PageFont(nextUse, key);
            var run = new TextRun(nextUse, gids, size, key) { Shaped = new(logical, snapshot, result.UnitsPerEm) };
            var next = content ?? new PageContent(); var chunk = chunkNeeded ? new CommandChunk() : next.Last!;
            Check(); Charge(1);
            var candidate = new VectorCommand(VectorOperator.Text, x, y, default, 0, 0, 0, 0, run);
            candidate = PreparePatternCommand(surface, candidate, Charge, "DrawShapedText");
            AdmitAuthoredPatternAppend(surface, candidate, Charge, "DrawShapedText");
            using var revisions=StageStructureContentRevision(surface,Charge,Check,"DrawShapedText");
            chunk.Commands[chunk.Count++] = candidate;
            if (chunkNeeded) { if (next.Last is null) next.First = chunk; else next.Last.Next = chunk; next.Last = chunk; }
            next.Count++; next.NativeExtraCommands += commands - 1; next.MaximumDepth = Math.Max(next.MaximumDepth, next.Depth + 1);
            if (newGlobal) { if (lastUsedFont is null) usedFonts = nextUse; else lastUsedFont.Next = nextUse; lastUsedFont = nextUse; usedFontCount++; usedFontObjectCount += 6; }
            if (newPage) { nextMember.Next = surface.Fonts; surface.Fonts = nextMember; }
            if (content is null && surface is Page) contentPageCount++;
            surface.Content = next; CommitPatternCellData(surface, candidate); lifetimeTextUnits += text.Length; reserved = 0;
            revisions?.Apply();
        }
        finally { liveStorage -= reserved; ExitOperation(); }
        void Check() => CheckBoundary(token, started, options.Deadline, "DrawShapedText");
        void Charge(long amount) { while (amount > 0) { Check(); var step = Math.Min(1024, amount); ChargeContentWork(step, ref work, "DrawShapedText"); amount -= step; } }
    }
}
