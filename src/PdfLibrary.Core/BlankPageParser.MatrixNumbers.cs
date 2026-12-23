namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private static bool IsContentNumber(PdfLexer.Token token)
        => token.Text.Length != 0 && token.Text[0] is >= '0' and <= '9' or '+' or '-' or '.';

    private double ReadMatrixCoefficient(PdfLexer.Token token, bool sourceOffsets)
    {
        var text = token.Text;
        var first = text[0] is '+' or '-' ? 1 : 0;
        var point = false; var digits = false; var nonzero = false;
        for (var i = first; i < text.Length; i++)
        {
            var offset = sourceOffsets ? token.Offset + i : token.Offset;
            budget.Work(1, offset);
            var character = text[i];
            if (character == '.' && !point) { point = true; continue; }
            if (character is < '0' or > '9') throw budget.Malformed(offset);
            digits = true; nonzero |= character != '0';
        }
        if (!digits) throw budget.Malformed(token.Offset);
        // ReadReal uses the existing bounded significant prefix plus sticky digit.
        // It also handles dotless reals, without ReadNumber's Int64 restriction.
        var value = ReadReal(token, token.Offset);
        if (!double.IsFinite(value) || (nonzero && value == 0)) throw budget.Malformed(token.Offset);
        return value;
    }

    private void ResolveContentNumbers(Value?[] operands, PdfLexer.Token[] tokens, int count,
        bool matrix, bool sourceOffsets, bool[]? rawOperands = null)
    {
        for (var i = 0; i < count; i++)
        {
            budget.Work(1, tokens[i].Offset);
            if (operands[i] is not null) continue;
            var raw = rawOperands?[i] ?? sourceOffsets;
            if (matrix)
            {
                var value = ReadMatrixCoefficient(tokens[i], raw);
                budget.Storage(48, tokens[i].Offset);
                operands[i] = new Number(value, null);
            }
            else operands[i] = ReadNumber(tokens[i], raw ? null : tokens[i].Offset);
        }
    }

    private long VectorValidationStorage => 2048L + 64 + 48L * budget.Limits.MaxGraphicsStateDepth;

    // Shared operator-aware validation keeps sync/async numeric profiles identical.
    private sealed class VectorValidation(BlankPageParser owner, string? operation = null)
    {
        private readonly PdfLexer.Token[] pending = new PdfLexer.Token[6];
        private readonly bool[] rawOperands = new bool[6];
        private readonly TextMatrix[] graphics = new TextMatrix[owner.budget.Limits.MaxGraphicsStateDepth];
        private TextMatrix ctm = TextMatrix.Identity;
        private int operands, operators, depth;
        private bool hasPath, pendingClip;

        internal void Consume(PdfLexer.Token token, bool sourceOffsets)
        {
            var budget = owner.budget;
            budget.Work(1, token.Offset);
            if (IsContentNumber(token))
            {
                if (operands == pending.Length) throw budget.Malformed(token.Offset);
                pending[operands] = token; rawOperands[operands++] = sourceOffsets;
                return;
            }
            if (operators >= budget.Limits.MaxContentOperatorsPerPage) throw budget.Limit("MaxContentOperatorsPerPage", token.Offset);
            operators++;
            owner.RecordImportedOperator(token.Offset);
            if (pendingClip && token.Text is not ("n" or "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*"))
                throw owner.UnsupportedContent(token.Offset, operation);
            for (var i = 0; i < operands; i++)
            {
                budget.Work(1, pending[i].Offset);
                if (token.Text != "cm") owner.ValidateVectorNumber(pending[i], rawOperands[i], operation, token.Text is "m" or "l" or "c" or "v" or "y" or "re", token.Text is "g" or "G" or "rg" or "RG" or "k" or "K");
            }
            switch (token.Text)
            {
                case "W": case "W*":
                    Arity(0); pendingClip = true; break;
                case "n":
                    Arity(0); pendingClip = false; hasPath = false; break;
                case "q":
                    Arity(0);
                    if (hasPath) throw owner.UnsupportedContent(token.Offset, operation);
                    if (depth == graphics.Length) throw budget.Limit("MaxGraphicsStateDepth", token.Offset);
                    graphics[depth++] = ctm;
                    if (owner.importCurrentPage) owner.importMaximumGraphicsDepth = Math.Max(owner.importMaximumGraphicsDepth, depth);
                    break;
                case "Q":
                    Arity(0);
                    if (depth == 0) throw budget.Malformed(token.Offset);
                    if (hasPath) throw owner.UnsupportedContent(token.Offset, operation);
                    ctm = graphics[--depth]; graphics[depth] = default;
                    break;
                case "cm":
                    Arity(6);
                    if (hasPath) throw owner.UnsupportedContent(token.Offset, operation);
                    var next = new TextMatrix(Coefficient(0), Coefficient(1), Coefficient(2),
                        Coefficient(3), Coefficient(4), Coefficient(5)).Then(ctm);
                    budget.Work(24, token.Offset);
                    if (!double.IsFinite(next.A) || !double.IsFinite(next.B) || !double.IsFinite(next.C)
                        || !double.IsFinite(next.D) || !double.IsFinite(next.E) || !double.IsFinite(next.F))
                        throw budget.Malformed(token.Offset);
                    ctm = next;
                    break;
                case "g": case "G": case "rg": case "RG": case "k": case "K":
                    var channels = token.Text is "g" or "G" ? 1 : token.Text is "k" or "K" ? 4 : 3;
                    Arity(channels);
                    owner.AdmitSourceDeviceColor(channels, token.Offset);
                    for (var channel = 0; channel < channels; channel++) _ = Coefficient(channel);
                    break;
                case "m":
                    Arity(2); hasPath = true; break;
                case "re":
                    Arity(4); hasPath = true;
                    Point(Coefficient(0), Coefficient(1));
                    Point(Coefficient(0) + Coefficient(2), Coefficient(1) + Coefficient(3));
                    Point(Coefficient(0) + Coefficient(2), Coefficient(1));
                    Point(Coefficient(0), Coefficient(1) + Coefficient(3)); break;
                case "l": case "c": case "v": case "y":
                    Arity(token.Text == "l" ? 2 : token.Text == "c" ? 6 : 4);
                    if (!hasPath) throw budget.Malformed(token.Offset);
                    for (int i = 0; i < operands; i += 2) Point(Coefficient(i), Coefficient(i + 1));
                    break;
                case "h":
                    Arity(0); if (!hasPath) throw budget.Malformed(token.Offset); break;
                case "f": case "F": case "f*": case "S": case "s": case "B": case "B*": case "b": case "b*":
                    Arity(0);
                    if (token.Text is "s" or "b" or "b*" && !hasPath) throw budget.Malformed(token.Offset);
                    hasPath = pendingClip = false; break;
                default: throw owner.UnsupportedContent(token.Offset, operation);
            }
            System.Array.Clear(pending); System.Array.Clear(rawOperands); operands = 0;

            void Arity(int expected) { if (operands != expected) throw budget.Malformed(token.Offset); }
            double Coefficient(int index) => owner.ReadMatrixCoefficient(pending[index], rawOperands[index]);
            void Point(double x, double y)
            {
                budget.Work(8, token.Offset); var point = ctm.Point(x, y);
                if (!double.IsFinite(x) || !double.IsFinite(y) || !double.IsFinite(point.X) || !double.IsFinite(point.Y))
                    throw budget.Malformed(token.Offset);
            }
        }

        internal void Finish()
        {
            if (operands != 0 || hasPath || depth != 0 || pendingClip) throw owner.budget.Malformed();
        }
    }
}
