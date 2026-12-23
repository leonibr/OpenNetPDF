namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // The appearance's typed Form graph has already been admitted. Follow only
    // its N/R/D roots and the recorded resource edges, never arbitrary PDF keys.
    private async ValueTask<bool> SourceLinkAppearanceHasInertOptionalContent(
        SourceNavigationContext context, Dictionary appearances, Dictionary? inheritedResources)
    {
        budget.Storage(2048, context.Origin);
        TransparencyResourceNode[]? queue = null;
        long queueStorage = 0;
        try
        {
            foreach (var pair in appearances.Items)
            {
                budget.Work(1, context.Origin);
                if (!Matches(pair.Key, "N") && !Matches(pair.Key, "R") && !Matches(pair.Key, "D")) continue;
                var value = pair.Value;
                if (value is Reference reference)
                {
                    var header = context.Asynchronous
                        ? await ReadImportObjectAsync(reference).ConfigureAwait(false)
                        : ReadImportObject(reference);
                    if (header.Stream)
                    {
                        if (header.Value is not Dictionary form) throw NavigationMalformed(context.Origin);
                        if (Contains(reference, form)) return true;
                        continue;
                    }
                    value = header.Value;
                }
                if (value is Null) continue;
                if (value is not Dictionary states) throw NavigationMalformed(context.Origin);
                foreach (var state in states.Items)
                {
                    budget.Work(1, context.Origin);
                    if (state.Value is not Reference target) throw NavigationMalformed(context.Origin);
                    var header = context.Asynchronous
                        ? await ReadImportObjectAsync(target).ConfigureAwait(false)
                        : ReadImportObject(target);
                    if (!header.Stream || header.Value is not Dictionary form) throw NavigationMalformed(context.Origin);
                    if (Contains(target, form)) return true;
                }
            }
            return false;
        }
        finally
        {
            queue = null; appearances = null!; inheritedResources = null; context = null!;
            budget.ReleaseStorage(queueStorage + 2048);
        }

        bool Contains(Reference identity, Dictionary form)
        {
            // Explicit Form resources have their own lexical graph identity.
            var inherited = TryGet(form, "Resources", out _) ? null : inheritedResources;
            TransparencyResourceNode? root = null;
            int nodes = 0;
            for (var node = transparencyResourceNodes; node is not null; node = node.Next)
            {
                budget.Work(1, context.Origin);
                if (nodes == System.Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes", context.Origin);
                nodes++;
                if (node.Identity == identity && ReferenceEquals(node.Inherited, inherited)) root = node;
            }
            if (root is null) throw new InvalidOperationException("The admitted appearance resource root is missing.");
            if (root.InertOptionalContent) return true;
            if (queue is null)
            {
                long bytes = checked(64L + (long)nodes * IntPtr.Size);
                budget.Work(nodes, context.Origin); budget.Storage(bytes, context.Origin); queueStorage = bytes;
                queue = new TransparencyResourceNode[nodes];
            }
            int count = 1; queue[0] = root;
            for (int at = 0; at < count; at++)
            {
                budget.Work(1, context.Origin); var node = queue[at];
                if (node.InertOptionalContent) return true;
                if (sourceOptionalContent is { } optional)
                    foreach (var scope in optional.InertScopes)
                    {
                        budget.Work(1, context.Origin);
                        if (ReferenceEquals(scope, node.Inherited)) return true;
                    }
                for (var edge = node.Edges; edge is not null; edge = edge.Next)
                {
                    budget.Work(1, context.Origin); bool seen = false;
                    for (int i = 0; i < count; i++)
                    {
                        budget.Work(1, context.Origin);
                        if (ReferenceEquals(queue[i], edge.Target)) { seen = true; break; }
                    }
                    if (!seen)
                    {
                        if (count == queue.Length) throw new InvalidOperationException("The admitted appearance resource graph changed.");
                        queue[count++] = edge.Target;
                    }
                }
            }
            return false;
        }
    }
}
