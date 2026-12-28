namespace OpenNetPdf;

internal sealed partial class SvgCssCascade
{
    private sealed record Atom(char Kind, string Name, string? Value, char Operator, Atom? Next);
    private sealed record Step(string? Element, Atom? Atoms, char Relation, Step? Left);
    private sealed record Selector(Step Right, Specificity Specificity, int Depth);
    private struct MatchFrame(Step step, SvgCssNode? next, char search)
    {
        internal Step Step = step;
        internal SvgCssNode? Next = next;
        internal char Search = search;
    }

    private Selector ReadSelector(ref CssReader reader)
    {
        Step? left = null; var relation = '\0';
        int ids = 0, classes = 0, types = 0, units = 0, depth = 0;
        while (true)
        {
            reader.Trivia(); CountSelectorUnit(ref units);
            string? element = null; Atom? atoms = null; var valid = false;
            if (reader.Raw == '*') { reader.Advance(); valid = true; }
            else if (reader.NameStart)
            { element = reader.Identifier(false, false); types++; valid = true; }
            while (true)
            {
                reader.Comments();
                var kind = reader.Raw;
                if (kind is '#' or '.')
                {
                    reader.Advance(); if (kind == '.') reader.Comments(); CountSelectorUnit(ref units);
                    var name = reader.Identifier(false, false);
                    budget.Reserve(128); atoms = new(kind, name, null, '\0', atoms); valid = true;
                    if (kind == '#') ids++; else classes++;
                }
                else if (kind == '[')
                {
                    reader.Advance(); CountSelectorUnit(ref units);
                    var name = reader.Identifier(); reader.Trivia();
                    var operation = '\0'; string? value = null;
                    if (reader.Raw != ']')
                    {
                        operation = reader.Raw; reader.Advance();
                        if (operation is '~' or '|' or '^' or '$' or '*')
                        {
                            if (reader.Raw != '=') throw budget.Malformed("SvgCssAttributeSelector");
                            reader.Advance();
                        }
                        else if (operation != '=') throw budget.Unsupported("SvgCssSelectorUnsupported");
                        reader.Trivia();
                        value = reader.Raw is '\'' or '"' ? reader.Quoted() : reader.Identifier();
                        reader.Trivia();
                        if (reader.Raw != ']') throw budget.Unsupported("SvgCssSelectorUnsupported");
                    }
                    reader.Expect(']'); budget.Reserve(128);
                    atoms = new('[', name, value, operation, atoms); classes++; valid = true;
                }
                else break;
            }
            if (reader.Raw is ':' or '|') throw budget.Unsupported("SvgCssSelectorUnsupported");
            if (!valid) throw budget.Malformed("SvgCssSelector");
            budget.Reserve(128); left = new(element, atoms, relation, left); depth++;
            var white = reader.Trivia();
            if (reader.Raw is ',' or '{' or '\0') break;
            if (reader.Raw is '>' or '+' or '~')
            { relation = reader.Raw; reader.Advance(); reader.Trivia(); CountSelectorUnit(ref units); }
            else if (white) { relation = ' '; CountSelectorUnit(ref units); }
            else throw budget.Unsupported("SvgCssSelectorUnsupported");
        }
        budget.Reserve(128); return new(left!, new(0, ids, classes, types), depth);
    }
    private void CountSelectorUnit(ref int units)
    {
        budget.Work(1);
        if (units == budget.Options.MaxSelectorSteps) throw budget.Limit("MaxSelectorSteps");
        units++;
    }

    private bool Matches(Selector selector, SvgCssNode node, MatchFrame[] frames)
    {
        var depth = 0; frames[0] = new(selector.Right, node, '\0');
        while (depth >= 0)
        {
            budget.Work(1);
            ref var frame = ref frames[depth];
            var candidate = frame.Next;
            if (candidate is null) { frames[depth--] = default; continue; }
            frame.Next = frame.Search switch { ' ' => candidate.Parent, '~' => candidate.PreviousSibling, _ => null };
            if (!Compound(frame.Step, candidate)) continue;
            var left = frame.Step.Left; if (left is null) return true;
            var relation = frame.Step.Relation;
            var next = relation is ' ' or '>' ? candidate.Parent : candidate.PreviousSibling;
            frames[++depth] = new(left, next, relation);
        }
        return false;
    }
    private bool Compound(Step step, SvgCssNode node)
    {
        budget.Work(1);
        if (step.Element is { } element && !Equal(element, node.Element)) return false;
        for (var atom = step.Atoms; atom is not null; atom = atom.Next)
        {
            budget.Work(1L + atom.Name.Length);
            if (atom.Kind == '#')
            { if (!node.Attributes.TryGetValue("id", out var id) || !Equal(id, atom.Name)) return false; }
            else if (atom.Kind == '.')
            { if (!node.Attributes.TryGetValue("class", out var classes) || !Word(classes, atom.Name)) return false; }
            else
            {
                if (!node.Attributes.TryGetValue(atom.Name, out var value)) return false;
                var sought = atom.Value;
                if (atom.Operator == '\0') continue;
                if (sought is null) throw budget.Malformed("SvgCssAttributeSelector");
                budget.Work(value.Length + sought.Length + 1L);
                var matches = atom.Operator switch
                {
                    '=' => value.Equals(sought, StringComparison.Ordinal),
                    '~' => Word(value, sought),
                    '|' => value.Equals(sought, StringComparison.Ordinal) || value.Length > sought.Length &&
                        value.StartsWith(sought, StringComparison.Ordinal) && value[sought.Length] == '-',
                    '^' => sought.Length != 0 && value.StartsWith(sought, StringComparison.Ordinal),
                    '$' => sought.Length != 0 && value.EndsWith(sought, StringComparison.Ordinal),
                    '*' => sought.Length != 0 && value.Contains(sought, StringComparison.Ordinal),
                    _ => false
                };
                if (!matches) return false;
            }
        }
        return true;
    }
    private bool Equal(string left, string right)
    { budget.Work(left.Length + right.Length + 1L); return left.Equals(right, StringComparison.Ordinal); }
    private bool Word(string list, string sought)
    {
        if (sought.Length == 0) return false;
        foreach (var c in sought) { budget.Work(1); if (CssWhite(c)) return false; }
        var at = 0;
        while (at < list.Length)
        {
            while (at < list.Length && CssWhite(list[at])) { budget.Work(1); at++; }
            var start = at;
            while (at < list.Length && !CssWhite(list[at])) { budget.Work(1); at++; }
            budget.Work(at - start + sought.Length + 1L);
            if (list.AsSpan(start, at - start).SequenceEqual(sought)) return true;
        }
        return false;
    }
    private static bool CssWhite(char value) => value is ' ' or '\t' or '\r' or '\n' or '\f';
}
