namespace PdfLibrary;

internal sealed partial class ShapingEngine
{
    private readonly record struct Value(decimal X, decimal Y, decimal Xa, decimal Ya);
    private readonly record struct Anchor(decimal X, decimal Y);
    private int ValueSize(int format)
    {
        if ((format & ~255) != 0) throw Bad(); var size = 0;
        for (var bit = 1; bit <= 128; bit <<= 1) if ((format & bit) != 0) size += 2;
        return size;
    }
    private Value ReadValue(Range r, int owner, int p, int format)
    {
        Extent(r, p, ValueSize(format)); decimal x = 0, y = 0, xa = 0, ya = 0;
        if ((format & 1) != 0) { x = S16(r, p); p += 2; }
        if ((format & 2) != 0) { y = S16(r, p); p += 2; }
        if ((format & 4) != 0) { xa = S16(r, p); p += 2; }
        if ((format & 8) != 0) { ya = S16(r, p); p += 2; }
        for (var bit = 16; bit <= 128; bit <<= 1)
        {
            if ((format & bit) == 0) continue;
            var device = Offset(r, owner, p, nullable: true); p += 2;
            if (device != 0) Device(r, device);
        }
        return new(x, y, xa, ya);
    }
    private void Device(Range r, int p)
    {
        var start = U16(r, p); var end = U16(r, p + 2); var format = U16(r, p + 4);
        if (format == 0x8000) throw RequiredSemantics();
        if (format is < 1 or > 3 || start > end) throw Bad();
        var bits = 1 << format; var words = ((long)(end - start + 1) * bits + 15) / 16;
        Extent(r, p + 6, words * 2);
        var last = 0;
        for (var i = 0; i < words; i++) last = U16(r, p + 6 + i * 2);
        var used = (end - start + 1) * bits % 16;
        if (used != 0 && (last & ((1 << (16 - used)) - 1)) != 0) throw Bad();
    }
    private Anchor ReadAnchor(Range r, int p)
    {
        var format = U16(r, p); var x = S16(r, p + 2); var y = S16(r, p + 4);
        if (format == 2) _ = U16(r, p + 6);
        else if (format == 3)
        {
            var dx = Offset(r, p, p + 6, nullable: true); var dy = Offset(r, p, p + 8, nullable: true);
            if (dx != 0) Device(r, dx); if (dy != 0) Device(r, dy);
        }
        else if (format != 1) throw Bad();
        return new(x, y);
    }
    private void AddValue(int i, Value value)
    {
        ref var g = ref glyphs[i]; g.Xo = Bound(g.Xo + value.X); g.Yo = Bound(g.Yo + value.Y);
        g.Xa = Bound(g.Xa + value.Xa); g.Ya = Bound(g.Ya + value.Ya);
    }
    private bool Position(int type, int p, int depth)
    {
        ref var f = ref frames[depth]; var r = f.Table; var at = f.Position;
        if (type is 7 or 8) return Context(p, depth, type == 8);
        if (type is < 1 or > 6) throw Bad();
        if (type is >= 4 and <= 6) return MarkPosition(type, p, depth);
        var format = U16(r, p); var coverage = Offset(r, p, p + 2);
        var ci = Coverage(r, coverage, glyphs[at].Id); var nc = CoverageCount(r, coverage);
        if (type == 1)
        {
            var vf = U16(r, p + 4); var size = ValueSize(vf);
            if (format == 1)
            { var value = ReadValue(r, p, p + 6, vf); if (validating || ci < 0) return false; AddValue(at, value); return true; }
            if (format != 2) throw Bad(); var n = U16(r, p + 6); if (n != nc) throw Bad(); Extent(r, p + 8, (long)n * size);
            for (var i = 0; i < n; i++) _ = ReadValue(r, p, p + 8 + i * size, vf);
            if (validating || ci < 0) return false; AddValue(at, ReadValue(r, p, p + 8 + ci * size, vf)); return true;
        }
        if (type == 2)
        {
            var v1 = U16(r, p + 4); var v2 = U16(r, p + 6); var s1 = ValueSize(v1); var s2 = ValueSize(v2);
            var next = Next(at, 1, f.Flags, f.Filter); var chosen = -1;
            if (format == 1)
            {
                var n = U16(r, p + 8); if (n != nc) throw Bad(); Extent(r, p + 10, n * 2L);
                for (var set = 0; set < n; set++)
                {
                    var q = Offset(r, p, p + 10 + set * 2); var pairs = U16(r, q); var size = 2 + s1 + s2;
                    Extent(r, q + 2, (long)pairs * size); var previous = -1;
                    for (var j = 0; j < pairs; j++)
                    {
                        var record = q + 2 + j * size; var gid = Gid(U16(r, record)); if (gid <= previous) throw Bad(); previous = gid;
                        _ = ReadValue(r, q, record + 2, v1); _ = ReadValue(r, q, record + 2 + s1, v2);
                        if (set == ci && next >= 0 && glyphs[next].Id == gid) chosen = record + 2;
                    }
                }
                if (validating || chosen < 0) return false;
                // PairSet ValueRecord device offsets are relative to the PairSet.
                var owner = Offset(r, p, p + 10 + ci * 2);
                AddValue(at, ReadValue(r, owner, chosen, v1)); AddValue(next, ReadValue(r, owner, chosen + s1, v2));
            }
            else if (format == 2)
            {
                var c1 = Offset(r, p, p + 8); var c2 = Offset(r, p, p + 10);
                var n1 = U16(r, p + 12); var n2 = U16(r, p + 14); if (n1 == 0 || n2 == 0) throw Bad();
                Class(r, c1, -1, n1 - 1); Class(r, c2, -1, n2 - 1);
                var size = s1 + s2; Extent(r, p + 16, (long)n1 * n2 * size);
                for (var i = 0; i < (long)n1 * n2; i++)
                {
                    Charge(1); var q = p + 16 + (int)(i * size);
                    _ = ReadValue(r, p, q, v1); _ = ReadValue(r, p, q + s1, v2);
                }
                if (validating || ci < 0 || next < 0) return false;
                var row = Class(r, c1, glyphs[at].Id, n1 - 1); var col = Class(r, c2, glyphs[next].Id, n2 - 1);
                chosen = p + 16 + (row * n2 + col) * size;
                AddValue(at, ReadValue(r, p, chosen, v1)); AddValue(next, ReadValue(r, p, chosen + s1, v2));
            }
            else throw Bad();
            if (v2 != 0)
            {
                var secondIdentity = glyphs[next].Identity;
                f.ResumeIdentity = next + 1 < count ? glyphs[next + 1].Identity : -1;
                // A nested pair may consume the first glyph beyond its parent's
                // matched input. Preserve the paired-positioning resume rule.
                for (var i = 0; i < depth; i++)
                {
                    Charge(1);
                    if (frames[i].Matched && frames[i].ResumeIdentity == secondIdentity)
                        frames[i].ResumeIdentity = f.ResumeIdentity;
                }
            }
            return true;
        }
        if (format != 1) throw Bad(); var entries = U16(r, p + 4); if (entries != nc) throw Bad(); Extent(r, p + 6, entries * 4L);
        for (var i = 0; i < entries; i++)
        {
            var entry = Offset(r, p, p + 6 + i * 4, nullable: true); var exit = Offset(r, p, p + 8 + i * 4, nullable: true);
            if (entry != 0) _ = ReadAnchor(r, entry); if (exit != 0) _ = ReadAnchor(r, exit);
        }
        if (validating || ci < 0) return false; var following = Next(at, 1, f.Flags, f.Filter); if (following < 0) return false;
        var ni = Coverage(r, coverage, glyphs[following].Id); if (ni < 0) return false;
        var exitAt = Offset(r, p, p + 8 + ci * 4, nullable: true); var entryAt = Offset(r, p, p + 6 + ni * 4, nullable: true);
        if (exitAt == 0 || entryAt == 0) return false;
        var exitAnchor = ReadAnchor(r, exitAt); var entryAnchor = ReadAnchor(r, entryAt);
        ref var first = ref glyphs[at]; ref var second = ref glyphs[following];
        if (Rtl)
        {
            var delta = Bound(exitAnchor.X + first.Xo); first.Xa = Bound(first.Xa - delta); first.Xo = Bound(first.Xo - delta);
            second.Xa = Bound(entryAnchor.X + second.Xo);
        }
        else
        {
            first.Xa = Bound(exitAnchor.X + first.Xo);
            var delta = Bound(entryAnchor.X + second.Xo); second.Xa = Bound(second.Xa - delta); second.Xo = Bound(second.Xo - delta);
        }
        if ((f.Flags & 1) != 0)
            Attach(at, following, new Anchor(0, entryAnchor.Y - exitAnchor.Y), true);
        else Attach(following, at, new Anchor(0, exitAnchor.Y - entryAnchor.Y), true);
        return true;
    }

    private bool MarkPosition(int type, int p, int depth)
    {
        ref var f = ref frames[depth]; var r = f.Table; if (U16(r, p) != 1) throw Bad();
        var markCoverage = Offset(r, p, p + 2); var targetCoverage = Offset(r, p, p + 4);
        var classes = U16(r, p + 6); if (classes == 0) throw Bad();
        var marks = Offset(r, p, p + 8); var targets = Offset(r, p, p + 10);
        var nm = U16(r, marks); if (nm != CoverageCount(r, markCoverage)) throw Bad(); Extent(r, marks + 2, nm * 4L);
        for (var i = 0; i < nm; i++)
        {
            var q = marks + 2 + i * 4; if (U16(r, q) >= classes) throw Bad();
            _ = ReadAnchor(r, Offset(r, marks, q + 2));
        }
        var nt = U16(r, targets); if (nt != CoverageCount(r, targetCoverage)) throw Bad();
        if (type == 5)
        {
            Extent(r, targets + 2, nt * 2L);
            for (var i = 0; i < nt; i++)
            {
                var lig = Offset(r, targets, targets + 2 + i * 2); var components = U16(r, lig); if (components == 0) throw Bad();
                ValidateAnchorArray(r, lig, lig + 2, components, classes);
            }
        }
        else ValidateAnchorArray(r, targets, targets + 2, nt, classes);
        if (validating) return false;
        var at = f.Position; var mi = Coverage(r, markCoverage, glyphs[at].Id); if (mi < 0) return false;
        var target = at;
        while (true)
        {
            target = Next(target, -1, f.Flags & ~8, f.Filter); if (target < 0) return false;
            var cls = Class(gdef, glyphClasses, glyphs[target].Id, 4);
            if (type == 6 || cls != 3) break;
        }
        if (type == 6 && Class(gdef, glyphClasses, glyphs[target].Id, 4) != 3) return false;
        if (type == 6 && (glyphs[at].Ligature != glyphs[target].Ligature || glyphs[at].Component != glyphs[target].Component)) return false;
        var ti = Coverage(r, targetCoverage, glyphs[target].Id); if (ti < 0) return false;
        var markClass = U16(r, marks + 2 + mi * 4);
        var markAnchor = ReadAnchor(r, Offset(r, marks, marks + 4 + mi * 4));
        int anchor;
        if (type == 5)
        {
            var lig = Offset(r, targets, targets + 2 + ti * 2); var components = U16(r, lig);
            var component = glyphs[at].Ligature == glyphs[target].Identity ? glyphs[at].Component : components - 1;
            if ((uint)component >= components) throw Bad();
            anchor = Offset(r, lig, lig + 2 + (component * classes + markClass) * 2, nullable: true);
        }
        else anchor = Offset(r, targets, targets + 2 + (ti * classes + markClass) * 2, nullable: true);
        if (anchor == 0) return false;
        var baseAnchor = ReadAnchor(r, anchor);
        Attach(at, target, new Anchor(baseAnchor.X - markAnchor.X, baseAnchor.Y - markAnchor.Y), false);
        return true;
    }
    private void ValidateAnchorArray(Range r, int owner, int p, int rows, int classes)
    {
        var n = (long)rows * classes; Extent(r, p, n * 2);
        for (long i = 0; i < n; i++)
        { var a = Offset(r, owner, p + (int)(i * 2), nullable: true); if (a != 0) _ = ReadAnchor(r, a); }
    }
    private void Attach(int child, int parent, Anchor delta, bool cursive)
    {
        Charge(1); if (child == parent) throw Bad();
        ref var g = ref glyphs[child]; g.Parent = parent; g.AttachX = Bound(delta.X); g.AttachY = Bound(delta.Y);
        // Attachment replaces placement in the attached axis. Later ValueRecords
        // still accumulate through Xo/Yo and are resolved with the parent chain.
        if (!cursive) g.Xo = 0;
        g.Yo = 0;
        g.Attached = true; g.Cursive = cursive;
    }

    private void ResolveAttachments()
    {
        decimal width = 0, height = 0;
        for (var i = 0; i < count; i++) { Charge(1); width = Bound(width + glyphs[i].Xa); height = Bound(height + glyphs[i].Ya); }
        decimal x = 0, y = 0;
        for (var i = 0; i < count; i++)
        {
            Charge(1); ref var g = ref glyphs[i];
            g.OriginX = Bound((Rtl ? width - x - g.Xa : x) + g.Xo);
            g.OriginY = Bound((Rtl ? height - y - g.Ya : y) + g.Yo);
            x = Bound(x + g.Xa); y = Bound(y + g.Ya);
            if (g.InputMark && !g.Attached) throw RequiredSemantics();
        }
        for (var root = 0; root < count; root++)
        {
            var n = 0; var current = root;
            while (current >= 0 && visit[current] == 0)
            {
                Charge(1); visit[current] = 1; path[n++] = current; current = glyphs[current].Parent;
                if (current >= count) throw Bad();
            }
            if (current >= 0 && visit[current] == 1) throw Bad();
            while (n != 0)
            {
                Charge(1); current = path[--n]; ref var g = ref glyphs[current];
                if (g.Parent >= 0)
                {
                    ref var parent = ref glyphs[g.Parent];
                    if (!g.Cursive) g.OriginX = Bound(parent.OriginX + g.AttachX + g.Xo);
                    g.OriginY = Bound(parent.OriginY + g.AttachY + g.Yo);
                }
                visit[current] = 2;
            }
        }
    }
}
