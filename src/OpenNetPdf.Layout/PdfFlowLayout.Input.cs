namespace OpenNetPdf.Layout;

public static partial class PdfFlowLayout
{
    private sealed partial class Planner : IDisposable
    {
        private readonly PdfDocumentBuilder destination;
        private readonly PdfFlowLayoutOptions o;
        private readonly FlowBudget b;
        private readonly CancellationToken token;
        private Font[] fonts = [];
        private Definition[] components = [];
        private Note[] notes = [];
        private Node[] root = [];
        private long inputUnits;
        private int sourceBlocks, sourceInlines;
        private PdfShapedParagraph? guard;
        private Pass? activePass;
        private readonly FlowBuffer<PdfImage> imageHandles;

        internal Planner(PdfDocumentBuilder destination, PdfFlowLayoutOptions options, FlowBudget budget, CancellationToken token)
        { this.destination = destination; o = options; b = budget; this.token = token; imageHandles = new(b); markerSentinels = new(b); ownedShapes = new(b); }
        public void Dispose()
        {
            activePass?.Dispose(); guard?.Dispose();
            for (var i = 0; i < ownedShapes.Count; i++) ownedShapes[i].Paragraph?.Dispose();
        }
        private enum Kind { Paragraph, Heading, Anchor, Break, Image, List, Columns, Component, Toc }
        private sealed class Node
        {
            internal Kind Kind;
            internal Text? Text;
            internal string Key = "", Title = "", Instance = "";
            internal int Level, Count, Start;
            internal decimal Width, Height, Indent, Gap, Space, MarkerSize, LabelWidth;
            internal bool PreserveAspect;
            internal bool Synthetic;
            internal PdfImage? Image;
            internal PdfFlowListMarker Marker;
            internal string Bullet = "", FontKey = "";
            internal Node[] Children = [];
            internal Node[][] Items = [];
        }
        private sealed record Font(string Key, PdfFont Handle, PdfParagraphTextProfile Profile, PdfFont[] Fallback);
        private sealed record Inline(int Kind, string Value, string FontKey);
        private sealed record Text(Inline[] Inlines, decimal Size, decimal Height, decimal Before, decimal After,
            PdfParagraphBaseDirection Direction, bool Ligatures, bool Kerning);
        private sealed record Definition(string Key, Node[] Nodes);
        private sealed record Note(string Key, Text Text, string Path);
        private readonly record struct CopyTask(IReadOnlyList<PdfFlowBlock> Source, Node[] Target,
            string Path, int ListDepth, bool InColumns);

        private string Input(string value)
        {
            ArgumentNullException.ThrowIfNull(value);
            inputUnits = checked(inputUnits + value.Length); b.Cap(inputUnits, o.MaxInputCodeUnits, "MaxInputCodeUnits");
            return b.Copy(value);
        }
        private string Key(string value)
        {
            var copy = Input(value);
            if (copy.Length is < 1 or > 64 || copy == "..") throw new ArgumentException("Invalid flow key.");
            foreach (var c in copy)
            { b.Work(); if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-' or '.')) throw new ArgumentException("Invalid flow key."); }
            return copy;
        }
        private string Reference(string value)
        {
            var copy = Input(value);
            if (copy.Length is < 1 or > 512) throw new ArgumentException("Invalid anchor reference.");
            var segment = 0;
            for (var i = 0; i < copy.Length; i++)
            {
                b.Work(); var c = copy[i];
                if (c == '/')
                { if (i != 0 && segment == 0 || segment > 64 || segment == 2 && copy[i - 1] == '.' && copy[i - 2] == '.') throw new ArgumentException("Invalid anchor reference."); segment = 0; }
                else
                { if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-' or '.')) throw new ArgumentException("Invalid anchor reference."); segment++; }
            }
            if (segment is < 1 or > 64 || segment == 2 && copy[^1] == '.' && copy[^2] == '.') throw new ArgumentException("Invalid anchor reference."); return copy;
        }
        private string Path(string prefix, string suffix)
        { b.Work(prefix.Length + suffix.Length); b.Storage(32L + 2L * (prefix.Length + suffix.Length)); return string.Concat(prefix, suffix); }
        private static PdfFlowSource Source(string path, string? generated = null) => new(path, null, null, null, generated);
        private PdfFlowLayoutException Error(string reason, string path, decimal? width = null, decimal? height = null,
            decimal? requiredWidth = null, decimal? requiredHeight = null) => new(reason, Source(path), width, height, requiredWidth, requiredHeight);
        private void SnapshotDocument(PdfFlowDocument doc)
        {
            ArgumentNullException.ThrowIfNull(doc.Fonts); ArgumentNullException.ThrowIfNull(doc.Components);
            ArgumentNullException.ThrowIfNull(doc.Footnotes); ArgumentNullException.ThrowIfNull(doc.Blocks);
            var fontCount = doc.Fonts.Count; fonts = b.Array<Font>(fontCount);
            var handles = new FlowBuffer<PdfFont>(b);
            for (var i = 0; i < fonts.Length; i++)
            {
                b.Work(); var f = doc.Fonts[i] ?? throw new ArgumentException("Null font binding.");
                ArgumentNullException.ThrowIfNull(f.Font); ArgumentNullException.ThrowIfNull(f.FallbackFonts);
                var fallbackCount = f.FallbackFonts.Count;
                if (!Enum.IsDefined(f.Profile) || fallbackCount is < 0 or > 7) throw new ArgumentException("Invalid font binding.");
                var key = Key(f.Key);
                for (var j = 0; j < i; j++) if (b.Equal(key, fonts[j].Key)) throw Error("DuplicateKey", "fonts");
                var fallback = b.Array<PdfFont>(fallbackCount);
                AddHandle(f.Font);
                for (var c = 0; c < fallback.Length; c++)
                {
                    b.Work(); var handle = f.FallbackFonts[c] ?? throw new ArgumentException("Null fallback.");
                    if (ReferenceEquals(handle, f.Font)) throw new ArgumentException("Duplicate fallback.");
                    for (var j = 0; j < c; j++) { b.Work(); if (ReferenceEquals(handle, fallback[j])) throw new ArgumentException("Duplicate fallback."); }
                    fallback[c] = handle; AddHandle(handle);
                }
                b.Storage(96); fonts[i] = new(key, f.Font, f.Profile, fallback);
                // The control-only context admits every declared primary and fallback through Core.
                var admission = Shape("\u202a\u202c", [new() { Utf16Start = 0, Utf16Length = 2,
                    Font = f.Font, Profile = f.Profile, FallbackFonts = fallback }], null,
                    new([], 12, 16, 0, 0, PdfParagraphBaseDirection.LeftToRight, true, true));
                ReleaseShape(admission);
            }
            var componentCount = doc.Components.Count;
            b.Cap(componentCount, o.MaxComponents, "MaxComponents"); components = b.Array<Definition>(componentCount);
            for (var i = 0; i < components.Length; i++)
            {
                b.Work(); var value = doc.Components[i] ?? throw new ArgumentException("Null component."); var key = Key(value.Key);
                for (var j = 0; j < i; j++) if (b.Equal(key, components[j].Key)) throw Error("DuplicateKey", "components");
                b.Storage(64); components[i] = new(key, CopyNodes(value.Blocks, "components/" + Number(i) + "/blocks"));
            }
            var noteCount = doc.Footnotes.Count;
            b.Cap(noteCount, o.MaxFootnotes, "MaxFootnotes"); notes = b.Array<Note>(noteCount);
            for (var i = 0; i < notes.Length; i++)
            {
                b.Work(); var value = doc.Footnotes[i] ?? throw new ArgumentException("Null footnote."); var key = Key(value.Key);
                for (var j = 0; j < i; j++) if (b.Equal(key, notes[j].Key)) throw Error("DuplicateKey", "footnotes");
                b.Storage(64); var content = CopyText(value.Content, false); var path = Path("footnotes/", Number(i));
                var nonempty = false;
                foreach (var inline in content.Inlines) { b.Work(); if (inline.Kind == 1 || inline.Value.Length != 0) nonempty = true; }
                if (!nonempty) throw Error("EmptyFootnote", path);
                notes[i] = new(key, content, path);
            }
            root = CopyNodes(doc.Blocks, "blocks");
            guard = Shape("", [], [], new([], 12, 16, 0, 0, PdfParagraphBaseDirection.LeftToRight, true, true));

            void AddHandle(PdfFont font)
            {
                for (var j = 0; j < handles.Count; j++) { b.Work(); if (ReferenceEquals(font, handles[j])) return; }
                b.Cap((long)handles.Count + 1, o.MaxFonts, "MaxFonts"); handles.Add(font);
            }
        }
        private Text CopyText(PdfFlowText value, bool allowNotes = true)
        {
            ArgumentNullException.ThrowIfNull(value); ArgumentNullException.ThrowIfNull(value.Inlines);
            Scalar(value.FontSize, nameof(value.FontSize), true); Scalar(value.LineHeight, nameof(value.LineHeight), true);
            Scalar(value.SpaceBefore, nameof(value.SpaceBefore)); Scalar(value.SpaceAfter, nameof(value.SpaceAfter));
            if (!Enum.IsDefined(value.BaseDirection)) throw new ArgumentOutOfRangeException(nameof(value.BaseDirection));
            var count = value.Inlines.Count;
            if (count < 0) throw new ArgumentException("Invalid inline count.");
            b.Cap((long)sourceInlines + count, o.MaxInlines, "MaxInlines"); sourceInlines += count;
            var inlines = b.Array<Inline>(count);
            for (var i = 0; i < inlines.Length; i++)
            {
                b.Work(); b.Storage(64);
                inlines[i] = value.Inlines[i] switch
                {
                    PdfFlowLiteral l => new(0, Input(l.Text), Key(l.FontKey)),
                    PdfFlowPageReference r => new(1, Reference(r.AnchorKey), Key(r.FontKey)),
                    PdfFlowFootnoteReference n when allowNotes => new(2, Key(n.FootnoteKey), Key(n.FontKey)),
                    null => throw new ArgumentException("Null inline."),
                    _ => throw PdfException.UnsupportedFeature("PlanFlow", "PDF-017")
                };
                _ = FontIndex(inlines[i].FontKey);
            }
            b.Storage(128); return new(inlines, value.FontSize, value.LineHeight, value.SpaceBefore,
                value.SpaceAfter, value.BaseDirection, value.StandardLigatures, value.Kerning);
        }
        private Node[] CopyNodes(IReadOnlyList<PdfFlowBlock> source, string path)
        {
            ArgumentNullException.ThrowIfNull(source); var result = Allocate(source.Count);
            var pending = new FlowBuffer<CopyTask>(b); pending.Add(new(source, result, path, 0, false));
            // Queue traversal is bounded by admitted source occurrences; no recursive caller walk.
            for (var q = 0; q < pending.Count; q++)
            {
                b.Work(); var task = pending[q];
                for (var i = 0; i < task.Target.Length; i++)
                {
                    b.Work(); b.Storage(256); var n = new Node(); task.Target[i] = n;
                    var at = Path(task.Path, "/" + Number(i));
                    switch (task.Source[i])
                    {
                        case PdfFlowParagraph p: n.Kind = Kind.Paragraph; n.Text = CopyText(p.Content); break;
                        case PdfFlowHeading h:
                            if (h.Level is < 1 or > 6) throw new ArgumentOutOfRangeException(nameof(h.Level));
                            n.Kind = Kind.Heading; n.Key = Key(h.AnchorKey); n.Title = Input(h.Title); n.Level = h.Level; n.Text = CopyText(h.Content); break;
                        case PdfFlowAnchor a: n.Kind = Kind.Anchor; n.Key = Key(a.Key); break;
                        case PdfFlowPageBreak: n.Kind = Kind.Break; break;
                        case PdfFlowImage image:
                            ArgumentNullException.ThrowIfNull(image.Image); Scalar(image.Width, nameof(image.Width), true); Scalar(image.Height, nameof(image.Height), true);
                            b.Work(); b.Storage(64); destination.GetImageInfo(image.Image, token);
                            var seen = false;
                            for (var j = 0; j < imageHandles.Count; j++) { b.Work(); if (ReferenceEquals(imageHandles[j], image.Image)) { seen = true; break; } }
                            if (!seen) { b.Cap((long)imageHandles.Count + 1, o.MaxImages, "MaxImages"); imageHandles.Add(image.Image); }
                            n.Kind = Kind.Image; n.Image = image.Image; n.Width = image.Width; n.Height = image.Height; n.PreserveAspect = image.PreserveAspectRatio; break;
                        case PdfFlowList list:
                            ArgumentNullException.ThrowIfNull(list.Items);
                            if (!Enum.IsDefined(list.Marker) || list.Marker != PdfFlowListMarker.Bullet && list.Start <= 0) throw new ArgumentException("Invalid list marker.");
                            b.Cap((long)task.ListDepth + 1, o.MaxListDepth, "MaxListDepth");
                            Scalar(list.Indent, nameof(list.Indent), true); Scalar(list.MarkerGap, nameof(list.MarkerGap));
                            Scalar(list.MarkerFontSize, nameof(list.MarkerFontSize), true); Scalar(list.SpaceBetweenItems, nameof(list.SpaceBetweenItems));
                            n.Kind = Kind.List; n.FontKey = Key(list.MarkerFontKey); _ = FontIndex(n.FontKey);
                            n.Bullet = Input(list.Bullet); if (n.Bullet.Length is < 1 or > 16) throw new ArgumentException("Invalid bullet.");
                            n.Marker = list.Marker; n.Start = list.Start; n.Indent = list.Indent; n.Gap = list.MarkerGap;
                            n.MarkerSize = list.MarkerFontSize; n.Space = list.SpaceBetweenItems;
                            var itemCount = list.Items.Count;
                            b.Cap(itemCount, o.MaxBlocks, "MaxBlocks"); n.Items = b.Array<Node[]>(itemCount);
                            for (var j = 0; j < n.Items.Length; j++)
                            {
                                b.Work(); var item = list.Items[j] ?? throw new ArgumentException("Null list item."); ArgumentNullException.ThrowIfNull(item.Blocks);
                                n.Items[j] = Allocate(item.Blocks.Count);
                                pending.Add(new(item.Blocks, n.Items[j], Path(at, "/items/" + Number(j) + "/blocks"), task.ListDepth + 1, task.InColumns));
                            }
                            break;
                        case PdfFlowColumns columns:
                            ArgumentNullException.ThrowIfNull(columns.Blocks);
                            if (task.InColumns || task.ListDepth != 0) throw PdfException.UnsupportedFeature("PlanFlow", "PDF-017");
                            if (columns.Count < 2) throw new ArgumentOutOfRangeException(nameof(columns.Count));
                            b.Cap(columns.Count, o.MaxColumns, "MaxColumns"); Scalar(columns.Gap, nameof(columns.Gap));
                            n.Kind = Kind.Columns; n.Count = columns.Count; n.Gap = columns.Gap; n.Children = Allocate(columns.Blocks.Count);
                            pending.Add(new(columns.Blocks, n.Children, Path(at, "/blocks"), task.ListDepth, true)); break;
                        case PdfFlowComponentUse use: n.Kind = Kind.Component; n.Key = Key(use.ComponentKey); n.Instance = Key(use.InstanceKey); break;
                        case PdfFlowTableOfContents toc:
                            if (task.InColumns || task.ListDepth != 0) throw PdfException.UnsupportedFeature("PlanFlow", "PDF-017");
                            if (toc.MaximumLevel is < 1 or > 6) throw new ArgumentOutOfRangeException(nameof(toc.MaximumLevel));
                            Scalar(toc.FontSize, nameof(toc.FontSize), true); Scalar(toc.LineHeight, nameof(toc.LineHeight), true);
                            Scalar(toc.LevelIndent, nameof(toc.LevelIndent)); Scalar(toc.LabelWidth, nameof(toc.LabelWidth), true); Scalar(toc.LabelGap, nameof(toc.LabelGap));
                            n.Kind = Kind.Toc; n.FontKey = Key(toc.FontKey); _ = FontIndex(n.FontKey); n.MarkerSize = toc.FontSize;
                            n.Height = toc.LineHeight; n.Level = toc.MaximumLevel; n.Indent = toc.LevelIndent; n.LabelWidth = toc.LabelWidth; n.Gap = toc.LabelGap; break;
                        case null: throw new ArgumentException("Null block.");
                        default: throw PdfException.UnsupportedFeature("PlanFlow", "PDF-017");
                    }
                }
            }
            pending.Clear(); return result;
            Node[] Allocate(int count)
            { b.Cap((long)sourceBlocks + count, o.MaxBlocks, "MaxBlocks"); sourceBlocks += count; return b.Array<Node>(count); }
        }
        private int FontIndex(string key)
        {
            for (var i = 0; i < fonts.Length; i++) { b.Work(); if (b.Equal(fonts[i].Key, key)) return i; }
            throw Error("UnresolvedReference", "fonts");
        }
    }
}
