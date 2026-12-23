namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed record ContentFormCall(byte[] Program, int Start, int End, string ResourceName);

    private ContentFormCall ReadContentFormCall(ContentInventoryContext context, CopiedPdfPage copied,
        int selectedOrdinal, int initialOrdinal, PathEditMatrix inheritedMatrix, bool inheritedAssociation,
        out CopiedPdfObject form, out CopiedPdfValue resources, out PathEditMatrix matrix, out bool associated)
    {
        byte[] program = ReadContentInventoryProgram(context, copied.Contents);
        using var tokens = new ContentInventoryTokens(context, program);
        context.Storage(256);
        var operands = new List<CopiedPdfValue>();
        var graphics = new List<PathEditMatrix>();
        var marked = new List<bool>();
        matrix = inheritedMatrix; associated = inheritedAssociation;
        int ordinal = initialOrdinal, start = -1;
        try
        {
            while (true)
            {
                var token = tokens.Next(); if (token.Text.Length == 0) break;
                if (tokens.IsValue(token))
                {
                    if (start < 0) start = checked((int)token.Offset);
                    context.Grow(operands, operands.Count + 1); operands.Add(tokens.Read(token)); continue;
                }
                context.Command(); int current = ordinal++;
                switch (token.Text)
                {
                    case "q": context.Grow(graphics, graphics.Count + 1); graphics.Add(matrix); break;
                    case "Q":
                        if (graphics.Count == 0) throw context.Malformed();
                        matrix = graphics[^1]; graphics.RemoveAt(graphics.Count - 1); break;
                    case "cm":
                        if (operands.Count != 6) throw context.Malformed();
                        matrix = new PathEditMatrix(Number(0), Number(1), Number(2), Number(3), Number(4), Number(5)).Then(matrix);
                        break;
                    case "m": case "l": case "c": case "v": case "y": case "h":
                    case "s": case "b": case "b*": context.Segment(); break;
                    case "re": context.Segment(5); break;
                    case "BMC": case "BDC":
                    {
                        if (operands.Count != (token.Text == "BMC" ? 1 : 2)) throw context.Malformed();
                        context.Grow(marked, marked.Count + 1); marked.Add(associated);
                        if (operands.Count == 2)
                        {
                            var properties = operands[1];
                            if (properties.Kind == CopiedPdfKind.Name) properties = ContentInventoryResource(context, copied.Resources, "Properties", properties.Bytes);
                            associated |= ContentInventoryField(context, properties, "ActualText") is not null
                                || ContentInventoryField(context, properties, "MCID") is not null;
                        }
                        break;
                    }
                    case "EMC":
                        if (marked.Count == 0) throw context.Malformed();
                        associated = marked[^1]; marked.RemoveAt(marked.Count - 1); break;
                }
                if (current == selectedOrdinal)
                {
                    if (token.Text != "Do" || operands.Count != 1 || operands[0].Kind != CopiedPdfKind.Name) throw context.Malformed();
                    var value = ContentInventoryResource(context, copied.Resources, "XObject", operands[0].Bytes);
                    if (value.Kind != CopiedPdfKind.Reference || value.Target is not { Stream: not null } target
                        || target.StreamKind is not (CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance)) throw context.Unsupported();
                    form = target;
                    resources = ContentInventoryField(context, target.Value, "Resources") is { } own
                        ? CopiedDereference(own, context.Work) : copied.Resources;
                    if (ContentInventoryField(context, target.Value, "Matrix") is { } rawMatrix)
                    {
                        var values = CopiedDereference(rawMatrix, context.Work);
                        if (values.Kind != CopiedPdfKind.Array || values.Items.Length != 6) throw context.Malformed();
                        context.Work(48);
                        matrix = new PathEditMatrix(Scalar(0), Scalar(1), Scalar(2), Scalar(3), Scalar(4), Scalar(5)).Then(matrix);
                        double Scalar(int i)
                        { var number = CopiedDereference(values.Items[i], context.Work); return number.Kind == CopiedPdfKind.Number && double.IsFinite(number.Real) ? number.Real : throw context.Malformed(); }
                    }
                    context.Storage(128);
                    return new(program, start < 0 ? checked((int)token.Offset) : start, tokens.Position,
                        System.Text.Encoding.Latin1.GetString(operands[0].Bytes));
                }
                operands.Clear(); start = -1;
            }
            throw new InvalidOperationException("The selected Form invocation changed.");
        }
        finally { operands.Clear(); graphics.Clear(); marked.Clear(); }
        double Number(int index)
        { context.Work(); var value = operands[index]; return value.Kind == CopiedPdfKind.Number && double.IsFinite(value.Real) ? value.Real : throw context.Malformed(); }
    }

    private void PublishContentImageReplacement(Page page, ImageEditReplacement? plan)
    {
        if (plan is null) return;
        if (plan.Registrations is not null) images = plan.Registrations;
        if (plan.NewUse is { } use)
        {
            if (lastUsedImage is null) usedImages = use; else lastUsedImage.Next = use;
            lastUsedImage = use; usedImageCount++; usedImageObjectCount += use.Image.ObjectCount;
        }
        else if (plan.Use.Id <= 0)
        { plan.Use.Id = ++usedImageCount; usedImageObjectCount += plan.Use.Image.ObjectCount; }
        if (plan.NewMembership is { } membership)
        { if (plan.PreviousMembership is null) page.Images = membership; else plan.PreviousMembership.Next = membership; }
    }
}
