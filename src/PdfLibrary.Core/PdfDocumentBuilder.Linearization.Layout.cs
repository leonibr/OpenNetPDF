using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private struct LinearizationWalkFrame
    {
        internal LinearizationObject Node;
        internal LinearizationNumberSlot? Next;
        internal byte Numerator;
    }

    private sealed class LinearizationLayout : IDisposable
    {
        internal readonly LinearizationCapture Capture;
        internal readonly LinearizationObject[] Numbers;
        internal readonly int LowCount, ParameterNumber, HintNumber;
        internal readonly LinearizationHintData Hints;
        private readonly LinearizationProtectedHints? protectedHints;
        internal ReadOnlyMemory<byte> HintPayload => protectedHints is { } value ? value.Payload : Hints.Bytes;
        internal long HintPayloadLength => protectedHints?.Length ?? Hints.Bytes.LongLength;
        internal readonly long FileLength, FrontXref, MainXref, MainEntry, FirstPageEnd, HintOffset, HintLength;
        internal readonly string Parameter, FrontHeader, FrontTrailer, HintHeader, MainHeader, MainTrailer;
        internal const string Header = "%PDF-1.7\n%\u00e2\u00e3\u00cf\u00d3\n";
        private long held;

        internal LinearizationLayout(LinearizationCapture capture, LinearizationObject[] numbers,
            int lowCount, LinearizationPageHint[] pages, LinearizationGroupHint[] groups,
            int firstPageGroups, LinearizationGroupHint? info, LinearizationCatalogPlan catalog, long storage)
        {
            Capture = capture; Numbers = numbers; LowCount = lowCount; held = storage;
            var budget = capture.Budget;
            ParameterNumber = lowCount + 1; HintNumber = numbers.Length + 2;
            int firstPageNumber = capture.Require(capture.PageObjects[0]).Number;
            int root = capture.Require(1).Number;
            string encryptionTrailer = LinearizationEncryptionTrailer(capture);
            int informationObject = 0;
            foreach (var node in numbers) { budget.Work(1); if (node.Kind == LinearizationObjectKind.Info) informationObject = node.Number; }
            string N(long number) => budget.UInt32(number).ToString("D10", CultureInfo.InvariantCulture);
            // Every field has fixed lexical width; no convergence loop or
            // producer replay is needed after actual object lengths are frozen.
            string ParameterText(long file, long hintOffset, long hintLength, long pageEnd, long mainEntry)
                => N(ParameterNumber) + " 0 obj\n<< /Linearized 1.0 /L " + N(file) + " /H [" + N(hintOffset) + " " + N(hintLength)
                    + "] /O " + N(firstPageNumber) + " /E " + N(pageEnd) + " /N " + N(pages.Length) + " /T " + N(mainEntry) + " >>\nendobj\n";
            Parameter = ParameterText(0, 0, 0, 0, 0);
            FrontXref = Header.Length + Parameter.Length;
            int frontCount = numbers.Length - lowCount + 2;
            FrontHeader = "xref\n" + N(ParameterNumber) + " " + N(frontCount) + "\n";
            string FrontText(long main) => "trailer\n<< /Size " + N(numbers.Length + 3) + " /Root " + N(root) + " 0 R"
                + (informationObject == 0 ? "" : " /Info " + N(informationObject) + " 0 R") + encryptionTrailer + " /Prev " + N(main) + " >>\n";
            FrontTrailer = FrontText(0);
            long at = checked(FrontXref + FrontHeader.Length + 20L * frontCount + FrontTrailer.Length);
            for (int i = lowCount; i < numbers.Length; i++)
            { budget.Work(1); numbers[i].OutputOffset = at; at = checked(at + numbers[i].Length); }
            FirstPageEnd = HintOffset = at;
            for (int i = 0; i < lowCount; i++)
            { budget.Work(1); numbers[i].OutputOffset = at; at = checked(at + numbers[i].Length); }
            // Fill conceptual offsets from actual, contiguous frozen extents.
            for (int page = 0; page < pages.Length; page++)
            {
                budget.Work(1); var node = capture.Require(capture.PageObjects[page]);
                pages[page] = pages[page] with { Offset = budget.UInt32(node.OutputOffset) };
            }
            for (int group = 0; group < groups.Length; group++)
            {
                budget.Work(1);
                var node = numbers[groups[group].FirstObject > ParameterNumber
                    ? checked((int)groups[group].FirstObject - 2) : checked((int)groups[group].FirstObject - 1)];
                groups[group] = groups[group] with { Offset = budget.UInt32(node.OutputOffset) };
            }
            if (info is { } information)
            {
                var informationNode = Numbered(information.FirstObject);
                info = information with { Offset = budget.UInt32(informationNode.OutputOffset) };
            }
            for (int family = 0; family < catalog.Count; family++)
            {
                budget.Work(1); var value = catalog.Families[family];
                if (value.Group.Objects != 0)
                    value.Group = value.Group with { Offset = budget.UInt32(Numbered(value.Group.FirstObject).OutputOffset) };
            }
            Hints = BuildLinearizationHints(budget, pages, groups, firstPageGroups, info, catalog);
            try
            {
                protectedHints = ProtectLinearizationHints(capture, Hints.Bytes);
                HintHeader = N(HintNumber) + " 0 obj\n<< /Length " + N(HintPayloadLength) + " /S " + N(Hints.SharedOffset)
                    + (Hints.InfoOffset is { } offset ? " /I " + N(offset) : "")
                    + Hints.CatalogOffsets.Header(N) + " >>\nstream\n";
                HintLength = checked(HintHeader.Length + HintPayloadLength + "\nendstream\nendobj\n".Length);
                MainXref = checked(at + HintLength);
                MainHeader = "xref\n0000000000 " + N(lowCount + 1) + "\n";
                MainEntry = checked(MainXref + MainHeader.Length - 1);
                MainTrailer = "trailer\n<< /Size " + N(lowCount + 1) + " >>\nstartxref\n" + N(FrontXref) + "\n%%EOF\n";
                FileLength = checked(MainXref + MainHeader.Length + 20L * (lowCount + 1) + MainTrailer.Length);
                _ = budget.UInt32(FileLength);
                FrontTrailer = FrontText(MainXref);
                Parameter = ParameterText(FileLength, HintOffset, HintLength, FirstPageEnd, MainEntry);
                if (Header.Length + Parameter.Length > 1024) throw budget.Unsupported("I54-offset-profile");
                for (int i = 0; i < lowCount; i++)
                { budget.Work(1); numbers[i].OutputOffset = checked(numbers[i].OutputOffset + HintLength); }
            }
            catch { protectedHints?.Dispose(); Hints.Dispose(); throw; }
            LinearizationObject Numbered(uint number)
            {
                if (number == 0 || number == ParameterNumber) throw budget.Unsupported("I54-catalog-hint-profile");
                int index = checked((int)number - (number > ParameterNumber ? 2 : 1));
                if ((uint)index >= numbers.Length || numbers[index].Number != number) throw budget.Unsupported("I54-catalog-hint-profile");
                return numbers[index];
            }
        }

        public void Dispose()
        {
            if (held == 0) return;
            protectedHints?.Dispose(); Hints.Dispose(); Array.Clear(Numbers); Capture.Budget.Release(held); held = 0;
        }
    }

    private static void WalkLinearizationPage(LinearizationCapture capture, int page, int epoch,
        LinearizationWalkFrame[] stack, Action<LinearizationObject, byte, bool> visit)
    {
        var root = capture.Require(capture.PageObjects[page]);
        root.VisitedPage = epoch; root.WalkNumerator = 0; visit(root, 0, true);
        int depth = 0; stack[0] = new() { Node = root, Next = root.Slots };
        while (depth >= 0)
        {
            capture.Budget.Work(1);
            ref var frame = ref stack[depth];
            var slot = frame.Next;
            if (slot is null) { stack[depth--] = default; continue; }
            frame.Next = slot.Next;
            if (slot.Header || slot.Optional && slot.Target == 0) continue;
            var node = capture.Require(slot.Target);
            if (node.CatalogFront || node.Kind is LinearizationObjectKind.PageTree or LinearizationObjectKind.Catalog or LinearizationObjectKind.Info
                || node.Kind == LinearizationObjectKind.Page && node.Page != page) continue;
            byte numerator = node.AnnotationRoot ? (byte)2 : frame.Numerator;
            bool first = node.VisitedPage != epoch;
            if (!first && node.WalkNumerator <= numerator) continue;
            if (depth + 1 >= stack.Length) throw capture.Budget.Limit("MaxLinearizationDepth");
            node.VisitedPage = epoch; node.WalkNumerator = numerator; visit(node, numerator, first);
            stack[++depth] = new() { Node = node, Next = node.Slots, Numerator = numerator };
        }
    }

    private static int LinearizationPartition(LinearizationObject node)
        => node.Kind == LinearizationObjectKind.Catalog || node.CatalogFront ? 3
            : node.FirstPage == 0 ? 4 : node.FirstPage > 0 && node.Uses == 1 && node.HintFamily != -2 ? 0
            : node.FirstPage > 0 || node.HintFamily == -2 ? 1 : 2;

    private static int LinearizationWithinPage(LinearizationObject node, bool first)
    {
        if (node.Kind == LinearizationObjectKind.Page) return 0;
        if (!first) return node.Kind == LinearizationObjectKind.Content ? 1 : 2;
        if (node.Kind == LinearizationObjectKind.Content) return node.Uses == 1 ? 2 : 3;
        return node.Uses == 1 ? 1 : 4;
    }

    private static int CompareLinearizationObjects(LinearizationObject left, LinearizationObject right)
    {
        int a = LinearizationPartition(left), b = LinearizationPartition(right), order = a.CompareTo(b);
        if (order != 0) return order;
        if (a == 2)
        {
            order = ((left.HintFamilies & 1) != 0).CompareTo((right.HintFamilies & 1) != 0);
            if (order != 0) return order;
            order = (left.HintFamily < 0 ? int.MaxValue : left.HintFamily).CompareTo(right.HintFamily < 0 ? int.MaxValue : right.HintFamily);
            if (order != 0) return order;
            order = (left.OutlineOrder < 0 ? int.MaxValue : left.OutlineOrder).CompareTo(right.OutlineOrder < 0 ? int.MaxValue : right.OutlineOrder);
            if (order != 0) return order;
        }
        if (a == 0 && (order = left.FirstPage.CompareTo(right.FirstPage)) != 0) return order;
        if (a is 0 or 4)
        {
            order = LinearizationWithinPage(left, a == 4).CompareTo(LinearizationWithinPage(right, a == 4));
            if (order != 0) return order;
            if (left.Kind == LinearizationObjectKind.Content && right.Kind == LinearizationObjectKind.Content
                && (order = left.ContentOrder.CompareTo(right.ContentOrder)) != 0) return order;
        }
        return left.Original.CompareTo(right.Original);
    }
}
