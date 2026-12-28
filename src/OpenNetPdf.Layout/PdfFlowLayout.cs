using System.Globalization;

namespace OpenNetPdf.Layout;

/// <summary>Plans literal Unicode flow before appending pages. Emit has an explicit partial-failure contract.</summary>
public static partial class PdfFlowLayout
{
    public static PdfFlowPlan Plan(PdfDocumentBuilder destination, PdfFlowDocument document,
        PdfFlowLayoutOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination); ArgumentNullException.ThrowIfNull(document);
        var o = Snapshot(options ?? new());
        var b = new FlowBudget(o, cancellationToken, "PlanFlow"); b.Storage(4096);
        using var planner = new Planner(destination, o, b, cancellationToken);
        return planner.Run(document);
    }

    public static void Emit(PdfFlowPlan plan, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        var destination = plan.Destination; var o = plan.Options;
        var b = new FlowBudget(o, cancellationToken, "EmitFlow"); b.Storage(4096);
        for (var p = 0; p < plan.PageCount; p++)
        {
            b.Work(); var page = destination.AddPage(o.PageSize);
            for (var c = 0; c < plan.Commands.Length; c++)
            {
                b.Work(); var command = plan.Commands[c]; if (command.Page != p) continue;
                var paragraph = command.Paragraph;
                b.Work(checked(32_768L + 1024L * paragraph.Glyphs.Count + 256L * paragraph.Runs.Count
                    + 8L * paragraph.LogicalText.Length));
                // Conservative overlap retained by the destination's independent command snapshot.
                b.Storage(checked(65_536L + 256L * paragraph.Glyphs.Count + 2L * paragraph.LogicalText.Length));
                page.DrawShapedParagraphLines(command.Paragraph, command.Line, 1,
                    command.X, command.Y, command.Size, command.Height, cancellationToken);
            }
            foreach (var image in plan.Images)
            {
                b.Work(); if (image.PageIndex != p) continue;
                destination.GetImageInfo(image.Image, cancellationToken);
                page.DrawImage(image.Image, image.X, image.Y, image.Width, image.Height, cancellationToken);
            }
            var placement = plan.Pages[p];
            if (placement.FootnoteHeight > 0)
            {
                b.Work(8); var y = o.MarginBottom + placement.FootnoteHeight - o.FootnoteSeparatorThickness;
                page.SaveGraphicsState(cancellationToken);
                page.SetFillGray(0, cancellationToken);
                page.MoveTo(o.MarginLeft, y, cancellationToken);
                page.LineTo(o.MarginLeft + o.FootnoteSeparatorWidth, y, cancellationToken);
                page.LineTo(o.MarginLeft + o.FootnoteSeparatorWidth, y + o.FootnoteSeparatorThickness, cancellationToken);
                page.LineTo(o.MarginLeft, y + o.FootnoteSeparatorThickness, cancellationToken);
                page.ClosePath(cancellationToken); page.Fill(PdfFillRule.Nonzero, cancellationToken);
                page.RestoreGraphicsState(cancellationToken);
            }
        }
        b.Check();
    }

    private static void Scalar(decimal value, string name, bool positive = false)
    {
        if (value < 0 || positive && value == 0 || value > 1_000_000 || decimal.Round(value, 6) != value)
            throw new ArgumentOutOfRangeException(name);
    }
    private static PdfFlowLayoutOptions Snapshot(PdfFlowLayoutOptions x)
    {
        ArgumentNullException.ThrowIfNull(x.PageSize);
        var w = x.PageSize.Width; var h = x.PageSize.Height;
        if (!double.IsFinite(w) || !double.IsFinite(h) || w is < 1 or > 14400 || h is < 1 or > 14400 || w != Math.Truncate(w) || h != Math.Truncate(h))
            throw new ArgumentOutOfRangeException(nameof(x.PageSize));
        Scalar(x.MarginLeft, nameof(x.MarginLeft)); Scalar(x.MarginRight, nameof(x.MarginRight));
        Scalar(x.MarginTop, nameof(x.MarginTop)); Scalar(x.MarginBottom, nameof(x.MarginBottom));
        Scalar(x.FootnoteGap, nameof(x.FootnoteGap)); Scalar(x.FootnoteSeparatorWidth, nameof(x.FootnoteSeparatorWidth), true);
        Scalar(x.FootnoteSeparatorThickness, nameof(x.FootnoteSeparatorThickness), true);
        if (x.FirstPageNumber <= 0) throw new ArgumentOutOfRangeException(nameof(x.FirstPageNumber));
        static void Cap(long value, long maximum, string name)
        { if (value <= 0 || value > maximum) throw new ArgumentOutOfRangeException(name); }
        Cap(x.MaxInputCodeUnits, 1_048_576, nameof(x.MaxInputCodeUnits)); Cap(x.MaxBlocks, 10_000, nameof(x.MaxBlocks));
        Cap(x.MaxInlines, 100_000, nameof(x.MaxInlines)); Cap(x.MaxFonts, 256, nameof(x.MaxFonts));
        Cap(x.MaxImages, 1_000, nameof(x.MaxImages)); Cap(x.MaxComponents, 1_000, nameof(x.MaxComponents));
        Cap(x.MaxComponentExpansions, 10_000, nameof(x.MaxComponentExpansions)); Cap(x.MaxComponentDepth, 16, nameof(x.MaxComponentDepth));
        Cap(x.MaxListDepth, 8, nameof(x.MaxListDepth)); Cap(x.MaxColumns, 8, nameof(x.MaxColumns));
        Cap(x.MaxAnchors, 10_000, nameof(x.MaxAnchors)); Cap(x.MaxReferences, 20_000, nameof(x.MaxReferences));
        Cap(x.MaxFootnotes, 1_000, nameof(x.MaxFootnotes)); Cap(x.MaxLines, 100_000, nameof(x.MaxLines));
        Cap(x.MaxPages, 1_000, nameof(x.MaxPages)); Cap(x.MaxLayoutPasses, 8, nameof(x.MaxLayoutPasses));
        Cap(x.MaxLayoutAttempts, 200_000, nameof(x.MaxLayoutAttempts)); Cap(x.MaxDiagnostics, 10_000, nameof(x.MaxDiagnostics));
        Cap(x.MaxWork, 100_000_000, nameof(x.MaxWork)); Cap(x.MaxAccountedStorageBytes, 134_217_728, nameof(x.MaxAccountedStorageBytes));
        if (x.Deadline <= TimeSpan.Zero || x.Deadline > TimeSpan.FromSeconds(30)) throw new ArgumentOutOfRangeException(nameof(x.Deadline));
        return new() { PageSize = new(w, h), MarginLeft = x.MarginLeft, MarginRight = x.MarginRight,
            MarginTop = x.MarginTop, MarginBottom = x.MarginBottom, FirstPageNumber = x.FirstPageNumber,
            FootnoteGap = x.FootnoteGap, FootnoteSeparatorWidth = x.FootnoteSeparatorWidth,
            FootnoteSeparatorThickness = x.FootnoteSeparatorThickness, MaxInputCodeUnits = x.MaxInputCodeUnits,
            MaxBlocks = x.MaxBlocks, MaxInlines = x.MaxInlines, MaxFonts = x.MaxFonts, MaxImages = x.MaxImages,
            MaxComponents = x.MaxComponents, MaxComponentExpansions = x.MaxComponentExpansions,
            MaxComponentDepth = x.MaxComponentDepth, MaxListDepth = x.MaxListDepth, MaxColumns = x.MaxColumns,
            MaxAnchors = x.MaxAnchors, MaxReferences = x.MaxReferences, MaxFootnotes = x.MaxFootnotes,
            MaxLines = x.MaxLines, MaxPages = x.MaxPages, MaxLayoutPasses = x.MaxLayoutPasses,
            MaxLayoutAttempts = x.MaxLayoutAttempts, MaxDiagnostics = x.MaxDiagnostics,
            MaxWork = x.MaxWork, MaxAccountedStorageBytes = x.MaxAccountedStorageBytes, Deadline = x.Deadline };
    }
    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
