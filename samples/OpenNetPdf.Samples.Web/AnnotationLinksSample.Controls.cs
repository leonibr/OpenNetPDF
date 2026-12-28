namespace OpenNetPdf.Samples.Web;

internal static partial class AnnotationLinksSample
{
    internal static readonly string[] Controls = ["empty-rectangle", "nonfinite-rectangle", "stroke-fit", "quad-outside", "quad-nonconvex", "invalid-highlight", "unsafe-uri", "unknown-name", "wrong-subtype", "locked-remove", "locked-bulk", "annotation-index"];

    internal static object Control(string control, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var builder = Builder(); builder.AddPage(PdfPageSize.Letter);
        if (control == "wrong-subtype")
            builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(40, 400, 80, 440)), token);
        if (control is "locked-remove" or "locked-bulk")
            builder.AddAnnotation(0, new PdfLinkAnnotationDefinition(
                new(new(60, 540, 520, 700), new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit))))
                { Flags = PdfAnnotationFlags.Print | PdfAnnotationFlags.Locked }, token);

        var before = Snapshot(builder, 1, token);
        var rectangle = control switch
        {
            "empty-rectangle" => new PdfPageBox(60, 540, 60, 700),
            "nonfinite-rectangle" => new PdfPageBox(double.NaN, 540, 520, 700),
            "stroke-fit" => new PdfPageBox(60, 540, 62, 542),
            _ => new PdfPageBox(60, 540, 520, 700)
        };
        PdfNavigationTarget target = control switch
        {
            "unsafe-uri" => new PdfUriTarget("javascript:alert(1)"),
            "unknown-name" => new PdfNamedDestinationTarget("missing-local-destination"),
            _ => new PdfPageDestinationTarget(new(0, PdfDestinationKind.Fit))
        };
        var definition = new PdfLinkAnnotationDefinition(new(rectangle, target))
        {
            Border = new(4),
            HighlightMode = control == "invalid-highlight" ? (PdfLinkHighlightMode)999 : PdfLinkHighlightMode.None,
            Quads = control switch
            {
                "quad-outside" => [new(new(10, 570), new(280, 570), new(280, 610), new(10, 610))],
                "quad-nonconvex" => [new(new(80, 570), new(280, 610), new(280, 570), new(80, 610))],
                _ => []
            }
        };
        try
        {
            // Only the owning attempted edit is caught; all valid setup is above.
            if (control == "annotation-index") builder.RemoveAnnotation(0, 99, token);
            else if (control == "locked-bulk") builder.SetPageLinks(0, [], token);
            else if (control == "locked-remove") builder.RemoveAnnotation(0, 0, token);
            else if (control == "wrong-subtype") builder.ReplaceAnnotation(0, 0, definition, token);
            else builder.AddAnnotation(0, definition, token);
        }
        catch (ArgumentOutOfRangeException ex) when (control == "annotation-index" && ex.ParamName == "annotationIndex")
        { return Result(ex.GetType().Name, ex.ParamName); }
        catch (InvalidOperationException ex) when (control is "locked-remove" or "locked-bulk")
        { return Result(ex.GetType().Name, null); }
        catch (ArgumentException ex) when (control is not("annotation-index" or "locked-remove" or "locked-bulk") && ex.ParamName == "annotation")
        { return Result(ex.GetType().Name, ex.ParamName); }
        throw new InvalidOperationException("The attempted edit did not produce its selected refusal.");

        object Result(string exceptionType, string? parameter) => new
        {
            status = "Implemented — verification deferred", control,
            operation = control is "locked-remove" or "annotation-index" ? "RemoveAnnotation"
                : control == "locked-bulk" ? "SetPageLinks"
                : control == "wrong-subtype" ? "ReplaceAnnotation" : "AddAnnotation",
            exceptionType, parameter, before, after = Snapshot(builder, 1, token),
            note = "The URI is rejected inert input, never executed. Snapshots are observations without rollback assertions. Unexpected diagnostics and cancellation propagate."
        };
    }
}
