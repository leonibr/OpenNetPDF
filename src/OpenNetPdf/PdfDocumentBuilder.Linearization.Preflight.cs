namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private void RequireLinearizationProfile(PdfLinearizationBudget budget)
    {
        budget.Work(16);
        if (pageCount > budget.Settings.Pages) throw budget.Limit("MaxLinearizationPages");
    }

    private static PdfLinearizationReport LinearizationReport(LinearizationLayout layout, bool external)
    {
        var capture = layout.Capture;
        capture.Budget.Work(32);
        var offsets = layout.Hints.CatalogOffsets;
        int tableCount = 2 + (layout.Hints.InfoOffset is null ? 0 : 1)
            + (offsets.Outline is null ? 0 : 1) + (offsets.Destinations is null ? 0 : 1)
            + (offsets.Forms is null ? 0 : 1) + (offsets.Structure is null ? 0 : 1)
            + (offsets.Labels is null ? 0 : 1) + (offsets.EmbeddedFiles is null ? 0 : 1);
        // The layout's retained fixed metadata allowance owns this detached
        // bounded table-name array and the report's immutable wrapper.
        capture.Budget.Work(tableCount);
        var tables = new string[tableCount]; int at = 0;
        tables[at++] = "PageOffset"; tables[at++] = "S";
        if (layout.Hints.InfoOffset is not null) tables[at++] = "I";
        if (offsets.Outline is not null) tables[at++] = "O";
        if (offsets.Destinations is not null) tables[at++] = "E";
        if (offsets.Forms is not null) tables[at++] = "V";
        if (offsets.Structure is not null) tables[at++] = "C";
        if (offsets.Labels is not null) tables[at++] = "L";
        if (offsets.EmbeddedFiles is not null) tables[at++] = "B";
        return new(layout.FileLength, capture.Require(capture.PageObjects[0]).Number,
            layout.FirstPageEnd, layout.FrontXref, layout.MainXref, layout.MainEntry,
            layout.HintOffset, layout.HintLength, layout.Hints.Bytes.LongLength,
            tables,
            1, capture.Owner.saveLinearizationBaseline is null ? 0 : 1, 1, capture.Spool.BytesWritten, capture.Spool.BytesRead,
            capture.Spool.SeekCount, external);
    }
}
