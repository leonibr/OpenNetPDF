namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private int AppendOptionalObjectReference(Span<char> buffer, int length, object? binding, bool record = true)
    {
        if (binding is null) return length;
        if (binding is NativeImageOptionalBinding native)
        {
            if (native.Reference.Target is not { SaveObject: > 0 } target)
                throw new InvalidOperationException("The copied optional-content binding was not numbered.");
            return AppendLinearizationObjectReference(buffer, Append(buffer, length, " /OC "), target.SaveObject, record);
        }
        if (binding is not OptionalContentBinding optional || optional.Object <= 0)
            throw new InvalidOperationException("The optional-content object binding was not numbered.");
        return AppendLinearizationObjectReference(buffer, Append(buffer, length, " /OC "), optional.Object, record);
    }
}
