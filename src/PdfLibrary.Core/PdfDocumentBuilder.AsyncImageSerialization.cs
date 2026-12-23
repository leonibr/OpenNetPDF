namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private async ValueTask WriteAsyncImagesDocument(BlankAsyncWriter writer, long[] offsets,
        long[] contentLengths, uint[]? trailers, int savedPages, PdfDocumentInfo? info, SavedFont[] inventory, long[] fontTotals,
        SavedImage[] images, long[] imageTotals, byte[] rawBuffer, CopiedEmitFrame[]? copiedFrames, int firstCopied, PdfContentCompression compression)
    {
        PageContent? content = null;
        CommandChunk? chunk = null;
        try
        {
            await WriteAsyncLiteral(writer, "%PDF-1.7\n").ConfigureAwait(false);
            offsets[1] = writer.BytesWritten;
            if (saveLinearization is not null)
            {
                await WriteLinearizationObjectStartAsync(writer, offsets, 1).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, "<< /Type /Catalog /Pages ").ConfigureAwait(false);
                await WriteLinearizationReferenceAsync(writer, 2).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, " 0 R").ConfigureAwait(false);
            }
            else await WriteAsyncLiteral(writer, "1 0 obj\n<< /Type /Catalog /Pages 2 0 R", 1).ConfigureAwait(false);
            await WriteEncryptionCatalogAsync(writer).ConfigureAwait(false);
            var intentStart = writer.BytesWritten;
            await WriteCatalogOutputIntentsAsync(writer, copiedFrames).ConfigureAwait(false);
            if (writer.BytesWritten - intentStart != outputIntentCatalogBytes) throw new InvalidOperationException("Output intent catalog inventory mismatch.");
            await WriteCatalogXmpMetadataAsync(writer).ConfigureAwait(false);
            await WriteNavigationCatalogAsync(writer).ConfigureAwait(false);
            await WritePortfolioCatalogAsync(writer).ConfigureAwait(false);
            await WriteOptionalContentCatalogAsync(writer).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " >>\nendobj\n").ConfigureAwait(false);
            offsets[2] = writer.BytesWritten;
            if (saveLinearization is not null)
            {
                await WriteLinearizationObjectStartAsync(writer, offsets, 2).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, "<< /Type /Pages /Kids [").ConfigureAwait(false);
            }
            else await WriteAsyncLiteral(writer, "2 0 obj\n<< /Type /Pages /Kids [", 1).ConfigureAwait(false);
            for (var i = 0; i < savedPages; i++)
            {
                if (saveLinearization is not null)
                {
                    await WriteLinearizationReferenceAsync(writer, i + 3).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, " 0 R ").ConfigureAwait(false); continue;
                }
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
            var scaleObject = checked(firstCopied + savedCopiedObjects);
            for (var page = 0; page < savedPages; page++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                offsets[page + 3] = writer.BytesWritten;
                var contentNumber = contentLengths[page] == 0 ? 0 : contentObject++;
                var pageScaleObject = pages[page].HasFrame ? scaleObject : 0;
                if (pageScaleObject != 0) scaleObject += 2;
                if (saveLinearizationCapture is not null)
                {
                    await WriteLinearizationPageAsync(writer, page, contentNumber, pageScaleObject, firstCopied,
                        inventory, images, offsets, copiedFrames ?? []).ConfigureAwait(false);
                    continue;
                }
                var length = AppendNumber(writer.Characters!, 0, 3L + page);
                length = Append(writer.Characters!, length, " 0 obj\n<< /Type /Page /Parent 2 0 R ");
                length = AppendPageGeometry(writer.Characters!, length, pages[page], writer.ChargeGeometry);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                length = 0;
                await WriteNavigationPageLinksAsync(pages[page], writer).ConfigureAwait(false);
                if (UsePatternPageScope(pages[page]))
                {
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
                    if (pages[page].Geometry?.ImportedTransparencyGroup is { } scopeGroup)
                    {
                        var scopeBase = CopiedObjectBase(pages[page].Copied!.Batch, firstCopied, writer.ChargeGeometry);
                        await WriteAsyncLiteral(writer, " /Group ").ConfigureAwait(false);
                        await WriteCopiedValueAsync(writer, scopeGroup, scopeBase, copiedFrames!, writer.ChargeGeometry).ConfigureAwait(false);
                    }
                    await WriteAsyncLiteral(writer, " /Resources ").ConfigureAwait(false);
                    await WritePatternScopePageResourcesAsync(writer, pages[page], inventory, copiedFrames!).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, " /Contents [").ConfigureAwait(false);
                    length = AppendObjectReference(writer.Characters!, 0, pageScaleObject);
                    length = AppendObjectReference(writer.Characters!, length, pageScaleObject + 1);
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, "] >>\nendobj\n").ConfigureAwait(false);
                    continue;
                }
                if (pages[page].Copied is { } copied)
                {
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
                    var objectBase = CopiedObjectBase(copied.Batch, firstCopied, writer.ChargeGeometry);
                    var orderedContents = CopiedContentsRoot(copied.Contents, writer.ChargeGeometry);
                    if (pages[page].Geometry?.ImportedTransparencyGroup is { } importedGroup)
                    {
                        await WriteAsyncLiteral(writer, " /Group ").ConfigureAwait(false);
                        await WriteCopiedValueAsync(writer, importedGroup, objectBase, copiedFrames!, writer.ChargeGeometry).ConfigureAwait(false);
                    }
                    await WriteAsyncLiteral(writer, " /Resources ").ConfigureAwait(false);
                    Action<long> chargeCopied = writer.ChargeGeometry;
                    await WriteStampResourcesAsync(writer, pages[page], inventory, images, objectBase, copiedFrames!).ConfigureAwait(false);
                    if (orderedContents.Kind != CopiedPdfKind.Null || contentNumber != 0 || pageScaleObject != 0)
                    {
                        await WriteAsyncLiteral(writer, " /Contents [").ConfigureAwait(false);
                        if (pageScaleObject != 0)
                        {
                            length = AppendObjectReference(writer.Characters!, 0, pageScaleObject);
                            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                        }
                        if (orderedContents.Kind == CopiedPdfKind.Array)
                        {
                            foreach (var item in orderedContents.Items)
                            {
                                chargeCopied(1);
                                await WriteCopiedValueAsync(writer, item, objectBase, copiedFrames!, chargeCopied).ConfigureAwait(false);
                                await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                            }
                        }
                        else if (orderedContents.Kind != CopiedPdfKind.Null)
                        {
                            await WriteCopiedValueAsync(writer, orderedContents, objectBase, copiedFrames!, chargeCopied).ConfigureAwait(false);
                            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                        }
                        if (contentNumber != 0)
                        {
                            length = AppendNumber(writer.Characters!, 0, contentNumber);
                            length = Append(writer.Characters!, length, " 0 R ");
                            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                        }
                        if (pageScaleObject != 0)
                        {
                            length = AppendObjectReference(writer.Characters!, 0, pageScaleObject + 1);
                            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                        }
                        await WriteAsyncLiteral(writer, "]").ConfigureAwait(false);
                    }
                    await WriteAsyncLiteral(writer, " >>\nendobj\n").ConfigureAwait(false);
                    continue;
                }
                if (pages[page].UsesTransparency || pages[page].UsesOptionalContent || HasOptionalInventoryAnchors(pages[page], false) || pages[page].DefaultColors is not null)
                {
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, " /Resources ").ConfigureAwait(false);
                    await WriteTransparencyResourcesAsync(writer, pages[page], inventory, images, firstCopied, copiedFrames).ConfigureAwait(false);
                    length = 0;
                }
                else
                {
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
                if (pages[page].Images is not null)
                {
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, " /XObject <<").ConfigureAwait(false);
                    for (var entry = pages[page].Images; entry is not null; entry = entry.Next)
                    {
                        writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                        length = Append(writer.Characters!, 0, " /Im");
                        length = AppendNumber(writer.Characters!, length, entry.Use.Id);
                        length = Append(writer.Characters!, length, " ");
                        length = AppendNumber(writer.Characters!, length, images[entry.Use.Id - 1].Object);
                        length = Append(writer.Characters!, length, " 0 R");
                        await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                    }
                    await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false); length = 0;
                }
                length = Append(writer.Characters!, length, " >>");
                }
                if (pageScaleObject != 0)
                {
                    length = Append(writer.Characters!, length, " /Contents [");
                    length = AppendObjectReference(writer.Characters!, length, pageScaleObject);
                    if (contentNumber != 0) length = AppendObjectReference(writer.Characters!, length, contentNumber);
                    length = AppendObjectReference(writer.Characters!, length, pageScaleObject + 1);
                    length = Append(writer.Characters!, length, "]");
                }
                else if (contentNumber != 0)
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
                int length;
                if (saveLinearization is not null)
                { await WriteLinearizationObjectStartAsync(writer, offsets, savedPages + 3).ConfigureAwait(false); length = Append(writer.Characters!, 0, "<<"); }
                else { length = AppendNumber(writer.Characters!, 0, 3L + savedPages); length = Append(writer.Characters!, length, " 0 obj\n<<"); }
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
                int length;
                if (saveLinearization is not null)
                { await WriteLinearizationObjectStartAsync(writer, offsets, contentObject++).ConfigureAwait(false); length = Append(writer.Characters!, 0, "<< /Length "); }
                else { length = AppendNumber(writer.Characters!, 0, contentObject++); length = Append(writer.Characters!, length, " 0 obj\n<< /Length "); }
                length = AppendNumber(writer.Characters!, length, EncryptedStreamLength(contentLength));
                length = Append(writer.Characters!, length, trailers is null ? " >>\nstream\n" : " /Filter /FlateDecode >>\nstream\n");
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
                if(saveEncryption is not null&&!saveEncryptionPlaintext)
                {
                    AsyncEncryptedStreamScope? encrypted=null;Exception? streamFailure=null;
                    try
                    {
                        encrypted=await BeginEncryptedStreamAsync(contentLength,writer).ConfigureAwait(false);
                        if(trailers is not null)
                        {
                            var emitted=await EncodeAsyncTextContent(writer,content,allowImages:true,output:encrypted).ConfigureAwait(false);
                            if(emitted.Bytes!=contentLength||emitted.Trailer!=trailers[page])throw new PdfException("MalformedInput","SaveAsync",featureId:"PDF-002");
                        }
                        else await WriteEncryptedPatternContentAsync(writer,content,encrypted!).ConfigureAwait(false);
                        await encrypted!.CompleteAsync().ConfigureAwait(false);
                    }
                    catch(Exception error){streamFailure=error;throw;}
                    finally{encrypted?.Dispose(streamFailure);}
                }
                else if (trailers is not null)
                {
                    var emitted = await EncodeAsyncTextContent(writer, content, allowImages: true).ConfigureAwait(false);
                    if (emitted.Bytes != contentLength || emitted.Trailer != trailers[page])
                        throw new PdfException("MalformedInput", "SaveAsync", featureId: "PDF-002");
                }
                else
                {
                var bodyStart = writer.BytesWritten;
                for (chunk = content.First; chunk is not null; chunk = chunk.Next)
                for (var i = 0; i < chunk.Count; i++)
                {
                    writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                    var command = chunk.Commands[i];
                    if (command.Operator is VectorOperator.Text or VectorOperator.Paragraph)
                    {
                        await WriteAsyncTextCommand(writer, command).ConfigureAwait(false);
                        continue;
                    }
                    if (command.Operator == VectorOperator.Image)
                    {
                        writer.Check(); ChargeContentWork(256, ref writer.Work, "SaveAsync");
                        var imageLength = FormatImageCommand(command, writer.Characters!);
                        await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, imageLength))).ConfigureAwait(false);
                        continue;
                    }
                    var expected = CommandLength(command, ref writer.Work, "SaveAsync");
                    ChargeContentWork(expected, ref writer.Work, "SaveAsync");
                    length = FormatCommand(command, writer.Characters!);
                    if (length != expected) throw new InvalidOperationException("Content formatting length mismatch.");
                    await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                }
                if (writer.BytesWritten - bodyStart != contentLength) throw new InvalidOperationException("Content formatting length mismatch.");
                }
                chunk = null; content = null;
                await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            }
            if (contentObject != checked(3 + savedPages + (info is null ? 0 : 1) + savedOrdinaryContentPages))
                throw new InvalidOperationException("Content object inventory mismatch.");
            for (var slot = 0; slot < inventory.Length; slot++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                var fontStart = writer.BytesWritten;
                await WriteAsyncFontObjects(writer, inventory[slot], offsets, rawBuffer).ConfigureAwait(false);
                if (writer.BytesWritten - fontStart != fontTotals[slot]) throw new InvalidOperationException("Font formatting length mismatch.");
            }
            if (images.Length > 0 && images[0].Object != checked(contentObject + usedFontObjectCount))
                throw new InvalidOperationException("Resource object inventory mismatch.");
            for (var slot = 0; slot < images.Length; slot++)
            {
                writer.Check(); ChargeContentWork(1, ref writer.Work, "SaveAsync");
                var imageStart = writer.BytesWritten;
                await WriteAsyncImageObject(writer, images[slot], offsets, rawBuffer).ConfigureAwait(false);
                if (writer.BytesWritten - imageStart != imageTotals[slot]) throw new InvalidOperationException("Image formatting length mismatch.");
            }
            if (copiedFrames is not null)
                await WriteCopiedObjectsAsync(writer, firstCopied, offsets, rawBuffer, copiedFrames).ConfigureAwait(false);
            if (ScaleObjectCount != 0)
                await WritePageScaleObjectsAsync(writer, checked(firstCopied + savedCopiedObjects), offsets).ConfigureAwait(false);
            await WritePatternPageScopeObjectsAsync(writer, offsets, compression, inventory, images, copiedFrames!).ConfigureAwait(false);
            if (transparencyObjectCount != 0)
                await WriteTransparencyObjectsAsync(writer, offsets, inventory, images, compression).ConfigureAwait(false);
            await WriteXmpStreamAsync(writer, offsets, compression).ConfigureAwait(false);
            await WriteNavigationObjectsAsync(writer, offsets, copiedFrames ?? []).ConfigureAwait(false);
            await WriteAttachmentObjectsAsync(writer, offsets).ConfigureAwait(false);
            await WritePortfolioObjectAsync(writer, offsets).ConfigureAwait(false);
            await WriteOptionalContentObjectsAsync(writer, offsets).ConfigureAwait(false);
            await WriteEncryptionDescriptorAsync(writer,offsets).ConfigureAwait(false);
            saveLinearizationCapture?.End(writer.BytesWritten);
            if (saveLinearizationCapture is not null) return;
            var xrefOffset = writer.BytesWritten;
            var headerLength = Append(writer.Characters!, 0, "xref\n0 ");
            headerLength = AppendNumber(writer.Characters!, headerLength, offsets.Length);
            headerLength = Append(writer.Characters!, headerLength, "\n");
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, headerLength))).ConfigureAwait(false);
            var zeroLength=FormatOptimizationOffset(writer.Characters!,0,0);
            await WritePreparedAsync(writer,PrepareAsyncWrite(writer,writer.Characters.AsSpan(0,zeroLength),1)).ConfigureAwait(false);
            for (var i = 1; i < offsets.Length; i++)
            {
                if (offsets[i] > 9_999_999_999L) throw Unsupported("SaveAsync");
                var length = FormatOptimizationOffset(writer.Characters!,i,offsets[i]);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length), 1)).ConfigureAwait(false);
            }
            if(saveEncryption is not null)
            {
                int length=Append(writer.Characters!,0,"trailer\n<< /Size ");length=AppendNumber(writer.Characters!,length,offsets.Length);
                length=Append(writer.Characters!,length," /Root 1 0 R");
                if(info is not null){length=Append(writer.Characters!,length," /Info ");length=AppendNumber(writer.Characters!,length,3L+savedPages);length=Append(writer.Characters!,length," 0 R");}
                await WritePreparedAsync(writer,PrepareAsyncWrite(writer,writer.Characters.AsSpan(0,length),1)).ConfigureAwait(false);
                await WriteEncryptionTrailerAsync(writer).ConfigureAwait(false);
                length=Append(writer.Characters!,0," >>\nstartxref\n");length=AppendNumber(writer.Characters!,length,xrefOffset);length=Append(writer.Characters!,length,"\n%%EOF\n");
                await WritePreparedAsync(writer,PrepareAsyncWrite(writer,writer.Characters.AsSpan(0,length),1)).ConfigureAwait(false);
                return;
            }
            var trailerLength = info is null
                ? FormatAsyncMultiTrailer(writer.Characters!, offsets.Length, xrefOffset)
                : FormatAsyncInfoTrailer(writer.Characters!, offsets.Length, 3L + savedPages, xrefOffset);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, trailerLength), 1)).ConfigureAwait(false);
        }
        finally { content = null; chunk = null; info = null; inventory = null!; fontTotals = null!; offsets = null!; contentLengths = null!; rawBuffer = null!; images = null!; imageTotals = null!; trailers = null; writer = null!; }
    }

    private async ValueTask WriteAsyncImageObject(BlankAsyncWriter writer, SavedImage saved, long[] offsets, byte[] raw)
    {
        if(OptimizationImageAlias(saved))return;
        if (LossyReplacement(saved.Use.Image) is { } replacement)
        { await WriteLossyImageObjectAsync(writer, saved, replacement, offsets).ConfigureAwait(false); return; }
        PdfImage? image = saved.Use.Image;
        AsyncEncryptedStreamScope? encrypted = null; Exception? primary = null;
        try
        {
            if (image.IsPng)
            {
                await WriteAsyncPngPlane(writer, saved, false, offsets, raw).ConfigureAwait(false);
                if (image.HasAlpha) await WriteAsyncPngPlane(writer, saved, true, offsets, raw).ConfigureAwait(false);
                return;
            }
            writer.Check(); ChargeContentWork(256, ref writer.Work, "SaveAsync");
            offsets[saved.Object] = writer.BytesWritten;
            var length = FormatImageObject(saved, writer.Characters!, out var imageSlots);
            RecordLinearizationImageHeader(imageSlots, writer.BytesWritten);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            encrypted = await BeginEncryptedStreamAsync(image.Length, writer).ConfigureAwait(false);
            for (var at = 0; at < image.Length;)
            {
                var count = Math.Min(1024, image.Length - at);
                PrepareAsyncImageBytes(writer, image, at, count, raw);
                if (encrypted is null) await WriteAsyncRawFont(writer, raw, count).ConfigureAwait(false);
                else await encrypted.WriteAsync(raw.AsMemory(0, count)).ConfigureAwait(false);
                at += count;
            }
            if (encrypted is not null) { await encrypted.CompleteAsync().ConfigureAwait(false); encrypted.Dispose(); encrypted = null; }
            await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            if (image.HasGlobals)
            {
                writer.Check(); ChargeContentWork(128, ref writer.Work, "SaveAsync");
                offsets[saved.Object + 1] = writer.BytesWritten;
                length = FormatImageGlobalsObject(saved, writer.Characters!, out imageSlots);
                RecordLinearizationImageHeader(imageSlots, writer.BytesWritten);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
                encrypted = await BeginEncryptedStreamAsync(image.GlobalsLength, writer).ConfigureAwait(false);
                for (var at = 0; at < image.GlobalsLength;)
                {
                    var count = Math.Min(1024, image.GlobalsLength - at);
                    writer.Check(); ChargeContentWork(count, ref writer.Work, "SaveAsync");
                    image.Globals.Span.Slice(at, count).CopyTo(raw);
                    if (encrypted is null) await WriteAsyncRawFont(writer, raw, count).ConfigureAwait(false);
                    else await encrypted.WriteAsync(raw.AsMemory(0, count)).ConfigureAwait(false); at += count;
                }
                if (encrypted is not null) { await encrypted.CompleteAsync().ConfigureAwait(false); encrypted.Dispose(); encrypted = null; }
                await WriteAsyncLiteral(writer, "\nendstream\nendobj\n").ConfigureAwait(false);
            }
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { encrypted?.Dispose(primary); }
            finally { encrypted = null; image = null; saved = default; offsets = null!; raw = null!; writer = null!; }
        }
    }
    private void PrepareAsyncImageBytes(BlankAsyncWriter writer, PdfImage image, int at, int count, byte[] raw)
    {
        writer.Check(); ChargeContentWork(count, ref writer.Work, "SaveAsync");
        image.Encoded.Slice(at, count).CopyTo(raw);
    }
}
