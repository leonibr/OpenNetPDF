namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // Each header has one optional link: an iterative walk validates the reachable DAG.
    private void ValidateObjectCollection(Dictionary header, long objectNumber, long origin, int depth)
    {
        if (!TryGet(header, "Extends", out var link) || link is Null) return;
        var saved = lexer.Position; var end = lexer.End;
        budget.Storage(128, origin); // One live scalar frame, set header and charged comparer.
        long temporary = 128;
        try
        {
            var visited = new SortedSet<long>(new ObjectNumberComparer(budget, origin));
            budget.Storage(256, origin); temporary += 256;
            visited.Add(objectNumber);
            var currentOrigin = origin;
            var traversalDepth = depth;
            while (true)
            {
                budget.Work(1, currentOrigin);
                if (!TryGet(header, "Extends", out link) || link is Null) break;
                if (link is not Reference { Generation: 0 } reference) throw budget.Malformed(currentOrigin);
                if (traversalDepth >= budget.Limits.MaxReferenceTraversalDepth)
                    throw budget.Limit("MaxReferenceTraversalDepth", currentOrigin);
                traversalDepth++;
                budget.Work(1, currentOrigin);
                if (!index.TryGetValue(reference.Object, out var entry)
                    || entry.Kind != EntryKind.Ordinary || entry.Generation != 0)
                    throw budget.Malformed(currentOrigin);
                if (visited.Contains(reference.Object)) throw budget.Malformed(currentOrigin);
                if (visited.Count >= budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects", currentOrigin);
                budget.Storage(256, entry.Offset); temporary += 256;
                visited.Add(reference.Object);
                budget.Storage(64, entry.Offset); temporary += 64;
                if (!resolving.Add(reference.Object)) throw budget.Malformed(entry.Offset);
                try
                {
                    var containerEnd = HistoricalObjectEnd(reference.Object);
                    lexer.Position = entry.Offset; lexer.End = containerEnd;
                    if (Unsigned(lexer.Next()) != reference.Object || Unsigned(lexer.Next()) != 0)
                        throw budget.Malformed(entry.Offset);
                    Expect("obj");
                    header = RequireDictionary(ReadValue(0));
                    RequireName(header, "Type", "ObjStm");
                    Allowed(header, "Type", "N", "First", "Length", "Filter", "DecodeParms", "Extends");
                    var count = RequiredInteger(header, "N"); var first = RequiredInteger(header, "First");
                    if (count < 0 || first < 0) throw budget.Malformed(entry.Offset);
                    if (count > budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects", entry.Offset);
                    if (count > budget.Limits.MaxCollectionEntries) throw budget.Limit("MaxCollectionEntries", entry.Offset);
                    var length = ReadObjectStreamLength(header, traversalDepth, entry.Offset);
                    Expect("stream");
                    var begin = lexer.Position;
                    if (lexer.At(begin) == 10) begin++;
                    else if (lexer.At(begin) == 13 && lexer.At(begin + 1) == 10) begin += 2;
                    else throw budget.Malformed(begin);
                    if (length < 0 || begin > containerEnd || length > containerEnd - begin) throw budget.Malformed(begin);
                    // Only unfiltered bytes have a known decoded extent without reading unrelated bodies.
                    if ((!TryGet(header, "Filter", out var filter) || filter is Null
                        || filter is Array { Items.Count: 0 }) && first > length) throw budget.Malformed(begin);
                    lexer.Position = begin + length;
                    if (lexer.At(lexer.Position) == 10) lexer.Position++;
                    else if (lexer.At(lexer.Position) == 13)
                    {
                        lexer.Position++;
                        if (lexer.At(lexer.Position) == 10) lexer.Position++;
                    }
                    for (var i = 0; i < 9; i++)
                        if (lexer.At(lexer.Position + i) != "endstream"[i]) throw budget.Malformed(begin);
                    Expect("endstream"); Expect("endobj");
                    currentOrigin = entry.Offset;
                }
                finally { resolving.Remove(reference.Object); }
            }
        }
        finally { budget.ReleaseStorage(temporary); lexer.End = end; lexer.Position = saved; }
    }
}
