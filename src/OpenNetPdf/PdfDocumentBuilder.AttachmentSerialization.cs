namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private AttachmentDefinition[] savedAttachments = [];
    private int attachmentTreeObject;
    private long attachmentTreeObjectBytes, attachmentPlanStorage;
    private bool attachmentObjectsPrepared;
    private const string AttachmentStreamEnd = "\nendstream\nendobj\n";
    private enum AttachmentObjectKind { Tree, FileSpecification, Payload }
    private struct AttachmentOutputCursor
    { internal int Stage, Index, TextOffset; internal PortfolioOutputCursor Portfolio; internal SaveStringValue String; }

    private int NumberAttachmentInventory(int nextObject, Action<long> charge, string operation)
    {
        ReleaseAttachmentPlan();
        if (attachmentCount == 0) return NumberNativeAttachmentInventory(nextObject, charge, operation);
        long authored = 0;
        for (var item = attachments; item is not null; item = item.Next) { charge(1); if (item.Native is null) authored++; }
        long next = checked((long)nextObject + 1 + 2L * authored);
        RequireCapacity(options.MaxIndirectObjects, next - 1, "MaxIndirectObjects", operation);
        if (next > int.MaxValue) throw ContentLimit("MaxIndirectObjects", operation);
        long storage = ImportArrayStorage(attachmentCount, IntPtr.Size);
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, storage, "MaxAccountedStorageBytes", operation);
        liveStorage += storage; attachmentPlanStorage = storage;
        try
        {
            charge(attachmentCount); savedAttachments = new AttachmentDefinition[attachmentCount];
            attachmentTreeObject = nextObject++;
            var item = attachments;
            for (int i = 0; i < savedAttachments.Length; i++)
            {
                charge(1);
                if (item is null) throw new InvalidOperationException("Attachment inventory changed during save.");
                savedAttachments[i] = item;
                if (item.Native is null) { item.FileSpecificationObject = nextObject++; item.PayloadObject = nextObject++; }
                item.FileSpecificationObjectBytes = item.PayloadObjectBytes = 0;
                item = item.Next;
            }
            if (item is not null) throw new InvalidOperationException("Attachment inventory changed during save.");
            nextObject = NumberNativeAttachmentInventory(nextObject, charge, operation);
            foreach (var saved in savedAttachments)
            {
                charge(1); if (saved.Native is null) continue;
                saved.FileSpecificationObject = CopiedOutputNumber(saved.Native.Target!, 0);
                saved.PayloadObject = CopiedOutputNumber(saved.NativePayload!.Object, 0);
            }
            return nextObject;
        }
        catch { ReleaseAttachmentPlan(); throw; }
    }

    private void PreflightAttachmentObjects(Action<long> charge, string operation)
    {
        if (attachmentObjectsPrepared) return;
        PreflightNativeAttachmentObjects(charge, operation);
        if (savedAttachments.Length == 0) return;
        ReservePatternWriter(operation);
        try
        {
            attachmentTreeObjectBytes = CountAttachmentHeader(AttachmentObjectKind.Tree, null, charge);
            long plannedPayloadBytes = nativeAttachmentPayloadBytes;
            foreach (var item in savedAttachments)
            {
                charge(1);
                if (item.Native is not null) continue;
                RequireCapacity(options.MaxContentBytesPerStream, item.Length, "MaxContentBytesPerStream", operation);
                RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes - plannedPayloadBytes,
                    item.Length, "MaxLifetimeContentBytes", operation);
                plannedPayloadBytes = checked(plannedPayloadBytes + item.Length);
                long bytes = 0;
                for (var chunk = item.First; chunk is not null; chunk = chunk.Next)
                {
                    charge(1);
                    if (chunk.Count is < 0 or > 1024 || chunk.Count > chunk.Bytes.Length)
                        throw new InvalidOperationException("Attachment chunk extent was not admitted.");
                    charge(chunk.Count); bytes = checked(bytes + chunk.Count);
                }
                if (bytes != item.Length) throw new InvalidOperationException("Attachment payload inventory mismatch.");
                item.FileSpecificationObjectBytes = CountAttachmentHeader(AttachmentObjectKind.FileSpecification, item, charge);
                item.PayloadObjectBytes = checked(CountAttachmentHeader(AttachmentObjectKind.Payload, item, charge)
                    + EncryptedStreamLength(item.Length) + AttachmentStreamEnd.Length);
            }
            attachmentObjectsPrepared = true;
        }
        finally { liveStorage -= PatternWriterScratch; }
    }

    private long CountAttachmentHeader(AttachmentObjectKind kind, AttachmentDefinition? item, Action<long> charge)
    {
        bool previousDryRun = saveLinearizationDryRun; saveLinearizationDryRun = true;
        try
        {
            Span<char> buffer = stackalloc char[256];
            var cursor = new AttachmentOutputCursor { TextOffset = -1 };
            long bytes = 0;
            for (int length = FormatAttachmentFragment(kind, item, ref cursor, buffer, charge); length != 0;
                length = FormatAttachmentFragment(kind, item, ref cursor, buffer, charge))
            { if (length < 0) bytes = checked(bytes + CountSaveString(TakeSaveString(ref cursor.String), charge));
              else { charge(length); bytes = checked(bytes + length); } }
            return bytes;
        }
        finally { saveLinearizationDryRun = previousDryRun; }
    }

    private void EmitAttachmentObjects(long[] offsets, Func<long> position, TextFragment emit,
        ByteFragment raw, Action<long> charge)
    {
        if (savedAttachments.Length == 0) { EmitNativeAttachmentObjects(offsets, position, emit, raw, charge); return; }
        if (!attachmentObjectsPrepared) throw new InvalidOperationException("Attachment save plan was not prepared.");
        ReservePatternWriter("Save");
        try
        {
            Span<char> buffer = stackalloc char[256];
            int slots = checked(1 + 2 * savedAttachments.Length);
            for (int slot = 0; slot < slots; slot++)
            {
                charge(1);
                var kind = AttachmentSlot(slot, out var item, out int number, out long expected);
                if (item?.Native is not null) continue;
                offsets[number] = position();
                var cursor = new AttachmentOutputCursor { TextOffset = -1 };
                for (int length = FormatAttachmentFragment(kind, item, ref cursor, buffer, charge); length != 0;
                    length = FormatAttachmentFragment(kind, item, ref cursor, buffer, charge))
                { EmitSaveFragment(length, buffer, TakeSaveString(ref cursor.String), emit, charge); }
                if (kind == AttachmentObjectKind.Payload)
                {
                    EncryptedStreamScope? encrypted = null; Exception? primary = null;
                    try
                    {
                        encrypted = BeginEncryptedStream(item!.Length, raw);
                        ByteFragment output = encrypted is null ? raw : encrypted.Write;
                        long payloadBytes = 0;
                        for (var chunk = item!.First; chunk is not null; chunk = chunk.Next)
                        {
                            charge(1);
                            charge(chunk.Count); output(chunk.Bytes.AsSpan(0, chunk.Count));
                            payloadBytes = checked(payloadBytes + chunk.Count);
                        }
                        if (payloadBytes != item.Length) throw new InvalidOperationException("Attachment payload inventory mismatch.");
                        encrypted?.Complete();
                    }
                    catch (Exception error) { primary = error; throw; }
                    finally { encrypted?.Dispose(primary); }
                    emit(AttachmentStreamEnd);
                }
                if (position() - offsets[number] != expected) throw new InvalidOperationException("Attachment object inventory mismatch.");
            }
        }
        finally { liveStorage -= PatternWriterScratch; }
        EmitNativeAttachmentObjects(offsets, position, emit, raw, charge);
    }

    private async ValueTask WriteAttachmentObjectsAsync(BlankAsyncWriter writer, long[] offsets)
    {
        AttachmentDefinition? item = null; AttachmentChunk? chunk = null;
        bool reserved = false; Action<long>? charge = null;
        try
        {
            if (savedAttachments.Length == 0) { await WriteNativeAttachmentObjectsAsync(writer, offsets).ConfigureAwait(false); return; }
            if (!attachmentObjectsPrepared) throw new InvalidOperationException("Attachment save plan was not prepared.");
            ReservePatternWriter("SaveAsync"); reserved = true;
            charge = writer.ChargeGeometry;
            int slots = checked(1 + 2 * savedAttachments.Length);
            for (int slot = 0; slot < slots; slot++)
            {
                writer.ChargeGeometry(1);
                var kind = AttachmentSlot(slot, out item, out int number, out long expected);
                if (item?.Native is not null) continue;
                offsets[number] = writer.BytesWritten;
                var cursor = new AttachmentOutputCursor { TextOffset = -1 };
                for (int length = FormatAttachmentFragment(kind, item, ref cursor, writer.Characters!, charge); length != 0;
                    length = FormatAttachmentFragment(kind, item, ref cursor, writer.Characters!, charge))
                {
                    await WriteSaveFragmentAsync(length, TakeSaveString(ref cursor.String), writer).ConfigureAwait(false);
                }
                if (kind == AttachmentObjectKind.Payload)
                {
                    AsyncEncryptedStreamScope? encrypted = null; Exception? primary = null;
                    try
                    {
                        encrypted = await BeginEncryptedStreamAsync(item!.Length, writer).ConfigureAwait(false);
                        long payloadBytes = 0;
                        for (chunk = item!.First; chunk is not null; chunk = chunk.Next)
                        {
                            writer.ChargeGeometry(1);
                            writer.ChargeGeometry(chunk.Count);
                            chunk.Bytes.AsSpan(0, chunk.Count).CopyTo(writer.Bytes!);
                            if (encrypted is null) await WriteAsyncRawFont(writer, writer.Bytes!, chunk.Count).ConfigureAwait(false);
                            else await encrypted.WriteAsync(writer.Bytes!.AsMemory(0, chunk.Count)).ConfigureAwait(false);
                            payloadBytes = checked(payloadBytes + chunk.Count);
                        }
                        if (payloadBytes != item.Length) throw new InvalidOperationException("Attachment payload inventory mismatch.");
                        if (encrypted is not null) await encrypted.CompleteAsync().ConfigureAwait(false);
                    }
                    catch (Exception error) { primary = error; throw; }
                    finally { encrypted?.Dispose(primary); }
                    await WriteAsyncLiteral(writer, AttachmentStreamEnd).ConfigureAwait(false);
                }
                if (writer.BytesWritten - offsets[number] != expected) throw new InvalidOperationException("Attachment object inventory mismatch.");
                item = null;
            }
            await WriteNativeAttachmentObjectsAsync(writer, offsets).ConfigureAwait(false);
        }
        finally
        {
            item = null; chunk = null; charge = null; writer = null!; offsets = null!;
            if (reserved) liveStorage -= PatternWriterScratch;
        }
    }

    private AttachmentObjectKind AttachmentSlot(int slot, out AttachmentDefinition? item, out int number, out long bytes)
    {
        if (slot == 0) { item = null; number = attachmentTreeObject; bytes = attachmentTreeObjectBytes; return AttachmentObjectKind.Tree; }
        item = savedAttachments[(slot - 1) / 2];
        bool file = (slot & 1) != 0;
        number = file ? item.FileSpecificationObject : item.PayloadObject;
        bytes = file ? item.FileSpecificationObjectBytes : item.PayloadObjectBytes;
        return file ? AttachmentObjectKind.FileSpecification : AttachmentObjectKind.Payload;
    }

    // Syntax and complete borrowed string events share count, sync and async
    // consumers. Names remain bounded chunks; string producers bound their work.
    private int FormatAttachmentFragment(AttachmentObjectKind kind, AttachmentDefinition? item,
        ref AttachmentOutputCursor cursor, Span<char> buffer, Action<long> charge)
    {
        if (kind == AttachmentObjectKind.Tree) return FormatAttachmentTree(ref cursor, buffer);
        if (kind == AttachmentObjectKind.FileSpecification)
        {
            while (true)
            {
                switch (cursor.Stage)
                {
                    case 0:
                        cursor.Stage = 1;
                        return Append(buffer, AppendLinearizationObjectNumber(buffer, 0, item!.FileSpecificationObject), " 0 obj\n<< /Type /Filespec /F ");
                    case 1: return FormatAttachmentText(item!.FallbackFileName, true, ref cursor, 2, buffer);
                    case 2: cursor.Stage = 3; return Append(buffer, 0, " /UF ");
                    case 3: return FormatAttachmentText(item!.FileName, false, ref cursor, 4, buffer);
                    case 4:
                        cursor.Stage = 5;
                        int length = Append(buffer, 0, " /EF << /F ");
                        length = AppendLinearizationObjectReference(buffer, length, item!.PayloadObject);
                        length = Append(buffer, length, " /UF ");
                        length = AppendLinearizationObjectReference(buffer, length, item.PayloadObject);
                        return Append(buffer, length, " >>");
                    case 5:
                        cursor.Stage = item!.Description is null ? 7 : 6;
                        if (item.Description is not null) return Append(buffer, 0, " /Desc ");
                        break;
                    case 6: return FormatAttachmentText(item!.Description!, false, ref cursor, 7, buffer);
                    case 7:
                        int fragment = FormatPortfolioItemFragment(item!, ref cursor.Portfolio, buffer, charge);
                        if (fragment != 0) { if (fragment < 0) cursor.String = TakeSaveString(ref cursor.Portfolio.String); return fragment; }
                        cursor.Portfolio = default; cursor.Stage = 8; break;
                    case 8: cursor.Stage = 9; return Append(buffer, 0, " >>\nendobj\n");
                    default: return 0;
                }
            }
        }
        while (true)
        {
            switch (cursor.Stage)
            {
                case 0:
                    cursor.Stage = 1;
                    int length = AppendLinearizationObjectNumber(buffer, 0, item!.PayloadObject);
                    length = Append(buffer, length, " 0 obj\n<< /Type /EmbeddedFile /Length ");
                    return AppendNumber(buffer, length, EncryptedStreamLength(item.Length));
                case 1:
                    cursor.Stage = item!.MediaType is null ? 3 : 2;
                    if (item.MediaType is not null) return Append(buffer, 0, " /Subtype /");
                    break;
                case 2: return FormatAttachmentMime(item!.MediaType!, ref cursor, buffer);
                case 3:
                    cursor.Stage = 4;
                    return AppendNumber(buffer, Append(buffer, 0, " /Params << /Size "), item!.Length);
                case 4:
                    cursor.Stage = item!.CreationDate is null ? 6 : 5;
                    if (item.CreationDate is not null) return Append(buffer, 0, " /CreationDate ");
                    break;
                case 5: return FormatAttachmentText(item!.CreationDate!, true, ref cursor, 6, buffer);
                case 6:
                    cursor.Stage = item!.ModificationDate is null ? 8 : 7;
                    if (item.ModificationDate is not null) return Append(buffer, 0, " /ModDate ");
                    break;
                case 7: return FormatAttachmentText(item!.ModificationDate!, true, ref cursor, 8, buffer);
                case 8: cursor.Stage = 9; return Append(buffer, 0, " >> >>\nstream\n");
                default: return 0;
            }
        }
    }

    private int FormatAttachmentTree(ref AttachmentOutputCursor cursor, Span<char> buffer)
    {
        while (true)
        {
            switch (cursor.Stage)
            {
                case 0:
                    cursor.Stage = 1;
                    return Append(buffer, AppendLinearizationObjectNumber(buffer, 0, attachmentTreeObject), " 0 obj\n<< /Names [");
                case 1:
                    cursor.Stage = cursor.Index < savedAttachments.Length ? 2 : 5;
                    return Append(buffer, 0, cursor.Stage == 2 ? " " : " ] /Limits [");
                case 2: return FormatAttachmentText(savedAttachments[cursor.Index].Name, false, ref cursor, 3, buffer);
                case 3:
                    cursor.Stage = 4;
                    return AppendLinearizationObjectReference(buffer, Append(buffer, 0, " "), savedAttachments[cursor.Index].FileSpecificationObject);
                case 4: cursor.Index++; cursor.Stage = 1; return Append(buffer, 0, " ");
                case 5: return FormatAttachmentText(savedAttachments[0].Name, false, ref cursor, 6, buffer);
                case 6: cursor.Stage = 7; return Append(buffer, 0, " ");
                case 7: return FormatAttachmentText(savedAttachments[^1].Name, false, ref cursor, 8, buffer);
                case 8: cursor.Stage = 9; return Append(buffer, 0, "] >>\nendobj\n");
                default: return 0;
            }
        }
    }

    private static int FormatAttachmentText(string text, bool ascii, ref AttachmentOutputCursor cursor,
        int nextStage, Span<char> buffer)
    {
        cursor.String = new(Text: text, Ascii: ascii);
        cursor.Stage = nextStage; cursor.TextOffset = -1;
        return -1;
    }

    private static int FormatAttachmentMime(string media, ref AttachmentOutputCursor cursor, Span<char> buffer)
    {
        const string hex = "0123456789ABCDEF";
        if (cursor.TextOffset < 0) cursor.TextOffset = 0;
        int end = Math.Min(media.Length, cursor.TextOffset + 64), length = 0;
        for (; cursor.TextOffset < end; cursor.TextOffset++)
        {
            char value = media[cursor.TextOffset];
            if (value > 127) throw new InvalidOperationException("Attachment MIME name was not admitted as ASCII.");
            if (value <= 32 || value is '#' or '/' or '%' or '(' or ')' or '<' or '>' or '[' or ']' or '{' or '}')
            { buffer[length++] = '#'; buffer[length++] = hex[value >> 4]; buffer[length++] = hex[value & 15]; }
            else buffer[length++] = value;
        }
        if (cursor.TextOffset == media.Length) { cursor.TextOffset = -1; cursor.Stage = 3; }
        return length;
    }

    private void ReleaseAttachmentPlan()
    {
        ReleaseNativeAttachmentPlan();
        AttachmentDefinition[]? previous = savedAttachments; savedAttachments = [];
        attachmentTreeObject = 0; attachmentTreeObjectBytes = 0; attachmentObjectsPrepared = false;
        foreach (var item in previous)
        {
            if (item is null) continue;
            item.FileSpecificationObject = item.PayloadObject = 0;
            item.FileSpecificationObjectBytes = item.PayloadObjectBytes = 0;
        }
        previous = null;
        long released = attachmentPlanStorage; attachmentPlanStorage = 0; liveStorage -= released;
    }
}
