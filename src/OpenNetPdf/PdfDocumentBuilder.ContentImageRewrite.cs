namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed record RootImageInvocation(byte[] Program, int Start, int End,
        CopiedPdfObject? Image, CopiedPdfValue? Binding, PageImage? Overlay = null);

    private RootImageInvocation ReadRootImageInvocation(ContentInventoryContext context,
        CopiedPdfPage copied, int selectedOrdinal, int initialOrdinal)
    {
        byte[] program = ReadContentInventoryProgram(context, copied.Contents);
        using var tokens = new ContentInventoryTokens(context, program);
        context.Storage(128);
        var operands = new List<CopiedPdfValue>();
        int ordinal = initialOrdinal, operandStart = -1;
        try
        {
            while (true)
            {
                var token = tokens.Next();
                if (token.Text.Length == 0) break;
                if (tokens.IsValue(token))
                {
                    if (operandStart < 0) operandStart = checked((int)token.Offset);
                    context.Grow(operands, operands.Count + 1);
                    operands.Add(tokens.Read(token));
                    continue;
                }
                context.Command();
                int current = ordinal++;
                if (current == selectedOrdinal)
                {
                    if (token.Text != "Do" || operands.Count != 1 || operands[0].Kind != CopiedPdfKind.Name)
                        throw context.Malformed();
                    if (ContentImageOverlay(context, copied.Resources, operands[0].Bytes) is { } overlay)
                    {
                        context.Storage(80);
                        return new(program, operandStart >= 0 ? operandStart : checked((int)token.Offset),
                            tokens.Position, null, null, overlay);
                    }
                    var selected = ContentInventoryResource(context, copied.Resources, "XObject", operands[0].Bytes);
                    if (selected.Kind != CopiedPdfKind.Reference || selected.Target is not { } image
                        || image.Stream is null && image.ContentEditImage is null)
                        throw context.Malformed();
                    if (image.StreamKind != CopiedPdfStreamKind.Image) throw context.Unsupported();
                    if (image.ContentEditImage is not null)
                    {
                        context.Storage(80);
                        return new(program, operandStart >= 0 ? operandStart : checked((int)token.Offset),
                            tokens.Position, image, null);
                    }
                    var dictionary = CopiedDereference(image.Value, context.Work);
                    if (dictionary.Kind != CopiedPdfKind.Dictionary) throw context.Malformed();
                    var subtype = ContentInventoryField(context, dictionary, "Subtype");
                    if (subtype is null || CopiedDereference(subtype, context.Work) is not { Kind: CopiedPdfKind.Name } imageType ||
                        !imageType.Bytes.AsSpan().SequenceEqual("Image"u8)) throw context.Malformed();
                    var mask = ContentInventoryField(context, dictionary, "ImageMask");
                    if (mask is not null)
                    {
                        var flag = CopiedDereference(mask, context.Work);
                        if (flag.Kind != CopiedPdfKind.Boolean) throw context.Malformed();
                        if (flag.Integer == 1) throw context.Unsupported();
                    }
                    var binding = ContentInventoryField(context, dictionary, "OC");
                    context.Storage(80);
                    return new(program, operandStart >= 0 ? operandStart : checked((int)token.Offset),
                        tokens.Position, image, binding);
                }
                operands.Clear(); operandStart = -1;
            }
            if (operands.Count != 0) throw context.Malformed();
            throw new InvalidOperationException("The selected root image invocation no longer exists.");
        }
        finally { operands.Clear(); }
    }
}
