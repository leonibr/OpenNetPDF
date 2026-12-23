using System.Globalization;

namespace PdfLibrary;

// PDF numbers have no exponent syntax. Preserve the invariant roundtrip digits
// of a finite double, expanding only the decimal position, without rounding.
internal static class NavigationNumberData
{
    internal static int Format(double value, Span<char> destination, Action<long> work)
    {
        work(512);
        if (!double.IsFinite(value)) throw new ArgumentOutOfRangeException(nameof(value));
        // Includes a negative minimum subnormal and the maximum finite integer.
        if (destination.Length < 350) throw new ArgumentException("A 350-character buffer is required.", nameof(destination));
        if (value == 0) { destination[0] = '0'; return 1; }
        Span<char> formatted = stackalloc char[32];
        if (!value.TryFormat(formatted, out var length, "R", CultureInfo.InvariantCulture))
            throw new InvalidOperationException("Roundtrip number buffer is too small.");
        var negative = formatted[0] == '-';
        var at = negative ? 1 : 0;
        Span<char> digits = stackalloc char[32];
        var count = 0; var decimalPosition = -1;
        while (at < length && formatted[at] is not ('E' or 'e'))
        {
            var c = formatted[at++];
            if (c == '.') decimalPosition = count;
            else digits[count++] = c;
        }
        if (decimalPosition < 0) decimalPosition = count;
        if (at < length)
        {
            at++;
            var exponentNegative = false;
            if (formatted[at] is '+' or '-') exponentNegative = formatted[at++] == '-';
            var exponent = 0;
            while (at < length) exponent = checked(exponent * 10 + formatted[at++] - '0');
            decimalPosition += exponentNegative ? -exponent : exponent;
        }
        var written = 0;
        if (negative) destination[written++] = '-';
        if (decimalPosition <= 0)
        {
            destination[written++] = '0'; destination[written++] = '.';
            destination.Slice(written, -decimalPosition).Fill('0'); written -= decimalPosition;
            digits[..count].CopyTo(destination[written..]); written += count;
        }
        else if (decimalPosition >= count)
        {
            digits[..count].CopyTo(destination[written..]); written += count;
            destination.Slice(written, decimalPosition - count).Fill('0'); written += decimalPosition - count;
        }
        else
        {
            digits[..decimalPosition].CopyTo(destination[written..]); written += decimalPosition;
            destination[written++] = '.';
            digits.Slice(decimalPosition, count - decimalPosition).CopyTo(destination[written..]);
            written += count - decimalPosition;
        }
        return written;
    }
}
