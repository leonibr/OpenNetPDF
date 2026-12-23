namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private SubsetPlan PrepareUnicodeSubset(FontUse use, int index, CancellationToken token,
        long started, TimeSpan deadline, ref long work, string operation)
    {
        var operationWork = work; long scratch = 0;
        try
        {
            var font = use.Font; var facts = ShapedAdmissionFor(use, Charge).Facts;
            ReserveScratch(ArrayStorage(facts.GlyphCount)); var selected = new byte[facts.GlyphCount];
            for (var page = 0; page < pageCount; page++)
            {
                AddContent(pages[page].Content);
                for (var stamp = pages[page].Stamps; stamp is not null; stamp = stamp.Next)
                {
                    Charge(1);
                    if (stamp.FlattenPaint is not null) continue; // Its reachable AP recipe is scanned below.
                    if (stamp.Paragraph is { } paragraph)
                    {
                        foreach (var glyph in paragraph.Glyphs)
                        { Charge(1); if (ReferenceEquals(glyph.Use, use)) selected[glyph.GlyphId] = 1; }
                        continue;
                    }
                    if (!ReferenceEquals(stamp.Font!.Use.Font, font)) continue;
                    if (font.Unicode is null && !stamp.Font!.Use.Shaped) continue;
                    foreach (var code in stamp.Codes) { Charge(1); selected[stamp.ShapedRun is null ? font.Metrics!.Glyphs[code - 32] : code] = 1; }
                }
            }
            for (var group = transparencyGroups; group is not null; group = group.Next) { Charge(1); if (group.Used) AddContent(group.Content); }
            for (var pattern = patterns; pattern is not null; pattern = pattern.Next) { Charge(1); if (pattern.Used) AddContent(pattern.Content); }
            foreach (var appearance in FormParagraphAppearances(Charge))
                foreach (var glyph in ((FormParagraphAppearance)appearance.FormParagraphRecipe!).Paint.Glyphs)
                { Charge(1); if (ReferenceEquals(glyph.Use, use)) selected[glyph.GlyphId] = 1; }
            var count = 0; for (var i = 0; i < selected.Length; i++) { Charge(1); if (selected[i] != 0) count++; }
            ReserveScratch(ArrayStorage(count, 2)); var requested = new ushort[count]; var at = 0;
            for (var i = 0; i < selected.Length; i++) { Charge(1); if (selected[i] != 0) requested[at++] = (ushort)i; }
            Span<char> prefix = stackalloc char[6];
            while (true)
            {
                Check(); Charge(6);
                if (index >= 308915776) throw new PdfException("ResourceLimitExceeded", operation, "MaxSubsetNames", "PDF-080");
                var serial = index;
                for (var i = 5; i >= 0; i--) { prefix[i] = (char)('A' + serial % 26); serial /= 26; }
                if (!CopiedSubsetTagInUse(prefix, Charge)) break;
                index++;
            }
            var result = UnicodeTrueTypeSubsetEngine.Build(font.ProgramBytes, font.Length, requested, facts,
                font.Options, new string(prefix), operation, Charge, ReservePlan, ReleasePlan, Check);
            try { return new(font, result.ProgramBytes, result.Name, 0, result.Bounds, result, use.Shaped); }
            catch { result.Dispose(); throw; }

            void AddContent(PageContent? content)
            {
                for (var chunk = content?.First; chunk is not null; chunk = chunk.Next)
                for (var i = 0; i < chunk.Count; i++)
                {
                    Charge(1);
                    if (chunk.Commands[i].Paragraph is { } paragraph)
                        foreach (var glyph in paragraph.Glyphs) { Charge(1); if (ReferenceEquals(glyph.Use.Font, font)) selected[glyph.GlyphId] = 1; }
                    var run = chunk.Commands[i].Text;
                    if (run is null || !ReferenceEquals(run.Use.Font, font) || font.Unicode is null && !run.Use.Shaped) continue;
                    foreach (var code in run.Codes) { Charge(1); selected[run.Shaped is null ? font.Metrics!.Glyphs[code - 32] : code] = 1; }
                }
            }
        }
        finally { liveStorage -= scratch; work = operationWork; }
        void Check() => CheckBoundary(token, started, deadline, operation);
        void Charge(long amount)
        { while (amount > 0) { Check(); var step = Math.Min(1024, amount); ChargeContentWork(step, ref operationWork, operation); amount -= step; } }
        void ReserveScratch(long amount)
        { Check(); RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, amount, "MaxAccountedStorageBytes", operation); liveStorage += amount; scratch += amount; }
        void ReservePlan(long amount)
        { Check(); RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, amount, "MaxAccountedStorageBytes", operation); liveStorage += amount; subsetStorage += amount; }
        void ReleasePlan(long amount) { liveStorage -= amount; subsetStorage -= amount; }
    }
}
