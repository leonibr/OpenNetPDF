namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private void PopulateAsyncImageInventory(BlankAsyncWriter writer, SavedImage[] images, int firstObject)
    {
        var use = usedImages;
        try
        {
            for (var slot = 0; slot < images.Length; slot++)
            {
                while (use is { Id: 0 }) { writer.ChargeGeometry(1); use = use.Next; }
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                if (use is null || use.Id != slot + 1 || !ReferenceEquals(use.Image.Owner, this)) throw Unsupported("SaveAsync");
                images[slot] = new SavedImage(use, firstObject); firstObject = checked(firstObject + use.Image.ObjectCount); use = use.Next;
            }
            while (use is { Id: 0 }) { writer.ChargeGeometry(1); use = use.Next; }
        if (use is not null) throw Unsupported("SaveAsync");
        }
        finally { use = null; images = null!; writer = null!; }
    }
    private void ValidateAsyncImageMembership(BlankAsyncWriter writer, SavedFont[] fonts, int[] fontEpochs,
        long[] fontTotals, SavedImage[] images, int[] imageEpochs, long[] imageTotals, int savedPages)
    {
        var scopes = savedPages;
        for (var group = transparencyGroups; group is not null; group = group.Next)
        { writer.ChargeGeometry(1); if (group.Used) scopes++; }
        var groupScopes = scopes - savedPages;
        for (var pattern = patterns; pattern is not null; pattern = pattern.Next) { writer.ChargeGeometry(1); if (pattern.Used && pattern.Shading is null) scopes++; }
        for (var page = 0; page < scopes; page++)
        {
            DrawingSurface surface;
            if (page < savedPages) surface = pages[page];
            else if (page < savedPages + groupScopes)
            {
                var ordinal = page - savedPages; GroupRecording? selected = null;
                for (var group = transparencyGroups; group is not null; group = group.Next)
                { writer.ChargeGeometry(1); if (group.Used && ordinal-- == 0) { selected = group; break; } }
                surface = selected ?? throw new InvalidOperationException("Group scope inventory mismatch.");
            }
            else
            {
                var ordinal = page - savedPages - groupScopes; PatternDefinition? selected = null;
                for (var pattern = patterns; pattern is not null; pattern = pattern.Next)
                { writer.ChargeGeometry(1); if (pattern.Used && pattern.Shading is null && ordinal-- == 0) { selected = pattern; break; } }
                surface = selected ?? throw new InvalidOperationException("Pattern scope inventory mismatch.");
            }
            var epoch = checked(page + 1);
            var neededFonts = 0; var neededImages = 0; var commands = 0;
            for (var retained = surface.Images; retained is not null; retained = retained.Next)
            {
                writer.ChargeGeometry(1); if (retained.NativeOccurrences == 0 && !retained.PreserveUnused) continue;
                int id = retained.Use.Id;
                if (id < 1 || id > images.Length || !ReferenceEquals(retained.Use, images[id - 1].Use)) throw Unsupported("SaveAsync");
                if (imageEpochs[id - 1] != epoch) { imageEpochs[id - 1] = epoch; neededImages++; }
                imageTotals[id - 1] = 1;
            }
            if (surface.Content is { } content)
            {
                for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
                {
                    writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                    if (chunk.Count < 1 || chunk.Count > chunk.Commands.Length) throw Unsupported("SaveAsync");
                    for (var index = 0; index < chunk.Count; index++)
                    {
                        writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                        if (commands >= content.Count) throw Unsupported("SaveAsync");
                        commands++;
                        var command = chunk.Commands[index];
                        if (command.Paragraph is { } paragraph)
                        {
                            foreach (var use in paragraph.Uses)
                            {
                                writer.ChargeGeometry(1); var id = use.Id;
                                if (id < 1 || id > fonts.Length || !ReferenceEquals(use, fonts[id - 1].Use)) throw Unsupported("SaveAsync");
                                if (fontEpochs[id - 1] != epoch) { fontEpochs[id - 1] = epoch; neededFonts++; }
                                fontTotals[id - 1] = 1;
                            }
                        }
                        else if (command.Operator == VectorOperator.Text)
                        {
                            if (command.Text is not { } run || (run.Codes.Length == 0 && run.Shaped is null && run.EditShow is null)) throw Unsupported("SaveAsync");
                            var id = run.Use.Id;
                            if (id < 1 || id > fonts.Length || !ReferenceEquals(run.Use, fonts[id - 1].Use)) throw Unsupported("SaveAsync");
                            if (fontEpochs[id - 1] != epoch) { fontEpochs[id - 1] = epoch; neededFonts++; }
                            fontTotals[id - 1] = 1;
                        }
                        else if (command.Operator == VectorOperator.Image)
                        {
                            if (command.Image is not { } image) throw Unsupported("SaveAsync");
                            var id = image.Id;
                            if (id < 1 || id > images.Length || !ReferenceEquals(image, images[id - 1].Use)) throw Unsupported("SaveAsync");
                            if (imageEpochs[id - 1] != epoch) { imageEpochs[id - 1] = epoch; neededImages++; }
                            imageTotals[id - 1] = 1;
                        }
                        else if (command.Operator is not (VectorOperator.Move or VectorOperator.Line or VectorOperator.Close or
                            VectorOperator.Fill or VectorOperator.Curve or VectorOperator.Stroke or VectorOperator.SaveState or
                            VectorOperator.RestoreState or VectorOperator.Transform or VectorOperator.Clip or VectorOperator.End or VectorOperator.Transparency or VectorOperator.FillGray or VectorOperator.StrokeGray or VectorOperator.FillRgb or VectorOperator.StrokeRgb or VectorOperator.FillCmyk or VectorOperator.StrokeCmyk or VectorOperator.FillColor or VectorOperator.StrokeColor or VectorOperator.RenderingIntent or VectorOperator.Group or VectorOperator.FillPattern or VectorOperator.StrokePattern or VectorOperator.Shading or VectorOperator.OptionalBegin or VectorOperator.OptionalEnd or VectorOperator.ImageState or VectorOperator.StructureBegin or VectorOperator.StructureEnd or VectorOperator.ArtifactBegin or VectorOperator.ArtifactEnd or
                            VectorOperator.SvgWidth or VectorOperator.SvgCap or VectorOperator.SvgJoin or VectorOperator.SvgDash))
                            throw Unsupported("SaveAsync");
                    }
                }
                if (commands != content.Count) throw Unsupported("SaveAsync");
            }
            for (var stamp = (surface as Page)?.Stamps; stamp is not null; stamp = stamp.Next)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                // Flattened appearances own their copied Form/resource graph;
                // they are not direct text stamps with a Font or Paragraph.
                if (stamp.FlattenPaint is not null) continue;
                if (stamp.Paragraph is { } paragraph)
                {
                    foreach (var use in paragraph.Uses)
                    {
                        writer.ChargeGeometry(1); var paragraphId = use.Id;
                        if (paragraphId < 1 || paragraphId > fonts.Length || !ReferenceEquals(use, fonts[paragraphId - 1].Use)) throw Unsupported("SaveAsync");
                        if (fontEpochs[paragraphId - 1] != epoch) { fontEpochs[paragraphId - 1] = epoch; neededFonts++; }
                        fontTotals[paragraphId - 1] = 1;
                    }
                    continue;
                }
                var id = stamp.Font!.Use.Id;
                if (id < 1 || id > fonts.Length || !ReferenceEquals(stamp.Font!.Use, fonts[id - 1].Use) || (stamp.Codes.Length == 0 && stamp.ShapedRun is null)) throw Unsupported("SaveAsync");
                if (fontEpochs[id - 1] != epoch) { fontEpochs[id - 1] = epoch; neededFonts++; }
                fontTotals[id - 1] = 1;
            }
            var declaredFonts = 0;
            for (var entry = surface.Fonts; entry is not null; entry = entry.Next)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                if (declaredFonts >= fonts.Length) throw Unsupported("SaveAsync");
                var id = entry.Use.Id;
                if (id < 1 || id > fonts.Length || !ReferenceEquals(entry.Use, fonts[id - 1].Use) || fontEpochs[id - 1] != epoch)
                    throw Unsupported("SaveAsync");
                fontEpochs[id - 1] = -epoch; declaredFonts++;
            }
            var declaredImages = 0;
            for (var entry = surface.Images; entry is not null; entry = entry.Next)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                if (declaredImages >= images.Length) throw Unsupported("SaveAsync");
                var id = entry.Use.Id;
                if (id < 1 || id > images.Length || !ReferenceEquals(entry.Use, images[id - 1].Use) || imageEpochs[id - 1] != epoch)
                    throw Unsupported("SaveAsync");
                imageEpochs[id - 1] = -epoch; declaredImages++;
            }
            if (declaredFonts != neededFonts || declaredImages != neededImages) throw Unsupported("SaveAsync");
        }
        // Copied annotation/flattened AP aliases own image uses independently
        // of ordinary page image memberships. Use the same frozen roots that
        // funded and numbered those resources; do not invent page membership.
        for (var batch = copiedBatches; batch is not null; batch = batch.Next)
            foreach (var obj in batch.Objects)
            {
                writer.Check(); writer.ChargeGeometry(1);
                if (!obj.SaveReachable || obj.ContentEditImage is not { } image) continue;
                bool found = false;
                for (var slot = 0; slot < images.Length; slot++)
                {
                    writer.ChargeGeometry(1);
                    if (!ReferenceEquals(images[slot].Use.Image, image)) continue;
                    imageTotals[slot] = 1; found = true; break;
                }
                if (!found) throw Unsupported("SaveAsync");
            }
        for (var slot = 0; slot < fontTotals.Length; slot++)
        {
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            if (fontTotals[slot] != 1 && !HasReachableFormFontUse(fonts[slot].Use, writer.ChargeGeometry)) throw Unsupported("SaveAsync");
        }
        for (var slot = 0; slot < imageTotals.Length; slot++)
        { writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync"); if (imageTotals[slot] != 1) throw Unsupported("SaveAsync"); }
    }
}
