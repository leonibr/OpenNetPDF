using OpenNetPdf;
using OpenNetPdf.Samples.Reporting;

internal sealed class RecordingPage(PdfPageBuilder page, Report report, ScenePage? scene)
{
    private SceneItem? active;

    internal void Item(string kind, string name, Action draw, SceneTextBlock? textBlock = null, SceneFigure? figure = null, SceneChart? chart = null, Guid? dispatchTotalSource = null,
        SceneReserveStudy? reserveStudy = null, SceneLeafSpecimen? leafSpecimen = null)
    {
        if (scene is null || active is not null)
        {
            draw();
            return;
        }

        active = new SceneItem((scene.Items.Count + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
            kind, name, []) { TextBlock = textBlock, Figure = figure, Chart = chart, DispatchTotalSource = dispatchTotalSource, ReserveStudy = reserveStudy, LeafSpecimen = leafSpecimen };
        try
        {
            draw();
            if (active.Commands.Count > 0)
                scene.Items.Add(active);
        }
        finally
        {
            active = null;
        }
    }

    internal void SetFillRgb(decimal r, decimal g, decimal b) { Record("rgb", r, g, b); page.SetFillRgb(r, g, b); }
    internal void MoveTo(decimal x, decimal y) { Record("move", x, y); page.MoveTo(x, y); }
    internal void LineTo(decimal x, decimal y) { Record("line", x, y); page.LineTo(x, y); }
    internal void ClosePath() { Record("close"); page.ClosePath(); }
    internal void Fill(PdfFillRule rule) { Record("fill"); page.Fill(rule); }
    internal void Clip(PdfFillRule rule) { Record("clip"); page.Clip(rule); }
    internal void EndPath() { Record("end"); page.EndPath(); }
    internal void SaveGraphicsState() { Record("push"); page.SaveGraphicsState(); }
    internal void RestoreGraphicsState() { Record("pop"); page.RestoreGraphicsState(); }

    internal void SetTransparency(PdfTransparencyOptions options)
    {
        Record("alpha", options.NonstrokingAlpha);
        page.SetTransparency(options);
    }

    internal void Transform(decimal a, decimal b, decimal c, decimal d, decimal e, decimal f)
    {
        Record("matrix", a, b, c, d, e, f);
        page.Transform(a, b, c, d, e, f);
    }

    internal void DrawText(Face face, string text, decimal x, decimal y, decimal size)
    {
        active?.Commands.Add(new DrawCommand("text", [(int)face, x, y, size, report.Measure(face, text, size)], text));
        page.DrawText(report.Font(face), text, x, y, size);
    }

    internal void DrawImage(string name, PdfImage image, decimal x, decimal y, decimal width, decimal height)
    {
        active?.Commands.Add(new DrawCommand("image", [x, y, width, height], name));
        page.DrawImage(image, x, y, width, height);
    }

    private void Record(string op, params decimal[] values) => active?.Commands.Add(new DrawCommand(op, values));
}
