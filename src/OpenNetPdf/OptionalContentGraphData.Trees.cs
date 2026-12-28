namespace OpenNetPdf;

internal static partial class OptionalContentGraphData
{
    private struct CopyFrame
    {
        internal object? Source, Buffer, Single;
        internal int Next, Count, Height;
    }

    private sealed partial class CopyContext
    {
        private CopyFrame[]? frames;

        private void GrowFrames(int needed)
        {
            if (frames is not null && needed <= frames.Length) return;
            int capacity = (int)Math.Min(limits.MaxOptionalContentDepth,
                Math.Max(4L, frames is null ? 4L : 2L * frames.Length));
            if (capacity < needed) throw Limit("MaxOptionalContentDepth");
            long bytes = checked(64L + 48L * capacity);
            Step(checked(2L * capacity)); storage(bytes);
            CopyFrame[]? candidate = null; bool adopted = false;
            try
            {
                candidate = new CopyFrame[capacity];
                if (frames is not null)
                    for (int i = 0; i < frames.Length; i++) { Step(); candidate[i] = frames[i]; }
                var old = frames; long released = frameStorage;
                frames = candidate; candidate = null; frameStorage = bytes; adopted = true;
                if (old is not null) System.Array.Clear(old); old = null;
                if (released != 0) storage(-released);
            }
            finally
            {
                if (candidate is not null) System.Array.Clear(candidate); candidate = null;
                if (!adopted) storage(-bytes);
            }
        }

        private void PushTree(object? source, ref int depth)
        {
            if (source is null) throw Changed();
            Depth(checked(depth + 1)); Node();
            int count; object? buffer = null;
            switch (source)
            {
                case PdfOptionalContentGroupExpression:
                case PdfOptionalContentOrderGroup:
                    count = 0; break;
                case PdfOptionalContentNot:
                    count = 1; break;
                case PdfOptionalContentAnd conjunction:
                    count = conjunction.Operands.Count;
                    if (count < 1) throw Changed();
                    buffer = OwnedArray<PdfOptionalContentExpression>(count); break;
                case PdfOptionalContentOr disjunction:
                    count = disjunction.Operands.Count;
                    if (count < 1) throw Changed();
                    buffer = OwnedArray<PdfOptionalContentExpression>(count); break;
                case PdfOptionalContentOrderFolder folder:
                    count = folder.Children.Count;
                    buffer = OwnedArray<PdfOptionalContentOrderNode>(count); break;
                default: throw Changed();
            }
            GrowFrames(depth + 1); Remember(source, null, 0, active: true);
            frames![depth++] = new CopyFrame { Source = source, Buffer = buffer, Count = count, Height = 1 };
        }

        private object Tree(object? source)
        {
            if (source is null) throw Changed();
            int known = Find(source);
            if (known >= 0)
            {
                if (slots![known].Active) throw Changed();
                Depth(slots[known].Height); return slots[known].Copy ?? throw Changed();
            }
            int depth = 0; PushTree(source, ref depth);
            try
            {
                while (depth != 0)
                {
                    Step(); var frame = frames![depth - 1];
                    if (frame.Next < frame.Count)
                    {
                        object? child = frame.Source switch
                        {
                            PdfOptionalContentNot negation => negation.Operand,
                            PdfOptionalContentAnd conjunction => conjunction.Operands[frame.Next],
                            PdfOptionalContentOr disjunction => disjunction.Operands[frame.Next],
                            PdfOptionalContentOrderFolder folder => folder.Children[frame.Next],
                            _ => throw Changed()
                        };
                        if (child is null) throw Changed();
                        int at = Find(child);
                        if (at < 0) { PushTree(child, ref depth); continue; }
                        var copied = slots![at];
                        if (copied.Active || copied.Copy is null) throw Changed();
                        long path = (long)depth + copied.Height;
                        if (path > limits.MaxOptionalContentDepth) throw Limit("MaxOptionalContentDepth");
                        Step();
                        if (frame.Buffer is PdfOptionalContentExpression[] expressions)
                            expressions[frame.Next] = copied.Copy as PdfOptionalContentExpression ?? throw Changed();
                        else if (frame.Buffer is PdfOptionalContentOrderNode[] order)
                            order[frame.Next] = copied.Copy as PdfOptionalContentOrderNode ?? throw Changed();
                        else frame.Single = copied.Copy as PdfOptionalContentExpression ?? throw Changed();
                        frame.Height = Math.Max(frame.Height, checked(copied.Height + 1));
                        frame.Next++; frames[depth - 1] = frame; continue;
                    }
                    object result;
                    switch (frame.Source)
                    {
                        case PdfOptionalContentGroupExpression group:
                            string expressionId = Text(group.GroupId); Own(64);
                            result = new PdfOptionalContentGroupExpression(expressionId); break;
                        case PdfOptionalContentOrderGroup group:
                            string orderId = Text(group.GroupId); Own(64);
                            result = new PdfOptionalContentOrderGroup(orderId); break;
                        case PdfOptionalContentNot:
                            Own(64); result = new PdfOptionalContentNot((PdfOptionalContentExpression)frame.Single!); break;
                        case PdfOptionalContentAnd:
                            Own(96); result = new PdfOptionalContentAnd((PdfOptionalContentExpression[])frame.Buffer!, true); break;
                        case PdfOptionalContentOr:
                            Own(96); result = new PdfOptionalContentOr((PdfOptionalContentExpression[])frame.Buffer!, true); break;
                        case PdfOptionalContentOrderFolder folder:
                            string? label = NullableText(folder.Label); Own(112);
                            result = new PdfOptionalContentOrderFolder(label, (PdfOptionalContentOrderNode[])frame.Buffer!, true); break;
                        default: throw Changed();
                    }
                    int completed = Find(frame.Source!);
                    slots![completed].Copy = result; slots[completed].Height = frame.Height; slots[completed].Active = false;
                    frames[--depth] = default;
                    if (depth == 0) return result;
                }
                throw Changed();
            }
            finally
            {
                if (frames is not null)
                    for (int i = 0; i < depth; i++) frames[i] = default;
            }
        }
    }
}
