namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private PdfSignatureByteRangeValue[] SignatureDeclaredRanges(Dictionary dictionary)
    {
        if (!TryGet(dictionary, "ByteRange", out var raw) || raw is not Array array) return [];
        if ((long)array.Items.Count > 2L * signatureInspection!.MaxByteRangePairs) throw budget.Limit("MaxByteRangePairs");
        budget.Storage(checked(128L + 96L * array.Items.Count));
        var values = new PdfSignatureByteRangeValue[array.Items.Count];
        for (int i = 0; i < values.Length; i++) {
            budget.Work(1);
            values[i] = array.Items[i] switch {
                Number { Integer: { } integer } number => new(PdfSignatureByteRangeValueKind.Integer, integer, number.SourceToken),
                Number number => new(PdfSignatureByteRangeValueKind.Number, null, number.SourceToken),
                Reference => new(PdfSignatureByteRangeValueKind.Reference, null, null),
                _ => new(PdfSignatureByteRangeValueKind.Other, null, null)
            };
        }
        return values;
    }
    private readonly record struct SignatureCoverageFacts(PdfSignatureCoverage Coverage, PdfSignatureByteSpan[] Ranges,
        PdfSignatureByteSpan[] Excluded, int? Revision, long End, string? Reason);

    private SignatureCoverageFacts SignatureCoverage(Dictionary dictionary, PdfSignatureDefinition definition, Reference owner,
        List<SignatureView> views, PdfSignatureRevision[] revisions, Text? contents, bool directContents)
    {
        if (!TryGet(dictionary, "ByteRange", out var raw) || raw is not Array array || array.Items.Count == 0)
            return Invalid();
        if ((long)array.Items.Count > 2L * signatureInspection!.MaxByteRangePairs) throw budget.Limit("MaxByteRangePairs");
        if ((array.Items.Count & 1) != 0) return Invalid();
        budget.Storage(checked(256L + 128L * array.Items.Count));
        var ranges = new PdfSignatureByteSpan[array.Items.Count / 2];
        long priorEnd = 0;
        for (int i = 0; i < ranges.Length; i++) {
            budget.Work(2);
            if (array.Items[2 * i] is not Number { Integer: >= 0 } start
                || array.Items[2 * i + 1] is not Number { Integer: >= 0 } size) return Invalid();
            long rangeOffset = start.Integer!.Value, length = size.Integer!.Value;
            if (rangeOffset > budget.Length || length > budget.Length - rangeOffset || rangeOffset < priorEnd) return Invalid();
            priorEnd = rangeOffset + length; ranges[i] = new(rangeOffset, length);
        }
        // Zero-length pairs are retained in supplied order but cover no byte.
        // Missing intervals are formed only from actual nonempty coverage.
        var excluded = new List<PdfSignatureByteSpan>(); long cursor = 0;
        foreach (var range in ranges) {
            budget.Work(1); if (range.Length == 0) continue;
            if (range.Offset > cursor) excluded.Add(new(cursor, range.Offset - cursor));
            cursor = range.Offset + range.Length;
        }
        if (cursor < budget.Length) excluded.Add(new(cursor, budget.Length - cursor));
        long coveredEnd = ranges[^1].Offset + ranges[^1].Length;
        int? coveredRevision = null;
        foreach (var revision in revisions) {
            budget.Work(1);
            if (coveredEnd >= revision.EofTokenEnd && coveredEnd <= revision.WhitespaceEnd) {
                coveredRevision = revision.RevisionIndex; break;
            }
        }
        bool lexical = directContents && contents is { LexicalHex: true, LexicalStart: not null, LexicalEnd: not null }
            && definition.ObjectStreamMember is null;
        int gaps = 0; bool ownGap = false;
        foreach (var gap in excluded) {
            budget.Work(1); if (gap.Offset >= coveredEnd) continue;
            long end = Math.Min(coveredEnd, gap.Offset + gap.Length);
            if (end <= gap.Offset) continue;
            gaps++;
            ownGap = lexical && gap.Offset == contents!.LexicalStart && end == contents.LexicalEnd;
        }
        bool belongs = false;
        if (coveredRevision is { } selected
            && SignatureDefinitionAt(views[selected], owner, out var offset, out var member))
            belongs = offset == definition.PhysicalOffset && member == definition.ObjectStreamMember;
        bool whole = coveredRevision is not null && belongs && gaps == 1 && ownGap;
        return new(whole ? PdfSignatureCoverage.WholeRevisionExceptContents : PdfSignatureCoverage.PartialCoverage,
            ranges, excluded.ToArray(), coveredRevision, coveredEnd, null);

        static SignatureCoverageFacts Invalid() => new(PdfSignatureCoverage.InvalidByteRange, [], [], null, 0, "InvalidByteRange");
    }
}
