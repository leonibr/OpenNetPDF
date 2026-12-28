namespace OpenNetPdf;

internal sealed partial class SvgCssCascade
{
    private ref struct CssReader(ReadOnlySpan<char> text, SvgImportBudget budget)
    {
        private readonly ReadOnlySpan<char> text = text;
        private readonly SvgImportBudget budget = budget;
        private int position;
        internal int Position=>position;
        internal string Url()
        {
            Trivia();if(Raw is '\'' or '"')return Quoted();
            budget.Reserve(64L+2L*(text.Length-position));var result=new char[text.Length-position];int count=0;
            try
            {
                while(position<text.Length&&Raw!=')'&&!CssWhite(Raw))
                {if(count>=budget.Options.MaxTokenCharacters)throw budget.Limit("MaxTokenCharacters");if(Raw=='\\')Put(result,ref count,Escape(false));else{if(Raw is '(' or '\'' or '"'||Raw<32)throw budget.Malformed("SvgCssUrl");result[count++]=Raw;Advance();}}
                if(count==0)throw budget.Malformed("SvgCssUrl");budget.Reserve(64L+2L*count);return new string(result,0,count);
            }
            finally{budget.Release(64L+2L*result.Length);}
        }
        internal char Raw => position < text.Length ? text[position] : '\0';
        internal bool NameStart => Start(Raw) || Raw is '-' or '\\';
        private static bool Start(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_' || c >= 128;
        private static bool NameChar(char c) => Start(c) || c is '-' or >= '0' and <= '9';
        private static int Hex(char c) => c is >= '0' and <= '9' ? c - '0' :
            c is >= 'a' and <= 'f' ? c - 'a' + 10 : c is >= 'A' and <= 'F' ? c - 'A' + 10 : -1;
        internal void Advance() { budget.Work(1); if (position < text.Length) position++; }
        private bool Comment => position + 1 < text.Length && text[position] == '/' && text[position + 1] == '*';
        private void SkipComment()
        {
            Advance(); Advance();
            while (position + 1 < text.Length)
            {
                if (text[position] == '*' && text[position + 1] == '/') { Advance(); Advance(); return; }
                Advance();
            }
            throw budget.Malformed("SvgCssComment");
        }
        internal void Comments() { while (Comment) SkipComment(); }
        internal bool Trivia()
        {
            var white = false;
            while (position < text.Length)
            {
                if (CssWhite(Raw)) { white = true; Advance(); }
                else if (Comment) SkipComment();
                else break;
            }
            return white;
        }
        internal bool End { get { Trivia(); return position == text.Length; } }
        internal bool At(char value) { Trivia(); return Raw == value; }
        internal bool Take(char value)
        { Trivia(); if (Raw != value || position == text.Length) return false; Advance(); return true; }
        internal void Expect(char value)
        { if (!Take(value)) throw budget.Malformed("SvgCssSyntax"); }
        internal void DocumentTrivia()
        {
            while (true)
            {
                Trivia();
                if (text[position..].StartsWith("<!--")) { budget.Work(4); position += 4; }
                else if (text[position..].StartsWith("-->")) { budget.Work(3); position += 3; }
                else return;
            }
        }
        private int Escape(bool quoted)
        {
            Advance();
            if (position == text.Length) throw budget.Malformed("SvgCssEscape");
            if (Raw is '\r' or '\n' or '\f')
            {
                if (!quoted) throw budget.Malformed("SvgCssEscape");
                var cr = Raw == '\r'; Advance(); if (cr && Raw == '\n') Advance(); return -1;
            }
            var hex = Hex(Raw);
            if (hex < 0)
            {
                var ch = Raw; Advance();
                if (char.IsHighSurrogate(ch) && char.IsLowSurrogate(Raw))
                { var result = char.ConvertToUtf32(ch, Raw); Advance(); return result; }
                return ch == 0 || char.IsSurrogate(ch) ? 0xfffd : ch;
            }
            var code = 0; var digits = 0;
            while (position < text.Length && digits < 6 && (hex = Hex(Raw)) >= 0)
            { code = code * 16 + hex; digits++; Advance(); }
            if (CssWhite(Raw)) { var cr = Raw == '\r'; Advance(); if (cr && Raw == '\n') Advance(); }
            return code == 0 || code > 0x10ffff || code is >= 0xd800 and <= 0xdfff ? 0xfffd : code;
        }
        private static void Put(char[] buffer, ref int count, int code)
        {
            if (code < 0) return;
            if (code <= 0xffff) buffer[count++] = (char)code;
            else
            { code -= 0x10000; buffer[count++] = (char)(0xd800 + (code >> 10)); buffer[count++] = (char)(0xdc00 + (code & 1023)); }
        }
        internal string Identifier(bool lower = false, bool trivia = true)
        {
            if (trivia) Trivia();
            if (!NameStart) throw budget.Malformed("SvgCssIdentifier");
            var begin = position;
            var capacity = Math.Min(text.Length - position, budget.Options.MaxTokenCharacters + 2);
            var scratch = 64L + 2L * capacity; budget.Reserve(scratch);
            char[]? buffer = null;
            try
            {
                buffer = new char[capacity]; var count = 0;
                if (Raw == '-') { buffer[count++] = '-'; Advance(); if (!NameStart) throw budget.Malformed("SvgCssIdentifier"); }
                while (position < text.Length && (NameChar(Raw) || Raw == '\\'))
                {
                    if (position - begin >= budget.Options.MaxTokenCharacters) throw budget.Limit("MaxTokenCharacters");
                    if (Raw == '\\') Put(buffer, ref count, Escape(false));
                    else { buffer[count++] = Raw; Advance(); }
                    if (count > budget.Options.MaxTokenCharacters || position - begin > budget.Options.MaxTokenCharacters)
                        throw budget.Limit("MaxTokenCharacters");
                }
                budget.Work(count);
                if (lower) for (var i = 0; i < count; i++)
                    if (buffer[i] is >= 'A' and <= 'Z') buffer[i] = (char)(buffer[i] + 32);
                budget.Reserve(64L + 2L * count); return new string(buffer, 0, count);
            }
            finally { if (buffer is not null) System.Array.Clear(buffer); buffer = null; budget.Release(scratch); }
        }
        internal string Quoted()
        {
            Trivia(); var quote = Raw;
            if (quote is not ('\'' or '"')) throw budget.Malformed("SvgCssString");
            var begin = position; Advance();
            var capacity = Math.Min(text.Length - position, budget.Options.MaxTokenCharacters + 2);
            var scratch = 64L + 2L * capacity; budget.Reserve(scratch);
            char[]? buffer = null;
            try
            {
                buffer = new char[capacity]; var count = 0;
                while (position < text.Length && Raw != quote)
                {
                    if (position - begin >= budget.Options.MaxTokenCharacters) throw budget.Limit("MaxTokenCharacters");
                    if (Raw == '\\') Put(buffer, ref count, Escape(true));
                    else
                    {
                        if (Raw is '\r' or '\n' or '\f') throw budget.Malformed("SvgCssString");
                        buffer[count++] = Raw; Advance();
                    }
                }
                if (position == text.Length) throw budget.Malformed("SvgCssString");
                if (position - begin > budget.Options.MaxTokenCharacters || count > budget.Options.MaxTokenCharacters)
                    throw budget.Limit("MaxTokenCharacters");
                Advance(); budget.Work(count); budget.Reserve(64L + 2L * count);
                return new string(buffer, 0, count);
            }
            finally { if (buffer is not null) System.Array.Clear(buffer); buffer = null; budget.Release(scratch); }
        }
        private void ScanString()
        {
            var quote = Raw; Advance();
            while (position < text.Length && Raw != quote)
            {
                if (Raw == '\\') _ = Escape(true);
                else { if (Raw is '\r' or '\n' or '\f') throw budget.Malformed("SvgCssString"); Advance(); }
            }
            if (position == text.Length) throw budget.Malformed("SvgCssString");
            Advance();
        }
        internal (string Value, bool Important) Value(string property)
        {
            Trivia(); var begin = position; var bang = -1; var depth = 0;
            Span<char> stack = stackalloc char[64];
            while (position < text.Length)
            {
                if (position - begin > budget.Options.MaxTokenCharacters) throw budget.Limit("MaxTokenCharacters");
                if (Comment) { SkipComment(); continue; }
                if (Raw is '\'' or '"') { ScanString(); continue; }
                if (Raw == '\\') { _ = Escape(false); continue; }
                if (depth == 0 && Raw is ';' or '}') break;
                if (Raw is '(' or '[')
                {
                    if (depth == Math.Min(64, budget.Options.MaxDepth)) throw budget.Limit("MaxDepth");
                    stack[depth++] = Raw; Advance(); continue;
                }
                if (Raw is ')' or ']')
                {
                    if (depth == 0 || stack[--depth] != (Raw == ')' ? '(' : '[')) throw budget.Malformed("SvgCssValue");
                    Advance(); continue;
                }
                if (Raw is '{' or '@') throw budget.Unsupported("SvgCssAtRule");
                if (Raw == '!' && depth == 0)
                { if (bang >= 0) throw budget.Malformed("SvgCssImportant"); bang = position; }
                Advance();
            }
            if (depth != 0) throw budget.Malformed("SvgCssValue");
            if (position - begin > budget.Options.MaxTokenCharacters) throw budget.Limit("MaxTokenCharacters");
            if (bang >= 0)
            {
                var suffix = new CssReader(text[(bang + 1)..position], budget);
                if (suffix.Identifier(true) != "important" || !suffix.End) throw budget.Malformed("SvgCssImportant");
            }
            return (CookValue(text[begin..(bang < 0 ? position : bang)], property), bang >= 0);
        }
        private string CookValue(ReadOnlySpan<char> value, string property)
        {
            var scratch = 128L + 4L * value.Length; budget.Reserve(scratch);
            char[]? output = null;
            try
            {
                output = new char[checked(value.Length * 2)]; var count = 0;
                var scan = new CssReader(value, budget);
                while (scan.position < value.Length)
                {
                    if (scan.Comment) { scan.SkipComment(); output[count++] = ' '; continue; }
                    if (scan.Raw is '\'' or '"')
                    {
                        var first = scan.position; scan.ScanString();
                        var length = scan.position - first; budget.Work(length);
                        value.Slice(first, length).CopyTo(output.AsSpan(count)); count += length; continue;
                    }
                    if (scan.Raw == '\\')
                    {
                        var code = scan.Escape(false);
                        if (code <= 0xffff && !NameChar((char)code)) throw budget.Unsupported("SvgCssEscapeValue");
                        Put(output, ref count, code); continue;
                    }
                    output[count++] = scan.Raw; scan.Advance();
                }
                var firstValue = 0; var endValue = count;
                while (firstValue < endValue && CssWhite(output[firstValue])) { budget.Work(1); firstValue++; }
                while (endValue > firstValue && CssWhite(output[endValue - 1])) { budget.Work(1); endValue--; }
                if (firstValue == endValue) throw budget.Malformed("SvgCssEmptyValue");
                var cooked = output.AsSpan(firstValue, endValue - firstValue);
                RejectFunctions(cooked);
                budget.Work(cooked.Length); budget.Reserve(64L + 2L * cooked.Length);
                return new string(cooked);
            }
            finally { if (output is not null) System.Array.Clear(output); output = null; budget.Release(scratch); }
        }
        private void RejectFunctions(ReadOnlySpan<char> value)
        {
            var scan = new CssReader(value, budget);
            while (scan.position < value.Length)
            {
                if (scan.Raw is '\'' or '"') { scan.ScanString(); continue; }
                if (!scan.NameStart) { scan.Advance(); continue; }
                var start = scan.position;
                while (NameChar(scan.Raw)) scan.Advance();
                if (scan.position == start) throw budget.Unsupported("SvgCssEscapeValue");
                var name = value[start..scan.position];
                budget.Work(6L * name.Length + 8);
                if (scan.Raw == '(' && (name.Equals("calc", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("var", StringComparison.OrdinalIgnoreCase) || name.Equals("env", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals("expression", StringComparison.OrdinalIgnoreCase) || name.Equals("icc-color", StringComparison.OrdinalIgnoreCase)))
                    throw budget.Unsupported("SvgCssFunction");
            }
        }
    }
}
