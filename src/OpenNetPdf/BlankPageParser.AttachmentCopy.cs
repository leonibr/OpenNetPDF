using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    internal async ValueTask<PdfAttachmentCopyResult> CopySourceAttachment(string name, Stream destination, bool asynchronous)
    {
        const long scratch = 8192;
        budget.Storage(scratch);
        Dictionary? catalog = null; SourceAttachmentInventory? inventory = null;
        SourceAttachmentEntry? selected = null; ContentLease? lease = null; AsyncRawVectorLease? asyncLease = null;
        IncrementalHash? digest = null; byte[]? output = null, actualDigest = null, expectedDigest = null;
        ReaderBudget.AttachmentDecodeAttempt? attempt = null;
        Exception? primary = null, destinationFailure = null;
        long origin = revisionXref, copied = 0;
        try
        {
            var root = RequiredReference(revisionTrailer, "Root");
            catalog = RequireDictionary(await RevisionResolve(root, 0, asynchronous).ConfigureAwait(false));
            AdmitEdition(catalog); RefuseUnknownExtensions(catalog); RequireName(catalog, "Type", "Catalog");
            inventory = asynchronous ? await ReadSourceAttachmentsAsync(catalog, origin).ConfigureAwait(false)
                : ReadSourceAttachments(catalog, origin);
            foreach (var entry in inventory.Entries)
            {
                budget.Work(1, origin);
                if (AttachmentNameEquals(entry.Name, name, origin)) { selected = entry; break; }
            }
            if (selected is null) throw new ArgumentException("Attachment name was not found.", nameof(name));
            origin = selected.PayloadOrigin;
            if (TryGet(selected.PayloadDictionary, "Params", out var rawParameters))
            {
                var parameters = asynchronous ? await PatternResolveAsync(rawParameters).ConfigureAwait(false) : PatternResolve(rawParameters);
                if (parameters is Dictionary metadata && TryGet(metadata, "CheckSum", out var rawChecksum))
                {
                    var checksum = asynchronous ? await PatternResolveAsync(rawChecksum).ConfigureAwait(false) : PatternResolve(rawChecksum);
                    if (checksum is Text text) expectedDigest = text.Bytes;
                }
            }
            if (expectedDigest is not null)
            { digest = IncrementalHash.CreateHash(HashAlgorithmName.MD5); actualDigest = new byte[16]; }
            output = new byte[1024];
            attempt = budget.BeginAttachmentDecoding(selected.Payload.Object, selected.Payload.Generation, selected.EncodedBytes, origin);
            if (asynchronous)
                asyncLease = await OpenAsyncVectorLease(selected.Payload, allowAsciiHex: true, allowAscii85: true, allowFlate: true,
                    allowPrediction: true, allowPng: true, allowChain: true, allowNativeChain: true, allowUpstreamNative: true,
                    allowTwoNative: true, allowTwoUpstream: true, allowThreeNative: true, allowThreeUpstream: true,
                    allowActualNativeCount: true, allowChainPrediction: true, allowChainPng: true,
                    patternResource: true, imageCodecGlobals: true).ConfigureAwait(false);
            else lease = new ContentLease(this, selected.Payload, patternResource: true, imageCodecGlobals: true);
            // Header/parameter references can themselves require object-stream
            // decoding. Only this payload's decoder production belongs here.
            budget.AttachmentProduction = attempt.Produced;
            int used = 0;
            while (true)
            {
                int next = asynchronous ? await ReadAsyncByte().ConfigureAwait(false) : lease!.ReadByte();
                if (next < 0) break;
                copied++;
                // Covers raw streams; decoded cursors can already have reported
                // a larger prefetched prefix, which the attempt deduplicates.
                attempt.Produced(copied, true, origin);
                output[used++] = (byte)next;
                if (used == output.Length)
                { await WriteBlock(used).ConfigureAwait(false); used = 0; }
            }
            if (used != 0) await WriteBlock(used).ConfigureAwait(false);
            if (asynchronous) { await asyncLease!.SealAsync().ConfigureAwait(false); asyncLease = null; }
            else { lease!.Close(null, seal: true); lease = null; }
            if (selected.Info.DeclaredDecodedBytes is { } declared && declared != copied) throw AttachmentMalformed(origin);
            if (digest is not null)
            {
                budget.Work(16, origin);
                if (!digest.TryGetHashAndReset(actualDigest!, out int length) || length != 16
                    || !CryptographicOperations.FixedTimeEquals(actualDigest!, expectedDigest!)) throw AttachmentMalformed(origin);
            }
            budget.Check(origin);
            return new PdfAttachmentCopyResult(copied);
        }
        catch (PdfException error) when (error.FeatureId != "PDF-050" && !ReferenceEquals(error, destinationFailure) && error.Code is "MalformedInput" or "UnsupportedFeature")
        {
            var translated = new PdfException(error.Code, budget.OperationName, error.LimitName, "PDF-023", error.SourceOffset ?? origin);
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) translated.Data["PdfLibrary.CleanupFailed"] = true;
            primary = translated; throw translated;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                try
                {
                    if (asyncLease is not null && !asyncLease.IsClosed)
                        await asyncLease.CloseAsync(true, primary).ConfigureAwait(false);
                    lease?.Close(primary, seal: false);
                }
                catch (Exception error)
                {
                    if (primary is null) { primary = error; throw; }
                    MarkAsyncDecoderCleanupFailed(primary);
                }
                finally
                {
                    asyncLease = null; lease = null; budget.AttachmentProduction = null; attempt = null;
                    try { digest?.Dispose(); }
                    catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
                }
            }
            finally
            {
                digest = null; output = actualDigest = expectedDigest = null; selected = null; catalog = null;
                inventory?.Dispose(); inventory = null; destination = null!; name = null!;
                destinationFailure = null; budget.ReleaseStorage(scratch);
            }
        }

        async ValueTask WriteBlock(int count)
        {
            budget.Work(count, origin); digest?.AppendData(output!, 0, count);
            try
            {
                if (asynchronous) await destination.WriteAsync(output!.AsMemory(0, count), budget.Token).ConfigureAwait(false);
                else destination.Write(output!, 0, count);
            }
            catch (Exception error) { destinationFailure = error; throw; }
            budget.Check(origin);
        }
        async ValueTask<int> ReadAsyncByte()
        {
            if (asyncLease!.Chain is { } chain) return await chain.ReadByteAsync().ConfigureAwait(false);
            if (asyncLease.Flate is { } flate) return await flate.ReadByteAsync().ConfigureAwait(false);
            if (asyncLease.Hex is { } hex) return await hex.ReadByteAsync().ConfigureAwait(false);
            if (asyncLease.Base85 is { } base85) return await base85.ReadByteAsync().ConfigureAwait(false);
            budget.Work(1, origin);
            if (asyncLease.Consumed == asyncLease.Length) return -1;
            int value = await asyncLexer!.AtAsync(asyncLease.Start + asyncLease.Consumed).ConfigureAwait(false);
            asyncLease.Consumed++; return value;
        }
    }

    private bool AttachmentNameEquals(string left, string right, long origin)
    {
        if (left.Length != right.Length) return false;
        for (int at = 0; at < left.Length; at += 1024)
        {
            int count = Math.Min(1024, left.Length - at); budget.Work(count, origin);
            if (!left.AsSpan(at, count).SequenceEqual(right.AsSpan(at, count))) return false;
        }
        return true;
    }
}
