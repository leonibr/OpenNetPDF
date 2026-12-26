namespace OpenNetPdf;

internal sealed partial class ShapingEngine
{
    private bool Context(int p, int depth, bool chaining)
    {
        ref var f = ref frames[depth]; var r = f.Table; var format = U16(r, p);
        if (format == 3) return ContextCoverage(p, depth, chaining);
        if (format is not (1 or 2)) throw Bad();
        var coverage = Offset(r, p, p + 2); var coverageIndex = Coverage(r, coverage, glyphs[f.Position].Id);
        var backClass = 0; var inputClass = 0; var lookClass = 0; int setCount, offsets;
        if (format == 1) { setCount = U16(r, p + 4); offsets = p + 6; if (setCount != CoverageCount(r, coverage)) throw Bad(); }
        else if (chaining)
        {
            backClass = Offset(r, p, p + 4); inputClass = Offset(r, p, p + 6); lookClass = Offset(r, p, p + 8);
            setCount = U16(r, p + 10); offsets = p + 12;
        }
        else { inputClass = Offset(r, p, p + 4); setCount = U16(r, p + 6); offsets = p + 8; }
        Extent(r, offsets, setCount * 2L);
        if (format == 2)
        {
            Class(r, inputClass, -1, Math.Max(0, setCount - 1));
            if (chaining) { Class(r, backClass, -1); Class(r, lookClass, -1); }
        }
        var selectedSet = coverageIndex < 0 ? -1 : format == 1 ? coverageIndex : Class(r, inputClass, glyphs[f.Position].Id, Math.Max(0, setCount - 1));
        // Validation pass visits all rule bodies and nested lookup indices before
        // any contextual mutation. The execution pass selects the first match.
        for (var pass = 0; pass < (validating ? 1 : 2); pass++)
        {
            for (var set = 0; set < setCount; set++)
            {
                var s = Offset(r, p, offsets + set * 2, nullable: true); if (s == 0) continue;
                var n = U16(r, s); Extent(r, s + 2, n * 2L);
                for (var rule = 0; rule < n; rule++)
                {
                    var q = Offset(r, s, s + 2 + rule * 2);
                    var matched = ContextRule(q, depth, chaining, format == 2, backClass, inputClass, lookClass, pass == 1 && set == selectedSet);
                    if (pass == 1 && matched) return true;
                }
            }
        }
        return false;
    }
    private bool ContextRule(int p, int depth, bool chaining, bool classes,
        int backClass, int inputClass, int lookClass, bool candidate)
    {
        ref var f = ref frames[depth]; var r = f.Table; var cursor = p; var total = 0; var yes = candidate;
        if (chaining)
        {
            var n = U16(r, cursor); cursor += 2; total += n;
            yes &= MatchRuleSequence(r, cursor, n, f.Position, -1, f.Flags, f.Filter, classes, backClass, -1, false);
            cursor += n * 2;
        }
        var inputs = U16(r, cursor); cursor += 2; if (inputs == 0) throw Bad(); total += inputs;
        int records;
        if (!chaining) { records = U16(r, cursor); cursor += 2; } else records = 0;
        if (total > options.MaxContextGlyphs) throw Limit("MaxContextGlyphs");
        var contextBase = depth * options.MaxContextGlyphs;
        contexts[contextBase] = glyphs[f.Position].Identity;
        var last = f.Position;
        yes &= MatchRuleSequence(r, cursor, inputs - 1, last, 1, f.Flags, f.Filter, classes, inputClass, contextBase + 1, candidate);
        cursor += (inputs - 1) * 2;
        for (var i = 1; i < inputs && last >= 0; i++) last = Next(last, 1, f.Flags, f.Filter);
        if (chaining)
        {
            var n = U16(r, cursor); cursor += 2; total += n;
            if (total > options.MaxContextGlyphs) throw Limit("MaxContextGlyphs");
            yes &= MatchRuleSequence(r, cursor, n, last, 1, f.Flags, f.Filter, classes, lookClass, -1, false);
            cursor += n * 2; records = U16(r, cursor); cursor += 2;
        }
        ValidateRecords(r, cursor, records, inputs);
        if (!yes) return false;
        f.ContextCount = inputs; f.ContextNonInput = total - inputs; f.RecordOffset = cursor; f.RecordCount = records; f.RecordIndex = 0;
        f.ResumeIdentity = last + 1 < count ? glyphs[last + 1].Identity : -1;
        return true;
    }
    private bool MatchRuleSequence(Range r, int p, int n, int at, int direction, int flags, int filter,
        bool classes, int classDef, int contextSlot, bool write)
    {
        if (n > options.MaxContextGlyphs) throw Limit("MaxContextGlyphs");
        Extent(r, p, n * 2L); var match = true;
        for (var i = 0; i < n; i++)
        {
            var expected = U16(r, p + i * 2); if (!classes) Gid(expected);
            else if (expected > MaximumClass(r, classDef)) throw Bad();
            at = at < 0 ? -1 : Next(at, direction, flags, filter);
            if (at < 0 || (classes ? Class(r, classDef, glyphs[at].Id) : glyphs[at].Id) != expected) match = false;
            if (write) contexts[contextSlot + i] = at < 0 ? -1 : glyphs[at].Identity;
        }
        return match;
    }
    private int MaximumClass(Range r, int p)
    {
        var format = U16(r, p); var maximum = 0;
        var n = U16(r, p + (format == 1 ? 4 : 2));
        for (var i = 0; i < n; i++)
        {
            var value = U16(r, p + (format == 1 ? 6 + i * 2 : 8 + i * 6));
            maximum = Math.Max(maximum, value);
        }
        return maximum;
    }
    private void ValidateRecords(Range r, int p, int n, int inputs)
    {
        Extent(r, p, n * 4L);
        for (var i = 0; i < n; i++)
        {
            if (U16(r, p + i * 4) >= inputs) throw Bad(); var lookup = U16(r, p + i * 4 + 2);
            if (validating) QueueLookup(r, lookup); else _ = Lookup(r, lookup);
        }
    }
    private bool ContextCoverage(int p, int depth, bool chaining)
    {
        ref var f = ref frames[depth]; var r = f.Table; var cursor = p + 2; var total = 0; var yes = true; var records = 0;
        if (chaining) yes &= CoverageSequence(r, p, ref cursor, f.Position, -1, f.Flags, f.Filter, ref total);
        var inputs = U16(r, cursor); cursor += 2; total += inputs; if (inputs == 0) throw Bad();
        if (total > options.MaxContextGlyphs) throw Limit("MaxContextGlyphs");
        if (!chaining) { records = U16(r, cursor); cursor += 2; }
        Extent(r, cursor, inputs * 2L); var at = f.Position;
        for (var i = 0; i < inputs; i++)
        {
            if (i != 0) at = at < 0 ? -1 : Next(at, 1, f.Flags, f.Filter);
            var cov = Offset(r, p, cursor + i * 2);
            if (Coverage(r, cov, at < 0 ? -1 : glyphs[at].Id) < 0) yes = false;
            contexts[depth * options.MaxContextGlyphs + i] = at < 0 ? -1 : glyphs[at].Identity;
        }
        cursor += inputs * 2;
        if (chaining)
        {
            yes &= CoverageSequence(r, p, ref cursor, at, 1, f.Flags, f.Filter, ref total);
            records = U16(r, cursor); cursor += 2;
        }
        ValidateRecords(r, cursor, records, inputs); if (validating || !yes) return false;
        f.ContextCount = inputs; f.ContextNonInput = total - inputs; f.RecordOffset = cursor; f.RecordCount = records; f.RecordIndex = 0;
        f.ResumeIdentity = at + 1 < count ? glyphs[at + 1].Identity : -1;
        return true;
    }
}
