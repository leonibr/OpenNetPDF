namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private int ValidateAsyncTextPages(int savedPages, CancellationToken token,
        long started, TimeSpan deadline, ref long work)
    {
        CheckBoundary(token, started, deadline, "SaveAsync"); ChargeContentWork(1, ref work, "SaveAsync");
        var use = usedFonts;
        if (use is null || use.Next is not null || use.Id != 1 || !ReferenceEquals(use.Font.Owner, this) || use.Font.Metrics is null)
            throw Unsupported("SaveAsync");
        var anyText = false;
        var contentPages = 0;
        for (var page = 0; page < savedPages; page++)
        {
            CheckBoundary(token, started, deadline, "SaveAsync"); ChargeContentWork(1, ref work, "SaveAsync");
            var entry = pages[page];
            if (entry.Images is not null) throw Unsupported("SaveAsync");
            var hasText = false;
            if (entry.Content is { } content)
            {
                if (content.Count <= 0) throw Unsupported("SaveAsync");
                if (content.HasPath || content.Depth != 0)
                    throw new InvalidOperationException("Content must have terminated paths and balanced graphics state.");
                contentPages = checked(contentPages + 1);
                for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
                for (var i = 0; i < chunk.Count; i++)
                {
                    CheckBoundary(token, started, deadline, "SaveAsync"); ChargeContentWork(1, ref work, "SaveAsync");
                    var command = chunk.Commands[i];
                    if (command.Operator == VectorOperator.Text)
                    {
                        if (command.Text is not { } run || !ReferenceEquals(run.Use, use) || (run.Codes.Length == 0 && run.Shaped is null && run.EditShow is null))
                            throw Unsupported("SaveAsync");
                        hasText = true; anyText = true;
                    }
                    else if (command.Operator is not (VectorOperator.Move or VectorOperator.Line or VectorOperator.Close or
                        VectorOperator.Fill or VectorOperator.Curve or VectorOperator.Stroke or VectorOperator.SaveState or
                        VectorOperator.RestoreState or VectorOperator.Transform or VectorOperator.Clip or VectorOperator.End or
                        VectorOperator.ArtifactBegin or VectorOperator.ArtifactEnd or
                        VectorOperator.SvgWidth or VectorOperator.SvgCap or VectorOperator.SvgJoin or VectorOperator.SvgDash))
                        throw Unsupported("SaveAsync");
                }
            }
            CheckBoundary(token, started, deadline, "SaveAsync"); ChargeContentWork(1, ref work, "SaveAsync");
            if (hasText)
            {
                if (entry.Fonts is not { } fontEntry || fontEntry.Next is not null || !ReferenceEquals(fontEntry.Use, use))
                    throw Unsupported("SaveAsync");
            }
            else if (entry.Fonts is not null) throw Unsupported("SaveAsync");
        }
        if (!anyText) throw Unsupported("SaveAsync");
        return contentPages;
    }

    private async ValueTask WriteAsyncTextPagesDocument(BlankAsyncWriter writer, long[] offsets,
        long[] contentLengths, int savedPages, PdfDocumentInfo? info, SavedFont saved, byte[] rawBuffer, long fontLength)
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
                    writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                    length = Append(writer.Characters!, 0, " /F1 ");
                    length = AppendNumber(writer.Characters!, length, saved.FirstObject);
                    length = Append(writer.Characters!, length, " 0 R");
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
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
            if (contentObject != saved.FirstObject) throw new InvalidOperationException("Content object inventory mismatch.");
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            var fontStart = writer.BytesWritten;
            await WriteAsyncFontObjects(writer, saved, offsets, rawBuffer).ConfigureAwait(false);
            if (writer.BytesWritten - fontStart != fontLength) throw new InvalidOperationException("Font formatting length mismatch.");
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
        finally { content = null; chunk = null; info = null; saved = default; offsets = null!; contentLengths = null!; rawBuffer = null!; writer = null!; }
    }
}
