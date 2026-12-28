namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    internal Exception? AssetDestinationFailure { get; private set; }
    internal async ValueTask<long> CopyAssetPayload(PdfAssetBinding binding, Stream destination,
        PdfAssetCopyOptions options, bool asynchronous)
    {
        budget.Storage(4096);
        ContentLease? lease = null; AsyncRawVectorLease? asyncLease = null;
        byte[]? output = null; Exception? primary = null;
        PdfSecurityStreamWindow? securityWindow = null;
        try
        {
            budget.Storage(32); var reference = new Reference(binding.Number, binding.Generation);
            var header = asynchronous ? await ReadImportObjectAsync(reference).ConfigureAwait(false) : ReadImportObject(reference);
            if (!header.Stream || header.Start != binding.Start || header.Length != binding.Length)
                throw new PdfException("MalformedInput", budget.OperationName, featureId: "PDF-032");
            output = new byte[1024];
            var rawLength = header.Length;
            if (options.Representation == PdfAssetRepresentation.EncodedStream)
            {
                var securityHeader=await ValidateSecurityStreamFilters((Dictionary)header.Value, asynchronous,IsSecurityEmbeddedFile(reference)).ConfigureAwait(false);
                securityWindow = asynchronous ? await OpenSecurityStreamAsync(header.Start, header.Length,SecurityStreamDecrypts(securityHeader)).ConfigureAwait(false)
                    : OpenSecurityStream(header.Start, header.Length,SecurityStreamDecrypts(securityHeader));
                if (securityWindow is not null) rawLength = securityWindow.Length;
            }
            if (options.Representation == PdfAssetRepresentation.DecodedStream)
            {
                var terminal = await AssetTerminalCodec((Dictionary)header.Value, asynchronous).ConfigureAwait(false);
                if (asynchronous)
                    asyncLease = await OpenAsyncVectorLease(reference, allowAsciiHex: true, allowAscii85: true, allowFlate: true,
                        allowPrediction: true, allowPng: true, allowChain: true, allowNativeChain: true, allowUpstreamNative: true,
                        allowTwoNative: true, allowTwoUpstream: true, allowThreeNative: true, allowThreeUpstream: true,
                        allowActualNativeCount: true, allowChainPrediction: true, allowChainPng: true,
                        patternResource: true, terminalImagePayload: terminal,
                        imageCodecGlobals: !terminal).ConfigureAwait(false);
                else lease = new ContentLease(this, reference, patternResource: true,
                    terminalImagePayload: terminal, imageCodecGlobals: !terminal);
            }
            long copied = 0, rawAt = 0;
            int used = 0;
            while (true)
            {
                int next;
                if (options.Representation == PdfAssetRepresentation.EncodedStream)
                {
                    if (rawAt == rawLength) break;
                    next = asynchronous ? await asyncLexer!.AtAsync(header.Start + rawAt).ConfigureAwait(false)
                        : lexer.At(header.Start + rawAt);
                    rawAt++;
                }
                else next = asynchronous ? await ReadByteAsync().ConfigureAwait(false) : lease!.ReadByte();
                if (next < 0) break;
                budget.Work(1);
                if (copied >= options.MaxOutputBytes) throw budget.Limit("MaxOutputBytes");
                output[used++] = (byte)next; copied++;
                if (used == output.Length) { await Write(used).ConfigureAwait(false); used = 0; }
            }
            if (used != 0) await Write(used).ConfigureAwait(false);
            if (asyncLease is not null) { await asyncLease.SealAsync().ConfigureAwait(false); asyncLease = null; }
            if (lease is not null) { lease.Close(null, seal: true); lease = null; }
            budget.Check(); return copied;

            async ValueTask Write(int count)
            {
                budget.Work(count);
                try
                {
                    if (asynchronous) await destination.WriteAsync(output.AsMemory(0, count), budget.Token).ConfigureAwait(false);
                    else destination.Write(output, 0, count);
                }
                catch (Exception error) { AssetDestinationFailure = error; throw; }
                budget.Check();
            }
            async ValueTask<int> ReadByteAsync()
            {
                if (asyncLease!.Chain is { } chain) return await chain.ReadByteAsync().ConfigureAwait(false);
                if (asyncLease.Flate is { } flate) return await flate.ReadByteAsync().ConfigureAwait(false);
                if (asyncLease.Hex is { } hex) return await hex.ReadByteAsync().ConfigureAwait(false);
                if (asyncLease.Base85 is { } base85) return await base85.ReadByteAsync().ConfigureAwait(false);
                budget.Work(1);
                if (asyncLease.Consumed == asyncLease.Length) return -1;
                var next = await asyncLexer!.AtAsync(asyncLease.Start + asyncLease.Consumed).ConfigureAwait(false);
                asyncLease.Consumed++; return next;
            }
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
                catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            }
            finally
            {
                CloseSecurityStream(securityWindow, asynchronous);
                if (output is not null) System.Security.Cryptography.CryptographicOperations.ZeroMemory(output);
                lease = null; asyncLease = null; output = null; destination = null!; budget.ReleaseStorage(4096);
            }
        }
    }

    private async ValueTask<bool> AssetTerminalCodec(Dictionary dictionary, bool asynchronous)
    {
        if (!TryGet(dictionary, "Filter", out var raw)) return false;
        var value = asynchronous ? await ResolveAsyncResourceValue(raw).ConfigureAwait(false) : ResolveTextValue(raw);
        if (value is Array array && array.Items.Count > 0) value = asynchronous
            ? await ResolveAsyncResourceValue(array.Items[^1]).ConfigureAwait(false) : ResolveTextValue(array.Items[^1]);
        return value is Name name && (Matches(name.Bytes, "DCTDecode") || Matches(name.Bytes, "CCITTFaxDecode")
            || Matches(name.Bytes, "JBIG2Decode") || Matches(name.Bytes, "JPXDecode"));
    }
}
