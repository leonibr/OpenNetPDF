namespace OpenNetPdf.Samples.Web;

internal static partial class ShapingSample
{
    private static async Task StampAndEdit(PdfDocumentBuilder builder, bool arabic, string text,
        PdfFontEmbeddingMode mode, bool asynchronous, CancellationToken token)
    {
        builder.ResizePage(0, new PdfPageSize(306, 396), PdfPageResizeMode.ScaleContent, token);
        builder.SetPageCropBox(0, new PdfPageBox(12, 12, 294, 384), token);
        builder.SetPageRotation(1, 270, token);
        var font = await Register(builder, arabic, mode, asynchronous, token).ConfigureAwait(false);
        using (var run = builder.ShapeText(font, text, ShapeOptions(arabic), token))
        {
            var measured = builder.MeasureShapedText(run, 14, token);
            var x = arabic ? 280 - measured.Advance : 20;
            // Remove a temporary shaped page, then reuse the same registered font
            // and caller result on the two surviving imported pages.
            var temporary = builder.AddPage(new PdfPageSize(306, 396));
            temporary.DrawShapedText(run, x, 300, 14, token);
            builder.AddShapedTextStamp(2, run, new PdfTextStampOptions
            { X = x, Y = 200, FontSize = 14, Layer = PdfStampLayer.Overlay }, token);
            builder.RemovePage(2, token);
            // Stamp coordinates use the current original-page space, not viewer-rotated space.
            builder.AddShapedTextStamp(0, run, new PdfTextStampOptions
            { X = x, Y = 300, FontSize = 14, Layer = PdfStampLayer.Overlay, Blue = .7m }, token);
            builder.AddShapedTextStamp(0, run, new PdfTextStampOptions
            { X = x, Y = 230, FontSize = 14, Layer = PdfStampLayer.Underlay, Red = .7m, Rotation = 33 }, token);
            builder.AddShapedTextStamp(1, run, new PdfTextStampOptions
            { X = 40, Y = 400, FontSize = 14, Layer = PdfStampLayer.Overlay, Rotation = 90 }, token);
        }
        // All three commands outlive the reusable result, whose storage is released here.
    }
}
