namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    public PdfAttachmentInfo AddAttachment(string name, Stream source, PdfAttachmentOptions options,
        CancellationToken cancellationToken = default)
    {
        var call = SnapshotAttachmentCall(name, source, options);
        var pending = AddAttachmentCore(name, source, call, false, cancellationToken);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous attachment registration suspended.");
        return pending.GetAwaiter().GetResult();
    }

    public Task<PdfAttachmentInfo> AddAttachmentAsync(string name, Stream source, PdfAttachmentOptions options,
        CancellationToken cancellationToken = default)
        => AddAttachmentCore(name, source, SnapshotAttachmentCall(name, source, options), true, cancellationToken).AsTask();

    private readonly record struct AttachmentCall(string FileName, string? Description, string? MediaType,
        string? CreationDate, string? ModificationDate, bool LeaveOpen);

    private static AttachmentCall SnapshotAttachmentCall(string name, Stream source, PdfAttachmentOptions options)
    {
        ArgumentNullException.ThrowIfNull(name); ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(options);
        return new(options.FileName, options.Description, options.MediaType, options.CreationDate, options.ModificationDate, options.LeaveOpen);
    }

    private async ValueTask<PdfAttachmentInfo> AddAttachmentCore(string name, Stream source, AttachmentCall call,
        bool asynchronous, CancellationToken token)
    {
        using var op = PatternOperation.Begin(this, asynchronous ? "AddAttachmentAsync" : "AddAttachment", token, AuthorizationAccess.General);
        AttachmentDefinition? candidate = null, previous = null, following = null;
        AttachmentChunk? pendingChunk = null; PdfAttachmentInfo? info = null; Exception? primary = null;
        bool acquired = false, sourceDisposed = false, committed = false;
        const long chunkStorage = 64 + 64 + 1024;
        try
        {
            if (!source.CanRead) throw new ArgumentException("Attachment source must be readable.", nameof(source));
            AttachmentUnicodeBytes(name, op, nameof(name), true, true);
            if (!AttachmentMetadataData.ValidFileName(call.FileName, op.Charge)) throw new ArgumentException("Invalid attachment filename.", "options");
            if (call.MediaType is { } mime && !AttachmentMetadataData.ValidMediaType(mime, op.Charge)) throw new ArgumentException("Invalid attachment media type.", "options");
            if (call.CreationDate is { } created && !AttachmentMetadataData.ValidDate(created, op.Charge)
                || call.ModificationDate is { } modified && !AttachmentMetadataData.ValidDate(modified, op.Charge))
                throw new ArgumentException("Invalid attachment date.", "options");
            if (call.Description is { } description) AttachmentUnicodeBytes(description, op, "options", false, false);
            following = attachments;
            while (following is not null)
            {
                int order = CompareAttachmentNames(following.Name, name, op.Charge);
                if (order == 0) throw new ArgumentException("Duplicate attachment name.", nameof(name));
                if (order > 0) break;
                previous = following; following = following.Next;
            }
            // Argument admission finishes before accepting LeaveOpen=false ownership.
            acquired = true;
            RequireCapacity(this.options.MaxAttachments, (long)attachmentCount + 1, "MaxAttachments", op.Name);
            op.Reserve(512); candidate = new() { Storage = 512 };
            candidate.Name = OwnAttachmentText(name, candidate, op);
            candidate.FileName = OwnAttachmentText(call.FileName, candidate, op);
            bool ascii = true;
            for (int at = 0; at < call.FileName.Length; at++) { op.Charge(1); ascii &= call.FileName[at] < 128; }
            candidate.FallbackFileName = ascii ? candidate.FileName : OwnAttachmentText("attachment.bin", candidate, op);
            if (call.Description is { } desc) candidate.Description = OwnAttachmentText(desc, candidate, op);
            if (call.MediaType is { } media) candidate.MediaType = OwnAttachmentText(media, candidate, op);
            if (call.CreationDate is { } creation) candidate.CreationDate = OwnAttachmentText(creation, candidate, op);
            if (call.ModificationDate is { } modification) candidate.ModificationDate = OwnAttachmentText(modification, candidate, op);
            long existingEncoded = AttachmentTotals(null, null, op.Charge).Encoded;
            while (true)
            {
                if (pendingChunk is null)
                {
                    op.Reserve(chunkStorage); candidate.Storage += chunkStorage;
                    pendingChunk = new AttachmentChunk { Bytes = new byte[1024] };
                }
                op.Check();
                int room = pendingChunk.Bytes.Length - pendingChunk.Count;
                long remaining = Math.Min(this.options.MaxAttachmentEncodedBytes - candidate.Length,
                    this.options.MaxAttachmentDecodedBytes - candidate.Length);
                remaining = Math.Min(remaining, this.options.MaxAttachmentAggregateEncodedBytes - existingEncoded - candidate.Length);
                remaining = Math.Min(remaining, this.options.MaxAttachmentAggregateBytes - attachmentBytes - candidate.Length);
                remaining = Math.Min(remaining, this.options.MaxContentBytesPerStream - candidate.Length);
                remaining = Math.Min(remaining, this.options.MaxLifetimeAttachmentDecodedBytes - lifetimeAttachmentDecodedBytes);
                // One bounded surplus byte distinguishes EOF from an over-cap
                // input without reading an unnecessary full slab past the cap.
                if (remaining < room) room = (int)Math.Max(1, remaining + 1);
                int count = asynchronous
                    ? await source.ReadAsync(pendingChunk.Bytes.AsMemory(pendingChunk.Count, room), token).ConfigureAwait(false)
                    : source.Read(pendingChunk.Bytes, pendingChunk.Count, room);
                if (count < 0 || count > room) throw new IOException("Attachment source returned an invalid byte count.");
                if (count == 0)
                {
                    if (pendingChunk.Count == 0)
                    { pendingChunk = null; candidate.Storage -= chunkStorage; op.Release(chunkStorage); }
                    else { AppendChunk(candidate, pendingChunk); pendingChunk = null; }
                    break;
                }
                ConsumeAttachmentBytes(count, op, charge: true);
                candidate.Length = checked(candidate.Length + count); pendingChunk.Count += count;
                RequireCapacity(this.options.MaxAttachmentEncodedBytes, candidate.Length, "MaxAttachmentEncodedBytes", op.Name);
                RequireCapacity(this.options.MaxAttachmentDecodedBytes, candidate.Length, "MaxAttachmentDecodedBytes", op.Name);
                RequireCapacity(this.options.MaxAttachmentAggregateEncodedBytes - existingEncoded, candidate.Length, "MaxAttachmentAggregateEncodedBytes", op.Name);
                RequireCapacity(this.options.MaxAttachmentAggregateBytes - attachmentBytes, candidate.Length, "MaxAttachmentAggregateBytes", op.Name);
                RequireCapacity(this.options.MaxContentBytesPerStream, candidate.Length, "MaxContentBytesPerStream", op.Name);
                if (pendingChunk.Count == pendingChunk.Bytes.Length)
                { AppendChunk(candidate, pendingChunk); pendingChunk = null; }
            }
            long snapshotText = checked(attachmentTextBytes + (portfolio?.TextBytes ?? 0) + candidate.TextBytes);
            info = SnapshotAttachmentInfo(candidate, op, ref snapshotText, out long snapshotStorage);
            if (!call.LeaveOpen)
            {
                sourceDisposed = true;
                if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose();
            }
            op.Check();
            // The detached return value is caller-owned; only the candidate
            // graph remains part of the builder's retained storage inventory.
            candidate.Next = following; op.Commit(); op.Release(snapshotStorage);
            if (previous is null) attachments = candidate; else previous.Next = candidate;
            attachmentCount++; attachmentBytes += candidate.Length; attachmentTextBytes += candidate.TextBytes;
            committed = true; return info;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (acquired && !call.LeaveOpen && !sourceDisposed)
                {
                    sourceDisposed = true;
                    try { if (asynchronous) await source.DisposeAsync().ConfigureAwait(false); else source.Dispose(); }
                    catch (Exception error) { if (primary is null) { primary = error; throw; } MarkAsyncCleanupFailure(primary); }
                }
            }
            finally
            {
                if (!committed) DropAttachmentCandidate(candidate);
                candidate = previous = following = null; pendingChunk = null; info = null; source = null!; name = null!; call = default;
            }
        }

        static void AppendChunk(AttachmentDefinition owner, AttachmentChunk chunk)
        { if (owner.Last is null) owner.First = chunk; else owner.Last.Next = chunk; owner.Last = chunk; }
    }

    private void ConsumeAttachmentBytes(long amount, PatternOperation op, bool charge)
    {
        lifetimeAttachmentOverflow |= amount > long.MaxValue - lifetimeAttachmentDecodedBytes;
        lifetimeAttachmentDecodedBytes = amount > long.MaxValue - lifetimeAttachmentDecodedBytes
            ? long.MaxValue : lifetimeAttachmentDecodedBytes + amount;
        if (charge) op.Charge(amount);
        if (lifetimeAttachmentOverflow || lifetimeAttachmentDecodedBytes > options.MaxLifetimeAttachmentDecodedBytes)
            throw ContentLimit("MaxLifetimeAttachmentDecodedBytes", op.Name);
    }

    private long AttachmentUnicodeBytes(string value, PatternOperation op, string parameter, bool nonempty, bool key)
    {
        if (value is null || nonempty && value.Length == 0) throw new ArgumentException("Attachment text is required.", parameter);
        long bytes = 0;
        for (int at = 0; at < value.Length; at++)
        {
            op.Charge(1); int scalar = value[at];
            if (char.IsHighSurrogate((char)scalar))
            {
                if (++at == value.Length || !char.IsLowSurrogate(value[at])) throw new ArgumentException("Invalid Unicode attachment text.", parameter);
                scalar = char.ConvertToUtf32((char)scalar, value[at]);
            }
            else if (char.IsLowSurrogate((char)scalar)) throw new ArgumentException("Invalid Unicode attachment text.", parameter);
            if (key && (scalar < 32 || scalar == 127 || scalar is >= 128 and <= 159))
                throw new ArgumentException("Attachment keys must not contain control characters.", parameter);
            bytes += scalar < 128 ? 1 : scalar < 2048 ? 2 : scalar < 65536 ? 3 : 4;
            RequireCapacity(options.MaxAttachmentTextBytes, bytes, "MaxAttachmentTextBytes", op.Name);
        }
        return bytes;
    }

    private string OwnAttachmentText(string value, AttachmentDefinition item, PatternOperation op)
    {
        long bytes = AttachmentUnicodeBytes(value, op, "options", false, false);
        RequireCapacity(options.MaxAttachmentTextBytes - attachmentTextBytes - (portfolio?.TextBytes ?? 0), checked(item.TextBytes + bytes), "MaxAttachmentTextBytes", op.Name);
        long storage = checked(128L + 2L * value.Length); op.Reserve(storage);
        var result = string.Create(value.Length, (Value: value, Operation: op), static (output, state) =>
        {
            for (int at = 0; at < output.Length; at += 1024)
            { int count = Math.Min(1024, output.Length - at); state.Operation.Charge(count); state.Value.AsSpan(at, count).CopyTo(output[at..]); }
        });
        item.Storage += storage; item.TextBytes += bytes; return result;
    }

    private static int CompareAttachmentNames(string left, string right, Action<long> charge)
    {
        for (int at = 0; at < Math.Min(left.Length, right.Length); at++)
        { charge(1); int order = left[at].CompareTo(right[at]); if (order != 0) return order; }
        return left.Length.CompareTo(right.Length);
    }

    private PdfAttachmentInfo SnapshotAttachmentInfo(AttachmentDefinition item, PatternOperation op,
        ref long textBytes, out long storage)
    {
        if (item.NativeInfo is { } sourceInfo)
        {
            var raw = sourceInfo.OriginalFileNameBytes;
            textBytes = checked(textBytes + (raw?.Length ?? 0));
            RequireCapacity(options.MaxAttachmentTextBytes, textBytes, "MaxAttachmentTextBytes", op.Name);
            storage = checked(384L + (raw is null ? 0 : ImportArrayStorage(raw.Length, 1))); op.Reserve(storage);
            byte[]? owned = raw is null ? null : new byte[raw.Length];
            if (raw is not null)
                for (int at = 0; at < raw.Length; at += 1024)
                { int count = Math.Min(1024, raw.Length - at); op.Charge(count); raw.AsSpan(at, count).CopyTo(owned.AsSpan(at, count)); }
            return new(item.Name, sourceInfo.DisplayName, sourceInfo.UnicodeFileName, owned,
                sourceInfo.SuggestedFileName, sourceInfo.Description, sourceInfo.MediaType, sourceInfo.CreationDate,
                sourceInfo.ModificationDate, sourceInfo.DeclaredDecodedBytes, true);
        }
        textBytes = checked(textBytes + item.FallbackFileName.Length);
        RequireCapacity(options.MaxAttachmentTextBytes, textBytes, "MaxAttachmentTextBytes", op.Name);
        storage = checked(384L + ImportArrayStorage(item.FallbackFileName.Length, 1)); op.Reserve(storage);
        byte[]? original = new byte[item.FallbackFileName.Length];
        try
        {
            for (int at = 0; at < original.Length; at++) { op.Charge(1); original[at] = (byte)item.FallbackFileName[at]; }
            return new(item.Name, item.FileName, item.FileName, original, item.FileName, item.Description,
                item.MediaType, item.CreationDate, item.ModificationDate, item.Length, true);
        }
        finally { original = null; }
    }

    public IReadOnlyList<PdfAttachmentInfo> GetAttachments(CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(GetAttachments), cancellationToken, AuthorizationAccess.Extract);
        PdfAttachmentInfo[]? infos = null;
        try
        {
            op.Reserve(128 + ImportArrayStorage(attachmentCount, IntPtr.Size)); infos = new PdfAttachmentInfo[attachmentCount];
            long text = checked(attachmentTextBytes + (portfolio?.TextBytes ?? 0)); int at = 0;
            for (var item = attachments; item is not null; item = item.Next)
            { op.Charge(1); infos[at++] = SnapshotAttachmentInfo(item, op, ref text, out _); }
            op.Check(); return Array.AsReadOnly(infos);
        }
        finally { infos = null; }
    }

    public void RemoveAttachment(string name, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(name);
        using var op = PatternOperation.Begin(this, nameof(RemoveAttachment), cancellationToken, AuthorizationAccess.General);
        AttachmentDefinition? previous = null, item = attachments;
        while (item is not null && CompareAttachmentNames(item.Name, name, op.Charge) != 0) { previous = item; item = item.Next; }
        if (item is null) throw new ArgumentException("Attachment name was not found.", nameof(name));
        PortfolioDefinition? candidatePortfolio = null;
        CopiedEmitFrame[]? nativeFrames = null;
        try
        {
            if (portfolio is not null) candidatePortfolio = CreatePortfolioCandidate(portfolio.Snapshot, op, item,
                countSharedNativeValues: portfolio.Native is not null);
            long transferredNativeStorage = 0;
            if (portfolio?.Native is { } native && candidatePortfolio is not null)
            {
                candidatePortfolio.NativeDepth = portfolio.NativeDepth;
                if (portfolio.Snapshot.InitialAttachmentName is { } initial && CompareAttachmentNames(initial, item.Name, op.Charge) == 0)
                {
                    op.Reserve(4096); long copied = 0;
                    candidatePortfolio.Native = CloneAttachmentValue(NativeAttachmentRoot(native, op.Charge), op, ref copied, omittedKey: "D");
                    op.Release(4096); candidatePortfolio.NativeStorage = copied; candidatePortfolio.Storage += copied;
                }
                else
                {
                    candidatePortfolio.Native = native; transferredNativeStorage = portfolio.NativeStorage;
                    candidatePortfolio.NativeStorage = transferredNativeStorage; candidatePortfolio.Storage += transferredNativeStorage;
                }
            }
            int frameCapacity = AttachmentNativeFrameCapacity(op.Charge);
            long framesStorage = ImportArrayStorage(frameCapacity, System.Runtime.CompilerServices.Unsafe.SizeOf<CopiedEmitFrame>());
            op.Reserve(framesStorage); op.Charge(frameCapacity); nativeFrames = new CopiedEmitFrame[frameCapacity];
            MarkNativeAttachments(op.Charge, nativeFrames, item, candidatePortfolio?.Native);
            Array.Clear(nativeFrames); nativeFrames = null; op.Release(framesStorage);
            var totals = AttachmentTotals(item, null, op.Charge);
            for (var batch = attachmentImports; batch is not null; batch = batch.Next)
            { op.Charge(1); foreach (var node in batch.Nodes) op.Charge(1); }
            long storage = item.Storage, text = item.TextBytes;
            var previousPortfolio = portfolio; long portfolioStorage = previousPortfolio?.Storage ?? 0;
            var plaintext=StagePlaintextRetirement(op.Reserve,op.Release,op.Charge,
                keepAttachment:entry=>!ReferenceEquals(entry,item),candidatePortfolio:candidatePortfolio?.Native,replacePortfolio:true);
            op.Commit(); if (previous is null) attachments = item.Next; else previous.Next = item.Next;
            portfolio = candidatePortfolio; candidatePortfolio = null;
            DropAttachmentCandidate(item); item = previous = null;
            DropPortfolioCandidate(previousPortfolio); previousPortfolio = null;
            attachmentCount--; attachmentBytes = totals.Decoded; attachmentTextBytes -= text;
            liveStorage -= storage + portfolioStorage - transferredNativeStorage;
            plaintext?.Apply();
            ReleaseUnreachableNativeAttachments();
        }
        finally { if (nativeFrames is not null) Array.Clear(nativeFrames); nativeFrames = null; DropPortfolioCandidate(candidatePortfolio); candidatePortfolio = null; }
    }
}
