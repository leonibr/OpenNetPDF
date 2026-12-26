namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct EditTextMatrix(double A, double B, double C, double D, double E, double F)
    {
        internal static EditTextMatrix Identity => new(1, 0, 0, 1, 0, 0);
        internal EditTextMatrix Translate(double x, double y) => this with
        { E = E + A * x + C * y, F = F + B * x + D * y };
    }
    private readonly record struct EditTextState(CopiedPdfValue? Font, double Size = 0, double Character = 0,
        double Word = 0, double Scale = 1, int Rendering = 0, double Leading = 0,
        EditTextMatrix Matrix = default, EditTextMatrix LineMatrix = default);
    private sealed record RootTextRewrite(byte[] Program, int Start, int End, string Show);
    private sealed class EditingFontScope(CopiedPdfValue identity, ContentEditFontData data, IDisposable coverage,
        ContentInventoryContext context) : IDisposable
    {
        internal readonly CopiedPdfValue Identity = identity;
        internal readonly ContentEditFontData Data = data;
        public void Dispose()
        { try { coverage.Dispose(); } finally { Data.Dispose(); context.Storage(-256); } }
    }

    private RootTextRewrite? RewriteCopiedRootText(ContentInventoryContext context, CopiedPdfPage copied,
        int? selectedOrdinal, string replacement, int initialOrdinal, out EditTextState finalState,
        EditTextState? inherited = null, bool inheritedAssociation = false, int? stopBeforeOrdinal = null, bool stateOnly = false,
        int? selectedStructureMcid = null)
    {
        byte[] program = ReadContentInventoryProgram(context, copied.Contents);
        using var tokens = new ContentInventoryTokens(context, program);
        var operands = new List<CopiedPdfValue>(); var graphics = new List<EditTextState>(); var marked = new List<ContentMarkedScope>();
        var fonts = new List<EditingFontScope>();
        context.Storage(512); var state = inherited ?? new EditTextState(null, Scale: 1,
            Matrix: EditTextMatrix.Identity, LineMatrix: EditTextMatrix.Identity);
        int ordinal = initialOrdinal, operandStart = -1;
        RootTextRewrite? rewrite = null;
        try
        {
            while (true)
            {
                var token = tokens.Next(); if (token.Text.Length == 0) break;
                if (tokens.IsValue(token))
                {
                    if (operandStart < 0) operandStart = checked((int)token.Offset);
                    context.Grow(operands, operands.Count + 1); operands.Add(tokens.Read(token)); continue;
                }
                context.Command(); int current = ordinal++;
                if (current == stopBeforeOrdinal) { finalState = state; return null; }
                switch (token.Text)
                {
                    case "m": case "l": case "c": case "v": case "y": case "h":
                    case "s": case "b": case "b*": context.Segment(); break;
                    case "re": context.Segment(5); break;
                    case "q": Arity(0); context.Grow(graphics, graphics.Count + 1); graphics.Add(state); break;
                    case "Q":
                        Arity(0); if (graphics.Count == 0) throw context.Malformed();
                        state = graphics[^1] with { Matrix = state.Matrix, LineMatrix = state.LineMatrix };
                        graphics.RemoveAt(graphics.Count - 1); break;
                    case "BT": Arity(0); state = state with { Matrix = EditTextMatrix.Identity, LineMatrix = EditTextMatrix.Identity }; break;
                    case "Tm":
                        Arity(6); var matrix = new EditTextMatrix(Number(0), Number(1), Number(2), Number(3), Number(4), Number(5));
                        state = state with { Matrix = matrix, LineMatrix = matrix }; break;
                    case "TL": Arity(1); state = state with { Leading = Number(0) }; break;
                    case "Td": case "TD":
                        Arity(2); var moved = state.LineMatrix.Translate(Number(0), Number(1));
                        state = state with { Matrix = moved, LineMatrix = moved,
                            Leading = token.Text == "TD" ? -Number(1) : state.Leading }; break;
                    case "T*": Arity(0); NextLine(); break;
                    case "Tf":
                        Arity(2); if (operands[0].Kind != CopiedPdfKind.Name) throw context.Malformed();
                        state = state with { Font = ContentInventoryResource(context, copied.Resources, "Font", operands[0].Bytes), Size = Number(1) }; break;
                    case "Tc": Arity(1); state = state with { Character = Number(0) }; break;
                    case "Tw": Arity(1); state = state with { Word = Number(0) }; break;
                    case "Tz": Arity(1); state = state with { Scale = Number(0) / 100 }; break;
                    case "Tr": Arity(1); state = state with { Rendering = checked((int)Number(0)) }; break;
                    case "BMC": case "BDC":
                    {
                        Arity(token.Text == "BDC" ? 2 : 1);
                        if (operands[0].Kind != CopiedPdfKind.Name) throw context.Malformed();
                        int? mcid = null; bool actualText = false;
                        if (operands.Count == 2)
                        {
                            var properties = operands[1];
                            if (properties.Kind == CopiedPdfKind.Name) properties = ContentInventoryResource(context, copied.Resources, "Properties", properties.Bytes);
                            var dictionary = CopiedDereference(properties, context.Work);
                            if (dictionary.Kind != CopiedPdfKind.Dictionary) throw context.Malformed();
                            actualText = ContentInventoryField(context, dictionary, "ActualText") is not null;
                            if (ContentInventoryField(context, dictionary, "MCID") is { } rawMcid)
                            {
                                var value = CopiedDereference(rawMcid, context.Work);
                                if (value.Kind != CopiedPdfKind.Number || value.Integer is not { } id || id < 0 || id > int.MaxValue)
                                    throw context.Malformed();
                                mcid = (int)id;
                            }
                        }
                        context.Grow(marked, marked.Count + 1); marked.Add(new(mcid, actualText)); break;
                    }
                    case "EMC": Arity(0); if (marked.Count == 0) throw context.Malformed(); marked.RemoveAt(marked.Count - 1); break;
                    case "\"": Arity(3); state = state with { Word = Number(0), Character = Number(1) }; goto case "Tj";
                    case "Tj": case "TJ": case "'":
                    {
                        if (token.Text is "'" or "\"") NextLine();
                        // At a Form call (outside BT), only the inherited text
                        // parameters matter. Its own BT resets both matrices.
                        // Avoid demanding editable glyph metrics for unrelated
                        // earlier shows while reading that incoming state.
                        if (stateOnly) break;
                        if (state.Font is null) throw context.Unsupported();
                        var font = Font(state.Font);
                        var sequence = operands[^1];
                        if (current == selectedOrdinal)
                        {
                            if (state.Font is null || state.Rendering >= 4) throw context.Unsupported();
                            int mcidScopes = 0; int? activeMcid = null; bool activeActualText = false;
                            foreach (var marker in marked)
                            {
                                context.Work();
                                if (marker.Mcid is { } value) { activeMcid = value; mcidScopes++; }
                                activeActualText |= marker.ActualText;
                            }
                            bool unsupportedAssociation = inheritedAssociation;
                            if (selectedStructureMcid is { } expectedMcid)
                                unsupportedAssociation |= activeActualText || mcidScopes != 1 || activeMcid != expectedMcid;
                            else
                                unsupportedAssociation |= activeActualText || mcidScopes != 0;
                            if (unsupportedAssociation)
                            { context.SelectedAssociatedText = true; throw context.Unsupported(); }
                            RequireCapacity(options.MaxContentEditReplacementBytes, checked((long)replacement.Length * font.CodeBytes),
                                "MaxContentEditReplacementBytes", context.Operation.Name);
                            byte[] codes = font.EncodeReplacement(replacement);
                            string show = BuildCompensatedShow(context, font, sequence, token.Text, state, codes,
                                code => font.Width(code));
                            context.Storage(128);
                            rewrite = new(program, operandStart >= 0 ? operandStart : checked((int)token.Offset), tokens.Position,
                                show);
                        }
                        state = state with { Matrix = AdvanceEditText(context, font, sequence, token.Text, state, font.Width, font.CodeBytes) };
                        break;
                    }
                }
                operands.Clear(); operandStart = -1;
                void Arity(int count) { if (operands.Count != count) throw context.Malformed(); }
                double Number(int index)
                { var value = operands[index]; return value.Kind == CopiedPdfKind.Number && double.IsFinite(value.Real) ? value.Real : throw context.Malformed(); }
                void NextLine()
                { var next = state.LineMatrix.Translate(0, -state.Leading); state = state with { Matrix = next, LineMatrix = next }; }
            }
            if (operands.Count != 0 || graphics.Count != 0 || marked.Count != 0) throw context.Malformed();
            finalState = state; return rewrite;
        }
        finally
        {
            // Shared programs/maps temporarily form an alias stack across font
            // scopes, so restore them in reverse acquisition order.
            for (int i = fonts.Count - 1; i >= 0; i--) fonts[i].Dispose();
            fonts.Clear(); operands.Clear(); graphics.Clear(); marked.Clear();
        }

        ContentEditFontData Font(CopiedPdfValue raw)
        {
            var identity = CopiedDereference(raw, context.Work);
            foreach (var cached in fonts) { context.Work(); if (ReferenceEquals(cached.Identity, identity)) return cached.Data; }
            context.Grow(fonts, fonts.Count + 1); context.Storage(256); context.Work(3);
            ContentEditFontData? data = null; IDisposable? coverage = null;
            try
            {
                data = OpenEditingFont(context, identity); coverage = BindContentEditGlyphCoverage(context, raw, data);
                fonts.Add(new(identity, data, coverage, context)); return data;
            }
            catch
            { try { coverage?.Dispose(); } finally { data?.Dispose(); context.Storage(-256); } throw; }
        }
    }

    private ContentEditFontData OpenEditingFont(ContentInventoryContext context, CopiedPdfValue value)
    {
        context.Storage(256);
        var inputs = new List<byte[]>();
        try
        {
            return ContentEditFontData.Open(CopiedDereference(value, context.Work), stream =>
            {
                var bytes = DecodeContentInventoryStream(context, stream);
                context.Grow(inputs, inputs.Count + 1); inputs.Add(bytes); return bytes;
            }, context.Work, context.Storage, context.Operation.Check, context.Operation.Name, options.MaxTextCodeUnitsPerRun);
        }
        finally
        {
            long held = 256 + (inputs.Capacity == 0 ? 0 : ImportArrayStorage(inputs.Capacity, IntPtr.Size));
            foreach (var bytes in inputs) held = checked(held + ImportArrayStorage(bytes.Length, 1));
            inputs.Clear(); context.Storage(-held);
        }
    }

    private string BuildCompensatedShow(ContentInventoryContext context, ContentEditFontData? font,
        CopiedPdfValue original, string op, EditTextState state, byte[] replacement, Func<int, double> width, int codeBytes = 0)
    {
        if (codeBytes == 0) codeBytes = font!.CodeBytes;
        double adjustment = RequireTextCompensation(context, font, original, op, state, replacement, width, codeBytes);
        Span<char> scalar = stackalloc char[350];
        int scalarLength = NavigationNumberData.Format(adjustment, scalar, context.Work);
        string prefix = op == "'" ? "T*\n" : "";
        if (op == "\"")
        {
            Span<char> numbers = stackalloc char[720];
            int at = NavigationNumberData.Format(state.Word, numbers, context.Work); at = Append(numbers, at, " Tw\n");
            at += NavigationNumberData.Format(state.Character, numbers[at..], context.Work); at = Append(numbers, at, " Tc\nT*\n");
            context.Storage(checked(128L + 2L * at)); prefix = new string(numbers[..at]);
        }
        long length = checked(prefix.Length + 9L + replacement.Length * 2L + scalarLength);
        RequireCapacity(options.MaxContentEditReplacementBytes, length, "MaxContentEditReplacementBytes", context.Operation.Name);
        if (length > Array.MaxLength) throw ContentLimit("MaxContentEditReplacementBytes", context.Operation.Name);
        context.Storage(checked(256L + 2L * (length + scalarLength)));
        string number = new(scalar[..scalarLength]);
        return string.Create((int)length, (Prefix: prefix, Codes: replacement, Number: number, Context: context), static (output, data) =>
        {
            int at = 0; foreach (char c in data.Prefix) { data.Context.Work(); output[at++] = c; }
            output[at++] = '['; output[at++] = '<';
            foreach (byte value in data.Codes)
            { data.Context.Work(); output[at++] = "0123456789ABCDEF"[value >> 4]; output[at++] = "0123456789ABCDEF"[value & 15]; }
            output[at++] = '>'; output[at++] = ' ';
            foreach (char c in data.Number) { data.Context.Work(); output[at++] = c; }
            foreach (char c in "] TJ\n") output[at++] = c;
            if (at != output.Length) throw new InvalidOperationException("Text rewrite length mismatch.");
        });
    }
}
