using System.Formats.Asn1;

namespace OpenNetPdf;

internal static class SignatureDer
{
    private struct Frame { internal AsnReader Reader; internal ReadOnlyMemory<byte> Previous; internal bool Set; }
    private readonly record struct Boundary(int End, int Limit, bool Indefinite);

    internal static ReadOnlyMemory<byte> Container(ReadOnlyMemory<byte> contents, SignatureBudget budget)
    {
        budget.Reserve(256); budget.Work(1);
        int framed = FramedLength(contents, budget);
        budget.Work(framed);
        var reader = new AsnReader(contents[..framed], AsnEncodingRules.BER);
        var value = reader.ReadEncodedValue();
        for (int at = value.Length; at < contents.Length;)
        {
            int count = Math.Min(1024, contents.Length - at); budget.Work(count);
            foreach (byte b in contents.Span.Slice(at, count)) if (b != 0) throw CmsFault.Invalid();
            at += count;
        }
        try { Preflight(value, budget, AsnEncodingRules.DER); }
        catch (AsnContentException)
        {
            // A valid BER-only container is outside this closed DER profile.
            // A second bounded structural pass distinguishes it from bad ASN.1.
            Preflight(value, budget, AsnEncodingRules.BER);
            throw CmsFault.Unsupported();
        }
        return value;
    }

    // Bound BER framing before asking BCL to locate an indefinite container's end.
    // Tag/length interpretation remains the BCL's; no CMS syntax is recognized here.
    private static int FramedLength(ReadOnlyMemory<byte> source, SignatureBudget budget)
    {
        long storage = checked(64L + 16L * budget.Limits.Depth);
        budget.Reserve(storage); budget.Work(2L * budget.Limits.Depth);
        var stack = new Boundary[budget.Limits.Depth]; int top = -1, position = 0;
        try
        {
            while (true)
            {
                budget.Work(16);
                if (top >= 0)
                {
                    var current = stack[top];
                    if (!current.Indefinite && position == current.End)
                    { top--; if (top < 0) return position; continue; }
                    if (current.Indefinite && position <= current.Limit - 2
                        && source.Span[position] == 0 && source.Span[position + 1] == 0)
                    { position += 2; top--; if (top < 0) return position; continue; }
                }
                int limit = top < 0 ? source.Length : stack[top].Limit;
                if (position >= limit) throw new AsnContentException();
                if (top + 2 > stack.Length) throw budget.Limit("MaxAsn1Depth");
                budget.Node();
                var remaining = source.Span.Slice(position, limit - position);
                var tag = Asn1Tag.Decode(remaining, out int tagBytes);
                int? length = AsnDecoder.DecodeLength(remaining[tagBytes..], AsnEncodingRules.BER, out int lengthBytes);
                if (tag.TagClass == TagClass.Universal && tag.TagValue == 0) throw new AsnContentException();
                int header = checked(tagBytes + lengthBytes);
                if (header > limit - position) throw new AsnContentException();
                position += header;
                if (length is { } count && count > limit - position) throw new AsnContentException();
                if (!tag.IsConstructed)
                {
                    if (length is null) throw new AsnContentException();
                    position += length.Value;
                    if (top < 0) return position;
                }
                else
                {
                    int end = length is { } count2 ? position + count2 : limit;
                    stack[++top] = new(end, end, length is null);
                }
            }
        }
        finally { Array.Clear(stack); budget.Release(storage); }
    }

    internal static void Preflight(ReadOnlyMemory<byte> value, SignatureBudget budget, AsnEncodingRules rules)
    {
        long storage = checked(256L + 256L * budget.Limits.Depth);
        budget.Reserve(storage); budget.Work(2L * budget.Limits.Depth);
        var frames = new Frame[budget.Limits.Depth];
        try
        {
            frames[0].Reader = new(value, rules); int depth = 0;
            while (depth >= 0)
            {
                budget.Work(1); ref var frame = ref frames[depth];
                if (!frame.Reader.HasData) { frame = default; depth--; continue; }
                budget.Node();
                var tag = frame.Reader.PeekTag();
                var encoded = frame.Reader.ReadEncodedValue();
                if (frame.Set && rules == AsnEncodingRules.DER && !frame.Previous.IsEmpty
                    && Compare(frame.Previous.Span, encoded.Span, budget) > 0) throw new AsnContentException();
                frame.Previous = encoded;
                var node = new AsnReader(encoded, rules);
                if (tag.IsConstructed)
                {
                    if (tag.TagClass == TagClass.Universal && tag.TagValue is not 16 and not 17)
                    {
                        // Constructed strings are a BER-only representation.
                        if (rules == AsnEncodingRules.DER) throw new AsnContentException();
                    }
                    if (depth + 1 >= frames.Length) throw budget.Limit("MaxAsn1Depth");
                    var body = node.PeekContentBytes();
                    frames[++depth] = new() { Reader = new(body, rules), Set = tag.TagClass == TagClass.Universal && tag.TagValue == 17 };
                }
                else Primitive(node, tag, encoded.Length, budget, rules);
            }
        }
        finally { Array.Clear(frames); budget.Release(storage); }
    }

    private static void Primitive(AsnReader reader, Asn1Tag tag, int bytes, SignatureBudget budget, AsnEncodingRules rules)
    {
        if (tag.TagClass != TagClass.Universal) { reader.ReadEncodedValue(); return; }
        switch ((UniversalTagNumber)tag.TagValue)
        {
            case UniversalTagNumber.Boolean: reader.ReadBoolean(); break;
            case UniversalTagNumber.Integer: reader.ReadIntegerBytes(); break;
            case UniversalTagNumber.Enumerated: reader.ReadEnumeratedBytes(); break;
            case UniversalTagNumber.BitString:
                if (!reader.TryReadPrimitiveBitString(out _, out _)) throw new AsnContentException(); break;
            case UniversalTagNumber.OctetString:
                if (!reader.TryReadPrimitiveOctetString(out _)) throw new AsnContentException(); break;
            case UniversalTagNumber.Null: reader.ReadNull(); break;
            case UniversalTagNumber.ObjectIdentifier:
                budget.Reserve(64L + 4L * bytes); budget.Work(bytes); reader.ReadObjectIdentifier(); break;
            case UniversalTagNumber.UtcTime: reader.ReadUtcTime(); break;
            case UniversalTagNumber.GeneralizedTime: reader.ReadGeneralizedTime(); break;
            case UniversalTagNumber.UTF8String:
            case UniversalTagNumber.NumericString:
            case UniversalTagNumber.PrintableString:
            case UniversalTagNumber.TeletexString:
            case UniversalTagNumber.IA5String:
            case UniversalTagNumber.VisibleString:
            case UniversalTagNumber.UniversalString:
            case UniversalTagNumber.BMPString:
                budget.Reserve(64L + 4L * bytes); budget.Work(bytes);
                try { reader.ReadCharacterString((UniversalTagNumber)tag.TagValue); }
                catch (ArgumentOutOfRangeException) { throw CmsFault.Unsupported(); }
                catch (NotSupportedException) { throw CmsFault.Unsupported(); }
                break;
            case UniversalTagNumber.Sequence:
            case UniversalTagNumber.Set:
            case UniversalTagNumber.EndOfContents: throw new AsnContentException();
            default:
                if (rules == AsnEncodingRules.DER) throw CmsFault.Unsupported();
                reader.ReadEncodedValue(); break;
        }
        reader.ThrowIfNotEmpty();
    }

    internal static AsnReader Reader(ReadOnlyMemory<byte> value, SignatureBudget budget)
    { budget.Reserve(96); budget.Work(1); return new(value, AsnEncodingRules.DER); }
    internal static AsnReader Set(AsnReader reader, SignatureBudget budget, Asn1Tag? tag = null)
    {
        var encoded = reader.PeekEncodedValue();
        var result = reader.ReadSetOf(skipSortOrderValidation: true, expectedTag: tag);
        budget.Reserve(96);
        var order = Reader(encoded, budget);
        var values = Reader(order.PeekContentBytes(), budget);
        ReadOnlyMemory<byte> previous = default;
        while (values.HasData)
        {
            var next = values.ReadEncodedValue(); budget.Work(1);
            if (!previous.IsEmpty && Compare(previous.Span, next.Span, budget) > 0) throw CmsFault.Invalid();
            previous = next;
        }
        return result;
    }
    private static int Compare(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right, SignatureBudget budget)
    {
        int length = Math.Min(left.Length, right.Length);
        for (int at = 0; at < length;)
        {
            int count = Math.Min(1024, length - at); budget.Work(count);
            int result = left.Slice(at, count).SequenceCompareTo(right.Slice(at, count));
            if (result != 0) return result; at += count;
        }
        return left.Length.CompareTo(right.Length);
    }
    internal static string Oid(AsnReader reader, SignatureBudget budget)
    {
        int bytes = reader.PeekEncodedValue().Length; budget.Reserve(64L + 4L * bytes); budget.Work(bytes);
        return reader.ReadObjectIdentifier();
    }
    internal static int SmallInteger(AsnReader reader)
    {
        if (!reader.TryReadInt32(out int value)) throw CmsFault.Invalid(); return value;
    }
    internal static ReadOnlyMemory<byte> Octets(AsnReader reader, Asn1Tag? tag = null)
    {
        if (!reader.TryReadPrimitiveOctetString(out var bytes, tag)) throw CmsFault.Invalid(); return bytes;
    }
}
