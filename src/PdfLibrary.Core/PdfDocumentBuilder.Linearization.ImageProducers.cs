namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Image headers have at most one auxiliary reference in this selected
    // profile: a sampled image's SMask or a JBIG2 image's globals stream.
    private readonly record struct LinearizationImageHeaderSlots(int ObjectNumber,
        int ReferenceOffset = -1, int ReferenceTarget = 0,
        int ColorOffset = -1, int ColorTarget = 0, int OptionalOffset = -1, int OptionalTarget = 0);

    private void RecordLinearizationImageHeader(LinearizationImageHeaderSlots slots, long position)
    {
        if (saveLinearizationDryRun || saveLinearizationCapture is not { } capture) return;
        capture.Begin(slots.ObjectNumber, position);
        if (slots.ColorOffset >= 0) capture.Number(slots.ColorTarget, checked(position + slots.ColorOffset));
        if (slots.OptionalOffset >= 0) capture.Number(slots.OptionalTarget, checked(position + slots.OptionalOffset));
        if (slots.ReferenceOffset >= 0)
            capture.Number(slots.ReferenceTarget, checked(position + slots.ReferenceOffset));
    }

    private LinearizationImageHeaderSlots LinearizationImageMetadataSlots(PdfImage image,
        LinearizationImageHeaderSlots slots, int colorOffset, int optionalOffset)
    {
        if (image.ColorSpaceIdentity is ColorSpaceDefinition color && color.Kind > ColorSpaceKind.Cmyk)
            slots = slots with { ColorOffset = colorOffset, ColorTarget = color.Object };
        int optionalTarget = image.OptionalContentIdentity switch
        {
            NativeImageOptionalBinding native => native.Reference.Target!.SaveObject,
            OptionalContentBinding binding => binding.Object,
            _ => 0
        };
        if (optionalTarget != 0) slots = slots with { OptionalOffset = optionalOffset + " /OC ".Length, OptionalTarget = optionalTarget };
        return slots;
    }
}
