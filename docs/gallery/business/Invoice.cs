using System.Globalization;
using OpenNetPdf;

// Fixed Letter design for this four-product catalog. The statement uses
// Layout for the variable-length list of individual deliveries.
internal static class Invoice
{
    internal static async Task WriteAsync(string path, Delivery[] entries, CancellationToken token)
    {
        using var builder = PdfDocumentBuilder.Create();
        async Task<PdfFont> FontAsync(string file)
        {
            await using var stream = File.OpenRead(file);
            return await builder.EmbedTrueTypeFontAsync(stream, cancellationToken: token);
        }

        var serif = await FontAsync("Spectral-Regular.ttf");
        var sans = await FontAsync("Lato-Regular.ttf");
        var bold = await FontAsync("Lato-Bold.ttf");
        await using var photo = File.OpenRead("stoneware.jpg");
        var image = await builder.AddJpegAsync(photo, cancellationToken: token);
        var page = builder.AddPage(PdfPageSize.Letter);
        const int ink = 0x302621, clay = 0x9B4126, muted = 0x665B54, rule = 0xDBD0C6;

        // Coordinates in points from the top edge. Align amounts by measured advance.
        static decimal Channel(int value) => decimal.Round((value & 255) / 255m, 6);
        void Color(int rgb) => page.SetFillRgb(Channel(rgb >> 16), Channel(rgb >> 8), Channel(rgb));
        void Text(string value, decimal x, decimal y, PdfFont font, decimal size, int color = ink, bool right = false)
        {
            if (right)
                x -= builder.MeasureText(font, value, size, token).Advance;
            Color(color);
            page.DrawText(font, value, decimal.Round(x, 6), 792 - y, size, token);
        }
        void Rectangle(decimal x, decimal y, decimal width, decimal height, int color)
        {
            Color(color);
            page.MoveTo(x, 792 - y);
            page.LineTo(x + width, 792 - y);
            page.LineTo(x + width, 792 - y - height);
            page.LineTo(x, 792 - y - height);
            page.ClosePath();
            page.Fill(PdfFillRule.Nonzero);
        }
        static string Money(decimal amount) => amount.ToString("N2", CultureInfo.InvariantCulture);

        // Stepped terracotta maker's mark.
        for (int i = 0; i < 4; i++)
            Rectangle(42 + 3 * i, 40 + 5 * i, 30 - 6 * i, 3.5m, clay);
        Text("Harbor Ceramics", 82, 58, serif, 23);
        Text("INVOICE", 570, 44, bold, 10, clay, true);
        Text("No. 0626-18", 570, 62, sans, 12, ink, true);

        const decimal width = 528, height = 156;
        decimal scale = Math.Max(width / image.PixelWidth, height / image.PixelHeight);
        decimal w = image.PixelWidth * scale, h = image.PixelHeight * scale;
        page.SaveGraphicsState();
        page.MoveTo(42, 710);
        page.LineTo(570, 710);
        page.LineTo(570, 710 - height);
        page.LineTo(42, 710 - height);
        page.ClosePath();
        page.Clip(PdfFillRule.Nonzero);
        page.EndPath();
        page.DrawImage(image, decimal.Round(306 - w / 2, 6), decimal.Round(710 - (height + h) / 2, 6),
            decimal.Round(w, 6), decimal.Round(h, 6));
        page.RestoreGraphicsState();

        Text("BILL TO", 42, 268, bold, 9, clay);
        Text("Field House Cafe", 42, 291, serif, 18);
        Text("14 Alder Lane, Portland, ME 04101", 42, 308, sans, 10, muted);
        Text("ISSUED", 329, 268, bold, 9, clay);
        Text("30 June 2026", 329, 289, bold, 12);
        Text("PAYMENT DUE", 461, 268, bold, 9, clay);
        Text("15 July 2026", 461, 289, bold, 12);
        Text("Net 15", 461, 307, sans, 10, muted);

        Rectangle(42, 337, width, 32, ink);
        Text("Item", 55, 357, bold, 10, 0xFFFFFF);
        Text("Qty", 317, 357, bold, 10, 0xFFFFFF, true);
        Text("Unit (USD)", 425, 357, bold, 10, 0xFFFFFF, true);
        Text("Amount (USD)", 557, 357, bold, 10, 0xFFFFFF, true);
        int y = 369;
        foreach (var group in entries.GroupBy(e => (e.Item, e.Price)))
        {
            if (y >= 529)
                throw new InvalidOperationException("This invoice has room for four product lines.");
            Text(group.Key.Item, 55, y + 25, sans, 12);
            Text(group.Sum(e => e.Quantity).ToString(CultureInfo.InvariantCulture), 317, y + 25, sans, 11, ink, true);
            Text(Money(group.Key.Price), 425, y + 25, sans, 11, ink, true);
            Text(Money(group.Sum(e => e.Total)), 557, y + 25, bold, 11, ink, true);
            y += 40;
            Rectangle(42, y, width, 0.6m, rule);
        }

        Rectangle(42, 548, width, 64, 0xF7EEE6);
        Text("Total due", 56, 587, serif, 20);
        Text("USD  " + Money(entries.Sum(e => e.Total)), 555, 588, bold, 24, clay, true);
        Text("PAYMENT DETAILS", 42, 650, bold, 9, clay);
        Text("Please include 0626-18 with your bank transfer.", 42, 671, sans, 11);
        Text("For a copy of your statement, contact accounts@harbor.example.", 42, 688, sans, 10, muted);
        Rectangle(42, 724, width, 0.7m, rule);
        Text("Thank you for supporting our studio.", 42, 751, serif, 13, clay);
        Text("Sample invoice   /   Fictional transactions", 570, 750, sans, 9, muted, true);

        await using var output = File.Create(path);
        await builder.SaveAsync(output, new() { MaxOutputBytes = 4_194_304 }, token);
    }
}
