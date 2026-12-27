namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private static long ImageCodecArrayStorage(int count) => checked((64L + count + 7) & ~7L);

    // Only call at actual owned-buffer retirement, never on a transferred result.
    // Cleanup must still erase plaintext after cancellation or quota exhaustion.
    private void ClearOwnedPlaintext(byte[]? bytes)
    {
        if (budget.Security is not null && bytes is not null)
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes);
    }

    // Outer fields have already been genuinely resolved by the lease. Preserve
    // original parameter values for each upstream filter; remove only its terminal.
    private Dictionary StripImageCodecTerminal(Dictionary header, Action<long> reserve)
    {
        var filter = Required(header, "Filter");
        var count = filter is Array array ? array.Items.Count : 1;
        if (count == 0) throw budget.Malformed();
        if (count > budget.Limits.MaxFilterChainLength) throw budget.Limit("MaxFilterChainLength");
        TryGet(header, "DecodeParms", out var parameters);
        if (filter is Array && parameters is not null and not Null && (parameters is not Array aligned || aligned.Items.Count != count)) throw budget.Malformed();
        reserve(checked(512L + 32L * count)); budget.Work(count);
        var items = new SortedDictionary<byte[], Value>(header.Comparer);
        foreach (var pair in header.Items)
        {
            budget.Work(1);
            if (Matches(pair.Key, "Length")) items.Add(pair.Key, pair.Value);
            else if (count > 1 && Matches(pair.Key, "Filter"))
            {
                var values = new List<Value>(count - 1);
                for (var i = 0; i < count - 1; i++) { budget.Work(1); values.Add(((Array)filter).Items[i]); }
                items.Add(pair.Key, new Array(values));
            }
            else if (count > 1 && Matches(pair.Key, "DecodeParms") && parameters is Array slots)
            {
                var values = new List<Value>(count - 1);
                for (var i = 0; i < count - 1; i++) { budget.Work(1); values.Add(slots.Items[i]); }
                items.Add(pair.Key, new Array(values));
            }
        }
        return new Dictionary(items);
    }

    private Dictionary ResolveImageCodecPayloadHeader(Dictionary header, Action<long> reserve)
    {
        reserve(checked(128L + 96L * header.Items.Count));
        var fields = new SortedDictionary<byte[], Value>(header.Comparer);
        foreach (var field in header.Items)
        {
            budget.Work(1); var value = field.Value;
            if (value is Array array)
            {
                if (array.Items.Count > budget.Limits.MaxFilterChainLength) throw budget.Limit("MaxFilterChainLength");
                reserve(checked(128L + 8L * array.Items.Count)); var entries = new List<Value>(array.Items.Count);
                foreach (var item in array.Items) { budget.Work(1); entries.Add(ResolveSlot(ResolveTextValue(item))); }
                value = new Array(entries);
            }
            else value = ResolveSlot(value);
            fields.Add(field.Key, value);
        }
        return new Dictionary(fields);
        Value ResolveSlot(Value value)
        {
            if (value is not Dictionary dictionary) return value;
            reserve(checked(128L + 96L * dictionary.Items.Count));
            var entries = new SortedDictionary<byte[], Value>(dictionary.Comparer);
            foreach (var entry in dictionary.Items) { budget.Work(1); entries.Add(entry.Key, ResolveTextValue(entry.Value)); }
            return new Dictionary(entries);
        }
    }
    private async ValueTask<Dictionary> ResolveImageCodecPayloadHeaderAsync(Dictionary header, Action<long> reserve)
    {
        budget.Storage(512);
        try
        {
            reserve(checked(128L + 96L * header.Items.Count));
            var fields = new SortedDictionary<byte[], Value>(header.Comparer);
            foreach (var field in header.Items)
            {
                budget.Work(1); var value = field.Value;
                if (value is Array array)
                {
                    if (array.Items.Count > budget.Limits.MaxFilterChainLength) throw budget.Limit("MaxFilterChainLength");
                    reserve(checked(128L + 8L * array.Items.Count)); var entries = new List<Value>(array.Items.Count);
                    foreach (var item in array.Items)
                    { budget.Work(1); entries.Add(await ResolveSlot(await ResolveAsyncResourceValue(item).ConfigureAwait(false)).ConfigureAwait(false)); }
                    value = new Array(entries);
                }
                else value = await ResolveSlot(value).ConfigureAwait(false);
                fields.Add(field.Key, value);
            }
            return new Dictionary(fields);
        }
        finally { header = null!; reserve = null!; budget.ReleaseStorage(512); }
        async ValueTask<Value> ResolveSlot(Value value)
        {
            budget.Storage(512);
            try
            {
                if (value is not Dictionary dictionary) return value;
                reserve(checked(128L + 96L * dictionary.Items.Count));
                var entries = new SortedDictionary<byte[], Value>(dictionary.Comparer);
                foreach (var entry in dictionary.Items)
                { budget.Work(1); entries.Add(entry.Key, await ResolveAsyncResourceValue(entry.Value).ConfigureAwait(false)); }
                return new Dictionary(entries);
            }
            finally { value = null!; budget.ReleaseStorage(512); }
        }
    }

    private byte[] GrowImageCodecPayload(byte[] previous, int length, long origin, long limit, string limitName)
        => ResizeImageCodecPayload(previous, length, NextImageCodecCapacity(previous.Length, length, origin, limit, limitName), origin, retain: true)!;

    private int NextImageCodecCapacity(int capacity, int length, long origin, long limit, string limitName)
    {
        var next = (int)Math.Min(Math.Min(System.Array.MaxLength, limit), Math.Max(1024L, 2L * capacity));
        if (next <= length) throw budget.Limit(limitName, origin);
        return next;
    }
    private byte[] ExactImageCodecPayload(byte[] previous, int length, long origin)
    {
        if (previous.Length == length && length != 0) return previous;
        return ResizeImageCodecPayload(previous, length, length, origin, retain: true)!;
    }

    private byte[]? ResizeImageCodecPayload(byte[]? previous, int length, int capacity, long origin, bool retain)
    {
        budget.Storage(ImageCodecArrayStorage(capacity), origin);
        byte[]? next = null;
        try
        {
            // Validation-only callers consume all bytes and use the same work
            // and storage charges as payload consumers.
            budget.Work(budget.Security is null ? capacity : 2L * capacity, origin);
            if (retain) next = new byte[capacity];
            for (var at = 0; at < length; at += 1024)
            {
                var count = Math.Min(1024, length - at);
                budget.Work(count, origin);
                if (retain) previous.AsSpan(at, count).CopyTo(next.AsSpan(at, count));
            }
            return next;
        }
        catch { ClearOwnedPlaintext(next); budget.ReleaseStorage(ImageCodecArrayStorage(capacity)); throw; }
    }
    private byte[] ReadImageCodecPayload(Reference reference, long origin, bool terminal = true, long? maximumBytes = null, bool useImageLimit = true, string limitName = "MaxImageEncodedBytes", Action<long>? decodedByte = null)
    {
        ContentLease? lease = null; Exception? primary = null; byte[] bytes = []; long held = 0; var length = 0;
        try
        {
            lease = new ContentLease(this, reference, patternResource: true, terminalImagePayload: terminal, imageCodecGlobals: !terminal);
            if (terminal && decodedByte is null && useImageLimit && maximumBytes is null &&
                lease.Cursor is null &&
                lease.Length is > 0 and <= int.MaxValue && lease.Length <= ImageCodecEncodedLimit && CanReadRenderRange(false))
            {
                length = (int)lease.Length;
                budget.Storage(ImageCodecArrayStorage(length), origin);
                held = ImageCodecArrayStorage(length);
                bytes = GC.AllocateUninitializedArray<byte>(length);
                var read = ReadRenderRange(lease.Start, bytes, false);
                if (!read.IsCompleted) throw new InvalidOperationException("Synchronous image read suspended.");
                read.GetAwaiter().GetResult();
                lease.MarkRawRangeRead();
            }
            while (true)
            {
                var next = lease.ReadByte(); if (next < 0) break;
                decodedByte?.Invoke(length);
                if (length >= Math.Min(useImageLimit ? ImageCodecEncodedLimit : long.MaxValue, maximumBytes ?? long.MaxValue)) throw budget.Limit(limitName, origin);
                if (length == bytes.Length)
                {
                    var grown = GrowImageCodecPayload(bytes, length, origin, Math.Min(useImageLimit ? ImageCodecEncodedLimit : long.MaxValue, maximumBytes ?? long.MaxValue), limitName); var old = held;
                    ClearOwnedPlaintext(bytes); bytes = grown; held = ImageCodecArrayStorage(bytes.Length); budget.ReleaseStorage(old);
                }
                budget.Work(1, origin); bytes[length++] = (byte)next;
            }
            lease.Close(null, seal: true); lease = null;
            var exact = ExactImageCodecPayload(bytes, length, origin);
            if (!ReferenceEquals(exact, bytes)) { ClearOwnedPlaintext(bytes); bytes = []; budget.ReleaseStorage(held); }
            held = 0; return exact;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { lease?.Close(primary, seal: false); }
            finally { if (held != 0) ClearOwnedPlaintext(bytes); lease = null; bytes = []; decodedByte = null; budget.ReleaseStorage(held); }
        }
    }
    private async ValueTask<byte[]> ReadImageCodecPayloadAsync(Reference reference, long origin, bool terminal = true, long? maximumBytes = null, bool useImageLimit = true, string limitName = "MaxImageEncodedBytes", Action<long>? decodedByte = null)
    {
        var (payload, _) = await ReadImageCodecPayloadCoreAsync(reference, origin, terminal,
            maximumBytes, useImageLimit, limitName, decodedByte, retain: true).ConfigureAwait(false);
        return payload!;
    }

    private async ValueTask<(byte[]? Payload, int Length)> ReadImageCodecPayloadCoreAsync(Reference reference, long origin,
        bool terminal, long? maximumBytes, bool useImageLimit, string limitName, Action<long>? decodedByte, bool retain)
    {
        budget.Storage(1024, origin);
        AsyncRawVectorLease? lease = null; Exception? primary = null; byte[]? bytes = null;
        long held = 0; var length = 0; var capacity = 0;
        try
        {
            lease = await OpenAsyncVectorLease(reference, allowAsciiHex: true, allowAscii85: true, allowFlate: true,
                allowPrediction: true, allowPng: true, allowChain: true, allowNativeChain: true, allowUpstreamNative: true,
                allowTwoNative: true, allowTwoUpstream: true, allowThreeNative: true, allowThreeUpstream: true,
                allowActualNativeCount: true, allowChainPrediction: true, allowChainPng: true,
                patternResource: true, terminalImagePayload: terminal, imageCodecGlobals: !terminal).ConfigureAwait(false);
            if (terminal && decodedByte is null && useImageLimit && maximumBytes is null &&
                retain && lease is { Chain: null, Flate: null, Hex: null, Base85: null, SecurityWindow: null } &&
                lease.Length is > 0 and <= int.MaxValue && lease.Length <= ImageCodecEncodedLimit && CanReadRenderRange(true))
            {
                length = (int)lease.Length;
                budget.Storage(ImageCodecArrayStorage(length), origin);
                held = ImageCodecArrayStorage(length);
                bytes = GC.AllocateUninitializedArray<byte>(length);
                capacity = length;
                await ReadRenderRange(lease.Start, bytes, true).ConfigureAwait(false);
                lease.Consumed = length;
            }
            while (true)
            {
                var next = await Byte().ConfigureAwait(false); if (next < 0) break;
                decodedByte?.Invoke(length);
                if (length >= Math.Min(useImageLimit ? ImageCodecEncodedLimit : long.MaxValue, maximumBytes ?? long.MaxValue)) throw budget.Limit(limitName, origin);
                if (length == capacity)
                {
                    var size = NextImageCodecCapacity(capacity, length, origin,
                        Math.Min(useImageLimit ? ImageCodecEncodedLimit : long.MaxValue, maximumBytes ?? long.MaxValue), limitName);
                    var grown = ResizeImageCodecPayload(bytes, length, size, origin, retain);
                    ClearOwnedPlaintext(bytes);
                    budget.ReleaseStorage(held);
                    bytes = grown; capacity = size; held = ImageCodecArrayStorage(capacity);
                }
                budget.Work(1, origin);
                if (retain) bytes![length] = (byte)next;
                length++;
            }
            await lease.SealAsync().ConfigureAwait(false); lease = null;
            if (capacity != length || length == 0)
            {
                var exact = ResizeImageCodecPayload(bytes, length, length, origin, retain);
                ClearOwnedPlaintext(bytes);
                bytes = exact;
                budget.ReleaseStorage(held);
            }
            held = 0; return (bytes, length);
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { if (lease is not null && !lease.IsClosed) await lease.CloseAsync(true, primary).ConfigureAwait(false); }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally { if (held != 0) ClearOwnedPlaintext(bytes); lease = null; bytes = []; decodedByte = null; budget.ReleaseStorage(held + 1024); }
        }
        async ValueTask<int> Byte()
        {
            if (lease!.Chain is { } chain) return await chain.ReadByteAsync().ConfigureAwait(false);
            if (lease.Flate is { } flate) return await flate.ReadByteAsync().ConfigureAwait(false);
            if (lease.Hex is { } hex) return await hex.ReadByteAsync().ConfigureAwait(false);
            if (lease.Base85 is { } base85) return await base85.ReadByteAsync().ConfigureAwait(false);
            budget.Work(1, origin); if (lease.Consumed == lease.Length) return -1;
            var next = await asyncLexer!.AtAsync(lease.Start + lease.Consumed).ConfigureAwait(false); lease.Consumed++; return next;
        }
    }
}
