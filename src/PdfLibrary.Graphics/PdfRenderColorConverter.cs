namespace PdfLibrary;

// Only invoked for painted colors. Descriptors and palette bytes remain owned
// by Core's guarded execution; no borrowed memory is retained here.
internal sealed partial class PdfRenderColorConverter : IDisposable
{
    private const long Storage = 8192;
    private readonly IPdfRenderBudget budget;
    private readonly Action<PdfRenderColorNotice, PdfRenderSource> notice;
    private double[] inverse = [];
    private bool disposed;

    internal PdfRenderColorConverter(IPdfRenderBudget budget,
        Action<PdfRenderColorNotice, PdfRenderSource> notice)
    {
        this.budget = budget; this.notice = notice;
        budget.Check(); budget.Reserve(Storage);
        try
        {
            inverse = new double[9];
            // Compute the inverse from the declared Bradford coefficients,
            // rather than using independently rounded inverse constants.
            ReadOnlySpan<double> m = [.8951, .2664, -.1614,
                -.7502, 1.7135, .0367, .0389, -.0685, 1.0296];
            for (var r = 0; r < 3; r++)
                for (var c = 0; c < 3; c++)
                {
                    var r1 = (r + 1) % 3; var r2 = (r + 2) % 3;
                    var c1 = (c + 1) % 3; var c2 = (c + 2) % 3;
                    inverse[c * 3 + r] = Sub(Mul(m[r1 * 3 + c1], m[r2 * 3 + c2], default),
                        Mul(m[r1 * 3 + c2], m[r2 * 3 + c1], default), default);
                }
            var determinant = Add(Add(Mul(m[0], inverse[0], default),
                Mul(m[1], inverse[3], default), default), Mul(m[2], inverse[6], default), default);
            for (var i = 0; i < 9; i++) inverse[i] = Div(inverse[i], determinant, default);
        }
        catch { inverse = []; budget.Release(Storage); throw; }
    }

    internal PdfRenderColor Convert(PdfRenderColorSpace space, scoped ReadOnlySpan<double> components,
        PdfRenderingIntent intent, PdfRenderSource source)
    {
        Active(); budget.Work(1);
        if (components.Length != space.Components || (uint)intent > 3)
            throw budget.Unsupported("I47-color-component-profile", source);
        ReadOnlySpan<double> current = components;
        Span<double> expanded = stackalloc double[16];
        var depth = 0;
        while (space.Kind is PdfRenderColorSpaceKind.Indexed or PdfRenderColorSpaceKind.Separation or PdfRenderColorSpaceKind.DeviceN)
        {
            budget.Work(1);
            if (++depth > budget.MaxResourceDepth) throw budget.Limit("MaxResourceDepth");
            var baseSpace = space.Base;
            if (baseSpace is null || baseSpace.Components > expanded.Length)
                throw budget.Unsupported("I47-indexed-base-profile", source);
            if(space.Kind==PdfRenderColorSpaceKind.Indexed)
            {
                // Capture the index before replacing an aliased expanded span.
                var index=current[0];ExpandIndexed(space,index,expanded,source);
            }
            else
            {
                if(space.AllColorant)
                {double gray=1-Clamp(current[0],0,1,source);Report(PdfRenderColorNotice.AllColorantsScreenGray,source);return new(gray,gray,gray);}
                if(space.NoneColorants==(1u<<space.Components)-1)return new(0,0,0,0,NoPaint:true);
                var function=space.Tint??throw budget.Unsupported("I47-tint-converter-required",source);
                Span<double> tints=stackalloc double[16];
                for(int i=0;i<space.Components;i++)tints[i]=Clamp(current[i],0,1,source);
                EvaluateFunction(function,tints[..space.Components],expanded,source);
                Report(PdfRenderColorNotice.AlternateSpotColor,source);
            }
            space = baseSpace; current = expanded[..space.Components];
        }
        switch (space.Kind)
        {
            case PdfRenderColorSpaceKind.DeviceGray:
                var gray = Clamp(current[0], 0, 1, source);
                Report(PdfRenderColorNotice.DeviceGrayAssumption, source);
                return new(gray, gray, gray);
            case PdfRenderColorSpaceKind.DeviceRgb:
                var rgb = new PdfRenderColor(Clamp(current[0], 0, 1, source),
                    Clamp(current[1], 0, 1, source), Clamp(current[2], 0, 1, source));
                Report(PdfRenderColorNotice.DeviceRgbAssumption, source);
                return rgb;
            case PdfRenderColorSpaceKind.DeviceCmyk:
                throw budget.Unsupported("I47-cmyk-profile-required", source);
            case PdfRenderColorSpaceKind.IccBased:
                Span<double> normalized=stackalloc double[4];
                if(space.Components is not(1 or 3 or 4))throw budget.Unsupported("IccForwardProgramProfile",source);
                for(int i=0;i<space.Components;i++)
                {
                    double low=space.Domains.Span[2*i],high=space.Domains.Span[2*i+1];
                    normalized[i]=Div(Sub(Clamp(current[i],low,high,source),low,source),Sub(high,low,source),source);
                }
                return ConvertIcc(space.IccProgram??throw budget.Unsupported("I47-icc-converter-required",source),normalized[..space.Components],intent,source);
            case PdfRenderColorSpaceKind.Separation:
            case PdfRenderColorSpaceKind.DeviceN:
                throw budget.Unsupported("I47-tint-converter-required", source);
            case PdfRenderColorSpaceKind.CalGray:
            case PdfRenderColorSpaceKind.CalRgb:
            case PdfRenderColorSpaceKind.Lab:
                return Calibrated(space, current, intent, source);
            default: throw budget.Unsupported("I47-color-space-profile", source);
        }
    }

    internal void ExpandIndexed(PdfRenderColorSpace space, double index, Span<double> output,
        PdfRenderSource source)
    {
        Active(); budget.Work(1);
        var basis = space.Base;
        if (space.Kind != PdfRenderColorSpaceKind.Indexed || basis is null ||
            space.HighestIndex < 0 || space.HighestIndex > 255 || basis.Components < 1 ||
            basis.Components > 16 || output.Length < basis.Components ||
            basis.Domains.Length != 2 * basis.Components ||
            space.Lookup.Length != (space.HighestIndex + 1) * basis.Components)
            throw budget.Unsupported("I47-indexed-palette-profile", source);
        var selected = (int)Math.Floor(Add(Clamp(index, 0, space.HighestIndex, source), .5, source));
        var offset = selected * basis.Components;
        var domains = basis.Domains.Span; var lookup = space.Lookup.Span;
        for (var i = 0; i < basis.Components; i++)
        {
            budget.Work(1);
            var low = domains[2 * i]; var high = domains[2 * i + 1];
            if (!double.IsFinite(low) || !double.IsFinite(high) || low > high)
                throw budget.Unsupported("I47-indexed-base-domain", source);
            output[i] = Add(low, Mul(Div(lookup[offset + i], 255, source),
                Sub(high, low, source), source), source);
        }
    }

    private PdfRenderColor Calibrated(PdfRenderColorSpace space, ReadOnlySpan<double> values,
        PdfRenderingIntent intent, PdfRenderSource source)
    {
        Span<double> xyz = stackalloc double[3];
        CalibratedXyz(space,values,intent,source,xyz);
        return EncodeD65Xyz(xyz,source);
    }

    private void CalibratedXyz(PdfRenderColorSpace space, ReadOnlySpan<double> values,
        PdfRenderingIntent intent, PdfRenderSource source,Span<double> xyz)
    {
        var white = space.WhitePoint.Span; var black = space.BlackPoint.Span;
        if (white.Length != 3 || black.Length != 3)
            throw budget.Unsupported("I47-calibrated-parameter-profile", source);
        switch (space.Kind)
        {
            case PdfRenderColorSpaceKind.CalGray:
                if (space.Gamma.Length != 1) throw budget.Unsupported("I47-calibrated-parameter-profile", source);
                var t = Power(Clamp(values[0], 0, 1, source), space.Gamma.Span[0], source);
                for (var i = 0; i < 3; i++) xyz[i] = Mul(t, white[i], source);
                break;
            case PdfRenderColorSpaceKind.CalRgb:
                if (space.Gamma.Length != 3 || space.Matrix.Length != 9)
                    throw budget.Unsupported("I47-calibrated-parameter-profile", source);
                Span<double> powers = stackalloc double[3];
                for (var i = 0; i < 3; i++)
                    powers[i] = Power(Clamp(values[i], 0, 1, source), space.Gamma.Span[i], source);
                var matrix = space.Matrix.Span;
                for (var i = 0; i < 3; i++)
                    xyz[i] = Add(Add(Mul(matrix[i], powers[0], source),
                        Mul(matrix[3 + i], powers[1], source), source), Mul(matrix[6 + i], powers[2], source), source);
                break;
            default:
                if (space.LabRange.Length != 4) throw budget.Unsupported("I47-calibrated-parameter-profile", source);
                var range = space.LabRange.Span;
                var fy = Div(Add(Clamp(values[0], 0, 100, source), 16, source), 116, source);
                var fx = Add(fy, Div(Clamp(values[1], range[0], range[1], source), 500, source), source);
                var fz = Sub(fy, Div(Clamp(values[2], range[2], range[3], source), 200, source), source);
                xyz[0] = Mul(white[0], LabInverse(fx, source), source);
                xyz[1] = Mul(white[1], LabInverse(fy, source), source);
                xyz[2] = Mul(white[2], LabInverse(fz, source), source);
                break;
        }
        if (intent != PdfRenderingIntent.AbsoluteColorimetric)
        {
            for (var i = 0; i < 3; i++)
                xyz[i] = Div(Mul(Sub(xyz[i], black[i], source), white[i], source),
                    Sub(white[i], black[i], source), source);
            Span<double> d50 = stackalloc double[3];
            Span<double> d65 = stackalloc double[3];
            White(d50, .3457, .3585, source); White(d65, .3127, .3290, source);
            Adapt(xyz, white, d50, source); Adapt(xyz, d50, d65, source);
        }
        if (intent is PdfRenderingIntent.Perceptual or PdfRenderingIntent.Saturation)
            Report(PdfRenderColorNotice.CalibratedIntentRelativeMapping, source);
    }

    private PdfRenderColor EncodeIccXyz(Span<double> xyz,PdfRenderIccProgram program,
        PdfRenderingIntent intent,PdfRenderSource source)
    {
        IccToD65(xyz,program,intent,source);
        return EncodeD65Xyz(xyz,source);
    }
    private void IccToD65(Span<double> xyz,PdfRenderIccProgram program,
        PdfRenderingIntent intent,PdfRenderSource source)
    {
        if(intent==PdfRenderingIntent.AbsoluteColorimetric)
        {
            ReadOnlySpan<double> headerWhite=[0xF6D6/65536d,1,0xD32D/65536d];
            for(int i=0;i<3;i++)xyz[i]=Div(Mul(xyz[i],program.MediaWhite.Span[i],source),headerWhite[i],source);
        }
        ReadOnlySpan<double> iccWhite=[.9642,1,.8249];Span<double> d65=stackalloc double[3];
        White(d65,.3127,.3290,source);Adapt(xyz,iccWhite,d65,source);
    }

    private PdfRenderColor EncodeD65Xyz(ReadOnlySpan<double> xyz,PdfRenderSource source)
    {
        ReadOnlySpan<double> toRgb = [12831d / 3959, -329d / 214, -1974d / 3959,
            -851781d / 878810, 1648619d / 878810, 36519d / 878810,
            705d / 12673, -2585d / 12673, 705d / 667];
        Span<double> encoded = stackalloc double[3]; var clipped = false;
        for (var row = 0; row < 3; row++)
        {
            var linear = Dot(toRgb.Slice(row * 3, 3), xyz, source);
            clipped |= linear < 0 || linear > 1;
            linear = Clamp(linear, 0, 1, source);
            encoded[row] = linear <= .0031308 ? Mul(12.92, linear, source) :
                Sub(Mul(1.055, Power(linear, 1d / 2.4, source), source), .055, source);
        }
        if (clipped) Report(PdfRenderColorNotice.OutputGamutClipping, source);
        return new(encoded[0], encoded[1], encoded[2]);
    }

    private void Adapt(Span<double> xyz, ReadOnlySpan<double> from, ReadOnlySpan<double> to,
        PdfRenderSource source)
    {
        ReadOnlySpan<double> bradford = [.8951, .2664, -.1614,
            -.7502, 1.7135, .0367, .0389, -.0685, 1.0296];
        Span<double> cone = stackalloc double[3];
        for (var row = 0; row < 3; row++)
        {
            var m = bradford.Slice(row * 3, 3);
            cone[row] = Mul(Div(Dot(m, to, source), Dot(m, from, source), source),
                Dot(m, xyz, source), source);
        }
        for (var row = 0; row < 3; row++) xyz[row] = Dot(inverse.AsSpan(row * 3, 3), cone, source);
    }
    private void White(Span<double> white, double x, double y, PdfRenderSource source)
    {
        white[0] = Div(x, y, source); white[1] = 1;
        white[2] = Div(Sub(Sub(1, x, source), y, source), y, source);
    }
    private double LabInverse(double value, PdfRenderSource source) => value >= 6d / 29 ?
        Mul(Mul(value, value, source), value, source) :
        Mul(108d / 841, Sub(value, 4d / 29, source), source);
    private double Dot(ReadOnlySpan<double> a, ReadOnlySpan<double> b, PdfRenderSource source) =>
        Add(Add(Mul(a[0], b[0], source), Mul(a[1], b[1], source), source), Mul(a[2], b[2], source), source);
    private double Add(double a, double b, PdfRenderSource source) { budget.Work(1); return Finite(a + b, source); }
    private double Sub(double a, double b, PdfRenderSource source) { budget.Work(1); return Finite(a - b, source); }
    private double Mul(double a, double b, PdfRenderSource source) { budget.Work(1); return Finite(a * b, source); }
    private double Div(double a, double b, PdfRenderSource source) { budget.Work(1); return Finite(a / b, source); }
    private double Power(double a, double b, PdfRenderSource source) { budget.Work(1); return Finite(Math.Pow(a, b), source); }
    private double Clamp(double value, double low, double high, PdfRenderSource source)
    { budget.Work(1); return Math.Clamp(Finite(value, source), low, high); }
    private double Finite(double value, PdfRenderSource source) => double.IsFinite(value) ? value :
        throw budget.Unsupported("CalibratedMappingDegenerate", source);
    private void Report(PdfRenderColorNotice value, PdfRenderSource source)
    {
        // The orchestration sink coalesces by reason and actual source identity
        // under MaxDiagnostics. Do not discard notices from later source uses.
        budget.Work(1); notice(value, source);
    }
    private void Active()
    {
        if (disposed) throw new ObjectDisposedException(nameof(PdfRenderColorConverter));
        budget.Check();
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;ReleaseGroupColorScratch();ReleaseFunctionScratch(); Array.Clear(inverse); inverse = []; budget.Release(Storage);
    }
}
