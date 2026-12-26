namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private int CountAsyncMultipleFontPages(int savedPages, CancellationToken token,
        long started, TimeSpan deadline, ref long work)
    {
        var count = 0;
        for (var page = 0; page < savedPages; page++)
        {
            CheckBoundary(token, started, deadline, "SaveAsync"); ChargeContentWork(1, ref work, "SaveAsync");
            if (pages[page].Images is not null) throw Unsupported("SaveAsync");
            if (pages[page].Content is not { } content) continue;
            if (content.Count <= 0) throw Unsupported("SaveAsync");
            if (content.HasPath || content.Depth != 0)
                throw new InvalidOperationException("Content must have terminated paths and balanced graphics state.");
            count = checked(count + 1);
        }
        return count;
    }

    private void PopulateAsyncFontInventory(BlankAsyncWriter writer, SavedFont[] inventory, int firstObject)
    {
        var use = usedFonts;
        for (var slot = 0; slot < inventory.Length; slot++)
        {
            while (use is { Id: 0 }) { writer.ChargeGeometry(1); use = use.Next; }
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            if (use is null || use.Id != slot + 1 || !ReferenceEquals(use.Font.Owner, this) || use.Font.Metrics is null)
                throw Unsupported("SaveAsync");
            inventory[slot] = new SavedFont(use, firstObject);
            firstObject = checked(firstObject + FontObjectCount(use.Font));
            use = use.Next;
        }
        while (use is { Id: 0 }) { writer.ChargeGeometry(1); use = use.Next; }
        if (use is not null) throw Unsupported("SaveAsync");
    }

    private void ValidateAsyncMultipleFontMembership(BlankAsyncWriter writer, SavedFont[] inventory,
        int[] epochs, long[] totals, int savedPages)
    {
        for (var page = 0; page < savedPages; page++)
        {
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            var epoch = checked(page + 1);
            var required = 0;
            var declared = 0;
            if (pages[page].Content is { } content)
            {
                for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
                for (var i = 0; i < chunk.Count; i++)
                {
                    writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                    var command = chunk.Commands[i];
                    if (command.Operator == VectorOperator.Text)
                    {
                        if (command.Text is not { } run || (run.Codes.Length == 0 && run.Shaped is null && run.EditShow is null)) throw Unsupported("SaveAsync");
                        var id = run.Use.Id;
                        if (id < 1 || id > inventory.Length || !ReferenceEquals(run.Use, inventory[id - 1].Use))
                            throw Unsupported("SaveAsync");
                        if (epochs[id - 1] != epoch) { epochs[id - 1] = epoch; required++; }
                        totals[id - 1] = 1;
                    }
                    else if (command.Operator is not (VectorOperator.Move or VectorOperator.Line or VectorOperator.Close or
                        VectorOperator.Fill or VectorOperator.Curve or VectorOperator.Stroke or VectorOperator.SaveState or
                        VectorOperator.RestoreState or VectorOperator.Transform or VectorOperator.Clip or VectorOperator.End or
                        VectorOperator.ArtifactBegin or VectorOperator.ArtifactEnd or
                        VectorOperator.SvgWidth or VectorOperator.SvgCap or VectorOperator.SvgJoin or VectorOperator.SvgDash))
                        throw Unsupported("SaveAsync");
                }
            }
            for (var entry = pages[page].Fonts; entry is not null; entry = entry.Next)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                var id = entry.Use.Id;
                if (id < 1 || id > inventory.Length || !ReferenceEquals(entry.Use, inventory[id - 1].Use) || epochs[id - 1] != epoch)
                    throw Unsupported("SaveAsync");
                epochs[id - 1] = -epoch; declared++;
            }
            if (required != declared) throw Unsupported("SaveAsync");
        }
        for (var slot = 0; slot < totals.Length; slot++)
        {
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            if (totals[slot] != 1 && !HasReachableFormFontUse(inventory[slot].Use, writer.ChargeGeometry)) throw Unsupported("SaveAsync");
        }
    }
    private async ValueTask WriteAsyncMultipleFontsDocument(BlankAsyncWriter writer, long[] offsets,
        long[] contentLengths, int savedPages, PdfDocumentInfo? info, SavedFont[] inventory, byte[] rawBuffer, long[] fontTotals)
    {
        PageContent? content = null;
        CommandChunk? chunk = null;
        try
        {
            await WriteAsyncLiteral(writer, "%PDF-1.7\n").ConfigureAwait(false);
            offsets[1] = writer.BytesWritten;
            await WriteAsyncLiteral(writer, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n", 1).ConfigureAwait(false);
            offsets[2] = writer.BytesWritten;
            await WriteAsyncLiteral(writer, "2 0 obj\n<< /Type /Pages /Kids [", 1).ConfigureAwait(false);
            for (var i = 0; i < savedPages; i++)
            {
                var length = AppendNumber(writer.Characters!, 0, 3L + i);
                length = Append(writer.Characters!, length, i == savedPages - 1 ? " 0 R" : " 0 R ");
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            }
            var tailLength = Append(writer.Characters!, 0, "] /Count ");
            tailLength = AppendNumber(writer.Characters!, tailLength, savedPages);
            tailLength = Append(writer.Characters!, tailLength, " >>\nendobj\n");
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, tailLength))).ConfigureAwait(false);
            var firstContent = checked(3 + savedPages + (info is null ? 0 : 1));
            var contentObject = firstContent;
            for (var page = 0; page < savedPages; page++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                offsets[page + 3] = writer.BytesWritten;
                var contentNumber = contentLengths[page] == 0 ? 0 : contentObject++;
                var length = AppendNumber(writer.Characters!, 0, 3L + page);
                length = Append(writer.Characters!, length, " 0 obj\n<< /Type /Page /Parent 2 0 R ");
                length = AppendPageGeometry(writer.Characters!, length, pages[page], writer.ChargeGeometry);
                length = Append(writer.Characters!, length, " /Resources <<");
                if (pages[page].Fonts is not null)
                {
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, " /Font <<").ConfigureAwait(false);
                    for (var entry = pages[page].Fonts; entry is not null; entry = entry.Next)
                    {
                        writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                        length = Append(writer.Characters!, 0, " /F");
                        length = AppendNumber(writer.Characters!, length, entry.Use.Id);
                        length = Append(writer.Characters!, length, " ");
                        length = AppendNumber(writer.Characters!, length, inventory[entry.Use.Id - 1].FirstObject);
                        length = Append(writer.Characters!, length, " 0 R");
                        await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                    }
                    await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
                    length = 0;
                }
                length = Append(writer.Characters!, length, " >>");
                if (contentNumber != 0)
                {
                    length = Append(writer.Characters!, length, " /Contents ");
                    length = AppendNumber(writer.Characters!, length, contentNumber);
                    length = Append(writer.Characters!, length, " 0 R");
                }
                length = Append(writer.Characters!, length, " >>\nendobj\n");
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            }
            if (info is not null)
            {
                offsets[3 + savedPages] = writer.BytesWritten;
                var length = AppendNumber(writer.Characters!, 0, 3L + savedPages);
                length = Append(writer.Characters!, length, " 0 obj\n<<");
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
                await WriteAsyncInfoField(writer, "Title", info.Title).ConfigureAwait(false);
                await WriteAsyncInfoField(writer, "Author", info.Author).ConfigureAwait(false);
                await WriteAsyncInfoField(writer, "Subject", info.Subject).ConfigureAwait(false);
                await WriteAsyncInfoField(writer, "Keywords", info.Keywords).ConfigureAwait(false);
                await WriteAsyncInfoField(writer, "Creator", info.Creator).ConfigureAwait(false);
                await WriteAsyncInfoField(writer, "Producer", info.Producer).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, " >>\nendobj\n").ConfigureAwait(false);
            }
            contentObject = firstContent;
            for (var page = 0; page < savedPages; page++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                var contentLength = contentLengths[page];
                if (contentLength == 0) continue;
                content = pages[page].Content!;
                offsets[contentObject] = writer.BytesWritten;
                var length = AppendNumber(writer.Characters!, 0, contentObject++);
                length = Append(writer.Characters!, length, " 0 obj\n<< /Length ");
                length = AppendNumber(writer.Characters!, length, contentLength);
                length = Append(writer.Characters!, length, " >>\nstream\n");
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
                var bodyStart = writer.BytesWritten;
                for (chunk = content.First; chunk is not null; chunk = chunk.Next)
                for (var i = 0; i < chunk.Count; i++)
                {
                    writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                    var command = chunk.Commands[i];
                    if (command.Operator == VectorOperator.Text)
                    {
                        await WriteAsyncTextCommand(writer, command).ConfigureAwait(false);
                        continue;
                    }
                    var expected = CommandLength(command, ref writer.Work, "SaveAsync");
                    ChargeContentWork(expected, ref writer.Work, "SaveAsync");
                    length = FormatCommand(command, writer.Characters!);
                    if (length != expected) throw new InvalidOperationException("Content formatting length mismatch.");
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                }
                if (writer.BytesWritten - bodyStart != contentLength) throw new InvalidOperationException("Content formatting length mismatch.");
                chunk = null; content = null;
                await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            }
            if (contentObject != inventory[0].FirstObject) throw new InvalidOperationException("Content object inventory mismatch.");
            for (var slot = 0; slot < inventory.Length; slot++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                var fontStart = writer.BytesWritten;
                await WriteAsyncFontObjects(writer, inventory[slot], offsets, rawBuffer).ConfigureAwait(false);
                if (writer.BytesWritten - fontStart != fontTotals[slot]) throw new InvalidOperationException("Font formatting length mismatch.");
            }
            var xrefOffset = writer.BytesWritten;
            var headerLength = Append(writer.Characters!, 0, "xref\n0 ");
            headerLength = AppendNumber(writer.Characters!, headerLength, offsets.Length);
            headerLength = Append(writer.Characters!, headerLength, "\n");
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, headerLength))).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "0000000000 65535 f \n", 1).ConfigureAwait(false);
            for (var i = 1; i < offsets.Length; i++)
            {
                if (offsets[i] > 9_999_999_999L) throw Unsupported("SaveAsync");
                var length = FormatAsyncOffset(writer.Characters!, offsets[i]);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            }
            var trailerLength = info is null
                ? FormatAsyncMultiTrailer(writer.Characters!, offsets.Length, xrefOffset)
                : FormatAsyncInfoTrailer(writer.Characters!, offsets.Length, 3L + savedPages, xrefOffset);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, trailerLength), 1)).ConfigureAwait(false);
        }
        finally { content = null; chunk = null; info = null; inventory = null!; fontTotals = null!; offsets = null!; contentLengths = null!; rawBuffer = null!; writer = null!; }
    }
}
