using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class RasterTextSample
{
    internal static readonly string[] MetricRecipes = ["metric-origin", "metric-horizontal", "metric-vertical",
        "metric-empty", "metric-nested", "metric-use-last", "metric-vmtx"];

    internal static string MetricConstruction(string recipe) => recipe switch
    {
        "metric-origin" => "Original rectangle: xMin120, lsb-40, left phantom160; final outline X subtracts160.",
        "metric-horizontal" => "Parent prefix left/right anchors match child right/left phantoms; original contour indices exclude metric points.",
        "metric-vertical" => "Top/bottom cross-anchors consume synthetic OS/2 phantoms1000/-300; stored hhea900/-200 is not selected.",
        "metric-empty" => "An empty loca glyph supplies real hmtx left70/right570; USE_MY_METRICS keeps these untransformed after invisible placement.",
        "metric-nested" => "Two composite levels: the second inner outline aligns its complete-child left phantom to the parent's prefix right phantom.",
        "metric-use-last" => "Two metric selections: last half-scaled, translated marker wins with its untransformed left-40; PDF advance remains600.",
        "metric-vmtx" => "Supplied vhea/vmtx top900/bottom-200, including trailing bearings and repeated last height; no synthetic fallback.",
        _ => throw new ArgumentOutOfRangeException(nameof(recipe))
    };

    // Original AM geometry, not a modified or renamed licensed font. These are
    // construction facts, not measured pixel or rasterizer-oracle claims.
    internal static byte[] OutlineRightsSource(CancellationToken token)
        =>MetricSource("metric-origin",token,embeddingRights:0x0100);

    private static byte[] MetricSource(string recipe, CancellationToken token,ushort embeddingRights=0)
    {
        if (Array.IndexOf(MetricRecipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        token.ThrowIfCancellationRequested(); byte[] font = MetricFont(recipe, token,embeddingRights);
        try
        {
            // The three pen guides follow PDF width600 at size52 (31.2pt). Font
            // metrics govern outline origin/attachments; they never set PDF advance.
            const string paint = "q .82 G .4 w 12 82 m 228 82 l S 35 8 m 35 172 l S 66.2 8 m 66.2 172 l S 97.4 8 m 97.4 172 l S Q\n.15 .45 .75 rg BT /F1 52 Tf 1 0 0 1 35 82 Tm (AAA) Tj ET\n";
            const string mapping = "/CIDInit /ProcSet findresource begin\n12 dict begin\nbegincmap\n/CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def\n/CMapName /AMMetricMapping def\n/CMapType 2 def\n1 begincodespacerange\n<00> <FF>\nendcodespacerange\n1 beginbfchar\n<41> <0041>\nendbfchar\nendcmap\nCMapName currentdict /CMap defineresource pop\nend\nend\n";
            using var output = new MemoryStream(new byte[SourceLimit], true); output.SetLength(0);
            var offsets = new long[9]; int next = 1;
            Write("%PDF-1.7\n");
            Object("<< /Type /Catalog /Pages 2 0 R >>");
            Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>");
            Object("<< /Length " + Number(Encoding.ASCII.GetByteCount(paint)) + " >>\nstream\n" + paint + "endstream");
            Object("<< /Type /Font /Subtype /TrueType /BaseFont /AMMetricGeometry-Regular /Encoding /WinAnsiEncoding /FirstChar 65 /LastChar 65 /Widths [600] /FontDescriptor 6 0 R /ToUnicode 8 0 R >>");
            Object("<< /Type /FontDescriptor /FontName /AMMetricGeometry-Regular /Flags 32 /FontBBox [-500 -1500 1600 1800] /ItalicAngle 0 /Ascent 1000 /Descent -300 /CapHeight 700 /StemV 200 /FontFile2 7 0 R >>");
            offsets[next++] = output.Position;
            Write("7 0 obj\n<< /Length " + Number(font.Length) + " /Length1 " + Number(font.Length) + " >>\nstream\n");
            output.Write(font); Write("\nendstream\nendobj\n");
            Object("<< /Length " + Number(Encoding.ASCII.GetByteCount(mapping)) + " >>\nstream\n" + mapping + "endstream");
            long xref = output.Position;
            Write("xref\n0 9\n0000000000 65535 f \n");
            for (int i = 1; i < offsets.Length; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Write("trailer\n<< /Size 9 /Root 1 0 R >>\nstartxref\n" + Number(xref) + "\n%%EOF\n");
            token.ThrowIfCancellationRequested(); return output.ToArray();
            void Object(string value)
            {
                token.ThrowIfCancellationRequested(); int number = next++; offsets[number] = output.Position;
                Write(Number(number) + " 0 obj\n" + value + "\nendobj\n");
            }
            void Write(string value) { token.ThrowIfCancellationRequested(); output.Write(Encoding.ASCII.GetBytes(value)); }
        }
        finally { Array.Clear(font); }
    }

    private readonly record struct MetricComponent(ushort Flags, ushort Glyph, short First, short Second, short Scale = 16384);

    private static byte[] MetricFont(string recipe, CancellationToken token,ushort embeddingRights=0)
    {
        const int glyphCount = 6;
        //0 empty,1 H metadata witness,2 main box,3 small marker,4/5 recipe composites.
        var glyphs = new byte[][] { [], MetricRectangle(20, 0, 220, 700), MetricRectangle(120, 0, 320, 700),
            MetricRectangle(0, 0, 160, 180), [], [] };
        short[] lsb = [-70, 20, -40, 40, 120, 120];
        int root = 4;
        short[] maximaY = [0, 700, 700, 180, 700, 0];
        switch (recipe)
        {
            case "metric-origin":
                glyphs[4] = MetricRectangle(120, 0, 320, 700); lsb[4] = -40;
                break;
            case "metric-horizontal":
                // p4+left -> n4+right; then p8+right -> n4+left.
                glyphs[4] = MetricComposite(-260, 0, 800, 700,
                    new(0x23, 2, 0, 0), new(0x21, 3, 4, 5), new(0x01, 3, 9, 4)); lsb[4] = -260;
                break;
            case "metric-vertical":
            case "metric-vmtx":
                // Parent top -> child bottom, parent bottom -> child top. All
                // fallback quartets share1000/-300; supplied vmtx shares900/-200.
                bool supplied = recipe == "metric-vmtx";
                short low = (short)(supplied ? -1100 : -1300), high = (short)(supplied ? 1280 : 1480);
                glyphs[4] = MetricComposite(0, low, 320, high,
                    new(0x23, 2, 0, 0), new(0x21, 3, 6, 7), new(0x01, 3, 11, 6));
                lsb[4] = 0; maximaY[4] = high;
                break;
            case "metric-empty":
                // Second child has no contours: prefix stays4, its N is0. Its
                // hmtx quartet replaces parent metrics before the final marker.
                glyphs[4] = MetricComposite(120, 0, 770, 700,
                    new(0x23, 2, 0, 0), new(0x221, 0, 4, 1), new(0x01, 3, 5, 4));
                break;
            case "metric-nested":
                glyphs[4] = MetricComposite(120, 0, 800, 700, new(0x23, 2, 0, 0), new(0x01, 3, 5, 4));
                lsb[4] = 20;
                glyphs[5] = MetricComposite(120, 0, 1300, 700, new(0x23, 4, 0, 0), new(0x01, 4, 9, 8));
                maximaY[5] = 700; root = 5;
                break;
            case "metric-use-last":
                // Raw marker left=-40 wins over main-box left160, despite its
                // half-scale and x500 placement. It is not a PDF advance change.
                glyphs[4] = MetricComposite(120, 0, 580, 700,
                    new(0x223, 2, 0, 0), new(0x20b, 3, 500, 0, 8192));
                break;
            default: throw new ArgumentOutOfRangeException(nameof(recipe));
        }
        token.ThrowIfCancellationRequested();
        using var outlines = new MemoryStream(); var locations = new byte[4 * (glyphCount + 1)];
        for (int i = 0; i < glyphCount; i++)
        {
            token.ThrowIfCancellationRequested(); MetricU32(locations, 4 * i, (uint)outlines.Position); outlines.Write(glyphs[i]);
            while ((outlines.Position & 3) != 0) outlines.WriteByte(0);
        }
        MetricU32(locations, 4 * glyphCount, (uint)outlines.Position);
        int minimumX = int.MaxValue, minimumY = int.MaxValue, maximumX = int.MinValue, maximumY = int.MinValue;
        int minimumBearing = int.MaxValue, minimumRightBearing = int.MaxValue, maximumExtent = int.MinValue;
        for (int i = 0; i < glyphCount; i++)
        {
            int left = 0, bottom = 0, right = 0, top = 0;
            if (glyphs[i].Length != 0)
            {
                left = BinaryPrimitives.ReadInt16BigEndian(glyphs[i].AsSpan(2, 2)); bottom = BinaryPrimitives.ReadInt16BigEndian(glyphs[i].AsSpan(4, 2));
                right = BinaryPrimitives.ReadInt16BigEndian(glyphs[i].AsSpan(6, 2)); top = BinaryPrimitives.ReadInt16BigEndian(glyphs[i].AsSpan(8, 2));
                minimumX = Math.Min(minimumX, left); minimumY = Math.Min(minimumY, bottom);
                maximumX = Math.Max(maximumX, right); maximumY = Math.Max(maximumY, top);
            }
            int advance = i == 0 ? 500 : i == 3 ? 300 : 600;
            minimumBearing = Math.Min(minimumBearing, lsb[i]);
            minimumRightBearing = Math.Min(minimumRightBearing, advance - lsb[i] - (right - left));
            maximumExtent = Math.Max(maximumExtent, lsb[i] + right - left);
        }
        var head = new byte[54]; MetricU32(head, 0, 0x10000); MetricU32(head, 4, 0x10000); MetricU32(head, 12, 0x5f0f3cf5);
        MetricU16(head, 18, 1000); MetricBox(head, 36, (short)minimumX, (short)minimumY, (short)maximumX, (short)maximumY); MetricU16(head, 46, 8); MetricU16(head, 50, 1);
        var maxp = new byte[32]; MetricU32(maxp, 0, 0x10000); MetricU16(maxp, 4, glyphCount);
        MetricU16(maxp, 6, 4); MetricU16(maxp, 8, 1); MetricU16(maxp, 10, 32); MetricU16(maxp, 12, 8);
        MetricU16(maxp, 14, 2); MetricU16(maxp, 28, 3); MetricU16(maxp, 30, 3);
        var hhea = new byte[36]; MetricU32(hhea, 0, 0x10000); MetricI16(hhea, 4, 900); MetricI16(hhea, 6, -200);
        MetricU16(hhea, 10, 600); MetricI16(hhea, 12, (short)minimumBearing); MetricI16(hhea, 14, (short)minimumRightBearing); MetricI16(hhea, 16, (short)maximumExtent);
        MetricI16(hhea, 18, 1); MetricU16(hhea, 34, 5);
        // Five long metrics and a trailing gid5 bearing exercise repeated advance.
        ushort[] advances = [500, 600, 600, 300, 600]; var hmtx = new byte[22];
        for (int i = 0; i < 5; i++) { MetricU16(hmtx, 4 * i, advances[i]); MetricI16(hmtx, 4 * i + 2, lsb[i]); }
        MetricI16(hmtx, 20, lsb[5]);
        var os2 = new byte[96]; MetricU16(os2, 0, 2); MetricI16(os2, 2, 600); MetricU16(os2, 4, 400); MetricU16(os2, 6, 5);
        MetricU16(os2,8,embeddingRights);
        Encoding.ASCII.GetBytes("AM  ").CopyTo(os2, 58); MetricU16(os2, 64, 65); MetricU16(os2, 66, 72);
        MetricI16(os2, 68, 1000); MetricI16(os2, 70, -300); MetricU16(os2, 74, 1000); MetricU16(os2, 76, 300);
        MetricI16(os2, 86, 500); MetricI16(os2, 88, 700);
        var post = new byte[32]; MetricU32(post, 0, 0x30000);
        // Only A and H are encoded; no substitution of source glyphs or reshaping.
        var cmap = new byte[52]; MetricU16(cmap, 2, 1); MetricU16(cmap, 4, 3); MetricU16(cmap, 6, 10); MetricU32(cmap, 8, 12);
        MetricU16(cmap, 12, 12); MetricU32(cmap, 16, 40); MetricU32(cmap, 24, 2);
        MetricU32(cmap, 28, 65); MetricU32(cmap, 32, 65); MetricU32(cmap, 36, (uint)root);
        MetricU32(cmap, 40, 72); MetricU32(cmap, 44, 72); MetricU32(cmap, 48, 1);
        var tables = new List<(string Tag, byte[] Bytes)>(12) {
            ("OS/2", os2), ("cmap", cmap), ("glyf", outlines.ToArray()), ("head", head), ("hhea", hhea),
            ("hmtx", hmtx), ("loca", locations), ("maxp", maxp), ("name", MetricNames()), ("post", post)
        };
        if (recipe == "metric-vmtx")
        {
            var vhea = new byte[36]; MetricU32(vhea, 0, 0x10000); MetricI16(vhea, 4, 900); MetricI16(vhea, 6, -200);
            MetricU16(vhea, 10, 1100); MetricI16(vhea, 20, 1); MetricU16(vhea, 34, 2);
            var vmtx = new byte[16];
            for (int i = 0; i < glyphCount; i++)
            {
                int at = i < 2 ? 4 * i : 8 + 2 * (i - 2);
                if (i < 2) { MetricU16(vmtx, at, 1100); at += 2; }
                MetricI16(vmtx, at, (short)(900 - maximaY[i]));
            }
            tables.Add(("vhea", vhea)); tables.Add(("vmtx", vmtx));
        }
        return MetricSfnt(tables, token);
    }

    private static byte[] MetricRectangle(short left, short bottom, short right, short top)
    {
        var bytes = new byte[34]; MetricI16(bytes, 0, 1); MetricBox(bytes, 2, left, bottom, right, top);
        MetricU16(bytes, 10, 3); for (int i = 14; i < 18; i++) bytes[i] = 1;
        short[] xs = [left, (short)(right - left), 0, (short)(left - right)];
        short[] ys = [bottom, 0, (short)(top - bottom), 0];
        for (int i = 0; i < 4; i++) { MetricI16(bytes, 18 + 2 * i, xs[i]); MetricI16(bytes, 26 + 2 * i, ys[i]); }
        return bytes;
    }
    private static byte[] MetricComposite(short left, short bottom, short right, short top, params MetricComponent[] components)
    {
        int length = 10; foreach (var component in components) length += 8 + ((component.Flags & 8) == 0 ? 0 : 2);
        var bytes = new byte[length]; MetricI16(bytes, 0, -1); MetricBox(bytes, 2, left, bottom, right, top); int at = 10;
        foreach (var component in components)
        {
            MetricU16(bytes, at, component.Flags); MetricU16(bytes, at + 2, component.Glyph);
            MetricI16(bytes, at + 4, component.First); MetricI16(bytes, at + 6, component.Second); at += 8;
            if ((component.Flags & 8) != 0) { MetricI16(bytes, at, component.Scale); at += 2; }
        }
        return bytes;
    }
    private static byte[] MetricNames()
    {
        string[] values = ["AMMetricGeometry", "Regular", "AM Metric Geometry Regular", "AMMetricGeometry-Regular"]; int[] ids = [1, 2, 4, 6];
        byte[][] strings = values.Select(Encoding.BigEndianUnicode.GetBytes).ToArray();
        var bytes = new byte[54 + strings.Sum(v => v.Length)]; MetricU16(bytes, 2, 4); MetricU16(bytes, 4, 54); int used = 0;
        for (int i = 0; i < strings.Length; i++)
        {
            int at = 6 + 12 * i; MetricU16(bytes, at, 3); MetricU16(bytes, at + 2, 1); MetricU16(bytes, at + 4, 0x409);
            MetricU16(bytes, at + 6, ids[i]); MetricU16(bytes, at + 8, strings[i].Length); MetricU16(bytes, at + 10, used);
            strings[i].CopyTo(bytes, 54 + used); used += strings[i].Length;
        }
        return bytes;
    }
    private static byte[] MetricSfnt(List<(string Tag, byte[] Bytes)> tables, CancellationToken token)
    {
        tables.Sort((a, b) => string.CompareOrdinal(a.Tag, b.Tag));
        int size = 12 + 16 * tables.Count; foreach (var table in tables) size = checked(size + ((table.Bytes.Length + 3) & ~3));
        if (size > 65536) throw new InvalidOperationException("The fixed metric font exceeds its sample allowance.");
        var font = new byte[size]; MetricU32(font, 0, 0x10000); MetricU16(font, 4, tables.Count);
        int power = 1, selector = 0; while (power * 2 <= tables.Count) { power *= 2; selector++; }
        MetricU16(font, 6, 16 * power); MetricU16(font, 8, selector); MetricU16(font, 10, 16 * (tables.Count - power));
        int cursor = 12 + 16 * tables.Count, head = 0;
        for (int i = 0; i < tables.Count; i++)
        {
            token.ThrowIfCancellationRequested(); var table = tables[i]; int at = 12 + 16 * i;
            Encoding.ASCII.GetBytes(table.Tag).CopyTo(font, at); MetricU32(font, at + 4, MetricChecksum(table.Bytes));
            MetricU32(font, at + 8, (uint)cursor); MetricU32(font, at + 12, (uint)table.Bytes.Length);
            table.Bytes.CopyTo(font, cursor); if (table.Tag == "head") head = cursor; cursor += (table.Bytes.Length + 3) & ~3;
        }
        // Required sfnt product-format checksums, computed only when this fixed
        // sample is requested. No external asset/hash manifest or check runner.
        MetricU32(font, head + 8, unchecked(0xb1b0afbau - MetricChecksum(font)));
        token.ThrowIfCancellationRequested(); return font;
    }
    private static uint MetricChecksum(byte[] bytes)
    {
        uint sum = 0;
        for (int at = 0; at < bytes.Length; at += 4)
        {
            uint word = 0; for (int i = 0; i < 4; i++) word = (word << 8) | (at + i < bytes.Length ? bytes[at + i] : 0u);
            sum = unchecked(sum + word);
        }
        return sum;
    }
    private static void MetricBox(byte[] bytes, int at, short left, short bottom, short right, short top)
    { MetricI16(bytes, at, left); MetricI16(bytes, at + 2, bottom); MetricI16(bytes, at + 4, right); MetricI16(bytes, at + 6, top); }
    private static void MetricU16(byte[] bytes, int at, int value) => BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(at, 2), checked((ushort)value));
    private static void MetricI16(byte[] bytes, int at, short value) => BinaryPrimitives.WriteInt16BigEndian(bytes.AsSpan(at, 2), value);
    private static void MetricU32(byte[] bytes, int at, uint value) => BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(at, 4), value);
}
