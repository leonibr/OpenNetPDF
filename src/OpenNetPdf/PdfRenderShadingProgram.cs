namespace OpenNetPdf;

// Immutable source facts, borrowed during one guarded render. Function-array
// order and native component domains remain intact until after evaluation.
internal sealed record PdfRenderShadingProgram(int Type, PdfRenderColorSpace Space,
    PdfRenderFunctionProgram[] Functions, bool FunctionArray,
    ReadOnlyMemory<double> Domain, ReadOnlyMemory<double> Coordinates,
    PdfRenderMatrix DomainMatrix, bool ExtendStart, bool ExtendEnd,
    ReadOnlyMemory<double> Background, PdfRenderRectangle? Box, PdfRenderSource Source)
{
    internal PdfRenderMeshProgram? Mesh {get;init;}
}

// Direct sh uses the invocation CTM and ignores Background. A shading pattern
// binds its matrix to its defining content's initial coordinate system.
internal sealed record PdfRenderShadingPaint(PdfRenderShadingProgram Program,
    PdfRenderMatrix ToPage, bool Pattern,
    PdfRenderCompositeState? CompositeOverride = null, PdfRenderingIntent? IntentOverride = null);
