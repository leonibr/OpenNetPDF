using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class LinearizationSample
{
    private sealed record Setup(int Pages, object[] Sources, Action? Reuse);
    private static async Task<Setup> Populate(PdfDocumentBuilder builder, string recipe, bool asynchronous, CancellationToken token)
    {
        if (recipe.StartsWith("catalog-", StringComparison.Ordinal))
            return await PopulateCatalog(builder, recipe, asynchronous, token).ConfigureAwait(false);
        if (recipe is "native-content-array" or "native-shared-only" or "reordered-pages" or "repeated-pages") {
            int[] selected = recipe == "reordered-pages" ? [2, 0, 1] : recipe == "repeated-pages" ? [1, 1, 0] : [0, 1, 2];
            object source = await ImportSource(builder, NativeSource(token), selected, asynchronous, token).ConfigureAwait(false);
            return new(selected.Length, [source], null);
        }
        var first = builder.AddPage(new(320, 240));
        if (recipe == "blank") return new(1, [], null);
        bool text = recipe is "text" or "mixed-info" or "shared-resources";
        bool image = recipe is "image" or "mixed-info" or "shared-resources";
        PdfFont? font = text ? await FormAuthoringSample.Font(builder, asynchronous, token).ConfigureAwait(false) : null;
        PdfImage? picture = null; object[] sources = [];
        if (image) {
            var registered = await Image(builder, asynchronous, token).ConfigureAwait(false);
            picture = registered.Image; sources = [registered.Facts];
        }
        first.MoveTo(20, 20, token); first.LineTo(140, 70, token); first.LineTo(200, 20, token); first.Stroke(token);
        if (font is not null) first.DrawText(font, "First logical page", 20, 210, 12, token);
        if (picture is not null) first.DrawImage(picture, 20, 80, 110, 100, token);
        int pages = 1;
        if (recipe is "shared-resources" or "external-scratch" or "seekable-output") {
            var second = builder.AddPage(new(240, 320)); var third = builder.AddPage(new(280, 220)); pages = 3;
            second.MoveTo(10, 10, token); second.LineTo(150, 180, token); second.Stroke(token);
            if (font is not null) second.DrawText(font, "Shared original font", 20, 290, 12, token);
            if (picture is not null) { second.DrawImage(picture, 20, 40, 120, 100, token); third.DrawImage(picture, 100, 30, 100, 90, token); }
        }
        if (recipe == "mixed-info") builder.SetDocumentInfo(new() { Title = "Explicit linearized full rewrite",
            Author = "Ashley Marques", Subject = "Original bounded teaching content", Creator = "Shared Web sample" }, token);
        Action? reuse = font is not null ? () => first.DrawText(font, "Old handle after four saves", 20, 185, 10, token)
            : picture is not null ? () => first.DrawImage(picture, 180, 95, 50, 50, token) : null;
        return new(pages, sources, reuse);
    }
    private static async Task<(PdfImage Image, object Facts)> Image(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        var source = typeof(LinearizationSample).Assembly.GetManifestResourceStream("sample-jpeg-rgb.jpg")
            ?? throw new InvalidOperationException("The fixed licensed JPEG is missing.");
        var bytes = new byte[SourceLimit]; int length = 0; Input? input = null; Exception? primary = null;
        try {
            while (length < bytes.Length) {
                token.ThrowIfCancellationRequested(); int n = asynchronous
                    ? await source.ReadAsync(bytes.AsMemory(length, Math.Min(1024, bytes.Length - length)), token).ConfigureAwait(false)
                    : source.Read(bytes.AsSpan(length, Math.Min(1024, bytes.Length - length)));
                if (n == 0) break; length += n;
            }
            if (length == bytes.Length) throw new InvalidOperationException("Fixed JPEG exceeds64KiB.");
            input = new Input(bytes.AsMemory(0, length), asynchronous);
            var options = new PdfJpegOptions { LeaveOpen = false, MaxInputBytes = SourceLimit,
                MaxDimension = 128, MaxPixels = 16384, MaxMarkers = 1024 };
            var image = asynchronous ? await builder.AddJpegAsync(input, options, token).ConfigureAwait(false) : builder.AddJpeg(input, options, token);
            return (image, new { sourceBytes = length, input.Closed, input.AsyncReads, input.AsyncDisposed,
                resource = "sample-jpeg-rgb.jpg", licensing = "Existing embedded JPEG and its repository notice." });
        }
        catch (Exception error) { primary = error; throw; }
        finally {
            try { if (input is not null) await input.Close().ConfigureAwait(false); }
            finally {
                Array.Clear(bytes);
                try { if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
                catch (Exception) when (primary is not null) { primary.Data["PdfLibrary.SampleCleanupFailed"] = true; }
            }
        }
    }
    private static async Task<object> ImportSource(PdfDocumentBuilder builder, byte[] bytes, int[] selected,
        bool asynchronous, CancellationToken token)
    {
        if (bytes.Length > SourceLimit) { Array.Clear(bytes); throw new InvalidOperationException("Fixed native source exceeds64KiB."); }
        var input = new Input(bytes, asynchronous); PdfDocument? document = null; Exception? primary = null;
        try {
            document = asynchronous ? await PdfDocument.OpenAsync(input, OpenOptions(), token).ConfigureAwait(false) : PdfDocument.Open(input, OpenOptions(), token);
            int sourcePages = document.PageCount;
            var options = new PdfImportOptions { MaxPagesPerImport = 6, MaxClosureObjects = 4096,
                MaxCopiedBytes = SourceLimit, MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(60) };
            if (asynchronous) await builder.ImportPagesAsync(document, selected, options, token).ConfigureAwait(false);
            else builder.ImportPages(document, selected, options, token);
            await ContentInventorySample.Close(document, asynchronous).ConfigureAwait(false); document = null;
            return new { sourcePages, selectedPages = selected, input.Closed, input.AsyncReads, input.AsyncDisposed,
                provenance = "Original three-page native program with first-page Contents array, shared stream/image and page-specific path. Actual import retains admitted typed scopes." };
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
    private static byte[] NativeSource(CancellationToken token, bool optimizationWitness = false)
    {
        using var output = new MemoryStream(new byte[SourceLimit], true); output.SetLength(0);
        try {
            var offsets = new List<long>(10) { 0 }; Write("%PDF-1.7\n");
            Object("<< /Type /Catalog /Pages 2 0 R >>");
            Object("<< /Type /Pages /Count 3 /Kids [3 0 R 4 0 R 5 0 R] >>");
            string resources = " /Resources << /XObject << /Im 9 0 R" + (optimizationWitness ? " /Twin 10 0 R /Unused 11 0 R" : "") + " >> >>";
            Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 320 240]" + resources + " /Contents [6 0 R 7 0 R] >>");
            Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 320]" + resources + " /Contents 6 0 R >>");
            Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 280 220]" + resources + " /Contents 8 0 R >>");
            Stream("", Encoding.ASCII.GetBytes("q 100 0 0 80 20 40 cm /Im Do Q\n" + (optimizationWitness ? "q 60 0 0 60 150 40 cm /Twin Do Q\n" : "")));
            Stream("", Encoding.ASCII.GetBytes("10 10 m 140 100 l 200 10 l S\n"));
            Stream("", Encoding.ASCII.GetBytes(optimizationWitness ? string.Concat(Enumerable.Repeat("30 30 m 180 100 l S\n", 256)) : "30 30 m 180 100 l S\n"));
            var samples = new byte[1024];
            for (int i = 0; i < samples.Length; i++) samples[i] = (byte)(i & 255);
            Stream("/Type /XObject /Subtype /Image /Width 32 /Height 32 /BitsPerComponent 8 /ColorSpace /DeviceGray", samples);
            if (optimizationWitness) {
                var twin = new byte[1024]; for (int i = 0; i < twin.Length; i++) twin[i] = (byte)(i & 255);
                Stream("/Type /XObject /Subtype /Image /Width 32 /Height 32 /BitsPerComponent 8 /ColorSpace /DeviceGray", twin);
                Stream("/Type /XObject /Subtype /Image /Width 1 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceGray", new byte[] { 127 });
            }
            long xref = output.Position; Write("xref\n0 " + N(offsets.Count) + "\n0000000000 65535 f \n");
            for (int i = 1; i < offsets.Count; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Write("trailer\n<< /Size " + N(offsets.Count) + " /Root 1 0 R >>\nstartxref\n" + N(xref) + "\n%%EOF\n"); return output.ToArray();
            void Write(string text) { token.ThrowIfCancellationRequested(); byte[] bytes = Encoding.ASCII.GetBytes(text);
                try { output.Write(bytes); } finally { Array.Clear(bytes); } }
            void Object(string body) { offsets.Add(output.Position); Write(N(offsets.Count - 1) + " 0 obj\n" + body + "\nendobj\n"); }
            void Stream(string header, byte[] bytes) {
                try { offsets.Add(output.Position); Write(N(offsets.Count - 1) + " 0 obj\n<< " + header + " /Length " + N(bytes.Length) + " >>\nstream\n");
                    output.Write(bytes); Write("\nendstream\nendobj\n"); }
                finally { Array.Clear(bytes); }
            }
        }
        finally { if (output.TryGetBuffer(out var buffer)) Array.Clear(buffer.Array!); }
        static string N(long value) => value.ToString(CultureInfo.InvariantCulture);
    }
}
