namespace PdfLibrary;

// Validation borrows only for the duration of the call. The caller owns and charges
// snapshots, graph edges, decoded bytes and retained payloads. No evaluator runs here.
// Source numeric spellings/precision must remain in the source/copy graph; these
// double facts are never replacements for the numbers serialized by the caller.
internal readonly struct PatternDataBudget
{
    private readonly Action<long> work;
    private readonly Action checkpoint;
    internal bool Source { get; }
    internal string Operation { get; }

    internal PatternDataBudget(Action<long> work, Action checkpoint, string operation, bool source)
    {
        ArgumentNullException.ThrowIfNull(work);
        ArgumentNullException.ThrowIfNull(checkpoint);
        ArgumentException.ThrowIfNullOrEmpty(operation);
        this.work = work; this.checkpoint = checkpoint;
        Operation = operation; Source = source;
    }

    // No stateful delegate adapter or private work allowance: even one step uses
    // the current owner checkpoint and consumes the owner's operation/lifetime work.
    internal void Charge(long steps = 1)
    {
        if (steps < 0) throw new ArgumentOutOfRangeException(nameof(steps));
        while (steps > 0)
        {
            checkpoint();
            int part = (int)Math.Min(steps, 1024);
            work(part); steps -= part;
        }
    }

    internal void Checkpoint() => checkpoint();
    internal Exception Invalid(string parameter)
        => Source ? new PdfException("MalformedInput", Operation, featureId: "PDF-015")
            : new ArgumentException("Invalid PDF numeric resource data.", parameter);
    internal Exception Unsupported(string parameter)
        => Source ? new PdfException("UnsupportedFeature", Operation, featureId: "PDF-015")
            : new ArgumentException("The numeric resource is outside the selected profile.", parameter);
    internal Exception Limit(string name)
        => new PdfException("ResourceLimitExceeded", Operation, name, "PDF-080");

    internal void Number(double value, string parameter, bool geometry = false)
    {
        Charge();
        if (!double.IsFinite(value)) throw Invalid(parameter);
        if (geometry && Math.Abs(value) > 1_000_000) throw Unsupported(parameter);
    }
}

internal readonly record struct PatternFunctionShape(int Inputs, int Outputs,
    double DomainStart, double DomainEnd, double SecondDomainStart = 0,
    double SecondDomainEnd = 0);

internal readonly record struct PatternSampledDataFacts(int Inputs, int Outputs,
    long SampleCount, long RequiredBytes);

internal static class PatternFunctionData
{
    internal static PatternSampledDataFacts ValidateSampled(ReadOnlySpan<double> domain,
        ReadOnlySpan<double> range, ReadOnlySpan<int> size, int bitsPerSample, int order,
        ReadOnlySpan<double> encode, ReadOnlySpan<double> decode, ReadOnlySpan<byte> samples,
        int maxSamples, PatternDataBudget budget)
    {
        budget.Checkpoint();
        if (maxSamples <= 0) throw new ArgumentOutOfRangeException(nameof(maxSamples));
        int inputs = Domain(domain, budget);
        int outputs = Range(range, 0, false, budget);
        if (size.Length != inputs) throw budget.Invalid(nameof(size));
        if (!SampleWidth(bitsPerSample)) throw budget.Invalid(nameof(bitsPerSample));
        if (order is not (1 or 3)) throw budget.Invalid(nameof(order));
        Mapping(encode, checked(2 * inputs), budget, nameof(encode));
        Mapping(decode, checked(2 * outputs), budget, nameof(decode));

        long count = outputs;
        for (int i = 0; i < size.Length; i++)
        {
            budget.Charge();
            if (size[i] <= 0) throw budget.Invalid(nameof(size));
            if (count > maxSamples / (long)size[i]) throw budget.Limit("MaxFunctionSamples");
            count *= size[i];
        }
        long bits = checked(count * bitsPerSample);
        long required = checked((bits + 7) / 8);
        if (samples.Length < required || (!budget.Source && samples.Length != required))
            throw budget.Invalid(nameof(samples));

        // Every supplied source byte, including normative extra bytes, consumes
        // work. No bytes or ignored source bits are normalized or discarded.
        for (int start = 0; start < samples.Length;)
        {
            int length = Math.Min(1024, samples.Length - start);
            budget.Charge(length);
            for (int i = start; i < start + length; i++) _ = samples[i];
            start += length;
        }
        int unused = (int)((8 - (bits & 7)) & 7);
        if (!budget.Source && unused != 0 && (samples[^1] & ((1 << unused) - 1)) != 0)
            throw budget.Invalid(nameof(samples));
        budget.Checkpoint();
        return new(inputs, outputs, count, required);
    }

    internal static PatternFunctionShape ValidateExponential(ReadOnlySpan<double> domain,
        ReadOnlySpan<double> c0, ReadOnlySpan<double> c1, double exponent,
        ReadOnlySpan<double> range, PatternDataBudget budget)
    {
        budget.Checkpoint();
        if (Domain(domain, budget) != 1) throw budget.Invalid(nameof(domain));
        int outputs0 = c0.IsEmpty ? 1 : c0.Length;
        int outputs1 = c1.IsEmpty ? 1 : c1.Length;
        if (outputs0 != outputs1) throw budget.Invalid(nameof(c1));
        Outputs(outputs0, budget, nameof(c0));
        Numbers(c0, budget, nameof(c0)); Numbers(c1, budget, nameof(c1));
        _ = Range(range, outputs0, true, budget);
        budget.Number(exponent, nameof(exponent));
        // Undefined powers are malformed source, rather than legal unsupported
        // profiles. No pow operation is needed to distinguish these domains.
        if (domain[0] < 0 && exponent != Math.Truncate(exponent))
            throw budget.Invalid(nameof(domain));
        if (exponent < 0 && domain[0] <= 0 && domain[1] >= 0)
            throw budget.Invalid(nameof(domain));
        if (exponent <= 0 || exponent > 128 || domain[0] < 0)
            throw budget.Unsupported(nameof(exponent));
        budget.Checkpoint();
        return new(1, outputs0, domain[0], domain[1]);
    }

    internal static PatternFunctionShape ValidateStitching(ReadOnlySpan<double> domain,
        ReadOnlySpan<PatternFunctionShape> children, ReadOnlySpan<double> bounds,
        ReadOnlySpan<double> encode, ReadOnlySpan<double> range, int maxStops,
        PatternDataBudget budget)
    {
        budget.Checkpoint();
        if (maxStops <= 0) throw new ArgumentOutOfRangeException(nameof(maxStops));
        if (Domain(domain, budget) != 1) throw budget.Invalid(nameof(domain));
        if (children.IsEmpty) throw budget.Invalid(nameof(children));
        if (children.Length > maxStops) throw budget.Limit("MaxGradientStops");
        if (bounds.Length != children.Length - 1 || (long)encode.Length != 2L * children.Length)
            throw budget.Invalid(nameof(bounds));
        int outputs = children[0].Outputs;
        Outputs(outputs, budget, nameof(children));
        _ = Range(range, outputs, true, budget);
        double previous = domain[0];
        bool unsupportedEndpoint = false;
        for (int i = 0; i < bounds.Length; i++)
        {
            budget.Number(bounds[i], nameof(bounds));
            if (bounds[i] < previous || bounds[i] > domain[1]) throw budget.Invalid(nameof(bounds));
            // Endpoint equality is legal PDF but outside this strict profile.
            // Interior repeated bounds are not a supported interpretation of the
            // strict increasing bounds required by Table 41.
            if (bounds[i] == previous)
            {
                if (i != 0 || bounds[i] != domain[0]) throw budget.Invalid(nameof(bounds));
                unsupportedEndpoint = true;
            }
            if (bounds[i] == domain[1])
            {
                if (i != bounds.Length - 1) throw budget.Invalid(nameof(bounds));
                unsupportedEndpoint = true;
            }
            previous = bounds[i];
        }
        for (int i = 0; i < children.Length; i++)
        {
            budget.Charge();
            PatternFunctionShape child = children[i];
            if (child.Inputs != 1 || child.Outputs != outputs) throw budget.Invalid(nameof(children));
            budget.Number(child.DomainStart, nameof(children));
            budget.Number(child.DomainEnd, nameof(children));
            if (child.DomainStart >= child.DomainEnd) throw budget.Invalid(nameof(children));
            double first = encode[2 * i], last = encode[2 * i + 1];
            budget.Number(first, nameof(encode)); budget.Number(last, nameof(encode));
            if (Math.Min(first, last) < child.DomainStart || Math.Max(first, last) > child.DomainEnd)
                throw budget.Unsupported(nameof(encode));
        }
        if (unsupportedEndpoint) throw budget.Unsupported(nameof(bounds));
        budget.Checkpoint();
        return new(1, outputs, domain[0], domain[1]);
    }

    // Shading component-function arrays keep their one/two-input contract.
    // Tint spaces use one multi-output function and its complete owned Domain.
    internal static void ValidateComponentFunctions(ReadOnlySpan<PatternFunctionShape> functions,
        int inputs, int outputs, ReadOnlySpan<double> requestedDomain, PatternDataBudget budget)
    {
        budget.Checkpoint();
        Outputs(outputs, budget, nameof(outputs));
        if (inputs is not (1 or 2) || functions.Length != outputs || requestedDomain.Length != 2 * inputs)
            throw budget.Invalid(nameof(functions));
        _ = Domain(requestedDomain, budget);
        for (int i = 0; i < functions.Length; i++)
        {
            budget.Charge();
            if (functions[i].Inputs != inputs || functions[i].Outputs != 1)
                throw budget.Invalid(nameof(functions));
            budget.Number(functions[i].DomainStart, nameof(functions));
            budget.Number(functions[i].DomainEnd, nameof(functions));
            if (functions[i].DomainStart >= functions[i].DomainEnd)
                throw budget.Invalid(nameof(functions));
            if (requestedDomain[0] < functions[i].DomainStart || requestedDomain[1] > functions[i].DomainEnd)
                throw budget.Unsupported(nameof(requestedDomain));
            if (inputs == 2)
            {
                budget.Number(functions[i].SecondDomainStart, nameof(functions));
                budget.Number(functions[i].SecondDomainEnd, nameof(functions));
                if (functions[i].SecondDomainStart >= functions[i].SecondDomainEnd)
                    throw budget.Invalid(nameof(functions));
                if (requestedDomain[2] < functions[i].SecondDomainStart || requestedDomain[3] > functions[i].SecondDomainEnd)
                    throw budget.Unsupported(nameof(requestedDomain));
            }
        }
        budget.Checkpoint();
    }

    internal static int Domain(ReadOnlySpan<double> values, PatternDataBudget budget)
    {
        if (values.IsEmpty || (values.Length & 1) != 0) throw budget.Invalid(nameof(values));
        for (int i = 0; i < values.Length; i += 2)
        {
            budget.Number(values[i], nameof(values)); budget.Number(values[i + 1], nameof(values));
            if (values[i] > values[i + 1]) throw budget.Invalid(nameof(values));
            if (values[i] == values[i + 1]) throw budget.Unsupported(nameof(values));
        }
        if (values.Length > 32) throw budget.Unsupported(nameof(values));
        return values.Length / 2;
    }

    private static int Range(ReadOnlySpan<double> values, int outputs, bool optional, PatternDataBudget budget)
    {
        if (values.IsEmpty && optional) return outputs;
        if (values.IsEmpty || (values.Length & 1) != 0 || (outputs != 0 && values.Length != 2 * outputs))
            throw budget.Invalid(nameof(values));
        int result = values.Length / 2;
        Outputs(result, budget, nameof(values));
        for (int i = 0; i < values.Length; i += 2)
        {
            budget.Number(values[i], nameof(values)); budget.Number(values[i + 1], nameof(values));
            if (values[i] > values[i + 1]) throw budget.Invalid(nameof(values));
        }
        return result;
    }

    private static void Outputs(int count, PatternDataBudget budget, string parameter)
    { if (count is < 1 or > 16) throw budget.Unsupported(parameter); }

    private static void Mapping(ReadOnlySpan<double> values, int length, PatternDataBudget budget, string parameter)
    {
        if (!values.IsEmpty && values.Length != length) throw budget.Invalid(parameter);
        Numbers(values, budget, parameter);
    }

    private static void Numbers(ReadOnlySpan<double> values, PatternDataBudget budget, string parameter)
    { for (int i = 0; i < values.Length; i++) budget.Number(values[i], parameter); }

    internal static bool SampleWidth(int bits) => bits is 1 or 2 or 4 or 8 or 12 or 16 or 24 or 32;
}
