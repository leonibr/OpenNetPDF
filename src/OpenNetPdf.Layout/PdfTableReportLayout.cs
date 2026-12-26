using System.Globalization;

namespace OpenNetPdf.Layout;

public static partial class PdfTableReportLayout
{
    public static PdfTableReportPlan Plan(PdfDocumentBuilder destination, PdfTableReport report,
        PdfTableReportOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination); ArgumentNullException.ThrowIfNull(report);
        var o = Snapshot(options ?? new()); var budget = new TableBudget(o, cancellationToken, "PlanTableReport");
        budget.Storage(4096);
        return new Planner(destination, o, budget, cancellationToken).Run(report);
    }

    /// <summary>Appends a report. Failure may leave earlier pages/commands; use a fresh builder before publication.</summary>
    public static void Emit(PdfTableReportPlan plan, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(plan); var destination = plan.Destination; var o = plan.Options;
        var budget = new TableBudget(o, token, "EmitTableReport"); budget.Storage(2048);
        var rows = plan.Rows; var cells = plan.Cells; var lines = plan.Lines; var images = plan.Images; var numbers = plan.PageNumbers;
        var ri = 0; var ci = 0; var li = 0; var ii = 0;
        for (var p = 0; p < plan.PageCount; p++)
        {
            budget.Work(); var page = destination.AddPage(o.PageSize);
            budget.Work(); page.SaveGraphicsState(token);
            while (ri < rows.Count && rows[ri].PageIndex == p)
            {
                budget.Work(); var row = rows[ri++];
                if (o.DrawBorders)
                {
                    if (row.IsHeader) Rectangle(page, row.X, row.TopY - o.BorderWidth, row.Width, o.BorderWidth);
                    Rectangle(page, row.X, row.TopY - row.Height, row.Width, o.BorderWidth);
                }
                while (ci < cells.Count && cells[ci].PageIndex == p && cells[ci].RowIndex == row.RowIndex)
                {
                    budget.Work(); var cell = cells[ci++];
                    if (o.DrawBorders) Rectangle(page, cell.X, cell.TopY - cell.Height, o.BorderWidth, cell.Height);
                }
                if (o.DrawBorders) Rectangle(page, row.X + row.Width - o.BorderWidth, row.TopY - row.Height, o.BorderWidth, row.Height);
            }
            while (ii < images.Count && images[ii].PageIndex == p)
            {
                budget.Work(); var image = images[ii++];
                destination.GetImageInfo(image.Image, token);
                page.DrawImage(image.Image, image.X, image.Y, image.Width, image.Height, token);
            }
            while (li < lines.Count && lines[li].PageIndex == p)
            {
                budget.Work(); var line = lines[li++];
                budget.Storage(256); destination.MeasureText(line.Style.Font, "", line.Style.FontSize, token);
                if (line.Text.Length != 0)
                { Visit(line.Text.Length); page.DrawText(line.Style.Font, line.Text, line.X, line.BaselineY, line.Style.FontSize, token); }
            }
            var number = numbers[p]; budget.Work(); Visit(number.Text.Length);
            page.DrawText(number.Style.Font, number.Text, number.X, number.BaselineY, number.Style.FontSize, token);
            budget.Work(); page.RestoreGraphicsState(token);
        }
        budget.Check();
        void Visit(int n) { for (var at = 0; at < n; at += Math.Min(1024, n - at)) budget.Work(Math.Min(1024, n - at)); }
        void Rectangle(PdfPageBuilder page, decimal x, decimal y, decimal width, decimal height)
        {
            budget.Work(6); page.MoveTo(x, y, token); page.LineTo(x + width, y, token);
            page.LineTo(x + width, y + height, token); page.LineTo(x, y + height, token);
            page.ClosePath(token); page.Fill(PdfFillRule.Nonzero, token);
        }
    }

    private static decimal Round(decimal value) => decimal.Round(value, 6, MidpointRounding.ToEven);
    private static void Scalar(decimal value, string name, bool positive = false)
    {
        if (value < 0 || value > 1_000_000 || positive && value == 0 || decimal.Round(value, 6) != value)
            throw new ArgumentOutOfRangeException(name);
    }
    private static PdfParagraphStyle Style(PdfParagraphStyle style)
    {
        ArgumentNullException.ThrowIfNull(style); ArgumentNullException.ThrowIfNull(style.Font);
        Scalar(style.FontSize, nameof(style.FontSize), true); Scalar(style.LineHeight, nameof(style.LineHeight), true);
        Scalar(style.SpaceBefore, nameof(style.SpaceBefore)); Scalar(style.SpaceAfter, nameof(style.SpaceAfter));
        return new() { Font = style.Font, FontSize = style.FontSize, LineHeight = style.LineHeight,
            SpaceBefore = style.SpaceBefore, SpaceAfter = style.SpaceAfter };
    }
    private static PdfTableReportOptions Snapshot(PdfTableReportOptions o)
    {
        ArgumentNullException.ThrowIfNull(o.PageSize);
        if (!double.IsFinite(o.PageSize.Width) || !double.IsFinite(o.PageSize.Height) || o.PageSize.Width is < 1 or > 14400 || o.PageSize.Height is < 1 or > 14400 ||
            o.PageSize.Width != Math.Truncate(o.PageSize.Width) || o.PageSize.Height != Math.Truncate(o.PageSize.Height)) throw new ArgumentOutOfRangeException(nameof(o.PageSize));
        Scalar(o.MarginLeft, nameof(o.MarginLeft)); Scalar(o.MarginRight, nameof(o.MarginRight)); Scalar(o.MarginTop, nameof(o.MarginTop)); Scalar(o.MarginBottom, nameof(o.MarginBottom));
        Scalar(o.PaddingLeft, nameof(o.PaddingLeft)); Scalar(o.PaddingRight, nameof(o.PaddingRight)); Scalar(o.PaddingTop, nameof(o.PaddingTop)); Scalar(o.PaddingBottom, nameof(o.PaddingBottom));
        Scalar(o.BorderWidth, nameof(o.BorderWidth), o.DrawBorders); Scalar(o.PageNumberBandHeight, nameof(o.PageNumberBandHeight), true);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxRows); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxColumns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxCells); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxInputCodeUnits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxLines); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxPages);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxLayoutAttempts); ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxWork);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(o.MaxAccountedStorageBytes);
        if (o.Deadline <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(o.Deadline));
        return new() { PageSize = new(o.PageSize.Width, o.PageSize.Height), MarginLeft = o.MarginLeft, MarginRight = o.MarginRight,
            MarginTop = o.MarginTop, MarginBottom = o.MarginBottom, PaddingLeft = o.PaddingLeft, PaddingRight = o.PaddingRight,
            PaddingTop = o.PaddingTop, PaddingBottom = o.PaddingBottom, DrawBorders = o.DrawBorders, BorderWidth = o.BorderWidth,
            PageNumberBandHeight = o.PageNumberBandHeight, MaxRows = o.MaxRows, MaxColumns = o.MaxColumns, MaxCells = o.MaxCells,
            MaxInputCodeUnits = o.MaxInputCodeUnits, MaxLines = o.MaxLines, MaxPages = o.MaxPages, MaxLayoutAttempts = o.MaxLayoutAttempts,
            MaxWork = o.MaxWork, MaxAccountedStorageBytes = o.MaxAccountedStorageBytes, Deadline = o.Deadline };
    }
}
