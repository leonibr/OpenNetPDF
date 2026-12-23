namespace PdfLibrary;

internal sealed partial class ShapingEngine
{
    private void ApplyLayout(Range table, bool positioning)
    {
        bool cjk = options.Paragraph && options.ParagraphProfile is ParagraphShapingProfile.Japanese or ParagraphShapingProfile.ChineseSimplified or ParagraphShapingProfile.Korean;
        if (table.Length == 0) { if (count != 0 && !cjk) throw RequiredSemantics(); return; }
        var p = table.Start; var major = U16(table, p); var minor = U16(table, p + 2);
        if (major != 1 || minor > 1) throw RequiredSemantics();
        if (minor == 1 && U32(table, p + 10) != 0) throw RequiredSemantics();
        var scripts = Offset(table, p, p + 4); var features = Offset(table, p, p + 6); var lookups = Offset(table, p, p + 8);
        validationQueue = Allocate<int>(U16(table, lookups));
        validationSeen = Allocate<byte>(U16(table, lookups));
        var script = FindRecord(table, scripts, options.Paragraph ? options.ScriptTag : options.Arabic ? 0x61726162u : 0x6C61746Eu);
        ValidateFeatureDirectory(table, features, lookups);
        ValidateScriptDirectory(table, scripts, U16(table, features));
        bool defaultScript = script == 0 && cjk;
        if (defaultScript) script = FindRecord(table, scripts, 0x44464C54u);
        if (script == 0)
        { if (cjk && U16(table, scripts) == 0) return; throw RequiredSemantics(); }
        uint languageTag = options.Paragraph ? options.ParagraphProfile switch
        {
            ParagraphShapingProfile.Japanese => 0x4A414E20u,
            ParagraphShapingProfile.ChineseSimplified => 0x5A485320u,
            ParagraphShapingProfile.Korean => 0x4B4F5220u,
            ParagraphShapingProfile.Arabic => 0x41524120u,
            _ => 0x454E4720u
        } : options.Arabic ? 0x41524120u : 0x454E4720u;
        var language = options.ExplicitLanguage && !defaultScript ? FindRecord(table, script + 2, languageTag, script) : 0;
        // Always validate the script's complete LangSys directory.
        if (!options.ExplicitLanguage) _ = FindRecord(table, script + 2, 0, script);
        if (language == 0) language = Offset(table, script, script, nullable: true);
        if (language == 0)
        { if (cjk && U16(table, script + 2) == 0) return; throw RequiredSemantics(); }
        if (U16(table, language) != 0) throw Bad();
        var required = U16(table, language + 2); var n = U16(table, language + 4);
        Extent(table, language + 6, n * 2L); var featureCount = U16(table, features);
        for (var i = 0; i < n; i++) if (U16(table, language + 6 + i * 2) >= featureCount) throw Bad();
        ReadOnlySpan<uint> stages = positioning
            ? options.Arabic ? [0x63757273u, 0x6B65726Eu, 0x6D61726Bu, 0x6D6B6D6Bu] : [0x6B65726Eu, 0x6D61726Bu, 0x6D6B6D6Bu]
            : options.Arabic ? [0x63636D70u, 0x6C6F636Cu, 0x69736F6Cu, 0x66696E61u, 0x6D656469u, 0x696E6974u, 0x726C6967u, 0x72636C74u, 0x63616C74u, 0x6C696761u, 0x6D736574u, 0x6D61726Bu]
            : cjk ? [0x63636D70u, 0x6C6F636Cu, 0x726C6967u, 0x63616C74u, 0x6C696761u]
            : [0x63636D70u, 0x6C6F636Cu, 0x726C6967u, 0x6C696761u, 0x63616C74u];
        if (required != 65535)
        {
            if (required >= featureCount) throw Bad(); var tag = U32(table, features + 2 + required * 6);
            var allowed = false;
            foreach (var stage in stages) { Charge(1); if (stage == tag) allowed = true; }
            if (!allowed || tag == 0x6C696761 && !options.StandardLigatures || tag == 0x6B65726E && !options.Kerning) throw RequiredSemantics();
        }
        foreach (var stage in stages)
        {
            if (stage == 0x6C696761 && !options.StandardLigatures || stage == 0x6B65726E && !options.Kerning) continue;
            byte mask = stage switch { 0x69736F6C => 1, 0x66696E61 => 2, 0x6D656469 => 4, 0x696E6974 => 8, _ => 0 };
            var lookupCount = U16(table, lookups);
            // Scanning the finite LookupList gives stage-local de-duplication and
            // exact list order without a second retained plan or a global seen set.
            for (var lookup = 0; lookup < lookupCount; lookup++)
            {
                var selected = false;
                for (var f = -1; f < n; f++)
                {
                    var index = f == -1 ? required : U16(table, language + 6 + f * 2);
                    if (index == 65535) continue;
                    var record = features + 2 + index * 6; if (U32(table, record) != stage) continue;
                    var feature = Offset(table, features, record + 4);
                    if (U16(table, feature) != 0) throw RequiredSemantics();
                    var m = U16(table, feature + 2); Extent(table, feature + 4, m * 2L);
                    for (var j = 0; j < m; j++)
                    { var li = U16(table, feature + 4 + j * 2); if (li >= lookupCount) throw Bad(); if (li == lookup) selected = true; }
                }
                if (selected)
                {
                    ValidateLookupGraph(table, lookup, positioning);
                    ApplyPass(table, lookup, positioning, mask);
                }
            }
        }
    }
    private int FindRecord(Range table, int directory, uint tag, int owner = -1, bool duplicates = false)
    {
        if (owner < 0) owner = directory;
        var n = U16(table, directory); Extent(table, directory + 2, n * 6L);
        uint previous = 0; var found = 0;
        for (var i = 0; i < n; i++)
        {
            var p = directory + 2 + i * 6; var t = U32(table, p);
            if (i > 0 && (t < previous || t == previous && !duplicates)) throw Bad(); previous = t;
            var target = Offset(table, owner, p + 4); if (t == tag) found = target;
        }
        return found;
    }
    private void ValidateFeatureDirectory(Range r, int features, int lookups)
    {
        _ = FindRecord(r, features, 0, duplicates: true); var n = U16(r, features); var nl = U16(r, lookups);
        Extent(r, lookups + 2, nl * 2L);
        for (var i = 0; i < n; i++)
        {
            var f = Offset(r, features, features + 2 + i * 6 + 4); var m = U16(r, f + 2); Extent(r, f + 4, m * 2L);
            for (var j = 0; j < m; j++) if (U16(r, f + 4 + j * 2) >= nl) throw Bad();
        }
        for (var i = 0; i < nl; i++)
        {
            var l = Offset(r, lookups, lookups + 2 + i * 2); var flags = U16(r, l + 2); var m = U16(r, l + 4);
            if ((flags & 0xE0) != 0 || m == 0) throw Bad(); Extent(r, l + 6, m * 2L);
            if ((flags & 14) != 0 && glyphClasses == 0 || (flags >> 8) != 0 && (flags & 16) == 0 && markClasses == 0) throw Bad();
            for (var j = 0; j < m; j++) _ = Offset(r, l, l + 6 + j * 2);
            if ((flags & 16) != 0)
            { var filter = U16(r, l + 6 + m * 2); if (markSets == 0 || filter >= U16(gdef, markSets + 2)) throw Bad(); }
        }
    }
    private void ValidateScriptDirectory(Range r, int scripts, int featureCount)
    {
        var n = U16(r, scripts);
        for (var i = 0; i < n; i++)
        {
            var script = Offset(r, scripts, scripts + 2 + i * 6 + 4);
            var fallback = Offset(r, script, script, nullable: true);
            if (fallback != 0) ValidateLanguage(r, fallback, featureCount);
            _ = FindRecord(r, script + 2, 0, script); var languages = U16(r, script + 2);
            for (var j = 0; j < languages; j++)
                ValidateLanguage(r, Offset(r, script, script + 4 + j * 6 + 4), featureCount);
        }
    }
    private void ValidateLanguage(Range r, int p, int featureCount)
    {
        if (U16(r, p) != 0) throw Bad(); var required = U16(r, p + 2);
        if (required != 65535 && required >= featureCount) throw Bad();
        var n = U16(r, p + 4); Extent(r, p + 6, n * 2L);
        for (var i = 0; i < n; i++) if (U16(r, p + 6 + i * 2) >= featureCount) throw Bad();
    }
    private int Lookup(Range table, int index)
    {
        var list = Offset(table, table.Start, table.Start + 8); var n = U16(table, list);
        if ((uint)index >= n) throw Bad(); return Offset(table, list, list + 2 + index * 2);
    }
    private void QueueLookup(Range table, int index)
    {
        _ = Lookup(table, index);
        // This visited bit belongs exclusively to structural graph validation.
        // Execution has no visited set: every contextual invocation runs again.
        if (validationSeen[index] != 0) return;
        validationSeen[index] = 1; validationQueue[validationTail++] = index;
    }
    private void ValidateLookupGraph(Range r, int index, bool positioning)
    {
        validationHead = validationTail = 0;
        QueueLookup(r, index);
        validating = true;
        try
        {
            while (validationHead < validationTail)
            {
                Charge(1); var lookup = Lookup(r, validationQueue[validationHead++]);
                var flags = U16(r, lookup + 2); var n = U16(r, lookup + 4);
                frames[0] = new Frame { Table = r, Position = 0, Lookup = lookup, Positioning = positioning,
                    Flags = flags, Filter = (flags & 16) != 0 ? U16(r, lookup + 6 + n * 2) : 0 };
                var extensionType = -1;
                for (var i = 0; i < n; i++)
                {
                    var sub = Offset(r, lookup, lookup + 6 + i * 2); var type = U16(r, lookup); var extension = positioning ? 9 : 7;
                    if (type == extension)
                    {
                        if (options.MaxContextDepth < 2) throw Limit("MaxContextDepth");
                        if (U16(r, sub) != 1) throw Bad(); var target = U16(r, sub + 2);
                        if (target == extension || target is < 1 or > 8) throw Bad();
                        if (extensionType >= 0 && extensionType != target) throw Bad(); extensionType = target;
                        sub = Offset(r, sub, sub + 4, true); type = target;
                    }
                    if (positioning) _ = Position(type, sub, 0); else _ = Substitute(type, sub, 0);
                }
            }
        }
        finally { validating = false; }
    }
    private void Application()
    { Charge(1); if (++applications > options.MaxLookupApplications) throw Limit("MaxLookupApplications"); }
    private int Identity(int id)
    { for (var i = 0; i < count; i++) { Charge(1); if (glyphs[i].Identity == id) return i; } return -1; }
    private void ApplyPass(Range table, int lookup, bool positioning, byte mask)
    {
        Application();
        var l = Lookup(table, lookup); var type = U16(table, l);
        var reverse = !positioning && type == 8;
        // Extensions of reverse chaining obey the reverse processing direction.
        if (!positioning && type == 7)
        {
            var s = Offset(table, l, l + 6); if (U16(table, s) != 1) throw Bad(); reverse = U16(table, s + 2) == 8;
        }
        var step = reverse ? -1 : 1; var position = reverse ? count - 1 : 0;
        while (position >= 0 && position < count)
        {
            Charge(1); var next = position + step; var resume = next >= 0 && next < count ? glyphs[next].Identity : -1;
            stack = 0; Push(table, lookup, position, positioning, mask, false);
            frames[0].ResumeIdentity = resume;
            Execute();
            if (frames[0].Matched) resume = frames[0].ResumeIdentity;
            if (resume < 0) break;
            position = Identity(resume);
            if (position < 0) throw Bad();
        }
    }
    private void Push(Range table, int lookup, int position, bool positioning, byte mask, bool nested)
    {
        var usedDepth = stack;
        for (var i = 0; i < stack; i++) { Charge(1); usedDepth += frames[i].ExtensionDepth; }
        if (usedDepth >= options.MaxContextDepth) throw Limit("MaxContextDepth");
        if (nested) Application();
        var l = Lookup(table, lookup); var flags = U16(table, l + 2); var n = U16(table, l + 4);
        frames[stack++] = new Frame { Table = table, Lookup = l, Position = position,
            Type = U16(table, l), Flags = flags, Filter = (flags & 16) != 0 ? U16(table, l + 6 + n * 2) : 0,
            Mask = mask, Positioning = positioning, ResumeIdentity = position + 1 < count ? glyphs[position + 1].Identity : -1 };
    }
    private void Execute()
    {
        while (stack != 0)
        {
            Charge(1); var depth = stack - 1; ref var frame = ref frames[depth]; var r = frame.Table;
            if (frame.RecordIndex < frame.RecordCount)
            {
                var p = frame.RecordOffset + frame.RecordIndex++ * 4;
                var sequence = U16(r, p); var index = U16(r, p + 2);
                // Earlier substitutions can remove input positions. Record indices
                // address the updated matched input sequence, not stale originals.
                if (sequence >= frame.ContextCount) continue;
                var target = Identity(contexts[depth * options.MaxContextGlyphs + sequence]);
                if (target >= 0) Push(r, index, target, frame.Positioning, frame.Mask, true);
                continue;
            }
            if (frame.Started && frame.Matched) { stack--; continue; }
            if (!frame.Started)
            {
                frame.Started = true;
                if (Ignored(frame.Position, frame.Flags, frame.Filter) || frame.Mask != 0 && (glyphs[frame.Position].Mask & frame.Mask) == 0) { stack--; continue; }
            }
            var subtables = U16(r, frame.Lookup + 4);
            if (frame.Subtable >= subtables) { stack--; continue; }
            var sub = Offset(r, frame.Lookup, frame.Lookup + 6 + frame.Subtable++ * 2);
            var type = frame.Type; var extension = frame.Positioning ? 9 : 7; var extensionDepth = 0;
            var usedDepth = stack;
            for (var i = 0; i < depth; i++) { Charge(1); usedDepth += frames[i].ExtensionDepth; }
            while (type == extension)
            {
                if (usedDepth + ++extensionDepth > options.MaxContextDepth) throw Limit("MaxContextDepth");
                if (U16(r, sub) != 1) throw Bad(); var targetType = U16(r, sub + 2);
                if (targetType == extension || targetType == 0 || targetType > (frame.Positioning ? 8 : 8)) throw Bad();
                sub = Offset(r, sub, sub + 4, true); type = targetType;
            }
            frame.ExtensionDepth = extensionDepth;
            frame.Matched = frame.Positioning ? Position(type, sub, depth) : Substitute(type, sub, depth);
            if (frame.Matched && !frame.Positioning) ValidateGlyphClusters();
        }
    }

    private void ValidateGlyphClusters()
    {
        var marks = 0;
        for (var i = 0; i < count; i++)
        {
            Charge(1);
            if (Class(gdef, glyphClasses, glyphs[i].Id, 4) == 3) glyphs[i].InputMark = true;
            if (!glyphs[i].InputMark) marks = 0;
            else if (++marks > options.MaxMarksPerCluster) throw Limit("MaxMarksPerCluster");
        }
    }
}
