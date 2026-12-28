using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class LosslessOptimizationSample
{
    private sealed record Setup(int Pages, object[] Sources, Action? Reuse);
    private static async Task<PdfImage> Image(PdfDocumentBuilder builder, bool png, bool asynchronous, CancellationToken token)
    {
        if (!png && asynchronous) return await JpegAsyncSample.RegisterAsync(builder, "sample-jpeg-rgb.jpg", token).ConfigureAwait(false);
        await using var stream = typeof(LosslessOptimizationSample).Assembly.GetManifestResourceStream(png ? "sample-png/rgba.png" : "sample-jpeg-rgb.jpg")
            ?? throw new InvalidOperationException("The fixed licensed image is missing.");
        if (png) {
            var options = new PdfPngOptions { LeaveOpen = true, MaxInputBytes = 65536, MaxDimension = 64, MaxPixels = 4096,
                MaxChunks = 64, MaxDecodedBytes = 16384, MaxInflatedBytes = 32768 };
            return asynchronous ? await builder.AddPngAsync(stream, options, token).ConfigureAwait(false) : builder.AddPng(stream, options, token);
        }
        return builder.AddJpeg(stream, new() { LeaveOpen = true, MaxInputBytes = 4096, MaxDimension = 64, MaxPixels = 4096, MaxMarkers = 1024 }, token);
    }
    private static async Task<object> Import(PdfDocumentBuilder builder, byte[] bytes, bool asynchronous, CancellationToken token, bool encrypted = false)
    {
        if (bytes.Length > SourceLimit) { Array.Clear(bytes); throw new InvalidOperationException("Fixed source exceeds the sample ceiling."); }
        var input = new Input(bytes, asynchronous); PdfDocument? document = null; Exception? primary = null;
        try {
            document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(encrypted), token).ConfigureAwait(false) : PdfDocument.Open(input, OpenOptions(encrypted), token);
            int sourcePages = document.PageCount;
            var options = new PdfImportOptions { MaxPagesPerImport = 1, MaxClosureObjects = 512, MaxCopiedBytes = SourceLimit,
                MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(60) };
            if (asynchronous) await builder.ImportPagesAsync(document, [0], options, token).ConfigureAwait(false);
            else builder.ImportPages(document, [0], options, token);
            await Close(document, asynchronous, null).ConfigureAwait(false); document = null;
            return new { sourcePages, selectedPages = new[] { 0 }, sourceClosed = input.Closed, input.AsyncReads, input.AsyncDisposed, encryptedOrigin = encrypted };
        }
        catch (Exception error) { primary = error; throw; }
        finally { try { if (document is not null) await Close(document, asynchronous, primary).ConfigureAwait(false); }
            finally { await input.Close(asynchronous).ConfigureAwait(false); Array.Clear(bytes); } }
    }
    private static async Task<Setup> Populate(PdfDocumentBuilder builder, string recipe, bool asynchronous, CancellationToken token)
    {
        if(recipe.StartsWith("recompress-",StringComparison.Ordinal))return await PopulateRecompression(builder,recipe,asynchronous,token).ConfigureAwait(false);
        if(recipe.StartsWith("unused-",StringComparison.Ordinal))return await PopulateUnused(builder,recipe,asynchronous,token).ConfigureAwait(false);
        if (recipe == "encrypted-consent" || recipe == "restricted-output") {
            var source = SecurityReadSample.ImportSource("user", recipe == "restricted-output" ? -12 : -4, token);
            return new(1, [await Import(builder, source, asynchronous, token, true).ConfigureAwait(false)], null);
        }
        if (recipe is "jpeg-equal" or "png-alpha-equal" or "tagged-image" or "optional-image") {
            var a = await Image(builder, recipe == "png-alpha-equal", asynchronous, token).ConfigureAwait(false);
            var b = await Image(builder, recipe == "png-alpha-equal", asynchronous, token).ConfigureAwait(false);
            if (recipe == "optional-image") {
                builder.SetOptionalContent(new([new("a", "First image membership", ["View"]), new("b", "Second image membership", ["View"])], [], new("default"), []), token);
                a = builder.WithImageOptionalContent(a, "a", token); b = builder.WithImageOptionalContent(b, "b", token);
            }
            var page = builder.AddPage(new(300, 240)); page.DrawImage(a, 20, 100, 80, 80, token); page.DrawImage(b, 150, 100, 80, 80, token);
            if (recipe == "tagged-image") {
                var document = builder.AddStructureElement(new("Document"), null, token);
                var first = builder.AddStructureElement(new("Figure") { AlternateDescription = "First original image identity" }, document, token);
                var second = builder.AddStructureElement(new("Figure") { AlternateDescription = "Second original image identity" }, document, token);
                builder.AssociateStructureImage(first, a, [0], token); builder.AssociateStructureImage(second, b, [0], token);
            }
            // The tagged collector forbids adding an unassociated rendering occurrence after association.
            return new(1, [], recipe == "tagged-image" ? null : () => page.DrawImage(a, 20, 10, 40, 40, token));
        }
        if (recipe is "font-full-equal" or "font-subset-equal") {
            var mode = recipe == "font-full-equal" ? PdfFontEmbeddingMode.Full : PdfFontEmbeddingMode.Subset;
            var a = await FormAuthoringSample.Font(builder, asynchronous, token, mode).ConfigureAwait(false);
            var b = await FormAuthoringSample.Font(builder, asynchronous, token, mode).ConfigureAwait(false);
            var page = builder.AddPage(new(300, 240)); page.DrawText(a, "Equal complete plans", 20, 180, 12, token); page.DrawText(b, "Equal complete plans", 20, 140, 12, token);
            return new(1, [], () => page.DrawText(a, "Old handle after save", 20, 90, 12, token));
        }
        if (recipe == "annotation-artwork") {
            builder.AddPage(new(300, 240));
            for (int i = 0; i < 2; i++) builder.AddAnnotation(0, new PdfTextAnnotationDefinition(new(20 + i * 100, 170, 44 + i * 100, 194)) {
                Name = "distinct-note-" + i, Contents = "Independent annotation identity", Icon = PdfNoteIcon.Note,
                Popup = new(new(40 + i * 100, 30, 130 + i * 100, 150))
            }, token);
            return new(1, [], null);
        }
        var observations = new object[2];
        for (int i = 0; i < 2; i++) {
            byte[] source = recipe switch {
                "copied-rgb-equal" => await RasterImagesSample.Source("raw-rgb", asynchronous, token).ConfigureAwait(false),
                "decode-unequal" => await RasterImagesSample.Source(i == 0 ? "raw-gray" : "decode-invert", asynchronous, token).ConfigureAwait(false),
                "mask-decode-unequal" => await RasterImagesSample.Source(i == 0 ? "soft-mask" : "soft-mask-invert", asynchronous, token).ConfigureAwait(false),
                "palette-equal" => RasterColorSample.Source("indexed-image", token),
                "icc-equal" => RasterIccSample.Source("v4-rgb", token),
                "copied-font-equal" => await RasterTextSample.Source("fill", asynchronous, token).ConfigureAwait(false),
                "encoding-unequal" => await EncodingSource(i != 0, asynchronous, token).ConfigureAwait(false),
                "pattern-artwork" => TilingRenderSample.Source("constant-spacing", token),
                _ => throw new ArgumentOutOfRangeException(nameof(recipe))
            };
            observations[i] = await Import(builder, source, asynchronous, token).ConfigureAwait(false);
        }
        return new(2, observations, null);
    }
    // Equal font programs and widths, distinct native encodings. Program leaves may share;
    // the encoding-bearing parent dictionaries must retain their own meaning.
    private static async Task<byte[]> EncodingSource(bool macRoman, bool asynchronous, CancellationToken token)
    {
        byte[] program = await RasterTextSample.FontProgram(asynchronous, token).ConfigureAwait(false);
        using var stream = new MemoryStream(new byte[SourceLimit], true); stream.SetLength(0);
        try {
            void Write(string text) { token.ThrowIfCancellationRequested(); var bytes = Encoding.ASCII.GetBytes(text); stream.Write(bytes); }
            var offsets = new long[8]; Write("%PDF-1.7\n");
            void Object(int id, string body) { offsets[id] = stream.Position; Write(id.ToString(CultureInfo.InvariantCulture) + " 0 obj\n" + body + "\nendobj\n"); }
            Object(1, "<< /Type /Catalog /Pages 2 0 R >>"); Object(2, "<< /Type /Pages /Count 1 /Kids [3 0 R] >>");
            Object(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 240] /Resources << /Font << /F 5 0 R >> >> /Contents 4 0 R >>");
            const string content = "BT /F 16 Tf 1 0 0 1 25 150 Tm (PDF) Tj ET\n";
            Object(4, "<< /Length " + content.Length + " >>\nstream\n" + content + "endstream");
            Object(5, "<< /Type /Font /Subtype /TrueType /BaseFont /ABeeZee-Regular /Encoding /" + (macRoman ? "MacRomanEncoding" : "WinAnsiEncoding") +
                " /FirstChar 32 /LastChar 126 /Widths [" + string.Join(' ', Enumerable.Repeat("600", 95)) + "] /FontDescriptor 6 0 R >>");
            Object(6, "<< /Type /FontDescriptor /FontName /ABeeZee-Regular /Flags 32 /FontBBox [-300 -400 1400 1200] /ItalicAngle 0 /Ascent 1000 /Descent -300 /CapHeight 700 /StemV 80 /FontFile2 7 0 R >>");
            offsets[7] = stream.Position; Write("7 0 obj\n<< /Length " + program.Length.ToString(CultureInfo.InvariantCulture) + " /Length1 " + program.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n");
            stream.Write(program); Write("\nendstream\nendobj\n"); long xref = stream.Position;
            Write("xref\n0 8\n0000000000 65535 f \n");
            for (int i = 1; i < offsets.Length; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Write("trailer\n<< /Size 8 /Root 1 0 R >>\nstartxref\n" + xref.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
            return stream.ToArray();
        }
        finally { Array.Clear(program); if (stream.TryGetBuffer(out var buffer)) Array.Clear(buffer.Array!); }
    }
}
