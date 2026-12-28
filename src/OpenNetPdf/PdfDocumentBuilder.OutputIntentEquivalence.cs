namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private bool SameOutputIntentList(CopiedPdfOutputIntent[] incoming, Action<long> charge)
    {
        charge(1); if (incoming.Length != outputIntentCount) return false;
        var index = 0;
        for (var current = outputIntents; current is not null; current = current.Next)
        {
            charge(1); if (index == incoming.Length) return false;
            var next = incoming[index++];
            if (current.Subtype != next.Subtype || !SameOutputText(current.Identifier, next.Identifier, charge)
                || !SameOutputText(current.Condition, next.Condition, charge)
                || !SameOutputText(current.Registry, next.Registry, charge)
                || !SameOutputText(current.Info, next.Info, charge)) return false;
            var copied = current.CopiedProjection;
            var hasProfile = copied is null ? current.Profile is not null : copied.Profile is not null;
            if (hasProfile != (next.Profile is not null)) return false;
            if (!hasProfile) continue;
            ReadOnlySpan<byte> bytes = copied is null ? current.Profile!.Bytes.AsSpan(0, current.Profile.Length) : copied.ProfileBytes;
            if (!SameOutputBytes(bytes, next.ProfileBytes, charge)) return false;
            var components = copied is null ? current.Profile!.Components
                : (int)OutputOptional(CopiedDereference(copied.Profile!, charge), "N", charge)!.Integer!.Value;
            if (!SameOutputAlternates(copied?.Profile, next.Profile!, components, charge)) return false;
        }
        return index == incoming.Length;
    }

    private static bool SameOutputText(string? left, string? right, Action<long> charge)
    {
        charge(1); if (ReferenceEquals(left, right)) return true;
        if (left is null || right is null || left.Length != right.Length) return false;
        for (var at = 0; at < left.Length;)
        {
            var count = Math.Min(256, left.Length - at); charge(count);
            if (!left.AsSpan(at, count).SequenceEqual(right.AsSpan(at, count))) return false;
            at += count;
        }
        return true;
    }

    private static bool SameOutputBytes(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right, Action<long> charge)
    {
        charge(1); if (left.Length != right.Length) return false;
        for (var at = 0; at < left.Length;)
        {
            var count = Math.Min(1024, left.Length - at); charge(count);
            if (!left.Slice(at, count).SequenceEqual(right.Slice(at, count))) return false;
            at += count;
        }
        return true;
    }

    private static CopiedPdfValue? OutputOptional(CopiedPdfValue dictionary, string key, Action<long> charge)
    {
        foreach (var entry in dictionary.Entries)
        {
            charge(1); if (!CopiedKey(entry.Name, key, charge)) continue;
            var value = CopiedDereference(entry.Value, charge);
            return value.Kind == CopiedPdfKind.Null ? null : value;
        }
        return null;
    }

    private static CopiedPdfValue? OutputAlternate(CopiedPdfValue? profile, Action<long> charge)
        => profile is null ? null : OutputOptional(CopiedDereference(profile, charge), "Alternate", charge);

    private static bool CanonicalOutputAlternate(CopiedPdfValue? value, int components, Action<long> charge)
    {
        if (value is null) return true;
        if (value.Kind == CopiedPdfKind.Array && value.Items.Length == 1)
            value = CopiedDereference(value.Items[0], charge);
        return value.Kind == CopiedPdfKind.Name
            && CopiedKey(value.Bytes, components == 1 ? "DeviceGray" : components == 3 ? "DeviceRGB" : "DeviceCMYK", charge);
    }

    private static bool SameOutputAlternates(CopiedPdfValue? leftProfile, CopiedPdfValue rightProfile,
        int components, Action<long> charge)
    {
        var left = OutputAlternate(leftProfile, charge); var right = OutputAlternate(rightProfile, charge);
        var leftCanonical = CanonicalOutputAlternate(left, components, charge);
        var rightCanonical = CanonicalOutputAlternate(right, components, charge);
        if (leftCanonical || rightCanonical) return leftCanonical && rightCanonical;
        if (ReferenceEquals(left, right)) return true;
        if (left!.Kind != CopiedPdfKind.Array || right!.Kind != CopiedPdfKind.Array
            || left.Items.Length != 2 || right.Items.Length != 2) return false;
        var leftName = CopiedDereference(left.Items[0], charge);
        var rightName = CopiedDereference(right.Items[0], charge);
        if (leftName.Kind != CopiedPdfKind.Name || rightName.Kind != CopiedPdfKind.Name
            || !SameOutputBytes(leftName.Bytes, rightName.Bytes, charge)) return false;
        var a = CopiedDereference(left.Items[1], charge); var b = CopiedDereference(right.Items[1], charge);
        if (a.Kind != CopiedPdfKind.Dictionary || b.Kind != CopiedPdfKind.Dictionary) return false;
        if (!SameOutputArray(OutputOptional(a, "WhitePoint", charge), OutputOptional(b, "WhitePoint", charge), 3, -1, charge)
            || !SameOutputArray(OutputOptional(a, "BlackPoint", charge), OutputOptional(b, "BlackPoint", charge), 3, 0, charge)) return false;
        if (CopiedKey(leftName.Bytes, "CalGray", charge))
            return SameOutputNumber(OutputOptional(a, "Gamma", charge), OutputOptional(b, "Gamma", charge), "1"u8, charge);
        if (CopiedKey(leftName.Bytes, "CalRGB", charge))
            return SameOutputArray(OutputOptional(a, "Gamma", charge), OutputOptional(b, "Gamma", charge), 3, 1, charge)
                && SameOutputArray(OutputOptional(a, "Matrix", charge), OutputOptional(b, "Matrix", charge), 9, 2, charge);
        return CopiedKey(leftName.Bytes, "Lab", charge)
            && SameOutputArray(OutputOptional(a, "Range", charge), OutputOptional(b, "Range", charge), 4, 3, charge);
    }

    // Defaults: -1 required, 0 zeros, 1 ones, 2 identity matrix, 3 Lab ranges.
    private static bool SameOutputArray(CopiedPdfValue? left, CopiedPdfValue? right,
        int count, int defaults, Action<long> charge)
    {
        if (defaults == -1 && (left is null || right is null)) return false;
        if (left is not null && (left.Kind != CopiedPdfKind.Array || left.Items.Length != count)
            || right is not null && (right.Kind != CopiedPdfKind.Array || right.Items.Length != count)) return false;
        for (var i = 0; i < count; i++)
        {
            charge(1);
            ReadOnlySpan<byte> fallback = defaults == 1 || defaults == 2 && i % 4 == 0 ? "1"u8
                : defaults == 3 ? (i % 2 == 0 ? "-100"u8 : "100"u8) : "0"u8;
            var a = left is null ? null : CopiedDereference(left.Items[i], charge);
            var b = right is null ? null : CopiedDereference(right.Items[i], charge);
            if (!SameOutputNumber(a, b, fallback, charge)) return false;
        }
        return true;
    }

    private readonly ref struct OutputDecimal(ReadOnlySpan<byte> digits, int point, bool negative)
    {
        internal readonly ReadOnlySpan<byte> Digits = digits;
        internal readonly int Point = point;
        internal readonly bool Negative = negative;
    }

    private static OutputDecimal NormalizeOutputDecimal(ReadOnlySpan<byte> token, Action<long> charge)
    {
        var start = -1; var end = 0; var firstDigit = 0; var digits = 0; var point = -1;
        var negative = token.Length != 0 && token[0] == (byte)'-';
        var offset = token.Length != 0 && token[0] is (byte)'+' or (byte)'-' ? 1 : 0;
        for (var i = offset; i < token.Length; i++)
        {
            if ((i - offset) % 256 == 0) charge(Math.Min(256, token.Length - i));
            var value = token[i];
            if (value == (byte)'.') { point = digits; continue; }
            if (value is < (byte)'0' or > (byte)'9') throw new InvalidOperationException("Admitted numeric token is invalid.");
            if (value != (byte)'0')
            {
                if (start == -1) { start = i; firstDigit = digits; }
                end = i + 1;
            }
            digits++;
        }
        return start == -1 ? new(ReadOnlySpan<byte>.Empty, 0, false)
            : new(token[start..end], (point == -1 ? digits : point) - firstDigit, negative);
    }

    private static bool SameOutputNumber(CopiedPdfValue? left, CopiedPdfValue? right,
        scoped ReadOnlySpan<byte> fallback, Action<long> charge)
    {
        charge(1); if (ReferenceEquals(left, right)) return true;
        if (left is not null && left.Kind != CopiedPdfKind.Number || right is not null && right.Kind != CopiedPdfKind.Number) return false;
        Span<byte> firstInteger = stackalloc byte[32]; Span<byte> secondInteger = stackalloc byte[32];
        ReadOnlySpan<byte> first = fallback, second = fallback;
        if (left is not null)
        {
            if (left.Bytes.Length != 0) first = left.Bytes;
            else if (left.Integer is { } integer && System.Buffers.Text.Utf8Formatter.TryFormat(integer, firstInteger, out var written)) first = firstInteger[..written];
            else throw new InvalidOperationException("Admitted number has no exact representation.");
        }
        if (right is not null)
        {
            if (right.Bytes.Length != 0) second = right.Bytes;
            else if (right.Integer is { } integer && System.Buffers.Text.Utf8Formatter.TryFormat(integer, secondInteger, out var written)) second = secondInteger[..written];
            else throw new InvalidOperationException("Admitted number has no exact representation.");
        }
        var a = NormalizeOutputDecimal(first, charge); var b = NormalizeOutputDecimal(second, charge);
        if (a.Point != b.Point || a.Negative != b.Negative) return false;
        int x = 0, y = 0;
        while (x < a.Digits.Length && y < b.Digits.Length)
        {
            charge(1);
            if (a.Digits[x] == (byte)'.') { x++; continue; }
            if (b.Digits[y] == (byte)'.') { y++; continue; }
            if (a.Digits[x++] != b.Digits[y++]) return false;
        }
        return x == a.Digits.Length && y == b.Digits.Length;
    }
}
