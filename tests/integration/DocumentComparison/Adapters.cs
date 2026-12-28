using OpenNetPdf;
using PdfSharp.Drawing;
using PdfSharp.Pdf.IO;
using iText.Kernel.Geom;
using iText.Kernel.Pdf.Canvas;

internal sealed record Adapter(string Name, string Version, string License, Func<string, int> Open, Action<Stream>? Create);

internal static class Adapters
{
    internal const int Width = 612, Height = 792, Pages = 2;

    private static readonly (int X, int Y)[] Positions =
        (from row in Enumerable.Range(0, 10)
         from column in Enumerable.Range(0, 10)
         select (40 + column * 45, 80 + row * 54)).ToArray();

    internal static Adapter Select(string key) => key switch
    {
        "npdf" => new("OpenNetPDF", typeof(PdfDocument).Assembly.GetName().Version!.ToString(), "MIT", path => OpenNpdf(path, Mode.Strict), CreateNpdf),
        "preview" => new("OpenNetPDF preview", typeof(PdfDocument).Assembly.GetName().Version!.ToString(), "MIT", path => OpenNpdf(path, Mode.Preview), null),
        "promote" => new("OpenNetPDF preview + validate", typeof(PdfDocument).Assembly.GetName().Version!.ToString(), "MIT", path => OpenNpdf(path, Mode.Promote), null),
        "pdfpig" => new("PdfPig", "0.1.16", "Apache-2.0", OpenPig, CreatePig),
        "pdfsharp" => new("PDFsharp", "6.2.4", "MIT", OpenSharp, CreateSharp),
        "itext" => new("iText", "9.8.2", "AGPL / commercial", OpenIText, CreateIText),
        "pdfium" => new("Docnet / PDFium", "2.6.0", "MIT wrapper / BSD PDFium", OpenDocnet, null),
        "aspose" => new("Aspose.PDF.Drawing", "26.12.0", "Evaluation", OpenAspose, CreateAspose),
        "gembox" => new("GemBox.Pdf", "2026.12.103", "Free mode, 2-page cap", OpenGemBox, CreateGemBox),
        "spire" => new("Spire.PDF", "12.12.17", "Freemium .NET Standard", OpenSpire, CreateSpire),
        _ => throw new ArgumentException("Unknown adapter.", nameof(key))
    };

    private enum Mode { Strict, Preview, Promote }

    private static int OpenNpdf(string path, Mode mode)
    {
        using var source = File.OpenRead(path);
        const long limit = 512L * 1024 * 1024;
        var options = source.Length > 256L * 1024 * 1024
            ? new PdfOpenOptions { MaxInputBytes = limit, MaxAttachmentEncodedBytes = limit,
                MaxAttachmentAggregateEncodedBytes = limit, MaxAttachmentDecodedBytes = limit, MaxAttachmentAggregateBytes = limit,
                MaxWorkPerOperation = 100_000_000 }
            : new PdfOpenOptions { MaxWorkPerOperation = 100_000_000 };
        if (mode != Mode.Strict)
        {
            var preview = PdfDocument.OpenPreview(source, options);
            if (mode == Mode.Preview) return preview.PageCount;
            using var validated = preview.Validate();
            if (validated.PageCount != preview.PageCount) throw new InvalidDataException("Page count changed.");
            return validated.PageCount;
        }
        using var full = PdfDocument.Open(source, options);
        return full.PageCount;
    }

    private static int OpenPig(string path)
    {
        using var document = UglyToad.PdfPig.PdfDocument.Open(path);
        return document.NumberOfPages;
    }

    private static int OpenSharp(string path)
    {
        using var document = PdfReader.Open(path, PdfDocumentOpenMode.Import);
        return document.PageCount;
    }

    private static int OpenIText(string path)
    {
        using var document = new iText.Kernel.Pdf.PdfDocument(new iText.Kernel.Pdf.PdfReader(path));
        return document.GetNumberOfPages();
    }

    private static int OpenDocnet(string path)
    {
        using var document = Docnet.Core.DocLib.Instance.GetDocReader(path, new Docnet.Core.Models.PageDimensions(612, 792));
        return document.GetPageCount();
    }

    private static int OpenAspose(string path)
    {
        using var document = new Aspose.Pdf.Document(path);
        return document.Pages.Count;
    }

    private static int OpenGemBox(string path)
    {
        using var document = GemBox.Pdf.PdfDocument.Load(path);
        return document.Pages.Count;
    }

    private static int OpenSpire(string path)
    {
        using var document = new Spire.Pdf.PdfDocument();
        document.LoadFromFile(path);
        return document.Pages.Count;
    }

    private static void CreateNpdf(Stream destination)
    {
        using var builder = PdfDocumentBuilder.Create();
        for (var index = 0; index < Pages; index++)
        {
            var page = builder.AddPage(new(Width, Height));
            foreach (var (x, y) in Positions)
            {
                page.MoveTo(x, y);
                page.LineTo(x + 27, y);
                page.LineTo(x + 27, y + 25);
                page.LineTo(x, y + 25);
                page.ClosePath();
                page.Stroke();
            }
        }
        builder.Save(destination);
    }

    private static void CreatePig(Stream destination)
    {
        var builder = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
        for (var index = 0; index < Pages; index++)
        {
            var page = builder.AddPage(Width, Height);
            foreach (var (x, y) in Positions)
                page.DrawRectangle(new(x, y), 27, 25, 1);
        }
        destination.Write(builder.Build());
    }

    private static void CreateSharp(Stream destination)
    {
        using var document = new PdfSharp.Pdf.PdfDocument();
        for (var index = 0; index < Pages; index++)
        {
            var page = document.AddPage();
            page.Width = XUnit.FromPoint(Width);
            page.Height = XUnit.FromPoint(Height);
            using var canvas = XGraphics.FromPdfPage(page);
            foreach (var (x, y) in Positions)
                canvas.DrawRectangle(XPens.Black, x, Height - y - 25, 27, 25);
        }
        document.Save(destination, false);
    }

    private static void CreateIText(Stream destination)
    {
        using var writer = new iText.Kernel.Pdf.PdfWriter(destination);
        writer.SetCloseStream(false);
        using var document = new iText.Kernel.Pdf.PdfDocument(writer);
        for (var index = 0; index < Pages; index++)
        {
            var canvas = new PdfCanvas(document.AddNewPage(new PageSize(Width, Height)));
            foreach (var (x, y) in Positions)
                canvas.Rectangle(x, y, 27, 25).Stroke();
        }
    }

    private static void CreateAspose(Stream destination)
    {
        using var document = new Aspose.Pdf.Document();
        for (var index = 0; index < Pages; index++)
        {
            var page = document.Pages.Add();
            page.PageInfo.Width = Width;
            page.PageInfo.Height = Height;
            page.PageInfo.Margin = new Aspose.Pdf.MarginInfo(0, 0, 0, 0);
            var graph = new Aspose.Pdf.Drawing.Graph((double)Width, Height) { IsChangePosition = false };
            foreach (var (x, y) in Positions)
                graph.Shapes.Add(new Aspose.Pdf.Drawing.Rectangle(x, y, 27, 25));
            page.Paragraphs.Add(graph);
        }
        document.Save(destination);
    }

    private static void CreateGemBox(Stream destination)
    {
        using var document = new GemBox.Pdf.PdfDocument();
        for (var index = 0; index < Pages; index++)
        {
            var page = document.Pages.Add();
            page.SetMediaBox(Width, Height);
            foreach (var (x, y) in Positions)
            {
                var path = page.Content.Elements.AddPath();
                path.AddRectangle(x, y, 27, 25);
                path.Format.Stroke.IsApplied = true;
                path.Format.Stroke.Width = 1;
            }
        }
        document.Save(destination, new GemBox.Pdf.PdfSaveOptions { CloseOutput = false });
    }

    private static void CreateSpire(Stream destination)
    {
        using var document = new Spire.Pdf.PdfDocument();
        for (var index = 0; index < Pages; index++)
        {
            var page = document.Pages.Add(Spire.Pdf.PdfPageSize.Letter, new Spire.Pdf.Graphics.PdfMargins(0));
            foreach (var (x, y) in Positions)
                page.Canvas.DrawRectangle(Spire.Pdf.Graphics.PdfPens.Black, x, Height - y - 25, 27, 25);
        }
        document.SaveToStream(destination);
    }
}
