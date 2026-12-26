using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private async ValueTask<PdfEncryptionCipher?> BeginAsyncFontStream(BlankAsyncWriter writer, long length)
    {
        if (saveEncryptionPlaintext || OptimizationPlaintextComparison || saveEncryption is not { } security) return null;
        if (saveEncryptionCounting) throw new InvalidOperationException("Async font output cannot count encryption.");
        PdfEncryptionCipher? cipher = null;
        try
        {
            cipher = PdfEncryptionCipher.Create(security, length, true);
            await WriteEncryptedCiphertextAsync(writer, cipher.InitializationVector).ConfigureAwait(false);
            return cipher;
        }
        catch (Exception error) { cipher?.Dispose(error); throw; }
        finally { cipher = null; writer = null!; }
    }

    private async ValueTask WriteAsyncFontStreamBytes(BlankAsyncWriter writer, PdfEncryptionCipher? cipher,
        byte[] bytes, int count)
    {
        try
        {
            if (cipher is null) await WriteAsyncRawFont(writer, bytes, count).ConfigureAwait(false);
            else
            {
                for (int at = 0; at < count;)
                {
                    int chunk = Math.Min(1024, count - at);
                    await WriteEncryptedCiphertextAsync(writer, cipher.Append(bytes.AsSpan(at, chunk))).ConfigureAwait(false);
                    at += chunk;
                }
            }
        }
        finally { cipher = null; bytes = null!; writer = null!; }
    }

    private void ValidateAsyncTextContent(PageContent content, CancellationToken token,
        long started, TimeSpan deadline, ref long work)
    {
        if (content.HasPath || content.Depth != 0)
            throw new InvalidOperationException("Content must have terminated paths and balanced graphics state.");
        CheckBoundary(token, started, deadline, "SaveAsync"); ChargeContentWork(1, ref work, "SaveAsync");
        var use = usedFonts;
        var pageFont = pages[0].Fonts;
        if (use is null || use.Next is not null || use.Id != 1 || pageFont is null || pageFont.Next is not null ||
            !ReferenceEquals(pageFont.Use, use) || !ReferenceEquals(use.Font.Owner, this) || use.Font.Metrics is null)
            throw Unsupported("SaveAsync");
        var hasText = false;
        for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        {
            CheckBoundary(token, started, deadline, "SaveAsync"); ChargeContentWork(1, ref work, "SaveAsync");
            var command = chunk.Commands[i];
            if (command.Operator == VectorOperator.Text)
            {
                if (command.Text is not { } run || !ReferenceEquals(run.Use, use) || (run.Codes.Length == 0 && run.Shaped is null && run.EditShow is null))
                    throw Unsupported("SaveAsync");
                hasText = true;
            }
            else if (command.Operator is not (VectorOperator.Move or VectorOperator.Line or VectorOperator.Close or
                VectorOperator.Fill or VectorOperator.Curve or VectorOperator.Stroke or VectorOperator.SaveState or
                VectorOperator.RestoreState or VectorOperator.Transform or VectorOperator.Clip or VectorOperator.End or
                VectorOperator.ArtifactBegin or VectorOperator.ArtifactEnd or
                VectorOperator.SvgWidth or VectorOperator.SvgCap or VectorOperator.SvgJoin or VectorOperator.SvgDash))
                throw Unsupported("SaveAsync");
        }
        if (!hasText) throw Unsupported("SaveAsync");
    }

    private long CountAsyncTextContent(BlankAsyncWriter writer, PageContent content)
    {
        long length = 0;
        for (var chunk = content.First; chunk is not null; chunk = chunk.Next)
        for (var i = 0; i < chunk.Count; i++)
        {
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            var command = chunk.Commands[i];
            if (command.Operator == VectorOperator.Text)
            {
                EmitTextCommand(command, CountText, ref writer.Work, "SaveAsync");
                continue;
            }
            var expected = CommandLength(command, ref writer.Work, "SaveAsync");
            ChargeContentWork(expected, ref writer.Work, "SaveAsync");
            var count = FormatCommand(command, writer.Characters!);
            if (count != expected) throw new InvalidOperationException("Content formatting length mismatch.");
            length = checked(length + count);
        }
        if (length > options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", "SaveAsync");
        AdmitAsyncRawLifetime(length);
        return length;

        void CountText(ReadOnlySpan<char> fragment)
        {
            writer.Check(); ChargeContentWork(fragment.Length, ref writer.Work, "SaveAsync");
            length = checked(length + fragment.Length);
            if (length > options.MaxContentBytesPerStream) throw ContentLimit("MaxContentBytesPerStream", "SaveAsync");
        }
    }

    private long CountAsyncFontObjects(BlankAsyncWriter writer, SavedFont saved)
    {
        if(OptimizationFontAlias(saved))return 0;
        if ((FindSubset(saved.Use.Font, saved.Use.Shaped)?.Bytes.Length ?? saved.Use.Font.Length) > options.MaxContentBytesPerStream)
            throw ContentLimit("MaxContentBytesPerStream", "SaveAsync");
        long counted = 0;
        Charge(1);
        EmitFontObjects(saved, null, () => counted, CountText, CountRaw, Charge, "SaveAsync");
        return counted;
        void Charge(long amount) { writer.Check(); ChargeContentWork(amount, ref writer.Work, "SaveAsync"); }
        void CountText(ReadOnlySpan<char> fragment) { Charge(fragment.Length); counted = checked(counted + fragment.Length); }
        void CountRaw(ReadOnlySpan<byte> fragment)
        {
            Charge(fragment.Length); AdmitAsyncRawLifetime(fragment.Length);
            counted = checked(counted + fragment.Length);
        }
    }

    private void AdmitAsyncRawLifetime(long amount)
    {
        if (amount > options.MaxLifetimeContentBytes - lifetimeContentBytes)
            throw ContentLimit("MaxLifetimeContentBytes", "SaveAsync");
        lifetimeContentBytes = checked(lifetimeContentBytes + amount);
    }

    private static ValueTask WriteAsyncLiteral(BlankAsyncWriter writer, string text, int visits = 0)
        => WritePreparedAsync(writer, PrepareAsyncWrite(writer, text, visits));

    private async ValueTask WriteAsyncTextDocument(BlankAsyncWriter writer, PageContent content, SavedFont saved,
        long[] offsets, byte[] rawBuffer, int width, int height, long contentLength, long fontLength)
    {
        CommandChunk? chunk = null;
        try
        {
            await WriteAsyncLiteral(writer, "%PDF-1.7\n").ConfigureAwait(false);
            offsets[1] = writer.BytesWritten;
            await WriteAsyncLiteral(writer, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n", 1).ConfigureAwait(false);
            offsets[2] = writer.BytesWritten;
            await WriteAsyncLiteral(writer, "2 0 obj\n<< /Type /Pages /Kids [", 1).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "3 0 R").ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "] /Count 1 >>\nendobj\n").ConfigureAwait(false);
            offsets[3] = writer.BytesWritten;
            var length = Append(writer.Characters!, 0, "3 0 obj\n<< /Type /Page /Parent 2 0 R ");
            length = AppendPageGeometry(writer.Characters!, length, pages[0], writer.ChargeGeometry);
            length = Append(writer.Characters!, length, " /Resources <<");
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /Font <<").ConfigureAwait(false);
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            await WriteAsyncLiteral(writer, " /F1 5 0 R").ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " >> /Contents 4 0 R >>\nendobj\n", 1).ConfigureAwait(false);
            offsets[4] = writer.BytesWritten;
            length = Append(writer.Characters!, 0, "4 0 obj\n<< /Length ");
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
            await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
            var fontStart = writer.BytesWritten;
            await WriteAsyncFontObjects(writer, saved, offsets, rawBuffer).ConfigureAwait(false);
            if (writer.BytesWritten - fontStart != fontLength) throw new InvalidOperationException("Font formatting length mismatch.");
            var xrefOffset = writer.BytesWritten;
            await WriteAsyncLiteral(writer, "xref\n0 11\n").ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "0000000000 65535 f \n", 1).ConfigureAwait(false);
            for (var i = 1; i < offsets.Length; i++)
            {
                if (offsets[i] > 9_999_999_999L) throw Unsupported("SaveAsync");
                length = FormatAsyncOffset(writer.Characters!, offsets[i]);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            }
            length = FormatAsyncMultiTrailer(writer.Characters!, 11, xrefOffset);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
        }
        finally { chunk = null; content = null!; saved = default; rawBuffer = null!; offsets = null!; writer = null!; }
    }

    private async ValueTask WriteAsyncTextCommand(BlankAsyncWriter writer, VectorCommand command)
    {
        if (command.Text?.EditShow is not null)
        { await WriteEditedTextCommand(writer, command).ConfigureAwait(false); return; }
        if (command.Paragraph is { } paragraph)
        {
            void Charge(long amount) { writer.Check(); ChargeContentWork(amount, ref writer.Work, "SaveAsync"); }
            foreach (var fragment in ParagraphCommandFragments(paragraph, Charge)) await WriteAsyncLiteral(writer, fragment).ConfigureAwait(false);
            return;
        }
        if (command.Text?.Shaped is not null)
        {
            void Charge(long amount) { writer.Check(); ChargeContentWork(amount, ref writer.Work, "SaveAsync"); }
            foreach (var fragment in ShapedCommandFragments(command, Charge))
                await WriteAsyncLiteral(writer, fragment).ConfigureAwait(false);
            return;
        }
        TextRun? run = command.Text!;
        try
        {
            writer.Check(); ChargeContentWork(192, ref writer.Work, "SaveAsync");
            var length = Append(writer.Characters!, 0, "q\nBT\n/");
            if (run.ResourceKey is { } resourceKey) length = Append(writer.Characters!, length, resourceKey);
            else { length = Append(writer.Characters!, length, "F"); length = AppendNumber(writer.Characters!, length, run.Use.Id); }
            length = Append(writer.Characters!, length, " "); length += Scalar(run.Size, writer.Characters.AsSpan(length));
            length = Append(writer.Characters!, length, " Tf\n1 0 0 1 "); length += Scalar(command.X, writer.Characters.AsSpan(length));
            length = Append(writer.Characters!, length, " "); length += Scalar(command.Y, writer.Characters.AsSpan(length));
            length = Append(writer.Characters!, length, " Tm\n<");
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            length = 0;
            for (var i = 0; i < run.Codes.Length; i++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                if (length == 256)
                {
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                    length = 0;
                }
                if (!run.Codes[i].TryFormat(writer.Characters.AsSpan(length), out var count, run.Use.Font.Metrics!.IsCff ? "X2" : "X4", CultureInfo.InvariantCulture))
                    throw new InvalidOperationException("Text formatting capacity exceeded.");
                length += count;
            }
            if (length != 0)
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "> Tj\nET\nQ\n").ConfigureAwait(false);
        }
        finally { run = null; command = default; writer = null!; }
    }

    private async ValueTask WriteAsyncRawFont(BlankAsyncWriter writer, byte[] buffer, int count)
    {
        try
        {
            writer.Check(); RequireCapacity(writer.OutputLimit - writer.BytesWritten, count, "MaxOutputBytes", "SaveAsync");
            ChargeContentWork(count, ref writer.Work, "SaveAsync"); AdmitAsyncRawLifetime(count);
            await writer.Destination!.WriteAsync(buffer.AsMemory(0, count), writer.Token).ConfigureAwait(false);
            writer.BytesWritten = checked(writer.BytesWritten + count); writer.Check();
        }
        finally { buffer = null!; writer = null!; }
    }

    private ValueTask WriteAsyncFontNumber(BlankAsyncWriter writer, decimal number)
    {
        writer.Check(); ChargeContentWork(32, ref writer.Work, "SaveAsync");
        var length = Scalar(number, writer.Characters!);
        return WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length)));
    }

    private async ValueTask WriteAsyncFontName(BlankAsyncWriter writer, string name)
    {
        try
        {
            await WriteAsyncLiteral(writer, "/").ConfigureAwait(false);
            for (var i = 0; i < name.Length; i++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                var c = name[i];
                writer.Characters![0] = c;
                var length = 1;
                if (c == '#') { writer.Characters[1] = '2'; writer.Characters[2] = '3'; length = 3; }
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            }
        }
        finally { name = null!; writer = null!; }
    }

    private async ValueTask StartAsyncFontObject(BlankAsyncWriter writer, long[] offsets, int id)
    {
        try
        {
            await WriteLinearizationObjectStartAsync(writer, offsets, id).ConfigureAwait(false);
        }
        finally { offsets = null!; writer = null!; }
    }

    private int PrepareAsyncMap(BlankAsyncWriter writer, ReadOnlySpan<char> fragment, byte[] buffer)
    {
        writer.Check(); ChargeContentWork(fragment.Length, ref writer.Work, "SaveAsync");
        return Encoding.ASCII.GetBytes(fragment, buffer);
    }

    private async ValueTask WriteAsyncFontObjects(BlankAsyncWriter writer, SavedFont saved, long[] offsets, byte[] rawBuffer)
    {
        if(OptimizationFontAlias(saved))return;
        if (saved.Use.Shaped || saved.Use.Font.Unicode is not null) { await WriteAsyncUnicodeFontObjects(writer, saved, offsets, rawBuffer).ConfigureAwait(false); return; }
        if (saved.Use.Font.Metrics!.IsCff) { await WriteAsyncCffFontObjects(writer, saved, offsets, rawBuffer).ConfigureAwait(false); return; }
        PdfFont? font = saved.Use.Font;
        FontMetrics? metrics = font.Metrics!;
        var subset = FindSubset(font);
        var programLength = subset?.Bytes.Length ?? font.Length;
        var fontName = subset?.Name ?? metrics.Name;
        PdfEncryptionCipher? cipher = null;
        Exception? primary = null;
        try
        {
            var first = saved.FirstObject;
            var cmapLength = CmapStart.Length + 95 * 14 + CmapEnd.Length;
            if (programLength > options.MaxContentBytesPerStream || 254 > options.MaxContentBytesPerStream || cmapLength > options.MaxContentBytesPerStream)
                throw ContentLimit("MaxContentBytesPerStream", "SaveAsync");
            await StartAsyncFontObject(writer, offsets, first).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "<< /Type /Font /Subtype /Type0 /BaseFont ").ConfigureAwait(false);
            await WriteAsyncFontName(writer, fontName).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /Encoding /Identity-H /DescendantFonts [").ConfigureAwait(false);
            await WriteLinearizationReferenceAsync(writer, first + 1).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " 0 R] /ToUnicode ").ConfigureAwait(false);
            await WriteLinearizationReferenceAsync(writer, first + 5).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " 0 R >>\nendobj\n").ConfigureAwait(false);
            await StartAsyncFontObject(writer, offsets, first + 1).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "<< /Type /Font /Subtype /CIDFontType2 /BaseFont ").ConfigureAwait(false);
            await WriteAsyncFontName(writer, fontName).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /CIDSystemInfo << /Registry ").ConfigureAwait(false);
            await WriteNavigationTextAsync("Adobe", true, writer).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /Ordering ").ConfigureAwait(false);
            await WriteNavigationTextAsync("Identity", true, writer).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /Supplement 0 >> /FontDescriptor ").ConfigureAwait(false);
            await WriteLinearizationReferenceAsync(writer, first + 2).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " 0 R /CIDToGIDMap ").ConfigureAwait(false);
            await WriteLinearizationReferenceAsync(writer, first + 4).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " 0 R /DW 1000 /W [32 [").ConfigureAwait(false);
            for (var i = 0; i < 95; i++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                if (i != 0) await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                await WriteAsyncFontNumber(writer, metrics.Widths[i]).ConfigureAwait(false);
            }
            await WriteAsyncLiteral(writer, "]] >>\nendobj\n").ConfigureAwait(false);
            await StartAsyncFontObject(writer, offsets, first + 2).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "<< /Type /FontDescriptor /FontName ").ConfigureAwait(false);
            await WriteAsyncFontName(writer, fontName).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /Flags ").ConfigureAwait(false); await WriteAsyncFontNumber(writer, metrics.Flags).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /FontBBox [").ConfigureAwait(false); await WriteAsyncFontNumber(writer, metrics.XMin).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false); await WriteAsyncFontNumber(writer, metrics.YMin).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false); await WriteAsyncFontNumber(writer, metrics.XMax).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false); await WriteAsyncFontNumber(writer, metrics.YMax).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "] /ItalicAngle ").ConfigureAwait(false); await WriteAsyncFontNumber(writer, metrics.ItalicAngle).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /Ascent ").ConfigureAwait(false); await WriteAsyncFontNumber(writer, metrics.Ascent).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /Descent ").ConfigureAwait(false); await WriteAsyncFontNumber(writer, metrics.Descent).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /CapHeight ").ConfigureAwait(false); await WriteAsyncFontNumber(writer, metrics.CapHeight).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /StemV ").ConfigureAwait(false); await WriteAsyncFontNumber(writer, metrics.StemV).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /FontFile2 ").ConfigureAwait(false); await WriteLinearizationReferenceAsync(writer, first + 3).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " 0 R >>\nendobj\n").ConfigureAwait(false);
            await StartAsyncFontObject(writer, offsets, first + 3).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "<< /Length ").ConfigureAwait(false); await WriteAsyncFontNumber(writer, EncryptedStreamLength(programLength)).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /Length1 ").ConfigureAwait(false); await WriteAsyncFontNumber(writer, programLength).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " >>\nstream\n").ConfigureAwait(false);
            cipher = await BeginAsyncFontStream(writer, programLength).ConfigureAwait(false);
            for (var at = 0; at < programLength; at += 1024)
            {
                var count = Math.Min(1024, programLength - at);
                writer.Check(); ChargeContentWork(count, ref writer.Work, "SaveAsync");
                if (subset is null) font.Program.Slice(at, count).CopyTo(rawBuffer);
                else subset.Bytes.AsSpan(at, count).CopyTo(rawBuffer);
                await WriteAsyncFontStreamBytes(writer, cipher, rawBuffer, count).ConfigureAwait(false);
            }
            if (cipher is not null)
            {
                await WriteEncryptedCiphertextAsync(writer, cipher.Finish()).ConfigureAwait(false);
                cipher.Dispose(); cipher = null;
            }
            await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            await StartAsyncFontObject(writer, offsets, first + 4).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "<< /Length ").ConfigureAwait(false);
            await WriteAsyncFontNumber(writer, EncryptedStreamLength(254)).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " >>\nstream\n").ConfigureAwait(false);
            cipher = await BeginAsyncFontStream(writer, 254).ConfigureAwait(false);
            writer.Check(); ChargeContentWork(254, ref writer.Work, "SaveAsync"); rawBuffer.AsSpan(0, 254).Clear();
            for (var i = 0; i < 95; i++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                BinaryPrimitives.WriteUInt16BigEndian(rawBuffer.AsSpan(2 * (i + 32), 2), metrics.Glyphs[i]);
            }
            await WriteAsyncFontStreamBytes(writer, cipher, rawBuffer, 254).ConfigureAwait(false);
            if (cipher is not null)
            {
                await WriteEncryptedCiphertextAsync(writer, cipher.Finish()).ConfigureAwait(false);
                cipher.Dispose(); cipher = null;
            }
            await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            await StartAsyncFontObject(writer, offsets, first + 5).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, "<< /Length ").ConfigureAwait(false); await WriteAsyncFontNumber(writer, EncryptedStreamLength(cmapLength)).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " >>\nstream\n").ConfigureAwait(false);
            cipher = await BeginAsyncFontStream(writer, cmapLength).ConfigureAwait(false);
            var mapCount = PrepareAsyncMap(writer, CmapStart, rawBuffer);
            await WriteAsyncFontStreamBytes(writer, cipher, rawBuffer, mapCount).ConfigureAwait(false);
            for (var code = 32; code <= 126; code++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                var length = Append(writer.Characters!, 0, "<");
                code.TryFormat(writer.Characters.AsSpan(length), out var count, "X4", CultureInfo.InvariantCulture); length += count;
                length = Append(writer.Characters!, length, "> <");
                code.TryFormat(writer.Characters.AsSpan(length), out count, "X4", CultureInfo.InvariantCulture); length += count;
                length = Append(writer.Characters!, length, ">\n");
                mapCount = PrepareAsyncMap(writer, writer.Characters.AsSpan(0, length), rawBuffer);
                await WriteAsyncFontStreamBytes(writer, cipher, rawBuffer, mapCount).ConfigureAwait(false);
            }
            mapCount = PrepareAsyncMap(writer, CmapEnd, rawBuffer);
            await WriteAsyncFontStreamBytes(writer, cipher, rawBuffer, mapCount).ConfigureAwait(false);
            if (cipher is not null)
            {
                await WriteEncryptedCiphertextAsync(writer, cipher.Finish()).ConfigureAwait(false);
                cipher.Dispose(); cipher = null;
            }
            await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { cipher?.Dispose(primary); }
            finally { cipher = null; font = null; metrics = null; subset = null; saved = default; offsets = null!; rawBuffer = null!; writer = null!; }
        }
    }
}
