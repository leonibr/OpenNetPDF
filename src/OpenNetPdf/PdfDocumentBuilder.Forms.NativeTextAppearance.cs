namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Only the variable region is replaced. Graphics-only decoration remains
    // byte-for-byte, and the caller retains/merges its admitted local resources.
    private byte[] RewriteFormNativeTextAppearance(FormAppearanceCandidate c, Page page,
        CopiedPdfObject appearance, byte[] variable, CancellationToken token, Action<int>? variableOffset = null)
    {
        using var borrowed = PatternOperation.Borrow(this, c.Operation.Name, c.Work, c.Reserve, c.Release, c.Operation.Check);
        using var context = new ContentInventoryContext(this, borrowed, page, token);
        byte[] program = DecodeContentInventoryStream(context, appearance);
        using var tokens = new ContentInventoryTokens(context, program);
        var operands = new List<CopiedPdfValue>(); context.Storage(128);
        int operandStart = 0, graphics = 0, marked = 0, variableDepth = 0;
        int start = -1, end = -1, entryGraphics = 0;
        bool insideText = false, path = false;
        while (true)
        {
            c.Node(); var tokenValue = tokens.Next();
            if (tokenValue.Text.Length == 0) break;
            if (tokens.IsValue(tokenValue))
            {
                if (operands.Count == 0) operandStart = checked((int)tokenValue.Offset);
                if (operands.Count >= 6) throw c.Malformed();
                context.Grow(operands, operands.Count + 1); operands.Add(tokens.Read(tokenValue));
                continue;
            }
            context.Command(); string op = tokenValue.Text;
            int expected = op switch
            {
                "q" or "Q" or "h" or "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*"
                    or "n" or "W" or "W*" or "BT" or "ET" or "T*" or "EMC" => 0,
                "w" or "J" or "j" or "M" or "i" or "ri" or "G" or "g" or "Tc" or "Tw" or "Tz" or "TL"
                    or "Tr" or "Ts" or "Tj" or "TJ" or "'" or "BMC" or "gs" or "Do" or "sh" => 1,
                "d" or "m" or "l" or "Tf" or "Td" or "TD" or "BDC" => 2,
                "RG" or "rg" or "\"" => 3,
                "K" or "k" or "v" or "y" or "re" => 4,
                "c" or "cm" or "Tm" => 6,
                _ => -1
            };
            if (expected < 0) throw c.Unsupported();
            if (operands.Count != expected) throw c.Malformed();
            switch (op)
            {
                case "w": case "J": case "j": case "M": case "i": case "G": case "g":
                case "Tc": case "Tw": case "Tz": case "TL": case "Tr": case "Ts":
                case "m": case "l": case "Td": case "TD": case "RG": case "rg":
                case "K": case "k": case "v": case "y": case "re": case "c": case "cm": case "Tm":
                    foreach (var operand in operands) RequireNumber(operand);
                    break;
                case "Tf":
                    if (operands[0].Kind != CopiedPdfKind.Name) throw c.Malformed(); RequireNumber(operands[1]); break;
                case "Tj": case "'":
                    if (operands[0].Kind != CopiedPdfKind.String) throw c.Malformed(); break;
                case "\"":
                    RequireNumber(operands[0]); RequireNumber(operands[1]); if (operands[2].Kind != CopiedPdfKind.String) throw c.Malformed(); break;
                case "TJ":
                    if (operands[0].Kind != CopiedPdfKind.Array) throw c.Malformed();
                    foreach (var operand in operands[0].Items) { c.Node(); if (operand.Kind != CopiedPdfKind.String) RequireNumber(operand); }
                    break;
                case "d":
                    if (operands[0].Kind != CopiedPdfKind.Array) throw c.Malformed();
                    foreach (var operand in operands[0].Items) RequireNumber(operand);
                    RequireNumber(operands[1]); break;
                case "ri": case "gs": case "Do": case "sh":
                    if (operands[0].Kind != CopiedPdfKind.Name) throw c.Malformed(); break;
            }
            bool withinVariable = variableDepth != 0;
            if (op == "BMC")
            {
                if (operands[0].Kind != CopiedPdfKind.Name) throw c.Malformed();
                if (!operands[0].Bytes.AsSpan().SequenceEqual("Tx"u8) || marked != 0 || start >= 0 || insideText || path)
                    throw c.Unsupported();
                start = operandStart; marked++; variableDepth = marked; entryGraphics = graphics;
            }
            else if (op == "BDC")
            {
                if (!withinVariable || insideText || path || operands[0].Kind != CopiedPdfKind.Name
                    || !operands[0].Bytes.AsSpan().SequenceEqual("Span"u8) || operands[1].Kind != CopiedPdfKind.Dictionary
                    || operands[1].Entries.Length != 1 || !operands[1].Entries[0].Name.AsSpan().SequenceEqual("ActualText"u8)
                    || operands[1].Entries[0].Value.Kind != CopiedPdfKind.String) throw c.Unsupported();
                RequireCapacity(options.MaxFormDepth, ++marked, "MaxFormDepth", c.Operation.Name);
            }
            else if (op == "EMC")
            {
                if (marked == 0 || variableDepth == 0) throw c.Malformed();
                if (insideText || path) throw c.Unsupported();
                if (marked == variableDepth)
                {
                    if (graphics != entryGraphics) throw c.Unsupported();
                    end = tokens.Position; variableDepth = 0;
                }
                marked--;
            }
            else if (op == "q")
            {
                if (path) throw c.Unsupported();
                RequireCapacity(options.MaxGraphicsStateDepth, ++graphics, "MaxGraphicsStateDepth", c.Operation.Name);
            }
            else if (op == "Q")
            {
                if (graphics == 0) throw c.Malformed();
                if (path) throw c.Unsupported(); graphics--;
                if (withinVariable && graphics < entryGraphics) throw c.Unsupported();
            }
            else if (op == "BT")
            { if (insideText) throw c.Malformed(); if (!withinVariable) throw c.Unsupported(); insideText = true; }
            else if (op == "ET")
            { if (!insideText) throw c.Malformed(); insideText = false; }
            else if (op is "m" or "re") path = true;
            else if (op is "l" or "c" or "v" or "y" or "h")
            { if (!path) throw c.Malformed(); }
            else if (op is "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*" or "n") path = false;
            else if (op is "W" or "W*") { if (!path) throw c.Malformed(); if (!withinVariable) throw c.Unsupported(); }
            else if (op is "cm" or "gs" or "Do" or "sh")
            {
                // No guessed classification of external Form artwork or inherited
                // CTM/transparency. A caller can explicitly choose canonical AP.
                if (!withinVariable) throw c.Unsupported();
            }
            else if (op is "Tj" or "TJ" or "'" or "\"" or "Tf" or "Tm" or "Td" or "TD" or "T*"
                or "Tc" or "Tw" or "Tz" or "TL" or "Tr" or "Ts")
            { if (!withinVariable || !insideText) throw c.Unsupported(); }
            if (withinVariable && op is not ("q" or "Q" or "EMC") && graphics <= entryGraphics)
                throw c.Unsupported(); // Replaced text cannot leak state into retained decoration.
            operands.Clear();
        }
        if (operands.Count != 0 || graphics != 0 || marked != 0 || insideText || path) throw c.Malformed();
        // The no-Tx case reaches here only after proving that every operator is
        // decoration-only. Appending does not leave any old text behind it.
        if (start < 0) { start = program.Length; end = start; }
        if (end < start) throw c.Malformed();
        long length = checked((long)start + 1 + variable.Length + 1 + program.Length - end);
        RequireCapacity(options.MaxContentBytesPerStream, length, "MaxContentBytesPerStream", c.Operation.Name);
        if (length > Array.MaxLength) throw ContentLimit("MaxFormAppearanceBytes", c.Operation.Name);
        c.Appearance(length); var result = c.Array<byte>((int)length, 1); int output = 0;
        Copy(program, 0, start); result[output++] = (byte)'\n';
        variableOffset?.Invoke(output); Copy(variable, 0, variable.Length); result[output++] = (byte)'\n';
        Copy(program, end, program.Length - end); c.Operation.Check(); return result;

        void Copy(byte[] source, int offset, int count)
        {
            for (int at = 0; at < count; at += 1024)
            { int n = Math.Min(1024, count - at); c.Work(n); source.AsSpan(offset + at, n).CopyTo(result.AsSpan(output, n)); output += n; }
        }
        void RequireNumber(CopiedPdfValue value)
        {
            c.Node(); if (value.Kind != CopiedPdfKind.Number || !double.IsFinite(value.Integer is { } integer ? integer : value.Real)) throw c.Malformed();
        }
    }
}
