namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    /// <summary>Copies owned decoded file bytes, leaving the destination open.</summary>
    /// <remarks>Discard partial output after failure or cancellation.</remarks>
    public PdfAttachmentCopyResult CopyAttachmentTo(string name, Stream destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name); ArgumentNullException.ThrowIfNull(destination);
        var pending = CopyOwnedAttachment(name, destination, false, cancellationToken);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous attachment copying suspended.");
        return pending.GetAwaiter().GetResult();
    }

    /// <summary>Awaits caller-destination writes without retaining its stream.</summary>
    /// <remarks>Leaves the destination open; discard partial output after failure or cancellation.</remarks>
    public Task<PdfAttachmentCopyResult> CopyAttachmentToAsync(string name, Stream destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name); ArgumentNullException.ThrowIfNull(destination);
        return CopyOwnedAttachment(name, destination, true, cancellationToken).AsTask();
    }

    private async ValueTask<PdfAttachmentCopyResult> CopyOwnedAttachment(string name, Stream destination, bool asynchronous, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, asynchronous ? "CopyAttachmentToAsync" : "CopyAttachmentTo", token, AuthorizationAccess.Extract);
        AttachmentDefinition? item = null; AttachmentChunk? chunk = null; byte[]? slab = null;
        AttachmentOwnedDecoder? decoder = null;
        long decodedPrefix = 0;
        Exception? primary = null;
        try
        {
            if (!destination.CanWrite) throw new ArgumentException("Destination must be writable.", nameof(destination));
            for (item = attachments; item is not null; item = item.Next)
                if (CompareAttachmentNames(item.Name, name, op.Charge) == 0) break;
            if (item is null) throw new ArgumentException("Attachment name was not found.", nameof(name));
            RequireCapacity(options.MaxAttachmentDecodedBytes, item.Length, "MaxAttachmentDecodedBytes", op.Name);
            op.Reserve(2048 + ImportArrayStorage(1024, 1)); slab = new byte[1024];
            long written = 0;
            if (item.NativePayload is { } native)
            {
                decoder = new(this, native.Object, op.Charge, token, System.Diagnostics.Stopwatch.GetTimestamp(), options.Deadline,
                    op.Name, Produced);
                int count;
                while ((count = decoder.Read(slab)) != 0)
                {
                    if (asynchronous) await destination.WriteAsync(slab.AsMemory(0, count), token).ConfigureAwait(false);
                    else destination.Write(slab, 0, count);
                    written = checked(written + count); op.Check();
                }
                if (written != item.Length) throw new InvalidOperationException("Attachment payload inventory mismatch.");
                op.Check(); return new(written);
            }
            for (chunk = item.First; chunk is not null; chunk = chunk.Next)
            {
                op.Charge(chunk.Count); chunk.Bytes.AsSpan(0, chunk.Count).CopyTo(slab);
                ConsumeAttachmentBytes(chunk.Count, op, charge: false);
                if (asynchronous) await destination.WriteAsync(slab.AsMemory(0, chunk.Count), token).ConfigureAwait(false);
                else destination.Write(slab, 0, chunk.Count);
                written = checked(written + chunk.Count); op.Check();
            }
            if (written != item.Length) throw new InvalidOperationException("Attachment payload inventory mismatch.");
            op.Check(); return new PdfAttachmentCopyResult(written);
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { decoder?.Dispose(); }
            catch (Exception) when (primary is not null)
            { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
            finally { decoder = null; item = null; chunk = null; slab = null; destination = null!; name = null!; }
        }

        void Produced(long prefix, bool final, long origin)
        {
            if (final && prefix > decodedPrefix)
            { long amount = prefix - decodedPrefix; decodedPrefix = prefix; ConsumeAttachmentBytes(amount, op, charge: false); }
            if (final && prefix > options.MaxAttachmentDecodedBytes) throw ContentLimit("MaxAttachmentDecodedBytes", op.Name);
            long encoded = Math.Max(1L, item!.NativePayload!.Object.Stream!.Length);
            if (prefix / encoded > options.MaxAttachmentCompressionRatio
                || prefix / encoded == options.MaxAttachmentCompressionRatio && prefix % encoded != 0)
                throw ContentLimit("MaxAttachmentCompressionRatio", op.Name);
            op.Check();
        }
    }
}
