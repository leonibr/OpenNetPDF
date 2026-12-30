namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // The caller receives the exact owned decoded array and its retained charge.
    // This is separate from ImportCopier's legacy4MiB font decoder: Unicode CJK
    // programs have an explicit32MiB ceiling and no silent budget increase.
    private async ValueTask<byte[]> ReadUnicodeFontBytes(Reference reference, int maximum,
        string limit, bool asynchronous, Action<long> transferStorage)
    {
        bool renderingFont=renderingBudget is not null&&limit=="MaxFontProgramBytes";
        bool clearOwned=renderingBudget is not null||budget.Security is not null||redactionOperation is not null;
        var redactionFont=redactionOperation as IPdfTextRedactionOperation;
        if(redactionFont is not null)maximum=(int)Math.Min(maximum,redactionFont.RemainingFontBytes);
        if(renderingFont){maximum=(int)Math.Min(maximum,renderingBudget!.RemainingFontProgramBytes);if(maximum<=0)throw renderingBudget.Limit("MaxFontProgramBytes");}
        const long continuation = 1024;
        budget.Check(); budget.Storage(continuation);
        ContentLease? sync = null;
        AsyncRawVectorLease? asyncLease = null;
        byte[] bytes = [];
        var length = 0;
        long retained = 0;
        bool transferred=false;
        Exception? primary = null;
        try
        {
            if (asynchronous)
                asyncLease = await OpenAsyncVectorLease(reference, allowAsciiHex: true, allowAscii85: true,
                    allowFlate: true, allowPrediction: true, allowPng: true, allowChain: true, allowNativeChain: true,
                    allowUpstreamNative: true, allowTwoNative: true, allowTwoUpstream: true, allowThreeNative: true,
                    allowThreeUpstream: true, allowActualNativeCount: true, allowChainPrediction: true,
                    allowChainPng: true, opaqueImport: true).ConfigureAwait(false);
            else sync = new ContentLease(this, reference, opaqueImport: true);
            bool raw = renderingFont && budget.Security is null && (asynchronous
                ? asyncLease is { Chain: null, Flate: null, Hex: null, Base85: null, SecurityWindow: null }
                : sync!.Cursor is null);
            if (raw)
            {
                long size = asynchronous ? asyncLease!.Length : sync!.Length;
                if (size == 0) throw budget.Malformed();
                if (size > maximum) throw budget.Limit(limit);
                var charge = UnicodeFontArrayStorage((int)size);
                budget.Storage(charge);
                retained = charge;
                bool direct = CanReadRenderRange(asynchronous);
                Charge(direct ? size : 2L * size);
                bytes = direct ? GC.AllocateUninitializedArray<byte>((int)size) : new byte[(int)size];
                if (direct)
                {
                    await ReadRenderRange(asynchronous ? asyncLease!.Start : sync!.Start, bytes, asynchronous).ConfigureAwait(false);
                    length = bytes.Length;
                    if (asynchronous) asyncLease!.Consumed = size;
                    else sync!.MarkRawRangeRead();
                }
            }
            bool batchRawText = asynchronous && !clearOwned && budget.OperationName == "GetPageTextAsync" &&
                asyncLease is { Chain: null, Flate: null, Hex: null, Base85: null, SecurityWindow: null };
            while (true)
            {
                var next = asynchronous ? await ByteAsync().ConfigureAwait(false) : sync!.ReadByte();
                if (next < 0) break;
                budget.Work(1);
                if (length >= maximum) throw redactionFont?.Limit("MaxFontBytes")??budget.Limit(limit);
                redactionFont?.FontBytes(1);
                if (length == bytes.Length)
                {
                    var capacity = (int)Math.Min(maximum, Math.Max(1024L, 2L * bytes.Length));
                    var charge = UnicodeFontArrayStorage(capacity);
                    budget.Check(); budget.Storage(charge); retained += charge;
                    Charge(clearOwned?2L*capacity:capacity); budget.Check(); var grown = new byte[capacity];
                    try{Copy(bytes, grown, length);if(clearOwned)System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);}
                    catch{if(clearOwned)System.Security.Cryptography.CryptographicOperations.ZeroMemory(grown);throw;}
                    var old = bytes.Length == 0 ? 0 : UnicodeFontArrayStorage(bytes.Length);
                    bytes = grown; budget.ReleaseStorage(old); retained -= old;
                }
                bytes[length++] = (byte)next;
                if (!asynchronous && budget.OperationName == "Open" && !clearOwned && length < bytes.Length)
                    length += sync!.CopyBufferedFontBytes(bytes.AsSpan(length, Math.Min(1024, bytes.Length - length)));
                if (batchRawText)
                {
                    var lease = asyncLease!;
                    int available = (int)Math.Min(lease.Length - lease.Consumed, Math.Min(1024, bytes.Length - length));
                    // Each raw byte incurs the lease read, lexer visit, and destination write.
                    int copied = asyncLexer!.CopyMeteredBufferedBytes(lease.Start + lease.Consumed,
                        bytes.AsSpan(length, available), workPerByte: 3);
                    lease.Consumed += copied;
                    length += copied;
                }
            }
            if (asynchronous) { await asyncLease!.SealAsync().ConfigureAwait(false); asyncLease = null; }
            else { sync!.Close(null, seal: true); sync = null; }
            if (length != bytes.Length || length == 0)
            {
                var charge = UnicodeFontArrayStorage(length);
                budget.Check(); budget.Storage(charge); retained += charge;
                Charge(clearOwned?2L*length:length); budget.Check(); var exact = new byte[length];
                try{Copy(bytes, exact, length);if(clearOwned)System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);}
                catch{if(clearOwned)System.Security.Cryptography.CryptographicOperations.ZeroMemory(exact);throw;}
                var old = bytes.Length == 0 ? 0 : UnicodeFontArrayStorage(bytes.Length);
                bytes = exact; budget.ReleaseStorage(old); retained -= old;
            }
            if(renderingFont)renderingBudget!.FontProgram(length);
            budget.Check(); transferStorage(retained); retained = 0;
            OwnRedactionBytes(bytes);transferred=true;
            return bytes;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (asyncLease is not null && !asyncLease.IsClosed) await asyncLease.CloseAsync(true, primary).ConfigureAwait(false);
                sync?.Close(primary, seal: false);
            }
            catch when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally
            {
                if(clearOwned&&!transferred)System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
                bytes = []; asyncLease = null; sync = null;
                budget.ReleaseStorage(retained + continuation);
            }
        }

        void Charge(long count)
        { for (long at = 0; at < count; at += 1024) budget.Work(Math.Min(1024, count - at)); }
        void Copy(byte[] source, byte[] destination, int count)
        {
            for (var at = 0; at < count; at += 1024)
            {
                var size = Math.Min(1024, count - at); budget.Work(size);
                source.AsSpan(at, size).CopyTo(destination.AsSpan(at));
            }
        }
        async ValueTask<int> ByteAsync()
        {
            if (asyncLease!.Chain is { } chain) return await chain.ReadByteAsync().ConfigureAwait(false);
            if (asyncLease.Flate is { } flate) return await flate.ReadByteAsync().ConfigureAwait(false);
            if (asyncLease.Hex is { } hex) return await hex.ReadByteAsync().ConfigureAwait(false);
            if (asyncLease.Base85 is { } base85) return await base85.ReadByteAsync().ConfigureAwait(false);
            budget.Work(1, asyncLease.Start);
            if (asyncLease.Consumed == asyncLease.Length) return -1;
            var value = await asyncLexer!.AtAsync(asyncLease.Start + asyncLease.Consumed).ConfigureAwait(false);
            asyncLease.Consumed++; return value;
        }
    }

    private static long UnicodeFontArrayStorage(int count) => checked((64L + count + 7) & ~7L);
}
