using System.Security.Cryptography;
using System.Runtime.InteropServices;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // The actual general synchronous producer, shared by final staging and the
    // count-only baseline. It never re-enters a public save or reads PDF syntax.
    private void EmitPreparedSaveDocument(Stream destination, long outputLimit,
        PdfContentCompression compression, int contentPages, SavedFont[]? fontInventory,
        SavedImage[]? imageInventory, long[] offsets, CopiedEmitFrame[]? copiedFrames,
        Func<long> position, Action<long> advance, TextFragment emit, ByteFragment raw,
        ByteFragment compressedRaw, Action<long> charge, CancellationToken cancellationToken,
        long started, TimeSpan deadline, ref long work, string operation)
    {
        long held = checked(64L + 2L * FormattingCapacity);
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, held, "MaxAccountedStorageBytes", operation);
        charge(held); liveStorage += held;
        Span<char> formatted = stackalloc char[FormattingCapacity];
        var firstCopied = checked(3 + pageCount + (documentInfo is null ? 0 : 1)
            + contentPages + usedFontObjectCount + usedImageObjectCount);
        try
        {
        Write("%PDF-1.7\n");
        offsets![1] = position();
        if (saveLinearization is not null)
        {
            EmitLinearizationObjectStart(1, offsets, position, emit, charge);
            Write("<< /Type /Catalog /Pages "); EmitLinearizationReference(2, position, emit, charge); Write(" 0 R");
        }
        else Write("1 0 obj\n<< /Type /Catalog /Pages 2 0 R", 1);
        EmitEncryptionCatalog(emit,charge);
        var intentStart = position(); EmitCatalogOutputIntents(emit, charge, copiedFrames);
        if (position() - intentStart != outputIntentCatalogBytes) throw new InvalidOperationException("Output intent catalog inventory mismatch.");
        EmitCatalogXmpMetadata(emit, charge);
        EmitNavigationCatalog(emit, charge);
        EmitPortfolioCatalog(emit, charge);
        EmitOptionalContentCatalog(emit, charge);
        Write(" >>\nendobj\n");
        offsets[2] = position();
        if (saveLinearization is not null)
        { EmitLinearizationObjectStart(2, offsets, position, emit, charge); Write("<< /Type /Pages /Kids ["); }
        else Write("2 0 obj\n<< /Type /Pages /Kids [", 1);
        for (var i = 0; i < pageCount; i++)
        {
            if (saveLinearization is not null)
            { EmitLinearizationReference(i + 3, position, emit, charge); Write(" 0 R "); continue; }
            var length = AppendNumber(formatted, 0, 3L + i);
            length = Append(formatted, length, i == pageCount - 1 ? " 0 R" : " 0 R ");
            Write(formatted[..length]);
        }
        var tailLength = Append(formatted, 0, "] /Count ");
        tailLength = AppendNumber(formatted, tailLength, pageCount);
        tailLength = Append(formatted, tailLength, " >>\nendobj\n");
        Write(formatted[..tailLength]);
        var contentObject = pageCount + 3 + (documentInfo is null ? 0 : 1);
        var scaleObject = checked(contentObject + contentPages + usedFontObjectCount + usedImageObjectCount + savedCopiedObjects);
        for (var i = 0; i < pageCount; i++)
        {
            var pageScaleObject = pages[i].HasFrame ? scaleObject : 0;
            if (pageScaleObject != 0) scaleObject += 2;
            if (saveLinearizationCapture is not null)
            {
                int own = !UsePatternPageScope(pages[i]) && pages[i].Content is not null ? contentObject++ : 0;
                EmitLinearizationPage(i, own, pageScaleObject,
                    checked(3 + pageCount + (documentInfo is null ? 0 : 1) + contentPages + usedFontObjectCount + usedImageObjectCount),
                    fontInventory, imageInventory, offsets, position, emit, charge, copiedFrames ?? [], formatted);
                continue;
            }
            offsets[i + 3] = position();
            var length = AppendNumber(formatted, 0, 3L + i);
            length = Append(formatted, length, " 0 obj\n<< /Type /Page /Parent 2 0 R ");
            length = AppendPageGeometry(formatted, length, pages[i], charge);
            Write(formatted[..length]); length = 0;
            EmitNavigationPageLinks(pages[i], emit, charge);
            if (UsePatternPageScope(pages[i]))
            {
                Write(formatted[..length], 1);
                if (pages[i].Geometry?.ImportedTransparencyGroup is { } scopeGroup)
                {
                    var baseObject = CopiedObjectBase(pages[i].Copied!.Batch, checked(3 + pageCount + (documentInfo is null ? 0 : 1) + contentPages + usedFontObjectCount + usedImageObjectCount), charge);
                    Write(" /Group "); EmitCopiedValue(scopeGroup, baseObject, emit, charge, copiedFrames!);
                }
                Write(" /Resources "); EmitPatternScopePageResources(pages[i], fontInventory, emit, charge, copiedFrames!);
                Write(" /Contents [");
                length = AppendObjectReference(formatted, 0, pageScaleObject);
                length = AppendObjectReference(formatted, length, pageScaleObject + 1);
                Write(formatted[..length]); Write("] >>\nendobj\n");
                continue;
            }
            if (pages[i].Copied is { } copied)
            {
                Write(formatted[..length], 1);
                var objectBase = CopiedObjectBase(copied.Batch, firstCopied, charge);
                var orderedContents = CopiedContentsRoot(copied.Contents, charge);
                if (pages[i].Geometry?.ImportedTransparencyGroup is { } importedGroup)
                { Write(" /Group "); EmitCopiedValue(importedGroup, objectBase, emit, charge, copiedFrames!); }
                Write(" /Resources ");
                EmitStampResources(pages[i], fontInventory, imageInventory, objectBase, emit, charge, copiedFrames!, operation);
                if (orderedContents.Kind != CopiedPdfKind.Null || pages[i].Content is not null || pageScaleObject != 0)
                {
                    Write(" /Contents [");
                    if (pageScaleObject != 0)
                    {
                        var wrapperLength = AppendObjectReference(formatted, 0, pageScaleObject);
                        Write(formatted[..wrapperLength]);
                    }
                    if (orderedContents.Kind == CopiedPdfKind.Array)
                    {
                        foreach (var item in orderedContents.Items)
                        { charge(1); EmitCopiedValue(item, objectBase, emit, charge, copiedFrames!); Write(" "); }
                    }
                    else if (orderedContents.Kind != CopiedPdfKind.Null)
                    { EmitCopiedValue(orderedContents, objectBase, emit, charge, copiedFrames!); Write(" "); }
                    if (pages[i].Content is not null)
                    {
                        var ownLength = AppendNumber(formatted, 0, contentObject++);
                        ownLength = Append(formatted, ownLength, " 0 R "); Write(formatted[..ownLength]);
                    }
                    if (pageScaleObject != 0)
                    {
                        var wrapperLength = AppendObjectReference(formatted, 0, pageScaleObject + 1);
                        Write(formatted[..wrapperLength]);
                    }
                    Write("]");
                }
                Write(" >>\nendobj\n");
                continue;
            }
            if (pages[i].UsesTransparency || pages[i].UsesOptionalContent || HasOptionalInventoryAnchors(pages[i], false) || pages[i].DefaultColors is not null)
            {
                Write(formatted[..length]); Write(" /Resources ");
                EmitTransparencyResources(pages[i], fontInventory, imageInventory, emit, charge, firstCopied, copiedFrames); length = 0;
            }
            else if (pages[i].Fonts is null && pages[i].Images is null) length = Append(formatted, length, " /Resources << >>");
            else
            {
                length = Append(formatted, length, " /Resources <<");
                if (pages[i].Fonts is not null)
                {
                    length = Append(formatted, length, " /Font <<"); Write(formatted[..length]);
                    for (var entry = pages[i].Fonts; entry is not null; entry = entry.Next)
                    {
                        charge(1);
                        length = Append(formatted, 0, " /F"); length = AppendNumber(formatted, length, entry.Use.Id);
                        length = Append(formatted, length, " "); length = AppendNumber(formatted, length, fontInventory![entry.Use.Id - 1].FirstObject);
                        length = Append(formatted, length, " 0 R"); Write(formatted[..length]);
                    }
                    length = Append(formatted, 0, " >>");
                }
                if (pages[i].Images is not null)
                {
                    length = Append(formatted, length, " /XObject <<"); Write(formatted[..length]);
                    for (var entry = pages[i].Images; entry is not null; entry = entry.Next)
                    {
                        charge(1);
                        length = Append(formatted, 0, " /Im"); length = AppendNumber(formatted, length, entry.Use.Id);
                        length = Append(formatted, length, " "); length = AppendNumber(formatted, length, imageInventory![entry.Use.Id - 1].Object);
                        length = Append(formatted, length, " 0 R"); Write(formatted[..length]);
                    }
                    length = Append(formatted, 0, " >>");
                }
                length = Append(formatted, length, " >>");
            }
            if (contentPages != 0) { CheckBoundary(cancellationToken, started, deadline, operation); ChargeContentWork(1, ref work, operation); }
            if (pageScaleObject != 0)
            {
                length = Append(formatted, length, " /Contents [");
                length = AppendObjectReference(formatted, length, pageScaleObject);
                if (pages[i].Content is not null) length = AppendObjectReference(formatted, length, contentObject++);
                length = AppendObjectReference(formatted, length, pageScaleObject + 1);
                length = Append(formatted, length, "]");
            }
            else if (contentPages != 0 && pages[i].Content is not null)
            {
                length = Append(formatted, length, " /Contents ");
                length = AppendNumber(formatted, length, contentObject++);
                length = Append(formatted, length, " 0 R");
            }
            length = Append(formatted, length, " >>\nendobj\n");
            Write(formatted[..length], 1);
        }
        if (documentInfo is not null)
        {
            offsets[pageCount + 3] = position();
            int infoLength;
            if (saveLinearization is not null)
            { EmitLinearizationObjectStart(pageCount + 3, offsets, position, emit, charge); infoLength = Append(formatted, 0, "<<"); }
            else { infoLength = AppendNumber(formatted, 0, 3L + pageCount); infoLength = Append(formatted, infoLength, " 0 obj\n<<"); }
            Write(formatted[..infoLength], 1);
            InfoText("Title", documentInfo.Title); InfoText("Author", documentInfo.Author);
            InfoText("Subject", documentInfo.Subject); InfoText("Keywords", documentInfo.Keywords);
            InfoText("Creator", documentInfo.Creator); InfoText("Producer", documentInfo.Producer);
            InfoText("CreationDate", documentInfo.CreationDate, true); InfoText("ModDate", documentInfo.ModificationDate, true);
            Write(" >>\nendobj\n");
        }
        contentObject = pageCount + 3 + (documentInfo is null ? 0 : 1);
        for (var i = 0; contentPages != 0 && i < pageCount; i++)
        {
            CheckBoundary(cancellationToken, started, deadline, operation);
            ChargeContentWork(1, ref work, operation);
            if (pages[i].Content is not { } content) continue;
            if (UsePatternPageScope(pages[i])) continue;
            offsets[contentObject] = position();
            int length;
            if (saveLinearization is not null)
            { EmitLinearizationObjectStart(contentObject++, offsets, position, emit, charge); length = Append(formatted, 0, "<< /Length "); }
            else { length = AppendNumber(formatted, 0, contentObject++); length = Append(formatted, length, " 0 obj\n<< /Length "); }
            length = AppendNumber(formatted, length, EncryptedStreamLength(content.Bytes));
            if (compression == PdfContentCompression.Flate) length = Append(formatted, length, " /Filter /FlateDecode");
            length = Append(formatted, length, " >>\nstream\n");
            Write(formatted[..length], 1);
            EncryptedStreamScope? encryptedStream=null;Exception? streamFailure=null;
            try
            {
                encryptedStream=BeginEncryptedStream(content.Bytes,raw);
                if (compression == PdfContentCompression.Flate)
                {
                    EncodedContent encoded;
                    if(encryptedStream is null)
                    {
                        encoded=EncodeContent(content,destination,outputLimit-position(),ref work,cancellationToken,started,deadline,operation);
                        advance(encoded.Bytes);
                    }
                    else
                    {
                        saveEncryption!.Work(64);saveEncryption.Reserve(256);
                        try
                        {
                            using var adapter=new EncryptedStreamAdapter(encryptedStream);
                            encoded=EncodeContent(content,adapter,outputLimit-position(),ref work,cancellationToken,started,deadline,operation);
                        }
                        finally{saveEncryption.Release(256);}
                    }
                    if(encoded.Bytes!=content.Bytes||encoded.Trailer!=content.EncodedTrailer)
                        throw new PdfException("MalformedInput",operation,featureId:"PDF-002");
                }
                else
                {
                    TextFragment payloadText=encryptedStream is null?emit:encryptedStream.Text;
                    for(var chunk=content.First;chunk is not null;chunk=chunk.Next)
                    for(var j=0;j<chunk.Count;j++)
                    {
                        CheckBoundary(cancellationToken,started,deadline,operation);
                        ChargeContentWork(1,ref work,operation);
                        if(chunk.Commands[j].Operator is VectorOperator.Text or VectorOperator.Paragraph)
                        {EmitTextCommand(chunk.Commands[j],payloadText,ref work,operation);continue;}
                        if(chunk.Commands[j].Operator==VectorOperator.Image)
                        {EmitImageCommand(chunk.Commands[j],payloadText,ref work,operation);continue;}
                        var expected=CommandLength(chunk.Commands[j],ref work);
                        ChargeContentWork(expected,ref work,operation);
                        length=FormatCommand(chunk.Commands[j],formatted);
                        if(length!=expected)throw new InvalidOperationException("Content formatting length mismatch.");
                        payloadText(formatted[..length]);
                    }
                }
                encryptedStream?.Complete();
            }
            catch(Exception error){streamFailure=error;throw;}
            finally{encryptedStream?.Dispose(streamFailure);}
            Write("\nendstream\nendobj\n");
        }
        if (fontInventory is not null)
            foreach (var entry in fontInventory) { charge(1); EmitFontObjects(entry, offsets, position, emit, raw, charge, operation); }
        if (imageInventory is not null)
            foreach (var entry in imageInventory) { charge(1); EmitImageObject(entry, offsets, position, emit, entry.Compressed ? compressedRaw : raw, charge, operation); }
        if (copiedBatches is not null)
            EmitCopiedObjects(checked(3 + pageCount + (documentInfo is null ? 0 : 1)
                + contentPages + usedFontObjectCount + usedImageObjectCount), offsets!, position,
                emit, raw, charge, copiedFrames!);
        if (ScaleObjectCount != 0)
            EmitPageScaleObjects(checked(3 + pageCount + (documentInfo is null ? 0 : 1)
                + contentPages + usedFontObjectCount + usedImageObjectCount + savedCopiedObjects),
                offsets!, position, emit, charge, raw);
        EmitPatternPageScopeObjects(offsets!, position, emit, destination, compression, outputLimit, fontInventory, imageInventory, copiedFrames!, charge, advance, cancellationToken, started, deadline, ref work);
        if (transparencyObjectCount != 0)
            EmitTransparencyObjects(offsets!, position, emit, destination, compression, outputLimit, fontInventory, imageInventory, charge, advance, cancellationToken, started, deadline, ref work);
        EmitXmpStream(offsets!, position, emit, raw, compression, charge);
        EmitNavigationObjects(offsets!, position, emit, copiedFrames ?? [], charge);
        EmitAttachmentObjects(offsets!, position, emit, raw, charge);
        EmitPortfolioObject(offsets!, position, emit, charge);
        EmitOptionalContentObjects(offsets!, position, emit, charge);
        EmitEncryptionDescriptor(offsets!,position,emit,charge);
        saveLinearizationCapture?.End(position());
        // Linearized staging owns only typed objects. Its frozen two xrefs and
        // trailers are produced later; a baseline has no alias/xref array yet.
        if (saveLinearizationCapture is not null) return;
        var xrefOffset = position();
        var headerLength = Append(formatted, 0, "xref\n0 ");
        headerLength = AppendNumber(formatted, headerLength, offsets.Length);
        headerLength = Append(formatted, headerLength, "\n");
        Write(formatted[..headerLength]);
        Write(formatted[..FormatOptimizationOffset(formatted,0,0)],1);
        for (var i = 1; i < offsets.Length; i++)
        {
            if (offsets[i] > 9_999_999_999L) throw Unsupported(operation);
            var length = FormatOptimizationOffset(formatted,i,offsets[i]);
            Write(formatted[..length], 1);
        }
        var trailerLength = Append(formatted, 0, "trailer\n<< /Size ");
        trailerLength = AppendNumber(formatted, trailerLength, offsets.Length);
        trailerLength = Append(formatted, trailerLength, " /Root 1 0 R");
        if (documentInfo is not null)
        {
            trailerLength = Append(formatted, trailerLength, " /Info ");
            trailerLength = AppendNumber(formatted, trailerLength, 3L + pageCount);
            trailerLength = Append(formatted, trailerLength, " 0 R");
        }
        if(saveEncryption is not null)
        {
            Write(formatted[..trailerLength],1);
            EmitEncryptionTrailer(emit,charge);
            trailerLength=0;
        }
        trailerLength = Append(formatted, trailerLength, " >>\nstartxref\n");
        trailerLength = AppendNumber(formatted, trailerLength, xrefOffset);
        trailerLength = Append(formatted, trailerLength, "\n%%EOF\n");
        Write(formatted[..trailerLength], 1);

        }
        finally
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(formatted));
            liveStorage -= held;
        }
        void Write(ReadOnlySpan<char> text, int visits = 0)
        { if (visits != 0) charge(visits); emit(text); }
        void InfoText(string key, string? value, bool ascii = false)
        {
            if (value is null) return;
            emit(" /"); emit(key); emit(" "); EmitNavigationText(value, ascii, emit, charge);
        }
    }
}
