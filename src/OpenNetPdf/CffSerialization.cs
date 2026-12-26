using System.Globalization;
using System.Text;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private const string CffCmapStart = "/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /AM-Latin-UCS def\n/CMapType 2 def\n1 begincodespacerange\n<00> <FF>\nendcodespacerange\n95 beginbfchar\n";

    private IEnumerable<FontObjectFragment> CffFragments(SavedFont saved, Action<long> charge)
    {
        var font = saved.Use.Font; var m = font.Metrics!; var first = saved.FirstObject;
        string N(decimal n) { charge(64); return n.ToString("0.######", CultureInfo.InvariantCulture); }
        IEnumerable<string> Name(byte[] bytes)
        {
            charge(256); var text = new StringBuilder(192); text.Append('/');
            foreach (var b in bytes)
            {
                charge(4);
                if (text.Length > 188) { yield return text.ToString(); text.Clear(); }
                if (b is >= 33 and <= 126 && b is not (35 or 37 or 40 or 41 or 47 or 60 or 62 or 91 or 93 or 123 or 125)) text.Append((char)b);
                else { text.Append('#'); text.Append(b.ToString("X2", CultureInfo.InvariantCulture)); }
            }
            if (text.Length != 0) yield return text.ToString();
        }
        charge(m.Name.Length + 64); var name = "/" + m.Name.Replace("#", "#23", StringComparison.Ordinal);
        yield return new(first);
        yield return new(0, "<< /Type /Font /Subtype /Type1 /BaseFont " + name + " /FirstChar 32 /LastChar 126 /Widths [");
        for (var i = 0; i < 95; i++) yield return new(0, (i == 0 ? "" : " ") + N(m.Widths[i]));
        yield return new(0, "] /Encoding << /Type /Encoding /BaseEncoding /WinAnsiEncoding /Differences [32");
        for (var i = 0; i < 95; i++)
        { yield return new(0, " "); foreach (var fragment in Name(m.CffNames![i])) yield return new(0, fragment); }
        yield return new(Text: "] >> /FontDescriptor "); yield return new(ReferenceId: first + 1);
        yield return new(Text: " 0 R /ToUnicode "); yield return new(ReferenceId: first + 3);
        yield return new(Text: " 0 R >>\nendobj\n");
        yield return new(first + 1);
        yield return new(0, "<< /Type /FontDescriptor /FontName " + name + " /Flags " + N(m.Flags) + " /FontBBox [");
        yield return new(0, N(m.XMin) + " " + N(m.YMin) + " " + N(m.XMax) + " " + N(m.YMax));
        yield return new(0, "] /ItalicAngle " + N(m.ItalicAngle) + " /Ascent " + N(m.Ascent) + " /Descent " + N(m.Descent));
        yield return new(Text: " /CapHeight " + N(m.CapHeight) + " /StemV " + N(m.StemV) + " /FontFile3 ");
        yield return new(ReferenceId: first + 2); yield return new(Text: " 0 R >>\nendobj\n");
        yield return new(first + 2);
        yield return new(0, "<< /Length " + N(EncryptedStreamLength(font.Length)) + " /Subtype /OpenType >>\nstream\n");
        yield return new(StreamLength: font.Length);
        for (var at = 0; at < font.Length; at += 1024)
        { int count = Math.Min(1024, font.Length - at); charge(count); yield return new(Bytes: font.ProgramBytes.AsMemory(at, count)); }
        yield return new(EndStream: true);
        yield return new(0, "\nendstream\nendobj\n");
        yield return new(first + 3);
        int cmapLength = CffCmapStart.Length + 95 * 12 + CmapEnd.Length;
        yield return new(0, "<< /Length " + N(EncryptedStreamLength(cmapLength)) + " >>\nstream\n");
        yield return new(StreamLength: cmapLength);
        yield return new(Text: CffCmapStart, StreamText: true);
        for (var code = 32; code <= 126; code++)
        {
            charge(32);
            yield return new(Text: "<" + code.ToString("X2", CultureInfo.InvariantCulture) + "> <" + code.ToString("X4", CultureInfo.InvariantCulture) + ">\n", StreamText: true);
        }
        yield return new(Text: CmapEnd, StreamText: true);
        yield return new(EndStream: true);
        yield return new(0, "\nendstream\nendobj\n");
    }

    private void CheckCffStreams(PdfFont font, string operation)
    {
        if (font.Length > options.MaxContentBytesPerStream || CffCmapStart.Length + 95 * 12 + CmapEnd.Length > options.MaxContentBytesPerStream)
            throw ContentLimit("MaxContentBytesPerStream", operation);
    }

    private void EmitCffFontObjects(SavedFont saved, long[]? offsets, Func<long> position,
        TextFragment emit, ByteFragment raw, Action<long> charge, string operation)
    {
        CheckCffStreams(saved.Use.Font, operation);
        EmitFontFragments(CffFragments(saved, charge), offsets, position, emit, raw, charge);
    }

    private async ValueTask WriteAsyncCffFontObjects(BlankAsyncWriter writer, SavedFont saved, long[] offsets, byte[] raw)
    {
        try
        {
            CheckCffStreams(saved.Use.Font, "SaveAsync");
            void Charge(long amount) { writer.Check(); ChargeContentWork(amount, ref writer.Work, "SaveAsync"); }
            await WriteAsyncFontFragments(writer, CffFragments(saved, Charge), offsets, raw).ConfigureAwait(false);
        }
        finally { writer = null!; saved = default; offsets = null!; raw = null!; }
    }
}
