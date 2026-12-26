namespace OpenNetPdf.Layout;

public static partial class PdfFlowLayout
{
    private sealed partial class Planner
    {
        private sealed class OwnedShape(PdfShapedParagraph paragraph, long storage)
        { internal PdfShapedParagraph? Paragraph = paragraph; internal long Storage = storage; }
        private readonly FlowBuffer<OwnedShape> ownedShapes;
        private sealed record Map(int Start, int Length, int Inline, int OriginalStart, bool Literal, string? Generated, int Note);
        private sealed record ExpandedText(string Value, PdfParagraphFontSpan[] Spans, Map[] Map,
            PdfParagraphFontSpan[] InlineSpans);
        private sealed record Wrapped(PdfShapedParagraph Shape, ExpandedText Text, Text Style, string Path);
        private PdfShapedParagraph Shape(string text, IReadOnlyList<PdfParagraphFontSpan> spans,
            IReadOnlyList<int>? ends, Text style)
        {
            b.Work();
            // These are explicit upper reservations, not measured CPU or RSS. Core enforces
            // the same lowerable work/storage bounds internally during the nested call.
            var work = Math.Min(10_000_000L, checked(131_072L + 1024L * text.Length));
            var storage = Math.Min(16_777_216L, checked(1_048_576L + 2048L * text.Length));
            b.Work(work); b.Storage(storage); b.Check();
            PdfShapedParagraph? result = null;
            try
            {
                var deadline = b.RemainingTime;
                if (deadline > TimeSpan.FromSeconds(30)) deadline = TimeSpan.FromSeconds(30);
                result = destination.ShapeParagraph(text, spans, new()
                {
                    BaseDirection = style.Direction, StandardLigatures = style.Ligatures, Kerning = style.Kerning,
                    LineEnds = ends, MaxWork = work, MaxAccountedStorageBytes = storage, Deadline = deadline
                }, token);
                var retained = checked(4096L + 2L * text.Length +
                    256L * (result.Lines.Count + result.Runs.Count + result.Glyphs.Count) +
                    32L * (result.ScalarUtf16Starts.Count + result.ResolvedLevels.Count + result.VisualRunIndices.Count));
                if (retained > storage) { b.Storage(retained - storage); storage = retained; }
                b.StorageFor(64, null); b.Check(); ownedShapes.Add(new(result, retained)); b.Release(storage - retained);
                return result;
            }
            catch { result?.Dispose(); b.Release(storage); throw; }
        }
        private void ReleaseShape(PdfShapedParagraph shape, bool cleanup = false)
        {
            if (!cleanup) b.Work(ownedShapes.Count);
            for (var i = ownedShapes.Count - 1; i >= 0; i--)
            {
                var entry = ownedShapes[i];
                if (!ReferenceEquals(entry.Paragraph, shape)) continue;
                shape.Dispose(); entry.Paragraph = null;
                if (!cleanup) b.Release(entry.Storage);
                entry.Storage = 0; return;
            }
        }
        private ExpandedText ExpandText(Text style, string path, string prefix, Pass? previous,
            string? prepended = null, string? generated = null)
        {
            var count = checked(style.Inlines.Length + (prepended is null ? 0 : 1));
            b.Cap((long)passInlines + count, o.MaxInlines, "MaxInlines"); passInlines += count;
            var strings = b.Array<string>(style.Inlines.Length + (prepended is null ? 0 : 1));
            var maps = new FlowBuffer<Map>(b); var spans = new FlowBuffer<PdfParagraphFontSpan>(b);
            var inlineSpans = new FlowBuffer<PdfParagraphFontSpan>(b);
            var at = 0; var offset = 0;
            if (prepended is not null)
            {
                if (style.Inlines.Length == 0) throw Error("EmptyFootnote", path);
                Generated(prepended.Length);
                Append(prepended, style.Inlines[0].FontKey, -1, false, generated, -1); strings[at++] = prepended;
            }
            for (var i = 0; i < style.Inlines.Length; i++)
            {
                b.Work(); var inline = style.Inlines[i]; var note = -1; string value; string? kind = null;
                if (inline.Kind == 0)
                {
                    value = inline.Value;
                    if (generated is not null && prepended is null) { kind = generated; Generated(value.Length); }
                    else
                    {
                        var seen = false;
                        for (var s = 0; s < passLiterals.Count; s++) { b.Work(); if (ReferenceEquals(passLiterals[s], inline)) { seen = true; break; } }
                        if (seen) Generated(value.Length); else passLiterals.Add(inline);
                    }
                }
                else if (inline.Kind == 1)
                {
                    kind = "PageReference"; var target = Resolve(prefix, inline.Value);
                    value = PageLabel(previous?.AnchorPage(target) ?? 0);
                    Generated(value.Length);
                }
                else
                {
                    kind = "FootnoteMarker"; note = NoteIndex(inline.Value, path);
                    b.Storage(64); b.Work(32); value = "[" + Number(noteNumbers[note]) + "]";
                    Generated(value.Length);
                }
                strings[at++] = value; Append(value, inline.FontKey, i, inline.Kind == 0 && kind is not "ListMarker" and not "TocLabel", kind, note);
            }
            b.Storage(checked(32L + 2L * offset)); var chars = b.Array<char>(offset); var dest = 0;
            foreach (var value in strings)
                for (var c = 0; c < value.Length; c++) { b.Work(); chars[dest++] = value[c]; }
            var text = new string(chars); b.Release(FlowBudget.Bytes<char>(chars.Length));
            b.Release(FlowBudget.Bytes<string>(strings.Length));
            b.Storage(64); return new(text, spans.Freeze(), maps.Freeze(), inlineSpans.Freeze());

            void Append(string value, string key, int index, bool literal, string? kind, int note)
            {
                b.Work(); var font = fonts[FontIndex(key)];
                if (value.Length != 0)
                {
                    b.Storage(64); inlineSpans.Add(new() { Utf16Start = offset, Utf16Length = value.Length,
                        Font = font.Handle, Profile = font.Profile, FallbackFonts = font.Fallback });
                    if (spans.Count != 0 && ReferenceEquals(spans[spans.Count - 1].Font, font.Handle)
                        && spans[spans.Count - 1].Profile == font.Profile
                        && CandidatesEqual(spans[spans.Count - 1].FallbackFonts, font.Fallback))
                    {
                        var last = spans[spans.Count - 1]; b.Storage(64);
                        spans[spans.Count - 1] = new() { Utf16Start = last.Utf16Start,
                            Utf16Length = checked(last.Utf16Length + value.Length), Font = font.Handle,
                            Profile = font.Profile, FallbackFonts = font.Fallback };
                    }
                    else { b.Storage(64); spans.Add(new() { Utf16Start = offset, Utf16Length = value.Length,
                        Font = font.Handle, Profile = font.Profile, FallbackFonts = font.Fallback }); }
                    b.Storage(64); maps.Add(new(offset, value.Length, index, 0, literal, kind, note));
                }
                offset = checked(offset + value.Length);
            }
            bool CandidatesEqual(IReadOnlyList<PdfFont> left, PdfFont[] right)
            {
                b.Work(); if (left.Count != right.Length) return false;
                for (var i = 0; i < right.Length; i++) { b.Work(); if (!ReferenceEquals(left[i], right[i])) return false; }
                return true;
            }
            void Generated(int length)
            {
                b.Cap(inputUnits + generatedUnits + length, o.MaxInputCodeUnits, "MaxInputCodeUnits");
                generatedUnits += length;
            }
        }
        private long generatedUnits;
        private int passInlines;
        private FlowBuffer<Inline> passLiterals = null!;
        private Wrapped Wrap(Text style, string path, string prefix, decimal width, Pass? previous,
            string? prepended = null, string? generated = null)
        {
            if (width <= 0) throw Error("InvalidContentArea", path, width);
            b.Storage(64);
            var text = ExpandText(style, path, prefix, previous, prepended, generated);
            if (text.InlineSpans.Length != text.Spans.Length)
            {
                // Preserve the explicit inline-boundary contract before coalescing identical
                // resolver outputs for the final contextual shape. Core validates grapheme
                // and joining boundaries; no host Unicode heuristic replaces that policy.
                var admission = Shape(text.Value, text.InlineSpans, null, style);
                ReleaseShape(admission);
            }
            if (text.Value.Length == 0)
                return new(Shape(text.Value, text.Spans, [], style), text, style, path);
            var analysisWork = checked(32_768L + 64L * text.Value.Length * text.Value.Length);
            var analysisStorage = checked(32_768L + 256L * text.Value.Length);
            b.Work(analysisWork); b.Storage(analysisStorage); b.Check();
            IReadOnlyList<PdfParagraphLineBreak> opportunities;
            try { opportunities = destination.GetParagraphLineBreaks(text.Value, token); }
            finally { b.Release(analysisStorage); }
            b.Storage(FlowBudget.Bytes<PdfParagraphLineBreak>(opportunities.Count));
            var ends = new FlowBuffer<int>(b); var start = 0;
            while (start < text.Value.Length)
            {
                b.Work(); var mandatory = text.Value.Length;
                for (var i = 0; i < opportunities.Count; i++)
                { b.Work(); var opportunity = opportunities[i]; if (opportunity.Utf16Offset > start && opportunity.Mandatory) { mandatory = opportunity.Utf16Offset; break; } }
                var found = false;
                for (var i = opportunities.Count - 1; i >= 0; i--)
                {
                    b.Work(); var candidate = opportunities[i].Utf16Offset;
                    if (candidate <= start || candidate > mandatory) continue;
                    b.Attempt();
                    var trialEnds = new FlowBuffer<int>(b);
                    for (var e = 0; e < ends.Count; e++) { b.Work(); trialEnds.Add(ends[e]); }
                    trialEnds.Add(candidate);
                    for (var m = 0; m < opportunities.Count; m++)
                    { b.Work(); if (opportunities[m].Mandatory && opportunities[m].Utf16Offset > candidate) trialEnds.Add(opportunities[m].Utf16Offset); }
                    var trial = trialEnds.Freeze(); PdfShapedParagraph? shape = null;
                    try
                    {
                        shape = Shape(text.Value, text.Spans, trial, style);
                        var line = shape.Lines[ends.Count]; b.Work();
                        var advance = checked(line.Advance * style.Size / 1000m);
                        if (advance > width) continue;
                        if (style.Height < (line.Ascent - line.Descent) * style.Size / 1000m)
                            throw Error("LineTooTall", path, width, style.Height, advance,
                                (line.Ascent - line.Descent) * style.Size / 1000m);
                        ends.Add(candidate); start = candidate; found = true; break;
                    }
                    catch (PdfParagraphLineBreakException error) when (error.Utf16Offset == candidate)
                    { /* This endpoint alone is an inadmissible shaped-context boundary. */ }
                    finally { if (shape is not null) ReleaseShape(shape); b.Release(FlowBudget.Bytes<int>(trial.Length)); }
                }
                if (!found) throw Error("TextTooWide", path, width);
            }
            var finalEnds = ends.Freeze();
            try { return new(Shape(text.Value, text.Spans, finalEnds, style), text, style, path); }
            finally { b.Release(FlowBudget.Bytes<int>(finalEnds.Length)); }
        }
        private string PageLabel(int page)
        {
            if (page > int.MaxValue - o.FirstPageNumber) throw new ArgumentOutOfRangeException(nameof(o.FirstPageNumber));
            b.Work(16); b.Storage(64); return Number(o.FirstPageNumber + page);
        }
    }
}
