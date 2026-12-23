namespace PdfLibrary;

internal sealed partial class PdfRenderColorConverter
{
    // Input has already been normalized from the actual ICCBased component
    // domains by Convert. All tables/curves are borrowed within Core's guard.
    // The fixed <=4-channel and three-PCS-channel stack workspace is covered
    // by this converter's aggregate funded scratch; no expanded CLUT is owned.
    private PdfRenderColor ConvertIcc(PdfRenderIccProgram program, ReadOnlySpan<double> input,
        PdfRenderingIntent intent, PdfRenderSource source)
    {
        Span<double> xyz=stackalloc double[3];
        IccForwardXyz(program,input,intent,source,xyz);
        return EncodeIccXyz(xyz,program,intent,source);
    }

    private void IccForwardXyz(PdfRenderIccProgram program,ReadOnlySpan<double> input,
        PdfRenderingIntent intent,PdfRenderSource source,Span<double> xyz)
    {
        Active();budget.FunctionEvaluation(); budget.Work(16);
        var count = program.Facts.Components;
        if (!program.Facts.SourceCapability || count is not (1 or 3 or 4) || input.Length != count ||
            program.Forward.Length != 3 || (uint)intent > 3)
            throw budget.Unsupported("IccForwardProgramProfile", source);
        Span<double> values = stackalloc double[4];
        for (var i = 0; i < count; i++) values[i] = IccUnit(input[i], source);
        var requested = intent switch
        {
            PdfRenderingIntent.Perceptual => 0,
            PdfRenderingIntent.Saturation => 2,
            _ => 1
        };
        var selected = program.Forward[requested];
        var fallback = selected is null;
        if (selected is null) selected = program.Forward[0];
        var model = selected is null;
        if (selected is not null)
        {
            // A structurally admitted but unsupported selected transform must
            // fail; it is never mistaken for a missing tag/model opportunity.
            if (selected.Reverse || selected.Inputs != count || selected.Outputs != 3)
                throw budget.Unsupported("IccForwardTransformProfile", source);
            IccPipeline(selected, values[..count], xyz, source);
            IccDecodePcs(program.LabPcs, selected.Legacy, selected.Legacy8, xyz, source);
        }
        else
        {
            if (!program.Facts.MatrixTrc || program.ModelCurves.Length != count || count == 4)
                throw budget.Unsupported("IccForwardTransformRequired", source);
            if (count == 1)
            {
                var gray = IccCurve(program.ModelCurves[0], values[0], source);
                if (program.LabPcs)
                {
                    xyz[0] = IccMul(100, gray, source); xyz[1] = xyz[2] = 0;
                    IccLabToXyz(xyz, source);
                }
                else
                { xyz[0] = IccMul(.9642, gray, source); xyz[1] = gray; xyz[2] = IccMul(.8249, gray, source); }
            }
            else
            {
                if (program.LabPcs || program.ModelMatrix.Length != 9)
                    throw budget.Unsupported("IccRgbModelProfile", source);
                for (var i = 0; i < 3; i++) values[i] = IccCurve(program.ModelCurves[i], values[i], source);
                var matrix = program.ModelMatrix.Span;
                for (var row = 0; row < 3; row++)
                    xyz[row] = IccAdd(IccAdd(IccMul(matrix[row], values[0], source),
                        IccMul(matrix[row + 3], values[1], source), source),
                        IccMul(matrix[row + 6], values[2], source), source);
                // The colorant matrix already contains real signed XYZ.
                // Neither normalized-LUT PCS scaling nor unit clipping applies.
            }
        }
        if(selected is {Legacy:true,Legacy8:true}&&!program.LabPcs)
            Report(PdfRenderColorNotice.IccLut8XyzCompatibility,source);
        if (fallback) Report(PdfRenderColorNotice.IccIntentTagFallback, source);
        if (model && intent is PdfRenderingIntent.Perceptual or PdfRenderingIntent.Saturation)
            Report(PdfRenderColorNotice.IccModelIntentMapping, source);
    }

    private void IccPipeline(PdfRenderIccTransform transform, ReadOnlySpan<double> input,
        Span<double> output, PdfRenderSource source)
    {
        budget.Work(8);
        Span<double> values = stackalloc double[4];
        for (var i = 0; i < input.Length; i++) { budget.Work(1); values[i] = input[i]; }
        if (transform.Legacy)
        {
            if (transform.Matrix.Length != 9 || transform.InputCurves.Length != input.Length ||
                transform.OutputCurves.Length != output.Length || transform.Clut is null)
                throw budget.Unsupported("IccLegacyStageProfile", source);
            // In a forward device->PCS legacy LUT the matrix is admitted as
            // identity. Its three-channel case can execute directly; other
            // channel counts have no three-channel matrix operation.
            if (input.Length == 3) IccMatrix(values[..3], transform.Matrix.Span, source);
            IccCurves(transform.InputCurves, values[..input.Length], source);
            IccClut(transform.Clut, values[..input.Length], output, source);
            IccCurves(transform.OutputCurves, output, source);
            return;
        }
        if(transform.Reverse)
        {
            // lutBToAType: B -> matrix/offset -> M -> CLUT -> A.
            IccCurves(transform.InputCurves,values[..input.Length],source);
            if(!transform.Matrix.IsEmpty)IccMatrix(values[..input.Length],transform.Matrix.Span,source);
            IccCurves(transform.MiddleCurves,values[..input.Length],source);
            if(transform.Clut is { } clut)IccClut(clut,values[..input.Length],output,source);
            else
            {
                if(input.Length!=output.Length)throw budget.Unsupported("IccMultistageChannels",source);
                values[..input.Length].CopyTo(output);
            }
            IccCurves(transform.OutputCurves,output,source);
            return;
        }
        // Forward lutAToBType: A -> CLUT -> M -> matrix/offset -> B.
        // Core validation enforces paired A/CLUT and M/matrix stages.
        IccCurves(transform.InputCurves, values[..input.Length], source);
        if (transform.Clut is not null) IccClut(transform.Clut, values[..input.Length], output, source);
        else
        {
            if (input.Length != 3) throw budget.Unsupported("IccMultistageChannels", source);
            for (var i = 0; i < 3; i++) { budget.Work(1); output[i] = values[i]; }
        }
        IccCurves(transform.MiddleCurves, output, source);
        if (!transform.Matrix.IsEmpty) IccMatrix(output, transform.Matrix.Span, source);
        if (transform.OutputCurves.Length != 3) throw budget.Unsupported("IccMultistageCurves", source);
        IccCurves(transform.OutputCurves, output, source);
    }

    private void IccCurves(PdfRenderIccCurve[] curves, Span<double> values, PdfRenderSource source)
    {
        budget.Work(1);
        if (curves.Length == 0) return;
        if (curves.Length != values.Length) throw budget.Unsupported("IccCurveChannels", source);
        for (var i = 0; i < values.Length; i++) values[i] = IccCurve(curves[i], values[i], source);
    }

    private double IccCurve(PdfRenderIccCurve curve, double input, PdfRenderSource source)
    {
        budget.FunctionEvaluation();
        var x = IccUnit(input, source); var parameters = curve.Parameters.Span;
        switch (curve.Kind)
        {
            case PdfRenderIccCurveKind.Identity: return x;
            case PdfRenderIccCurveKind.Gamma:
                if (parameters.Length != 1) throw budget.Unsupported("IccCurveParameters", source);
                return IccUnit(IccPower(x, parameters[0], source), source);
            case PdfRenderIccCurveKind.Sampled:
                if (curve.Count < 2 || curve.Precision is not (1 or 2) ||
                    (long)curve.Count * curve.Precision != curve.Samples.Length)
                    throw budget.Unsupported("IccCurveSamples", source);
                var location = IccMul(x, curve.Count - 1, source);
                budget.Work(1); var lower = Math.Min((int)Math.Floor(location), curve.Count - 2);
                var fraction = IccSub(location, lower, source);
                var first = IccSample(curve.Samples.Span, lower, curve.Precision, source);
                var second = IccSample(curve.Samples.Span, lower + 1, curve.Precision, source);
                // Preserve constant and endpoint samples exactly. Bounding the
                // rounded evaluation by the actual pair retains the convex
                // linear interpolant's range (not an invented PCS clamp).
                if (fraction == 0) return first;
                if (fraction == 1) return second;
                var interpolated = IccAdd(first, IccMul(IccSub(second, first, source), fraction, source), source);
                budget.Work(3);
                return Math.Clamp(interpolated, Math.Min(first, second), Math.Max(first, second));
            case PdfRenderIccCurveKind.Parametric:
                var size = curve.Function switch { 0 => 1, 1 => 3, 2 => 4, 3 => 5, 4 => 7, _ => 0 };
                if (size == 0 || parameters.Length != size) throw budget.Unsupported("IccCurveParameters", source);
                double value;
                if (curve.Function == 0) value = IccPower(x, parameters[0], source);
                else if (curve.Function is 1 or 2)
                {
                    var threshold = IccDiv(-parameters[2], parameters[1], source);
                    var offset = curve.Function == 2 ? parameters[3] : 0;
                    value = x >= threshold ? IccAdd(IccPower(IccAdd(IccMul(parameters[1], x, source),
                        parameters[2], source), parameters[0], source), offset, source) : offset;
                }
                else if (x >= parameters[4])
                {
                    value = IccPower(IccAdd(IccMul(parameters[1], x, source), parameters[2], source), parameters[0], source);
                    if (curve.Function == 4) value = IccAdd(value, parameters[5], source);
                }
                else
                {
                    value = IccMul(parameters[3], x, source);
                    if (curve.Function == 4) value = IccAdd(value, parameters[6], source);
                }
                return IccUnit(value, source);
            default: throw budget.Unsupported("IccCurveProfile", source);
        }
    }

    private void IccMatrix(Span<double> values, ReadOnlySpan<double> matrix, PdfRenderSource source)
    {
        if (values.Length != 3 || matrix.Length is not (9 or 12))
            throw budget.Unsupported("IccMatrixProfile", source);
        Span<double> prior = stackalloc double[3];
        for (var i = 0; i < 3; i++) { budget.Work(1); prior[i] = values[i]; }
        for (var row = 0; row < 3; row++)
        {
            var value = IccAdd(IccAdd(IccMul(matrix[row * 3], prior[0], source),
                IccMul(matrix[row * 3 + 1], prior[1], source), source),
                IccMul(matrix[row * 3 + 2], prior[2], source), source);
            if (matrix.Length == 12) value = IccAdd(value, matrix[9 + row], source);
            values[row] = IccUnit(value, source);
        }
    }

    private void IccClut(PdfRenderIccClut clut, ReadOnlySpan<double> input, Span<double> output,
        PdfRenderSource source)
    {
        budget.FunctionEvaluation();
        budget.Work(8);
        if (clut.Inputs != input.Length || clut.Inputs is < 1 or > 4 || clut.Outputs is <1 or >4 ||
            output.Length != clut.Outputs || clut.Grid.Length != clut.Inputs || clut.Precision is not (1 or 2))
            throw budget.Unsupported("IccClutProfile", source);
        Span<int> low = stackalloc int[4];
        Span<double> fractions = stackalloc double[4];
        var grids = clut.Grid.Span; long entries = clut.Outputs;
        for (var axis = 0; axis < input.Length; axis++)
        {
            budget.Work(4);
            var grid = grids[axis];
            if (grid < 2 || entries > clut.Samples.Length / clut.Precision / grid)
                throw budget.Unsupported("IccClutGrid", source);
            entries *= grid;
            var position = IccMul(IccUnit(input[axis], source), grid - 1, source);
            low[axis] = Math.Min((int)Math.Floor(position), grid - 2);
            fractions[axis] = IccSub(position, low[axis], source);
        }
        if (entries * clut.Precision != clut.Samples.Length)
            throw budget.Unsupported("IccClutSamples", source);
        budget.Work(output.Length); output.Clear();
        var samples = clut.Samples.Span;
        // First input varies slowest; the last input varies fastest, with
        // consecutive output channels. Read only this cell's <=16 corners.
        for (var corner = 0; corner < 1 << input.Length; corner++)
        {
            budget.Work(1); long index = 0; double weight = 1;
            for (var axis = 0; axis < input.Length; axis++)
            {
                budget.Work(3); var upper = (corner & (1 << axis)) != 0;
                index = index * grids[axis] + low[axis] + (upper ? 1 : 0);
                weight = IccMul(weight, upper ? fractions[axis] : IccSub(1, fractions[axis], source), source);
            }
            if (weight == 0) continue;
            var first = checked((int)(index * clut.Outputs));
            for (var channel = 0; channel < clut.Outputs; channel++)
                output[channel] = IccAdd(output[channel],
                    IccMul(weight, IccSample(samples, first + channel, clut.Precision, source), source), source);
        }
        for (var channel = 0; channel < output.Length; channel++) output[channel] = IccUnit(output[channel], source);
    }

    private double IccSample(ReadOnlySpan<byte> samples, int index, int precision, PdfRenderSource source)
    {
        budget.Work(precision + 2L);
        var offset = (long)index * precision;
        if (index < 0 || precision is not (1 or 2) || offset > samples.Length - precision)
            throw budget.Unsupported("IccTableAddress", source);
        var at = (int)offset;
        var value = precision == 1 ? samples[at] : samples[at] * 256 + samples[at + 1];
        return IccDiv(value, precision == 1 ? 255 : 65535, source);
    }

    private void IccDecodePcs(bool lab, bool legacy, bool legacy8, Span<double> values, PdfRenderSource source)
    {
        if (lab)
        {
            if (legacy && !legacy8)
            {
                var maximum = 65280d / 65535;
                if (values[0] > maximum) throw budget.Unsupported("IccInvalidPcsLightness", source);
                // Divide by the normalized legacy white code first, retaining
                // exact L=100 for its endpoint without re-quantizing u.
                values[0] = IccMul(IccDiv(values[0], maximum, source), 100, source);
            }
            else values[0] = IccMul(100, values[0], source);
            for (var i = 1; i < 3; i++) values[i] = IccSub(IccMul(values[i], legacy && !legacy8 ?
                65535d / 256 : 255, source), 128, source);
            if (values[0] < 0 || values[0] > 100) throw budget.Unsupported("IccInvalidPcsLightness", source);
            IccLabToXyz(values, source);
        }
        else
        {
            for (var i = 0; i < 3; i++) values[i] = IccMul(values[i], 65535d / 32768, source);
        }
    }
    private void IccLabToXyz(Span<double> values, PdfRenderSource source)
    {
        var fy = IccDiv(IccAdd(values[0], 16, source), 116, source);
        var fx = IccAdd(fy, IccDiv(values[1], 500, source), source);
        var fz = IccSub(fy, IccDiv(values[2], 200, source), source);
        values[0] = IccMul(.9642, IccLabInverse(fx, source), source);
        values[1] = IccLabInverse(fy, source);
        values[2] = IccMul(.8249, IccLabInverse(fz, source), source);
    }
    private double IccLabInverse(double value, PdfRenderSource source) => value >= 6d / 29 ?
        IccMul(IccMul(value, value, source), value, source) :
        IccMul(108d / 841, IccSub(value, 4d / 29, source), source);
    private double IccAdd(double a, double b, PdfRenderSource source) { budget.Work(1); return IccFinite(a + b, source); }
    private double IccSub(double a, double b, PdfRenderSource source) { budget.Work(1); return IccFinite(a - b, source); }
    private double IccMul(double a, double b, PdfRenderSource source) { budget.Work(1); return IccFinite(a * b, source); }
    private double IccDiv(double a, double b, PdfRenderSource source) { budget.Work(1); return IccFinite(a / b, source); }
    private double IccPower(double a, double b, PdfRenderSource source) { budget.Work(1); return IccFinite(Math.Pow(a, b), source); }
    private double IccUnit(double value, PdfRenderSource source)
    { budget.Work(1); return Math.Clamp(IccFinite(value, source), 0, 1); }
    private double IccFinite(double value, PdfRenderSource source) => double.IsFinite(value) ? value :
        throw budget.Unsupported("IccTransformArithmetic", source);
}
