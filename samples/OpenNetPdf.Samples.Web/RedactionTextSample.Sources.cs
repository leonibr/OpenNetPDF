using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RedactionTextSample
{
    // Original bounded teaching PDF, with independently named source fonts.
    // The first font's complete closure can retire when every use is selected.
    private static async Task<byte[]> Source(string recipe, bool asynchronous, CancellationToken token)
    {
        string show = recipe switch {
            "adjacent-shows" or "no-fabricated-space" => "(SEC) Tj (RET) Tj",
            "tj-array" => "[(SEC) -20 (RET)] TJ",
            "quote-show" => "(SECRET) '",
            "double-quote-show" => "0 0 (SECRET) \"",
            "whole-show" => "(prefix SECRET suffix) Tj",
            "no-match" => "(VISIBLE) Tj",
            _ => "(SECRET) Tj"
        };
        string first = "BT /Selected 14 Tf 18 TL 1 0 0 1 20 120 Tm "
            + (recipe == "invisible" ? "3 Tr " : "") + show + " ET\n";
        if (recipe == "actual-text")
            first = "/Span << /ActualText <FEFF005300450043005200450054> >> BDC BT /Selected 14 Tf 1 0 0 1 20 120 Tm (VISIBLE) Tj ET EMC\n";
        if (recipe == "clip-text") first = "BT /Selected 14 Tf 7 Tr 1 0 0 1 20 120 Tm (SECRET) Tj ET\n";
        if (recipe == "shared-font")
            first += "BT /Selected 14 Tf 1 0 0 1 20 90 Tm (retained same-font use) Tj ET\n";
        string program = "% original selected text program\n" + first
            + "BT /Public 12 Tf 0 Tr 1 0 0 1 20 50 Tm (Public survivor) Tj ET\n";
        bool two = recipe is "shared-program" or "independent-programs";
        var objects = new List<byte[]>();
        int Add(string value) {
            byte[] bytes = Encoding.ASCII.GetBytes(value);
            try { objects.Add(bytes); return objects.Count; } catch { Array.Clear(bytes); throw; }
        }
        void Replace(int number, string value) { Array.Clear(objects[number - 1]); objects[number - 1] = Encoding.ASCII.GetBytes(value); }
        string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";
        using var output = new MemoryStream(new byte[SourceLimit], true); output.SetLength(0);
        try
        {
        int catalog = Add(""); int tree = Add(""); int page = Add("");
        int selectedFont = await Font("sample-abeezee.ttf", "ABeeZee-Regular", false).ConfigureAwait(false);
        int publicFont = await Font("sample-i27-abeezee-italic.ttf", "ABeeZee-Italic", true).ConfigureAwait(false);
        string StreamBody() => "<< /Length " + Encoding.ASCII.GetByteCount(program).ToString(CultureInfo.InvariantCulture)
            + " >>\nstream\n" + program + "endstream";
        int content = Add(StreamBody()); int second = two ? Add("") : 0;
        int otherContent = recipe == "independent-programs" ? Add(StreamBody()) : content;
        string Page(int stream) => "<< /Type /Page /Parent " + Ref(tree)
            + " /MediaBox [0 0 240 180] /Resources << /Font << /Selected " + Ref(selectedFont)
            + " /Public " + Ref(publicFont) + " >> >> /Contents " + Ref(stream) + " >>";
        Replace(catalog, "<< /Type /Catalog /Pages " + Ref(tree) + " >>");
        Replace(tree, "<< /Type /Pages /Kids [" + Ref(page) + (two ? " " + Ref(second) : "")
            + "] /Count " + (two ? "2" : "1") + " >>");
        Replace(page, Page(content)); if (two) Replace(second, Page(otherContent));
        Write("%PDF-1.7\n"); var offsets = new long[objects.Count + 1];
        for (int at = 0; at < objects.Count; at++) {
            token.ThrowIfCancellationRequested(); offsets[at + 1] = output.Position;
            Write((at + 1).ToString(CultureInfo.InvariantCulture) + " 0 obj\n");
            output.Write(objects[at]); Write("\nendobj\n");
        }
        long xref = output.Position;
        Write("xref\n0 " + offsets.Length.ToString(CultureInfo.InvariantCulture) + "\n0000000000 65535 f \n");
        for (int at = 1; at < offsets.Length; at++)
            Write(offsets[at].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write("trailer\n<< /Size " + offsets.Length.ToString(CultureInfo.InvariantCulture) + " /Root " + Ref(catalog)
            + " >>\nstartxref\n" + xref.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
        return output.ToArray();
        }
        finally
        {
            foreach (var value in objects) Array.Clear(value);
            if (output.TryGetBuffer(out var backing)) Array.Clear(backing.Array!);
        }

        void Write(string value)
        { token.ThrowIfCancellationRequested(); byte[] bytes = Encoding.ASCII.GetBytes(value); try { output.Write(bytes); } finally { Array.Clear(bytes); } }
        int AddStream(string header, byte[] payload)
        {
            byte[] prefix = Encoding.ASCII.GetBytes("<< " + header + " /Length " + payload.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n");
            byte[] suffix = Encoding.ASCII.GetBytes("\nendstream");
            byte[]? body = null;
            try
            {
                body = new byte[prefix.Length + payload.Length + suffix.Length];
                prefix.CopyTo(body, 0); payload.CopyTo(body, prefix.Length); suffix.CopyTo(body, prefix.Length + payload.Length);
                objects.Add(body); body = null; return objects.Count;
            }
            finally { Array.Clear(prefix); Array.Clear(suffix); if (body is not null) Array.Clear(body); }
        }
        async Task<int> Font(string resource, string name, bool italic)
        {
            int dictionary = Add(""); int descriptor = Add("");
            await using var input = typeof(RedactionTextSample).Assembly.GetManifestResourceStream(resource)
                ?? throw new InvalidOperationException("The fixed licensed teaching font is missing.");
            if (input.Length is <= 0 or > 49152) throw new InvalidOperationException("The fixed teaching font exceeds its allowance.");
            byte[] bytes = new byte[(int)input.Length]; int program;
            try
            {
                if (asynchronous) await input.ReadExactlyAsync(bytes, token).ConfigureAwait(false); else input.ReadExactly(bytes);
                program = AddStream("/Length1 " + bytes.Length.ToString(CultureInfo.InvariantCulture), bytes);
            }
            finally { Array.Clear(bytes); }
            const string mapping = "/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def /CMapName /AMTeachingASCII def /CMapType 2 def 1 begincodespacerange <00> <FF> endcodespacerange 1 beginbfrange <20> <7E> <0020> endbfrange endcmap CMapName currentdict /CMap defineresource pop end end\n";
            byte[] map = Encoding.ASCII.GetBytes(mapping); int unicode;
            try { unicode = AddStream("", map); } finally { Array.Clear(map); }
            Replace(dictionary, "<< /Type /Font /Subtype /TrueType /BaseFont /" + name
                + " /Encoding /WinAnsiEncoding /FirstChar 32 /LastChar 126 /Widths ["
                + string.Join(' ', Enumerable.Repeat("600", 95)) + "] /FontDescriptor " + Ref(descriptor) + " /ToUnicode " + Ref(unicode) + " >>");
            Replace(descriptor, "<< /Type /FontDescriptor /FontName /" + name
                + " /Flags 32 /FontBBox [-300 -400 1400 1200] /ItalicAngle " + (italic ? "-12" : "0")
                + " /Ascent 1000 /Descent -300 /CapHeight 700 /StemV 80 /FontFile2 " + Ref(program) + " >>");
            return dictionary;
        }
    }
}
