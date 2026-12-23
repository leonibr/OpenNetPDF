namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Called only for unpublished candidates, before PatternOperation refunds.
    // Registered profiles/alternates are borrowed and must not be mutated here.
    private static void DropColorCandidate(ColorSpaceDefinition definition)
    {
        definition.WhitePoint = definition.BlackPoint = definition.Gamma = definition.Matrix = definition.Range = [];
        definition.Lookup = [];
        definition.Colorants = []; definition.Tint = null;
        if (definition.Attributes is { } attributes) DropDeviceNAttributes(attributes);
        definition.Attributes = null;
        definition.Profile = null; definition.Alternate = definition.Next = definition.IccStreamOwner = null;
        definition.Handle = null; definition.Object = 0; definition.ObjectBytes = 0; definition.Used = false;
        definition.IccStreamObject = 0; definition.IccObjectBytes = definition.IccEncodedBytes = 0; definition.IccEncodedTrailer = 0;
    }
}
