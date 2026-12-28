namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // Private staged seam. The text interpreter supplies semantic safe points;
    // this dispatcher performs no text operations and owns no extracted result.
    private AsyncReplayDispatcher CreateAsyncReplayDispatcher()
    {
        // Two terminal-helper slots are admitted now so cleanup never needs
        // a fallible storage admission after an operation failure.
        budget.Storage(2048 + 2 * 512);
        try { return new(this); }
        catch { budget.ReleaseStorage(2048 + 2 * 512); throw; }
    }

    private sealed class AsyncReplayDispatcher(BlankPageParser parser)
    {
        private BlankPageParser? owner = parser;
        private AsyncReplayBody? active;
        private AsyncReplayBody?[]? checkpoints;
        private int count;
        private bool failed, closed;
        internal bool HasActiveBody => active is not null;
        private static long CapacityStorage(int capacity) => checked((64L + 256L * capacity + 7) & ~7L);
        private void Check()
        { if (closed || failed) throw owner!.budget.Malformed(); }
        internal AsyncReplayBody Open(Value contents, bool formMode = false)
        {
            Check();
            if (active is not null || contents is not Reference and not Array) throw owner!.budget.Malformed();
            return active = new(this, contents, formMode);
        }
        private void Grow()
        {
            var current = owner!;
            var previous = checkpoints?.Length ?? 0;
            if (count < previous) return;
            if (previous == System.Array.MaxLength) throw current.budget.Limit("MaxAccountedStorageBytes");
            var capacity = (int)Math.Min(System.Array.MaxLength, previous == 0 ? 1L : 2L * previous);
            var held = CapacityStorage(capacity);
            current.budget.Storage(held);
            AsyncReplayBody?[]? next = null;
            try
            {
                next = new AsyncReplayBody?[capacity];
                for (var i = 0; i < count; i++)
                { current.budget.Work(1); next[i] = checkpoints![i]; }
                var old = checkpoints; checkpoints = next; next = null;
                if (old is not null)
                { System.Array.Clear(old); old = null; current.budget.ReleaseStorage(CapacityStorage(previous)); }
            }
            catch { if (next is not null) System.Array.Clear(next); next = null; current.budget.ReleaseStorage(held); throw; }
        }
        internal async ValueTask SuspendAsync(AsyncObjectTokens adapter)
        {
            Check(); var body = active ?? throw owner!.budget.Malformed();
            if (body.Reading || !adapter.ReadsFrom(body)) throw owner!.budget.Malformed();
            owner!.budget.Storage(512);
            try
            {
                Grow();
                adapter.FreezeReplay(); body.Adapter = adapter; body.AdapterPosition = adapter.Position;
                await body.DetachAsync().ConfigureAwait(false);
                active = null; checkpoints![count++] = body;
            }
            catch { failed = true; throw; }
            finally { body = null!; adapter = null!; owner!.budget.ReleaseStorage(512); }
        }
        internal async ValueTask ResumeAsync()
        {
            Check();
            if (active is not null || count == 0) throw owner!.budget.Malformed();
            owner!.budget.Storage(512);
            var body = checkpoints![--count]!; checkpoints[count] = null; active = body;
            try
            {
                await body.ReplayAsync().ConfigureAwait(false);
                body.Adapter!.ResumeReplay(body.AdapterPosition); body.Adapter = null;
            }
            catch { failed = true; throw; }
            finally { body = null!; owner!.budget.ReleaseStorage(512); }
        }
        internal async ValueTask CompleteActiveAsync(Exception? primary = null)
        {
            var body = active; active = null;
            try { if (body is not null) await body.DetachAsync(primary).ConfigureAwait(false); }
            catch { failed = true; throw; }
            finally { body?.Clear(); body = null; }
        }
        internal async ValueTask CloseAsync(Exception? primary = null)
        {
            if (closed) return;
            closed = true; var current = owner!;
            try { await CompleteActiveAsync(primary).ConfigureAwait(false); }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally
            {
                if (checkpoints is { } slots)
                {
                    var capacity = slots.Length;
                    for (var i = count - 1; i >= 0; i--)
                    { var body = slots[i]; slots[i] = null; body?.Clear(); body = null; }
                    count = 0; checkpoints = null; slots = null!;
                    current.budget.ReleaseStorage(CapacityStorage(capacity));
                }
                owner = null; active = null; current.budget.ReleaseStorage(2048 + 2 * 512); current = null!;
            }
        }

        internal sealed class AsyncReplayBody(AsyncReplayDispatcher dispatcher, Value contents, bool formMode = false) : IAsyncProvenanceInput
        {
            private AsyncReplayDispatcher? dispatcher = dispatcher;
            private Value? contents = contents;
            private AsyncRawVectorLease? lease;
            private Reference? reference;
            private AsyncRevisionOwner? selectedOwner;
            private Dictionary? header;
            private Entry descriptor;
            private long bound, start, length, frameEnd, fetched;
            private int member;
            private readonly bool formMode = formMode;
            internal TextFormDefinition? PreparedForm => lease?.PreparedForm;
            internal bool Reading;
            internal AsyncObjectTokens? Adapter;
            internal long AdapterPosition;
            private BlankPageParser Owner => dispatcher!.owner!;
            public AsyncByteStamp LastByte
            {
                get
                {
                    var raw = lease!.SecurityWindow is null && lease.Hex is null && lease.Base85 is null && lease.Flate is null && lease.Chain is null;
                    return new(reference, member, raw ? start + lease.Consumed - 1 : start, raw,fetched-1);
                }
            }
            private ValueTask<AsyncRawVectorLease> OpenMemberAsync(AsyncRawVectorLease? prepared = null)
            {
                var current = Owner;
                return current.OpenAsyncVectorLease(reference, allowAsciiHex: true, allowAscii85: true,
                    allowFlate: true, allowPrediction: true, allowPng: true, allowChain: true, allowNativeChain: true,
                    allowUpstreamNative: true, allowTwoNative: true, allowTwoUpstream: true, allowThreeNative: true,
                    allowThreeUpstream: true, allowActualNativeCount: true, allowChainPrediction: true,
                    allowChainPng: true, captureReplayHeader: true, formContext: formMode, preparedLease: prepared);
            }
            private AsyncRevisionOwner? SelectedOwner()
            {
                var current = Owner;
                if (current.asyncLookup is null) return null;
                current.budget.Work(1);
                if (!current.asyncLookup.TryGetValue(reference!.Object, out var selected)) throw current.budget.Malformed();
                return selected.Owner;
            }
            internal async ValueTask<long> PrepareSingleAsync()
            {
                var current = Owner; current.budget.Storage(512);
                try
                {
                    if (dispatcher!.active != this || member != 0 || contents is not Reference selected)
                        throw current.budget.Malformed();
                    reference = selected; member = 1;
                    lease = await OpenMemberAsync().ConfigureAwait(false);
                    CaptureMember(); return start;
                }
                catch { dispatcher!.failed = true; throw; }
                finally { current.budget.ReleaseStorage(512); current = null!; }
            }
            internal async ValueTask<long> PrepareFormAsync(AsyncRawVectorLease prepared)
            {
                var current = Owner; lease = prepared; var helperReserved = false;
                try
                {
                    current.budget.Storage(512); helperReserved = true;
                    if (!formMode || dispatcher!.active != this || member != 0 || contents is not Reference selected
                        || prepared.HeaderReference != selected || prepared.IsImage) throw current.budget.Malformed();
                    reference = selected; member = 1;
                    lease = await OpenMemberAsync(prepared).ConfigureAwait(false);
                    CaptureMember(); return start;
                }
                catch { if (prepared.IsClosed) lease = null; throw; }
                finally { prepared = null!; if (helperReserved) current.budget.ReleaseStorage(512); current = null!; }
            }
            private void CaptureMember()
            {
                var current = Owner;
                if (!current.TryAsyncEntry(reference!.Object, out descriptor)) throw current.budget.Malformed();
                selectedOwner = SelectedOwner(); bound = current.AsyncObjectEnd(reference.Object);
                start = lease!.Start; length = lease.Length; frameEnd = lease.FrameEnd;
                header = lease.ReplayHeader; fetched = 0;
            }
            public async ValueTask<int> ReadAsync()
            {
                if (Reading || dispatcher!.active != this || Adapter is not null) throw Owner.budget.Malformed();
                var current = Owner; current.budget.Storage(512); Reading = true;
                try
                {
                    while (true)
                    {
                        if (lease is null)
                        {
                            current.budget.Work(1);
                            if (contents is Array array)
                            {
                                if (member == array.Items.Count) return -1;
                                reference = array.Items[member++] as Reference ?? throw current.budget.Malformed();
                            }
                            else
                            { if (member != 0) return -1; member++; reference = (Reference)contents!; }
                            lease = await OpenMemberAsync().ConfigureAwait(false);
                            CaptureMember();
                        }
                        var value = await ReadMemberByteAsync().ConfigureAwait(false);
                        if (value >= 0) { fetched = checked(fetched + 1); return value; }
                        var terminal = lease; lease = null;
                        try { await terminal.SealAsync().ConfigureAwait(false); }
                        finally { terminal = null; header = null; reference = null; selectedOwner = null; fetched = 0; }
                    }
                }
                catch { dispatcher!.failed = true; throw; }
                finally { Reading = false; current.budget.ReleaseStorage(512); current = null!; }
            }
            private async ValueTask<int> ReadMemberByteAsync()
            {
                var current = Owner; var body = lease!;
                AsyncFlate? flate = null; AsyncAsciiHex? hex = null; AsyncAscii85? base85 = null; AsyncAsciiChain? chain = null;
                current.budget.Storage(512, body.Start);
                try
                {
                    flate = body.Flate; hex = body.Hex; base85 = body.Base85; chain = body.Chain;
                    if (flate is not null) return await flate.ReadByteAsync().ConfigureAwait(false);
                    if (hex is not null) return await hex.ReadByteAsync().ConfigureAwait(false);
                    if (base85 is not null) return await base85.ReadByteAsync().ConfigureAwait(false);
                    if (chain is not null) return await chain.ReadByteAsync().ConfigureAwait(false);
                    if (body.Consumed == body.Length) return -1;
                    var value = await current.asyncLexer!.AtAsync(body.Start + body.Consumed).ConfigureAwait(false);
                    if (value < 0) throw current.budget.Malformed(body.Start);
                    current.budget.Work(1, body.Start); body.Consumed++; return value;
                }
                finally
                { flate = null; hex = null; base85 = null; chain = null; body = null!; current.budget.ReleaseStorage(512); current = null!; }
            }
            internal ValueTask DetachAsync(Exception? primary = null)
            {
                var terminal = lease; lease = null;
                return terminal is null ? ValueTask.CompletedTask : terminal.CloseAsync(true, primary);
            }
            internal async ValueTask ReplayAsync()
            {
                // A completed boundary has no active member to reopen.
                if (reference is null) return;
                var current = Owner;
                current.budget.Storage(512);
                try
                {
                if (!current.TryAsyncEntry(reference.Object, out var now) || now != descriptor
                    || !ReferenceEquals(selectedOwner, SelectedOwner()) || current.AsyncObjectEnd(reference.Object) != bound)
                    throw current.budget.Malformed(start);
                lease = await OpenMemberAsync().ConfigureAwait(false);
                if (lease.Start != start || lease.Length != length || lease.FrameEnd != frameEnd
                    || !current.SameReplayHeader(header!, lease.ReplayHeader!, start)
                    || formMode && !current.SameAsyncFormMetadata(header!, lease.ReplayHeader!, start)) throw current.budget.Malformed(start);
                // An unfiltered member has a one-to-one byte offset and no decoder
                // state. Its prefix was already consumed before suspension.
                if (fetched > 0 && lease is { SecurityWindow: null, Hex: null, Base85: null, Flate: null, Chain: null }
                    && current.asyncLexer!.SecurityWindow is null && current.budget.SecurityDictionaryStart is null
                    && current.budget.AssetEncoded is null && current.budget.ActiveRecoveryScan is null)
                {
                    if ((ulong)fetched > (ulong)length) throw current.budget.Malformed(start);
                    current.budget.Work(1, start);
                    current.asyncLexer.UseReplayBuffers();
                    lease.Consumed = fetched;
                    return;
                }
                for (long skipped = 0; skipped < fetched; skipped++)
                {
                    current.budget.Work(1, start);
                    if (await ReadMemberByteAsync().ConfigureAwait(false) < 0) throw current.budget.Malformed(start);
                }
                }
                finally { current.budget.ReleaseStorage(512); current = null!; }
            }
            internal void Clear()
            { Adapter = null; contents = null; header = null; reference = null; selectedOwner = null; dispatcher = null; lease = null; }
        }
    }

    // Approved headers contain bounded arrays and scalar predictor dictionaries.
    // No encoded body copy/hash or decoded prefix participates in identity.
    private bool SameReplayHeader(Dictionary first, Dictionary second, long origin)
    {
        return SameReplayField(first, second, "Filter", origin, 0)
            && SameReplayField(first, second, "DecodeParms", origin, 0);
    }
    private bool SameReplayField(Dictionary first, Dictionary second, string name, long origin, int depth)
    {
        // Bounded lookup key and scalar traversal are covered by helper512;
        // never enumerate an attacker-sized SortedDictionary traversal stack.
        budget.Storage(512, origin);
        byte[]? key = null;
        Value? left = null, right = null;
        try
        {
            key = new byte[name.Length];
            for (var i = 0; i < key.Length; i++) { budget.Work(1, origin); key[i] = (byte)name[i]; }
            first.Items.TryGetValue(key, out left); second.Items.TryGetValue(key, out right);
            if (left is null or Null) return right is null or Null;
            return right is not null && SameReplayValue(left, right, origin, depth + 1);
        }
        finally { key = null; left = right = null; budget.ReleaseStorage(512); }
    }
    private bool SameReplayValue(Value first, Value second, long origin, int depth)
    {
        budget.Storage(512, origin);
        try
        {
            budget.Work(1, origin);
            if (depth > 4 || first.GetType() != second.GetType()) return false;
            if (first is Null) return true;
            if (first is Number number) return number == (Number)second;
            if (first is Reference reference) return reference == (Reference)second;
            if (first is Name name)
            {
                var bytes = ((Name)second).Bytes;
                if (name.Bytes.Length != bytes.Length) return false;
                for (var i = 0; i < bytes.Length; i++)
                { budget.Work(1, origin); if (name.Bytes[i] != bytes[i]) return false; }
                return true;
            }
            if (first is Array array)
            {
                var other = (Array)second;
                if (array.Items.Count != other.Items.Count) return false;
                for (var i = 0; i < array.Items.Count; i++)
                    if (!SameReplayValue(array.Items[i], other.Items[i], origin, depth + 1)) return false;
                return true;
            }
            if (first is Dictionary dictionary)
            {
                var other = (Dictionary)second;
                if (dictionary.Items.Count != other.Items.Count) return false;
                return SameReplayField(dictionary, other, "Predictor", origin, depth)
                    && SameReplayField(dictionary, other, "Columns", origin, depth)
                    && SameReplayField(dictionary, other, "Colors", origin, depth)
                    && SameReplayField(dictionary, other, "BitsPerComponent", origin, depth);
            }
            return false;
        }
        finally { budget.ReleaseStorage(512); }
    }
}
