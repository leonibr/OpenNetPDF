namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    public PdfColorSpace AddCalGray(PdfCalGrayOptions options, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(AddCalGray), cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(options);
        var white = options.WhitePoint; var black = options.BlackPoint; var gamma = options.Gamma;
        AdmitColorDefinition(1, op); PatternNumber(gamma, nameof(options.Gamma));
        if (gamma <= 0) throw new ArgumentOutOfRangeException(nameof(options.Gamma));
        var definition = NewCieColor(ColorSpaceKind.CalGray, 1, white, black, op);
        var published = false;
        try
        {
            definition.Gamma = ColorNumbers(default, stackalloc decimal[] { gamma }, 1, op);
            var handle = PublishCieColor(definition, op); published = true; return handle;
        }
        finally { if (!published) DropColorCandidate(definition); }
    }

    public PdfColorSpace AddCalRgb(PdfCalRgbOptions options, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(AddCalRgb), cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(options);
        var white = options.WhitePoint; var black = options.BlackPoint; var gamma = options.Gamma; var matrix = options.Matrix;
        AdmitColorDefinition(3, op);
        var definition = NewCieColor(ColorSpaceKind.CalRgb, 3, white, black, op);
        var published = false;
        try
        {
            definition.Gamma = ColorNumbers(gamma, stackalloc decimal[] { 1, 1, 1 }, 3, op);
            for (var i = 0; i < 3; i++) if (definition.Gamma[i] <= 0) throw new ArgumentOutOfRangeException(nameof(options.Gamma));
            definition.Matrix = ColorNumbers(matrix, stackalloc decimal[] { 1, 0, 0, 0, 1, 0, 0, 0, 1 }, 9, op);
            var handle = PublishCieColor(definition, op); published = true; return handle;
        }
        finally { if (!published) DropColorCandidate(definition); }
    }

    public PdfColorSpace AddLab(PdfLabOptions options, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(AddLab), cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(options);
        var white = options.WhitePoint; var black = options.BlackPoint; var range = options.Range;
        AdmitColorDefinition(3, op);
        var definition = NewCieColor(ColorSpaceKind.Lab, 3, white, black, op);
        var published = false;
        try
        {
            definition.Range = ColorNumbers(range, stackalloc decimal[] { -100, 100, -100, 100 }, 4, op);
            if (definition.Range[0] > definition.Range[1] || definition.Range[2] > definition.Range[3])
                throw new ArgumentException("Lab range endpoints must be ordered.", nameof(options.Range));
            var handle = PublishCieColor(definition, op); published = true; return handle;
        }
        finally { if (!published) DropColorCandidate(definition); }
    }

    private ColorSpaceDefinition NewCieColor(ColorSpaceKind kind, int components, ReadOnlyMemory<decimal> white,
        ReadOnlyMemory<decimal> black, PatternOperation op)
    {
        op.Reserve(512); op.Charge(1);
        var definition = new ColorSpaceDefinition { Id = colorSpaceCount + 1, Kind = kind, Components = components };
        var transferred = false;
        try
        {
            definition.WhitePoint = ColorNumbers(white, default, 3, op);
            definition.BlackPoint = ColorNumbers(black, stackalloc decimal[] { 0, 0, 0 }, 3, op);
            if (definition.WhitePoint[0] <= 0 || definition.WhitePoint[1] != 1 || definition.WhitePoint[2] <= 0)
                throw new ArgumentException("White point requires X > 0, Y = 1 and Z > 0.", nameof(white));
            for (var i = 0; i < 3; i++) if (definition.BlackPoint[i] < 0) throw new ArgumentOutOfRangeException(nameof(black));
            transferred = true; return definition;
        }
        finally { if (!transferred) DropColorCandidate(definition); }
    }

    private static decimal[] ColorNumbers(ReadOnlyMemory<decimal> supplied, ReadOnlySpan<decimal> defaults, int count, PatternOperation op)
    {
        if (supplied.Length != count && !(supplied.IsEmpty && defaults.Length == count))
            throw new ArgumentException("Color definition array has an invalid length.", nameof(supplied));
        op.Reserve(ImportArrayStorage(count, sizeof(decimal))); op.Charge(count);
        var values = new decimal[count];
        var transferred = false;
        try
        {
            for (var i = 0; i < count; i++)
            { op.Charge(1); var value = supplied.IsEmpty ? defaults[i] : supplied.Span[i]; PatternNumber(value, nameof(supplied)); values[i] = value; }
            transferred = true; return values;
        }
        finally { if (!transferred) values = []; }
    }

    private PdfColorSpace PublishCieColor(ColorSpaceDefinition definition, PatternOperation op)
    {
        var handle = new PdfColorSpace(this, definition); definition.Handle = handle;
        op.Charge(2); op.Commit(); definition.Next = colorSpaces; colorSpaces = definition; colorSpaceCount++; nonDeviceColorSpaceCount++; return handle;
    }
}
