export const chart = `// Edit the values or change the color.
int[] orders = [42, 60, 48, 74, 92, 84];
using var pdf = PdfDocumentBuilder.Create();
using var input = new MemoryStream(fontBytes);
var font = pdf.EmbedTrueTypeFont(input);
var page = pdf.AddPage(PdfPageSize.Letter);

page.SetFillRgb(0.06m, 0.14m, 0.23m);
page.DrawText(font, "HARBOR CERAMICS", 52, 720, 14);
page.DrawText(font, "Studio orders", 50, 638, 46);
page.DrawText(font, "January - June 2026", 52, 603, 18);

int x = 54;
int month = 1;
foreach (int value in orders)
{
    int top = 170 + value * 4;
    page.SetFillRgb(0.02m, 0.49m, 0.45m);
    page.MoveTo(x, 170);
    page.LineTo(x + 60, 170);
    page.LineTo(x + 60, top);
    page.LineTo(x, top);
    page.ClosePath();
    page.Fill(PdfFillRule.Nonzero);
    page.SetFillRgb(0.06m, 0.14m, 0.23m);
    page.DrawText(font, value.ToString(), x, top + 12, 15);
    page.DrawText(font, $"0{month++}", x, 142, 15);
    x += 88;
}

using var output = new MemoryStream();
pdf.Save(output, new() { MaxOutputBytes = 2097152 });
return output.ToArray();`;

export const layout = `// The playground supplies the embedded font.
using var pdf = PdfDocumentBuilder.Create();
using var input = new MemoryStream(fontBytes);
var font = pdf.EmbedTrueTypeFont(input);
var title = new PdfParagraphStyle {
    Font = font, FontSize = 28, LineHeight = 40,
    SpaceAfter = 18
};
var body = new PdfParagraphStyle {
    Font = font, FontSize = 14, LineHeight = 22
};

using var plan = PdfParagraphLayout.Plan(pdf,
    [new PdfParagraph("Harbor Ceramics", title),
     new PdfParagraph("June studio notes", body),
     new PdfParagraph("Our new stoneware collection is ready for the summer market.", body)],
    new() { MaxPages = 1 });
PdfParagraphLayout.Emit(plan);

using var output = new MemoryStream();
pdf.Save(output, new() { MaxOutputBytes = 2097152 });
return output.ToArray();`;
