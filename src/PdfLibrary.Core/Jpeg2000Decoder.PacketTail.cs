namespace PdfLibrary;

internal sealed partial class Jpeg2000Decoder
{
    // A final packet can end inside its header (B.11). Header parsing is a
    // transaction over tag trees and block state, rather than error recovery.
    private readonly record struct NodeUndo(TagTree Tree, int Index, int Low, int Value);
    private readonly record struct BlockUndo(Block Block, int ZeroPlanes, int Passes,
        long LBlock, int Segments, int LastPasses, bool Included);
    private Buffer<NodeUndo>? nodeUndo;
    private Buffer<BlockUndo>? blockUndo;
    private bool journalHeader;

    private sealed class PacketHeaderEnd(bool packed, int position) : Exception
    {
        internal bool Packed { get; } = packed;
        internal int Position { get; } = position;
    }
    private PacketHeaderEnd HeaderEnd(bool packed, int position)
    { Hold(256); return new PacketHeaderEnd(packed, position); }

    private void RememberNode(TagTree tree, int index)
    {
        if (journalHeader) nodeUndo!.Add(new NodeUndo(tree, index, tree.Low[index], tree.Values[index]));
    }
    private void RememberBlock(Block block)
    {
        if (!journalHeader) return;
        blockUndo!.Add(new BlockUndo(block, block.ZeroPlanes, block.Passes, block.LBlock,
            block.Segments.Count, block.Segments.Count == 0 ? 0 : block.Segments.Items[block.Segments.Count - 1].Passes,
            block.Included));
    }
    private void RollbackHeader()
    {
        for (var i = nodeUndo!.Count - 1; i >= 0; i--)
        {
            budget.Work();
            var entry = nodeUndo.Items[i];
            entry.Tree.Low[entry.Index] = entry.Low; entry.Tree.Values[entry.Index] = entry.Value;
        }
        for (var i = blockUndo!.Count - 1; i >= 0; i--)
        {
            budget.Work();
            var entry = blockUndo.Items[i]; var block = entry.Block;
            block.ZeroPlanes = entry.ZeroPlanes; block.Passes = entry.Passes;
            block.LBlock = entry.LBlock; block.Included = entry.Included;
        }
        RestoreCodeSegments();
    }
    private void RestoreCodeSegments()
    {
        for (var i = blockUndo!.Count - 1; i >= 0; i--)
        {
            budget.Work();
            var entry = blockUndo.Items[i]; var block = entry.Block;
            for (var k = entry.Segments; k < block.Segments.Count; k++)
            {
                budget.Work();
                block.Segments.Items[k] = null!;
                // Newly created segment and its still-empty piece buffer.
                Refund(256);
            }
            block.Segments.Count = entry.Segments;
            if (entry.Segments != 0) block.Segments.Items[entry.Segments - 1].Passes = entry.LastPasses;
        }
    }

    private int NextHeaderBoundary(int[] boundaries, int count, int position, int end)
    {
        var low = 0; var high = count;
        while (low < high)
        {
            budget.Work();
            var middle = low + (high - low) / 2;
            if (boundaries[middle] <= position) low = middle + 1; else high = middle;
        }
        return low < count ? Math.Min(end, boundaries[low]) : end;
    }
}
