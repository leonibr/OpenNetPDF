using System.Text;

namespace OpenNetPdf;

// This object belongs to one bounded import. It computes specified winners;
// inheritance, initial values and instance-tree paint application belong to XML.
internal sealed partial class SvgCssCascade
{
    private readonly SvgImportBudget budget;
    private Rule? rules;
    private int ruleCount, maximumSteps;
    private long declarationOrder;
    private Dictionary<SvgCssNode, Declaration?>? inline;
    private int inlineCapacity;
    private long inlineStorage;

    private readonly string? documentOrigin;
    private string? resourceOrigin;
    internal SvgCssCascade(SvgImportBudget budget,string? origin=null)
    { this.budget = budget; documentOrigin=resourceOrigin=origin;budget.Reserve(256); }

    internal static bool Property(string name) => name is
        "color" or "fill" or "fill-opacity" or "fill-rule" or "stroke" or "stroke-opacity" or
        "stroke-width" or "stroke-linecap" or "stroke-linejoin" or "stroke-miterlimit" or
        "stroke-dasharray" or "stroke-dashoffset" or "opacity" or "display" or "visibility" or
        "overflow" or "clip-rule" or "clip-path" or "clip" or "mask" or "marker-start" or
        "marker-mid" or "marker-end" or "stop-color" or "stop-opacity" or "color-interpolation" or
        "color-rendering" or "shape-rendering" or "text-rendering" or "image-rendering" or
        "font-family" or "font-style" or "font-weight" or "font-size" or "font-variant" or
        "font-stretch" or "font-size-adjust" or "text-anchor" or "text-decoration" or
        "letter-spacing" or "word-spacing" or "direction" or "unicode-bidi" or
        "dominant-baseline" or "alignment-baseline" or "baseline-shift" or
        "glyph-orientation-horizontal" or "glyph-orientation-vertical" or "writing-mode" or
        "kerning" or "enable-background" or "line-height";

    private readonly record struct Specificity(int Inline, int Id, int Class, int Type)
    {
        internal int Compare(Specificity other)
        {
            var result = Inline.CompareTo(other.Inline); if (result != 0) return result;
            result = Id.CompareTo(other.Id); if (result != 0) return result;
            result = Class.CompareTo(other.Class); return result != 0 ? result : Type.CompareTo(other.Type);
        }
    }
    private sealed class Declaration(string name,string value,bool important,long order,Declaration? next,string? origin)
    {internal readonly string Name=name;internal string Value=value;internal readonly bool Important=important;internal readonly long Order=order;internal readonly Declaration? Next=next;internal readonly string? Origin=origin;internal bool Prepared;}
    private sealed record Rule(Selector Selector, Declaration? Declarations, Rule? Next);
    private sealed record SelectorLink(Selector Value, SelectorLink? Next);
    private readonly record struct Winner(string Value, bool Important, Specificity Specificity, long Order);

    internal void AddStylesheet(string text,string? origin=null)
    {
        resourceOrigin=origin;
        AdmitText(text); var reader = new CssReader(text, budget);
        while (!reader.End)
        {
            reader.DocumentTrivia(); if (reader.End) break;
            if (reader.At('@')) throw budget.Unsupported("SvgCssAtRule");
            SelectorLink? selectors = null; long linksStorage = 0;
            try
            {
                while (true)
                {
                    if (ruleCount == budget.Options.MaxCssRules) throw budget.Limit("MaxCssRules");
                    budget.CssRule();var selector = ReadSelector(ref reader); ruleCount++;
                    budget.Reserve(64); linksStorage += 64;
                    selectors = new(selector, selectors);
                    if (!reader.Take(',')) break;
                }
                reader.Expect('{');
                var declarations = ReadDeclarations(ref reader, true);
                for (var item = selectors; item is not null; item = item.Next)
                {
                    budget.Work(1); budget.Reserve(96);
                    rules = new(item.Value, declarations, rules);
                    maximumSteps = Math.Max(maximumSteps, item.Value.Depth);
                }
            }
            finally { selectors = null; budget.Release(linksStorage); }
        }
    }

    internal void ValidateNode(SvgCssNode node) => _ = Inline(node);

    internal Dictionary<string, string> Resolve(SvgCssNode node)
    {
        budget.Check();
        // At most the fixed vocabulary can add winners to authored attributes.
        var capacity = checked(node.Attributes.Count + 64);
        var dictionaryStorage = 256L + 128L * capacity;
        var framesStorage = 64L + 64L * (maximumSteps + 1);
        budget.Reserve(dictionaryStorage);
        Dictionary<string, string>? result = null;
        try
        {
            result = new(capacity, StringComparer.Ordinal);
            foreach (var pair in node.Attributes)
            {
                budget.Work(1L + pair.Key.Length);
                result.Add(pair.Key, pair.Value);
            }
            budget.Reserve(dictionaryStorage);
            Dictionary<string, Winner>? winners = null;
            MatchFrame[]? frames = null; var frameReserved = false;
            try
            {
                winners = new(capacity, StringComparer.Ordinal);
                foreach (var pair in node.Attributes)
                {
                    budget.Work(1L + pair.Key.Length);
                    if (Property(pair.Key)) winners.Add(pair.Key, new(pair.Value, false, default, 0));
                }
                budget.Reserve(framesStorage); frameReserved = true;
                frames = new MatchFrame[maximumSteps + 1];
                for (var rule = rules; rule is not null; rule = rule.Next)
                {
                    budget.Work(1);
                    if (Matches(rule.Selector, node, frames))
                        Apply(rule.Declarations, rule.Selector.Specificity, winners);
                }
                Apply(Inline(node), new(1, 0, 0, 0), winners);
                foreach (var pair in winners)
                { budget.Work(1L + pair.Key.Length); result[pair.Key] = pair.Value.Value; }
                return result;
            }
            finally
            {
                winners?.Clear(); winners = null;
                if (frames is not null) System.Array.Clear(frames);
                frames = null;
                if (frameReserved) budget.Release(framesStorage);
                budget.Release(dictionaryStorage);
            }
        }
        catch { result?.Clear(); result = null; budget.Release(dictionaryStorage); throw; }
    }

    private void Apply(Declaration? declarations, Specificity specificity, Dictionary<string, Winner> winners)
    {
        for (var item = declarations; item is not null; item = item.Next)
        {
            budget.Work(8L + item.Name.Length);
            if (winners.TryGetValue(item.Name, out var old))
            {
                if (old.Important != item.Important) { if (old.Important) continue; }
                else
                {
                    var comparison = specificity.Compare(old.Specificity);
                    if (comparison < 0 || comparison == 0 && item.Order <= old.Order) continue;
                }
            }
            winners[item.Name] = new(item.Value, item.Important, specificity, item.Order);
        }
    }
    private Declaration? Inline(SvgCssNode node)
    {
        budget.Work(1);
        if (inline is not null && inline.TryGetValue(node, out var cached)) return cached;
        Declaration? result = null;
        if (node.Attributes.TryGetValue("style", out var text))
        {
            resourceOrigin=documentOrigin;
            AdmitText(text); var reader = new CssReader(text, budget);
            result = ReadDeclarations(ref reader, false);
        }
        if (inline is null || inline.Count == inlineCapacity)
        {
            var next = inlineCapacity == 0 ? 4 : checked(inlineCapacity * 2);
            if (next > budget.Options.MaxNodes) next = budget.Options.MaxNodes;
            if (inlineCapacity >= next) throw budget.Limit("MaxNodes");
            var bytes = 256L + 128L * next; budget.Reserve(bytes);
            Dictionary<SvgCssNode, Declaration?>? replacement = null;
            try
            {
                replacement = new(next);
                if (inline is not null)
                    foreach (var pair in inline) { budget.Work(1); replacement.Add(pair.Key, pair.Value); }
            }
            catch { replacement?.Clear(); budget.Release(bytes); throw; }
            var retired = inline; inline = replacement; retired?.Clear(); retired = null;
            budget.Release(inlineStorage); inlineStorage = bytes; inlineCapacity = next;
        }
        budget.Work(1); inline.Add(node, result); return result;
    }
    private void AdmitText(string text)
    {
        budget.Work(text.Length + 1L);
        var bytes = Encoding.UTF8.GetByteCount(text);
        budget.CssBytes(bytes);
    }
    private Declaration? ReadDeclarations(ref CssReader reader, bool block)
    {
        Declaration? result = null;
        while (!reader.End)
        {
            if (block && reader.Take('}')) return result;
            if (reader.Take(';')) continue;
            if (reader.At('@')) throw budget.Unsupported("SvgCssAtRule");
            var property = reader.Identifier(true);
            if (!Property(property) && property != "font") throw budget.Unsupported("SvgCssProperty");
            reader.Expect(':');
            var (value, important) = reader.Value(property);
            budget.Work(1); var order = ++declarationOrder;
            if (property == "font") ExpandFont(value, important, order, ref result);
            else
            {
                if (property == "font-variant" && !value.Equals("normal", StringComparison.OrdinalIgnoreCase) &&
                    !value.Equals("initial", StringComparison.OrdinalIgnoreCase) && !value.Equals("inherit", StringComparison.OrdinalIgnoreCase))
                    throw budget.Unsupported("SvgCssFontVariant");
                budget.Reserve(128); result = new(property, value, important, order, result,resourceOrigin);
            }
            if (reader.Take(';')) continue;
            if (block && reader.Take('}')) return result;
            if (!block && reader.End) return result;
            throw budget.Malformed("SvgCssDeclaration");
        }
        if (block) throw budget.Malformed("SvgCssUnclosedRule");
        return result;
    }
}
