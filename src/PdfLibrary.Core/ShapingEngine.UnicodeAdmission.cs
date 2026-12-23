// Unicode 17.0.0 script/category admission, generated from official Scripts.txt
// and UnicodeData.txt. See ShapingUnicode.LICENSE.txt for distribution terms.
// https://www.unicode.org/Public/17.0.0/ucd/Scripts.txt
// https://www.unicode.org/Public/17.0.0/ucd/UnicodeData.txt
namespace PdfLibrary;

internal sealed partial class ShapingEngine
{
    private bool ArabicAdmission(int scalar, out bool mark)
        => ArabicAdmission(scalar, Charge, out mark);

    private static bool ArabicAdmission(int scalar, Action<long> work, out bool mark)
    {
        ReadOnlySpan<int> ranges =
        [
        0x610, 0x61A, 1,
        0x620, 0x63F, 0,
        0x641, 0x64A, 0,
        0x64B, 0x65F, 1,
        0x66E, 0x66F, 0,
        0x670, 0x670, 1,
        0x671, 0x6D3, 0,
        0x6D5, 0x6D5, 0,
        0x6D6, 0x6DC, 1,
        0x6DF, 0x6E4, 1,
        0x6E5, 0x6E6, 0,
        0x6E7, 0x6E8, 1,
        0x6EA, 0x6ED, 1,
        0x6EE, 0x6EF, 0,
        0x6FA, 0x6FC, 0,
        0x6FF, 0x6FF, 0,
        0x750, 0x77F, 0,
        0x8A0, 0x8C9, 0,
        0x8CA, 0x8E1, 1,
        0x8E3, 0x8FF, 1,
        ];
        for (var i = 0; i < ranges.Length; i += 3)
        {
            work(1);
            if (scalar >= ranges[i] && scalar <= ranges[i + 1]) { mark = ranges[i + 2] != 0; return true; }
        }
        mark = false; return false;
    }
}
