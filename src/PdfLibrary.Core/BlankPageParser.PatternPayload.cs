namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private long patternDecodedDataBytes;
    private static long PatternPayloadStorage(int count) => checked((64L + count + 7) & ~7L);

    private void DebitPatternPayload(long origin)
    {
        renderingBudget?.Decoded(1);
        budget.Work(1, origin);
        if (patternDecodedDataBytes >= budget.Limits.MaxPatternDataBytes) throw budget.Limit("MaxPatternDataBytes", origin);
        patternDecodedDataBytes++;
    }

    private byte[] GrowPatternPayload(byte[] previous, int length, long origin, int maximumBytes, string limitName)
    {
        var maximum = Math.Min(System.Array.MaxLength, Math.Min(budget.Limits.MaxPatternDataBytes, maximumBytes));
        var next = (int)Math.Min(maximum, Math.Max(1024L, 2L * previous.Length));
        if (next <= length) throw budget.Limit(limitName, origin);
        budget.Check(); budget.Storage(PatternPayloadStorage(next), origin); byte[]? candidate = null;
        try
        {
            budget.Work(budget.Security is null ? next : 2L * next, origin); candidate = new byte[next];
            for (var at = 0; at < length; at += 1024)
            { var n = Math.Min(1024, length - at); budget.Check(); budget.Work(n, origin); previous.AsSpan(at, n).CopyTo(candidate.AsSpan(at, n)); }
            return candidate;
        }
        catch { ClearOwnedPlaintext(candidate); candidate = null; budget.ReleaseStorage(PatternPayloadStorage(next)); throw; }
    }

    private byte[] ExactPatternPayload(byte[] previous, int length, long origin)
    {
        if (previous.Length == length && length != 0) return previous;
        budget.Check(); budget.Storage(PatternPayloadStorage(length), origin); byte[]? exact = null;
        try
        {
            budget.Work(budget.Security is null ? length : 2L * length, origin); exact = new byte[length];
            for (var at = 0; at < length; at += 1024)
            { var n = Math.Min(1024, length - at); budget.Check(); budget.Work(n, origin); previous.AsSpan(at, n).CopyTo(exact.AsSpan(at, n)); }
            return exact;
        }
        catch { ClearOwnedPlaintext(exact); exact = null; budget.ReleaseStorage(PatternPayloadStorage(length)); throw; }
    }

    // Returns an independently charged exact array. The resource validator drops
    // it after admission; the copied graph separately owns original encoded bytes.
    private byte[] ReadPatternPayload(Reference reference, long origin, int maximumBytes = int.MaxValue,
        string limitName = "MaxPatternDataBytes")
    {
        ContentLease? lease = null; Exception? primary = null; byte[] bytes = []; long held = 0; var length = 0;
        try
        {
            lease = new ContentLease(this, reference, patternResource: true);
            while (true)
            {
                var next = lease.ReadByte(); if (next < 0) break;
                if (length >= maximumBytes) throw budget.Limit(limitName, origin);
                DebitPatternPayload(origin);
                if (length == bytes.Length)
                {
                    var grown = GrowPatternPayload(bytes, length, origin, maximumBytes, limitName); var old = held;
                    ClearOwnedPlaintext(bytes); bytes = grown; held = PatternPayloadStorage(bytes.Length); budget.ReleaseStorage(old);
                }
                budget.Work(1, origin); bytes[length++] = (byte)next;
            }
            lease.Close(null, seal: true); lease = null;
            var exact = ExactPatternPayload(bytes, length, origin);
            if (!ReferenceEquals(exact, bytes)) { ClearOwnedPlaintext(bytes); bytes = []; budget.ReleaseStorage(held); }
            held = 0; return exact;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { lease?.Close(primary, seal: false); }
            finally { if (held != 0) ClearOwnedPlaintext(bytes); bytes = []; lease = null; budget.ReleaseStorage(held); }
        }
    }

    private async ValueTask<byte[]> ReadPatternPayloadAsync(Reference reference, long origin, int maximumBytes = int.MaxValue,
        string limitName = "MaxPatternDataBytes")
    {
        budget.Check(); budget.Storage(1024, origin);
        AsyncRawVectorLease? lease = null; Exception? primary = null; byte[] bytes = []; long held = 0; var length = 0;
        try
        {
            lease = await OpenAsyncVectorLease(reference, allowAsciiHex: true, allowAscii85: true, allowFlate: true,
                allowPrediction: true, allowPng: true, allowChain: true, allowNativeChain: true, allowUpstreamNative: true,
                allowTwoNative: true, allowTwoUpstream: true, allowThreeNative: true, allowThreeUpstream: true,
                allowActualNativeCount: true, allowChainPrediction: true, allowChainPng: true, patternResource: true).ConfigureAwait(false);
            while (true)
            {
                var next = await Byte().ConfigureAwait(false); if (next < 0) break;
                if (length >= maximumBytes) throw budget.Limit(limitName, origin);
                DebitPatternPayload(origin);
                if (length == bytes.Length)
                {
                    var grown = GrowPatternPayload(bytes, length, origin, maximumBytes, limitName); var old = held;
                    ClearOwnedPlaintext(bytes); bytes = grown; held = PatternPayloadStorage(bytes.Length); budget.ReleaseStorage(old);
                }
                budget.Work(1, origin); bytes[length++] = (byte)next;
            }
            await lease.SealAsync().ConfigureAwait(false); lease = null;
            var exact = ExactPatternPayload(bytes, length, origin);
            if (!ReferenceEquals(exact, bytes)) { ClearOwnedPlaintext(bytes); bytes = []; budget.ReleaseStorage(held); }
            held = 0; return exact;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { if (lease is not null && !lease.IsClosed) await lease.CloseAsync(true, primary).ConfigureAwait(false); }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally { if (held != 0) ClearOwnedPlaintext(bytes); lease = null; bytes = []; budget.ReleaseStorage(held + 1024); }
        }
        async ValueTask<int> Byte()
        {
            if (lease!.Chain is { } chain) return await chain.ReadByteAsync().ConfigureAwait(false);
            if (lease.Flate is { } flate) return await flate.ReadByteAsync().ConfigureAwait(false);
            if (lease.Hex is { } hex) return await hex.ReadByteAsync().ConfigureAwait(false);
            if (lease.Base85 is { } base85) return await base85.ReadByteAsync().ConfigureAwait(false);
            budget.Check(); budget.Work(1, origin); if (lease.Consumed == lease.Length) return -1;
            var next = await asyncLexer!.AtAsync(lease.Start + lease.Consumed).ConfigureAwait(false); lease.Consumed++; return next;
        }
    }
}
