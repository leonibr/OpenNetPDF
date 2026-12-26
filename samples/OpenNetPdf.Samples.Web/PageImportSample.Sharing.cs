using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class PageImportSample
{
    internal static async Task<byte[]> ReimportCombinedImages(CancellationToken token)
    {
        var combined = await ImageDownload("mixed", PdfFontEmbeddingMode.Subset,
            split: false, duplicate: false, combine: true, asyncSave: false, compressed: false, token).ConfigureAwait(false);
        using var target = ImageBuilder();
        using (var source = new MemoryStream(combined, writable: false))
        using (var document = PdfDocument.Open(source, ImageOpenOptions(ImageOutputLimit), token))
            target.ImportPages(document, new[] { 2, 0, 1 }, ImageImportOptions(), token);
        combined = [];
        using var output = new MemoryStream(new byte[ImageOutputLimit], 0, ImageOutputLimit, writable: true, publiclyVisible: false);
        output.SetLength(0);
        await target.SaveAsync(output, ImageSaveOptions(false, ImageOutputLimit), token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return output.ToArray();
    }

    internal static async Task<object> LatePayloadRefusal(CancellationToken token)
    {
        using var target = ImageBuilder();
        target.AddPage(new PdfPageSize(400, 500));
        PdfException? refusal = null;
        using (var source = new MemoryStream(new byte[ImageSourceLimit], 0, ImageSourceLimit, writable: true, publiclyVisible: false))
        {
            source.SetLength(0);
            using (var builder = ImageBuilder())
            {
                await using var asset = ImageAsset("sample-jpeg-rgb.jpg");
                var image = await builder.AddJpegAsync(asset, ImportJpegOptions(), token).ConfigureAwait(false);
                builder.AddPage(new PdfPageSize(612, 792));
                builder.AddPage(new PdfPageSize(420, 595)).DrawImage(image, 10, 10, 64, 32, token);
                builder.Save(source, ImageSaveOptions(false, ImageSourceLimit), token);
            }
            source.Position = 0;
            using var document = PdfDocument.Open(source, ImageOpenOptions(), token);
            try
            {
                target.ImportPages(document, new[] { 0, 1 }, new PdfImportOptions
                {
                    MaxPagesPerImport = 2, MaxCopiedBytes = 1, MaxClosureObjects = 128,
                    MaxReferenceDepth = 32, Deadline = TimeSpan.FromSeconds(30)
                }, token);
            }
            catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080"
                && error.Operation == "ImportPages" && error.LimitName == "MaxCopiedBytes")
            { refusal = error; }
        }
        if (refusal is null) throw new InvalidOperationException("The fixed payload quota recipe unexpectedly succeeded.");
        using var output = new MemoryStream(new byte[ImageOutputLimit], 0, ImageOutputLimit, writable: true, publiclyVisible: false);
        output.SetLength(0);
        await target.SaveAsync(output, ImageSaveOptions(false, ImageOutputLimit), token).ConfigureAwait(false);
        output.Position = 0;
        using var saved = PdfDocument.Open(output, ImageOpenOptions(ImageOutputLimit), token);
        var pageCount = saved.PageCount;
        var pages = new PdfPageInfo[pageCount];
        for (var i = 0; i < pages.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            pages[i] = saved.GetPageInfo(i, token);
        }
        token.ThrowIfCancellationRequested();
        return new { refusal.Code, refusal.FeatureId, refusal.Operation, refusal.LimitName,
            expectedRetainedPages = 1, observedRetainedPages = pages.Length,
            expectedMediaBox = new PdfPageBox(0, 0, 400, 500),
            observedMediaBox = pages.Length == 0 ? null : pages[0].MediaBox,
            verification = "deferred", message = "Blank page precedes image payload in the fixed selection; metadata reports the destination after refusal." };
    }

    internal static object UnsupportedRelationship(string preset, CancellationToken token)
    {
        var catalogExtra = preset switch
        {
            "signature" => " /Perms << /DocMDP 4 0 R >>",
            "form" => " /AcroForm << /Fields [] >>",
            "annotation" => "",
            _ => throw new ArgumentOutOfRangeException(nameof(preset))
        };
        var pageExtra = preset == "annotation" ? " /Annots []" : "";
        string[] objects = ["<< /Type /Catalog /Pages 2 0 R" + catalogExtra + " >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >>" + pageExtra + " >>",
            "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 0 0 0] /Contents <> >>"];
        using var source = new MemoryStream(new byte[SourceLimit], 0, SourceLimit, writable: true, publiclyVisible: false);
        source.SetLength(0);
        var offsets = new long[5];
        Write("%PDF-1.7\n");
        for (var i = 0; i < objects.Length; i++)
        {
            token.ThrowIfCancellationRequested(); offsets[i + 1] = source.Position;
            Write((i + 1).ToString(CultureInfo.InvariantCulture) + " 0 obj\n" + objects[i] + "\nendobj\n");
        }
        var xref = source.Position;
        Write("xref\n0 5\n0000000000 65535 f \n");
        for (var i = 1; i < offsets.Length; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write("trailer\n<< /Size 5 /Root 1 0 R >>\nstartxref\n" + xref.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n");
        source.Position = 0;
        try { using var document = PdfDocument.Open(source, OpenOptions(), token); }
        catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.Operation == "Open")
        {
            token.ThrowIfCancellationRequested();
            return new { preset, error.Code, error.FeatureId, error.Operation, verification = "deferred",
                message = "The fixed unsupported relationship was refused at Open, before import. No signature authentication is performed." };
        }
        throw new InvalidOperationException("The fixed unsupported-relationship recipe unexpectedly opened.");

        void Write(string text)
        {
            token.ThrowIfCancellationRequested();
            var bytes = Encoding.ASCII.GetBytes(text); source.Write(bytes);
        }
    }
}
