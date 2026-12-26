using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using OpenNetPdf;

namespace OpenNetPdf.Samples.Reporting;

internal static class ScenePdf
{
    private static readonly Dictionary<string, int> Arity = new()
    {
        ["rgb"] = 3, ["stroke-rgb"] = 3, ["move"] = 2, ["line"] = 2, ["curve"] = 6, ["close"] = 0,
        ["fill"] = 0, ["stroke"] = 0, ["clip"] = 0,
        ["stroke-style"] = 6,
        ["end"] = 0, ["push"] = 0, ["pop"] = 0, ["alpha"] = 1, ["matrix"] = 6,
        ["text"] = 5, ["image"] = 4
    };

    private static readonly PdfPngOptions ShadowImageOptions = new()
    {
        MaxInputBytes = 1_125_000,
        MaxDimension = 1600,
        MaxPixels = 1_500_000
    };

    private static readonly PdfPngOptions ImportedPngOptions = new()
    {
        MaxInputBytes = 1_500_000,
        MaxDimension = 1600,
        MaxPixels = 1_500_000
    };

    private static ReadOnlySpan<byte> PngSignature => [137, 80, 78, 71, 13, 10, 26, 10];

    internal static async Task<byte[]> RenderAsync(ReportScene scene, string assets, string[] fontFiles,
        string[] photoFiles, CancellationToken token, List<ScenePrintBoxes>? proofBoxes = null)
    {
        if (scene.Fonts is null || scene.Fonts.Count > 6 || scene.Fonts.Any(font => font?.Data is null)
            || scene.Fonts.Sum(font => (long)font.Data.Length) > 8_000_000)
            throw new ArgumentException("A report supports up to six imported fonts within the font data budget.");
        var shadowPayloads = new Dictionary<SceneShadowRaster, byte[]>(ReferenceEqualityComparer.Instance);
        long pngPixels = Validate(scene, fontFiles.Length + scene.Fonts.Count, photoFiles, shadowPayloads);
        // Saving a PNG measures and writes both its color and alpha planes.
        // Size that work allowance from the validated image dimensions.
        long pngWork = 32 * pngPixels;
        var colors = new ScenePaintColors(scene.ColorOverrides);
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions
        {
            MaxWorkPerOperation = 30_000_000 + pngWork,
            MaxLifetimeWork = 100_000_000 + 2 * pngWork,
            MaxFonts = 2 * (fontFiles.Length + scene.Fonts.Count),
            DeferDirectShadingGeometryValidation = true
        });
        builder.SetDocumentInfo(new PdfDocumentInfo
        {
            Title = scene.Title, Author = scene.Author, Subject = scene.Subject, Creator = "OpenNetPDF native report samples"
        }, token);

        var fonts = fontFiles.Select(name =>
        {
            using var input = File.OpenRead(Path.Combine(assets, "fonts", name));
            return builder.EmbedTrueTypeFont(input, new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Full }, token);
        }).Concat(scene.Fonts.Select(font => FontMetrics.RegisterImported(builder, font, token))).ToArray();
        var unicodeFonts = new Dictionary<int, PdfFont?>();
        var photos = new Dictionary<string, PdfImage>(StringComparer.Ordinal);
        bool hasImportedPng = false;
        var shadows = new Dictionary<byte[], PdfImage>(ReferenceEqualityComparer.Instance);
        var gradients = new Dictionary<DrawCommand, PdfShading>(ReferenceEqualityComparer.Instance);
        var maskedGradients = new Dictionary<DrawCommand, PdfTransparencyGroup>(ReferenceEqualityComparer.Instance);
        var graphics = scene.Graphics.ToDictionary(graphic => graphic.Id, StringComparer.Ordinal);
        var sections = PageSections(scene.Pages);
        PdfStructureElement? document = null;
        var reading = new Dictionary<SceneItem, PdfStructureElement>(ReferenceEqualityComparer.Instance);
        var cellReading = new Dictionary<SceneItem, Dictionary<int, PdfStructureElement>>(ReferenceEqualityComparer.Instance);
        var artifacts = new HashSet<SceneItem>(ReferenceEqualityComparer.Instance);
        int tableNumber = 0;

        for (int index = 0; index < scene.Pages.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var model = scene.Pages[index];
            var bleed = model.Layout?.Bleed ?? SceneInsets.Zero;
            bool cropMarks = model.Layout?.CropMarks ?? false;
            bool printBoxes = cropMarks || bleed != SceneInsets.Zero;
            int allowance = cropMarks ? SceneNavigation.CropMarkAllowance : 0;
            var left = bleed.Left + allowance;
            var bottom = bleed.Bottom + allowance;
            var width = (int)decimal.Ceiling(left + model.Width + bleed.Right + allowance);
            var height = (int)decimal.Ceiling(bottom + model.Height + bleed.Top + allowance);
            var page = builder.AddPage(new PdfPageSize(width, height));
            reading.Clear();
            cellReading.Clear();
            artifacts.Clear();
            var ordered = ReadingLayers(model.Items).OrderBy(item => item.Reading!.Order).ToArray();
            foreach (var item in ordered.Where(item => item.Reading!.Role == "Artifact")) artifacts.Add(item);
            var semantic = ordered.Where(item => item.Reading!.Role != "Artifact").ToArray();
            if (semantic.Length != 0)
            {
                if (document is null)
                {
                    string language = scene.ReadingLanguage ?? "en";
                    document = builder.AddStructureElement(new("Document") { Language = language }, null, token);
                    builder.SetStructureDocumentLanguage(language, token);
                }
                var section = builder.AddStructureElement(new("Sect"), document, token);
                foreach (var item in semantic)
                {
                    var tag = item.Reading!;
                    if (tag.Role == "Table") RegisterTable(model, item, section, page);
                    else reading.Add(item, builder.AddStructureElement(new(tag.Role) { AlternateDescription = tag.Alt }, section, token));
                }
            }
            if (printBoxes || proofBoxes is not null)
            {
                var trim = new PdfPageBox((double)left, (double)bottom,
                    (double)(left + model.Width), (double)(bottom + model.Height));
                var bleedBox = new PdfPageBox(allowance, allowance, (double)(left + model.Width + bleed.Right),
                    (double)(bottom + model.Height + bleed.Top));
                if (printBoxes) builder.SetPagePrintBoxes(index, trim, bleedBox, token);
                proofBoxes?.Add(new ScenePrintBoxes(trim, bleedBox, new PdfPageBox(0, 0, width, height)));
            }

            if (printBoxes)
            {
                page.SaveGraphicsState(token);
                page.Transform(1, 0, 0, 1, left, bottom, token);
                TraceBleed(page, model, bleed);
                page.Clip(PdfFillRule.Nonzero, token);
                page.EndPath(token);
            }
            var context = new PageContext(scene.FirstPageNumber + index,
                scene.FirstPageNumber + scene.Pages.Count - 1, scene.Pages.Count, scene.Title, model.Name,
                index, sections[index]);
            if (model.BackgroundColor is { } background)
            {
                var color = colors.Resolve(background);
                page.BeginArtifact(token);
                page.SaveGraphicsState(token);
                page.SetFillRgb(color[0], color[1], color[2], token);
                TraceBleed(page, model, bleed);
                page.Fill(PdfFillRule.Nonzero, token);
                page.RestoreGraphicsState(token);
                page.EndArtifact(token);
            }
            DrawPage(model, page, context);
            if (printBoxes) page.RestoreGraphicsState(token);
            if (cropMarks)
                DrawCropMarks(page, left, bottom, left + model.Width, bottom + model.Height, bleed);
        }

        void TraceBleed(PdfPageBuilder page, ScenePage model, SceneInsets bleed)
        {
            page.MoveTo(-bleed.Left, -bleed.Bottom, token);
            page.LineTo(model.Width + bleed.Right, -bleed.Bottom, token);
            page.LineTo(model.Width + bleed.Right, model.Height + bleed.Top, token);
            page.LineTo(-bleed.Left, model.Height + bleed.Top, token);
            page.ClosePath(token);
        }

        PdfShading GradientShading(decimal[] values, int stride, PdfPageBox bounds, bool gray = false)
        {
            var stops = new PdfGradientStop[(values.Length - 8) / stride];
            for (int index = 0; index < stops.Length; index++)
            {
                int at = 8 + stride * index;
                ReadOnlyMemory<decimal> components;
                if (gray)
                    components = values.AsMemory(at + 4, 1);
                else if (colors.TryGet(values, at + 1, out var replacement))
                    components = replacement;
                else
                    components = values.AsMemory(at + 1, 3);
                stops[index] = new PdfGradientStop(values[at], components);
            }
            return builder.AddAxialGradient(new PdfShadingOptions
            {
                Bounds = bounds,
                ColorSpace = gray ? PdfPatternColorSpace.DeviceGray : PdfPatternColorSpace.DeviceRgb
            }, values.AsMemory(4, 4), stops, new PdfGradientOptions { ExtendStart = true, ExtendEnd = true }, token);
        }

        void DrawPage(ScenePage model, PdfPageBuilder page, PageContext context)
        {
            var master = scene.Masters.Find(candidate => candidate.Id == model.MasterId);
            if (master is null)
            {
                foreach (var item in model.Items)
                    DrawItem(item, model.Height, page, context);
                return;
            }

            foreach (var item in model.Items.Where(item => item.Kind == "paper"))
                DrawItem(item, model.Height, page, context);
            DrawMaster(master, model, page, context, under: true);
            foreach (var item in model.Items.Where(item => item.Kind != "paper"))
                DrawItem(item, model.Height, page, context);
            DrawMaster(master, model, page, context, under: false);
        }

        void DrawCropMarks(PdfPageBuilder page, decimal left, decimal bottom, decimal right, decimal top, SceneInsets bleed)
        {
            const decimal length = 9, thickness = .35m, gap = 3;
            page.SetFillRgb(0, 0, 0, token);
            foreach (var y in new[] { bottom, top })
            {
                Mark(left - bleed.Left - gap - length, y - thickness / 2, length, thickness);
                Mark(right + bleed.Right + gap, y - thickness / 2, length, thickness);
            }
            foreach (var x in new[] { left, right })
            {
                Mark(x - thickness / 2, bottom - bleed.Bottom - gap - length, thickness, length);
                Mark(x - thickness / 2, top + bleed.Top + gap, thickness, length);
            }

            void Mark(decimal x, decimal y, decimal width, decimal height)
            {
                page.MoveTo(x, y, token);
                page.LineTo(x + width, y, token);
                page.LineTo(x + width, y + height, token);
                page.LineTo(x, y + height, token);
                page.ClosePath(token);
                page.Fill(PdfFillRule.Nonzero, token);
            }
        }

        void DrawMaster(SceneMaster master, ScenePage model, PdfPageBuilder page, PageContext context, bool under)
        {
            var items = master.Items.Where(item => !item.Hidden && (item.MasterLayer == "under") == under).ToArray();
            if (items.Length == 0)
                return;
            var scale = Math.Min((decimal)model.Width / master.Width, (decimal)model.Height / master.Height);
            var width = master.Width * scale;
            var height = master.Height * scale;
            var x = Q((model.Width - width) / 2);
            var y = Q((model.Height - height) / 2);
            page.SaveGraphicsState(token);
            page.MoveTo(x, y, token);
            page.LineTo(Q(x + width), y, token);
            page.LineTo(Q(x + width), Q(y + height), token);
            page.LineTo(x, Q(y + height), token);
            page.ClosePath(token);
            page.Clip(PdfFillRule.Nonzero, token);
            page.EndPath(token);
            page.Transform(Q(scale), 0, 0, Q(scale), x, y, token);
            foreach (var item in items)
                DrawItem(item, master.Height, page, context);
            page.RestoreGraphicsState(token);
        }

        void DrawItem(SceneItem item, int height, PdfPageBuilder page, PageContext context)
        {
            if (item.Hidden)
                return;

            bool tagged = reading.TryGetValue(item, out var element);
            bool artifact = artifacts.Contains(item);
            bool split = cellReading.TryGetValue(item, out var cells);
            PdfStructureElement? activeCell = null;
            if (tagged && !split) page.BeginStructure(element!, token);
            else if (artifact) page.BeginArtifact(token);

            var sourceHeight = item.SourceHeight ?? height;
            bool transformed = sourceHeight != height || item.X != 0 || item.Y != 0 || item.ScaleX != 1 || item.ScaleY != 1
                || item.Rotation != 0 || item.Basis is not null;
            if (transformed)
            {
                var radians = (double)item.Rotation * Math.PI / 180;
                var cos = (decimal)Math.Cos(radians);
                var sin = (decimal)Math.Sin(radians);
                page.SaveGraphicsState(token);
                if (sourceHeight != height)
                {
                    page.Transform(1, 0, 0, 1, 0, height - sourceHeight, token);
                    height = sourceHeight;
                }
                ApplyTransform(cos * item.ScaleX, sin * item.ScaleX, -sin * item.ScaleY, cos * item.ScaleY, item.X, item.Y);
                if (item.Basis is { } m)
                    ApplyTransform(m[0], m[1], m[2], m[3], m[4], m[5]);
            }

            if (item.Shadow is { Opacity: > 0 })
            {
                var raster = item.ShadowRaster ?? throw new ArgumentException("Prepare drop shadows in the editor before exporting.");
                var payload = shadowPayloads[raster];
                if (!shadows.TryGetValue(payload, out var shadowImage))
                {
                    using var input = new MemoryStream(payload, writable: false);
                    shadowImage = builder.AddPng(input, ShadowImageOptions, token);
                    shadows.Add(payload, shadowImage);
                }
                page.SaveGraphicsState(token);
                page.SetTransparency(new PdfTransparencyOptions { NonstrokingAlpha = 1 }, token);
                page.DrawImage(shadowImage, raster.X, height - raster.Y - raster.Height, raster.Width, raster.Height, token);
                page.RestoreGraphicsState(token);
            }

            for (int commandIndex = 0; commandIndex < item.Commands.Count; commandIndex++)
            {
                var command = item.Commands[commandIndex];
                if (split)
                {
                    var next = cells!.GetValueOrDefault(commandIndex, element);
                    if (!ReferenceEquals(activeCell, next))
                    {
                        if (activeCell is not null) page.EndStructure(token);
                        if (next is not null) page.BeginStructure(next, token);
                        activeCell = next;
                    }
                }
                var v = command.Values;
                switch (command.Op)
                {
                    case "rgb":
                        var fill = colors.TryGet(v, 0, out var replacementFill) ? replacementFill : v;
                        page.SetFillRgb(fill[0], fill[1], fill[2], token);
                        break;
                    case "stroke-rgb":
                        var stroke = colors.TryGet(v, 0, out var replacementStroke) ? replacementStroke : v;
                        page.SetStrokeRgb(stroke[0], stroke[1], stroke[2], token);
                        break;
                    case "stroke-style":
                        page.SetLineWidth(v[0], token);
                        page.SetTransparency(new PdfTransparencyOptions { StrokingAlpha = v[1] }, token);
                        page.SetLineCap((PdfLineCap)(int)v[2], token);
                        page.SetLineJoin((PdfLineJoin)(int)v[3], token);
                        if (v[4] == 0 && v[5] == 0) page.SetLineDash([], cancellationToken: token);
                        else page.SetLineDash([v[4], v[5]], cancellationToken: token);
                        break;
                    case "move": page.MoveTo(v[0], v[1], token); break;
                    case "line": page.LineTo(v[0], v[1], token); break;
                    case "curve": page.CurveTo(v[0], v[1], v[2], v[3], v[4], v[5], token); break;
                    case "close": page.ClosePath(token); break;
                    case "fill": page.Fill(PdfFillRule.Nonzero, token); break;
                    case "gradient-fill":
                        if (!gradients.TryGetValue(command, out var shading))
                        {
                            shading = GradientShading(v, 4, GradientBounds(v));
                            gradients.Add(command, shading);
                        }
                        page.Clip(PdfFillRule.Nonzero, token);
                        page.EndPath(token);
                        page.PaintShading(shading, token);
                        break;
                    case "gradient-alpha-fill":
                        if (!maskedGradients.TryGetValue(command, out var gradientGroup))
                        {
                            var bounds = GradientBounds(v);
                            var maskSource = builder.BeginTransparencyGroup(new PdfTransparencyGroupOptions
                            {
                                Bounds = bounds,
                                BlendingColorSpace = PdfBlendingColorSpace.DeviceGray
                            }, token);
                            maskSource.PaintShading(GradientShading(v, 5, bounds, gray: true), token);
                            var mask = builder.AddSoftMask(maskSource.Complete(token),
                                new PdfSoftMaskOptions { Kind = PdfSoftMaskKind.Luminosity }, token);
                            var colorSource = builder.BeginTransparencyGroup(new PdfTransparencyGroupOptions
                            {
                                Bounds = bounds
                            }, token);
                            colorSource.SetTransparency(new PdfTransparencyOptions { SoftMask = mask }, token);
                            colorSource.PaintShading(GradientShading(v, 5, bounds), token);
                            gradientGroup = colorSource.Complete(token);
                            maskedGradients.Add(command, gradientGroup);
                        }

                        page.Clip(PdfFillRule.Nonzero, token);
                        page.EndPath(token);
                        page.DrawTransparencyGroup(gradientGroup, 1, 0, 0, 1, 0, 0, token);
                        break;
                    case "stroke": page.Stroke(token); break;
                    case "clip": page.Clip(PdfFillRule.Nonzero, token); break;
                    case "end": page.EndPath(token); break;
                    case "push": page.SaveGraphicsState(token); break;
                    case "pop": page.RestoreGraphicsState(token); break;
                    case "alpha":
                        page.SetTransparency(new PdfTransparencyOptions { NonstrokingAlpha = v[0] }, token);
                        break;
                    case "matrix": page.Transform(v[0], v[1], v[2], v[3], v[4], v[5], token); break;
                    case "text":
                        var content = item.PageField is { } field ? context.Resolve(field) : command.Text!;
                        if (content.Length > 0)
                        {
                            var index = (int)v[0];
                            var font = fonts[index];
                            var x = v[1];
                            if (content.Any(c => c > '~'))
                            {
                                var unicode = item.PageField is not null ? FieldFont(index, content) : UnicodeFont(index);
                                if (unicode is null)
                                    throw new ArgumentException("The selected font cannot embed this Unicode text.");
                                using var run = builder.ShapeText(unicode, content, ReportText.Shaping, token);
                                if (item.PageField is { Alignment: "center" or "right" } aligned)
                                {
                                    var advance = builder.MeasureShapedText(run, v[3], token).Advance;
                                    x = Q(x - (aligned.Alignment == "center" ? advance / 2 : advance));
                                }
                                page.DrawShapedText(run, x, v[2], v[3], token);
                                break;
                            }
                            if (item.PageField is { Alignment: "center" or "right" } positioned)
                            {
                                var advance = builder.MeasureText(font, content, v[3], token).Advance;
                                x = Q(x - (positioned.Alignment == "center" ? advance / 2 : advance));
                            }
                            page.DrawText(font, content, x, v[2], v[3], token);
                        }
                        break;
                    case "image":
                        var name = command.Text!;
                        if (!photos.TryGetValue(name, out var image))
                        {
                            if (scene.Images.TryGetValue(name, out var data))
                            {
                                var bytes = Convert.FromBase64String(data);
                                using var input = new MemoryStream(bytes, writable: false);
                                if (bytes.AsSpan().StartsWith(PngSignature))
                                {
                                    image = builder.AddPng(input, ImportedPngOptions, token);
                                    hasImportedPng = true;
                                }
                                else
                                {
                                    image = builder.AddJpeg(input, cancellationToken: token);
                                }
                            }
                            else
                            {
                                using var input = File.OpenRead(Path.Combine(assets, name + ".jpg"));
                                image = builder.AddJpeg(input, cancellationToken: token);
                            }
                            photos.Add(name, image);
                        }
                        page.DrawImage(image, v[0], v[1], v[2], v[3], token);
                        break;
                }
            }

            if (item.GraphicId is { } id)
            {
                var graphic = graphics[id];
                page.SaveGraphicsState(token);
                if (graphic.Height != height) page.Transform(1, 0, 0, 1, 0, height - graphic.Height, token);
                foreach (var part in graphic.Items)
                    DrawItem(part, graphic.Height, page, context);
                page.RestoreGraphicsState(token);
            }

            if (item.Children is { } children)
                foreach (var child in children)
                    DrawItem(child, height, page, context);

            if (transformed)
                page.RestoreGraphicsState(token);
            if (activeCell is not null || (tagged && !split)) page.EndStructure(token);
            else if (artifact) page.EndArtifact(token);

            void ApplyTransform(decimal a, decimal b, decimal c, decimal d, decimal e, decimal f) =>
                page.Transform(Q(a), Q(-b), Q(-c), Q(d), Q(e + c * height), Q(height - d * height - f), token);
        }

        void RegisterTable(ScenePage model, SceneItem table, PdfStructureElement section, PdfPageBuilder page)
        {
            if (table.TableReading is not { Count: > 0 } rows)
            {
                if (table.Commands.Any(command => command.Op == "text"))
                    throw new ArgumentException("The table is missing its reading cells.");
                return;
            }
            int number = ++tableNumber;
            var node = builder.AddStructureElement(new("Table"), section, token);
            var columnHeaders = new Dictionary<int, ReadOnlyMemory<byte>>();
            for (int rowIndex = 0; rowIndex < rows.Count; rowIndex++)
            {
                var row = builder.AddStructureElement(new("TR"), node, token);
                ReadOnlyMemory<byte>? rowHeader = null;
                int column = 0;
                foreach (var cell in rows[rowIndex])
                {
                    int span = cell.Span ?? 1;
                    var scope = cell.Scope switch
                    {
                        "Column" => PdfStructureAttributeTableScope.Column,
                        "Row" => PdfStructureAttributeTableScope.Row,
                        _ => (PdfStructureAttributeTableScope?)null
                    };
                    ReadOnlyMemory<byte>? id = null;
                    if (scope is not null)
                    {
                        id = Encoding.ASCII.GetBytes(FormattableString.Invariant($"t{number}-r{rowIndex}-c{column}"));
                        if (scope == PdfStructureAttributeTableScope.Row) rowHeader = id;
                        else for (int offset = 0; offset < span; offset++) columnHeaders[column + offset] = id.Value;
                    }
                    var headers = new List<ReadOnlyMemory<byte>>(span + 1);
                    if (scope is null)
                    {
                        if (rowHeader is { } header) headers.Add(header);
                        for (int offset = 0; offset < span; offset++)
                            if (columnHeaders.TryGetValue(column + offset, out var columnHeader) && !headers.Contains(columnHeader))
                                headers.Add(columnHeader);
                    }
                    var element = builder.AddStructureElement(new(scope is null ? "TD" : "TH")
                    {
                        TableScope = scope, ElementId = id, ColumnSpan = cell.Span,
                        TableHeaders = headers.Count > 0 ? headers : null,
                        ActualText = cell.Label, AlternateDescription = cell.Label
                    }, row, token);
                    if (cell.Commands.Count > 0)
                    {
                        var source = cell.SourceLayer is null ? table : model.Items.FirstOrDefault(item =>
                            item.Id == cell.SourceLayer && item.LeafSpecimen is not null && !item.Hidden && item.Reading?.Role != "Artifact");
                        if (source is null) throw new ArgumentException("A table header refers to a missing specimen.");
                        if (!cellReading.TryGetValue(source, out var sourceCells))
                            cellReading[source] = sourceCells = new Dictionary<int, PdfStructureElement>();
                        foreach (int index in cell.Commands)
                        {
                            if (index < 0 || index >= source.Commands.Count || source.Commands[index].Op != "text"
                                || (cell.SourceLayer is not null && index != source.Commands.FindLastIndex(command => command.Op == "text"))
                                || !sourceCells.TryAdd(index, element))
                                throw new ArgumentException("Invalid or overlapping table text associations.");
                        }
                    }
                    else
                    {
                        // Associate empty cells and text-only headers with this page without drawing ink.
                        page.BeginStructure(element, token);
                        page.EndStructure(token);
                    }
                    column += span;
                }
            }
            var associated = cellReading.GetValueOrDefault(table);
            for (int index = 0; index < table.Commands.Count; index++)
                if (table.Commands[index] is { Op: "text", Text.Length: > 0 } && associated?.ContainsKey(index) != true)
                    throw new ArgumentException("Table text is missing from the reading cells.");
        }

        PdfFont? UnicodeFont(int index)
        {
            if (unicodeFonts.TryGetValue(index, out var font)) return font;
            using Stream source = index < fontFiles.Length
                ? File.OpenRead(Path.Combine(assets, "fonts", fontFiles[index]))
                : FontMetrics.OpenImported(scene.Fonts[index - fontFiles.Length]);
            try { font = builder.EmbedOpenTypeFont(source, cancellationToken: token); }
            catch (PdfException error) when (error.Code is "UnsupportedFeature" or "MalformedInput") { font = null; }
            unicodeFonts.Add(index, font);
            return font;
        }

        PdfFont? FieldFont(int primary, string value)
        {
            var scalars = value.Select(glyph => (int)glyph).Distinct().ToArray();
            foreach (var index in Enumerable.Range(0, fonts.Length).Prepend(primary).Distinct())
            {
                if (UnicodeFont(index) is { } font &&
                    builder.MeasureUnicodeGlyphs(font, scalars, token).All(width => width.HasValue))
                    return font;
            }
            return null;
        }

        SceneNavigation.Apply(builder, scene, token);
        using var output = new MemoryStream();
        await builder.SaveAsync(output, new PdfSaveOptions
        {
            LeaveOpen = true,
            ImageCompression = hasImportedPng || shadows.Count > 0 ? PdfContentCompression.Flate : PdfContentCompression.None
        }, token);
        return output.ToArray();
    }

    private static long InspectPngPixels(ReadOnlySpan<byte> bytes, PdfPngOptions options, string description)
    {
        if (bytes.Length < 24 || !bytes.StartsWith(PngSignature)
            || BinaryPrimitives.ReadUInt32BigEndian(bytes[8..]) != 13 || !bytes.Slice(12, 4).SequenceEqual("IHDR"u8))
            throw new ArgumentException($"Invalid {description} header.");
        long width = BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]);
        long height = BinaryPrimitives.ReadUInt32BigEndian(bytes[20..]);
        if (width == 0 || height == 0 || width > options.MaxDimension
            || height > options.MaxDimension || width * height > options.MaxPixels)
            throw new ArgumentException($"The {description} exceeds the image dimensions or pixel budget.");
        return width * height;
    }

    private static decimal Q(decimal value) => decimal.Round(value, 6);

    private static IEnumerable<SceneItem> ReadingLayers(IEnumerable<SceneItem> items)
    {
        foreach (var item in items)
        {
            if (item.Hidden) continue;
            if (item.Reading is not null) yield return item;
            else if (item.Children is { } children)
            {
                foreach (var child in ReadingLayers(children)) yield return child;
            }
        }
    }

    private static long Validate(ReportScene scene, int fonts, string[] photos,
        Dictionary<SceneShadowRaster, byte[]> shadowPayloads)
    {
        long pngPixels = 0;
        if (scene.Pages is null || scene.Pages.Count is < 1 or > 30)
            throw new ArgumentException("A report must contain between 1 and 30 pages.");
        if (scene.Images is null || scene.Images.Count > 12)
            throw new ArgumentException("A project supports up to 12 imported photos.");
        long imageCharacters = 0;
        foreach (var (id, data) in scene.Images)
        {
            if (!id.StartsWith("upload-", StringComparison.Ordinal) || !Guid.TryParseExact(id[7..], "D", out _)
                || data is null || data.Length > 2_000_000 || (imageCharacters += data.Length) > 7_000_000)
                throw new ArgumentException("Invalid imported image or image limit exceeded.");
            try
            {
                byte[] bytes = Convert.FromBase64String(data);
                bool jpeg = bytes.Length >= 4 && bytes[0] == 0xFF && bytes[1] == 0xD8;
                if (!jpeg)
                {
                    if (!bytes.AsSpan().StartsWith(PngSignature))
                        throw new ArgumentException("Imported images must be JPEG or PNG.");
                    pngPixels += InspectPngPixels(bytes, ImportedPngOptions, "imported PNG");
                }
            }
            catch (FormatException)
            {
                throw new ArgumentException("Invalid imported image data.");
            }
        }
        if (scene.FirstPageNumber is < 1 or > 9999 || scene.Masters is null || scene.Masters.Count > 24)
            throw new ArgumentException("Invalid page numbering or master page limit exceeded.");
        if (scene.ReadingLanguage is { } language && (language.Length > 63 || language.Split('-').Any(part =>
            part.Length is < 1 or > 8 || !part.All(char.IsAsciiLetterOrDigit))))
            throw new ArgumentException("Enter a reading language such as en or en-GB.");
        int commands = 0, links = 0, visited = 0, shadowCharacters = 0;
        var decodedShadows = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var graphics = new Dictionary<string, SceneGraphic>(StringComparer.Ordinal);
        if (scene.Graphics is null || scene.Graphics.Count > 24)
            throw new ArgumentException("A report supports up to 24 reusable graphics.");
        foreach (var graphic in scene.Graphics)
        {
            if (graphic is null || !Guid.TryParseExact(graphic.Id, "D", out _) || !graphics.TryAdd(graphic.Id, graphic)
                || graphic.Width is < 72 or > 2880 || graphic.Height is < 72 or > 2880
                || graphic.Items is not { Count: > 0 } || string.IsNullOrWhiteSpace(graphic.Name) || graphic.Name.Length > 60)
                throw new ArgumentException("Invalid reusable graphic.");
        }

        var graphicPath = new HashSet<string>(StringComparer.Ordinal);
        foreach (var graphic in scene.Graphics)
        {
            graphicPath.Add(graphic.Id);
            foreach (var item in graphic.Items) ValidateItem(item, 0);
            graphicPath.Remove(graphic.Id);
        }

        var masterCommands = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var master in scene.Masters)
        {
            if (master is null || !Guid.TryParseExact(master.Id, "D", out _) || !masterCommands.TryAdd(master.Id, 0)
                || master.Width is < 72 or > 2880 || master.Height is < 72 or > 2880 || master.Items is null)
                throw new ArgumentException("Invalid master page.");
            int start = commands;
            foreach (var item in master.Items)
                ValidateItem(item, 0);
            masterCommands[master.Id] = commands - start;
        }

        var pageIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var page in scene.Pages)
        {
            if (page is null || page.Width is < 72 or > 2880 || page.Height is < 72 or > 2880 || page.Items is null)
                throw new ArgumentException("Invalid page geometry.");
            if (page.Id is { } id && (!Guid.TryParseExact(id, "D", out _) || !pageIds.Add(id))
                || page.Bookmark is < 1 or > 3)
                throw new ArgumentException("Invalid page navigation metadata.");
            if (page.Layout is { } layout &&
                (!ValidInsets(layout.Margins, page.Width - 24, page.Height - 24, 2880)
                    || !ValidInsets(layout.Bleed, 144, 144, 72)))
                throw new ArgumentException("Invalid page margins or bleed.");
            if (page.BackgroundColor is { } background && !ScenePaintColors.TryParse(background, out _))
                throw new ArgumentException("Invalid background color.");
            if (page.MasterId is { } masterId)
            {
                if (!masterCommands.TryGetValue(masterId, out int count))
                    throw new ArgumentException("A page refers to a missing master.");
                commands += count;
            }
            foreach (var item in page.Items)
                ValidateItem(item, 0);
        }

        if (commands > 180_000)
            throw new ArgumentException("Drawing limit exceeded.");
        return pngPixels;

        void ValidateItem(SceneItem item, int nesting)
        {
            if (nesting > 12 || ++visited > 180_000)
                throw new ArgumentException("The report exceeds the drawing or group nesting limit.");
            if (item is null || item.Commands is null || !InRange(item.X, -10_000, 10_000)
                    || !InRange(item.Y, -10_000, 10_000) || !InRange(item.ScaleX, 0.01m, 100)
                    || !InRange(item.ScaleY, 0.01m, 100) || !InRange(item.Rotation, -360, 360)
                    || (item.Basis is { } basis && (basis.Length != 6 || basis.Any(v => !InRange(v, -1_000_000, 1_000_000)))))
                throw new ArgumentException("Invalid object transform.");
            if (item.Reading is { } tag && (tag.Order is < 1 or > 4096
                || tag.Role is not ("P" or "H1" or "H2" or "H3" or "Caption" or "Figure" or "Table" or "Artifact")
                || (tag.Role == "Figure" ? string.IsNullOrWhiteSpace(tag.Alt) || tag.Alt.Length > 500 : tag.Alt is not null)))
                throw new ArgumentException("Invalid reading role or missing figure description.");
            if (item.Reading?.Role == "Table" && (item.Kind != "table" || item.TableReading is { } rows
                && (rows.Count > 1000 || rows.Any(row => row is null || row.Count is < 1 or > 12
                    || row.Any(cell => cell is null || cell.Scope is not (null or "Row" or "Column")
                        || cell.Span is < 1 or > 12 || cell.Commands is null || cell.Commands.Count > 300
                        || (cell.SourceLayer is not null && (cell.Scope != "Column" || cell.Commands.Count != 1))
                        || (cell.Label is not null && (cell.Scope != "Column" || cell.Label.Length > 300 || cell.Commands.Count != 0)))
                    || row.Sum(cell => cell.Span ?? 1) > 12))))
                throw new ArgumentException("Invalid table reading cells.");

            if (item.Shadow is { } shadow && (item.Kind is not ("shape" or "vector" or "image")
                || item.Children is { Count: > 0 } || item.GraphicId is not null
                || Math.Abs(shadow.X) > 96 || Math.Abs(shadow.Y) > 96 || shadow.Blur is < 0 or > 36
                || shadow.Opacity is < 0 or > 1 || shadow.Color is not { Length: 7 } color
                || color[0] != '#' || !color.Skip(1).All(Uri.IsHexDigit)))
                throw new ArgumentException("Invalid drop shadow.");

            if (item.ShadowRaster is { } raster && !shadowPayloads.ContainsKey(raster))
            {
                if (item.Shadow is not { Opacity: > 0 } || !InRange(raster.X, -2_000_000, 2_000_000)
                    || !InRange(raster.Y, -2_000_000, 2_000_000) || raster.Width is <= 0 or > 4_000_000
                    || raster.Height is <= 0 or > 4_000_000 || raster.Data is not { Length: > 0 and <= 1_500_000 }
                    || shadowPayloads.Count >= 32 || (shadowCharacters += raster.Data.Length) > 3_000_000)
                    throw new ArgumentException("Invalid drop shadow image or shadow limit exceeded.");

                if (!decodedShadows.TryGetValue(raster.Data, out var data))
                {
                    try
                    {
                        data = Convert.FromBase64String(raster.Data);
                    }
                    catch (FormatException error)
                    {
                        throw new ArgumentException("Invalid shadow image data.", error);
                    }

                    pngPixels += InspectPngPixels(data, ShadowImageOptions, "shadow PNG");
                    decodedShadows.Add(raster.Data, data);
                }
                shadowPayloads.Add(raster, data);
            }

            if (item.SourceHeight is < 72 or > 2880)
                throw new ArgumentException("Invalid graphic drawing origin.");
            if (graphicPath.Count > 0 && (item.TableFrame is not null || item.TextBlock?.Thread is not null
                || item.TextBlock?.Binding is not null || item.Figure?.Linked == true || item.Figure?.DispatchId is not null
                || item.Chart?.DispatchSource is not null || item.DispatchTotalSource is not null || item.ReserveStudy is not null
                || item.LeafSpecimen is not null
                || item.Kind == "paper"))
                throw new ArgumentException("A reusable graphic contains an object tied to its original page.");
            if (item.GraphicId is { } id)
            {
                if (!graphics.TryGetValue(id, out var graphic) || item.Commands.Count != 0
                    || item.Children is { Count: > 0 } || !graphicPath.Add(id))
                    throw new ArgumentException("Invalid or cyclic reusable graphic reference.");
                foreach (var part in graphic.Items) ValidateItem(part, nesting + 1);
                graphicPath.Remove(id);
            }

            if (item.Link is { } link && (++links > 512 || !InRange(link.X, -10_000, 10_000)
                || !InRange(link.Y, -10_000, 10_000) || link.Width is <= 0 or > 10_000
                || link.Height is <= 0 or > 10_000 || (link.Target is { } target && !Guid.TryParseExact(target, "D", out _))))
                throw new ArgumentException("Invalid page link or link limit exceeded.");

            if (item.MasterLayer is not (null or "under" or "over"))
                throw new ArgumentException("Invalid master object placement.");
            if (item.PageField is { } field && (field.Kind is not ("number" or "folio" or "count" or "title" or "page-name"
                or "chapter-title" or "section-title" or "section-folio")
                || field.Alignment is not ("left" or "center" or "right") || !ValidAffix(field.Prefix) || !ValidAffix(field.Suffix)
                || item.Commands.Count(command => command?.Op == "text") != 1))
                throw new ArgumentException("Invalid page field.");
            int depth = 0;
            foreach (var command in item.Commands)
            {
                if (++commands > 180_000 || command?.Op is null || command.Values is null
                    || (command.Op switch
                    {
                        "gradient-fill" => !ValidGradient(command.Values, 4),
                        "gradient-alpha-fill" => depth == 0 || !ValidGradient(command.Values, 5),
                        _ => !Arity.TryGetValue(command.Op, out int count) || command.Values.Length != count
                    })
                    || command.Values.Any(v => !InRange(v, -1_000_000, 1_000_000)))
                    throw new ArgumentException("Invalid drawing command or drawing limit exceeded.");
                switch (command.Op)
                {
                    case "push" when ++depth > 32:
                    case "pop" when --depth < 0:
                        throw new ArgumentException("Unbalanced drawing state.");
                    case "rgb" or "stroke-rgb" or "alpha" when command.Values.Any(v => !InRange(v, 0, 1)):
                        throw new ArgumentException("Invalid color or opacity.");
                    case "stroke-style" when depth == 0 || !ValidStrokeStyle(command.Values):
                        throw new ArgumentException("Invalid stroke style.");
                    case "image" when command.Text is null || (!photos.Contains(command.Text, StringComparer.Ordinal)
                        && !scene.Images.ContainsKey(command.Text)):
                        throw new ArgumentException("Unknown image asset.");
                    case "text" when command.Text is null || command.Text.Length > 2000
                        || command.Text.Any(c => !ReportText.IsPrintable(c)) || !InRange(command.Values[0], 0, fonts - 1)
                        || decimal.Truncate(command.Values[0]) != command.Values[0]
                        || !InRange(command.Values[3], 1, 500):
                        throw new ArgumentException("Text must use a supported font, size and publication character.");
                }
            }
            if (depth != 0)
                throw new ArgumentException("Unbalanced drawing state.");
            if (item.Children is { } children)
                foreach (var child in children)
                    ValidateItem(child, nesting + 1);
        }
    }

    private static bool ValidInsets(SceneInsets? insets, decimal horizontal, decimal vertical, decimal edge) =>
        insets is null || (InRange(insets.Top, 0, edge) && InRange(insets.Right, 0, edge)
            && InRange(insets.Bottom, 0, edge) && InRange(insets.Left, 0, edge)
            && insets.Left + insets.Right <= horizontal && insets.Top + insets.Bottom <= vertical
            && new[] { insets.Top, insets.Right, insets.Bottom, insets.Left }.All(value => Q(value) == value));

    private static PdfPageBox GradientBounds(decimal[] values) =>
        new((double)values[0], (double)values[1], (double)values[2], (double)values[3]);

    private static bool ValidStrokeStyle(decimal[] values) =>
        InRange(values[0], .25m, 72) && InRange(values[1], 0, 1)
        && values[2] is 0 or 1 or 2 && values[3] is 0 or 1 or 2
        && InRange(values[4], 0, 288) && InRange(values[5], 0, 288)
        && (values[4] == 0) == (values[5] == 0);

    private static bool ValidGradient(decimal[] values, int stride)
    {
        if (values.Length < 8 + 2 * stride || values.Length > 8 + 8 * stride
            || (values.Length - 8) % stride != 0 || values[0] >= values[2] || values[1] >= values[3]
            || (values[4] == values[6] && values[5] == values[7])
            || values[8] != 0 || values[^stride] != 1)
            return false;
        decimal previous = -1;
        for (int index = 8; index < values.Length; index += stride)
        {
            if (values[index] <= previous)
                return false;
            for (int component = 0; component < stride; component++)
                if (!InRange(values[index + component], 0, 1))
                    return false;
            previous = values[index];
        }
        return true;
    }

    private static bool ValidAffix(string? text) =>
        text is { Length: <= 80 } && text.All(c => ReportText.IsPrintable(c));

    private static PageSection?[] PageSections(IReadOnlyList<ScenePage> pages)
    {
        var bookmarks = SceneNavigation.PageBookmarks(pages).ToArray();
        var sections = new PageSection?[pages.Count];
        string chapter = "";
        for (int index = 0; index < bookmarks.Length; index++)
        {
            var (start, level, title) = bookmarks[index];
            if (level == 1) chapter = title;
            int end = index + 1 < bookmarks.Length ? bookmarks[index + 1].Index : pages.Count;
            Array.Fill(sections, new PageSection(title, chapter, start, end - start), start, end - start);
        }
        return sections;
    }

    private sealed record PageSection(string Title, string Chapter, int Start, int Length);

    private sealed record PageContext(int Number, int Last, int Count, string Title, string Name, int Index, PageSection? Section)
    {
        internal string Resolve(ScenePageField field)
        {
            string value = field.Kind switch
            {
                "number" => Number.ToString(CultureInfo.InvariantCulture),
                "folio" => FormattableString.Invariant($"{Number} of {Last}"),
                "count" => Count.ToString(CultureInfo.InvariantCulture),
                "title" => Title,
                "chapter-title" => Section?.Chapter ?? "",
                "section-title" => Section?.Title ?? "",
                "section-folio" => Section is { } section
                    ? FormattableString.Invariant($"{Index - section.Start + 1} of {section.Length}") : "",
                _ => Name
            };
            if (value.Length == 0 && field.Kind is ("chapter-title" or "section-title" or "section-folio"))
                return "";
            var content = new StringBuilder();
            foreach (var glyph in (value ?? "").Normalize().EnumerateRunes())
            {
                content.Append(ReportText.IsPrintable(glyph.Value) ? (char)glyph.Value : '?');
                if (content.Length == 120)
                    break;
            }
            return field.Prefix + content + field.Suffix;
        }
    }

    private static bool InRange(decimal value, decimal min, decimal max) => value >= min && value <= max;
}

internal sealed record ScenePrintBoxes(PdfPageBox Trim, PdfPageBox Bleed, PdfPageBox Sheet);
