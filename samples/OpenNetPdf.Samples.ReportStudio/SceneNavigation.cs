using OpenNetPdf;

namespace OpenNetPdf.Samples.Reporting;

internal static class SceneNavigation
{
    internal const int CropMarkAllowance = 18;

    internal static IEnumerable<(int Index, int Level, string Title)> PageBookmarks(IReadOnlyList<ScenePage> pages)
    {
        int previousLevel = 0;
        for (int index = 0; index < pages.Count; index++)
        {
            if (pages[index].Bookmark is not { } depth) continue;
            int level = Math.Min(depth, previousLevel + 1);
            yield return (index, level, Title(pages[index], index));
            previousLevel = level;
        }
    }

    internal static void Apply(PdfDocumentBuilder builder, ReportScene scene, CancellationToken token)
    {
        var byId = new Dictionary<string, int>(StringComparer.Ordinal);
        var roots = new List<Section>();
        Section[] parents = new Section[3];
        for (int index = 0; index < scene.Pages.Count; index++)
            if (scene.Pages[index].Id is { } id) byId.Add(id, index);
        foreach (var (index, level, title) in PageBookmarks(scene.Pages))
        {
            var section = new Section(title, index);
            (level == 1 ? roots : parents[level - 2].Children).Add(section);
            parents[level - 1] = section;
        }
        if (roots.Count > 0) builder.SetBookmarks(roots.Select(Materialize).ToArray(), token);
        if (scene.FirstPageNumber != 1)
            builder.SetPageLabels([new PdfPageLabelRange(0, PdfPageLabelStyle.Decimal, StartNumber: scene.FirstPageNumber)], token);
        if (byId.Count == 0) return;
        var graphics = scene.Graphics.ToDictionary(graphic => graphic.Id, StringComparer.Ordinal);

        for (int index = 0; index < scene.Pages.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var page = scene.Pages[index];
            var master = scene.Masters.Find(candidate => candidate.Id == page.MasterId);
            var links = new List<PdfLinkAnnotation>();
            var trim = new Bounds(0, 0, page.Width, page.Height);
            var allowance = page.Layout?.CropMarks == true ? CropMarkAllowance : 0;
            double left = (double)(page.Layout?.Bleed?.Left ?? 0) + allowance;
            double bottom = (double)(page.Layout?.Bleed?.Bottom ?? 0) + allowance;

            VisitMaster(under: true);
            Visit(page.Items, Affine.Identity, trim);
            VisitMaster(under: false);
            if (links.Count > 0) builder.SetPageLinks(index, links, token);

            void VisitMaster(bool under)
            {
                if (master is null) return;
                double scale = Math.Min((double)page.Width / master.Width, (double)page.Height / master.Height);
                double width = scale * master.Width, height = scale * master.Height;
                double x = Round((page.Width - width) / 2), y = Round((page.Height - height) / 2);
                var clip = new Bounds(Math.Max(0, x), Math.Max(0, y), Math.Min(page.Width, x + width), Math.Min(page.Height, y + height));
                Visit(master.Items.Where(item => (item.MasterLayer == "under") == under),
                    new Affine(Round(scale), 0, 0, Round(scale), x, y), clip);
            }

            void Visit(IEnumerable<SceneItem> items, Affine parent, Bounds clip)
            {
                foreach (var item in items)
                {
                    if (item.Hidden || (item.Link is null && item.GraphicId is null && item.Children is not { Count: > 0 })) continue;
                    token.ThrowIfCancellationRequested();
                    var transform = parent.Compose(Affine.FromItem(item));
                    if (item.Link is { Target: { } target } area && byId.TryGetValue(target, out int destination))
                    {
                        var bounds = Bounds.FromLink(area, transform, clip);
                        double x0 = Round(left + bounds.Left), x1 = Round(left + bounds.Right);
                        double y0 = Round(bottom + page.Height - bounds.Bottom), y1 = Round(bottom + page.Height - bounds.Top);
                        if (x1 > x0 && y1 > y0)
                            links.Add(new PdfLinkAnnotation(new PdfPageBox(x0, y0, x1, y1), Target(destination),
                                "Go to " + Title(scene.Pages[destination], destination), Print: false));
                    }
                    if (item.GraphicId is { } id) Visit(graphics[id].Items, transform, clip);
                    if (item.Children is { Count: > 0 } children) Visit(children, transform, clip);
                }
            }
        }
    }

    private static double Round(double value) => Math.Round(value, 6);

    private static PdfPageDestinationTarget Target(int index) => new(new PdfDestination(index, PdfDestinationKind.Fit));

    private static string Title(ScenePage page, int index)
    {
        var name = string.Concat((page.Name ?? "").Where(glyph => !char.IsControl(glyph))).Trim();
        if (name.Length > 120)
            name = name[..(char.IsHighSurrogate(name[119]) ? 119 : 120)];
        return name.Length == 0 ? FormattableString.Invariant($"Page {index + 1}") : name;
    }

    private static PdfBookmark Materialize(Section section) =>
        new(section.Title, Target(section.Page), section.Children.Select(Materialize).ToArray());

    private sealed record Section(string Title, int Page)
    {
        internal List<Section> Children { get; } = [];
    }

    private readonly record struct Affine(double A, double B, double C, double D, double X, double Y)
    {
        internal static Affine Identity { get; } = new(1, 0, 0, 1, 0, 0);

        internal static Affine FromItem(SceneItem item)
        {
            double angle = (double)item.Rotation * Math.PI / 180;
            double cos = Math.Cos(angle), sin = Math.Sin(angle);
            var transform = new Affine(Round(cos * (double)item.ScaleX), Round(sin * (double)item.ScaleX),
                Round(-sin * (double)item.ScaleY), Round(cos * (double)item.ScaleY), Round((double)item.X), Round((double)item.Y));
            return item.Basis is { } basis ? transform.Compose(new Affine(Round((double)basis[0]), Round((double)basis[1]),
                Round((double)basis[2]), Round((double)basis[3]), Round((double)basis[4]), Round((double)basis[5]))) : transform;
        }

        internal Affine Compose(Affine local) =>
            new(A * local.A + C * local.B, B * local.A + D * local.B,
                A * local.C + C * local.D, B * local.C + D * local.D,
                A * local.X + C * local.Y + X, B * local.X + D * local.Y + Y);

        internal (double X, double Y) Point(double x, double y) => (A * x + C * y + X, B * x + D * y + Y);
    }

    private readonly record struct Bounds(double Left, double Top, double Right, double Bottom)
    {
        internal static Bounds FromLink(SceneLink link, Affine transform, Bounds clip)
        {
            double x = (double)link.X, y = (double)link.Y, right = x + (double)link.Width, bottom = y + (double)link.Height;
            var a = transform.Point(x, y);
            var b = transform.Point(right, y);
            var c = transform.Point(x, bottom);
            var d = transform.Point(right, bottom);
            return new(Math.Max(clip.Left, Math.Min(Math.Min(a.X,b.X), Math.Min(c.X,d.X))),
                Math.Max(clip.Top, Math.Min(Math.Min(a.Y,b.Y), Math.Min(c.Y,d.Y))),
                Math.Min(clip.Right, Math.Max(Math.Max(a.X,b.X), Math.Max(c.X,d.X))),
                Math.Min(clip.Bottom, Math.Max(Math.Max(a.Y,b.Y), Math.Max(c.Y,d.Y))));
        }
    }
}
