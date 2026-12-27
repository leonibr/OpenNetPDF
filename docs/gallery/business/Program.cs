using System.Globalization;
using OpenNetPdf;
using OpenNetPdf.Layout;

// Fictional data. Group a month of deliveries by item for a short invoice,
// then use the individual deliveries to produce the matching statement.
string[] items = ["Stoneware mug", "Serving bowl", "Porcelain cup", "Dipping dish"];
decimal[] prices = [16m, 32m, 12m, 8m];
var entries = Enumerable.Range(0, 50).Select(i =>
    new Delivery(new DateOnly(2026, 6, 1).AddDays(i / 2), items[i % 4], i % 5 + 1, prices[i % 4])).ToArray();
await WriteReportAsync("invoice.pdf", true, entries, CancellationToken.None);
await WriteReportAsync("statement.pdf", false, entries, CancellationToken.None);

static async Task WriteReportAsync(string fileName, bool invoice, Delivery[] entries, CancellationToken cancellationToken)
{
    using var builder = PdfDocumentBuilder.Create();
    await using var input = File.OpenRead("ABeeZee-Regular.ttf");
    var font = await builder.EmbedTrueTypeFontAsync(input, cancellationToken: cancellationToken);
    var title = new PdfParagraphStyle { Font = font, FontSize = 30, LineHeight = 44, SpaceAfter = 10 };
    var body = new PdfParagraphStyle { Font = font, FontSize = 11, LineHeight = 17 };
    var heading = invoice ? "Invoice   /   0626-18" : "Account statement   /   June 2026";

    PdfTableRow Row(params string[] fields) => new()
    {
        Cells = fields.Select(text => new OpenNetPdf.Layout.PdfTableCell { Text = text }).ToArray()
    };
    static string Money(decimal amount) => amount.ToString("N2", CultureInfo.InvariantCulture);

    var rows = invoice
        ? entries.GroupBy(e => e.Item).Select(group => Row(
            group.Key, group.Sum(e => e.Quantity).ToString(CultureInfo.InvariantCulture),
            Money(group.First().Price), Money(group.Sum(e => e.Total))))
        : entries.Select(e => Row(e.Date.ToString("dd MMM", CultureInfo.InvariantCulture),
            e.Item, e.Quantity.ToString(CultureInfo.InvariantCulture), Money(e.Total)));

    var report = new PdfTableReport
    {
        ColumnWidths = invoice ? [240, 80, 100, 120] : [110, 230, 80, 120],
        FirstPageBlock = new()
        {
            Height = 130,
            Paragraphs = [new(heading, title), new("HARBOR CERAMICS     /     SAMPLE DOCUMENT", body),
                new("Prepared for Field House Cafe    -    30 June 2026", body)]
        },
        RunningHeader = new() { Height = 38, Paragraphs = [new(heading, body)] },
        Header = invoice ? Row("Item", "Qty", "Unit (USD)", "Amount (USD)") : Row("Date", "Item", "Qty", "Amount (USD)"),
        Rows = rows.ToArray(),
        DefaultTextStyle = body,
        PageNumberStyle = body,
        ClosingBlock = new()
        {
            Height = 88,
            Paragraphs = [new("Total due   USD " + Money(entries.Sum(e => e.Total)), title),
                new("Payment due 15 July 2026", body)]
        },
        Footer = new() { Height = 24, Paragraphs = [new("Fictional transactions for illustration only.", body)] }
    };
    using var plan = PdfTableReportLayout.Plan(builder, report, new() { MaxPages = 5, MaxRows = 50 }, cancellationToken);
    PdfTableReportLayout.Emit(plan, cancellationToken);
    using var output = new MemoryStream();
    await builder.SaveAsync(output, new() { MaxOutputBytes = 1_048_576 }, cancellationToken);
    await File.WriteAllBytesAsync(fileName, output.ToArray(), cancellationToken);
}

internal sealed record Delivery(DateOnly Date, string Item, int Quantity, decimal Price)
{
    internal decimal Total => Quantity * Price;
}
