using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace OpenNetPdf.Tests.Core;

// RFC 1950/1951 test vectors are assembled independently of the managed codecs.
internal static class R1PortableCodecFixtures
{
    internal static byte[] Pdf(byte[] member)
    {
        using var pdf = new MemoryStream();
        void Text(string text) => pdf.Write(Encoding.ASCII.GetBytes(text));
        Text("%PDF-1.7\n");
        long[] offsets = new long[5];
        void Object(int id, string text)
        {
            offsets[id] = pdf.Position;
            Text($"{id} 0 obj\n{text}\nendobj\n");
        }
        Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        Object(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
        Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> /Contents 4 0 R >>");
        offsets[4] = pdf.Position;
        Text($"4 0 obj\n<< /Length {member.Length} /Filter /FlateDecode >>\nstream\n");
        pdf.Write(member);
        Text("\nendstream\nendobj\n");
        var xref = pdf.Position;
        Text("xref\n0 5\n0000000000 65535 f \n");
        for (var id = 1; id <= 4; id++) Text(offsets[id].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Text($"trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return pdf.ToArray();
    }

    internal static byte[] FirstStream(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        var start = text.IndexOf("stream\n", StringComparison.Ordinal);
        if (start < 0) throw new InvalidDataException("Test PDF has no stream.");
        var lengths = Regex.Matches(text[..start], @"/Length\s+(\d+)\b");
        var length = int.Parse(lengths[^1].Groups[1].Value, CultureInfo.InvariantCulture);
        return pdf.AsSpan(start + 7, length).ToArray();
    }

    internal static byte[] BclDecode(byte[] member)
    {
        using var source = new MemoryStream(member, writable: false);
        using var codec = new ZLibStream(source, CompressionMode.Decompress);
        using var decoded = new MemoryStream();
        codec.CopyTo(decoded);
        return decoded.ToArray();
    }

    internal static byte[] BclEncode(byte[] raw)
    {
        using var target = new MemoryStream();
        using (var codec = new ZLibStream(target, CompressionLevel.SmallestSize, leaveOpen: true)) codec.Write(raw);
        return target.ToArray();
    }

    internal static (byte[] Member, byte[] Raw) MatchVector(bool fullWindow)
    {
        var bits = new Bits();
        bits.Put(3, 3); // BFINAL=1, fixed Huffman.
        var prefix = Encoding.ASCII.GetBytes("%" + new string('a', fullWindow ? 32767 : 1));
        foreach (var value in prefix) bits.Fixed(value);
        bits.Fixed(285); // Exact maximum length, 258.
        if (fullWindow) { bits.Code(29, 5); bits.Put(8191, 13); } // Distance 32768.
        else bits.Code(0, 5); // Distance 1, overlapping the output of this match.
        bits.Fixed(10);
        bits.Fixed(256);
        var raw = prefix.Concat(fullWindow ? prefix.Take(258) : Enumerable.Repeat((byte)'a', 258)).Append((byte)10).ToArray();
        return (Frame(bits.Bytes(), raw), raw);
    }

    internal static byte[] Malformed(string name)
    {
        var bits = new Bits();
        switch (name)
        {
            case "reserved-block": bits.Put(7, 3); break;
            case "stored-complement": return [0x78, 0x01, 0x01, 0x01, 0, 0, 0, 0x61, 0, 0, 0, 0];
            case "reserved-literal": bits.Put(3, 3); bits.Fixed(286); break;
            case "reserved-distance": bits.Put(3, 3); bits.Fixed(97); bits.Fixed(257); bits.Code(30, 5); break;
            case "uninitialized-history": bits.Put(3, 3); bits.Fixed(257); bits.Code(0, 5); break;
            case "repeat-first":
                DynamicHeader(bits, [1, 0, 0, 1]);
                bits.Put(1, 1); bits.Put(0, 2); // Symbol 16 before any previous length.
                break;
            case "repeat-overflow":
                DynamicHeader(bits, [0, 0, 1, 1]);
                bits.Put(1, 1); bits.Put(127, 7); bits.Put(1, 1); bits.Put(127, 7);
                break;
            case "oversubscribed-codes": DynamicHeader(bits, [1, 1, 1, 0]); break;
            case "incomplete-codes": DynamicHeader(bits, [0, 0, 0, 2]); break;
            case "missing-eob": return DynamicLiteralTree(65, 1, includeEob: false);
            case "incomplete-literals": return DynamicLiteralTree(65, 2, includeEob: true);
            case "advertised-window":
                var vector = MatchVector(true).Member;
                vector[0] = 0x08; vector[1] = 0x1d; // Valid FCHECK, advertised window 256.
                return vector;
            default: throw new ArgumentOutOfRangeException(nameof(name));
        }
        return Frame(bits.Bytes(), []);
    }

    internal static byte[] EmptyDynamic()
    {
        var bits = DynamicLengths(1);
        for (var symbol = 0; symbol < 258; symbol++) bits.Put(symbol == 256 ? 1 : 0, 1);
        bits.Put(0, 1); // The sole EOB code; the empty distance alphabet stays unused.
        return Frame(bits.Bytes(), []);
    }

    private static byte[] DynamicLiteralTree(int literal, int length, bool includeEob)
    {
        var bits = DynamicLengths(length);
        for (var symbol = 0; symbol < 258; symbol++)
            bits.Put(symbol == literal || includeEob && symbol == 256 ? 1 : 0, 1);
        return Frame(bits.Bytes(), []);
    }

    private static Bits DynamicLengths(int nonzeroLength)
    {
        var bits = new Bits();
        bits.Put(5, 3); bits.Put(0, 5); bits.Put(0, 5); bits.Put(14, 4);
        int[] order = [16, 17, 18, 0, 8, 7, 9, 6, 10, 5, 11, 4, 12, 3, 13, 2, 14, 1];
        foreach (var symbol in order) bits.Put(symbol == 0 || symbol == nonzeroLength ? 1 : 0, 3);
        return bits;
    }

    private static void DynamicHeader(Bits bits, int[] codeLengths)
    {
        bits.Put(5, 3); bits.Put(0, 5); bits.Put(0, 5); bits.Put(0, 4);
        foreach (var length in codeLengths) bits.Put(length, 3);
    }

    private static byte[] Frame(byte[] deflate, byte[] raw)
    {
        uint s1 = 1, s2 = 0;
        foreach (var value in raw) { s1 = (s1 + value) % 65521; s2 = (s2 + s1) % 65521; }
        var adler = s2 << 16 | s1;
        return [0x78, 0x01, .. deflate, (byte)(adler >> 24), (byte)(adler >> 16), (byte)(adler >> 8), (byte)adler];
    }

    private sealed class Bits
    {
        private readonly List<byte> bytes = [];
        private int used;
        internal void Put(int value, int count)
        {
            for (var bit = 0; bit < count; bit++)
            {
                if (used == 0) bytes.Add(0);
                bytes[^1] |= (byte)(((value >> bit) & 1) << used);
                used = (used + 1) & 7;
            }
        }
        internal void Code(int value, int count)
        {
            for (var bit = count - 1; bit >= 0; bit--) Put((value >> bit) & 1, 1);
        }
        internal void Fixed(int symbol)
        {
            if (symbol <= 143) Code(0x30 + symbol, 8);
            else if (symbol <= 255) Code(0x190 + symbol - 144, 9);
            else if (symbol <= 279) Code(symbol - 256, 7);
            else Code(0xc0 + symbol - 280, 8);
        }
        internal byte[] Bytes() => bytes.ToArray();
    }
}
