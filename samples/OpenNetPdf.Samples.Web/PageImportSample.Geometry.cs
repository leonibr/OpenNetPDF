namespace OpenNetPdf.Samples.Web;

// Fixed literal source authored offline; no product execution or output validation.
internal static partial class PageImportSample
{
    internal static Stream OpenGeometrySource() => new MemoryStream(GeometrySource, writable: false);
    private static readonly byte[] GeometrySource = "%PDF-1.7\n1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n2 0 obj\n<< /Type /Pages /Count 3 /Kids [3 0 R 4 0 R 5 0 R] /MediaBox [-10.5 -20.25 500.75 700.125] /CropBox [-5.25 -10.5 480.5 680.75] /Rotate 450 /Resources << >> >>\nendobj\n3 0 obj\n<< /Type /Page /Parent 2 0 R >>\nendobj\n4 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [12.125 -3.5 612.625 400.75] /CropBox [20 -2 600 390] /Rotate -90 /BleedBox [15 -3 610 398] /TrimBox [22 0 590 380] /ArtBox [25.5 5.25 580.75 370.875] >>\nendobj\n5 0 obj\n<< /Type /Pages /Parent 2 0 R /Count 1 /Kids [6 0 R] /MediaBox [0.125 0.25 300.625 300.875] /CropBox [1 2 290 295] /Rotate -450 >>\nendobj\n6 0 obj\n<< /Type /Page /Parent 5 0 R /Rotate 720 >>\nendobj\nxref\n0 7\n0000000000 65535 f \n0000000009 00000 n \n0000000058 00000 n \n0000000232 00000 n \n0000000279 00000 n \n0000000487 00000 n \n0000000633 00000 n \ntrailer\n<< /Size 7 /Root 1 0 R >>\nstartxref\n692\n%%EOF\n"u8.ToArray();

    private static void ImportGeometry(PdfDocumentBuilder destination, int[] selection, CancellationToken token)
    {
        using var stream = new MemoryStream(GeometrySource, writable: false);
        using var source = PdfDocument.Open(stream, OpenOptions(), token);
        destination.ImportPages(source, selection, ImportOptions(), token);
    }

    internal static byte[] GeometryDownload(bool duplicate, bool split, CancellationToken token)
    {
        using var destination = PdfDocumentBuilder.Create(BuildOptions());
        ImportGeometry(destination, split ? [0] : duplicate ? [1, 1, 0] : [2, 0, 1], token);
        using var output = new MemoryStream(new byte[OutputLimit], writable: true);
        output.SetLength(0);
        destination.Save(output, SaveOptions(OutputLimit), token);
        token.ThrowIfCancellationRequested();
        return output.ToArray();
    }

    internal static async Task<byte[]> GeometrySaveAsync(CancellationToken token)
    {
        using var destination = PdfDocumentBuilder.Create(BuildOptions());
        // Import is synchronous in this ticket; only destination Save is awaited.
        ImportGeometry(destination, [2, 0, 1], token);
        using var output = new MemoryStream(new byte[OutputLimit], writable: true);
        output.SetLength(0);
        await destination.SaveAsync(output, SaveOptions(OutputLimit), token);
        token.ThrowIfCancellationRequested();
        return output.ToArray();
    }

    internal static PdfPageInfo[] GeometryDescribe(CancellationToken token)
    {
        using var stream = new MemoryStream(GeometrySource, writable: false);
        using var source = PdfDocument.Open(stream, OpenOptions(), token);
        token.ThrowIfCancellationRequested();
        return [source.GetPageInfo(0, token), source.GetPageInfo(1, token), source.GetPageInfo(2, token)];
    }

    internal static async Task<PdfPageInfo[]> GeometryInspectAsync(CancellationToken token)
    {
        using var stream = new MemoryStream(GeometrySource, writable: false);
        await using var source = await PdfDocument.OpenAsync(stream, OpenOptions(), token);
        token.ThrowIfCancellationRequested();
        // Metadata access is detached and performs no caller-stream reads.
        return [source.GetPageInfo(0, token), source.GetPageInfo(1, token), source.GetPageInfo(2, token)];
    }
}
