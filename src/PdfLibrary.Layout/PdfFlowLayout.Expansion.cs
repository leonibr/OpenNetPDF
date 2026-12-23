namespace PdfLibrary.Layout;

public static partial class PdfFlowLayout
{
    private sealed partial class Planner
    {
        private sealed record Entry(Node Node, string Path, string Prefix, decimal Indent,
            int Region, decimal Gap = 0, Marker? Marker = null);
        private sealed record Marker(string Text, Font Font, decimal Size, decimal Right, decimal Lane,
            decimal Gap, string Path, int Item);
        private sealed record Region(int Columns, decimal Gap);
        private readonly record struct ExpandFrame(Node[] Nodes, string Path, string Prefix,
            decimal Indent, int Region, int ListDepth, int[] Active, int Index = 0);
        private FlowBuffer<Entry> expanded = null!;
        private FlowBuffer<Region> regions = null!;
        private FlowBuffer<(string Key, string Path)> anchorKeys = null!;
        private int references, expansions, expandedInlines, expandedBlockCount;
        private int[] noteNumbers = [];
        private bool hasReferences;

        private void Expand()
        {
            expanded = new(b); regions = new(b); regions.Add(new(1, 0)); anchorKeys = new(b);
            noteNumbers = b.Array<int>(notes.Length);
            // Validate every component graph, including unreachable definitions.
            for (var c = 0; c < components.Length; c++) ValidateDefinition(c);
            var stack = new FlowBuffer<ExpandFrame>(b);
            stack.Add(new(root, "blocks", "", 0, 0, 0, []));
            // Frames are an explicit work stack. Each pending occurrence receives a stable source path.
            while (stack.Count != 0)
            {
                var frame = stack.Pop(); b.Work();
                if (frame.Index >= frame.Nodes.Length) continue;
                stack.Add(frame with { Index = frame.Index + 1 });
                var n = frame.Nodes[frame.Index]; var sourceIndex = frame.Index;
                for (var s = 0; s < markerSentinels.Count; s++)
                { b.Work(); if (frame.Nodes.Length != 0 && markerSentinels[s].Start && ReferenceEquals(frame.Nodes[0], markerSentinels[s].Node)) { sourceIndex--; break; } }
                var path = sourceIndex < 0 ? frame.Path : Path(frame.Path, "/" + Number(sourceIndex));
                if (!n.Synthetic) b.Cap((long)++expandedBlockCount, o.MaxBlocks, "MaxBlocks");
                switch (n.Kind)
                {
                    case Kind.Component:
                    {
                        var component = ComponentIndex(n.Key, path);
                        b.Cap((long)++expansions, o.MaxComponentExpansions, "MaxComponentExpansions");
                        b.Cap((long)frame.Active.Length + 1, o.MaxComponentDepth, "MaxComponentDepth");
                        foreach (var active in frame.Active) { b.Work(); if (active == component) throw Error("ComponentCycle", path); }
                        for (var i = 0; i < frame.Index; i++)
                        { b.Work(); if (frame.Nodes[i].Kind == Kind.Component && b.Equal(frame.Nodes[i].Instance, n.Instance)) throw Error("DuplicateKey", path); }
                        var activePath = b.Array<int>(frame.Active.Length + 1);
                        for (var i = 0; i < frame.Active.Length; i++) { b.Work(); activePath[i] = frame.Active[i]; }
                        activePath[^1] = component;
                        var prefix = Qualify(frame.Prefix, n.Instance);
                        stack.Add(new(components[component].Nodes, Path(path, "/component/blocks"), prefix,
                            frame.Indent, frame.Region, frame.ListDepth, activePath));
                        break;
                    }
                    case Kind.List:
                    {
                        b.Cap((long)frame.ListDepth + 1, o.MaxListDepth, "MaxListDepth");
                        // Reverse push preserves caller item order with a LIFO stack.
                        for (var item = n.Items.Length - 1; item >= 0; item--)
                        {
                            b.Work(); var itemPath = Path(path, "/items/" + Number(item));
                            var value = MarkerText(n, item, path); var font = fonts[FontIndex(n.FontKey)];
                            b.Storage(1024); var marker = new Marker(value, font, n.MarkerSize,
                                frame.Indent + n.Indent, n.Indent, n.Gap, itemPath, item);
                            // Synthetic marker and end sentinels retain list semantics after expansion.
                            var end = new Node { Kind = Kind.Anchor, Key = "", Synthetic = true };
                            b.Storage(512); var nodes = b.Array<Node>(n.Items[item].Length + 2);
                            nodes[0] = new Node { Kind = Kind.Anchor, Key = "", MarkerSize = -1, Text = null, Synthetic = true };
                            for (var k = 0; k < n.Items[item].Length; k++) { b.Work(); nodes[k + 1] = n.Items[item][k]; }
                            nodes[^1] = end;
                            // Side tables use identity, never caller keys or reflection.
                            markerSentinels.Add(new(nodes[0], marker, item == 0 ? 0 : n.Space, true));
                            markerSentinels.Add(new(end, marker, 0, false));
                            stack.Add(new(nodes, Path(itemPath, "/blocks"), frame.Prefix,
                                frame.Indent + n.Indent, frame.Region, frame.ListDepth + 1, frame.Active, 0));
                        }
                        break;
                    }
                    case Kind.Columns:
                        if (frame.Region != 0 || frame.ListDepth != 0) throw PdfException.UnsupportedFeature("PlanFlow", "PDF-017");
                        var r = regions.Count; b.Storage(768); regions.Add(new(n.Count, n.Gap));
                        // Explicit transition sentinels close a nonempty region, including its final page.
                        expanded.Add(new(new() { Kind = Kind.Break, Count = -1, Synthetic = true }, path, frame.Prefix, 0, r));
                        stack.Add(new([new() { Kind = Kind.Break, Count = -1, Synthetic = true }], path, frame.Prefix, 0, 0, 0, frame.Active));
                        stack.Add(new(n.Children, Path(path, "/blocks"), frame.Prefix, 0, r, 0, frame.Active)); break;
                    default:
                        if (n.Kind == Kind.Toc && (frame.Region != 0 || frame.ListDepth != 0)) throw PdfException.UnsupportedFeature("PlanFlow", "PDF-017");
                        b.Storage(128); expanded.Add(new(n, path, frame.Prefix, frame.Indent, frame.Region));
                        if ((n.Kind is Kind.Anchor or Kind.Heading) && n.Key.Length != 0)
                        {
                            var key = Qualify(frame.Prefix, n.Key);
                            for (var i = 0; i < anchorKeys.Count; i++) if (b.Equal(key, anchorKeys[i].Key)) throw Error("DuplicateKey", path);
                            b.Cap((long)anchorKeys.Count + 1, o.MaxAnchors, "MaxAnchors"); anchorKeys.Add((key, path));
                        }
                        if (n.Text is not null) RegisterReferences(n.Text, path, frame.Prefix);
                        if (n.Kind == Kind.Toc) hasReferences = true;
                        break;
                }
            }
            // All reference targets exist before creating any candidate page.
            for (var i = 0; i < expanded.Count; i++)
            { b.Work(); if (expanded[i].Node.Text is { } t) ValidateReferences(t, expanded[i].Path, expanded[i].Prefix); }
            for (var i = 0; i < notes.Length; i++) ValidateReferences(notes[i].Text, notes[i].Path, "");
            for (var i = 0; i < notes.Length; i++)
            foreach (var inline in notes[i].Text.Inlines)
            { b.Work(); if (inline.Kind == 1) { if (noteNumbers[i] != 0) hasReferences = true; b.Cap((long)++references, o.MaxReferences, "MaxReferences"); } }
            for (var i = 0; i < components.Length; i++) ValidateDefinitionReferences(i);
            stack.Clear();
        }
        private readonly FlowBuffer<MarkerSentinel> markerSentinels;
        private sealed record MarkerSentinel(Node Node, Marker Marker, decimal Space, bool Start);
        private void RegisterReferences(Text text, string path, string prefix)
        {
            b.Cap((long)expandedInlines + text.Inlines.Length, o.MaxInlines, "MaxInlines"); expandedInlines += text.Inlines.Length;
            foreach (var inline in text.Inlines)
            {
                b.Work(); if (inline.Kind == 0) continue;
                b.Cap((long)++references, o.MaxReferences, "MaxReferences");
                if (inline.Kind == 1) hasReferences = true;
                else
                {
                    var note = NoteIndex(inline.Value, path);
                    if (noteNumbers[note] == 0)
                    {
                        var maximum = 0;
                        foreach (var number in noteNumbers) { b.Work(); maximum = Math.Max(maximum, number); }
                        noteNumbers[note] = checked(maximum + 1);
                    }
                }
            }
        }
        private void ValidateReferences(Text text, string path, string prefix)
        {
            foreach (var inline in text.Inlines)
            {
                b.Work(); if (inline.Kind == 2) { _ = NoteIndex(inline.Value, path); continue; }
                if (inline.Kind != 1) continue;
                var key = Resolve(prefix, inline.Value); var found = false;
                for (var i = 0; i < anchorKeys.Count; i++) { b.Work(); if (b.Equal(key, anchorKeys[i].Key)) { found = true; break; } }
                if (!found) throw Error("UnresolvedReference", path);
            }
        }
        private int ComponentIndex(string key, string path)
        { for (var i = 0; i < components.Length; i++) if (b.Equal(key, components[i].Key)) return i; throw Error("UnresolvedReference", path); }
        private int NoteIndex(string key, string path)
        { for (var i = 0; i < notes.Length; i++) if (b.Equal(key, notes[i].Key)) return i; throw Error("UnresolvedReference", path); }
        private string Qualify(string prefix, string key)
        {
            if (prefix.Length == 0) return key;
            var value = Path(prefix, "/" + key);
            if (value.Length > 512) throw new ArgumentException("Qualified anchor too long."); return value;
        }
        private string Resolve(string prefix, string key) => key[0] == '/' ? b.Slice(key, 1, key.Length - 1) : Qualify(prefix, key);
        private string MarkerText(Node node, int item, string path)
        {
            if (node.Marker == PdfFlowListMarker.Bullet) return node.Bullet;
            if (item > int.MaxValue - node.Start) throw Error("MarkerOutOfRange", path);
            var value = node.Start + item;
            b.Work(32); b.Storage(512);
            if (node.Marker == PdfFlowListMarker.Decimal) return Number(value) + ".";
            if (node.Marker == PdfFlowListMarker.LowerLatin)
            {
                Span<char> letters = stackalloc char[8]; var at = letters.Length;
                do { value--; letters[--at] = (char)('a' + value % 26); value /= 26; } while (value != 0);
                return new string(letters[at..]) + ".";
            }
            if (value is < 1 or > 3999) throw Error("MarkerOutOfRange", path);
            ReadOnlySpan<int> numbers = [1000, 900, 500, 400, 100, 90, 50, 40, 10, 9, 5, 4, 1];
            string[] lettersRoman = ["M", "CM", "D", "CD", "C", "XC", "L", "XL", "X", "IX", "V", "IV", "I"];
            Span<char> result = stackalloc char[32]; var length = 0;
            for (var i = 0; i < numbers.Length; i++) while (value >= numbers[i])
            { b.Work(); foreach (var c in lettersRoman[i]) result[length++] = c; value -= numbers[i]; }
            result[length++] = '.'; return new string(result[..length]);
        }
        private void ValidateDefinition(int definition)
        {
            var pending = new FlowBuffer<(Node[] Nodes, int Index, int[] Active)>(b);
            pending.Add((components[definition].Nodes, 0, [definition]));
            while (pending.Count != 0)
            {
                b.Work(); var frame = pending.Pop(); if (frame.Index == frame.Nodes.Length) continue;
                pending.Add((frame.Nodes, frame.Index + 1, frame.Active)); var n = frame.Nodes[frame.Index];
                if (n.Kind == Kind.Component)
                {
                    var target = ComponentIndex(n.Key, "components");
                    foreach (var c in frame.Active) { b.Work(); if (c == target) throw Error("ComponentCycle", "components"); }
                    b.Cap((long)frame.Active.Length + 1, o.MaxComponentDepth, "MaxComponentDepth");
                    var active = b.Array<int>(frame.Active.Length + 1);
                    for (var i = 0; i < frame.Active.Length; i++) { b.Work(); active[i] = frame.Active[i]; }
                    active[^1] = target; pending.Add((components[target].Nodes, 0, active));
                }
                if (n.Children.Length != 0) pending.Add((n.Children, 0, frame.Active));
                foreach (var item in n.Items) { b.Work(); pending.Add((item, 0, frame.Active)); }
            }
            pending.Clear();
        }
        private void ValidateDefinitionReferences(int definition)
        {
            var pending = new FlowBuffer<(Node[] Nodes, int Index, string Prefix)>(b);
            var keys = new FlowBuffer<string>(b);
            var refs = new FlowBuffer<(string Target, bool Absolute)>(b);
            pending.Add((components[definition].Nodes, 0, "")); var traversed = 0;
            while (pending.Count != 0)
            {
                b.Work(); var frame = pending.Pop(); if (frame.Index == frame.Nodes.Length) continue;
                pending.Add((frame.Nodes, frame.Index + 1, frame.Prefix));
                var n = frame.Nodes[frame.Index];
                if (n.Kind is Kind.Heading or Kind.Anchor)
                {
                    var key = Qualify(frame.Prefix, n.Key);
                    for (var k = 0; k < keys.Count; k++) if (b.Equal(keys[k], key)) throw Error("DuplicateKey", "components");
                    b.Cap((long)keys.Count + 1, o.MaxAnchors, "MaxAnchors"); keys.Add(key);
                }
                if (n.Text is { } text)
                foreach (var inline in text.Inlines)
                {
                    b.Work();
                    if (inline.Kind == 2) _ = NoteIndex(inline.Value, "components");
                    if (inline.Kind == 1)
                    {
                        b.Cap((long)refs.Count + 1, o.MaxReferences, "MaxReferences");
                        refs.Add((Resolve(frame.Prefix, inline.Value), inline.Value[0] == '/'));
                    }
                }
                if (n.Kind == Kind.Component)
                {
                    b.Cap((long)++traversed, o.MaxComponentExpansions, "MaxComponentExpansions");
                    for (var sibling = 0; sibling < frame.Index; sibling++)
                    { b.Work(); if (frame.Nodes[sibling].Kind == Kind.Component && b.Equal(frame.Nodes[sibling].Instance, n.Instance)) throw Error("DuplicateKey", "components"); }
                    pending.Add((components[ComponentIndex(n.Key, "components")].Nodes, 0, Qualify(frame.Prefix, n.Instance)));
                }
                if (n.Children.Length != 0) pending.Add((n.Children, 0, frame.Prefix));
                foreach (var item in n.Items) { b.Work(); pending.Add((item, 0, frame.Prefix)); }
            }
            for (var r = 0; r < refs.Count; r++)
            {
                b.Work(); var found = false;
                if (refs[r].Absolute)
                { for (var a = 0; a < anchorKeys.Count; a++) if (b.Equal(refs[r].Target, anchorKeys[a].Key)) { found = true; break; } }
                else
                { for (var a = 0; a < keys.Count; a++) if (b.Equal(refs[r].Target, keys[a])) { found = true; break; } }
                if (!found) throw Error("UnresolvedReference", "components");
            }
            pending.Clear(); keys.Clear(); refs.Clear();
        }
    }
}
