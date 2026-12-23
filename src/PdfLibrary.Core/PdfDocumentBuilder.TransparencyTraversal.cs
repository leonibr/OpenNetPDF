namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private struct AuthoredTransparencyFrame
    {
        internal CommandChunk? Chunk;
        internal int Next;
        internal int Depth;
    }

    private void AdmitAuthoredTransparencyTraversal(Action<long> charge, string operation, Action<Page, long>? pageInvocations = null)
    {
        if (transparencyGroupCount == 0 && copiedTransparencyGroups == 0
            && softMaskCount == 0 && copiedSoftMasks == 0)
        {
            if (pageInvocations is not null)
                for (var page = 0; page < pageCount; page++) pageInvocations(pages[page], 0);
            return;
        }
        var capacity = Math.Min(options.MaxTransparencyDepth, transparencyGroupCount) + 1L;
        if (capacity > Array.MaxLength) throw ContentLimit("MaxTransparencyDepth", operation);
        var storage = ImportArrayStorage((int)capacity, 32);
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, storage, "MaxAccountedStorageBytes", operation);
        liveStorage += storage;
        AuthoredTransparencyFrame[]? frames = null;
        try
        {
            charge(capacity); frames = new AuthoredTransparencyFrame[(int)capacity];
            for (var page = 0; page < pageCount; page++)
            {
                charge(1); var depth = 1; long commands = 0;
                long invocations = FormFlattenPageInvocations(pages[page], charge).Transparency;
                RequireCapacity(options.MaxTransparencyInvocations, invocations, "MaxTransparencyInvocations", operation);
                frames[0] = new() { Chunk = pages[page].Content?.First };
                while (depth != 0)
                {
                    charge(1); ref var frame = ref frames[depth - 1];
                    if (frame.Chunk is null) { frames[--depth] = default; continue; }
                    if (frame.Next == frame.Chunk.Count) { frame.Chunk = frame.Chunk.Next; frame.Next = 0; continue; }
                    var command = frame.Chunk.Commands[frame.Next++];
                    charge(1); commands = checked(commands + (command.Operator switch { VectorOperator.Group or VectorOperator.Image => 4, VectorOperator.ImageState => 3, VectorOperator.Text => command.Text?.Shaped is { } paint ? 12L + 2L * paint.Glyphs.Length : 7, VectorOperator.Paragraph => ParagraphNativeCommands(command.Paragraph!), VectorOperator.Clip or VectorOperator.FillPattern or VectorOperator.StrokePattern => 2, _ => 1 }));
                    RequireCapacity(options.MaxContentCommandsPerPage, commands, "MaxContentCommandsPerPage", operation);
                    var target = command.Group ?? command.Transparency?.Mask?.Group;
                    if (target is null) continue;
                    invocations = checked(invocations + 1);
                    RequireCapacity(options.MaxTransparencyInvocations, invocations, "MaxTransparencyInvocations", operation);
                    var childDepth = frame.Depth + 1;
                    RequireCapacity(options.MaxTransparencyDepth, childDepth, "MaxTransparencyDepth", operation);
                    if (depth == frames.Length) throw ContentLimit("MaxTransparencyDepth", operation);
                    frames[depth++] = new() { Chunk = target.Content?.First, Depth = childDepth };
                }
                var wrappers = (pages[page].HasScale ? 3L : 0) + (pages[page].Stamps is null ? 0 : 2L + StampCommands * (long)pages[page].StampCount + pages[page].ShapedStampCommands)
                    + (UsePatternPageScope(pages[page]) ? (pages[page].Stamps is null ? 1L : -1L) : 0);
                RequireCapacity(options.MaxContentCommandsPerPage, checked(commands + wrappers + (pages[page].Copied?.ContentCommands ?? 0)), "MaxContentCommandsPerPage", operation);
                pageInvocations?.Invoke(pages[page], invocations);
            }
        }
        finally { frames = null; liveStorage -= storage; }
    }
}
