namespace PdfLibrary.Layout;

public static partial class PdfTableReportLayout
{
    private sealed partial class Planner
    {
        // Local, nonpaginated wrapping uses the same emitted advances and whole-word
        // normalization as paragraphs. Each word is measured once, never per page retry.
        private Wrapped Wrap(string text, PdfParagraphStyle style, decimal availableWidth,
            int? row, int? cell, string? kind, int paragraph)
        {
            var vertical = Measure(style, "");
            if (style.LineHeight < vertical.Ascent - vertical.Descent)
                throw new PdfTableLayoutException(kind is null ? "RowTooTall" : "BlockTooTall", row, cell, blockKind: kind);
            b.Storage(checked(32L + 2L * text.Length)); var painted = new char[text.Length];
            var result = new TableBuffer<LocalLine>(b);
            decimal height = 0, space = 0; var spaceMeasured = false; var hardIndex = 0; var hardStart = 0;
            while (true)
            {
                b.Work(); var end = hardStart;
                while (end < text.Length && text[end] is not '\r' and not '\n') { b.Work(); end++; }
                var at = hardStart; var paintedLength = 0; decimal advance = 0;
                var rangeStart = hardStart; var rangeEnd = hardStart; var hasWord = false;
                while (at < end)
                {
                    b.Work(); if (text[at] == ' ') { at++; continue; }
                    var wordStart = at;
                    while (at < end && text[at] != ' ') { b.Work(); at++; }
                    var length = at - wordStart;
                    b.Storage(checked(32L + 2L * length)); Visit(length); var word = text.Substring(wordStart, length);
                    var measured = Measure(style, word);
                    if (measured.Advance > availableWidth)
                        throw new PdfTableLayoutException("WordTooWide", row, cell, wordStart, kind);
                    if (hasWord && !spaceMeasured) { space = Measure(style, " ").Advance; spaceMeasured = true; }
                    if (hasWord && checked(advance + space + measured.Advance) > availableWidth)
                    { Place(); paintedLength = 0; advance = 0; hasWord = false; }
                    if (hasWord) { painted[paintedLength++] = ' '; advance = checked(advance + space); }
                    else rangeStart = wordStart;
                    for (var c = 0; c < word.Length; c++) { b.Work(); painted[paintedLength++] = word[c]; }
                    advance = checked(advance + measured.Advance); rangeEnd = at; hasWord = true;
                }
                Place();
                if (end == text.Length) break;
                b.Work(); hardStart = end + (text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? 2 : 1); hardIndex++;

                void Place()
                {
                    b.Work(); b.Cap((long)result.Count + 1, o.MaxLines, "MaxLines");
                    b.Storage(checked(160L + 2L * paintedLength)); Visit(paintedLength);
                    var rendered = new string(painted, 0, paintedLength);
                    result.Add(new(paragraph, hardIndex, rangeStart, rangeEnd - rangeStart, rendered, height, vertical.Ascent, advance, style));
                    height = checked(height + style.LineHeight);
                }
            }
            // First paragraph spacing-before is suppressed at the top of each local
            // cell; after spacing is included once. Block composition adds before
            // spacing only between occupied content, preserving paragraph semantics.
            height = checked(height + style.SpaceAfter);
            b.Storage(64); return new(result.Finish(), height);
        }
    }
}
