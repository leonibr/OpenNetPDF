using System.Runtime.CompilerServices;

namespace OpenNetPdf;

internal static partial class OptionalContentImportData
{
    private struct TreeSlot
    {
        internal object? Source, Copy;
        internal int Height;
        internal bool Active;
    }
    private struct TreeFrame
    {
        internal object Source;
        internal object? Buffer, Single;
        internal int Next, Count, Height;
    }
    private sealed partial class MergeContext
    {
        private TreeSlot[]? trees;
        private TreeFrame[]? frames;
        private int treeCount;

        private int FindTree(object value)
        {
            if (trees is null) return -1;
            int at = RuntimeHelpers.GetHashCode(value) & (trees.Length - 1);
            while (trees[at].Source is not null)
            {
                Step(); if (ReferenceEquals(trees[at].Source, value)) return at;
                at = (at + 1) & (trees.Length - 1);
            }
            return -1;
        }
        private void RememberTree(object value)
        {
            if (treeCount >= limits.MaxOptionalContentNodes) throw Limit("MaxOptionalContentNodes");
            if (trees is null || treeCount >= trees.Length / 2)
            {
                int capacity = trees is null ? 8 : trees.Length <= (1 << 28) ? trees.Length * 2 : throw Limit("MaxAccountedStorageBytes");
                var next = Array<TreeSlot>(capacity, 32);
                if (trees is not null)
                    for (var i = 0; i < trees.Length; i++)
                    {
                        Step(); var entry = trees[i]; if (entry.Source is null) continue;
                        int index = RuntimeHelpers.GetHashCode(entry.Source) & (capacity - 1);
                        while (next[index].Source is not null) { Step(); index = (index + 1) & (capacity - 1); }
                        next[index] = entry;
                    }
                trees = next;
            }
            int at = RuntimeHelpers.GetHashCode(value) & (trees!.Length - 1);
            while (trees[at].Source is not null) { Step(); at = (at + 1) & (trees.Length - 1); }
            trees[at] = new() { Source = value, Active = true }; treeCount++;
        }
        private void PushTree(object value, ref int depth)
        {
            Step(); if (depth >= limits.MaxOptionalContentDepth) throw Limit("MaxOptionalContentDepth");
            if (frames is null || depth == frames.Length)
            {
                int capacity = (int)Math.Min(limits.MaxOptionalContentDepth, Math.Max(4L, frames is null ? 4L : 2L * frames.Length));
                if (capacity <= depth) throw Limit("MaxOptionalContentDepth");
                var next = Array<TreeFrame>(capacity, 48);
                if (frames is not null)
                    for (var i = 0; i < frames.Length; i++) { Step(); next[i] = frames[i]; }
                if (frames is not null) System.Array.Clear(frames);
                frames = next;
            }
            object? buffer = null; int count;
            switch (value)
            {
                case PdfOptionalContentGroupExpression: case PdfOptionalContentOrderGroup: count = 0; break;
                case PdfOptionalContentNot: count = 1; break;
                case PdfOptionalContentAnd item: count = item.Operands.Count; buffer = Array<PdfOptionalContentExpression>(count); break;
                case PdfOptionalContentOr item: count = item.Operands.Count; buffer = Array<PdfOptionalContentExpression>(count); break;
                case PdfOptionalContentOrderFolder item: count = item.Children.Count; buffer = Array<PdfOptionalContentOrderNode>(count); break;
                default: throw Invalid();
            }
            RememberTree(value); frames![depth++] = new() { Source = value, Buffer = buffer, Count = count, Height = 1 };
        }
        private object Tree(object source)
        {
            Step(); int known = FindTree(source);
            if (known >= 0)
            {
                var slot = trees![known]; if (slot.Active || slot.Copy is null) throw Invalid(); return slot.Copy;
            }
            int depth = 0; PushTree(source, ref depth);
            try
            {
                while (depth != 0)
                {
                    Step(); var frame = frames![depth - 1];
                    if (frame.Next < frame.Count)
                    {
                        object child = frame.Source switch
                        {
                            PdfOptionalContentNot item => item.Operand,
                            PdfOptionalContentAnd item => item.Operands[frame.Next],
                            PdfOptionalContentOr item => item.Operands[frame.Next],
                            PdfOptionalContentOrderFolder item => item.Children[frame.Next],
                            _ => throw Invalid()
                        };
                        int at = FindTree(child);
                        if (at < 0) { PushTree(child, ref depth); continue; }
                        var completed = trees![at]; if (completed.Active || completed.Copy is null) throw Invalid();
                        if ((long)depth + completed.Height > limits.MaxOptionalContentDepth) throw Limit("MaxOptionalContentDepth");
                        if (frame.Buffer is PdfOptionalContentExpression[] expressions) expressions[frame.Next] = (PdfOptionalContentExpression)completed.Copy;
                        else if (frame.Buffer is PdfOptionalContentOrderNode[] order) order[frame.Next] = (PdfOptionalContentOrderNode)completed.Copy;
                        else frame.Single = completed.Copy;
                        frame.Height = Math.Max(frame.Height, completed.Height + 1); frame.Next++;
                        frames[depth - 1] = frame; continue;
                    }
                    Temp(128);
                    object result = frame.Source switch
                    {
                        PdfOptionalContentGroupExpression item => new PdfOptionalContentGroupExpression(Id(item.GroupId)),
                        PdfOptionalContentOrderGroup item => new PdfOptionalContentOrderGroup(Id(item.GroupId)),
                        PdfOptionalContentNot => new PdfOptionalContentNot((PdfOptionalContentExpression)frame.Single!),
                        PdfOptionalContentAnd => new PdfOptionalContentAnd((PdfOptionalContentExpression[])frame.Buffer!, true),
                        PdfOptionalContentOr => new PdfOptionalContentOr((PdfOptionalContentExpression[])frame.Buffer!, true),
                        PdfOptionalContentOrderFolder item => new PdfOptionalContentOrderFolder(item.Label, (PdfOptionalContentOrderNode[])frame.Buffer!, true),
                        _ => throw Invalid()
                    };
                    int slot = FindTree(frame.Source); trees![slot].Copy = result;
                    trees[slot].Height = frame.Height; trees[slot].Active = false;
                    frames[--depth] = default;
                    if (depth == 0) return result;
                }
                throw Invalid();
            }
            finally { if (frames is not null) System.Array.Clear(frames); }
        }
        private void ClearTrees()
        {
            if (trees is not null) System.Array.Clear(trees); trees = null;
            if (frames is not null) System.Array.Clear(frames); frames = null;
        }
    }
}
