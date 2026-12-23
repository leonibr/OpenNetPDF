namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private static async ValueTask<LinearizationLayout> PlanLinearizationLayout(LinearizationCapture capture, bool asynchronous)
    {
        var budget = capture.Budget;
        int pageCount = capture.PageObjects.Length;
        long temporary = checked(1088L + pageCount + 24L * budget.Settings.Depth);
        budget.Reserve(temporary, wipe: true);
        LinearizationWalkFrame[]? stack = null; byte[]? anchorBytes = null; bool[]? localContents = null;
        LinearizationObject[]? numbers = null;
        LinearizationPageHint[]? pageHints = null;
        LinearizationGroupHint[]? groups = null;
        LinearizationCatalogPlan? catalog = null;
        LinearizationSharedUse[]? selected = null;
        long retained = 0, facts = 0;
        try
        {
            stack = new LinearizationWalkFrame[budget.Settings.Depth]; anchorBytes = new byte[128]; localContents = new bool[pageCount];
            capture.End(capture.Spool.Position);
            int currentPage = 0, mode = 0, references = 0, atReference = 0;
            Action<LinearizationObject, byte, bool> visit = (node, numerator, first) =>
            {
                budget.Work(1);
                if (mode == 0)
                { if (first) { if (node.Uses == 0) node.FirstPage = currentPage; node.Uses++; } }
                else if (node.SharedIdentifier >= 0)
                {
                    if (mode == 1) { if (first) references++; }
                    else if (first)
                    { node.HintReferenceIndex = atReference; selected![atReference++] = new(node.SharedIdentifier, numerator); }
                    else
                    {
                        int index = node.HintReferenceIndex;
                        selected![index] = selected[index] with { Numerator = Math.Min(selected[index].Numerator, numerator) };
                    }
                }
            };
            for (currentPage = 0; currentPage < pageCount; currentPage++)
                WalkLinearizationPage(capture, currentPage, currentPage, stack, visit);
            catalog = ClassifyLinearizationCatalog(capture, stack);
            foreach (var node in capture.Objects)
            {
                budget.Work(1);
                if (node?.Kind == LinearizationObjectKind.Content && node.FirstPage >= 0
                    && LinearizationPartition(node) is 0 or 4) localContents[node.FirstPage] = true;
            }
            // Every page has an explicit typed optional anchor slot. Only blank
            // or shared-only pages activate it; other slots stay legal whitespace.
            for (int page = 0; page < pageCount; page++)
            {
                var root = capture.Require(capture.PageObjects[page]);
                if (root.Anchor is not { } slot) throw new InvalidOperationException("A page producer omitted its typed anchor slot.");
                if (localContents[page]) continue;
                int id = checked(capture.OriginalSlots + page);
                capture.Begin(id, capture.Spool.Position);
                await WriteLinearizationAnchor(capture, id, anchorBytes, asynchronous).ConfigureAwait(false);
                capture.End(capture.Spool.Position);
                var anchor = capture.Require(id);
                anchor.Kind = LinearizationObjectKind.Content; anchor.ContentOrder = -1;
                anchor.ContentPage = anchor.FirstPage = page; anchor.Uses = 1; slot.Target = id;
            }
            capture.Freeze();
            if (capture.ObjectCount > budget.Settings.Objects - 2) throw budget.Limit("MaxLinearizationObjects");
            long retainedBytes = checked(16384L + 64 + 8L * capture.ObjectCount);
            budget.Reserve(retainedBytes, wipe: true); retained = retainedBytes;
            numbers = new LinearizationObject[capture.ObjectCount];
            int index = 0;
            foreach (var node in capture.Objects) { budget.Work(1); if (node is not null) numbers[index++] = node; }
            SortLinearizationObjects(numbers, budget);
            int lowCount = 0;
            while (lowCount < numbers.Length && LinearizationPartition(numbers[lowCount]) < 3) { budget.Work(1); lowCount++; }
            for (int i = 0; i < numbers.Length; i++)
            { budget.Work(1); numbers[i].Number = i < lowCount ? i + 1 : i + 2; }
            int firstPageStart = lowCount;
            while (firstPageStart < numbers.Length && (numbers[firstPageStart].Kind == LinearizationObjectKind.Catalog || numbers[firstPageStart].CatalogFront))
            { budget.Work(1); firstPageStart++; }
            if (firstPageStart >= numbers.Length || numbers[firstPageStart].Original != capture.PageObjects[0])
                throw budget.Unsupported("I54-layout-profile");
            int prefix = 0;
            while (firstPageStart + prefix < numbers.Length && pageCount != 1 && numbers[firstPageStart + prefix].Uses == 1 && numbers[firstPageStart + prefix].HintFamily != -2)
            { budget.Work(1); prefix++; }
            int firstGroups = (prefix > 0 ? 1 : 0) + numbers.Length - firstPageStart - prefix;
            int laterGroups = 0;
            for (int i = 0; i < lowCount; i++)
            { budget.Work(1); if (LinearizationPartition(numbers[i]) == 1) laterGroups++; }
            long factBytes = checked(128L + 40L * pageCount + 16L * (firstGroups + laterGroups));
            budget.Reserve(factBytes, wipe: true); facts = factBytes;
            pageHints = new LinearizationPageHint[pageCount]; groups = new LinearizationGroupHint[firstGroups + laterGroups];
            int groupIndex = 0;
            if (prefix > 0)
            {
                long bytes = 0;
                for (int i = 0; i < prefix; i++) { budget.Work(1); var node = numbers[firstPageStart + i]; bytes += node.Length; node.SharedIdentifier = groupIndex; }
                groups[groupIndex++] = new((uint)numbers[firstPageStart].Number, 0, (uint)prefix, budget.UInt32(bytes));
            }
            for (int i = firstPageStart + prefix; i < numbers.Length; i++)
            {
                budget.Work(1); var node = numbers[i]; node.SharedIdentifier = groupIndex;
                groups[groupIndex++] = new((uint)node.Number, 0, 1, budget.UInt32(node.Length));
            }
            for (int i = 0; i < lowCount; i++)
            {
                budget.Work(1); var node = numbers[i]; if (LinearizationPartition(node) != 1) continue;
                node.SharedIdentifier = groupIndex; groups[groupIndex++] = new((uint)node.Number, 0, 1, budget.UInt32(node.Length));
            }
            FreezeLinearizationCatalogHints(capture, catalog, numbers, stack);
            LinearizationGroupHint? info = null;
            foreach (var node in numbers)
            {
                budget.Work(1);
                if (node.Kind == LinearizationObjectKind.Info)
                    for (int family = 0; family < catalog.Count; family++)
                    { budget.Work(1); if (catalog.Families[family].Key == "I") info = catalog.Families[family].Group; }
                int partition = LinearizationPartition(node);
                if (partition is not 0 and not 4) continue;
                int page = node.FirstPage; var row = pageHints[page];
                uint length = budget.UInt32(node.Length), contentOffset = row.ContentOffset, contentLength = row.ContentLength;
                if (node.Kind == LinearizationObjectKind.Content)
                {
                    if (contentLength == 0) contentOffset = row.Length;
                    else if (contentOffset + (long)contentLength != row.Length) throw budget.Unsupported("I54-layout-profile");
                    contentLength = budget.UInt32(contentLength + (long)length);
                }
                pageHints[page] = new(row.Objects + 1, 0, budget.UInt32(row.Length + (long)length), contentOffset, contentLength, []);
            }
            long allReferences = 0;
            for (int family = 0; family < catalog.Count; family++)
            { budget.Work(1); allReferences = checked(allReferences + catalog.Families[family].Shared.Length); }
            for (currentPage = 1; currentPage < pageCount; currentPage++)
            {
                mode = 1; references = 0;
                WalkLinearizationPage(capture, currentPage, pageCount + currentPage, stack, visit);
                if (references > budget.Settings.SharedReferences - allReferences) throw budget.Limit("MaxLinearizationSharedReferences");
                allReferences += references;
                long bytes = checked(64L + 8L * references); budget.Reserve(bytes, wipe: true); facts += bytes;
                selected = new LinearizationSharedUse[references]; atReference = 0; mode = 2;
                WalkLinearizationPage(capture, currentPage, 2 * pageCount + currentPage, stack, visit);
                if (atReference != references) throw new InvalidOperationException("Shared-reference count mismatch.");
                pageHints[currentPage] = pageHints[currentPage] with { Shared = selected }; selected = null;
            }
            var layout = new LinearizationLayout(capture, numbers, lowCount, pageHints, groups, firstGroups, info, catalog, retained);
            numbers = null; retained = 0; return layout;
        }
        finally
        {
            if (stack is not null) Array.Clear(stack);
            if (anchorBytes is not null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(anchorBytes);
            if (localContents is not null) Array.Clear(localContents);
            if (numbers is not null) Array.Clear(numbers);
            if (pageHints is not null)
            {
                foreach (var row in pageHints) if (row.Shared is not null) Array.Clear(row.Shared);
                Array.Clear(pageHints);
            }
            if (groups is not null) Array.Clear(groups);
            if (selected is not null) Array.Clear(selected);
            catalog?.Dispose();
            budget.Release(temporary + retained + facts);
        }
    }

    private static void SortLinearizationObjects(LinearizationObject[] items, PdfLinearizationBudget budget)
    {
        // In-place heapsort keeps quota exceptions unwrapped and requires no
        // unaccounted sort scratch or comparer framework allocations.
        for (int root = items.Length / 2 - 1; root >= 0; root--) Down(root, items.Length);
        for (int end = items.Length - 1; end > 0; end--)
        { budget.Work(1); (items[0], items[end]) = (items[end], items[0]); Down(0, end); }
        void Down(int root, int end)
        {
            while (root < end / 2)
            {
                int child = checked(root * 2 + 1); budget.Work(2);
                if (child + 1 < end && CompareLinearizationObjects(items[child], items[child + 1]) < 0) child++;
                if (CompareLinearizationObjects(items[root], items[child]) >= 0) return;
                (items[root], items[child]) = (items[child], items[root]); root = child;
            }
        }
    }
}
