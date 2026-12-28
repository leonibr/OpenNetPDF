namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private int AppendLinearizationResourceOptionalReference(Span<char> buffer, int length,
        object? binding, long? origin)
    {
        if (binding is null) return length;
        int number;
        if (binding is NativeImageOptionalBinding native)
        {
            if (native.Reference.Target is not { SaveObject: > 0 } target)
                throw new InvalidOperationException("The copied optional-content binding was not numbered.");
            number = target.SaveObject;
        }
        else if (binding is OptionalContentBinding { Object: > 0 } optional) number = optional.Object;
        else throw new InvalidOperationException("The optional-content object binding was not numbered.");
        length = Append(buffer, length, " /OC ");
        length = FormatColorPatternReference(buffer, length, number, origin);
        return Append(buffer, length, " 0 R");
    }
}
