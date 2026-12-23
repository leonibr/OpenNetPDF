namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed record AssetPendingPaint(PdfAssetMetadata[] Segments, AssetClip? Clip);
    private AssetPendingPaint? assetPaintPending;
    private static bool IsAssetPaintOperator(string name) => name is "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*";

    private void ObserveAssetPaint(string name, Dictionary? resources, TextMatrix matrix,
        SourceTransparency transparency, int depth, long origin)
    {
        var pending = ObserveAssetPaintCore(name, resources, matrix, transparency, depth, origin, false);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous path asset observation suspended.");
        pending.GetAwaiter().GetResult();
    }
    private ValueTask ObserveAssetPaintAsync(string name, Dictionary? resources, TextMatrix matrix,
        SourceTransparency transparency, int depth, long origin)
        => ObserveAssetPaintCore(name, resources, matrix, transparency, depth, origin, true);

    private async ValueTask ObserveAssetPaintCore(string name, Dictionary? resources, TextMatrix matrix,
        SourceTransparency transparency, int depth, long origin, bool asynchronous)
    {
        if (!AssetObserving || (assetLimits.Kinds & PdfAssetKinds.Path) == 0) return;
        var pending = assetPaintPending ?? throw AssetMalformed(); assetPaintPending = null;
        var nextClip = assetClip; assetClip = pending.Clip;
        budget.Storage(4096);
        try
        {
            if (assetOccurrences.Count >= assetLimits.MaxOccurrences) throw budget.Limit("MaxOccurrences", origin);
            if (assetResources.Count >= assetLimits.MaxAssets) throw budget.Limit("MaxAssets", origin);
            budget.Storage(128 + 8L * pending.Segments.Length);
            var segments = new PdfAssetPathSegment[pending.Segments.Length];
            for (var i = 0; i < segments.Length; i++)
            {
                budget.Work(1, origin); var item = pending.Segments[i];
                var operation = AssetPathEntry(item, "Operator").Name ?? throw AssetMalformed();
                var coordinates = AssetPathEntry(item, "Coordinates").Items;
                var transform = AssetPathEntry(item, "Matrix").Items;
                if (transform.Count != 6) throw AssetMalformed();
                budget.Storage(192 + 8L * coordinates.Count); var values = new double[coordinates.Count];
                for (var at = 0; at < values.Length; at++)
                { budget.Work(1); values[at] = coordinates[at].Number ?? throw AssetMalformed(); }
                segments[i] = new(operation, values, new(
                    transform[0].Number!.Value, transform[1].Number!.Value, transform[2].Number!.Value,
                    transform[3].Number!.Value, transform[4].Number!.Value, transform[5].Number!.Value));
            }
            var graphics = await AssetGraphicsState(resources, transparency, asynchronous).ConfigureAwait(false);
            var strokeCommands = await AssetCommandMetadata(assetStrokeCommands, fill: true, asynchronous).ConfigureAwait(false);
            var stroke = AssetDictionary(new("InitialColorSpace", AssetName("DeviceGray")),
                new("InitialComponents", AssetNumbers(0)), new("Commands", strokeCommands));
            var line = await AssetLineState(asynchronous).ConfigureAwait(false);
            var paint = AssetDictionary(new("GraphicsState", graphics), new("StrokePaint", stroke),
                new("LineWidth", line.Width), new("LineCap", line.Cap), new("LineJoin", line.Join),
                new("MiterLimit", line.Miter), new("DashPattern", line.Dash), new("DashPhase", line.Phase),
                new("RenderingIntent", AssetName(transparency.Intent.ToString())));
            budget.Storage(256);
            var pathInfo = new PdfAssetPathInfo(name, segments, paint);
            // A painted path has no source object identity, dictionary or payload.
            var resource = new AssetResource(null, null, -1, -1) { Metadata = paint, Path = pathInfo };
            if (assetResources.Count >= assetLimits.MaxAssets) throw budget.Limit("MaxAssets", origin);
            int index = assetResources.Count; AddAssetList(assetResources, resource);
            await CompleteAssetResources(asynchronous, origin).ConfigureAwait(false);
            var dependencies = AssetDependencies(paint, -1);
            budget.Storage(128 + 4L * (depth + 1)); var invocation = new int[depth + 1];
            invocation[depth] = checked((int)assetOrdinal);
            var frame = assetForm;
            for (var at = depth - 1; at >= 0; at--)
            { budget.Work(1); if (frame is null) throw AssetMalformed(); invocation[at] = checked((int)frame.ParentOrdinal); frame = frame.Previous; }
            budget.Storage(256);
            AddAssetList(assetOccurrences, new PdfAssetOccurrence(assetOccurrences.Count, index, invocation,
                new(matrix.A, matrix.B, matrix.C, matrix.D, matrix.E, matrix.F), assetClip is not null,
                transparency.Fill != 1 || transparency.Stroke != 1 || transparency.Blend != PdfBlendMode.Normal
                    || transparency.MaskGroup is not null || assetGroup is not null, dependencies, graphics));
        }
        finally { assetClip = nextClip; pending = null!; resources = null; budget.ReleaseStorage(4096); }
    }

    private PdfAssetMetadata AssetPathEntry(PdfAssetMetadata dictionary, string key)
    {
        foreach (var entry in dictionary.Entries) { budget.Work(1); if (entry.Name == key) return entry.Value; }
        throw AssetMalformed();
    }

    private void AdmitAssetSegmentArithmetic(string name, TextMatrix matrix, double[] coordinates)
    {
        AdmitAssetMatrixArithmetic(matrix);
        foreach (var value in coordinates) { budget.Work(1); if (!double.IsFinite(value)) throw AssetMalformed(); }
        if (name == "re")
        {
            var right = coordinates[0] + coordinates[2]; var top = coordinates[1] + coordinates[3];
            Point(coordinates[0], coordinates[1]); Point(right, coordinates[1]); Point(right, top); Point(coordinates[0], top);
        }
        else for (var at = 0; at < coordinates.Length; at += 2) Point(coordinates[at], coordinates[at + 1]);
        void Point(double x, double y)
        {
            budget.Work(8); var point = matrix.Point(x, y);
            if (!double.IsFinite(point.X) || !double.IsFinite(point.Y))
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-032");
        }
    }
    private void AdmitAssetMatrixArithmetic(TextMatrix matrix)
    {
        budget.Work(6);
        if (!double.IsFinite(matrix.A) || !double.IsFinite(matrix.B) || !double.IsFinite(matrix.C)
            || !double.IsFinite(matrix.D) || !double.IsFinite(matrix.E) || !double.IsFinite(matrix.F))
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-032");
    }
}
