using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class LossyOptimizationSample
{
    private static object SemanticFacts(PdfDocumentBuilder builder, int pages, CancellationToken token) => new {
        annotations = Enumerable.Range(0, pages).Select(page => new { page,
            items = builder.GetAnnotations(page, token).Items.Select(item => new { item.Index, item.Name, item.Appearance }).ToArray() }).ToArray(),
        optionalContent = builder.GetOptionalContent(token),
        structure = StructureFoundationSample.Project(builder.GetStructure(token))
    };
    private static async Task<Setup> PopulateCopied(PdfDocumentBuilder builder, string recipe, bool asynchronous, CancellationToken token)
    {
        // This small original handle is within8x8; actual copied candidates supply
        // the reduction outcome. Keep the handle for post-save reuse observations.
        var asset = await Asset(builder, "png-rgb", asynchronous, token).ConfigureAwait(false);
        var page = builder.AddPage(new(320, 240)); page.DrawImage(asset.Image, 20, 20, 40, 20, token);
        byte[] bytes = recipe == "copied-jpx-hold"
            ? await CodecRenderSample.Source("jp2-lossless-rgb", asynchronous, token).ConfigureAwait(false)
            : await CopiedSource(recipe, asynchronous, token).ConfigureAwait(false);
        byte[]? duplicate = recipe is "copied-all-options" or "copied-protected" ? bytes.AsSpan().ToArray() : null;
        try {
            var facts = await ImportCopied(builder, bytes, asynchronous, token).ConfigureAwait(false);
            object[] sources = [asset.Facts, facts];
            if (duplicate is not null) {
                var second = await ImportCopied(builder, duplicate, asynchronous, token).ConfigureAwait(false);
                sources = [asset.Facts, facts, second];
            }
            return new(asset.Image, duplicate is null ? 2 : 3, sources, () => page.DrawImage(asset.Image, 100, 20, 40, 20, token));
        }
        finally { if (duplicate is not null) Array.Clear(duplicate); Array.Clear(bytes); }
    }
    private static async Task<object> ImportCopied(PdfDocumentBuilder builder, byte[] bytes, bool asynchronous, CancellationToken token)
    {
        if (bytes.Length > SourceLimit) { Array.Clear(bytes); throw new InvalidOperationException("Fixed copied source exceeds64KiB."); }
        var input = new Input(bytes, asynchronous); PdfDocument? document = null; Exception? primary = null;
        try {
            document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false)
                : PdfDocument.Open(input, OpenOptions(), token);
            var options = new PdfImportOptions { MaxPagesPerImport = 1, MaxClosureObjects = 2048,
                MaxCopiedBytes = SourceLimit, MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(60) };
            if (asynchronous) await builder.ImportPagesAsync(document, [0], options, token).ConfigureAwait(false);
            else builder.ImportPages(document, [0], options, token);
            await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); document = null;
            return new { sourceBytes = bytes.Length, input.Closed, input.AsyncReads, input.AsyncDisposed,
                selectedPages = new[] { 0 }, ownership = "Original typed image dictionaries and streams imported before the source closes; no source retained for Save." };
        }
        catch (Exception error) { primary = error; throw; }
        finally {
            try { if (document is not null) {
                try { await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); }
                catch (Exception) when (primary is not null) { primary.Data["PdfLibrary.SampleCleanupFailed"] = true; }
            } }
            finally { try { await input.Close().ConfigureAwait(false); } finally { Array.Clear(bytes); } }
        }
    }
    // Fixed original native source programs; this writer is a request-time sample
    // producer, not a general codec/COS API or an independent output validator.
    private static async Task<byte[]> CopiedSource(string recipe, bool asynchronous, CancellationToken token)
    {
        bool jpeg = recipe is "copied-jpeg" or "copied-jpeg-hex" or "copied-jpeg-flate";
        int dimension = jpeg ? 64 : 32;
        byte[]? payload = null;
        string filter = "", parameters = "";
        try {
            if (jpeg) {
                payload = await CopiedJpeg(asynchronous, token).ConfigureAwait(false);
                filter = " /Filter /DCTDecode";
                if (recipe is "copied-jpeg-hex" or "copied-jpeg-flate") {
                    byte[] encoded = recipe == "copied-jpeg-hex" ? Hex(payload) : Flate(payload);
                    Array.Clear(payload); payload = encoded;
                    filter = recipe == "copied-jpeg-hex" ? " /Filter [/ASCIIHexDecode /DCTDecode]" : " /Filter [/FlateDecode /DCTDecode]";
                    parameters = " /DecodeParms [null << /ColorTransform 1 >>]";
                }
            }
            else {
                var raw = new byte[1024];
                try {
                    for (int y = 0; y < 32; y++) for (int x = 0; x < 32; x++) {
                        token.ThrowIfCancellationRequested(); raw[y * 32 + x] = (byte)(16 + x);
                    }
                    switch (recipe) {
                        case "copied-asciihex": payload = Hex(raw); filter = " /Filter /ASCIIHexDecode"; break;
                        case "copied-ascii85": payload = Encoding.ASCII.GetBytes(new string('z', 256) + "~>"); filter = " /Filter /ASCII85Decode"; break;
                        case "copied-runlength":
                            payload = new byte[17]; for (int i = 0; i < 8; i++) payload[2 * i] = 129;
                            payload[16] = 128; filter = " /Filter /RunLengthDecode"; break;
                        case "copied-lzw": payload = LiteralLzw(raw, token); filter = " /Filter /LZWDecode"; break;
                        case "copied-lzw-predictor":
                            for (int y = 0; y < 32; y++) for (int x = 1; x < 32; x++) raw[y * 32 + x] = 1;
                            payload = LiteralLzw(raw, token); filter = " /Filter /LZWDecode";
                            parameters = " /DecodeParms << /EarlyChange 0 /Predictor 2 /Colors 1 /BitsPerComponent 8 /Columns 32 >>"; break;
                        case "copied-flate": payload = Flate(raw); filter = " /Filter /FlateDecode"; break;
                        case "copied-flate-predictor":
                            var rows = new byte[33 * 32];
                            try {
                                for (int y = 0; y < 32; y++) { rows[y * 33] = 2;
                                    if (y == 0) raw.AsSpan(0, 32).CopyTo(rows.AsSpan(1, 32)); }
                                payload = Flate(rows);
                            }
                            finally { Array.Clear(rows); }
                            filter = " /Filter /FlateDecode";
                            parameters = " /DecodeParms << /Predictor 12 /Colors 1 /BitsPerComponent 8 /Columns 32 >>"; break;
                        default: payload = raw.AsSpan().ToArray(); break;
                    }
                }
                finally { Array.Clear(raw); }
            }
            bool scopes = recipe is "copied-shared-scopes" or "copied-all-options" or "copied-protected";
            bool mask = recipe == "copied-mask-and-paint", optional = recipe == "copied-optional-hold";
            bool inline = recipe is "copied-inline" or "copied-inline-unused";
            using var output = new MemoryStream(new byte[SourceLimit], true); output.SetLength(0);
            try {
                var offsets = new List<long>(13) { 0 }; Write("%PDF-1.7\n");
                Object("<< /Type /Catalog /Pages 2 0 R" + (optional ? " /OCProperties << /OCGs [12 0 R] /D << /BaseState /ON >> >>" : "") + " >>");
                Object("<< /Type /Pages /Count 1 /Kids [3 0 R] >>");
                string resources = "<< /XObject << /Im 5 0 R /Outer 6 0 R /Parent 11 0 R >> /Pattern << /P 10 0 R >> >>";
                Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 320 240] /Resources " + resources
                    + " /Contents 4 0 R" + (scopes ? " /Annots [9 0 R]" : "") + " >>");
                string paint = "q 90 0 0 90 20 120 cm /Im Do Q\nq 60 0 0 60 150 120 cm /Im Do Q\n";
                if (scopes) paint += "/Outer Do\n/Pattern cs /P scn 20 20 180 60 re f\n";
                if (mask) paint += "q 90 0 0 90 210 120 cm /Parent Do Q\n";
                if (inline) paint += "q 30 0 0 20 260 30 cm BI /W 2 /H 1 /BPC 8 /CS /G ID \u0000\u007f EI Q\n";
                Stream("", Encoding.ASCII.GetBytes(paint));
                string color = jpeg ? "/DeviceRGB" : recipe == "copied-calgray-hold"
                    ? "[/CalGray << /WhitePoint [.9642 1 .8249] /Gamma 2.2 >>]" : "/DeviceGray";
                string extra = recipe == "copied-unknown-null" ? " /AMUnknown null"
                    : recipe == "copied-decode-hold" ? " /Decode [.1 .9]" : optional ? " /OC 12 0 R" : "";
                Stream("/Type /XObject /Subtype /Image /Width " + N(dimension) + " /Height " + N(dimension)
                    + " /ColorSpace " + color + " /BitsPerComponent 8" + filter + parameters + extra, payload);
                Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 320 240] /Resources << /XObject << /Inner 7 0 R >> >>",
                    Encoding.ASCII.GetBytes("q 1 0 0 1 100 40 cm /Inner Do Q\n"));
                Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 60 60] /Resources << /XObject << /Im 5 0 R >> >>",
                    Encoding.ASCII.GetBytes("q 60 0 0 60 0 0 cm /Im Do Q\n"));
                Stream("/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 60 60] /Resources << /XObject << /Inner 7 0 R >> >>",
                    Encoding.ASCII.GetBytes("/Inner Do\n"));
                Object("<< /Type /Annot /Subtype /Square /P 3 0 R /Rect [230 20 290 80] /F 0 /NM (Shared image appearance) /AP << /N 8 0 R >> >>");
                Stream("/Type /Pattern /PatternType 1 /PaintType 1 /TilingType 1 /BBox [0 0 24 24] /XStep 28 /YStep 28 /Resources << /XObject << /Im 5 0 R >> >>",
                    Encoding.ASCII.GetBytes("q 24 0 0 24 0 0 cm /Im Do Q\n"));
                // This independent image retains a reverse SMask edge to the same
                // image painted directly above; it must not permit mask reduction.
                Stream("/Type /XObject /Subtype /Image /Width 32 /Height 32 /ColorSpace /DeviceGray /BitsPerComponent 8"
                    + (mask ? " /SMask 5 0 R" : ""), new byte[1024]);
                Object("<< /Type /OCG /Name (Retained image identity) /Intent /View >>");
                long xref = output.Position; Write("xref\n0 " + N(offsets.Count) + "\n0000000000 65535 f \n");
                for (int i = 1; i < offsets.Count; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
                Write("trailer\n<< /Size " + N(offsets.Count) + " /Root 1 0 R >>\nstartxref\n" + N(xref) + "\n%%EOF\n");
                return output.ToArray();
                void Write(string text) { token.ThrowIfCancellationRequested(); var bytes = Encoding.ASCII.GetBytes(text);
                    try { output.Write(bytes); } finally { Array.Clear(bytes); } }
                void Object(string body) { offsets.Add(output.Position); Write(N(offsets.Count - 1) + " 0 obj\n" + body + "\nendobj\n"); }
                void Stream(string header, byte[] bytes) {
                    try {
                        offsets.Add(output.Position); Write(N(offsets.Count - 1) + " 0 obj\n<< " + header + " /Length " + N(bytes.Length) + " >>\nstream\n");
                        for (int at = 0; at < bytes.Length; at += 1024) {
                            token.ThrowIfCancellationRequested(); output.Write(bytes.AsSpan(at, Math.Min(1024, bytes.Length - at)));
                        }
                        Write("\nendstream\nendobj\n");
                    }
                    finally { Array.Clear(bytes); }
                }
            }
            finally { if (output.TryGetBuffer(out var buffer)) Array.Clear(buffer.Array!); }
        }
        finally { if (payload is not null) Array.Clear(payload); }
        static string N(long value) => value.ToString(CultureInfo.InvariantCulture);
        static byte[] Hex(ReadOnlySpan<byte> bytes) {
            const string digits = "0123456789ABCDEF"; var result = new byte[2 * bytes.Length + 1];
            for (int i = 0; i < bytes.Length; i++) { result[2 * i] = (byte)digits[bytes[i] >> 4]; result[2 * i + 1] = (byte)digits[bytes[i] & 15]; }
            result[^1] = (byte)'>'; return result;
        }
        static byte[] Flate(byte[] bytes) {
            using var output = new MemoryStream(new byte[SourceLimit], true); output.SetLength(0);
            try { using (var codec = new ZLibStream(output, CompressionLevel.Fastest, true)) codec.Write(bytes); return output.ToArray(); }
            finally { if (output.TryGetBuffer(out var buffer)) Array.Clear(buffer.Array!); }
        }
    }
    private static byte[] LiteralLzw(byte[] raw, CancellationToken token)
    {
        var result = new byte[((raw.Length * 2 + 1) * 9 + 7) / 8]; int bit = 0;
        foreach (byte value in raw) { token.ThrowIfCancellationRequested(); Code(256); Code(value); } Code(257); return result;
        void Code(int value) { for (int shift = 8; shift >= 0; shift--) {
            if ((value & (1 << shift)) != 0) result[bit >> 3] |= (byte)(1 << (7 - (bit & 7))); bit++;
        } }
    }
    private static async Task<byte[]> CopiedJpeg(bool asynchronous, CancellationToken token)
    {
        var source = typeof(LossyOptimizationSample).Assembly.GetManifestResourceStream("sample-jpeg-rgb.jpg")
            ?? throw new InvalidOperationException("The fixed licensed JPEG is missing.");
        var bytes = new byte[SourceLimit]; int length = 0; Exception? primary = null; byte[]? result = null;
        try {
            while (length < bytes.Length) {
                token.ThrowIfCancellationRequested(); int n = asynchronous
                    ? await source.ReadAsync(bytes.AsMemory(length, Math.Min(1024, bytes.Length - length)), token).ConfigureAwait(false)
                    : source.Read(bytes.AsSpan(length, Math.Min(1024, bytes.Length - length)));
                if (n == 0) { result = bytes.AsSpan(0, length).ToArray(); return result; } length += n;
            }
            throw new InvalidOperationException("Fixed JPEG exceeds64KiB.");
        }
        catch (Exception error) { primary = error; throw; }
        finally {
            Array.Clear(bytes);
            try { if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
            catch (Exception) { if (result is not null) Array.Clear(result); if (primary is null) throw;
                primary.Data["PdfLibrary.SampleCleanupFailed"] = true; }
        }
    }
}
