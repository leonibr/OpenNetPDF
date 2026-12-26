namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private void ValidateAsyncVectorContent(PageContent content, CancellationToken token,
        long started, TimeSpan deadline, ref long work)
    {
        if (content.HasPath || content.Depth != 0)
            throw new InvalidOperationException("Content must have terminated paths and balanced graphics state.");
        for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        {
            CheckBoundary(token, started, deadline, "SaveAsync");
            ChargeContentWork(1, ref work, "SaveAsync");
            if (chunk.Commands[i].Operator is not (VectorOperator.Move or VectorOperator.Line or
                VectorOperator.Close or VectorOperator.Fill or VectorOperator.Curve or VectorOperator.Stroke or
                VectorOperator.SaveState or VectorOperator.RestoreState or VectorOperator.Transform or
                VectorOperator.Clip or VectorOperator.End or VectorOperator.ArtifactBegin or VectorOperator.ArtifactEnd or
                VectorOperator.SvgWidth or VectorOperator.SvgCap or VectorOperator.SvgJoin or VectorOperator.SvgDash))
                throw Unsupported("SaveAsync");
        }
    }

    private long CountAsyncVectorContent(BlankAsyncWriter writer, PageContent content)
    {
        long length = 0;
        for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        {
            writer.Check();
            ChargeContentWork(1, ref writer.Work, "SaveAsync");
            var expected = CommandLength(chunk.Commands[i], ref writer.Work, "SaveAsync");
            ChargeContentWork(expected, ref writer.Work, "SaveAsync");
            var count = FormatCommand(chunk.Commands[i], writer.Characters!);
            if (count != expected) throw new InvalidOperationException("Content formatting length mismatch.");
            length = checked(length + count);
        }
        if (length > options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", "SaveAsync");
        if (length > options.MaxLifetimeContentBytes - lifetimeContentBytes) throw ContentLimit("MaxLifetimeContentBytes", "SaveAsync");
        lifetimeContentBytes = checked(lifetimeContentBytes + length);
        return length;
    }

    private async ValueTask WriteAsyncVectorDocument(BlankAsyncWriter writer, PageContent content,
        long[] offsets, int width, int height, long contentLength)
    {
        CommandChunk? chunk = null;
        try
        {
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "%PDF-1.7\n")).ConfigureAwait(false);
            offsets[1] = writer.BytesWritten;
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n", 1)).ConfigureAwait(false);
            offsets[2] = writer.BytesWritten;
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "2 0 obj\n<< /Type /Pages /Kids [", 1)).ConfigureAwait(false);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "3 0 R")).ConfigureAwait(false);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "] /Count 1 >>\nendobj\n")).ConfigureAwait(false);
            offsets[3] = writer.BytesWritten;
            var length = FormatAsyncVectorPage(writer.Characters!, pages[0], writer.ChargeGeometry);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            offsets[4] = writer.BytesWritten;
            length = Append(writer.Characters!, 0, "4 0 obj\n<< /Length ");
            length = AppendNumber(writer.Characters!, length, contentLength);
            length = Append(writer.Characters!, length, " >>\nstream\n");
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            long emitted = 0;
            for (chunk = content.First; chunk is not null; chunk = chunk.Next)
            for (var i = 0; i < chunk.Count; i++)
            {
                writer.Check();
                ChargeContentWork(1, ref writer.Work, "SaveAsync");
                var expected = CommandLength(chunk.Commands[i], ref writer.Work, "SaveAsync");
                ChargeContentWork(expected, ref writer.Work, "SaveAsync");
                var count = FormatCommand(chunk.Commands[i], writer.Characters!);
                if (count != expected) throw new InvalidOperationException("Content formatting length mismatch.");
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
                emitted = checked(emitted + count);
            }
            if (emitted != contentLength) throw new InvalidOperationException("Content formatting length mismatch.");
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "\nendstream\nendobj\n")).ConfigureAwait(false);
            var xrefOffset = writer.BytesWritten;
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "xref\n0 5\n")).ConfigureAwait(false);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "0000000000 65535 f \n", 1)).ConfigureAwait(false);
            for (var i = 1; i < offsets.Length; i++)
            {
                if (offsets[i] > 9_999_999_999L) throw Unsupported("SaveAsync");
                length = FormatAsyncOffset(writer.Characters!, offsets[i]);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            }
            length = FormatAsyncMultiTrailer(writer.Characters!, 5, xrefOffset);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
        }
        finally { chunk = null; content = null!; offsets = null!; writer = null!; }
    }

    private static int FormatAsyncVectorPage(char[] buffer, Page page, Action<long> charge)
    {
        var length = Append(buffer, 0, "3 0 obj\n<< /Type /Page /Parent 2 0 R ");
        length = AppendPageGeometry(buffer, length, page, charge);
        return Append(buffer, length, " /Resources << >> /Contents 4 0 R >>\nendobj\n");
    }

    private async ValueTask WriteAsyncVectorPagesDocument(BlankAsyncWriter writer, long[] offsets,
        long[] contentLengths, int savedPages, PdfDocumentInfo? info)
    {
        PageContent? content = null;
        CommandChunk? chunk = null;
        try
        {
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "%PDF-1.7\n")).ConfigureAwait(false);
            offsets[1] = writer.BytesWritten;
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n", 1)).ConfigureAwait(false);
            offsets[2] = writer.BytesWritten;
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "2 0 obj\n<< /Type /Pages /Kids [", 1)).ConfigureAwait(false);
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
            for (var i = 0; i < savedPages; i++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                offsets[i + 3] = writer.BytesWritten;
                var contentNumber = contentLengths[i] == 0 ? 0 : contentObject++;
                var length = FormatAsyncMixedVectorPage(writer.Characters!, 3L + i, pages[i], contentNumber, writer.ChargeGeometry);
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
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, " >>\nendobj\n")).ConfigureAwait(false);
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
                long emitted = 0;
                for (chunk = content.First; chunk is not null; chunk = chunk.Next)
                for (var i = 0; i < chunk.Count; i++)
                {
                    writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                    var expected = CommandLength(chunk.Commands[i], ref writer.Work, "SaveAsync");
                    ChargeContentWork(expected, ref writer.Work, "SaveAsync");
                    var count = FormatCommand(chunk.Commands[i], writer.Characters!);
                    if (count != expected) throw new InvalidOperationException("Content formatting length mismatch.");
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, count))).ConfigureAwait(false);
                    emitted = checked(emitted + count);
                }
                if (emitted != contentLength) throw new InvalidOperationException("Content formatting length mismatch.");
                chunk = null; content = null;
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "\nendstream\nendobj\n")).ConfigureAwait(false);
            }
            var xrefOffset = writer.BytesWritten;
            var headerLength = Append(writer.Characters!, 0, "xref\n0 ");
            headerLength = AppendNumber(writer.Characters!, headerLength, offsets.Length);
            headerLength = Append(writer.Characters!, headerLength, "\n");
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, headerLength))).ConfigureAwait(false);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, "0000000000 65535 f \n", 1)).ConfigureAwait(false);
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
        finally { content = null; chunk = null; info = null; offsets = null!; contentLengths = null!; writer = null!; }
    }

    private static int FormatAsyncMixedVectorPage(char[] buffer, long number, Page page, int contentNumber, Action<long> charge)
    {
        var length = AppendNumber(buffer, 0, number);
        length = Append(buffer, length, " 0 obj\n<< /Type /Page /Parent 2 0 R ");
        length = AppendPageGeometry(buffer, length, page, charge);
        length = Append(buffer, length, " /Resources << >>");
        if (contentNumber != 0)
        {
            length = Append(buffer, length, " /Contents ");
            length = AppendNumber(buffer, length, contentNumber);
            length = Append(buffer, length, " 0 R");
        }
        return Append(buffer, length, " >>\nendobj\n");
    }
}
