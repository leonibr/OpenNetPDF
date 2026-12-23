namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private PdfCompatibilityReport? extractedCompatibility;
    private long compatibilityReportStorage;

    // ISO 32000-1 table of content-stream operators. A recognized operation with
    // unimplemented semantics must never become an ignorable extension operator.
    private static bool RecognizedContentOperator(string name) => name is
        "b" or "B" or "b*" or "B*" or "BDC" or "BI" or "BMC" or "BT" or "BX"
        or "c" or "cm" or "CS" or "cs" or "d" or "d0" or "d1" or "Do" or "DP"
        or "EI" or "EMC" or "ET" or "EX" or "f" or "F" or "f*" or "G" or "g"
        or "gs" or "h" or "i" or "ID" or "j" or "J" or "K" or "k" or "l"
        or "m" or "M" or "MP" or "n" or "q" or "Q" or "re" or "RG" or "rg"
        or "ri" or "s" or "S" or "SC" or "sc" or "SCN" or "scn" or "sh"
        or "T*" or "Tc" or "Td" or "TD" or "Tf" or "Tj" or "TJ" or "TL"
        or "Tm" or "Tr" or "Ts" or "Tw" or "Tz" or "v" or "w" or "W"
        or "W*" or "y" or "'" or "\"";

    private bool HandleCompatibility(TextProgram state, Value?[] operands, int count,
        PdfLexer.Token token, bool rawOffsets)
    {
        if (token.Text is "BX" or "EX")
        {
            state.Compatibility.ConsumeBoundary(token.Text, count, rawOffsets ? token.Offset : null);
            RecordImportedOperator(token.Offset);
            return true;
        }
        if (RecognizedContentOperator(token.Text) || state.Compatibility.Depth == 0) return false;
        if (token.Text is "R" or "]" or ">>" or ")" or ">" or "{" or "}") throw EditionMalformed(token.Offset);
        for (var i = 0; i < count; i++)
        {
            budget.Work(1, token.Offset);
            if (operands[i] is { } value) ValidateDirect(value, 0);
            else ReadMatrixCoefficient(state.OperandTokens[i], rawOffsets);
        }
        state.Compatibility.RecordIgnored(rawOffsets ? token.Offset : null);
        RecordImportedOperator(token.Offset);
        return true;

        void ValidateDirect(Value value, int depth)
        {
            budget.Work(1, token.Offset);
            if (depth > budget.Limits.MaxDirectNesting) throw budget.Limit("MaxDirectNesting", token.Offset);
            switch (value)
            {
                case Reference: throw EditionMalformed(token.Offset);
                case Array array:
                    foreach (var item in array.Items) ValidateDirect(item, depth + 1);
                    break;
                case Dictionary dictionary:
                    foreach (var pair in dictionary.Items) ValidateDirect(pair.Value, depth + 1);
                    break;
            }
        }
    }

    private PdfCompatibilityReport? FinishCompatibility(int pageIndex)
    {
        var report = textProgram?.Compatibility.Report;
        textProgram?.Compatibility.Dispose();
        if (report is null) return null;
        compatibilityReportStorage = checked(compatibilityReportStorage + 192L + 16L * report.SourceOffsets.Count);
        if (extractCurrentPage) extractedCompatibility = report;
        if (report.IgnoredOperatorCount > 0 && (importCurrentPage || budget.OperationName is "SaveRevision" or "SaveRevisionAsync"))
            throw EditionUnsupported();
        return report;
    }
}
