namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class AuthoredInventoryFrame(DrawingSurface surface, int ordinal, AuthoredInventoryFrame? parent)
    {
        internal readonly DrawingSurface Surface = surface;
        internal readonly AuthoredInventoryFrame? Parent = parent;
        internal CommandChunk? Chunk = surface.Content?.First;
        internal int Index, Ordinal = ordinal;
        internal bool HasPath;
    }

    private int ReadAuthoredContentInventory(ContentInventoryContext context, DrawingSurface surface, int ordinal)
    {
        AuthoredInventoryFrame? frame = null;
        long framesStorage = 0;
        context.Storage(2048);
        try
        {
            context.Storage(256); framesStorage += 256;
            frame = new(surface, ordinal, null);
            Span<char> buffer = stackalloc char[512];
            while (frame is not null)
            {
                context.Work();
                if (frame.Chunk is null)
                {
                    int next = frame.Ordinal;
                    frame = frame.Parent;
                    framesStorage -= 256; context.Storage(-256);
                    if (frame is null) return next;
                    context.Exit(); continue;
                }
                if (frame.Index == frame.Chunk.Count)
                { frame.Chunk = frame.Chunk.Next; frame.Index = 0; continue; }
                var command = frame.Chunk.Commands[frame.Index++];
                if (command.Paragraph is { } paragraph)
                {
                    frame.Ordinal = ReadAuthoredParagraphInventory(context, paragraph, frame.Surface, frame.Ordinal);
                    continue;
                }
                if (command.Text is { } run)
                {
                    frame.Ordinal = ReadAuthoredTextInventory(context, run, frame.Surface, frame.Ordinal);
                    continue;
                }
                context.Work(512);
                int length = command.Operator == VectorOperator.Image
                    ? FormatImageCommand(command, buffer) : FormatCommand(command, buffer);
                long textStorage = ImportArrayStorage(length + 1, sizeof(char));
                string? skeleton = null;
                context.Storage(textStorage);
                int start = frame.Ordinal;
                try
                {
                    skeleton = new string(buffer[..length]);
                    frame.Ordinal = AdvanceAuthoredInventory(context, start, skeleton);
                }
                finally { skeleton = null; context.Storage(-textStorage); }
                switch (command.Operator)
                {
                    case VectorOperator.StructureBegin:
                        if (ReferenceEquals(frame.Surface, context.Page))
                        {
                            context.AuthoredStructureAssociated = true;
                            context.AuthoredMcid = command.StructureMcid;
                            context.AuthoredMcidScopes++;
                        }
                        break;
                    case VectorOperator.StructureEnd:
                        if (ReferenceEquals(frame.Surface, context.Page))
                        {
                            context.AuthoredStructureAssociated = false;
                            context.AuthoredMcid = null;
                            context.AuthoredMcidScopes = 0;
                        }
                        break;
                    case VectorOperator.Move: case VectorOperator.Line: case VectorOperator.Curve: case VectorOperator.Close:
                        context.Segment(); frame.HasPath = true; break;
                    case VectorOperator.Fill: case VectorOperator.Stroke:
                        if (frame.HasPath)
                            context.Add(PdfContentElementKind.Path,
                                command.Operator == VectorOperator.Stroke ? "S" : command.Rule == PdfFillRule.Nonzero ? "f" : "f*",
                                start, frame.Surface, frame.Surface,
                                authoredChunk: frame.Chunk, authoredIndex: frame.Index - 1);
                        frame.HasPath = false; break;
                    case VectorOperator.Clip: case VectorOperator.End:
                        frame.HasPath = false; break;
                    case VectorOperator.Image:
                        context.Add(PdfContentElementKind.Image, "Do", checked(start + 2), frame.Surface, frame.Surface,
                            width: command.Image!.Image.PixelWidth, height: command.Image.Image.PixelHeight,
                            authoredChunk: frame.Chunk, authoredIndex: frame.Index - 1);
                        break;
                    case VectorOperator.Group:
                        context.Enter(checked(start + 2));
                        context.Storage(256); framesStorage += 256;
                        frame = new(command.Group!, 0, frame);
                        break;
                }
            }
            return ordinal;
        }
        finally
        {
            frame = null;
            context.Storage(-framesStorage); context.Storage(-2048);
        }
    }

    private int AdvanceAuthoredInventory(ContentInventoryContext context, int ordinal, string skeleton)
    {
        int count = ContentInventoryOperatorCount(context, skeleton);
        for (int i = 0; i < count; i++) context.Command();
        return checked(ordinal + count);
    }

    private int ReadStampContentInventory(ContentInventoryContext context, Page page, int ordinal, PdfStampLayer layer)
    {
        for (var stamp = page.Stamps; stamp is not null; stamp = stamp.Next)
        {
            context.Work(); if (stamp.Layer != layer) continue;
            if (stamp.FlattenPaint is not null)
                ordinal = ReadFormFlattenContentInventory(context, stamp, ordinal);
            else if (stamp.Paragraph is { } paragraph)
            {
                ordinal = AdvanceAuthoredInventory(context, ordinal, "q /G gs 0 0 0 rg 1 0 0 1 0 0 cm");
                ordinal = ReadAuthoredParagraphInventory(context, paragraph, stamp, ordinal);
                ordinal = AdvanceAuthoredInventory(context, ordinal, "Q");
            }
            else if (stamp.ShapedRun is { } shaped)
            {
                ordinal = AdvanceAuthoredInventory(context, ordinal, "q /G gs 0 0 0 rg 1 0 0 1 0 0 cm");
                ordinal = ReadAuthoredTextInventory(context, shaped, stamp, ordinal);
                ordinal = AdvanceAuthoredInventory(context, ordinal, "Q");
            }
            else
            {
                ordinal = AdvanceAuthoredInventory(context, ordinal,
                    "q /G gs 0 0 0 rg BT /F 1 Tf 0 Tr 0 Tc 0 Tw 100 Tz 0 Ts 1 0 0 1 0 0 Tm");
                int show = ordinal;
                ordinal = AdvanceAuthoredInventory(context, ordinal, stamp.EditShow ?? "<> Tj");
                context.Add(PdfContentElementKind.Text, stamp.EditShow is null ? "Tj" : "TJ", show, stamp, page,
                    text: stamp.EditedText ?? AuthoredBasicInventoryText(context, stamp.Codes));
                ordinal = AdvanceAuthoredInventory(context, ordinal, "ET Q");
            }
        }
        return ordinal;
    }
}
