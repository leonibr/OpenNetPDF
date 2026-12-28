namespace OpenNetPdf.Samples.Web;

internal static partial class StructureObjectsSample
{
    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(180)); token = deadline.Token;
        if (control is "inverse-array" or "inverse-owner" or "extra-render" or "overlap" or "duplicate-objr")
            return await NativeControl(control, asynchronous, token).ConfigureAwait(false);
        if (control is "component-cut" or "id-collision") return await ImportControl(control, asynchronous, token).ConfigureAwait(false);
        using var builder = Builder(control == "object-quota"); using var foreign = Builder();
        var first = builder.AddPage(PdfPageSize.Letter); var second = builder.AddPage(PdfPageSize.Letter);
        var image = await Image(builder, asynchronous, token).ConfigureAwait(false);
        first.DrawImage(image, 50, 500, 100, 100, token);
        bool multi = control is "missing-render-page" or "object-quota";
        if (multi) second.DrawImage(image, 50, 500, 100, 100, token);
        var document = Document(builder, token);
        var element = control == "wrong-role" ? builder.AddStructureElement(new("P"), document, token) : Figure(builder, document, token);
        var foreignFigure = Figure(foreign, Document(foreign, token), token);
        if (control is "duplicate-association" or "draw-extra-page" or "remove-associated-page")
            builder.AssociateStructureImage(element, image, [0], token);
        var before = Snapshot(builder, 2, token); object? diagnostic = null;
        try {
            if (control == "draw-extra-page") second.DrawImage(image, 50, 500, 100, 100, token);
            else if (control == "remove-associated-page") builder.RemovePage(0, token);
            else builder.AssociateStructureImage(control == "wrong-owner" ? foreignFigure : element, image,
                control == "duplicate-page" ? [0, 0] : control == "object-quota" ? [0, 1] : [0], token);
        }
        catch (ArgumentException error) when (error.GetType() == typeof(ArgumentException) &&
            (control is "wrong-owner" or "wrong-role" && error.ParamName == "element" ||
             control is "duplicate-page" or "missing-render-page" && error.ParamName == "pageIndexes"))
        { diagnostic = new { exception = error.GetType().Name, error.ParamName }; }
        catch (InvalidOperationException error) when (control == "duplicate-association" && error.GetType() == typeof(InvalidOperationException))
        { diagnostic = new { exception = error.GetType().Name }; }
        catch (PdfException error) when (control == "object-quota" && error.Code == "ResourceLimitExceeded" &&
            error.FeatureId == "PDF-080" && error.LimitName == "MaxStructureContentItems" && error.Operation == "AssociateStructureImage")
        { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        catch (PdfException error) when (control is "draw-extra-page" or "remove-associated-page" &&
            error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-055" && error.LimitName is null &&
            error.Operation == (control == "draw-extra-page" ? "DrawImage" : "RemovePage") &&
            error.Data["PdfLibrary.UnsupportedBoundary"] as string == (control == "draw-extra-page" ? "I46-object-rendering-domain" : "I46-structure-page-removal"))
        { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        if (diagnostic is null) throw new InvalidOperationException("The whole-object refusal unexpectedly succeeded.");
        return new { status = "Implemented — verification deferred", control, asynchronous, diagnostic, before,
            after = Snapshot(builder, 2, token), qualification = "Valid setup is outside the narrow mutation catch. Authoring is synchronous for either I/O selection. Detached observations are not rollback assertions; unrelated failures and cancellation propagate." };
    }

    private static async Task<object> NativeControl(string control, bool asynchronous, CancellationToken token)
    {
        using var input = new MemoryStream(NativeInput(control), false);
        PdfDocument? source = null; object? diagnostic = null;
        string operation = asynchronous ? "OpenAsync" : "Open";
        string code = control is "inverse-array" or "inverse-owner" ? "MalformedInput" : "UnsupportedFeature";
        string? boundary = control switch { "extra-render" => "I46-object-rendering-domain", "overlap" => "I46-object-overlap", "duplicate-objr" => "I46-object-duplicate-page-reference", _ => null };
        try { source = await Open(input, asynchronous, token).ConfigureAwait(false); }
        catch (PdfException error) when (error.Code == code && error.FeatureId == "PDF-055" && error.Operation == operation && error.LimitName is null &&
            (boundary is null || error.Data["PdfLibrary.UnsupportedBoundary"] as string == boundary))
        { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        finally { if (source is not null) await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        if (diagnostic is null) throw new InvalidOperationException("The original native whole-object refusal unexpectedly succeeded.");
        return new { status = "Implemented — verification deferred", control, asynchronous, diagnostic,
            qualification = "Original fixed source and owning Open/OpenAsync diagnostic. No generic open failure is treated as success; requests and output checks remain unexecuted." };
    }

    private static async Task<object> ImportControl(string control, bool asynchronous, CancellationToken token)
    {
        using var input = new MemoryStream(NativeInput(control), false);
        var source = await Open(input, asynchronous, token).ConfigureAwait(false);
        using var builder = Builder(); object? diagnostic = null, original;
        var before = Snapshot(builder, 0, token);
        try {
            original = await Snapshot(source, asynchronous, token).ConfigureAwait(false);
            string operation = asynchronous ? "ImportPagesAsync" : "ImportPages";
            string boundary = control == "component-cut" ? "I46-structure-component-cut" : "I46-structure-id-collision";
            try { await Import(builder, source, control == "component-cut" ? [0] : [0, 1, 0, 1], asynchronous, token).ConfigureAwait(false); }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-055" && error.Operation == operation && error.LimitName is null &&
                error.Data["PdfLibrary.UnsupportedBoundary"] as string == boundary)
            { diagnostic = new { error.Code, error.FeatureId, error.Operation, error.LimitName }; }
            if (diagnostic is null) throw new InvalidOperationException("The whole-object import refusal unexpectedly succeeded.");
        }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        return new { status = "Implemented — verification deferred", control, asynchronous, diagnostic, original, before,
            after = Snapshot(builder, 0, token), qualification = "Valid source acquisition and detached inventory precede the narrow import catch. Component cuts and exact ID collisions are not silently pruned or renamed. No atomicity assertion or output validation ran." };
    }
}
