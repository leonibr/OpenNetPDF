using OpenNetPdf.Layout;

namespace OpenNetPdf.Samples.Web;

// Fixed illustrative strings, never an invoice calculation or an uploaded template.
internal static class InvoiceSample
{
    internal const int OutputLimit = 1_048_576;
    internal static readonly string[] Presets = ["small", "multipage", "empty", "reuse", "closing", "numbers", "oversized"];
    internal static bool IsPreset(string preset) => Array.IndexOf(Presets, preset) >= 0;

    private static PdfDocumentBuilder Builder(bool professionalInvoice) => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 32, MaxFonts = 3, MaxImages = 1, MaxIndirectObjects = 256,
        MaxContentCommandsPerPage = 4096, MaxGraphicsStateDepth = 16,
        MaxTextCodeUnitsPerRun = 4096, MaxLifetimeTextCodeUnits = 65_536,
        MaxContentBytesPerStream = 2_097_152, MaxLifetimeContentBytes = 16_777_216,
        MaxLifetimeImageDecodedBytes = 131_072, MaxAccountedStorageBytes = 33_554_432,
        MaxWorkPerOperation = professionalInvoice ? 100_000_000 : 4_000_000, MaxLifetimeWork = 200_000_000,
        Deadline = TimeSpan.FromSeconds(30)
    });

    private static async Task<(PdfFont Font, PdfFont HeadingFont, PdfFont DisplayFont, PdfImage Image)> Resources(PdfDocumentBuilder builder,
        PdfFontEmbeddingMode mode, bool professionalInvoice, CancellationToken token)
    {
        PdfFont font;
        PdfFont headingFont;
        PdfFont displayFont;
        if (professionalInvoice)
        {
            var assembly = typeof(InvoiceSample).Assembly;
            await using var regularSource = assembly.GetManifestResourceStream("sample-i27-sourcesans-regular.otf")
                ?? throw new InvalidOperationException("The fixed licensed Source Sans 3 regular font is missing.");
            var fontOptions = new PdfFontOptions
            {
                LeaveOpen = true, MaxInputBytes = 524_288, MaxTables = 32, MaxGlyphs = 4096,
                EmbeddingMode = mode, MaxSubsetBytes = 65_536, MaxSubsetDepth = 64, MaxSubsetEdges = 4096,
                MaxCffIndexEntries = 8192, MaxCffGlyphNameBytes = 127, MaxCffStepsPerGlyph = 1_000_000
            };
            font = await builder.EmbedOpenTypeFontAsync(regularSource, fontOptions, token).ConfigureAwait(false);
            await using var boldSource = assembly.GetManifestResourceStream("sample-i27-sourcesans-bold.otf")
                ?? throw new InvalidOperationException("The fixed licensed Source Sans 3 bold font is missing.");
            headingFont = await builder.EmbedOpenTypeFontAsync(boldSource, fontOptions, token).ConfigureAwait(false);
            await using var displaySource = assembly.GetManifestResourceStream("sample-i28-amserif.ttf")
                ?? throw new InvalidOperationException("The fixed licensed AMSerif display font is missing.");
            displayFont = await builder.EmbedOpenTypeFontAsync(displaySource, new PdfFontOptions
            {
                LeaveOpen = true, MaxInputBytes = 524_288, MaxTables = 32, MaxGlyphs = 2048,
                EmbeddingMode = mode, MaxSubsetBytes = 65_536, MaxSubsetDepth = 64, MaxSubsetEdges = 4096
            }, token).ConfigureAwait(false);
        }
        else
        {
            await using var fontSource = typeof(InvoiceSample).Assembly.GetManifestResourceStream("sample-abeezee.ttf")
                ?? throw new InvalidOperationException("The fixed licensed sample font is missing.");
            font = await builder.EmbedTrueTypeFontAsync(fontSource, new PdfFontOptions
            {
                LeaveOpen = true, MaxInputBytes = 65_536, MaxTables = 32, MaxGlyphs = 512,
                EmbeddingMode = mode, MaxSubsetBytes = 65_536, MaxSubsetDepth = 64, MaxSubsetEdges = 4096
            }, token).ConfigureAwait(false);
            headingFont = font;
            displayFont = font;
        }
        await using var imageSource = typeof(InvoiceSample).Assembly.GetManifestResourceStream("sample-png/rgba.png")
            ?? throw new InvalidOperationException("The fixed original PNG card is missing.");
        var image = await builder.AddPngAsync(imageSource, new PdfPngOptions
        {
            LeaveOpen = true, MaxInputBytes = 65_536, MaxDimension = 64, MaxPixels = 4096,
            MaxChunks = 64, MaxDecodedBytes = 16_384, MaxInflatedBytes = 32_768
        }, token).ConfigureAwait(false);
        return (font, headingFont, displayFont, image);
    }

    private static PdfTableReportOptions Options(string preset, bool rowQuota = false) => new()
    {
        PageSize = new(612, preset == "numbers" ? 360 : preset == "small" ? 792 : 500),
        MarginLeft = 24, MarginRight = 24, MarginTop = 24, MarginBottom = 24,
        MaxRows = rowQuota ? 1 : 200, MaxColumns = 4, MaxCells = 804,
        MaxInputCodeUnits = 32_768, MaxLines = 4096, MaxPages = 32,
        MaxLayoutAttempts = 8192, MaxWork = 4_000_000,
        MaxAccountedStorageBytes = 16_777_216, Deadline = TimeSpan.FromSeconds(30)
    };

    private static PdfTableRow TextRow(params string[] values) => new()
    {
        Cells = Array.ConvertAll(values, text => new OpenNetPdf.Layout.PdfTableCell { Text = text }), MinimumHeight = 24
    };

    private static PdfTableReport Report(string preset, PdfFont font, PdfFont headingFont,
        PdfFont displayFont, PdfImage image, CancellationToken token)
    {
        if (!IsPreset(preset)) throw new ArgumentOutOfRangeException(nameof(preset));
        var professionalInvoice = preset == "small";
        var style = new PdfParagraphStyle { Font = font, FontSize = 10, LineHeight = 14 };
        var small = new PdfParagraphStyle { Font = font, FontSize = 8, LineHeight = 12 };
        var invoiceHeading = new PdfParagraphStyle { Font = professionalInvoice ? displayFont : headingFont,
            FontSize = 13, LineHeight = 17 };
        var tableHeading = new PdfParagraphStyle { Font = headingFont, FontSize = 8, LineHeight = 12 };
        var balanceDue = new PdfParagraphStyle { Font = headingFont, FontSize = 16, LineHeight = 20 };
        var title = new PdfParagraphStyle { Font = professionalInvoice ? displayFont : headingFont,
            FontSize = professionalInvoice ? 22 : 12, LineHeight = professionalInvoice ? 28 : 18 };
        var count = preset switch { "empty" => 0, "multipage" => 48, "reuse" => 12,
            "numbers" => 100, "oversized" => 1, _ => 4 };
        var rows = new PdfTableRow[count];
        for (var i = 0; i < rows.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (professionalInvoice)
            {
                rows[i] = i switch
                {
                    0 => TextRow("Brand identity and visual direction", "1", "$1,250.00", "$1,250.00"),
                    1 => TextRow("Website design and implementation", "1", "$2,400.00", "$2,400.00"),
                    2 => TextRow("Product photography session", "1", "$540.00", "$540.00"),
                    _ => TextRow("Print-ready packaging artwork", "1", "$80.00", "$80.00")
                };
                continue;
            }
            var icon = i % 3 == 0;
            rows[i] = new PdfTableRow
            {
                MinimumHeight = preset == "oversized" ? 1000 : 24,
                Cells = [icon ? new OpenNetPdf.Layout.PdfTableCell { Image = image, ImageWidth = 24, ImageHeight = 12 }
                        : new OpenNetPdf.Layout.PdfTableCell { Text = "CARD" },
                    new OpenNetPdf.Layout.PdfTableCell { Text = preset == "numbers" ? "Original card sample"
                        : "Original card sample. Fixed illustrative item with extractable text and whole-word wrapping." },
                    new OpenNetPdf.Layout.PdfTableCell { Text = "1" }, new OpenNetPdf.Layout.PdfTableCell { Text = "$9.00" }]
            };
        }
        var total = preset switch { "empty" => "$0.00", "multipage" => "$432.00", "reuse" => "$108.00",
            "numbers" => "$900.00", "oversized" => "$9.00", _ => "$36.00" };
        return new PdfTableReport
        {
            ColumnWidths = professionalInvoice ? [286, 48, 93, 93] : [40, 300, 70, 110],
            Header = professionalInvoice ? new PdfTableRow
            {
                MinimumHeight = 24,
                Cells = [new() { Text = "Description", TextStyle = tableHeading },
                    new() { Text = "Qty", TextStyle = tableHeading },
                    new() { Text = "Unit price", TextStyle = tableHeading },
                    new() { Text = "Amount", TextStyle = tableHeading }]
            }
                : TextRow("Art", "Description", "Qty", "Amount"), Rows = rows,
            DefaultTextStyle = style, PageNumberStyle = small,
            FirstPageBlock = professionalInvoice
                ? new PdfReportBlock { Height = 124, Image = image, ImageWidth = 36, ImageHeight = 18,
                    Paragraphs = [new("NORTHSTAR STUDIO", title),
                        new("125 Market Street, Portland, OR 97205 | billing@example.test", small),
                        new("INVOICE", invoiceHeading),
                        new("Invoice no. NS-2026-1042 | Issued October 20, 2026 | Due November 19, 2026 | Net 30", small),
                        new("BILL TO: Cedar & Coast Cafe | Accounts Payable", style),
                        new("1420 Market Street, Portland, OR 97205", small)] }
                : new PdfReportBlock { Height = 68, Image = image, ImageWidth = 36, ImageHeight = 18,
                    Paragraphs = [new("Illustrative invoice AM-001", title), new("Sample data only; no business calculations.", small)] },
            RunningHeader = new PdfReportBlock { Height = 20, Paragraphs = [new(professionalInvoice
                ? "NORTHSTAR STUDIO | INVOICE NS-2026-1042 - CONTINUED"
                : "Illustrative invoice AM-001 - continued", style)] },
            Footer = new PdfReportBlock { Height = 22, Paragraphs = [new(professionalInvoice
                ? "Illustrative sample only. No payment is requested. Thank you for your business."
                : "Fixed library sample - no payment is requested.", small)] },
            ClosingBlock = new PdfReportBlock { Height = professionalInvoice ? 112 : preset == "closing" ? 340 : 56,
                Paragraphs = professionalInvoice
                    ? [new("Subtotal: $4,270.00", style), new("Sales tax (8.25%): $352.28", small),
                        new("BALANCE DUE: $4,622.28", balanceDue),
                        new("Due November 19, 2026 - Net 30.", style),
                        new("Payment: ACH or check. Reference invoice NS-2026-1042.", small),
                        new("Questions: billing@example.test", small)]
                    : [new("Supplied total: " + total, style), new("Tax supplied: $0.00. All amounts are illustrative.", small),
                        new("Thank you. End of fixed sample.", small)] }
        };
    }

    internal static async Task<byte[]> Download(string preset, PdfFontEmbeddingMode mode, CancellationToken token)
    {
        byte[] response;
        await using (var output = new MemoryStream(new byte[OutputLimit], writable: true))
        {
            output.SetLength(0);
            var professionalInvoice = preset == "small";
            await using (var builder = Builder(professionalInvoice))
            {
                var resources = await Resources(builder, mode, professionalInvoice, token).ConfigureAwait(false);
                using var plan = PdfTableReportLayout.Plan(builder, Report(preset, resources.Font,
                    resources.HeadingFont, resources.DisplayFont, resources.Image, token), Options(preset), token);
                PdfTableReportLayout.Emit(plan, token);
                await builder.SaveAsync(output, new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = OutputLimit,
                    ImageCompression = PdfContentCompression.Flate, Deadline = TimeSpan.FromSeconds(30) }, token).ConfigureAwait(false);
            }
            token.ThrowIfCancellationRequested(); response = output.ToArray();
        }
        token.ThrowIfCancellationRequested(); return response;
    }

    internal static async Task<object> Describe(string preset, PdfFontEmbeddingMode mode, CancellationToken token, bool rowQuota = false)
    {
        var professionalInvoice = preset == "small";
        await using var builder = Builder(professionalInvoice);
        var resources = await Resources(builder, mode, professionalInvoice, token).ConfigureAwait(false);
        using var plan = PdfTableReportLayout.Plan(builder, Report(preset, resources.Font,
            resources.HeadingFont, resources.DisplayFont, resources.Image, token), Options(preset, rowQuota), token);
        // Explicit copies omit owner-bound font/image handles from JSON and outlive the plan.
        var lines = new object[plan.Lines.Count];
        for (var i = 0; i < lines.Length; i++)
        {
            token.ThrowIfCancellationRequested(); var line = plan.Lines[i];
            lines[i] = new { line.PageIndex, line.RowIndex, line.CellIndex, line.BlockKind, line.ParagraphIndex,
                line.HardLineIndex, line.InputOffset, line.InputLength, line.Text, line.X, line.BaselineY,
                line.Advance, line.LineHeight, line.Style.FontSize };
        }
        var images = new object[plan.Images.Count];
        for (var i = 0; i < images.Length; i++)
        {
            token.ThrowIfCancellationRequested(); var image = plan.Images[i];
            images[i] = new { image.PageIndex, image.RowIndex, image.CellIndex, image.BlockKind,
                image.X, image.Y, image.Width, image.Height };
        }
        var numbers = new object[plan.PageNumbers.Count];
        for (var i = 0; i < numbers.Length; i++)
        {
            token.ThrowIfCancellationRequested(); var number = plan.PageNumbers[i];
            numbers[i] = new { number.PageIndex, number.Text, number.X, number.BaselineY, number.Advance };
        }
        var rows = new PdfTableRowPlacement[plan.Rows.Count];
        for (var i = 0; i < rows.Length; i++) { token.ThrowIfCancellationRequested(); rows[i] = plan.Rows[i]; }
        var bands = new PdfReportBandPlacement[plan.Bands.Count];
        for (var i = 0; i < bands.Length; i++) { token.ThrowIfCancellationRequested(); bands[i] = plan.Bands[i]; }
        token.ThrowIfCancellationRequested();
        return new { verification = "deferred", preset, embedding = mode.ToString(), plan.PageCount,
            rows, bands, lines, images, pageNumbers = numbers,
            note = "Planned placements only; no output parsing, rendering, extraction or serialized-resource count was performed." };
    }
}
