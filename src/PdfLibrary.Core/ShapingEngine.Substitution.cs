namespace PdfLibrary;

internal sealed partial class ShapingEngine
{
    private bool Substitute(int type, int p, int depth)
    {
        ref var f = ref frames[depth]; var r = f.Table; var at = f.Position;
        if (type is 5 or 6) return Context(p, depth, type == 6);
        if (type == 3) throw RequiredSemantics();
        if (type is not (1 or 2 or 4 or 8)) throw Bad();
        var format = U16(r, p); var cov = Offset(r, p, p + 2); var ci = Coverage(r, cov, glyphs[at].Id);
        var coverageCount = CoverageCount(r, cov);
        if (type == 1)
        {
            if (format == 1)
            {
                var delta = S16(r, p + 4);
                // Validate all covered replacements, not merely the input glyph.
                for (var i = 0; i < coverageCount; i++)
                    Gid((CoverageGlyph(r, cov, i) + delta) & 65535);
                if (validating || ci < 0) return false;
                glyphs[at].Id = (ushort)((glyphs[at].Id + delta) & 65535); return true;
            }
            if (format != 2) throw Bad(); var n = U16(r, p + 4); if (n != coverageCount) throw Bad(); Extent(r, p + 6, n * 2L);
            for (var i = 0; i < n; i++) Gid(U16(r, p + 6 + i * 2));
            if (validating || ci < 0) return false; glyphs[at].Id = (ushort)U16(r, p + 6 + ci * 2); return true;
        }
        if (type == 2)
        {
            if (format != 1) throw Bad(); var n = U16(r, p + 4); if (n != coverageCount) throw Bad(); Extent(r, p + 6, n * 2L);
            for (var i = 0; i < n; i++)
            {
                var seq = Offset(r, p, p + 6 + i * 2); var m = U16(r, seq); Extent(r, seq + 2, m * 2L);
                for (var j = 0; j < m; j++) Gid(U16(r, seq + 2 + j * 2));
            }
            if (validating || ci < 0) return false;
            var s = Offset(r, p, p + 6 + ci * 2); var outputs = U16(r, s);
            if (outputs > options.MaxOutputGlyphs - count + 1) throw Limit("MaxOutputGlyphs");
            var original = glyphs[at]; Charge(count - at + outputs);
            if (outputs == 0) { Delete(at); return true; }
            if (outputs > 1) CheckContextExpansion(original.Identity, outputs - 1);
            for (var i = count - 1; i > at; i--) glyphs[i + outputs - 1] = glyphs[i];
            for (var i = 0; i < outputs; i++)
            {
                var g = original; g.Id = (ushort)U16(r, s + 2 + i * 2); if (i != 0) g.Identity = ++serial;
                g.Component = i; g.Components = 1; glyphs[at + i] = g;
            }
            count += outputs - 1;
            if (outputs > 1) ExpandContexts(original.Identity, at, outputs);
            return true;
        }
        if (type == 4)
        {
            if (format != 1) throw Bad(); var n = U16(r, p + 4); if (n != coverageCount) throw Bad(); Extent(r, p + 6, n * 2L);
            // Validate all ligature records in each reached subtable.
            for (var set = 0; set < n; set++)
            {
                var s = Offset(r, p, p + 6 + set * 2); var m = U16(r, s); Extent(r, s + 2, m * 2L);
                for (var i = 0; i < m; i++)
                {
                    var l = Offset(r, s, s + 2 + i * 2); Gid(U16(r, l)); var components = U16(r, l + 2);
                    if (components < 2) throw Bad(); Extent(r, l + 4, (components - 1L) * 2);
                    for (var j = 1; j < components; j++) Gid(U16(r, l + 2 + j * 2));
                }
            }
            if (validating || ci < 0) return false;
            var setAt = Offset(r, p, p + 6 + ci * 2); var ligatures = U16(r, setAt);
            for (var l = 0; l < ligatures; l++)
            {
                var lig = Offset(r, setAt, setAt + 2 + l * 2); var components = U16(r, lig + 2);
                if (components > options.MaxContextGlyphs) throw Limit("MaxContextGlyphs");
                var cbase = depth * options.MaxContextGlyphs; contexts[cbase] = glyphs[at].Identity; var end = at; var matched = true;
                for (var j = 1; j < components; j++)
                {
                    end = Next(end, 1, f.Flags, f.Filter);
                    if (end < 0 || glyphs[end].Id != U16(r, lig + 2 + j * 2)) { matched = false; break; }
                    contexts[cbase + j] = glyphs[end].Identity;
                }
                if (!matched) continue;
                int sourceStart=glyphs[at].Start,sourceEnd=sourceStart+glyphs[at].Length;
                for(int j=1;j<components;j++)
                {Charge(1);var member=glyphs[Identity(contexts[cbase+j])];sourceStart=Math.Min(sourceStart,member.Start);sourceEnd=Math.Max(sourceEnd,member.Start+member.Length);}
                foreach(int boundary in options.LigatureBoundaries.Span)
                {Charge(1);if(boundary>sourceStart&&boundary<sourceEnd){matched=false;break;}}
                if(!matched)continue;
                var allMarks = glyphs[at].InputMark; var baseCount = glyphs[at].InputMark ? 0 : 1;
                for (var j = 1; j < components; j++)
                {
                    var candidate = Identity(contexts[cbase + j]);
                    if (!glyphs[candidate].InputMark) { allMarks = false; baseCount++; }
                    if (glyphs[candidate].Ligature < 0) continue;
                    if (glyphs[at].InputMark)
                    {
                        if (glyphs[candidate].Ligature == glyphs[at].Ligature && glyphs[candidate].Component == glyphs[at].Component) continue;
                        var ligatureBase = Identity(glyphs[at].Ligature);
                        if (glyphs[candidate].Ligature != glyphs[at].Ligature || ligatureBase < 0 || !Ignored(ligatureBase, f.Flags, f.Filter)) matched = false;
                    }
                    else if (glyphs[candidate].InputMark && glyphs[candidate].Ligature != glyphs[at].Identity) matched = false;
                }
                if (!matched) continue;
                var realLigature = baseCount > 1;
                f.ResumeIdentity = end + 1 < count ? glyphs[end + 1].Identity : -1;
                var start = glyphs[at].Start; var finish = start + glyphs[at].Length; var componentOffset = 0; var markCount = 0; byte masks = 0;
                for (var j = 0; j < components; j++)
                {
                    var index = Identity(contexts[cbase + j]); var nextIndex = j + 1 < components ? Identity(contexts[cbase + j + 1]) : end + 1;
                    ref var consumed = ref glyphs[index];
                    start = Math.Min(start, consumed.Start); finish = Math.Max(finish, consumed.Start + consumed.Length); masks |= consumed.Mask;
                    for (var skipped = index + 1; skipped < nextIndex; skipped++)
                    {
                        Charge(1); if (!glyphs[skipped].InputMark) continue;
                        if (realLigature)
                        {
                            glyphs[skipped].Component = componentOffset + (glyphs[skipped].Ligature == consumed.Identity ? glyphs[skipped].Component : Math.Max(0, consumed.Components - 1));
                            glyphs[skipped].Ligature = glyphs[at].Identity;
                        }
                        if (++markCount > options.MaxMarksPerCluster) throw Limit("MaxMarksPerCluster");
                    }
                    if (!consumed.InputMark) componentOffset += consumed.Components;
                }
                var survivor = glyphs[at].Identity;
                var lastConsumedIdentity = contexts[cbase + components - 1];
                var lastComponentCount = glyphs[Identity(lastConsumedIdentity)].Components;
                for (var j = components - 1; j >= 1; j--) Delete(Identity(contexts[cbase + j]));
                glyphs[at].Id = (ushort)U16(r, lig); glyphs[at].Start = start; glyphs[at].Length = finish - start;
                glyphs[at].Mask = masks; glyphs[at].Components = Math.Max(1, componentOffset); glyphs[at].InputMark = allMarks;
                // Marks following the final component also belong to that component.
                for (var j = at + 1; j < count && glyphs[j].InputMark; j++)
                {
                    Charge(1); if (glyphs[j].Ligature == survivor) continue;
                    if (realLigature)
                    {
                        glyphs[j].Component = glyphs[j].Ligature == lastConsumedIdentity
                            ? componentOffset - lastComponentCount + glyphs[j].Component : componentOffset - 1;
                        glyphs[j].Ligature = survivor;
                    }
                    if (++markCount > options.MaxMarksPerCluster) throw Limit("MaxMarksPerCluster");
                }
                return true;
            }
            return false;
        }
        // Reverse chaining contextual single substitution, format 1.
        if (format != 1) throw Bad(); var cursor = p + 4; var total = 1; var yes = ci >= 0;
        yes &= CoverageSequence(r, p, ref cursor, at, -1, f.Flags, f.Filter, ref total);
        yes &= CoverageSequence(r, p, ref cursor, at, 1, f.Flags, f.Filter, ref total);
        if (total > options.MaxContextGlyphs) throw Limit("MaxContextGlyphs");
        var replacements = U16(r, cursor); cursor += 2;
        if (replacements != coverageCount) throw Bad(); Extent(r, cursor, replacements * 2L);
        for (var i = 0; i < replacements; i++) Gid(U16(r, cursor + i * 2));
        if (validating || !yes) return false; glyphs[at].Id = (ushort)U16(r, cursor + ci * 2); return true;
    }
    private bool CoverageSequence(Range r, int owner, ref int cursor, int at, int direction, int flags, int filter, ref int total)
    {
        var n = U16(r, cursor); cursor += 2; Extent(r, cursor, n * 2L); total += n;
        if (total > options.MaxContextGlyphs) throw Limit("MaxContextGlyphs");
        var match = true;
        for (var i = 0; i < n; i++)
        {
            var coverage = Offset(r, owner, cursor + i * 2); at = at < 0 ? -1 : Next(at, direction, flags, filter);
            if (Coverage(r, coverage, at < 0 ? -1 : glyphs[at].Id) < 0) match = false;
        }
        cursor += n * 2; return match;
    }
    private void CheckContextExpansion(int identity, int extra)
    {
        for (var frame = 0; frame < stack; frame++)
        {
            var n = frames[frame].ContextCount;
            for (var i = 0; i < n; i++)
            {
                Charge(1);
                if (contexts[frame * options.MaxContextGlyphs + i] == identity && extra > options.MaxContextGlyphs - n - frames[frame].ContextNonInput)
                    throw Limit("MaxContextGlyphs");
            }
        }
    }
    private void ExpandContexts(int identity, int at, int outputs)
    {
        for (var frame = 0; frame < stack; frame++)
        {
            var n = frames[frame].ContextCount; var start = frame * options.MaxContextGlyphs;
            for (var i = 0; i < n; i++)
            {
                Charge(1); if (contexts[start + i] != identity) continue;
                Charge(n - i + outputs);
                for (var j = n - 1; j > i; j--) contexts[start + j + outputs - 1] = contexts[start + j];
                for (var j = 1; j < outputs; j++) contexts[start + i + j] = glyphs[at + j].Identity;
                frames[frame].ContextCount += outputs - 1; break;
            }
        }
    }
    private void Delete(int at)
    {
        if (at < 0 || at >= count) throw Bad(); var id = glyphs[at].Identity;
        var nextIdentity = at + 1 < count ? glyphs[at + 1].Identity : -1; Charge(count - at);
        for (var i = at; i + 1 < count; i++) glyphs[i] = glyphs[i + 1]; count--;
        for (var frame = 0; frame < stack; frame++)
        {
            if (frames[frame].ResumeIdentity == id) frames[frame].ResumeIdentity = nextIdentity;
            var n = frames[frame].ContextCount; var start = frame * options.MaxContextGlyphs;
            for (var j = 0; j < n; j++)
            {
                Charge(1); if (contexts[start + j] != id) continue;
                Charge(n - j);
                for (var k = j; k + 1 < n; k++) contexts[start + k] = contexts[start + k + 1];
                frames[frame].ContextCount--; break;
            }
        }
    }
}
