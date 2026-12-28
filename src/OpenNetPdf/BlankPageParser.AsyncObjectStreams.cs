using System.Buffers;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask<long> ReadObjectStreamLengthAsync(Dictionary dictionary, int depth, long origin)
    {
        budget.Storage(512, origin);
        try
        {
        var value = Required(dictionary, "Length");
        if (value is Reference reference)
        {
            budget.Work(1, origin);
            if (!TryAsyncEntry(reference.Object, out var entry) || entry.Kind == EntryKind.Compressed)
                throw budget.Malformed(origin);
            if (depth >= budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth", origin);
            value = await ResolveAsync(reference, depth + 1, lengthValue: true).ConfigureAwait(false);
        }
        return value is Number { Integer: >= 0 } number ? number.Integer.Value : throw budget.Malformed(origin);
        }
        finally { budget.ReleaseStorage(512); }
    }

    private async ValueTask<Value> ResolveCompressedAsync(Reference reference, Entry entry, int depth)
    {
        if (reference.Generation != 0 || !TryAsyncEntry(entry.Offset, out var container)
            || container.Kind != EntryKind.Ordinary || container.Generation != 0) throw budget.Malformed();
        if (resolved.TryGetValue(reference.Object, out var cached)) return cached;
        budget.Storage(512, container.Offset); // Retained cache/active-member/container bookkeeping.
        budget.Storage(512, container.Offset); // Live resolution helper, separate from cache bookkeeping.
        var addedMember = false; var addedContainer = false;
        var input = asyncLexer!; var saved = input.Position; var end = input.End;
        AsyncObjectBody? body = null; AsyncObjectTokens? cursor = null; AsyncXrefFilterSetup? setup = null;
        AsyncRawVectorLease? initializingLease = null;
        ObjectPair[]? pairs = null;
        long[]? smallNumbers = null;
        SortedSet<long>? numbers = null;
        long temporary = 0; var coordinatorReserved = false; var ownerReserved = false;
        Exception? primary = null;
        try
        {
            if (!resolving.Add(reference.Object)) throw budget.Malformed(container.Offset);
            addedMember = true;
            if (!resolving.Add(entry.Offset)) throw budget.Malformed(container.Offset);
            addedContainer = true;
            var containerEnd = AsyncObjectEnd(entry.Offset);
            input.Position = container.Offset; input.End = containerEnd;
            if (Unsigned(await input.NextAsync().ConfigureAwait(false)) != entry.Offset
                || Unsigned(await input.NextAsync().ConfigureAwait(false)) != 0) throw budget.Malformed(container.Offset);
            await ExpectAsync("obj").ConfigureAwait(false);
            var dictionary = RequireDictionary(await ReadValueAsync(0).ConfigureAwait(false));
            dictionary=await ValidateSecurityStreamFilters(dictionary, true).ConfigureAwait(false);
            RequireName(dictionary, "Type", "ObjStm");
            Allowed(dictionary, "Type", "N", "First", "Length", "Filter", "DecodeParms", "Extends");
            var count = RequiredInteger(dictionary, "N"); var first = RequiredInteger(dictionary, "First");
            if (count < 0 || first < 0 || entry.MemberIndex < 0 || entry.MemberIndex >= count) throw budget.Malformed(container.Offset);
            if (count > budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects", container.Offset);
            if (count > budget.Limits.MaxCollectionEntries) throw budget.Limit("MaxCollectionEntries", container.Offset);
            if (count > System.Array.MaxLength) throw budget.Limit("MaxAccountedStorageBytes", container.Offset);
            budget.Storage(2048, container.Offset); coordinatorReserved = true;
            setup = ReadAsyncXrefSetup(dictionary, container.Offset, objectStream: true);
            setup.Header=dictionary; // Preserve the actual selected security role through codec normalization.
            await ValidateObjectCollectionAsync(dictionary, entry.Offset, container.Offset, depth).ConfigureAwait(false);
            var length = await ReadObjectStreamLengthAsync(dictionary, depth, container.Offset).ConfigureAwait(false);
            budget.Storage(128, container.Offset); ownerReserved = true;
            try
            {
                initializingLease = await OpenAsyncVectorLease(null, true, true, true, true, true, true, true, true,
                    true, true, true, true, true, true, true, setup, container.Offset, containerEnd, length, rawFullLength: true, objectFirst: first).ConfigureAwait(false);
            }
            finally
            {
                setup.Header = null; setup.Filters = null; setup.GeneralParameters = null; setup.ObjectParameterFilters = null; setup.ObjectParameterSlots = null; setup = null;
            }
            body = new AsyncObjectBody(this) { Lease = initializingLease }; activeObjectBody = body;
            initializingLease = null; coordinatorReserved = ownerReserved = false;
            var origin = body.Lease.Start;
            budget.Storage(4096, origin); temporary += 4096;
            long pairStorage;
            try { pairStorage = checked(32L + count * 160L); }
            catch (OverflowException) { throw budget.Limit("MaxAccountedStorageBytes", origin); }
            budget.Storage(pairStorage, origin); temporary += pairStorage;
            budget.Work(count, origin);
            var pairCount = (int)count;
            pairs = ArrayPool<ObjectPair>.Shared.Rent(pairCount);
            if (pairCount <= 64) smallNumbers = ArrayPool<long>.Shared.Rent(pairCount);
            else numbers = new SortedSet<long>(new ObjectNumberComparer(budget, origin));
            cursor = new AsyncObjectTokens(budget, body, origin) { End = first };
            for (var i = 0; i < pairCount; i++)
            {
                budget.Work(1, origin);
                var number = Unsigned(await cursor.NextAsync().ConfigureAwait(false), origin);
                var offset = Unsigned(await cursor.NextAsync().ConfigureAwait(false), origin);
                if (number == 0 || !(smallNumbers is null ? numbers!.Add(number) : AddObjectNumber(smallNumbers, i, number, origin))
                    || i == 0 && offset != 0
                    || i > 0 && offset <= pairs[i - 1].Offset || offset > long.MaxValue - first)
                    throw budget.Malformed(origin);
                pairs[i] = new(number, offset);
            }
            if ((await cursor.NextAsync().ConfigureAwait(false)).Text.Length != 0 || cursor.Position != first)
                throw budget.Malformed(origin);
            var selected = (int)entry.MemberIndex;
            if (pairs[selected].Number != reference.Object) throw budget.Malformed(origin);
            var selectedStart = first + pairs[selected].Offset;
            var selectedEnd = selected + 1 == pairCount ? long.MaxValue : first + pairs[selected + 1].Offset;
            cursor.End = long.MaxValue;
            await cursor.SkipUnparsedObjectBytesAsync(selectedStart).ConfigureAwait(false);
            if (cursor.Position < selectedStart) throw budget.Malformed(origin);
            cursor.End = selectedEnd;
            budget.Storage(64, origin);
            var value = await ReadValueAsync(0, cursor).ConfigureAwait(false);
            if (value is Reference || (await cursor.NextAsync().ConfigureAwait(false)).Text.Length != 0)
                throw budget.Malformed(origin);
            cursor.End = long.MaxValue;
            await cursor.SkipUnparsedObjectBytesAsync(long.MaxValue).ConfigureAwait(false);
            if (cursor.Position < first || pairs[pairCount - 1].Offset > cursor.Position - first) throw budget.Malformed(origin);
            cursor.Clear(); cursor = null;
            await body.FinishAsync().ConfigureAwait(false);
            resolved.Add(reference.Object, value);
            return value;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            cursor?.Clear(); cursor = null;
            if (pairs is not null) ArrayPool<ObjectPair>.Shared.Return(pairs, clearArray: true);
            if (smallNumbers is not null) ArrayPool<long>.Shared.Return(smallNumbers, clearArray: true);
            smallNumbers = null;
            pairs = null; numbers?.Clear(); numbers = null;
            if (setup is not null) { setup.Header = null; setup.Filters = null; setup.GeneralParameters = null; setup.ObjectParameterFilters = null; setup.ObjectParameterSlots = null; setup = null; }
            try
            {
                if (initializingLease is not null)
                {
                    try { await initializingLease.CloseAsync(true, primary).ConfigureAwait(false); }
                    catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
                    finally { initializingLease = null; }
                }
                if (body is not null) await body.CloseAsync(primary is not null, primary).ConfigureAwait(false);
            }
            finally
            {
                body = null; activeObjectBody = null;
                if (ownerReserved) budget.ReleaseStorage(128);
                if (coordinatorReserved) budget.ReleaseStorage(2048);
                if (temporary != 0) budget.ReleaseStorage(temporary);
                if (addedContainer) resolving.Remove(entry.Offset);
                if (addedMember) resolving.Remove(reference.Object);
                input.End = end; input.Position = saved; input = null!;
                budget.ReleaseStorage(512);
            }
        }
    }

    private bool AddObjectNumber(long[] numbers, int count, long number, long origin)
    {
        int low = 0, high = count - 1;
        while (low <= high)
        {
            var index = low + (high - low) / 2;
            budget.Work(1, origin);
            if (numbers[index] == number) return false;
            if (numbers[index] < number) low = index + 1;
            else high = index - 1;
        }
        int shifted = count - low;
        budget.Work(shifted + 1, origin);
        numbers.AsSpan(low, shifted).CopyTo(numbers.AsSpan(low + 1, shifted));
        numbers[low] = number;
        return true;
    }

    private async ValueTask ValidateObjectCollectionAsync(Dictionary header, long objectNumber, long origin, int depth)
    {
        if (!TryGet(header, "Extends", out var link) || link is Null) return;
        var input = asyncLexer!; var saved = input.Position; var end = input.End;
        budget.Storage(640, origin); long temporary = 640; // Scalar frame128 plus live async helper512.
        SortedSet<long>? visited = null;
        try
        {
            visited = new SortedSet<long>(new ObjectNumberComparer(budget, origin));
            budget.Storage(256, origin); temporary += 256; visited.Add(objectNumber);
            var currentOrigin = origin; var traversalDepth = depth;
            while (true)
            {
                budget.Work(1, currentOrigin);
                if (!TryGet(header, "Extends", out link) || link is Null) break;
                if (link is not Reference { Generation: 0 } reference) throw budget.Malformed(currentOrigin);
                if (traversalDepth >= budget.Limits.MaxReferenceTraversalDepth)
                    throw budget.Limit("MaxReferenceTraversalDepth", currentOrigin);
                traversalDepth++; budget.Work(1, currentOrigin);
                if (!TryAsyncEntry(reference.Object, out var entry) || entry.Kind != EntryKind.Ordinary || entry.Generation != 0)
                    throw budget.Malformed(currentOrigin);
                if (visited.Contains(reference.Object)) throw budget.Malformed(currentOrigin);
                if (visited.Count >= budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects", currentOrigin);
                budget.Storage(256, entry.Offset); temporary += 256; visited.Add(reference.Object);
                budget.Storage(64, entry.Offset); temporary += 64;
                if (!resolving.Add(reference.Object)) throw budget.Malformed(entry.Offset);
                try
                {
                    var linkedEnd = AsyncObjectEnd(reference.Object);
                    input.Position = entry.Offset; input.End = linkedEnd;
                    if (Unsigned(await input.NextAsync().ConfigureAwait(false)) != reference.Object
                        || Unsigned(await input.NextAsync().ConfigureAwait(false)) != 0) throw budget.Malformed(entry.Offset);
                    await ExpectAsync("obj").ConfigureAwait(false);
                    header = RequireDictionary(await ReadValueAsync(0).ConfigureAwait(false));
                    RequireName(header, "Type", "ObjStm");
                    Allowed(header, "Type", "N", "First", "Length", "Filter", "DecodeParms", "Extends");
                    var count = RequiredInteger(header, "N"); var first = RequiredInteger(header, "First");
                    if (count < 0 || first < 0) throw budget.Malformed(entry.Offset);
                    if (count > budget.Limits.MaxIndirectObjects) throw budget.Limit("MaxIndirectObjects", entry.Offset);
                    if (count > budget.Limits.MaxCollectionEntries) throw budget.Limit("MaxCollectionEntries", entry.Offset);
                    var length = await ReadObjectStreamLengthAsync(header, traversalDepth, entry.Offset).ConfigureAwait(false);
                    await ExpectAsync("stream").ConfigureAwait(false);
                    var begin = input.Position;
                    var firstByte = await input.AtAsync(begin).ConfigureAwait(false);
                    if (firstByte == 10) begin++;
                    else if (firstByte == 13 && await input.AtAsync(begin + 1).ConfigureAwait(false) == 10) begin += 2;
                    else throw budget.Malformed(begin);
                    if (begin > linkedEnd || length > linkedEnd - begin) throw budget.Malformed(begin);
                    if ((!TryGet(header, "Filter", out var filter) || filter is Null || filter is Array { Items.Count: 0 }) && first > length)
                        throw budget.Malformed(begin);
                    input.Position = begin + length;
                    var ending = await input.AtAsync(input.Position).ConfigureAwait(false);
                    if (ending == 10) input.Position++;
                    else if (ending == 13)
                    { input.Position++; if (await input.AtAsync(input.Position).ConfigureAwait(false) == 10) input.Position++; }
                    for (var i = 0; i < 9; i++)
                        if (await input.AtAsync(input.Position + i).ConfigureAwait(false) != "endstream"[i]) throw budget.Malformed(begin);
                    await ExpectAsync("endstream").ConfigureAwait(false); await ExpectAsync("endobj").ConfigureAwait(false);
                    currentOrigin = entry.Offset;
                }
                finally { resolving.Remove(reference.Object); }
            }
        }
        finally
        {
            header = null!; link = null!; visited?.Clear(); visited = null;
            input.End = end; input.Position = saved; input = null!; budget.ReleaseStorage(temporary);
        }
    }
}
