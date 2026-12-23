using System.Globalization;

namespace PdfLibrary.Layout;

public static partial class PdfTableReportLayout
{
    private sealed partial class Planner
    {
        private readonly PdfDocumentBuilder destination;
        private readonly PdfTableReportOptions o;
        private readonly TableBudget b;
        private readonly CancellationToken token;
        private readonly TableBuffer<PdfTableRowPlacement> rows;
        private readonly TableBuffer<PdfTableCellPlacement> cells;
        private readonly TableBuffer<PdfTableLinePlacement> lines;
        private readonly TableBuffer<PdfTableImagePlacement> images;
        private readonly TableBuffer<PdfReportBandPlacement> bands;
        private readonly TableBuffer<PdfReportPageNumberPlacement> numbers;
        private decimal width, tableWidth, bottom, top;
        private decimal[] columns = [];
        private int pageCount;
        private MeasuredBlock? first, running, footer, closing;
        private MeasuredRow header = null!;

        internal Planner(PdfDocumentBuilder destination, PdfTableReportOptions o, TableBudget b, CancellationToken token)
        {
            this.destination = destination; this.o = o; this.b = b; this.token = token;
            rows = new(b); cells = new(b); lines = new(b); images = new(b); bands = new(b); numbers = new(b);
        }

        internal PdfTableReportPlan Run(PdfTableReport report)
        {
            ArgumentNullException.ThrowIfNull(report.ColumnWidths); ArgumentNullException.ThrowIfNull(report.Rows);
            ArgumentNullException.ThrowIfNull(report.Header);
            b.Storage(256); var defaultStyle = Style(report.DefaultTextStyle); var numberStyle = Style(report.PageNumberStyle);
            _ = Measure(defaultStyle, ""); _ = Measure(numberStyle, "");
            width = (decimal)o.PageSize.Width - o.MarginLeft - o.MarginRight;
            if (width <= 0 || (decimal)o.PageSize.Height - o.MarginTop - o.MarginBottom - o.PageNumberBandHeight <= 0)
                throw new PdfTableLayoutException("InvalidContentArea");
            var columnCount = report.ColumnWidths.Count; var rowCount = report.Rows.Count;
            if (columnCount == 0) throw new ArgumentException("At least one column is required.", nameof(report));
            b.Cap(columnCount, o.MaxColumns, "MaxColumns"); b.Cap(rowCount, o.MaxRows, "MaxRows");
            b.Cap(checked(((long)rowCount + 1) * columnCount), o.MaxCells, "MaxCells");
            b.Storage(checked(32L + 16L * columnCount)); columns = new decimal[columnCount];
            for (var c = 0; c < columnCount; c++)
            {
                b.Work(); var value = report.ColumnWidths[c]; Scalar(value, "ColumnWidths", true);
                if (value <= o.PaddingLeft + o.PaddingRight) throw new PdfTableLayoutException("InvalidColumnWidth", cellIndex: c);
                columns[c] = value; tableWidth = checked(tableWidth + value);
                if (tableWidth > width) throw new PdfTableLayoutException("InvalidColumnWidth", cellIndex: c);
            }
            // All caller input is measured/copied before a public plan is exposed or any page is added.
            header = MeasureRow(report.Header, -1, defaultStyle);
            b.Storage(checked(32L + 8L * rowCount)); var data = new MeasuredRow[rowCount];
            for (var r = 0; r < rowCount; r++) { b.Work(); data[r] = MeasureRow(report.Rows[r], r, defaultStyle); }
            first = MeasureBlock(report.FirstPageBlock, "FirstPageBlock");
            running = MeasureBlock(report.RunningHeader, "RunningHeader");
            footer = MeasureBlock(report.Footer, "Footer");
            closing = MeasureBlock(report.ClosingBlock, "ClosingBlock");
            bottom = o.MarginBottom + o.PageNumberBandHeight + (footer?.Height ?? 0);
            if (bottom >= (decimal)o.PageSize.Height - o.MarginTop)
                throw new PdfTableLayoutException("InvalidContentArea");
            StartPage(table: true);
            for (var r = 0; r < data.Length; r++)
            {
                b.Attempt(); var row = data[r];
                if (row.Height > top - bottom)
                {
                    var fresh = (decimal)o.PageSize.Height - o.MarginTop - (running?.Height ?? 0) - header.Height - bottom;
                    if (row.Height > fresh) throw new PdfTableLayoutException("RowTooTall", r, row.TallestCell);
                    EndPage(); StartPage(table: true); b.Attempt();
                }
                PlaceRow(row, r, false); top -= row.Height;
            }
            if (closing is not null)
            {
                b.Attempt();
                if (closing.Height > top - bottom)
                {
                    var fresh = (decimal)o.PageSize.Height - o.MarginTop - (running?.Height ?? 0) - bottom;
                    if (closing.Height > fresh) throw new PdfTableLayoutException("BlockTooTall", blockKind: "ClosingBlock");
                    EndPage(); StartPage(table: false); b.Attempt();
                }
                PlaceBlock(closing, "ClosingBlock", top); top -= closing.Height;
            }
            EndPage();
            b.Storage(256); var numberMetrics = destination.MeasureText(numberStyle.Font, "", numberStyle.FontSize, token);
            if (numberStyle.LineHeight < numberMetrics.Ascent - numberMetrics.Descent || numberStyle.LineHeight > o.PageNumberBandHeight)
                throw new PdfTableLayoutException("NumberBandTooShort", blockKind: "PageNumber");
            for (var p = 0; p < pageCount; p++)
            {
                b.Work(); b.Storage(256); // Formatting has bounded (int) digit counts, including temporary parts.
                var labelLength = 9 + Digits(p + 1) + Digits(pageCount);
                b.Input(labelLength); b.Storage(checked(96L + 2L * labelLength));
                var label = "Page " + (p + 1).ToString(CultureInfo.InvariantCulture) + " of " + pageCount.ToString(CultureInfo.InvariantCulture);
                Visit(label.Length);
                b.Storage(256); var measured = Measure(numberStyle, label);
                if (measured.Advance > width) throw new PdfTableLayoutException("NumberTooWide", blockKind: "PageNumber");
                b.Line(); b.Storage(128);
                numbers.Add(new(p, label, o.MarginLeft, Round(o.MarginBottom + o.PageNumberBandHeight - measured.Ascent), measured.Advance, numberStyle));
            }
            b.Work(); b.Storage(2048);
            return new(destination, o, pageCount, rows.Finish(), cells.Finish(), lines.Finish(), images.Finish(), bands.Finish(), numbers.Finish());
        }

        private void StartPage(bool table)
        {
            b.Work(); b.Cap((long)pageCount + 1, o.MaxPages, "MaxPages"); b.Storage(64); pageCount++;
            top = (decimal)o.PageSize.Height - o.MarginTop;
            var band = pageCount == 1 ? first : running;
            if (band is not null)
            {
                if (band.Height > top - bottom) throw new PdfTableLayoutException("BlockTooTall", blockKind: pageCount == 1 ? "FirstPageBlock" : "RunningHeader");
                PlaceBlock(band, pageCount == 1 ? "FirstPageBlock" : "RunningHeader", top); top -= band.Height;
            }
            if (table)
            {
                if (header.Height >= top - bottom) throw new PdfTableLayoutException("RowTooTall", -1, header.TallestCell);
                b.Attempt(); PlaceRow(header, -1, true); top -= header.Height;
            }
        }

        private void EndPage()
        {
            if (footer is not null) PlaceBlock(footer, "Footer", bottom);
        }

        private MeasuredRow MeasureRow(PdfTableRow row, int rowIndex, PdfParagraphStyle defaultStyle)
        {
            ArgumentNullException.ThrowIfNull(row); ArgumentNullException.ThrowIfNull(row.Cells);
            Scalar(row.MinimumHeight, nameof(row.MinimumHeight));
            if (row.Cells.Count != columns.Length) throw new ArgumentException("Every row must match the column count.", nameof(row));
            b.Storage(checked(96L + 8L * columns.Length)); var measured = new MeasuredCell[columns.Length];
            decimal height = 0; var tallest = 0;
            for (var c = 0; c < columns.Length; c++)
            {
                b.Work(); var cell = row.Cells[c] ?? throw new ArgumentException("Null cell.", nameof(row));
                if ((cell.Text is null) == (cell.Image is null)) throw new ArgumentException("A cell requires exactly text or image.", nameof(row));
                var inner = columns[c] - o.PaddingLeft - o.PaddingRight;
                b.Storage(128);
                if (cell.Text is not null)
                {
                    b.Storage(128); var style = Style(cell.TextStyle ?? defaultStyle);
                    var text = Copy(cell.Text); var wrap = Wrap(text, style, inner, rowIndex, c, null, 0);
                    measured[c] = new(wrap.Lines, wrap.Height, null, 0, 0, 0, 0);
                }
                else
                {
                    if (cell.TextStyle is not null) { b.Storage(128); _ = Measure(Style(cell.TextStyle), ""); }
                    var image = Image(cell.Image!, cell.ImageWidth, cell.ImageHeight, cell.PreserveImageAspectRatio, inner, rowIndex, c, null);
                    measured[c] = new([], cell.ImageHeight, cell.Image, image.X, image.Top, image.Width, image.Height);
                }
                if (measured[c].Height > height) { height = measured[c].Height; tallest = c; }
            }
            height = Math.Max(row.MinimumHeight, checked(height + o.PaddingTop + o.PaddingBottom));
            if (o.DrawBorders)
            {
                if (o.BorderWidth > height) throw new PdfTableLayoutException("RowTooTall", rowIndex, tallest);
                for (var c = 0; c < columns.Length; c++) { b.Work(); if (o.BorderWidth > columns[c]) throw new PdfTableLayoutException("InvalidColumnWidth", rowIndex, c); }
            }
            return new(measured, height, tallest);
        }

        private MeasuredBlock? MeasureBlock(PdfReportBlock? block, string kind)
        {
            if (block is null) return null;
            Scalar(block.Height, nameof(block.Height), true); ArgumentNullException.ThrowIfNull(block.Paragraphs);
            b.Storage(128); var content = new TableBuffer<LocalLine>(b); decimal used = 0;
            ImageBox? image = null;
            if (block.Image is not null)
            {
                image = Image(block.Image, block.ImageWidth, block.ImageHeight, block.PreserveImageAspectRatio, width, null, null, kind);
                used = block.ImageHeight;
            }
            var count = block.Paragraphs.Count;
            b.Cap(count, o.MaxLines, "MaxLines");
            // Every paragraph creates at least one line, even when empty.
            b.Storage(checked(32L + 8L * count));
            for (var p = 0; p < count; p++)
            {
                b.Work(); var paragraph = block.Paragraphs[p] ?? throw new ArgumentException("Null block paragraph.", nameof(block));
                b.Storage(128); var style = Style(paragraph.Style); var text = Copy(paragraph.Text);
                if (used != 0) used = checked(used + style.SpaceBefore);
                var wrap = Wrap(text, style, width, null, null, kind, p);
                for (var i = 0; i < wrap.Lines.Length; i++)
                {
                    b.Work(); b.Storage(128); var line = wrap.Lines[i]; content.Add(line with { Top = line.Top + used });
                }
                used = checked(used + wrap.Height);
                if (used > block.Height) throw new PdfTableLayoutException("BlockTooTall", blockKind: kind);
            }
            if (used > block.Height) throw new PdfTableLayoutException("BlockTooTall", blockKind: kind);
            b.Storage(128); return new(content.Finish(), block.Image, image, block.Height);
        }

        private void PlaceRow(MeasuredRow row, int rowIndex, bool isHeader)
        {
            b.Work(); b.Storage(128); var page = pageCount - 1;
            rows.Add(new(page, rowIndex, isHeader, o.MarginLeft, top, tableWidth, row.Height));
            var x = o.MarginLeft;
            for (var c = 0; c < row.Cells.Length; c++)
            {
                b.Work(); b.Storage(128); cells.Add(new(page, rowIndex, c, x, top, columns[c], row.Height));
                var cell = row.Cells[c];
                foreach (var line in cell.Lines) PlaceLine(line, x + o.PaddingLeft, top - o.PaddingTop, rowIndex, c, null);
                if (cell.Image is not null)
                {
                    b.Work(); b.Storage(128); images.Add(new(page, rowIndex, c, null, cell.Image,
                        Round(x + o.PaddingLeft + cell.ImageX), Round(top - o.PaddingTop - cell.ImageTop - cell.ImageHeight), cell.ImageWidth, cell.ImageHeight));
                }
                x = checked(x + columns[c]);
            }
        }

        private void PlaceBlock(MeasuredBlock block, string kind, decimal topY)
        {
            b.Work(); b.Storage(128); bands.Add(new(pageCount - 1, kind, o.MarginLeft, topY, width, block.Height));
            if (block.Image is not null)
            {
                b.Work(); b.Storage(128); var image = block.Box!;
                images.Add(new(pageCount - 1, null, null, kind, block.Image, Round(o.MarginLeft + image.X),
                    Round(topY - image.Top - image.Height), image.Width, image.Height));
            }
            foreach (var line in block.Lines) PlaceLine(line, o.MarginLeft, topY, null, null, kind);
        }

        private void PlaceLine(LocalLine line, decimal x, decimal topY, int? row, int? cell, string? kind)
        {
            b.Work(); b.Line(); b.Storage(192); Visit(line.Text.Length);
            lines.Add(new(pageCount - 1, row, cell, kind, line.Paragraph, line.HardLine, line.Offset, line.Length,
                line.Text, x, Round(topY - line.Top - line.Ascent), line.Advance, line.Style.LineHeight, line.Style));
        }

        private ImageBox Image(PdfImage image, decimal targetWidth, decimal targetHeight, bool aspect,
            decimal availableWidth, int? row, int? cell, string? kind)
        {
            Scalar(targetWidth, nameof(targetWidth), true); Scalar(targetHeight, nameof(targetHeight), true);
            if (targetWidth > availableWidth) throw new PdfTableLayoutException("ImageTooWide", row, cell, blockKind: kind);
            b.Work(); b.Storage(192); var info = destination.GetImageInfo(image, token);
            var actualWidth = targetWidth; var actualHeight = targetHeight;
            if (aspect)
            {
                var scale = Math.Min(targetWidth / info.PixelWidth, targetHeight / info.PixelHeight);
                actualWidth = decimal.Floor(info.PixelWidth * scale * 1_000_000m) / 1_000_000m;
                actualHeight = decimal.Floor(info.PixelHeight * scale * 1_000_000m) / 1_000_000m;
                if (actualWidth == 0 || actualHeight == 0) throw new ArgumentOutOfRangeException(nameof(targetWidth));
            }
            return new(Round((targetWidth - actualWidth) / 2), Round((targetHeight - actualHeight) / 2), actualWidth, actualHeight);
        }

        private string Copy(string text)
        {
            ArgumentNullException.ThrowIfNull(text); b.Input(text.Length); b.Storage(checked(64L + 4L * text.Length));
            var chars = new char[text.Length];
            for (var i = 0; i < chars.Length; i++) { b.Work(); chars[i] = text[i]; }
            Visit(chars.Length);
            return new(chars);
        }

        private void Visit(int n) { for (var at = 0; at < n; at += Math.Min(1024, n - at)) b.Work(Math.Min(1024, n - at)); }

        private int Digits(int value)
        { var count = 1; while (value >= 10) { b.Work(); count++; value /= 10; } return count; }

        private PdfTextMeasurement Measure(PdfParagraphStyle style, string text)
        {
            Visit(text.Length); b.Storage(256);
            try { return destination.MeasureText(style.Font, text, style.FontSize, token); }
            catch (PdfException error) when (error.Code == "ResourceLimitExceeded" && error.Operation == "MeasureText" && error.LimitName == "MaxTextCodeUnitsPerRun")
            {
                decimal advance = 0; var vertical = destination.MeasureText(style.Font, "", style.FontSize, token);
                for (var i = 0; i < text.Length; i++)
                { b.Work(); b.Storage(288); advance = checked(advance + destination.MeasureText(style.Font, text[i].ToString(), style.FontSize, token).Advance); }
                return new(advance, vertical.Ascent, vertical.Descent);
            }
        }

        private sealed record LocalLine(int Paragraph, int HardLine, int Offset, int Length, string Text,
            decimal Top, decimal Ascent, decimal Advance, PdfParagraphStyle Style);
        private sealed record Wrapped(LocalLine[] Lines, decimal Height);
        private sealed record MeasuredCell(LocalLine[] Lines, decimal Height, PdfImage? Image,
            decimal ImageX, decimal ImageTop, decimal ImageWidth, decimal ImageHeight);
        private sealed record MeasuredRow(MeasuredCell[] Cells, decimal Height, int TallestCell);
        private sealed record ImageBox(decimal X, decimal Top, decimal Width, decimal Height);
        private sealed record MeasuredBlock(LocalLine[] Lines, PdfImage? Image, ImageBox? Box, decimal Height);
    }
}
