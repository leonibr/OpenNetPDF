namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private PatternFunctionShape CalculatorShape(ReadOnlySpan<double> domain, ReadOnlySpan<double> range, long origin)
    {
        var dataBudget = SourcePatternBudget(origin);
        int inputs = Pairs(domain), outputs = Pairs(range);
        return new(inputs, outputs, domain[0], domain[1], inputs == 2 ? domain[2] : 0, inputs == 2 ? domain[3] : 0);
        int Pairs(ReadOnlySpan<double> values)
        {
            if (values.IsEmpty || (values.Length & 1) != 0) throw budget.Malformed(origin);
            if (values.Length > 32) throw UnsupportedTransparency(origin);
            for (int i = 0; i < values.Length; i += 2)
            {
                dataBudget.Number(values[i], nameof(values)); dataBudget.Number(values[i + 1], nameof(values));
                if (values[i] > values[i + 1]) throw budget.Malformed(origin);
            }
            return values.Length / 2;
        }
    }

    private void CompileCalculatorSource(SourcePatternDefinition node, ReadOnlySpan<byte> payload, long origin)
    {
        if (node.Calculator is { } prior)
        {
            System.Array.Clear(prior.Instructions); node.Calculator = null;
            patternDefinitionStorage -= prior.StorageBytes; budget.ReleaseStorage(prior.StorageBytes);
        }
        var limits = budget.Limits;
        var program = PdfCalculatorCompiler.Compile(payload, limits.MaxCalculatorProgramBytes,
            limits.MaxCalculatorInstructions, limits.MaxCalculatorDepth, limits.MaxCalculatorStack,
            SourcePatternBudget(origin), bytes => budget.Storage(bytes, origin), bytes => budget.ReleaseStorage(bytes));
        try
        {
            long retained = checked(patternDefinitionStorage + program.StorageBytes);
            node.Calculator = program; patternDefinitionStorage = retained;
        }
        catch { System.Array.Clear(program.Instructions); budget.ReleaseStorage(program.StorageBytes); throw; }
    }
}
