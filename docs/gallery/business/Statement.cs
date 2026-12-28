using System.Globalization;
using OpenNetPdf;
using OpenNetPdf.Layout;

internal static class Statement
{
    private const int Navy = 0x112C4C, Blue = 0x1756BC, Slate = 0x465F77, White = 0xFFFFFF;
    private static string Money(decimal amount) => amount.ToString("N2", CultureInfo.InvariantCulture);

    internal static async Task WriteAsync(string path, IReadOnlyList<Delivery> entries, CancellationToken token)
    {
        using var builder = PdfDocumentBuilder.Create();
        await using var normalFile = File.OpenRead("Lato-Regular.ttf");
        await using var boldFile = File.OpenRead("Lato-Bold.ttf");
        var regular = await builder.EmbedTrueTypeFontAsync(normalFile, cancellationToken: token);
        var bold = await builder.EmbedTrueTypeFontAsync(boldFile, cancellationToken: token);

        var body = new PdfParagraphStyle { Font = regular, FontSize = 9, LineHeight = 11 };
        var emphasis = new PdfParagraphStyle { Font = bold, FontSize = 9, LineHeight = 11 };
        var heading = new PdfParagraphStyle { Font = bold, FontSize = 8, LineHeight = 11 };
        PdfTableRow Row(bool header, params string[] values) => new()
        {
            MinimumHeight = header ? 22 : 14.25m,
            Cells = values.Select((value, i) => new OpenNetPdf.Layout.PdfTableCell
            {
                Text = value, TextStyle = header ? heading : i == 6 ? emphasis : body
            }).ToArray()
        };

        var balances = new decimal[entries.Count + 1];
        var rows = new PdfTableRow[entries.Count];
        for (int i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            balances[i + 1] = balances[i] + entry.Total;
            rows[i] = Row(false, entry.Date.ToString("dd MMM", CultureInfo.InvariantCulture),
                FormattableString.Invariant($"HC-{6101 + i}"), entry.Item,
                entry.Quantity.ToString(CultureInfo.InvariantCulture), Money(entry.Price),
                Money(entry.Total), Money(balances[i + 1]));
        }

        // Let Layout measure and paginate. Paint the placements with Core for
        // custom row colors and financial columns aligned on the decimal point.
        var report = new PdfTableReport
        {
            ColumnWidths = [57, 73, 122, 40, 63, 94, 91],
            Header = Row(true, "Date", "Reference", "Product", "Qty", "Unit price", "Amount (USD)", "Balance (USD)"),
            Rows = rows, DefaultTextStyle = body, PageNumberStyle = body
        };
        var options = new PdfTableReportOptions
        {
            MarginTop = 136, MarginBottom = 99, PageNumberBandHeight = 20,
            PaddingTop = 1.5m, PaddingBottom = 1.5m, PaddingLeft = 8, PaddingRight = 8,
            MaxRows = 500, MaxPages = 16, DrawBorders = false
        };
        using var plan = PdfTableReportLayout.Plan(builder, report, options, token);
        var cells = plan.Cells.ToDictionary(c => (c.PageIndex, c.RowIndex, c.CellIndex));
        foreach (var number in plan.PageNumbers)
        {
            token.ThrowIfCancellationRequested();
            var page = builder.AddPage(options.PageSize);
            static decimal Channel(int value) => decimal.Round((value & 255) / 255m, 6);
            void Color(int rgb) => page.SetFillRgb(Channel(rgb >> 16), Channel(rgb >> 8), Channel(rgb));
            void Box(decimal x, decimal top, decimal width, decimal height, int rgb)
            {
                Color(rgb);
                page.MoveTo(x, 792 - top);
                page.LineTo(x + width, 792 - top);
                page.LineTo(x + width, 792 - top - height);
                page.LineTo(x, 792 - top - height);
                page.ClosePath();
                page.Fill(PdfFillRule.Nonzero);
            }
            void Label(string text, decimal x, decimal y, decimal size, int rgb = Navy, bool right = false)
            {
                if (right)
                    x -= builder.MeasureText(bold, text, size, token).Advance;
                Color(rgb);
                page.DrawText(bold, text, decimal.Round(x, 6), 792 - y, size, token);
            }

            var pageRows = plan.Rows.Where(r => r.PageIndex == number.PageIndex && !r.IsHeader).ToArray();
            int first = pageRows[0].RowIndex, end = pageRows[^1].RowIndex + 1;
            bool final = end == entries.Count;

            Box(36, 30, 38, 38, Blue);
            for (int i = 0; i < 4; i++)
                Box(43 + 2.5m * i, 40 + 5 * i, 24 - 5 * i, 3.5m, i == 3 ? 0x73EDD4 : White);
            Label("Harbor Ceramics", 85, 47, 17);
            Label("WHOLESALE   /   ACCOUNT  0418", 86, 62, 8, Slate);
            Label("Account statement", 576, 48, 21, Navy, true);
            Label("JUNE 2026     /     INVOICE  0626-18", 576, 63, 8.5m, Blue, true);

            Box(36, 82, 540, 0.7m, 0xC9D6E4);
            Label("CUSTOMER", 36, 100, 8, Slate);
            Label("Field House Cafe", 36, 118, 12);
            Label("STATEMENT PERIOD", 222, 100, 8, Slate);
            Label("01 - 30 June 2026", 222, 118, 12);
            Label(first == 0 ? "OPENING BALANCE" : "BROUGHT FORWARD", 576, 100, 8, Slate, true);
            Label("USD  " + Money(balances[first]), 576, 118, 12, Blue, true);

            Box(36, 136, 540, 22, Navy);
            foreach (var row in pageRows)
            {
                if ((row.RowIndex - first) % 2 == 1)
                    Box(row.X, 792 - row.TopY, row.Width, row.Height, 0xF1F6FC);
            }
            foreach (var line in plan.Lines.Where(l => l.PageIndex == number.PageIndex))
            {
                int column = line.CellIndex!.Value;
                bool header = line.RowIndex == -1;
                decimal x = line.X;
                if (column >= 3)
                {
                    var cell = cells[(number.PageIndex, line.RowIndex!.Value, column)];
                    x = cell.X + cell.Width - options.PaddingRight - line.Advance;
                }
                Color(header ? White : column == 6 ? Blue : column == 1 ? Slate : Navy);
                page.DrawText(line.Style.Font, line.Text, decimal.Round(x, 6),
                    line.BaselineY - (header ? 4 : 0), line.Style.FontSize, token);
            }

            Box(36, 680, 540, 42, final ? Navy : 0xE3EEFF);
            int foreground = final ? White : Navy;
            Label(FormattableString.Invariant($"Lines {first + 1} - {end}   /   Page subtotal"), 44, 697, 8.5m, foreground);
            Label("USD  " + Money(balances[end] - balances[first]), 44, 713, 11, foreground);
            Label(final ? "Total due" : "Carry forward", 568, 697, 8.5m, foreground, true);
            Label("USD  " + Money(balances[end]), 568, 714, 14, final ? 0x80EBD6 : Blue, true);
            Label("Payment due 15 July 2026    /    Sample statement    /    Fictional transactions", 36, 751, 8.5m, Slate);
            Label(number.Text, 576, 751, 9, Navy, true);
        }

        await using var output = File.Create(path);
        await builder.SaveAsync(output, new() { MaxOutputBytes = 4_194_304 }, token);
    }
}
