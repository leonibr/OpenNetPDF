using System.Globalization;

namespace PdfLibrary;

// Shared scalar rules. Callers own graph admission, identity and diagnostic policy.
internal static class NavigationValueData
{
    internal static bool ValidDestination(PdfDestination destination, int pageCount, Action<long> work)
    {
        work(9);
        if (destination is null || destination.PageIndex < 0 || destination.PageIndex >= pageCount
            || !Finite(destination.Left) || !Finite(destination.Bottom) || !Finite(destination.Right)
            || !Finite(destination.Top) || !Finite(destination.Zoom)) return false;
        return destination.Kind switch
        {
            PdfDestinationKind.Xyz => destination.Bottom is null && destination.Right is null
                && (destination.Zoom is null || destination.Zoom >= 0),
            PdfDestinationKind.Fit or PdfDestinationKind.FitB => destination.Left is null
                && destination.Bottom is null && destination.Right is null && destination.Top is null && destination.Zoom is null,
            PdfDestinationKind.FitH or PdfDestinationKind.FitBH => destination.Left is null
                && destination.Bottom is null && destination.Right is null && destination.Zoom is null,
            PdfDestinationKind.FitV or PdfDestinationKind.FitBV => destination.Bottom is null
                && destination.Right is null && destination.Top is null && destination.Zoom is null,
            PdfDestinationKind.FitR => destination.Left is { } left && destination.Bottom is { } bottom
                && destination.Right is { } right && destination.Top is { } top
                && right > left && top > bottom && destination.Zoom is null,
            _ => false
        };
    }

    private static bool Finite(double? value) => value is null || double.IsFinite(value.Value);

    internal static bool ValidUri(string uri, Action<long> work) => NavigationUriData.IsValid(uri, work);

    // Successful storage belongs to the caller's snapshot. Failure leaves no
    // candidate string or debit behind. Text quota counts UTF-8, storage UTF-16.
    internal static string FormatLabel(PdfPageLabelStyle style, string prefix, long number,
        long maxUtf8Bytes, Action<long> work, Action<long> signedStorage,
        Func<string, Exception> limit, out long ownedStorage, out long utf8Bytes)
    {
        ownedStorage = utf8Bytes = 0;
        ArgumentNullException.ThrowIfNull(prefix);
        work(1);
        if (style is < PdfPageLabelStyle.None or > PdfPageLabelStyle.LowerLetters)
            throw new ArgumentOutOfRangeException(nameof(style));
        if (number <= 0 || style == PdfPageLabelStyle.None && number != 1)
            throw new ArgumentOutOfRangeException(nameof(number));
        long prefixBytes = 0;
        for (var at = 0; at < prefix.Length;)
        {
            var end = Math.Min((long)prefix.Length, (long)at + 1024);
            work(end - at);
            while (at < end)
            {
                var value = prefix[at++];
                if (char.IsHighSurrogate(value))
                {
                    if (at >= prefix.Length || !char.IsLowSurrogate(prefix[at]))
                        throw new ArgumentException("Invalid Unicode label prefix.", nameof(prefix));
                    if (at == end) work(1);
                    at++; prefixBytes += 4;
                }
                else if (char.IsLowSurrogate(value))
                    throw new ArgumentException("Invalid Unicode label prefix.", nameof(prefix));
                else prefixBytes += value < 128 ? 1 : value < 2048 ? 2 : 3;
            }
            if (prefixBytes > maxUtf8Bytes) throw limit("MaxNavigationTextBytes");
        }
        var suffixLength = LabelSuffixLength(style, number);
        var textBytes = prefixBytes + suffixLength;
        var units = prefix.Length + suffixLength;
        if (textBytes > maxUtf8Bytes || units > int.MaxValue)
            throw limit("MaxNavigationTextBytes");
        if (units == 0) return string.Empty;
        var storage = checked(128 + 2 * units);
        signedStorage(storage);
        var retained = false;
        try
        {
            var result = string.Create((int)units, (style, prefix, number, work), static (output, state) =>
            {
                var at = 0;
                while (at < state.prefix.Length)
                {
                    var count = Math.Min(1024, state.prefix.Length - at); state.work(count);
                    state.prefix.AsSpan(at, count).CopyTo(output[at..]); at += count;
                }
                var suffix = output[at..];
                switch (state.style)
                {
                    case PdfPageLabelStyle.None: break;
                    case PdfPageLabelStyle.Decimal:
                        state.work(19);
                        if (!state.number.TryFormat(suffix, out var written, provider: CultureInfo.InvariantCulture)
                            || written != suffix.Length) throw new InvalidOperationException("Page label size mismatch.");
                        break;
                    case PdfPageLabelStyle.UpperLetters:
                    case PdfPageLabelStyle.LowerLetters:
                        var letter = (char)((state.style == PdfPageLabelStyle.UpperLetters ? 'A' : 'a')
                            + (state.number - 1) % 26);
                        FillLabel(suffix, letter, state.work);
                        break;
                    default:
                        WriteRomanLabel(suffix, state.number,
                            state.style == PdfPageLabelStyle.LowerRoman, state.work);
                        break;
                }
            });
            ownedStorage = storage; utf8Bytes = textBytes; retained = true;
            return result;
        }
        finally { if (!retained) signedStorage(-storage); }
    }

    private static long LabelSuffixLength(PdfPageLabelStyle style, long number)
    {
        if (style == PdfPageLabelStyle.None) return 0;
        if (style is PdfPageLabelStyle.UpperLetters or PdfPageLabelStyle.LowerLetters)
            return (number - 1) / 26 + 1;
        if (style == PdfPageLabelStyle.Decimal)
        {
            long digits = 1;
            for (var remaining = number; remaining >= 10; remaining /= 10) digits++;
            return digits;
        }
        return number / 1000 + RomanDigitLength((int)(number / 100 % 10))
            + RomanDigitLength((int)(number / 10 % 10)) + RomanDigitLength((int)(number % 10));
    }

    private static int RomanDigitLength(int digit) => digit is 4 or 9 ? 2 : digit >= 5 ? digit - 4 : digit;

    private static void FillLabel(Span<char> output, char value, Action<long> work)
    {
        for (var at = 0; at < output.Length;)
        {
            var count = Math.Min(1024, output.Length - at); work(count);
            output.Slice(at, count).Fill(value); at += count;
        }
    }

    private static void WriteRomanLabel(Span<char> output, long number, bool lower, Action<long> work)
    {
        var thousands = checked((int)(number / 1000));
        FillLabel(output[..thousands], lower ? 'm' : 'M', work);
        var at = thousands;
        var alphabet = lower ? "ivxlcdm" : "IVXLCDM";
        for (var divisor = 100; divisor >= 1; divisor /= 10)
        {
            work(10);
            var digit = (int)(number / divisor % 10);
            var index = divisor == 100 ? 4 : divisor == 10 ? 2 : 0;
            var one = alphabet[index]; var five = alphabet[index + 1]; var ten = alphabet[index + 2];
            if (digit is 4 or 9) { output[at++] = one; output[at++] = digit == 4 ? five : ten; }
            else
            {
                if (digit >= 5) { output[at++] = five; digit -= 5; }
                for (var i = 0; i < digit; i++) output[at++] = one;
            }
        }
        if (at != output.Length) throw new InvalidOperationException("Roman label size mismatch.");
    }
}
