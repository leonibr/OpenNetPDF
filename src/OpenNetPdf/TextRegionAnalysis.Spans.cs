namespace OpenNetPdf;

internal static partial class TextRegionAnalysis
{
    private static PdfTextSourceSpan[] UnionSpans(PdfTextSourceSpan[] values, Budget budget)
    {
        // In-place heap sort: bounded stack and charged comparisons, even when
        // source mappings overlap or their enumeration is not monotonic.
        for (var i = values.Length / 2 - 1; i >= 0; i--) Sift(values, i, values.Length, budget);
        for (var end = values.Length - 1; end > 0; end--)
        {
            budget.Work(3); (values[0], values[end]) = (values[end], values[0]);
            Sift(values, 0, end, budget);
        }
        var count = 0;
        for (var i = 0; i < values.Length; i++)
        {
            budget.Work(8); var span = values[i];
            if (count == 0) { values[count++] = span; continue; }
            var previous = values[count - 1]; var end = previous.Utf16Start + previous.Utf16Length;
            if (span.Utf16Start <= end)
                values[count - 1] = new(previous.Utf16Start,
                    Math.Max(end, span.Utf16Start + span.Utf16Length) - previous.Utf16Start);
            else values[count++] = span;
        }
        var result = budget.Allocate<PdfTextSourceSpan>(count, 8);
        for (var i = 0; i < count; i++) { budget.Work(1); result[i] = values[i]; }
        return result;
    }

    private static void Sift(PdfTextSourceSpan[] values, int root, int count, Budget budget)
    {
        while (root < count / 2)
        {
            budget.Work(4); var child = root * 2 + 1;
            if (child + 1 < count && Compare(values[child], values[child + 1], budget) < 0) child++;
            if (Compare(values[root], values[child], budget) >= 0) return;
            budget.Work(3); (values[root], values[child]) = (values[child], values[root]); root = child;
        }
    }

    private static int Compare(PdfTextSourceSpan first, PdfTextSourceSpan second, Budget budget)
    {
        budget.Work(4); var order = first.Utf16Start.CompareTo(second.Utf16Start);
        // Positive spans precede zero-length anchors at their same start.
        return order != 0 ? order : second.Utf16Length.CompareTo(first.Utf16Length);
    }

    private static string CopyText(string source, PdfTextSourceSpan[] spans, int maxText, Budget budget)
    {
        long count = 0;
        for (var i = 0; i < spans.Length; i++) { budget.Work(2); count += spans[i].Utf16Length; }
        if (count > maxText) throw budget.Limit("MaxTextCodeUnits");
        if (count > Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes");
        if (count == 0) return string.Empty;
        var characters = budget.Allocate<char>((int)count, 2); int cursor = 0;
        for (var i = 0; i < spans.Length; i++)
        {
            budget.Work(2); var span = spans[i];
            for (var offset = 0; offset < span.Utf16Length;)
            {
                var length = Math.Min(512, span.Utf16Length - offset);
                budget.Work(length + 2);
                source.AsSpan(span.Utf16Start + offset, length).CopyTo(characters.AsSpan(cursor, length));
                cursor += length; offset += length;
            }
        }
        // The owned temporary and final string coexist; account both. string.Create
        // keeps the final copy chunked so cancellation/deadline checks stay bounded.
        budget.Storage(32 + 2 * count);
        return string.Create((int)count, (Characters: characters, Budget: budget), static (destination, state) =>
        {
            for (var offset = 0; offset < destination.Length;)
            {
                var length = Math.Min(512, destination.Length - offset);
                state.Budget.Work(length + 2);
                state.Characters.AsSpan(offset, length).CopyTo(destination.Slice(offset, length)); offset += length;
            }
        });
    }
}
