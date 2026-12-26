namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private static readonly decimal[] PatternUnitDomain = [0, 1];

    public PdfShading AddAxialGradient(PdfShadingOptions options, ReadOnlyMemory<decimal> coordinates,
        ReadOnlyMemory<PdfGradientStop> stops, PdfGradientOptions? gradient = null, CancellationToken cancellationToken = default)
        => AddStopGradient(options, coordinates, stops, gradient, 2, cancellationToken);

    public PdfShading AddRadialGradient(PdfShadingOptions options, ReadOnlyMemory<decimal> coordinates,
        ReadOnlyMemory<PdfGradientStop> stops, PdfGradientOptions? gradient = null, CancellationToken cancellationToken = default)
        => AddStopGradient(options, coordinates, stops, gradient, 3, cancellationToken);

    private PdfShading AddStopGradient(PdfShadingOptions options, ReadOnlyMemory<decimal> coordinates,
        ReadOnlyMemory<PdfGradientStop> stops, PdfGradientOptions? gradient, int type, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, type == 2 ? "AddAxialGradient" : "AddRadialGradient", token, AuthorizationAccess.General);
        var shading = ShadingBase(options, type, op); var count = stops.Length;
        if (count < 2) throw new ArgumentException("At least two gradient stops are required.", nameof(stops));
        RequireCapacity(this.options.MaxGradientStops, count, "MaxGradientStops", op.Name);
        var first = gradient?.DomainStart ?? 0; var last = gradient?.DomainEnd ?? 1;
        PatternNumber(first, nameof(gradient)); PatternNumber(last, nameof(gradient));
        if (first >= last) throw new ArgumentException("Gradient domain must increase.", nameof(gradient));
        // A type-2 function's Domain clips x; it never normalizes x. A native
        // one-child type-3 wrapper maps a nonunit interval to [0,1] exactly.
        var wrapper = count > 2 || first != 0 || last != 1;
        var needed = count - 1 + (wrapper ? 1 : 0); AdmitPatternFunctions(needed, op);
        var colorCount = PatternComponents(shading);
        if (count > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", op.Name);
        op.Charge(3L * count);
        op.Reserve(ImportArrayStorage(count, IntPtr.Size) + ImportArrayStorage(count, sizeof(decimal))
            + ImportArrayStorage(count - 1, IntPtr.Size));
        var colors = new decimal[count][]; var positions = new decimal[count];
        for (var i = 0; i < count; i++)
        {
            op.Charge(1); var stop = stops.Span[i]; var position = stop.Position; PatternNumber(position, nameof(stops));
            if (position < 0 || position > 1 || i != 0 && position <= positions[i - 1]) throw new ArgumentException("Stop positions must strictly increase.", nameof(stops));
            positions[i] = position; colors[i] = op.Copy(stop.Color);
            if (colors[i].Length != colorCount) throw new ArgumentException("Stop colors must match the shading.", nameof(stops));
            for (var j = 0; j < colors[i].Length; j++) { op.Charge(1); ValidateColorComponent(shading.ColorSpaceHandle, j, colors[i][j], nameof(stops)); }
        }
        if (positions[0] != 0 || positions[^1] != 1) throw new ArgumentException("Stops must cover [0,1].", nameof(stops));
        var children = new FunctionDefinition[count - 1];
        for (var i = 0; i < children.Length; i++)
        { op.Charge(1); children[i] = CreateExponential(PatternUnitDomain, colors[i], colors[i + 1], 1, default, patternFunctionCount + i + 1, op); }
        FunctionDefinition selected;
        if (!wrapper) selected = children[0];
        else
        {
            op.Reserve(512 + ImportArrayStorage(2, sizeof(decimal)) + ImportArrayStorage(count - 2, sizeof(decimal))
                + ImportArrayStorage(2 * (count - 1), sizeof(decimal)));
            var bounds = new decimal[count - 2]; var encode = new decimal[2 * (count - 1)];
            for (var i = 0; i < bounds.Length; i++)
            {
                op.Charge(1); bounds[i] = checked(first + positions[i + 1] * (last - first));
            }
            for (var i = 0; i < children.Length; i++) { op.Charge(1); encode[2 * i + 1] = 1; }
            selected = new() { Id = patternFunctionCount + needed, Type = 3, Domain = [first, last], Range = [],
                Bounds = bounds, Encode = encode, Children = children, Shape = new(1, colorCount, (double)first, (double)last), Depth = 2 };
        }
        ConfigureLinearShading(shading, coordinates, selected,
            new PdfGradientOptions { DomainStart = first, DomainEnd = last, ExtendStart = gradient?.ExtendStart ?? false, ExtendEnd = gradient?.ExtendEnd ?? false }, op);
        RequireCapacity(this.options.MaxPatternDepth, shading.Depth, "MaxPatternDepth", op.Name);
        var handle = new PdfShading(this, shading); shading.Handle = handle;
        // Temporary stop snapshots coexist with the retained function snapshots
        // until every publication prerequisite is complete.
        long scratch = ImportArrayStorage(count, IntPtr.Size) + ImportArrayStorage(count, sizeof(decimal));
        foreach (var color in colors) { op.Charge(1); scratch += ImportArrayStorage(color.Length, sizeof(decimal)); }
        if (!wrapper) scratch += ImportArrayStorage(count - 1, IntPtr.Size);
        op.Charge(colors.Length); Array.Clear(colors); colors = []; positions = [];
        op.Release(scratch); op.Charge(needed + 4L); op.Commit();
        foreach (var child in children) PublishFunction(child);
        if (wrapper) PublishFunction(selected);
        shading.Next = patternShadings; patternShadings = shading; patternShadingCount++;
        if (shading.ColorSpaceHandle is null) colorDeviceMask |= colorCount == 1 ? 1 : colorCount == 3 ? 2 : 4;
        return handle;
    }
}
