namespace OpenNetPdf;

internal sealed partial class PdfRenderColorConverter
{
    // All profile views remain borrowed inside the render guard. The bounded
    // spans below share the converter's funded fixed workspace; no inverse LUT
    // or source-profile cache is allocated.
    private void IccDestination(PdfRenderIccProgram program, Span<double> xyzD65,
        PdfRenderingIntent intent, PdfRenderSource source, Span<double> outputNormalized)
    {
        Active(); budget.FunctionEvaluation(); budget.Work(16);
        int count = program.Facts.Components;
        if (count is not (1 or 3 or 4) || outputNormalized.Length != count
            || xyzD65.Length != 3 || program.Reverse.Length != 3 || (uint)intent > 3)
            throw budget.Unsupported("IccDestinationProgramProfile", source);

        ReadOnlySpan<double> iccWhite = [.9642, 1, .8249];
        Span<double> d65 = stackalloc double[3];
        White(d65, .3127, .3290, source);
        Adapt(xyzD65, d65, iccWhite, source);
        if (intent == PdfRenderingIntent.AbsoluteColorimetric)
        {
            if (program.MediaWhite.Length != 3)
                throw budget.Unsupported("IccDestinationWhiteProfile", source);
            ReadOnlySpan<double> headerWhite = [0xF6D6 / 65536d, 1, 0xD32D / 65536d];
            for (int i = 0; i < 3; i++)
                xyzD65[i] = GDiv(GMul(xyzD65[i], headerWhite[i], source), program.MediaWhite.Span[i], source);
        }

        int requested = intent switch
        {
            PdfRenderingIntent.Perceptual => 0,
            PdfRenderingIntent.Saturation => 2,
            _ => 1
        };
        var selected = program.Reverse[requested];
        bool fallback = selected is null;
        selected ??= program.Reverse[0];
        if (selected is not null)
        {
            if (!selected.Reverse || selected.Inputs != 3 || selected.Outputs != count)
                throw budget.Unsupported("IccDestinationTransformProfile", source);
            IccEncodeDestinationPcs(program.LabPcs, selected.Legacy, selected.Legacy8, xyzD65, source);
            IccPipeline(selected, xyzD65, outputNormalized, source);
            if (selected.Legacy && selected.Legacy8 && !program.LabPcs)
                Report(PdfRenderColorNotice.IccLut8XyzCompatibility, source);
        }
        else
        {
            if (!program.ModelInverse || count == 4 || program.ModelCurves.Length != count)
                throw budget.Unsupported("IccGroupDestinationRequired", source);
            if (count == 1)
            {
                double gray = program.LabPcs
                    ? GDiv(IccDestinationLightness(xyzD65[1], source), 100, source) : xyzD65[1];
                outputNormalized[0] = IccInverseCurve(program.ModelCurves[0], gray, source);
            }
            else
            {
                if (program.LabPcs || program.ModelMatrix.Length != 9)
                    throw budget.Unsupported("IccDestinationModelProfile", source);
                ReadOnlySpan<double> inverse = GroupInverse(program.ModelMatrix.Span, source);
                for (int row = 0; row < 3; row++)
                    outputNormalized[row] = IccInverseCurve(program.ModelCurves[row],
                        GroupDot(inverse.Slice(3 * row, 3), xyzD65, source), source);
            }
            if (intent is PdfRenderingIntent.Perceptual or PdfRenderingIntent.Saturation)
                Report(PdfRenderColorNotice.IccModelIntentMapping, source);
        }
        for (int i = 0; i < count; i++) outputNormalized[i] = IccUnit(outputNormalized[i], source);
        if (fallback) Report(PdfRenderColorNotice.IccIntentTagFallback, source);
    }

    private void IccEncodeDestinationPcs(bool lab, bool legacy, bool legacy8,
        Span<double> xyz, PdfRenderSource source)
    {
        if (!lab)
        {
            // Both word XYZ and the explicit LUT8 compatibility policy share
            // this continuous PCS boundary. No code-value quantization occurs.
            for (int i = 0; i < 3; i++) xyz[i] = IccUnit(GMul(xyz[i], 32768d / 65535, source), source);
            return;
        }
        double fy = IccDestinationLabF(xyz[1], source);
        double fx = IccDestinationLabF(GDiv(xyz[0], .9642, source), source);
        double fz = IccDestinationLabF(GDiv(xyz[2], .8249, source), source);
        double lightness = GSub(GMul(116, fy, source), 16, source);
        double a = GMul(500, GSub(fx, fy, source), source);
        double b = GMul(200, GSub(fy, fz, source), source);
        xyz[0] = IccUnit(GMul(GDiv(lightness, 100, source),
            legacy && !legacy8 ? 65280d / 65535 : 1, source), source);
        double scale = legacy && !legacy8 ? 256d / 65535 : 1d / 255;
        xyz[1] = IccUnit(GMul(GAdd(a, 128, source), scale, source), source);
        xyz[2] = IccUnit(GMul(GAdd(b, 128, source), scale, source), source);
    }

    private double IccDestinationLightness(double y, PdfRenderSource source) =>
        GSub(GMul(116, IccDestinationLabF(y, source), source), 16, source);

    private double IccDestinationLabF(double value, PdfRenderSource source) => value > 216d / 24389
        ? GPow(value, 1d / 3, source)
        : GAdd(GMul(841d / 108, value, source), 4d / 29, source);

    private double IccInverseCurve(PdfRenderIccCurve curve, double desired, PdfRenderSource source)
    {
        budget.FunctionEvaluation(); budget.Work(8);
        // Eligibility was established by I34 over the clipped continuous curve.
        // Clamp only to its actual attainable endpoints, never to guessed codes.
        double first = IccCurve(curve, 0, source), last = IccCurve(curve, 1, source);
        bool increasing = last > first;
        if (first == last) throw budget.Unsupported("GroupColorMappingNotInvertible", source);
        double y = Clamp(desired, Math.Min(first, last), Math.Max(first, last), source);
        if (y == first) return 0;
        if (y == last) return 1;
        var p = curve.Parameters.Span;
        switch (curve.Kind)
        {
            case PdfRenderIccCurveKind.Identity: return IccUnit(y, source);
            case PdfRenderIccCurveKind.Gamma:
                if (p.Length != 1 || p[0] <= 0) throw budget.Unsupported("IccInverseCurveProfile", source);
                return IccUnit(GPow(y, GDiv(1, p[0], source), source), source);
            case PdfRenderIccCurveKind.Sampled:
                int low = 0, high = curve.Count - 1;
                while (high - low > 1)
                {
                    budget.Work(4); int middle = low + (high - low) / 2;
                    double sample = IccSample(curve.Samples.Span, middle, curve.Precision, source);
                    if (increasing ? sample <= y : sample >= y) low = middle; else high = middle;
                }
                double left = IccSample(curve.Samples.Span, low, curve.Precision, source);
                double right = IccSample(curve.Samples.Span, high, curve.Precision, source);
                return IccUnit(GDiv(GAdd(low, GDiv(GSub(y, left, source), GSub(right, left, source), source), source),
                    curve.Count - 1, source), source);
            case PdfRenderIccCurveKind.Parametric:
                return IccInverseParametric(curve, y, increasing, source);
            default: throw budget.Unsupported("IccInverseCurveProfile", source);
        }
    }

    private double IccInverseParametric(PdfRenderIccCurve curve, double y, bool increasing, PdfRenderSource source)
    {
        var p = curve.Parameters.Span;
        int size = curve.Function switch { 0 => 1, 1 => 3, 2 => 4, 3 => 5, 4 => 7, _ => 0 };
        if (size == 0 || p.Length != size) throw budget.Unsupported("IccInverseCurveProfile", source);
        if (curve.Function == 0)
        {
            if (p[0] <= 0) throw budget.Unsupported("IccInverseCurveProfile", source);
            return IccUnit(GPow(y, GDiv(1, p[0], source), source), source);
        }
        bool upper = true;
        if (curve.Function is 3 or 4)
        {
            double split = p[4];
            if (split >= 1) upper = false;
            else if (split > 0)
            {
                double splitValue = IccCurve(curve, split, source);
                upper = increasing ? y >= splitValue : y <= splitValue;
            }
        }
        double slope, offset;
        if (upper)
        {
            // The admitted nontrivial inverse upper branches are affine with
            // unit gamma. Non-unit active branches have no inverse-role proof.
            if (p[0] != 1) throw budget.Unsupported("IccInverseCurveProfile", source);
            slope = p[1]; offset = p[2];
            if (curve.Function == 2) offset = GAdd(offset, p[3], source);
            if (curve.Function == 4) offset = GAdd(offset, p[5], source);
        }
        else { slope = p[3]; offset = curve.Function == 4 ? p[6] : 0; }
        if (slope == 0) throw budget.Unsupported("GroupColorMappingNotInvertible", source);
        return IccUnit(GDiv(GSub(y, offset, source), slope, source), source);
    }
}
