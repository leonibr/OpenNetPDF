namespace OpenNetPdf.Layout;

public static partial class PdfFlowLayout
{
    private sealed partial class Planner
    {
        private sealed class Pass(Planner owner, FlowBudget.AllocationScope scope) : IDisposable
        {
            internal readonly FlowBuffer<PdfFlowPagePlacement> Pages = new(owner.b);
            internal readonly FlowBuffer<PdfFlowTextPlacement> Text = new(owner.b);
            internal readonly FlowBuffer<PdfFlowImagePlacement> Images = new(owner.b);
            internal readonly FlowBuffer<PdfFlowAnchorPlacement> Anchors = new(owner.b);
            internal readonly FlowBuffer<PdfFlowFootnotePlacement> Footnotes = new(owner.b);
            internal readonly FlowBuffer<PdfFlowDiagnostic> Diagnostics = new(owner.b);
            internal readonly FlowBuffer<FlowDraw> Draws = new(owner.b);
            internal readonly FlowBuffer<Wrapped> Shapes = new(owner.b);
            internal readonly FlowBuffer<Unit> Units = new(owner.b);
            internal bool Transferred;
            internal int AnchorPage(string key)
            {
                for (var i = 0; i < Anchors.Count; i++)
                { owner.b.Work(); if (owner.b.Equal(key, Anchors[i].QualifiedKey)) return Anchors[i].PageIndex; }
                return 0;
            }
            public void Dispose()
            {
                if (Transferred) return;
                for (var i = 0; i < Shapes.Count; i++) owner.ReleaseShape(Shapes[i].Shape, true);
                Pages.Clear(); Text.Clear(); Images.Clear(); Anchors.Clear(); Footnotes.Clear(); Diagnostics.Clear();
                Draws.Clear(); Shapes.Clear(); Units.Clear();
                if (ReferenceEquals(owner.b.CurrentScope, scope)) owner.passLiterals?.Clear();
                owner.b.ReleaseScope(scope);
            }
        }
        private sealed class Unit
        {
            internal required Entry Entry;
            internal Wrapped? Text;
            internal int Line;
            internal decimal Height, Before, After, ImageWidth, ImageHeight;
            internal decimal Ascent;
            internal decimal ImageOffsetX, ImageOffsetY;
            internal MarkerPaint[] Markers = [];
            internal string[] Anchors = [];
            internal int[] Notes = [];
            internal int KeepThrough = -1;
            internal Wrapped? Label;
            internal string PaintKind = "Paragraph";
            internal decimal LabelX;
            internal bool Consumes => Text is not null || Entry.Node.Kind == Kind.Image;
        }
        private sealed record MarkerPaint(Marker Marker, Wrapped Text);
        private sealed class ItemState(Marker marker, int start)
        { internal readonly Marker Marker = marker; internal readonly int Start = start; internal bool Consumed; }
        private bool diagnosticOmitted;
        internal PdfFlowPlan Run(PdfFlowDocument doc)
        {
            SnapshotDocument(doc);
            var bodyWidth = (decimal)o.PageSize.Width - o.MarginLeft - o.MarginRight;
            var bodyHeight = (decimal)o.PageSize.Height - o.MarginTop - o.MarginBottom;
            if (bodyWidth <= 0 || bodyHeight <= 0 || o.FootnoteSeparatorWidth > bodyWidth)
                throw Error("InvalidContentArea", "blocks", bodyWidth, bodyHeight);
            Expand();
            Pass? previous = null;
            try
            {
                for (var passIndex = 1; passIndex <= o.MaxLayoutPasses; passIndex++)
                {
                    b.Work(); generatedUnits = 0; passInlines = 0; diagnosticOmitted = false;
                    var scope = b.BeginScope(); var current = new Pass(this, scope); activePass = current;
                    passLiterals = new(b);
                    BuildUnits(current, previous, bodyWidth);
                    Paginate(current, previous, bodyWidth, bodyHeight);
                    var stable = !hasReferences || previous is not null && SamePass(previous, current);
                    if (stable)
                    {
                        if (previous is not null) b.Work((long)previous.Shapes.Count * ownedShapes.Count);
                        previous?.Dispose(); previous = null;
                        var shapeArray = b.Array<PdfShapedParagraph>(current.Shapes.Count);
                        for (var i = 0; i < shapeArray.Length; i++) { b.Work(); shapeArray[i] = current.Shapes[i].Shape; }
                        b.Storage(1024); b.Check();
                        var result = new PdfFlowPlan(destination, o, passIndex, guard!, shapeArray,
                            current.Draws.Freeze(), current.Pages.Freeze(), current.Text.Freeze(), current.Images.Freeze(),
                            current.Anchors.Freeze(), current.Footnotes.Freeze(), current.Diagnostics.Freeze());
                        current.Transferred = true; activePass = null; guard = null;
                        for (var i = 0; i < ownedShapes.Count; i++) ownedShapes[i].Paragraph = null;
                        return result;
                    }
                    if (previous is not null) b.Work((long)previous.Shapes.Count * ownedShapes.Count);
                    previous?.Dispose(); previous = current; activePass = null;
                }
                throw Error("RelayoutLimit", "blocks");
            }
            finally { previous?.Dispose(); }
        }
        private bool SamePass(Pass left, Pass right)
        {
            b.Work();
            if (left.Pages.Count != right.Pages.Count || left.Anchors.Count != right.Anchors.Count
                || left.Text.Count != right.Text.Count || left.Images.Count != right.Images.Count
                || left.Footnotes.Count != right.Footnotes.Count) return false;
            for (var i = 0; i < left.Pages.Count; i++) { b.Work(); if (left.Pages[i] != right.Pages[i]) return false; }
            for (var i = 0; i < left.Anchors.Count; i++)
            {
                b.Work(); var a = left.Anchors[i]; var z = right.Anchors[i];
                if (!b.Equal(a.QualifiedKey, z.QualifiedKey) || a.PageIndex != z.PageIndex || a.X != z.X || a.Y != z.Y) return false;
            }
            for (var i = 0; i < left.Text.Count; i++)
            {
                b.Work(); var a = left.Text[i]; var z = right.Text[i];
                if (a.PageIndex != z.PageIndex || a.ColumnIndex != z.ColumnIndex || a.Utf16Start != z.Utf16Start
                    || a.Utf16Length != z.Utf16Length || a.X != z.X || a.BaselineY != z.BaselineY
                    || a.Advance != z.Advance || !b.Equal(a.Text, z.Text)) return false;
            }
            for (var i = 0; i < left.Footnotes.Count; i++)
            { b.Work(); if (left.Footnotes[i] != right.Footnotes[i]) return false; }
            return true;
        }
        private decimal RegionWidth(int region, decimal bodyWidth)
        {
            var r = regions[region]; var width = (bodyWidth - (r.Columns - 1) * r.Gap) / r.Columns;
            if (width <= 0) throw Error("InvalidContentArea", "blocks", width); return width;
        }
        private void BuildUnits(Pass pass, Pass? previous, decimal bodyWidth)
        {
            var pendingAnchors = new FlowBuffer<string>(b); var items = new FlowBuffer<ItemState>(b);
            var pendingMarkers = new FlowBuffer<MarkerPaint>(b); decimal itemSpace = 0;
            for (var e = 0; e < expanded.Count; e++)
            {
                b.Work(); var entry = expanded[e]; var n = entry.Node;
                MarkerSentinel? sentinel = null;
                for (var j = 0; j < markerSentinels.Count; j++)
                { b.Work(); if (ReferenceEquals(markerSentinels[j].Node, n)) { sentinel = markerSentinels[j]; break; } }
                if (sentinel is not null)
                {
                    if (sentinel.Start)
                    {
                        b.Storage(64); items.Add(new(sentinel.Marker, pass.Units.Count));
                        itemSpace += sentinel.Space;
                        var font = sentinel.Marker.Font;
                        var style = new Text([new(0, sentinel.Marker.Text, font.Key)], sentinel.Marker.Size,
                            Math.Max(16m, sentinel.Marker.Size * 2m), 0, 0, PdfParagraphBaseDirection.LeftToRight, true, true);
                        var marker = Wrap(style, sentinel.Marker.Path, entry.Prefix, bodyWidth, previous, generated: "ListMarker");
                        pass.Shapes.Add(marker);
                        var advance = marker.Shape.Lines[0].Advance * style.Size / 1000m;
                        // Right is the absolute inherited indentation plus the declared marker lane.
                        var lane = sentinel.Marker.Lane;
                        if (marker.Shape.Lines.Count != 1 || advance + sentinel.Marker.Gap > lane)
                            throw Error("MarkerTooWide", sentinel.Marker.Path, lane, null, advance + sentinel.Marker.Gap);
                        pendingMarkers.Add(new(sentinel.Marker, marker));
                    }
                    else
                    {
                        var item = items.Pop(); if (!item.Consumed) throw Error("EmptyListItem", sentinel.Marker.Path);
                    }
                    continue;
                }
                if (n.Kind == Kind.Anchor)
                { if (n.Key.Length != 0) pendingAnchors.Add(Qualify(entry.Prefix, n.Key)); continue; }
                if (n.Kind == Kind.Break)
                {
                    if (n.Count == -1) continue; // Actual consuming region changes close pages; empty regions do nothing.
                    b.Storage(128); pass.Units.Add(new() { Entry = entry }); continue;
                }
                if (n.Kind == Kind.Toc)
                {
                    for (var heading = 0; heading < expanded.Count; heading++)
                    {
                        b.Work(); var h = expanded[heading]; if (h.Node.Kind != Kind.Heading || h.Node.Level > n.Level) continue;
                        var titleWidth = bodyWidth - (h.Node.Level - 1) * n.Indent - n.Gap - n.LabelWidth;
                        if (titleWidth <= 0) throw Error("InvalidContentArea", entry.Path, titleWidth);
                        var titleStyle = new Text([new(0, h.Node.Title, n.FontKey)], n.MarkerSize, n.Height, 0, 0, PdfParagraphBaseDirection.LeftToRight, true, true);
                        var title = Wrap(titleStyle, h.Path, entry.Prefix, titleWidth, previous, generated: "TocTitle"); pass.Shapes.Add(title);
                        var labelText = PageLabel(previous?.AnchorPage(Qualify(h.Prefix, h.Node.Key)) ?? 0);
                        var labelStyle = titleStyle with { Inlines = [new(0, labelText, n.FontKey)] };
                        Wrapped label;
                        try { label = Wrap(labelStyle, h.Path, entry.Prefix, n.LabelWidth, previous, generated: "TocLabel"); }
                        catch (PdfFlowLayoutException failure) when (failure.Reason == "TextTooWide")
                        { throw Error("NumberTooWide", h.Path, n.LabelWidth); }
                        pass.Shapes.Add(label);
                        if (label.Shape.Lines.Count != 1) throw Error("NumberTooWide", entry.Path, n.LabelWidth);
                        b.Storage(128); var tocEntry = entry with { Indent = (h.Node.Level - 1) * n.Indent };
                        AddLines(title, tocEntry, "TocTitle", label, bodyWidth - label.Shape.Lines[0].Advance * n.MarkerSize / 1000m);
                    }
                    continue;
                }
                if (n.Kind is Kind.Paragraph or Kind.Heading)
                {
                    var available = RegionWidth(entry.Region, bodyWidth) - entry.Indent;
                    var wrapped = Wrap(n.Text!, entry.Path, entry.Prefix, available, previous); pass.Shapes.Add(wrapped);
                    if (n.Kind == Kind.Heading) pendingAnchors.Add(Qualify(entry.Prefix, n.Key));
                    var first = pass.Units.Count;
                    AddLines(wrapped, entry, n.Kind == Kind.Heading ? "Heading" : "Paragraph");
                    if (n.Kind == Kind.Heading) pass.Units[first].KeepThrough = pass.Units.Count;
                }
                else if (n.Kind == Kind.Image)
                {
                    var info = destination.GetImageInfo(n.Image!, token); b.Work();
                    var width = n.Width; var height = n.Height;
                    var available = RegionWidth(entry.Region, bodyWidth) - entry.Indent;
                    if (n.Width > available) throw Error("ImageTooWide", entry.Path, available, null, n.Width, n.Height);
                    if (n.PreserveAspect)
                    {
                        var scale = Math.Min(width / info.PixelWidth, height / info.PixelHeight);
                        width = decimal.Floor(scale * info.PixelWidth * 1_000_000m) / 1_000_000m;
                        height = decimal.Floor(scale * info.PixelHeight * 1_000_000m) / 1_000_000m;
                        if (width == 0 || height == 0) throw new ArgumentOutOfRangeException(nameof(n.Width));
                    }
                    var unit = NewUnit(entry); unit.Height = n.Height; unit.ImageHeight = height; unit.ImageWidth = width;
                    unit.ImageOffsetX = decimal.Round((n.Width - width) / 2, 6);
                    unit.ImageOffsetY = decimal.Round((n.Height - height) / 2, 6);
                    MarkerMetrics(unit, 0, 0);
                    unit.Before = itemSpace; itemSpace = 0; pass.Units.Add(unit);
                }
            }
            trailingAnchors = pendingAnchors.Freeze();
            for (var i = 0; i < pass.Units.Count; i++)
            {
                b.Work(); var unit = pass.Units[i]; if (unit.KeepThrough < 0) continue;
                var next = unit.KeepThrough;
                while (next < pass.Units.Count && (!pass.Units[next].Consumes
                    || pass.Units[next].Text is { } empty && empty.Text.Value.Length == 0)) { b.Work(); next++; }
                unit.KeepThrough = next < pass.Units.Count && pass.Units[next].Entry.Region == unit.Entry.Region ? next : unit.KeepThrough - 1;
            }

            Unit NewUnit(Entry entry, bool meaningful = true)
            {
                b.Storage(192); var unit = new Unit { Entry = entry, Anchors = pendingAnchors.Freeze(),
                    Markers = meaningful ? pendingMarkers.Freeze() : [] };
                if (meaningful) for (var i = 0; i < items.Count; i++) { b.Work(); items[i].Consumed = true; }
                return unit;
            }
            void AddLines(Wrapped wrapped, Entry entry, string kind, Wrapped? label = null, decimal labelX = 0)
            {
                for (var line = 0; line < wrapped.Shape.Lines.Count; line++)
                {
                    b.Work(); b.Cap((long)pass.Units.Count + 1, o.MaxLines, "MaxLines");
                    var unit = NewUnit(entry, wrapped.Text.Value.Length != 0); unit.Text = wrapped; unit.Line = line; unit.Height = wrapped.Style.Height;
                    var actual = wrapped.Shape.Lines[line];
                    MarkerMetrics(unit, actual.Ascent * wrapped.Style.Size / 1000m, actual.Descent * wrapped.Style.Size / 1000m);
                    unit.PaintKind = kind; unit.Before = line == 0 ? wrapped.Style.Before + itemSpace : 0;
                    unit.After = line + 1 == wrapped.Shape.Lines.Count ? wrapped.Style.After : 0;
                    if (line == 0)
                    {
                        itemSpace = 0; unit.Label = label; unit.LabelX = labelX;
                        if (label is not null)
                        {
                            var labelLine = label.Shape.Lines[0];
                            var ascent = Math.Max(unit.Ascent, labelLine.Ascent * label.Style.Size / 1000m);
                            var descent = Math.Min(actual.Descent * wrapped.Style.Size / 1000m,
                                labelLine.Descent * label.Style.Size / 1000m);
                            unit.Ascent = ascent; unit.Height = Math.Max(unit.Height, ascent - descent);
                        }
                    }
                    var foundNotes = new FlowBuffer<int>(b);
                    foreach (var map in wrapped.Text.Map)
                    { b.Work(); if (map.Note >= 0 && map.Start >= actual.Utf16Start && map.Start < actual.Utf16Start + actual.Utf16Length) foundNotes.Add(map.Note); }
                    unit.Notes = foundNotes.Freeze(); pass.Units.Add(unit);
                }
            }
            void MarkerMetrics(Unit unit, decimal ascent, decimal descent)
            {
                foreach (var marker in unit.Markers)
                {
                    b.Work(); var line = marker.Text.Shape.Lines[0];
                    ascent = Math.Max(ascent, line.Ascent * marker.Text.Style.Size / 1000m);
                    descent = Math.Min(descent, line.Descent * marker.Text.Style.Size / 1000m);
                }
                unit.Ascent = ascent; unit.Height = Math.Max(unit.Height, ascent - descent);
            }
        }
        private string[] trailingAnchors = [];
        private void Diagnostic(Pass pass, string code, PdfFlowSource source, int? page = null,
            int? column = null, decimal? width = null, decimal? height = null)
        {
            b.Work(); if (diagnosticOmitted) return;
            if (pass.Diagnostics.Count == o.MaxDiagnostics - 1)
            {
                pass.Diagnostics.Add(new("MoreDiagnosticsOmitted", PdfFlowDiagnosticSeverity.Warning,
                    new("blocks", null, null, null, null), null, null, null, null, null, null)); diagnosticOmitted = true; return;
            }
            pass.Diagnostics.Add(new(code, PdfFlowDiagnosticSeverity.Information, source, page, column, width, height, null, null));
        }
    }
}
