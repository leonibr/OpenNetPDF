namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class LinearizationCatalogFamily(string key, int target)
    {
        internal readonly string Key = key;
        internal readonly int Target = target;
        internal LinearizationGroupHint Group;
        internal uint StreamNumber;
        internal int LastNumber;
        internal int[] Shared = [];
    }

    private sealed class LinearizationCatalogPlan(PdfLinearizationBudget budget,
        LinearizationCatalogFamily[] families, int[] parents, int[] embedded, long storage) : IDisposable
    {
        internal readonly LinearizationCatalogFamily[] Families = families;
        internal readonly int[] Parents = parents, Embedded = embedded;
        internal int Count;
        private long held = storage;
        internal void Reserve(long bytes) { budget.Reserve(bytes, wipe: true); held += bytes; }
        public void Dispose()
        {
            if (held == 0) return;
            foreach (var family in Families) if (family is not null) Array.Clear(family.Shared);
            Array.Clear(Families); Array.Clear(Parents); Array.Clear(Embedded);
            budget.Release(held); held = 0;
        }
    }

    private static LinearizationCatalogPlan ClassifyLinearizationCatalog(LinearizationCapture capture,
        LinearizationWalkFrame[] stack)
    {
        var budget = capture.Budget;
        int seeds = 1;
        for (var seed = capture.Families; seed is not null; seed = seed.Next)
        { budget.Work(1); seeds = checked(seeds + 1); }
        if (seeds > budget.Settings.Objects + 1L) throw budget.Limit("MaxLinearizationObjects");
        long storage = checked(384L + 12L * seeds + 4L * capture.Objects.Length);
        budget.Reserve(storage, wipe: true);
        LinearizationCatalogPlan? plan = null;
        try
        {
            budget.Work(seeds + (long)capture.Objects.Length);
            plan = new(budget, new LinearizationCatalogFamily[seeds], new int[seeds], new int[capture.Objects.Length], storage);
            // Separate B groups are indexed by physical stream identity. Other
            // categories coalesce equal keys and may union on real dependencies.
            for (var seed = capture.Families; seed is not null; seed = seed.Next)
            {
                budget.Work(1);
                if (seed.Key == "B")
                {
                    if (plan.Embedded[seed.Target] != 0) continue;
                    int family = Add(seed.Key, seed.Target); plan.Embedded[seed.Target] = family + 1;
                }
                else if (FindKey(seed.Key) < 0) Add(seed.Key, seed.Target);
            }
            foreach (var node in capture.Objects)
            {
                budget.Work(1);
                if (node?.Kind == LinearizationObjectKind.Info && FindKey("I") < 0) Add("I", node.Original);
            }
            for (int family = 0; family < plan.Count; family++)
            {
                var definition = plan.Families[family];
                int epoch = checked(3 * capture.PageObjects.Length + 1 + family);
                if (definition.Key is "B" or "I") Walk(definition.Target, family, epoch);
                else for (var seed = capture.Families; seed is not null; seed = seed.Next)
                { budget.Work(1); if (seed.Key == definition.Key) Walk(seed.Target, family, epoch); }
            }
            foreach (var node in capture.Objects)
            {
                budget.Work(1);
                if (node is not null && node.HintFamily >= 0) node.HintFamily = Root(node.HintFamily);
            }
            return plan;
        }
        catch
        {
            if (plan is null) budget.Release(storage); else plan.Dispose();
            throw;
        }

        int FindKey(string key)
        {
            for (int i = 0; i < plan!.Count; i++)
            { budget.Work(key.Length + 1L); if (plan.Families[i].Key == key) return i; }
            return -1;
        }
        int Add(string key, int target)
        {
            budget.Work(1); int index = plan!.Count++;
            plan.Reserve(96); plan.Families[index] = new(key, target); plan.Parents[index] = index;
            return index;
        }
        int Root(int index)
        {
            while (plan!.Parents[index] != index) { budget.Work(1); index = plan.Parents[index]; }
            return index;
        }
        void Walk(int original, int family, int epoch)
        {
            var root = capture.Require(original);
            if (root.VisitedPage == epoch) return;
            int depth = 0; root.VisitedPage = epoch;
            Visit(root); stack[0] = new() { Node = root, Next = root.Slots };
            while (depth >= 0)
            {
                budget.Work(1); ref var frame = ref stack[depth]; var slot = frame.Next;
                if (slot is null) { stack[depth--] = default; continue; }
                frame.Next = slot.Next;
                if (slot.Header || slot.Optional && slot.Target == 0) continue;
                var node = capture.Require(slot.Target);
                if (node.VisitedPage == epoch || node.CatalogFront || node.Kind is LinearizationObjectKind.Catalog
                    or LinearizationObjectKind.PageTree or LinearizationObjectKind.Page
                    || node.Kind == LinearizationObjectKind.Content && plan!.Families[family].Key != "B"
                    || node.Kind == LinearizationObjectKind.Info && plan!.Families[family].Key != "I"
                    || plan!.Embedded[node.Original] != 0 && plan.Families[family].Key != "B") continue;
                if (depth + 1 >= stack.Length) throw budget.Limit("MaxLinearizationDepth");
                node.VisitedPage = epoch; Visit(node);
                stack[++depth] = new() { Node = node, Next = node.Slots };
            }
            void Visit(LinearizationObject node)
            {
                budget.Work(1);
                if (node.CatalogFront || node.Kind is LinearizationObjectKind.Catalog or LinearizationObjectKind.PageTree
                    or LinearizationObjectKind.Page || node.Kind == LinearizationObjectKind.Content && plan!.Families[family].Key != "B") return;
                // F.4.6 permits a shared-only embedded stream group. Use real
                // singleton S groups for its complete closure; never mix local
                // objects and shared references in one B entry.
                if (plan!.Families[family].Key == "B") { node.HintFamily = -2; return; }
                // A real catalog reference makes even a one-page resource shared
                // with that family. Do not alter the page-use counters themselves.
                if (node.FirstPage >= 0) { node.HintFamily = -2; return; }
                if (node.HintFamily == -2) return;
                if (node.HintFamily < 0) { node.HintFamily = family; return; }
                int prior = Root(node.HintFamily), current = Root(family);
                if (prior == current) return;
                if (plan!.Families[prior].Key == "B" || plan.Families[current].Key == "B")
                    node.HintFamily = -2;
                else plan.Parents[Math.Max(prior, current)] = Math.Min(prior, current);
            }
        }
    }

    private static void FreezeLinearizationCatalogHints(LinearizationCapture capture,
        LinearizationCatalogPlan plan, LinearizationObject[] numbers, LinearizationWalkFrame[] stack)
    {
        var budget = capture.Budget;
        long allShared = 0;
        // Ownership has already been canonicalized. Accumulate each real
        // contiguous group in one pass, rather than rescanning all objects for
        // every attachment/family.
        foreach (var node in numbers)
        {
            budget.Work(1);
            if (node.HintFamily < 0 || LinearizationPartition(node) != 2) continue;
            var owner = plan.Families[node.HintFamily]; var group = owner.Group;
            if (group.Objects != 0 && node.Number != owner.LastNumber + 1)
                throw budget.Unsupported("I54-catalog-hint-profile");
            owner.Group = new(group.Objects == 0 ? (uint)node.Number : group.FirstObject, 0,
                checked(group.Objects + 1), budget.UInt32(checked(group.Length + node.Length)));
            owner.LastNumber = node.Number;
        }
        for (int family = 0; family < plan.Count; family++)
        {
            budget.Work(1); int owner = family;
            while (plan.Parents[owner] != owner) { budget.Work(1); owner = plan.Parents[owner]; }
            var definition = plan.Families[family];
            if (definition.Key == "B") definition.StreamNumber = (uint)capture.Require(definition.Target).Number;
            definition.Group = plan.Families[owner].Group;
            if (definition.Key is not ("V" or "C" or "B")) continue;
            // Shared targets are collected from the complete actual family
            // closure. Epochs are disjoint from all page and classification walks.
            int epoch = checked(3 * capture.PageObjects.Length + 1 + plan.Count + family);
            int references = 0, at = 0; int[] shared = [];
            WalkRoots(store: false);
            if (references > budget.Settings.SharedReferences - allShared) throw budget.Limit("MaxLinearizationSharedReferences");
            allShared += references;
            plan.Reserve(checked(64L + 4L * references)); budget.Work(references);
            shared = new int[references]; definition.Shared = shared;
            epoch = checked(epoch + plan.Count); WalkRoots(store: true);
            if (at != shared.Length) throw new InvalidOperationException("Catalog shared-reference count mismatch.");
            definition.Shared = shared;
            void WalkRoots(bool store)
            {
                if (definition.Key == "B") { Walk(definition.Target, store); return; }
                for (int member = 0; member < plan.Count; member++)
                {
                    budget.Work(1); int leader = member;
                    while (plan.Parents[leader] != leader) { budget.Work(1); leader = plan.Parents[leader]; }
                    if (leader != owner) continue;
                    var source = plan.Families[member];
                    if (source.Key is "B" or "I") Walk(source.Target, store);
                    else for (var seed = capture.Families; seed is not null; seed = seed.Next)
                    { budget.Work(1); if (seed.Key == source.Key) Walk(seed.Target, store); }
                }
            }
            void Walk(int original, bool store)
            {
                var root = capture.Require(original); if (root.VisitedPage == epoch) return;
                root.VisitedPage = epoch; Visit(root); int depth = 0;
                stack[0] = new() { Node = root, Next = root.Slots };
                while (depth >= 0)
                {
                    budget.Work(1); ref var frame = ref stack[depth]; var slot = frame.Next;
                    if (slot is null) { stack[depth--] = default; continue; }
                    frame.Next = slot.Next; if (slot.Header || slot.Optional && slot.Target == 0) continue;
                    var node = capture.Require(slot.Target);
                    if (node.VisitedPage == epoch || node.CatalogFront || node.Kind is LinearizationObjectKind.Catalog
                        or LinearizationObjectKind.PageTree or LinearizationObjectKind.Page
                        || node.Kind == LinearizationObjectKind.Content && definition.Key != "B"
                        || node.Kind == LinearizationObjectKind.Info && definition.Key != "I"
                        || plan.Embedded[node.Original] != 0 && definition.Key != "B") continue;
                    if (depth + 1 >= stack.Length) throw budget.Limit("MaxLinearizationDepth");
                    node.VisitedPage = epoch; Visit(node); stack[++depth] = new() { Node = node, Next = node.Slots };
                }
                void Visit(LinearizationObject node)
                {
                    budget.Work(1);
                    if (!node.CatalogFront && node.Kind is not LinearizationObjectKind.Catalog
                        and not LinearizationObjectKind.PageTree and not LinearizationObjectKind.Page
                        && (node.Kind != LinearizationObjectKind.Content || definition.Key == "B"))
                    {
                        if (node.SharedIdentifier < 0) return;
                        if (store) shared[at++] = node.SharedIdentifier;
                        else references = checked(references + 1);
                    }
                }
            }
        }
    }
}
