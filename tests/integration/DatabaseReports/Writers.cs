using OpenNetPdf;
using Writer = OpenNetPdf.PdfDocumentBuilder.ForwardText;
using PdfSharp.Drawing;
using GemBox.Pdf.Content;
using UglyToad.PdfPig.Fonts.Standard14Fonts;

internal sealed class Writers(Action<string[]> add, Func<Task> finish, IDisposable? owner = null) : IDisposable
{
    private Func<string[], ValueTask>? WritePageAsync { get; init; }

    internal ValueTask AddAsync(string[] lines)
    {
        if (WritePageAsync is not null) return WritePageAsync(lines);
        add(lines);
        return ValueTask.CompletedTask;
    }

    // Use the same DOM, string layout, temporary file and HTTP copy as peers.
    // Include font preparation and string conversion in the request costs.
    internal static async ValueTask<Writers> CreateAsync(string key, Stream output, CancellationToken token)
    {
        if (key != "managed-file") return Create(key, output, token);
        await using var font = File.OpenRead(FontPath);
        var template = await Writer.Template.PrepareAsync(font, Writer.FontMode.ABeeZeeLiteral, 10, true, 10, token);
        var book = new Writer(output, new PdfBuildOptions
        {
            MaxLifetimeTextCodeUnits = 8_000_000, MaxWorkPerOperation = 500_000_000,
            MaxLifetimeWork = 1_000_000_000, MaxAccountedStorageBytes = 512L << 20
        }, new PdfSaveOptions { LeaveOpen = true }, template);
        try
        {
            await book.BeginAsync(token);
            var scratch = new byte[256];
            return new Writers(_ => throw new InvalidOperationException(), () => book.CompleteAsync(token).AsTask(), book)
            {
                WritePageAsync = lines =>
                {
                    book.BeginPage(612, 792);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        int length = System.Text.Encoding.UTF8.GetBytes(lines[i].AsSpan(), scratch);
                        book.DrawLine(scratch.AsSpan(0, length), 35, 750 - 17*i, 10);
                    }
                    return book.EndPageAsync(token);
                }
            };
        }
        catch
        {
            book.Dispose();
            throw;
        }
    }

    internal Task Finish() => finish();
    public void Dispose() => owner?.Dispose();
    private const string FontPath = "tests/fixtures/I11/ABeeZee-Regular.ttf";

    private static Writers Create(string key, Stream output, CancellationToken token)
    {
        switch (key)
        {
            case "opennetpdf":
            {
                using var input = File.OpenRead(FontPath);
                var book = PdfDocumentBuilder.Create(new PdfBuildOptions
                {
                    MaxLifetimeTextCodeUnits = 8_000_000, MaxWorkPerOperation = 500_000_000,
                    MaxLifetimeWork = 1_000_000_000, MaxAccountedStorageBytes = 512L << 20
                });
                var font = book.EmbedTrueTypeFont(input, new PdfFontOptions(), token);
                return new(lines =>
                {
                    var page = book.AddPage(new PdfPageSize(612, 792));
                    for (int i = 0; i < lines.Length; i++) page.DrawText(font, lines[i], 35, 750 - 17*i, 10, token);
                }, async () => await book.SaveAsync(output, new PdfSaveOptions { LeaveOpen = true }, token), book);
            }
            case "pdfpig":
            {
                var book = new UglyToad.PdfPig.Writer.PdfDocumentBuilder();
                var font = book.AddStandard14Font(Standard14Font.Helvetica);
                return new(lines =>
                {
                    var page = book.AddPage(612, 792);
                    for (int i = 0; i < lines.Length; i++) page.AddText(lines[i], 10, new(35, 750 - 17*i), font);
                }, async () => await output.WriteAsync(book.Build(), token));
            }
            case "pdfsharp":
            {
                PdfSharp.Fonts.GlobalFontSettings.FontResolver ??= new Resolver();
                var book = new PdfSharp.Pdf.PdfDocument();
                var font = new XFont("ABeeZee", 10);
                return new(lines =>
                {
                    var page = book.AddPage();
                    page.Width = XUnit.FromPoint(612);
                    page.Height = XUnit.FromPoint(792);
                    using var canvas = XGraphics.FromPdfPage(page);
                    for (int i = 0; i < lines.Length; i++) canvas.DrawString(lines[i], font, XBrushes.Black, 35, 42+17*i);
                }, () => { book.Save(output, false); return Task.CompletedTask; }, book);
            }
            case "itext-abeezee":
            case "itext":
            {
                var writer = new iText.Kernel.Pdf.PdfWriter(output);
                writer.SetCloseStream(false);
                var book = new iText.Kernel.Pdf.PdfDocument(writer);
                var font = key == "itext" ? iText.Kernel.Font.PdfFontFactory.CreateFont()
                    : iText.Kernel.Font.PdfFontFactory.CreateFont(FontPath, "Cp1252",
                        iText.Kernel.Font.PdfFontFactory.EmbeddingStrategy.FORCE_EMBEDDED);
                return new(lines =>
                {
                    var page = book.AddNewPage(iText.Kernel.Geom.PageSize.LETTER);
                    var canvas = new iText.Kernel.Pdf.Canvas.PdfCanvas(page);
                    for (int i = 0; i < lines.Length; i++)
                        canvas.BeginText().SetFontAndSize(font, 10).MoveText(35, 750 - 17*i).ShowText(lines[i]).EndText();
                    page.Flush();
                }, () => { book.Close(); return Task.CompletedTask; }, book);
            }
            case "spire":
            {
                var book = new Spire.Pdf.PdfDocument();
                var font = new Spire.Pdf.Graphics.PdfFont(Spire.Pdf.Graphics.PdfFontFamily.Helvetica, 10);
                return new(lines =>
                {
                    var page = book.Pages.Add(Spire.Pdf.PdfPageSize.Letter, new Spire.Pdf.Graphics.PdfMargins(0));
                    for (int i = 0; i < lines.Length; i++)
                        page.Canvas.DrawString(lines[i], font, Spire.Pdf.Graphics.PdfBrushes.Black, 35, 32+17*i);
                }, () => { book.SaveToStream(output); return Task.CompletedTask; }, book);
            }
            case "aspose":
            {
                var book = new Aspose.Pdf.Document();
                return new(lines =>
                {
                    var page = book.Pages.Add();
                    page.SetPageSize(612,792);
                    var editor = new Aspose.Pdf.Text.TextBuilder(page);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        var text = new Aspose.Pdf.Text.TextFragment(lines[i]) { Position = new(35, 750-17*i) };
                        text.TextState.FontSize = 10;
                        editor.AppendText(text);
                    }
                }, () => { book.Save(new BorrowedOutput(output)); return Task.CompletedTask; }, book);
            }
            case "gembox":
            {
                GemBox.Pdf.ComponentInfo.SetLicense("FREE-LIMITED-KEY");
                var book = new GemBox.Pdf.PdfDocument();
                var font = new GemBox.Pdf.Content.PdfFont(new PdfFontFace(Path.GetFullPath(FontPath)), 10);
                return new(lines =>
                {
                    var page = book.Pages.Add();
                    page.SetMediaBox(612,792);
                    for (int i = 0; i < lines.Length; i++)
                    {
                        using var text = new PdfFormattedText { Font = font };
                        text.Append(lines[i]);
                        page.Content.DrawText(text, new PdfPoint(35, 750-17*i));
                    }
                }, () => { book.Save(new BorrowedOutput(output), new GemBox.Pdf.PdfSaveOptions { CloseOutput = false }); return Task.CompletedTask; }, book);
            }
            default: throw new NotSupportedException(key);
        }
    }

    private sealed class Resolver : PdfSharp.Fonts.IFontResolver
    {
        public byte[] GetFont(string faceName) => File.ReadAllBytes(FontPath);
        public PdfSharp.Fonts.FontResolverInfo ResolveTypeface(string familyName, bool bold, bool italic) => new("ABeeZee");
    }
}

// Some adapters close their destination when the document is disposed.
// Leave the caller-owned temporary file available for the HTTP copy.
internal sealed class BorrowedOutput(Stream target) : Stream
{
    public override bool CanRead => target.CanRead;
    public override bool CanWrite => target.CanWrite;
    public override bool CanSeek => target.CanSeek;
    public override long Length => target.Length;
    public override long Position { get => target.Position; set => target.Position = value; }
    public override void Flush() => target.Flush();
    public override int Read(byte[] buffer, int offset, int count) => target.Read(buffer, offset, count);
    public override long Seek(long offset, SeekOrigin origin) => target.Seek(offset, origin);
    public override void SetLength(long value) => target.SetLength(value);
    public override void Write(byte[] buffer, int offset, int count) => target.Write(buffer, offset, count);
    public override void Write(ReadOnlySpan<byte> buffer) => target.Write(buffer);
}
