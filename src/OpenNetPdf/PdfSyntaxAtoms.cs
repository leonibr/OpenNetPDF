using System.Globalization;

namespace OpenNetPdf;

internal static class PdfSyntaxAtoms
{
    private static readonly string[] Names =
    [
        "/Type", "/Subtype", "/Length", "/Filter", "/DecodeParms", "/FlateDecode", "/Root", "/Size", "/Index",
        "/W", "/N", "/First", "/XRef", "/ObjStm", "/Catalog", "/Pages", "/Page", "/Kids", "/Count", "/Parent",
        "/Resources", "/Contents", "/MediaBox", "/CropBox", "/Font", "/Type0", "/BaseFont", "/FontDescriptor",
        "/CIDFontType2", "/CIDSystemInfo", "/Encoding", "/Identity-H", "/ToUnicode", "/XObject", "/Image",
        "/Width", "/Height", "/BitsPerComponent", "/ColorSpace", "/DeviceRGB", "/DeviceGray", "/SMask"
    ];

    internal static ReadOnlySpan<string> NameTokens => Names;

    // This set is fixed at startup. Arbitrary input tokens are never retained.
    private static readonly HashSet<string> Atoms = CreateAtoms();
    internal const int SmallIntegerLimit = 4096;
    private static readonly string?[] smallIntegers = new string?[SmallIntegerLimit];

    private static HashSet<string> CreateAtoms()
    {
        var result = new HashSet<string>(StringComparer.Ordinal)
        {
            "obj", "endobj", "stream", "endstream", "xref", "trailer", "startxref", "R", "true", "false", "null",
            "q", "Q", "cm", "BT", "ET", "Tf", "Tm", "Td", "TD", "T*", "Tj", "TJ", "Do", "rg", "RG", "g", "G",
            "re", "m", "l", "h", "f", "S", "n", "B", "c", "W", "w", "BI", "ID", "EI"
        };
        result.UnionWith(Names);
        return result;
    }

    internal static bool TryGet(ReadOnlySpan<char> token, out string? known)
    {
        if (token.Length is >= 1 and <= 4 && (token.Length == 1 || token[0] != '0'))
        {
            int integer = 0;
            foreach (char character in token)
            {
                if (character is < '0' or > '9') { integer = SmallIntegerLimit; break; }
                integer = integer * 10 + character - '0';
            }
            if (integer < SmallIntegerLimit)
            {
                known = GetSmallInteger(integer);
                return true;
            }
        }
        return Atoms.GetAlternateLookup<ReadOnlySpan<char>>().TryGetValue(token, out known);
    }

    internal static string GetSmallInteger(int integer)
    {
        ref var slot = ref smallIntegers[integer];
        if (Volatile.Read(ref slot) is { } known) return known;
        var canonical = integer.ToString(CultureInfo.InvariantCulture);
        return Interlocked.CompareExchange(ref slot, canonical, null) ?? canonical;
    }

    internal static string Delimiter(int value) => value switch
    {
        '[' => "[", ']' => "]", '(' => "(", ')' => ")", '<' => "<", '>' => ">",
        _ => throw new ArgumentOutOfRangeException(nameof(value))
    };
}
