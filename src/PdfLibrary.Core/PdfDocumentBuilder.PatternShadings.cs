namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class ShadingDefinition
    {
        internal required int Id, Type;
        internal required PdfPatternColorSpace Space;
        internal ColorSpaceDefinition? ColorSpaceHandle;
        internal required decimal[] Bounds, Background, Coordinates, Domain, Matrix, Decode;
        internal FunctionDefinition? Function;
        internal byte[] Payload = [];
        internal bool AntiAlias, ExtendStart, ExtendEnd, Used;
        internal int BitsCoordinate, BitsComponent, BitsFlag, VerticesPerRow, Depth, Object;
        internal PdfShading? Handle;
        internal ShadingDefinition? Next;
        internal long EncodedBytes, ObjectBytes;
        internal uint EncodedTrailer;
    }

    private ShadingDefinition? patternShadings;

    private ShadingDefinition RequireShading(PdfShading handle)
    {
        ArgumentNullException.ThrowIfNull(handle);
        if (!ReferenceEquals(handle.Owner, this) || handle.Identity is not ShadingDefinition definition || !ReferenceEquals(definition.Handle, handle))
            throw new ArgumentException("Shading belongs to a different builder.", nameof(handle));
        return definition;
    }

    private static int PatternComponents(PdfPatternColorSpace space) => space switch
    { PdfPatternColorSpace.DeviceGray => 1, PdfPatternColorSpace.DeviceRgb => 3, PdfPatternColorSpace.DeviceCmyk => 4, _ => throw new ArgumentOutOfRangeException(nameof(space)) };

    private static int PatternComponents(ShadingDefinition shading) => shading.ColorSpaceHandle?.Components ?? PatternComponents(shading.Space);

    private decimal[] PatternBounds(PdfPageBox box, PatternOperation op)
    {
        ArgumentNullException.ThrowIfNull(box); op.Reserve(ImportArrayStorage(4, sizeof(decimal)));
        var result = new decimal[4]; result[0] = Bound(box.Left); result[1] = Bound(box.Bottom);
        result[2] = Bound(box.Right); result[3] = Bound(box.Top);
        if (result[2] <= result[0] || result[3] <= result[1]) throw new ArgumentException("Bounds must have positive dimensions.", nameof(box));
        return result;
        decimal Bound(double number)
        {
            op.Charge(1);
            if (!double.IsFinite(number) || number < -1_000_000 || number > 1_000_000) throw new ArgumentOutOfRangeException(nameof(box));
            var value = (decimal)number; PatternNumber(value, nameof(box));
            if ((double)value != number) throw new ArgumentOutOfRangeException(nameof(box)); return value;
        }
    }

    private decimal[] PatternMatrix(ReadOnlyMemory<decimal> input, PatternOperation op)
    {
        var matrix = op.Copy(input);
        if (matrix.Length != 6 || matrix[0] * matrix[3] == matrix[1] * matrix[2])
            throw new ArgumentException("A nonsingular six-entry matrix is required.", nameof(input));
        // Admission includes the inverse envelope; no renderer allocates from it.
        var determinant = checked(matrix[0] * matrix[3] - matrix[1] * matrix[2]);
        CheckInverse(matrix[3] / determinant); CheckInverse(-matrix[1] / determinant);
        CheckInverse(-matrix[2] / determinant); CheckInverse(matrix[0] / determinant);
        CheckInverse((matrix[2] * matrix[5] - matrix[3] * matrix[4]) / determinant);
        CheckInverse((matrix[1] * matrix[4] - matrix[0] * matrix[5]) / determinant);
        return matrix;
        void CheckInverse(decimal value) { op.Charge(1); if (value < -1_000_000 || value > 1_000_000) throw new ArgumentOutOfRangeException(nameof(input)); }
    }

    private ShadingDefinition ShadingBase(PdfShadingOptions selected, int type, PatternOperation op)
    {
        ArgumentNullException.ThrowIfNull(selected);
        RequireCapacity(options.MaxShadings, (long)patternShadingCount + copiedShadingCount + 1, "MaxShadings", op.Name);
        var color = selected.ColorSpaceHandle is { } handle ? RequireColorSpace(handle) : null;
        if (color?.Kind == ColorSpaceKind.Indexed) throw new ArgumentException("Indexed cannot be a shading color space.", nameof(selected));
        var components = color?.Components ?? PatternComponents(selected.ColorSpace); op.Reserve(768);
        if (color is null) _ = AdmitAuthoredDeviceColor(components, op.Name);
        var bounds = PatternBounds(selected.Bounds, op); var background = op.Copy(selected.Background);
        if (background.Length != 0 && background.Length != components) throw new ArgumentException("Background must match its color space.", nameof(selected));
        for (var i = 0; i < background.Length; i++) { op.Charge(1); ValidateColorComponent(color, i, background[i], nameof(selected.Background)); }
        return new() { Id = patternShadingCount + 1, Type = type, Space = selected.ColorSpace, Bounds = bounds,
            ColorSpaceHandle = color, Background = background, AntiAlias = selected.AntiAlias, Coordinates = [], Domain = [], Matrix = [], Decode = [] };
    }

    private PdfShading PublishShading(ShadingDefinition definition, PatternOperation op, long data = 0)
    {
        RequireCapacity(options.MaxPatternDepth, definition.Depth, "MaxPatternDepth", op.Name);
        var handle = new PdfShading(this, definition); definition.Handle = handle;
        op.Charge(2); op.Commit(); definition.Next = patternShadings; patternShadings = definition;
        patternShadingCount++; patternDataBytes += data;
        if (definition.ColorSpaceHandle is null) colorDeviceMask |= PatternComponents(definition.Space) == 1 ? 1 : PatternComponents(definition.Space) == 3 ? 2 : 4;
        return handle;
    }

    public PdfShading AddAxialShading(PdfShadingOptions options, ReadOnlyMemory<decimal> coordinates,
        PdfFunction function, PdfGradientOptions? gradient = null, CancellationToken cancellationToken = default)
        => AddLinearShading(options, coordinates, function, gradient, 2, cancellationToken);

    public PdfShading AddRadialShading(PdfShadingOptions options, ReadOnlyMemory<decimal> coordinates,
        PdfFunction function, PdfGradientOptions? gradient = null, CancellationToken cancellationToken = default)
        => AddLinearShading(options, coordinates, function, gradient, 3, cancellationToken);

    private PdfShading AddLinearShading(PdfShadingOptions options, ReadOnlyMemory<decimal> coordinates,
        PdfFunction function, PdfGradientOptions? gradient, int type, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, type == 2 ? "AddAxialShading" : "AddRadialShading", token, AuthorizationAccess.General);
        var definition = ShadingBase(options, type, op);
        ConfigureLinearShading(definition, coordinates, RequireFunction(function), gradient, op);
        return PublishShading(definition, op);
    }

    private void ConfigureLinearShading(ShadingDefinition definition, ReadOnlyMemory<decimal> coordinates,
        FunctionDefinition function, PdfGradientOptions? gradient, PatternOperation op)
    {
        var input = op.Copy(coordinates);
        if (input.Length != (definition.Type == 2 ? 4 : 6)) throw new ArgumentException("Coordinate arity does not match the shading.", nameof(coordinates));
        if (definition.Type == 2 && input[0] == input[2] && input[1] == input[3]) throw new ArgumentException("An axial gradient requires distinct endpoints.", nameof(coordinates));
        if (definition.Type == 3 && (input[2] < 0 || input[5] < 0)) throw new ArgumentOutOfRangeException(nameof(coordinates));
        var first = gradient?.DomainStart ?? 0; var last = gradient?.DomainEnd ?? 1;
        PatternNumber(first, nameof(gradient)); PatternNumber(last, nameof(gradient));
        if (first >= last || function.Shape.Inputs != 1 || function.Shape.Outputs != PatternComponents(definition)
            || first < function.Domain[0] || last > function.Domain[1]) throw new ArgumentException("Function dimensions/domain do not match the shading.", nameof(function));
        op.Reserve(ImportArrayStorage(2, sizeof(decimal)));
        definition.Coordinates = input; definition.Function = function; definition.Domain = [first, last];
        definition.ExtendStart = gradient?.ExtendStart ?? false; definition.ExtendEnd = gradient?.ExtendEnd ?? false;
        definition.Depth = checked(function.Depth + 1);
    }

    public PdfShading AddFunctionShading(PdfShadingOptions options, PdfFunction function,
        ReadOnlyMemory<decimal> domain, ReadOnlyMemory<decimal> matrix, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, "AddFunctionShading", cancellationToken, AuthorizationAccess.General);
        var definition = ShadingBase(options, 1, op); var f = RequireFunction(function);
        var d = op.Copy(domain);
        if (f.Type != 0 || f.Shape.Inputs != 2 || f.Shape.Outputs != PatternComponents(definition) || d.Length != 4
            || d[0] >= d[1] || d[2] >= d[3] || d[0] < f.Domain[0] || d[1] > f.Domain[1] || d[2] < f.Domain[2] || d[3] > f.Domain[3])
            throw new ArgumentException("A compatible two-input sampled function and contained domain are required.", nameof(function));
        definition.Function = f; definition.Domain = d; definition.Matrix = PatternMatrix(matrix, op); definition.Depth = checked(f.Depth + 1);
        return PublishShading(definition, op);
    }

    public PdfShading AddMeshShading(PdfShadingOptions options, PdfMeshShadingOptions mesh,
        ReadOnlyMemory<byte> encodedMesh, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, "AddMeshShading", cancellationToken, AuthorizationAccess.General);
        ArgumentNullException.ThrowIfNull(mesh); var type = (int)mesh.Type;
        if (type is < 4 or > 7) throw new ArgumentOutOfRangeException(nameof(mesh.Type));
        var definition = ShadingBase(options, type, op);
        RequireCapacity(this.options.MaxPatternDataBytes - patternDataBytes - copiedPatternDataBytes, encodedMesh.Length, "MaxPatternDataBytes", op.Name);
        var decode = op.Copy(mesh.Decode); var payload = op.Copy(encodedMesh);
        var function = mesh.Function is null ? null : RequireFunction(mesh.Function);
        var facts = op.Facts(decode);
        var coordinate = mesh.BitsPerCoordinate; var component = mesh.BitsPerComponent;
        var flag = mesh.BitsPerFlag; var vertices = mesh.VerticesPerRow;
        PatternMeshData.Validate(type, coordinate, component, flag, vertices, facts,
            PatternComponents(definition), function?.Shape, payload, this.options.MaxMeshRecords, op.Budget);
        op.DropFacts(facts);
        definition.Function = function; definition.Decode = decode; definition.Payload = payload;
        definition.BitsCoordinate = coordinate; definition.BitsComponent = component;
        definition.BitsFlag = flag; definition.VerticesPerRow = vertices; definition.Depth = checked((function?.Depth ?? 0) + 1);
        return PublishShading(definition, op, payload.Length);
    }
}
