namespace PdfLibrary;

internal sealed partial class SvgCssCascade
{
    private void ExpandFont(string value, bool important, long order, ref Declaration? result)
    {
        budget.Work(value.Length + 16L);
        if (value.Equals("initial", StringComparison.OrdinalIgnoreCase) || value.Equals("inherit", StringComparison.OrdinalIgnoreCase))
        {
            var keyword = value.Equals("initial", StringComparison.OrdinalIgnoreCase) ? "initial" : "inherit";
            FontDeclaration("font-style", keyword, important, order, ref result);
            FontDeclaration("font-variant", keyword, important, order, ref result);
            FontDeclaration("font-weight", keyword, important, order, ref result);
            FontDeclaration("font-size", keyword, important, order, ref result);
            FontDeclaration("line-height", keyword, important, order, ref result);
            FontDeclaration("font-family", keyword, important, order, ref result);
            return;
        }
        if (value.Equals("caption", StringComparison.OrdinalIgnoreCase) || value.Equals("icon", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("menu", StringComparison.OrdinalIgnoreCase) || value.Equals("message-box", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("small-caption", StringComparison.OrdinalIgnoreCase) || value.Equals("status-bar", StringComparison.OrdinalIgnoreCase))
            throw budget.Unsupported("SvgCssSystemFont");
        ReadOnlySpan<char> text = value; var position = 0;
        string style = "normal", weight = "normal", height = "normal";
        var styleSet = false; var weightSet = false; var normalCount = 0;
        string? size = null;
        while (position < text.Length)
        {
            var token = FontToken(text, ref position);
            budget.Work(token.Length + 8L);
            if (token.Equals("small-caps", StringComparison.OrdinalIgnoreCase)) throw budget.Unsupported("SvgCssFontVariant");
            if (token.Equals("normal", StringComparison.OrdinalIgnoreCase))
            { normalCount++; if (normalCount + (styleSet ? 1 : 0) + (weightSet ? 1 : 0) > 3) throw budget.Malformed("SvgCssFontShorthand"); continue; }
            if (token.Equals("italic", StringComparison.OrdinalIgnoreCase) || token.Equals("oblique", StringComparison.OrdinalIgnoreCase))
            {
                if (styleSet) throw budget.Malformed("SvgCssFontShorthand");
                style = OwnFontToken(token); styleSet = true; continue;
            }
            if (token.Equals("bold", StringComparison.OrdinalIgnoreCase) || token.Equals("bolder", StringComparison.OrdinalIgnoreCase) ||
                token.Equals("lighter", StringComparison.OrdinalIgnoreCase) ||
                token.Length == 3 && token[0] is >= '1' and <= '9' && token[1] == '0' && token[2] == '0')
            {
                if (weightSet) throw budget.Malformed("SvgCssFontShorthand");
                weight = OwnFontToken(token); weightSet = true; continue;
            }
            if (IsFontSize(token)) { size = OwnFontToken(token); break; }
            throw budget.Unsupported("SvgCssFontShorthand");
        }
        if (size is null) throw budget.Malformed("SvgCssFontShorthand");
        if (normalCount + (styleSet ? 1 : 0) + (weightSet ? 1 : 0) > 3) throw budget.Malformed("SvgCssFontShorthand");
        var separated = FontWhite(text, ref position);
        if (position < text.Length && text[position] == '/')
        {
            budget.Work(1); position++;
            var token = FontToken(text, ref position);
            height = OwnFontToken(token); separated = FontWhite(text, ref position);
        }
        if (!separated || position == text.Length) throw budget.Malformed("SvgCssFontShorthand");
        var familyText = text[position..]; ValidateFontFamilies(familyText);
        var family = OwnFontToken(familyText);
        FontDeclaration("font-style", style, important, order, ref result);
        FontDeclaration("font-variant", "normal", important, order, ref result);
        FontDeclaration("font-weight", weight, important, order, ref result);
        FontDeclaration("font-size", size, important, order, ref result);
        FontDeclaration("line-height", height, important, order, ref result);
        FontDeclaration("font-family", family, important, order, ref result);
    }
    private void FontDeclaration(string name, string value, bool important, long order, ref Declaration? result)
    { budget.Work(1); budget.Reserve(128); result = new(name, value, important, order, result,resourceOrigin); }
    private string OwnFontToken(ReadOnlySpan<char> token)
    { budget.Work(token.Length); budget.Reserve(64L + 2L * token.Length); return new string(token); }
    private bool FontWhite(ReadOnlySpan<char> text, ref int position)
    {
        var prior = position;
        while (position < text.Length && CssWhite(text[position])) { budget.Work(1); position++; }
        return prior != position;
    }
    private ReadOnlySpan<char> FontToken(ReadOnlySpan<char> text, ref int position)
    {
        FontWhite(text, ref position); var first = position;
        while (position < text.Length && !CssWhite(text[position]) && text[position] != '/')
        { budget.Work(1); position++; }
        if (position == first) throw budget.Malformed("SvgCssFontShorthand");
        return text[first..position];
    }
    private bool IsFontSize(ReadOnlySpan<char> token)
    {
        budget.Work(token.Length + 8L);
        if (token.IsEmpty) return false;
        if ((token[0] is >= '0' and <= '9' or '.' or '+') || token.Length > 1 && token[0] == '-' &&
            (token[1] is >= '0' and <= '9' or '.')) return true;
        return token.Equals("xx-small", StringComparison.OrdinalIgnoreCase) || token.Equals("x-small", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("small", StringComparison.OrdinalIgnoreCase) || token.Equals("medium", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("large", StringComparison.OrdinalIgnoreCase) || token.Equals("x-large", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("xx-large", StringComparison.OrdinalIgnoreCase) || token.Equals("larger", StringComparison.OrdinalIgnoreCase) ||
            token.Equals("smaller", StringComparison.OrdinalIgnoreCase);
    }
    private void ValidateFontFamilies(ReadOnlySpan<char> text)
    {
        var reader = new CssReader(text, budget);
        while (true)
        {
            reader.Trivia();
            if (reader.Raw is '\'' or '"') _ = reader.Quoted();
            else
            {
                while (true)
                {
                    var word = reader.Identifier();
                    budget.Work(word.Length + 1L);
                    if (word.Equals("inherit", StringComparison.OrdinalIgnoreCase) || word.Equals("initial", StringComparison.OrdinalIgnoreCase))
                        throw budget.Malformed("SvgCssFontFamily");
                    var white = reader.Trivia();
                    if (reader.Raw is ',' or '\0') break;
                    if (!white || !reader.NameStart) throw budget.Malformed("SvgCssFontFamily");
                }
            }
            if (reader.End) return;
            reader.Expect(','); if (reader.End) throw budget.Malformed("SvgCssFontFamily");
        }
    }
}
