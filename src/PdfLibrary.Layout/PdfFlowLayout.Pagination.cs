namespace PdfLibrary.Layout;

public static partial class PdfFlowLayout
{
    private sealed partial class Planner
    {
        private readonly record struct Position(int Unit, int Column, decimal Used, decimal Top);
        private sealed record Allocation(Position[] Positions, int[] Notes, decimal NoteHeight, int End);
        private void Paginate(Pass pass, Pass? previous, decimal bodyWidth, decimal bodyHeight)
        {
            var consumedNotes = b.Array<bool>(notes.Length);
            var measuredNotes = b.Array<Wrapped?>(notes.Length);
            var noteHeights = b.Array<decimal>(notes.Length);
            for (var n = 0; n < notes.Length; n++)
            {
                b.Work(); if (noteNumbers[n] == 0) continue;
                var note = notes[n];
                var nonempty = false;
                foreach (var inline in note.Text.Inlines)
                { b.Work(); if (inline.Kind == 1 || inline.Value.Length != 0) nonempty = true; }
                if (!nonempty) throw Error("EmptyFootnote", note.Path);
                b.Storage(64); b.Work(32); var marker = Number(noteNumbers[n]) + ". ";
                var wrapped = Wrap(note.Text, note.Path, "", bodyWidth, previous, marker, "FootnoteMarker");
                pass.Shapes.Add(wrapped); measuredNotes[n] = wrapped;
                noteHeights[n] = checked(wrapped.Shape.Lines.Count * wrapped.Style.Height + wrapped.Style.Before + wrapped.Style.After);
            }
            var start = 0; var nextBaseline = (decimal)o.PageSize.Height - o.MarginTop; var nextX = o.MarginLeft;
            while (start < pass.Units.Count)
            {
                b.Check();
                while (start < pass.Units.Count && !pass.Units[start].Consumes) { b.Work(); start++; }
                if (start == pass.Units.Count) break;
                var region = pass.Units[start].Entry.Region; var boundary = start;
                while (boundary < pass.Units.Count)
                {
                    b.Work(); var unit = pass.Units[boundary];
                    if (unit.Entry.Region != region || !unit.Consumes) break;
                    boundary++;
                }
                // The no-note maximal prefix is a finite upper bound; body and notes are
                // then tested together in descending logical frontier order.
                var upper = Fit(pass, start, boundary, region, bodyHeight, 0, false, out var noNotes);
                noNotes?.Positions.Clear();
                if (upper == start)
                {
                    var first = pass.Units[start];
                    var reason = first.Entry.Node.Kind == Kind.Image ? "ImageTooTall" : first.KeepThrough >= start ? "HeadingKeepTooTall" : "LineTooTall";
                    throw Error(reason, first.Entry.Path, RegionWidth(region, bodyWidth) - first.Entry.Indent, bodyHeight, null, first.Height);
                }
                Allocation? selected = null;
                var hadNote = false;
                for (var end = upper; end > start; end--)
                {
                    b.Work(); var candidateNotes = new FlowBuffer<int>(b); decimal band = 0;
                    for (var u = start; u < end; u++)
                    foreach (var n in pass.Units[u].Notes)
                    {
                        b.Work(); if (consumedNotes[n]) continue; var present = false;
                        for (var k = 0; k < candidateNotes.Count; k++) { b.Work(); if (candidateNotes[k] == n) { present = true; break; } }
                        if (present) continue;
                        candidateNotes.Add(n); band = checked(band + noteHeights[n]);
                    }
                    if (candidateNotes.Count != 0)
                    { hadNote = true; band = checked(band + o.FootnoteSeparatorThickness + candidateNotes.Count * o.FootnoteGap); }
                    var fit = Fit(pass, start, end, region, bodyHeight, band, true, out var positions);
                    if (fit == end)
                    {
                        selected = new(positions!.Positions.Freeze(), candidateNotes.Freeze(), band, end); break;
                    }
                    candidateNotes.Clear(); positions?.Positions.Clear();
                }
                if (selected is null)
                    throw Error(hadNote ? "FootnoteTooTall" : pass.Units[start].KeepThrough >= start ? "HeadingKeepTooTall" : "LineTooTall", pass.Units[start].Entry.Path,
                        RegionWidth(region, bodyWidth), bodyHeight, null, pass.Units[start].Height);
                b.Cap((long)pass.Pages.Count + 1, o.MaxPages, "MaxPages");
                var pageIndex = pass.Pages.Count; var top = (decimal)o.PageSize.Height - o.MarginTop;
                pass.Pages.Add(new(pageIndex, PageLabel(pageIndex), o.MarginLeft, top, bodyWidth, bodyHeight, selected.NoteHeight));
                Diagnostic(pass, "PageAdvanced", Source(pass.Units[start].Entry.Path), pageIndex, 0, bodyWidth, bodyHeight - selected.NoteHeight);
                var lastColumn = 0;
                foreach (var position in selected.Positions)
                {
                    b.Work(); var unit = pass.Units[position.Unit];
                    var r = regions[region]; var width = RegionWidth(region, bodyWidth);
                    var x = o.MarginLeft + position.Column * (width + r.Gap) + unit.Entry.Indent;
                    var y = top - position.Used;
                    nextX = x;
                    nextBaseline = y - unit.Height - Math.Min(unit.After,
                        bodyHeight - selected.NoteHeight - position.Used - unit.Height);
                    if (lastColumn != position.Column)
                    { Diagnostic(pass, "ColumnAdvanced", Source(unit.Entry.Path), pageIndex, position.Column, width, bodyHeight - selected.NoteHeight); lastColumn = position.Column; }
                    var baseline = y - unit.Ascent;
                    foreach (var anchor in unit.Anchors)
                    {
                        b.Work(); pass.Anchors.Add(new(anchor, Source(unit.Entry.Path), pageIndex, PageLabel(pageIndex), x, baseline));
                    }
                    if (unit.Text is not null) PaintLine(pass, unit.Text, unit.Line, pageIndex, position.Column, x, baseline, unit.PaintKind);
                    else pass.Images.Add(new(Source(unit.Entry.Path), pageIndex, position.Column,
                        decimal.Round(x + unit.ImageOffsetX, 6), decimal.Round(y - unit.Entry.Node.Height + unit.ImageOffsetY, 6), unit.ImageWidth, unit.ImageHeight, unit.Entry.Node.Image!));
                    foreach (var marker in unit.Markers)
                    {
                        b.Work(); var advance = marker.Text.Shape.Lines[0].Advance * marker.Text.Style.Size / 1000m;
                        var markerX = o.MarginLeft + position.Column * (width + r.Gap) + marker.Marker.Right - marker.Marker.Gap - advance;
                        PaintLine(pass, marker.Text, 0, pageIndex, position.Column, markerX, baseline, "ListMarker");
                    }
                    if (unit.Label is not null)
                        PaintLine(pass, unit.Label, 0, pageIndex, position.Column, o.MarginLeft + unit.LabelX, baseline, "TocLabel");
                    if (position.Unit == start && unit.Markers.Length == 0 && unit.Entry.Indent > 0)
                        Diagnostic(pass, "ListContinued", Source(unit.Entry.Path), pageIndex, position.Column, width - unit.Entry.Indent, bodyHeight - selected.NoteHeight);
                }
                var noteY = o.MarginBottom + selected.NoteHeight - o.FootnoteSeparatorThickness - o.FootnoteGap;
                foreach (var n in selected.Notes)
                {
                    b.Work(); var note = measuredNotes[n]!;
                    pass.Footnotes.Add(new(notes[n].Key, noteNumbers[n], Source(notes[n].Path), pageIndex,
                        o.MarginLeft, noteY, bodyWidth, noteHeights[n]));
                    Diagnostic(pass, "NoteReserved", Source(notes[n].Path), pageIndex, null, bodyWidth, noteHeights[n]);
                    noteY -= note.Style.Before;
                    for (var line = 0; line < note.Shape.Lines.Count; line++)
                    {
                        b.Work(); var baseline = noteY - note.Shape.Lines[line].Ascent * note.Style.Size / 1000m;
                        PaintLine(pass, note, line, pageIndex, 0, o.MarginLeft, baseline, "FootnoteText"); noteY -= note.Style.Height;
                    }
                    noteY -= note.Style.After + o.FootnoteGap; consumedNotes[n] = true;
                }
                b.Release(FlowBudget.Bytes<Position>(selected.Positions.Length));
                b.Release(FlowBudget.Bytes<int>(selected.Notes.Length));
                start = selected.End;
            }
            if (pass.Pages.Count == 0)
                pass.Pages.Add(new(0, PageLabel(0), o.MarginLeft, (decimal)o.PageSize.Height - o.MarginTop, bodyWidth, bodyHeight, 0));
            var final = pass.Pages[pass.Pages.Count - 1];
            foreach (var key in trailingAnchors)
            { b.Work(); pass.Anchors.Add(new(key, Source("blocks"), final.PageIndex, final.Label, nextX, nextBaseline)); }
            for (var i = 0; i < expanded.Count; i++)
            {
                b.Work(); var entry = expanded[i];
                b.Work(entry.Path.Length);
                if (entry.Path.Contains("/component/", StringComparison.Ordinal)) Diagnostic(pass, "ComponentExpanded", Source(entry.Path));
                if (entry.Node.Text is null) continue;
                foreach (var inline in entry.Node.Text.Inlines)
                { b.Work(); if (inline.Kind == 1) Diagnostic(pass, "ReferenceResolved", Source(entry.Path, "PageReference"), pass.AnchorPage(Resolve(entry.Prefix, inline.Value))); }
            }
        }
        private sealed record FitResult(FlowBuffer<Position> Positions);
        private int Fit(Pass pass, int start, int end, int region, decimal bodyHeight, decimal band,
            bool all, out FitResult? result)
        {
            b.Attempt(); var positions = new FlowBuffer<Position>(b); result = new(positions);
            var available = bodyHeight - band; var columns = regions[region].Columns;
            if (available <= 0) return start;
            var column = 0; decimal used = 0;
            for (var u = start; u < end; u++)
            {
                b.Work(); var unit = pass.Units[u];
                var before = used == 0 ? 0 : unit.Before;
                var required = unit.Height;
                if (unit.KeepThrough >= u)
                {
                    if (all && unit.KeepThrough >= end) return u;
                    for (var keep = u + 1; keep <= unit.KeepThrough && keep < pass.Units.Count; keep++)
                    { b.Work(); var next = pass.Units[keep]; if (!next.Consumes) continue; required += next.Before + next.Height + pass.Units[keep - 1].After; }
                    if (required > available)
                    { if (u == start && band == 0) throw Error("HeadingKeepTooTall", unit.Entry.Path, null, available, null, required); return u; }
                }
                if (unit.Height > available) return u;
                if (before + required > available - used)
                { column++; used = 0; before = 0; if (column >= columns) return u; }
                used += before;
                positions.Add(new(u, column, used, bodyHeight));
                used += unit.Height; used += Math.Min(unit.After, available - used);
            }
            return end;
        }
        private void PaintLine(Pass pass, Wrapped wrapped, int lineIndex, int page, int column,
            decimal x, decimal baseline, string kind)
        {
            b.Work(); var line = wrapped.Shape.Lines[lineIndex]; var text = wrapped.Text.Value;
            var start = line.Utf16Start; var length = line.Utf16Length;
            var source = Source(wrapped.Path, kind is "Paragraph" or "Heading" ? null : kind);
            foreach (var map in wrapped.Text.Map)
            {
                b.Work(); if (map.Start >= start + length || map.Start + map.Length <= start) continue;
                var original = map.Literal && kind is not "ListMarker" and not "TocLabel";
                source = new(wrapped.Path, map.Inline < 0 || kind == "TocTitle" ? null : map.Inline,
                    original ? Math.Max(0, start - map.Start) : null,
                    original ? Math.Min(start + length, map.Start + map.Length) - Math.Max(start, map.Start) : null,
                    map.Generated ?? (kind is "Paragraph" or "Heading" ? null : kind)); break;
            }
            b.Cap((long)pass.Text.Count + 1, o.MaxLines, "MaxLines");
            pass.Text.Add(new(source, page, column, start, length, b.Slice(text, start, length),
                decimal.Round(x, 6), decimal.Round(baseline, 6), line.Advance * wrapped.Style.Size / 1000m,
                wrapped.Style.Height, kind));
            pass.Draws.Add(new(wrapped.Shape, lineIndex, page, decimal.Round(x, 6), decimal.Round(baseline, 6), wrapped.Style.Size, wrapped.Style.Height));
        }
    }
}
