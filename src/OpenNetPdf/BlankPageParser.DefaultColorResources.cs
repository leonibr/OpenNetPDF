using System.Buffers;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed class SourceDefaultScope(Dictionary resources, SourceDefaultScope? next)
    {
        internal readonly Dictionary Resources = resources;
        internal readonly SourceDefaultScope? Next = next;
        internal SourceColorSpaceDefinition? Gray, Rgb, Cmyk;
    }

    private sealed class SourceDefaultUse(Dictionary? resources, SourceColorSpaceDefinition node,
        bool allowDefaults, int depth, SourceDefaultUse? next)
    {
        internal readonly Dictionary? Resources = resources;
        internal readonly SourceColorSpaceDefinition Node = node;
        internal readonly bool AllowDefaults = allowDefaults;
        internal readonly int Depth = depth;
        internal readonly SourceDefaultUse? Next = next;
    }

    private struct SourceDefaultFrame
    {
        internal SourceColorSpaceDefinition? Node;
        internal Dictionary? Colorants, Process;
        internal bool AllowDefaults;
        internal int Prefix, Depth, Stage, ColorantIndex, ParentEdges;
    }

    private SourceDefaultScope? sourceDefaultScopes;
    private SourceDefaultUse? sourceDefaultUses;
    private Dictionary? sourceImageColorResources;

    private void ResetDefaultColorResources()
    {
        sourceDefaultScopes = null;
        sourceDefaultUses = null;
        sourceImageColorResources = null;
    }

    private SourceDefaultScope? FindDefaultScope(Dictionary resources, long origin)
    {
        for (var item = sourceDefaultScopes; item is not null; item = item.Next)
        {
            budget.Work(1, origin);
            if (ReferenceEquals(item.Resources, resources)) return item;
        }
        return null;
    }

    private SourceDefaultUse? FindDefaultUse(Dictionary? resources, SourceColorSpaceDefinition node,
        bool allowDefaults, long origin)
    {
        for (var item = sourceDefaultUses; item is not null; item = item.Next)
        {
            budget.Work(1, origin);
            if (ReferenceEquals(item.Resources, resources) && ReferenceEquals(item.Node, node)
                && item.AllowDefaults == allowDefaults) return item;
        }
        return null;
    }

    private void DefaultDepth(int depth, int prefix, long origin)
    {
        budget.Work(1, origin);
        if ((long)depth + prefix + sourceColorDepth >
            ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorSpaceDepth)
            throw budget.Limit("MaxColorSpaceDepth", origin);
    }

    private void DefaultMapShape(SourceColorSpaceDefinition node, int components, long origin)
    {
        if (node.Components != components || node.Kind is SourceColorSpaceKind.Lab or SourceColorSpaceKind.Indexed)
            throw MalformedColor(origin);
    }

    private static SourceColorSpaceDefinition? DefaultReplacement(SourceDefaultScope? scope,
        SourceColorSpaceDefinition node)
        => node.Kind == SourceColorSpaceKind.Gray ? scope?.Gray
            : node.Kind == SourceColorSpaceKind.Rgb ? scope?.Rgb
            : node.Kind == SourceColorSpaceKind.Cmyk ? scope?.Cmyk : null;

    private bool PushDefaultFrame(Span<SourceDefaultFrame> frames, ref int count, Dictionary? resources,
        SourceColorSpaceDefinition node, bool allowDefaults, int prefix, int edges, long origin)
    {
        var cached = FindDefaultUse(resources, node, allowDefaults, origin);
        if (cached is not null)
        {
            DefaultDepth(cached.Depth, prefix, origin);
            if (count != 0) frames[count - 1].Depth = Math.Max(frames[count - 1].Depth,
                checked(cached.Depth + edges));
            return false;
        }
        DefaultDepth(node.Depth, prefix, origin);
        for (int i = 0; i < count; i++)
        {
            budget.Work(1, origin);
            if (ReferenceEquals(frames[i].Node, node) && frames[i].AllowDefaults == allowDefaults)
                throw MalformedColor(origin);
        }
        if (count == frames.Length) throw budget.Limit("MaxColorSpaceDepth", origin);
        frames[count++] = new SourceDefaultFrame
        {
            Node = node, AllowDefaults = allowDefaults, Prefix = prefix,
            Depth = node.Depth, ParentEdges = edges
        };
        return true;
    }

    private void CompleteDefaultFrame(SourceDefaultFrame[] frames, ref int count,
        Dictionary? resources, long origin)
    {
        var frame = frames[count - 1];
        DefaultDepth(frame.Depth, frame.Prefix, origin);
        ColorDefinitionStorage(128, origin);
        sourceDefaultUses = new SourceDefaultUse(resources, frame.Node!, frame.AllowDefaults,
            frame.Depth, sourceDefaultUses);
        frames[--count] = default;
        if (count != 0) frames[count - 1].Depth = Math.Max(frames[count - 1].Depth,
            checked(frame.Depth + frame.ParentEdges));
    }

    private Value? DefaultColorantAt(Dictionary dictionary, int index, long origin)
    {
        // SortedDictionary enumeration owns a traversal stack. Reserve a conservative
        // per-entry upper bound before creating it; no enumerator crosses an await.
        long storage = checked(128L + dictionary.Items.Count * 32L);
        budget.Storage(storage, origin);
        try
        {
            int at = 0;
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin);
                if (at++ == index) return pair.Value;
            }
            return null;
        }
        finally { budget.ReleaseStorage(storage); }
    }

    private SourceDefaultFrame[] DefaultFrames(out long storage, long origin)
        => DefaultFrames(out storage, out _, origin, pooled: false);

    private SourceDefaultFrame[] DefaultFrames(out long storage, out int maximum, long origin, bool pooled)
    {
        maximum = ColorResourceLimits.From(budget.Limits, budget.ImportColorLimits).MaxColorSpaceDepth;
        storage = checked(64L + 128L * maximum);
        budget.Storage(storage, origin);
        try { return pooled ? ArrayPool<SourceDefaultFrame>.Shared.Rent(maximum) : new SourceDefaultFrame[maximum]; }
        catch { budget.ReleaseStorage(storage); throw; }
    }
}
