using System.Runtime.CompilerServices;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private CopiedAttachmentNode[] savedNativeAttachments = [];
    private CopiedEmitFrame[]? nativeAttachmentFrames;
    private long nativeAttachmentPlanStorage, nativeAttachmentPayloadBytes;
    private bool nativeAttachmentObjectsPrepared;

    private int NumberNativeAttachmentInventory(int nextObject, Action<long> charge, string operation)
    {
        ReleaseNativeAttachmentPlan();
        if (attachmentImports is null && portfolio?.Native is null) return nextObject;
        int frameCapacity = AttachmentNativeFrameCapacity(charge);
        long framesStorage = ImportArrayStorage(frameCapacity, Unsafe.SizeOf<CopiedEmitFrame>());
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, framesStorage, "MaxAccountedStorageBytes", operation);
        liveStorage += framesStorage; nativeAttachmentPlanStorage = framesStorage;
        try
        {
            charge(frameCapacity); nativeAttachmentFrames = new CopiedEmitFrame[frameCapacity];
            MarkNativeAttachments(charge, nativeAttachmentFrames, collection: portfolio?.Native);
            // Pay the bounded cleanup traversal before its nonthrowing ownership
            // release, so cancellation cannot interrupt a half-refunded graph.
            for (var batch = attachmentImports; batch is not null; batch = batch.Next)
            {
                charge(1);
                foreach (var node in batch.Nodes) charge(1);
            }
            ReleaseUnreachableNativeAttachments();
            int count = 0;
            for (var batch = attachmentImports; batch is not null; batch = batch.Next)
                foreach (var node in batch.Nodes)
                {
                    charge(1); node.Object.SaveObject = 0;
                    if (node.Reachable) count = checked(count + 1);
                }
            long next = checked((long)nextObject + count);
            RequireCapacity(options.MaxIndirectObjects, next - 1, "MaxIndirectObjects", operation);
            if (next > int.MaxValue) throw ContentLimit("MaxIndirectObjects", operation);
            long inventoryStorage = ImportArrayStorage(count, IntPtr.Size);
            RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, inventoryStorage, "MaxAccountedStorageBytes", operation);
            liveStorage += inventoryStorage; nativeAttachmentPlanStorage += inventoryStorage;
            savedNativeAttachments = new CopiedAttachmentNode[count];
            int index = 0;
            for (var batch = attachmentImports; batch is not null; batch = batch.Next)
                foreach (var node in batch.Nodes)
                {
                    charge(1); if (!node.Reachable) continue;
                    savedNativeAttachments[index++] = node;
                    node.Object.SaveObject = nextObject++; node.ObjectBytes = 0;
                }
            return nextObject;
        }
        catch { ReleaseNativeAttachmentPlan(); throw; }
    }

    private void PreflightNativeAttachmentObjects(Action<long> charge, string operation)
    {
        if (nativeAttachmentObjectsPrepared || savedNativeAttachments.Length == 0) return;
        ReservePatternWriter(operation);
        bool previousDryRun = saveLinearizationDryRun; saveLinearizationDryRun = true;
        try
        {
            long payloadBytes = 0;
            foreach (var node in savedNativeAttachments)
            {
                charge(1);
                if (node.Object.Stream is { } stream)
                {
                    if (!node.Payload || node.Object.StreamKind != CopiedPdfStreamKind.EmbeddedFile)
                        throw new InvalidOperationException("Attachment native stream role was not admitted.");
                    RequireCapacity(options.MaxContentBytesPerStream, stream.LongLength, "MaxContentBytesPerStream", operation);
                    RequireCapacity(options.MaxLifetimeContentBytes - lifetimeContentBytes - payloadBytes,
                        stream.LongLength, "MaxLifetimeContentBytes", operation);
                    payloadBytes = checked(payloadBytes + stream.LongLength);
                }
                long bytes = 0;
                EmitNativeAttachmentObject(node, text => bytes = checked(bytes + text.Length),
                    raw => bytes = checked(bytes + raw.Length), charge);
                node.ObjectBytes = bytes;
            }
            nativeAttachmentPayloadBytes = payloadBytes;
            nativeAttachmentObjectsPrepared = true;
        }
        finally { saveLinearizationDryRun = previousDryRun; liveStorage -= PatternWriterScratch; }
    }

    private void EmitNativeAttachmentObjects(long[] offsets, Func<long> position,
        TextFragment emit, ByteFragment raw, Action<long> charge)
    {
        if (savedNativeAttachments.Length == 0) return;
        if (!nativeAttachmentObjectsPrepared) throw new InvalidOperationException("Native attachment save plan was not prepared.");
        ReservePatternWriter("Save");
        try
        {
            foreach (var node in savedNativeAttachments)
            {
                charge(1); int number = node.Object.SaveObject;
                offsets[number] = position();
                EmitNativeAttachmentObject(node, emit, raw, charge);
                if (position() - offsets[number] != node.ObjectBytes)
                    throw new InvalidOperationException("Native attachment object inventory mismatch.");
            }
        }
        finally { liveStorage -= PatternWriterScratch; }
    }

    // This same emitter supplies the preflight byte count and synchronous output.
    private void EmitNativeAttachmentObject(CopiedAttachmentNode node, TextFragment emit,
        ByteFragment raw, Action<long> charge)
    {
        Span<char> header = stackalloc char[64];
        int length = Append(header, AppendLinearizationObjectNumber(header, 0, node.Object.SaveObject), " 0 obj\n");
        emit(header[..length]);
        var item = NativeFileSpecification(node.Object, charge);
        if (item is null || portfolio?.Native is not null)
            EmitNativeAttachmentHeaderValue(node, emit, charge);
        else
        {
            if (node.Object.Value.Kind != CopiedPdfKind.Dictionary)
                throw new InvalidOperationException("Native Filespec is not a dictionary.");
            emit("<<");
            foreach (var entry in node.Object.Value.Entries)
            {
                charge(1); if (CopiedKey(entry.Name, "CI", charge)) continue;
                emit(" "); EmitCopiedName(entry.Name, emit, charge); emit(" ");
                EmitNativeAttachmentValue(entry.Value, emit, charge);
            }
            Span<char> buffer = stackalloc char[256];
            var cursor = new PortfolioOutputCursor { TextOffset = -1 };
            for (int count = FormatPortfolioItemFragment(item, ref cursor, buffer, charge); count != 0;
                count = FormatPortfolioItemFragment(item, ref cursor, buffer, charge))
            { EmitSaveFragment(count, buffer, TakeSaveString(ref cursor.String), emit, charge); }
            cursor = default; emit(" >>");
        }
        if (node.Object.Stream is { } stream)
        {
            emit("\nstream\n");
            EncryptedStreamScope? encrypted = null; Exception? primary = null;
            try
            {
                encrypted = BeginEncryptedStream(stream.Length, raw);
                for (int at = 0; at < stream.Length;)
                {
                    int count = Math.Min(1024, stream.Length - at); charge(count);
                    if (encrypted is null) raw(stream.AsSpan(at, count)); else encrypted.Write(stream.AsSpan(at, count)); at += count;
                }
                encrypted?.Complete();
            }
            catch (Exception error) { primary = error; throw; }
            finally { encrypted?.Dispose(primary); }
            emit("\nendstream");
        }
        emit("\nendobj\n");
    }

    private async ValueTask WriteNativeAttachmentObjectsAsync(BlankAsyncWriter writer, long[] offsets)
    {
        CopiedAttachmentNode? node = null;
        AttachmentDefinition? item = null;
        byte[]? stream = null;
        bool reserved = false;
        try
        {
            if (savedNativeAttachments.Length == 0) return;
            if (!nativeAttachmentObjectsPrepared) throw new InvalidOperationException("Native attachment save plan was not prepared.");
            ReservePatternWriter("SaveAsync"); reserved = true;
            for (int index = 0; index < savedNativeAttachments.Length; index++)
            {
                node = savedNativeAttachments[index]; writer.ChargeGeometry(1);
                await StartAsyncFontObject(writer, offsets, node.Object.SaveObject).ConfigureAwait(false);
                item = NativeFileSpecification(node.Object, writer.ChargeGeometry);
                if (item is null || portfolio?.Native is not null)
                    await WriteNativeAttachmentHeaderValueAsync(node, writer).ConfigureAwait(false);
                else
                {
                    if (node.Object.Value.Kind != CopiedPdfKind.Dictionary)
                        throw new InvalidOperationException("Native Filespec is not a dictionary.");
                    await WriteAsyncLiteral(writer, "<<").ConfigureAwait(false);
                    foreach (var entry in node.Object.Value.Entries)
                    {
                        writer.ChargeGeometry(1); if (CopiedKey(entry.Name, "CI", writer.ChargeGeometry)) continue;
                        await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                        await WriteCopiedNameAsync(writer, entry.Name).ConfigureAwait(false);
                        await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                        await WriteNativeAttachmentValueAsync(entry.Value, writer).ConfigureAwait(false);
                    }
                    var cursor = new PortfolioOutputCursor { TextOffset = -1 };
                    try
                    {
                        for (int count = FormatPortfolioItemFragment(item, ref cursor, writer.Characters!, writer.ChargeGeometry); count != 0;
                            count = FormatPortfolioItemFragment(item, ref cursor, writer.Characters!, writer.ChargeGeometry))
                        {
                            await WriteSaveFragmentAsync(count, TakeSaveString(ref cursor.String), writer).ConfigureAwait(false);
                        }
                    }
                    finally { cursor = default; }
                    await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
                }
                stream = node.Object.Stream;
                if (stream is not null)
                {
                    await WriteAsyncLiteral(writer, "\nstream\n").ConfigureAwait(false);
                    AsyncEncryptedStreamScope? encrypted = null; Exception? primary = null;
                    try
                    {
                    encrypted = await BeginEncryptedStreamAsync(stream.Length, writer).ConfigureAwait(false);
                    for (int at = 0; at < stream.Length;)
                    {
                        int count = Math.Min(Math.Min(1024, writer.Bytes!.Length), stream.Length - at);
                        if (count == 0) throw new InvalidOperationException("Native attachment writer workspace is empty.");
                        writer.ChargeGeometry(count);
                        stream.AsSpan(at, count).CopyTo(writer.Bytes);
                        if (encrypted is null) await WriteAsyncRawFont(writer, writer.Bytes, count).ConfigureAwait(false);
                        else await encrypted.WriteAsync(writer.Bytes.AsMemory(0, count)).ConfigureAwait(false); at += count;
                    }
                    if (encrypted is not null) await encrypted.CompleteAsync().ConfigureAwait(false);
                    }
                    catch (Exception error) { primary = error; throw; }
                    finally { encrypted?.Dispose(primary); }
                    await WriteAsyncLiteral(writer, "\nendstream").ConfigureAwait(false);
                }
                await WriteAsyncLiteral(writer, "\nendobj\n").ConfigureAwait(false);
                if (writer.BytesWritten - offsets[node.Object.SaveObject] != node.ObjectBytes)
                    throw new InvalidOperationException("Native attachment object inventory mismatch.");
                stream = null; item = null; node = null;
            }
        }
        finally
        {
            stream = null; item = null; node = null; writer = null!; offsets = null!;
            if (reserved) liveStorage -= PatternWriterScratch;
        }
    }

    private void EmitNativeAttachmentValue(CopiedPdfValue value, TextFragment emit, Action<long> charge)
        => EmitCopiedValue(value, 0, emit, charge, nativeAttachmentFrames
            ?? throw new InvalidOperationException("Native attachment writer workspace was not prepared."));

    // Save-only stream Length projection. The owned plaintext graph and its
    // declarations remain unchanged for later saves and detached payload exports.
    private void EmitNativeAttachmentHeaderValue(CopiedAttachmentNode node, TextFragment emit, Action<long> charge)
    {
        if (node.Object.Stream is not { } stream || EncryptedStreamLength(stream.Length) == stream.Length)
        { EmitNativeAttachmentValue(node.Object.Value, emit, charge); return; }
        var value = OptimizationValue(node.Object.Value);
        if (value.Kind != CopiedPdfKind.Dictionary) throw new InvalidOperationException("Native stream header is not a dictionary.");
        emit("<<");
        foreach (var entry in value.Entries)
        {
            charge(1); if (CopiedKey(entry.Name, "Length", charge)) continue;
            emit(" "); EmitCopiedName(entry.Name, emit, charge); emit(" "); EmitNativeAttachmentValue(entry.Value, emit, charge);
        }
        Span<char> buffer = stackalloc char[64];
        int length = AppendNumber(buffer, Append(buffer, 0, " /Length "), EncryptedStreamLength(stream.Length));
        emit(buffer[..length]); emit(" >>");
    }

    private async ValueTask WriteNativeAttachmentHeaderValueAsync(CopiedAttachmentNode node, BlankAsyncWriter writer)
    {
        try
        {
            if (node.Object.Stream is not { } stream || EncryptedStreamLength(stream.Length) == stream.Length)
            { await WriteNativeAttachmentValueAsync(node.Object.Value, writer).ConfigureAwait(false); return; }
            var value = OptimizationValue(node.Object.Value);
            if (value.Kind != CopiedPdfKind.Dictionary) throw new InvalidOperationException("Native stream header is not a dictionary.");
            await WriteAsyncLiteral(writer, "<<").ConfigureAwait(false);
            foreach (var entry in value.Entries)
            {
                writer.ChargeGeometry(1); if (CopiedKey(entry.Name, "Length", writer.ChargeGeometry)) continue;
                await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                await WriteCopiedNameAsync(writer, entry.Name).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                await WriteNativeAttachmentValueAsync(entry.Value, writer).ConfigureAwait(false);
            }
            int length = AppendNumber(writer.Characters!, Append(writer.Characters!, 0, " /Length "), EncryptedStreamLength(stream.Length));
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
        }
        finally { node = null!; writer = null!; }
    }

    private ValueTask WriteNativeAttachmentValueAsync(CopiedPdfValue value, BlankAsyncWriter writer)
        => WriteCopiedValueAsync(writer, value, 0, nativeAttachmentFrames
            ?? throw new InvalidOperationException("Native attachment writer workspace was not prepared."), writer.ChargeGeometry);

    private void ReleaseNativeAttachmentPlan()
    {
        CopiedAttachmentNode[]? previous = savedNativeAttachments; savedNativeAttachments = [];
        foreach (var node in previous)
        {
            if (node is null) continue;
            node.Object.SaveObject = 0; node.ObjectBytes = 0;
        }
        previous = null;
        CopiedEmitFrame[]? frames = nativeAttachmentFrames; nativeAttachmentFrames = null;
        if (frames is not null) Array.Clear(frames);
        frames = null;
        nativeAttachmentPayloadBytes = 0; nativeAttachmentObjectsPrepared = false;
        long released = nativeAttachmentPlanStorage; nativeAttachmentPlanStorage = 0;
        liveStorage -= released;
    }
}
