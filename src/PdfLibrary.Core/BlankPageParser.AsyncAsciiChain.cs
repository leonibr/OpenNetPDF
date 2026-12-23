using System.Security.Cryptography;

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Descriptors include a managed-state reference within the admitted96 bytes.
    private sealed partial class AsyncAsciiChain
    {
        private const int Capacity = 1024;
        private ReaderBudget? budget;
        private PdfAsyncLexer? input;
        private byte[]? kinds;
        private Stage[]? stages;
        private byte[][]? edges;
        private readonly long origin, length, allowance;
        private long consumed, accepted, debited;
        private int cached = -1;
        private bool closed;
        private NativeChainOwner? nativeOwner;
        private object?[]? nativeOwners;
        private long managedOwnerStorage;
        private long attachmentObserverStorage;
        internal static long Storage(int count) => checked(192L + 96L * count + 1064L * (count - 1));
        internal AsyncAsciiChain(ReaderBudget budget, PdfAsyncLexer input, long origin, long length, byte[] kinds, bool twoNative = false, bool twoUpstream = false, bool threeNative = false, bool threeUpstream = false, int actualNativeCount = 0, bool parameterChain = false, TiffPrediction? prediction = null, int predictionIndex = -1, bool twoParameterChain = false, BlankPageParser? setupOwner = null, Array? parameterSlots = null, TiffPrediction?[]? managedPredictions = null)
        {
            this.budget = budget; this.input = input; this.origin = origin; this.length = length; this.kinds = kinds;
            allowance = budget.Limits.MaxLifetimeContentBytes - budget.LifetimeContentBytes;
            try
            {
                var hasManaged = false;
                for (var i = 0; i < kinds.Length; i++) { budget.Work(1, origin); hasManaged |= kinds[i] >= 3; }
                if (hasManaged)
                {
                    actualNativeCount = 0;
                    for (var i = 0; i < kinds.Length; i++) { budget.Work(1, origin); if (kinds[i] == 1) actualNativeCount++; }
                }
                var generalPrediction = parameterSlots is not null || hasManaged;
                if (generalPrediction)
                {
                    if (hasManaged)
                    {
                        var ownerStorage = checked((64L + 8L * (actualNativeCount + 1L) + 7L) & ~7L);
                        budget.Storage(ownerStorage, origin); managedOwnerStorage = ownerStorage;
                    }
                    budget.Work((long)actualNativeCount + 1, origin);
                    nativeOwners = new object?[checked(actualNativeCount + 1)];
                }
                else if (parameterChain)
                {
                    nativeOwners = new object?[twoParameterChain ? 3 : 2];
                    nativeOwners[^1] = new TiffChainController(prediction, predictionIndex);
                }
                else if (actualNativeCount >= 4)
                {
                    budget.Work((long)actualNativeCount + 1, origin);
                    nativeOwners = new object?[checked(actualNativeCount + 1)];
                }
                else if (threeNative || threeUpstream) nativeOwners = new object?[4];
                else if (twoUpstream) nativeOwners = new object?[3];
                else if (twoNative) nativeOwners = new NativeChainOwner?[2];
                if (actualNativeCount >= 4 || generalPrediction) budget.Work(kinds.Length, origin);
                stages = new Stage[kinds.Length];
                if (actualNativeCount >= 4 || generalPrediction) budget.Work(kinds.Length - 1, origin);
                edges = new byte[kinds.Length - 1][];
                var nativeSlot = 0;
                for (var i = 0; i < kinds.Length; i++)
                {
                    budget.Work(1, origin); stages[i].High = -1; stages[i].Is85 = kinds[i] == 2;
                    stages[i].Kind = kinds[i];
                    stages[i].IsNative = kinds[i] == 1;
                    if ((twoNative || actualNativeCount >= 4 || generalPrediction) && stages[i].IsNative) stages[i].NativeSlot = nativeSlot++;
                    if (i < edges.Length)
                    {
                        budget.Work(1, origin);
                        if (actualNativeCount >= 4 || generalPrediction) budget.Work(Capacity, origin);
                        edges[i] = new byte[Capacity];
                    }
                }
                if (hasManaged)
                {
                    nativeOwners![^1] = new GeneralPredictionDriver(budget, kinds, managedPredictions, actualNativeCount, origin);
                    for (var i = 0; i < kinds.Length; i++)
                    {
                        budget.Work(1, origin);
                        if (kinds[i] >= 3)
                            stages[i].Managed = new ManagedFilterState(budget, origin, kinds[i], managedPredictions?[i]);
                    }
                }
                else if (generalPrediction)
                    nativeOwners![^1] = new GeneralPredictionDriver(setupOwner!, kinds, parameterSlots!, actualNativeCount, origin);
                else if (actualNativeCount >= 4)
                    nativeOwners![^1] = new GeneralNativeDriver(budget, kinds, actualNativeCount, origin);
                else if (threeUpstream)
                {
                    var first = -1; var second = -1; var third = -1;
                    for (var i = 0; i < kinds.Length; i++)
                    {
                        budget.Work(1, origin);
                        if (!stages[i].IsNative) continue;
                        if (first < 0) first = i; else if (second < 0) second = i; else third = i;
                    }
                    nativeOwners![^1] = new TripleDemandDriver(first, second, third);
                }
                else if (twoUpstream || threeNative)
                {
                    var first = -1; var second = -1;
                    for (var i = 0; i < kinds.Length; i++)
                    {
                        budget.Work(1, origin);
                        if (!stages[i].IsNative) continue;
                        if (threeNative && i == 0) continue;
                        if (first < 0) first = i; else second = i;
                    }
                    nativeOwners![^1] = new DualDemandDriver(first, second);
                }
                if (stages[0].IsNative && actualNativeCount < 4 && !generalPrediction) SetNative(0, new NativeChainOwner(budget, input, origin, length));
            }
            catch
            {
                ClearPlaintextEdges();
                if (stages is not null) for (var i = stages.Length - 1; i >= 0; i--)
                { stages[i].Managed?.Dispose(); stages[i].Managed = null; }
                if (nativeOwners is not null && nativeOwners[^1] is TiffChainController controller) controller.Clear();
                if (nativeOwners is not null && nativeOwners[^1] is GeneralPredictionDriver predictionDriver) predictionDriver.Close();
                if (managedOwnerStorage != 0) { budget.ReleaseStorage(managedOwnerStorage); managedOwnerStorage = 0; }
                nativeOwner = null; nativeOwners = null;
                stages = null; edges = null; this.kinds = null; this.input = null; this.budget = null; throw;
            }
        }
        internal ValueTask CloseAsync(bool abandoning, Exception? primary = null)
        {
            if (nativeOwner is null && nativeOwners is null) { Close(); return ValueTask.CompletedTask; }
            return DisposeAndCloseAsync(abandoning, primary);
        }
        private async ValueTask DisposeAndCloseAsync(bool abandoning, Exception? primary)
        {
            try
            {
                if (nativeOwners is not null && nativeOwners[^1] is GeneralPredictionDriver predictionDriver)
                {
                    try { await DisposePredictionOwnersAsync(predictionDriver, abandoning, primary).ConfigureAwait(false); }
                    finally { predictionDriver = null!; }
                }
                else if (nativeOwners is { Length: 3 } && nativeOwners[^1] is TiffChainController)
                    await DisposeTwoPredictionOwnersAsync(abandoning, primary).ConfigureAwait(false);
                else if (nativeOwners is { Length: 2 } && nativeOwners[1] is TiffChainController)
                    await DisposeNativeSlotAsync(0, abandoning, primary).ConfigureAwait(false);
                else if (nativeOwners is { Length: >= 5 } && nativeOwners[^1] is GeneralNativeDriver general)
                {
                    try { await DisposeGeneralOwnersAsync(general, abandoning, primary).ConfigureAwait(false); }
                    finally { general = null!; }
                }
                else if (nativeOwners is null) await DisposeNativeAsync(0, abandoning, primary).ConfigureAwait(false);
                else
                {
                    Exception? failure = primary;
                    if (nativeOwners.Length >= 3)
                    {
                        var downstream = nativeOwners.Length - 2;
                        var poison = failure ?? new ObjectDisposedException(nameof(AsyncAsciiChain));
                        ((NativeChainOwner?)nativeOwners[downstream])?.Demand?.Invalidate(poison);
                        ((NativeChainOwner?)nativeOwners[downstream - 1])?.Demand?.Invalidate(poison);
                        if (nativeOwners[^1] is TripleDemandDriver)
                            ((NativeChainOwner?)nativeOwners[0])?.Demand?.Invalidate(poison);
                        ChainDemand? joining = null;
                        try
                        {
                            joining = ((NativeChainOwner?)nativeOwners[downstream])?.Demand;
                            if (joining is not null) await joining.JoinAsync(poison).ConfigureAwait(false);
                            joining = null;
                            joining = ((NativeChainOwner?)nativeOwners[downstream - 1])?.Demand;
                            if (joining is not null) await joining.JoinAsync(poison).ConfigureAwait(false);
                            if (nativeOwners[^1] is TripleDemandDriver)
                            {
                                joining = null;
                                joining = ((NativeChainOwner?)nativeOwners[0])?.Demand;
                                if (joining is not null) await joining.JoinAsync(poison).ConfigureAwait(false);
                            }
                        }
                        finally { joining = null; poison = null!; }
                    }
                    if (nativeOwners.Length == 4)
                    {
                        try { await DisposeNativeSlotAsync(2, abandoning, failure).ConfigureAwait(false); }
                        catch (Exception error)
                        {
                            if (failure is null) failure = error;
                            else MarkAsyncDecoderCleanupFailed(failure);
                        }
                    }
                    try { await DisposeNativeSlotAsync(1, abandoning, failure).ConfigureAwait(false); }
                    catch (Exception error)
                    {
                        if (failure is null) failure = error;
                        else MarkAsyncDecoderCleanupFailed(failure);
                    }
                    try { await DisposeNativeSlotAsync(0, abandoning, failure).ConfigureAwait(false); }
                    catch (Exception error)
                    {
                        if (failure is null) failure = error;
                        else MarkAsyncDecoderCleanupFailed(failure);
                    }
                    if (primary is null && failure is not null)
                        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
                    failure = null;
                }
            }
            finally { Close(); }
        }
        private NativeChainOwner? GetNative(int index)
            => nativeOwners is null ? nativeOwner : (NativeChainOwner?)nativeOwners[stages![index].NativeSlot];
        private void SetNative(int index, NativeChainOwner owner)
        {
            if (nativeOwners is null) nativeOwner = owner;
            else nativeOwners[stages![index].NativeSlot] = owner;
            if (owner.Demand is { } demand && budget!.AttachmentProduction is { } production)
            {
                // The closure is consumed by the serial driver or its join,
                // never on the concurrent native task's completion thread.
                bool predicted = nativeOwners is not null
                    && (nativeOwners[^1] is TiffChainController { Prediction: not null } single && single.Index == index
                        || nativeOwners[^1] is GeneralPredictionDriver multiple
                            && multiple.Controllers![stages![index].NativeSlot] is not null);
                bool final = !predicted && index == edges!.Length;
                budget.Storage(128, origin); attachmentObserverStorage += 128;
                var observer = new AttachmentNativeProduction(production, final, origin);
                demand.Production = observer.Produced;
            }
        }
        private async ValueTask DisposeNativeAsync(int index, bool abandoning, Exception? primary = null)
        {
            if (nativeOwners is not null)
            {
                await DisposeNativeSlotAsync(stages![index].NativeSlot, abandoning, primary).ConfigureAwait(false);
                return;
            }
            var current = nativeOwner; nativeOwner = null;
            try { if (current is not null) await current.CloseAsync(abandoning, primary).ConfigureAwait(false); }
            finally { current = null; }
        }
        private async ValueTask DisposeNativeSlotAsync(int slot, bool abandoning, Exception? primary)
        {
            var current = (NativeChainOwner?)nativeOwners![slot]; nativeOwners[slot] = null;
            try { if (current is not null) await current.CloseAsync(abandoning, primary).ConfigureAwait(false); }
            finally { current = null; }
        }
        internal void Close()
        {
            if (closed) return;
            closed = true;
            ClearPlaintextEdges();
            var current = budget!;
            if (stages is not null) for (var i = stages.Length - 1; i >= 0; i--)
            { stages[i].Managed?.Dispose(); stages[i].Managed = null; }
            current.LifetimeContentBytes += accepted - debited; debited = accepted;
            if (nativeOwners is not null && nativeOwners[^1] is GeneralPredictionDriver predictionDriver)
            { predictionDriver.Close(); nativeOwners[^1] = null; }
            else if (nativeOwners is not null && nativeOwners[^1] is TiffChainController controller)
            { controller.Clear(); nativeOwners[^1] = null; }
            else if (nativeOwners is { Length: >= 3 })
            {
                if (nativeOwners[^1] is GeneralNativeDriver general) general.Close(current);
                else if (nativeOwners[^1] is TripleDemandDriver triple) triple.Close();
                else ((DualDemandDriver)nativeOwners[^1]!).Close();
                nativeOwners[^1] = null;
            }
            if (managedOwnerStorage != 0) { current.ReleaseStorage(managedOwnerStorage); managedOwnerStorage = 0; }
            if (attachmentObserverStorage != 0) { current.ReleaseStorage(attachmentObserverStorage); attachmentObserverStorage = 0; }
            cached = -1; stages = null; edges = null; kinds = null; nativeOwner = null; nativeOwners = null; input = null; budget = null; current = null!;
        }
        private void ClearPlaintextEdges()
        {
            cached = -1;
            if (edges is not null)
                foreach (var edge in edges) CryptographicOperations.ZeroMemory(edge.AsSpan());
            if (stages is not null)
                for (int i = 0; i < stages.Length; i++)
                { stages[i].Tuple = 0; stages[i].Pending = 0; stages[i].High = -1; }
        }
        internal async ValueTask<int> ReadByteAsync(bool completion = false)
        {
            var current = budget!; current.Storage(512);
            try
            {
                current.Work(1, origin);
                if (nativeOwners is not null && nativeOwners[^1] is GeneralPredictionDriver)
                    return await ReadGeneralPredictionByteAsync(completion).ConfigureAwait(false);
                if (nativeOwners is { Length: >= 5 } && nativeOwners[^1] is GeneralNativeDriver)
                    return await ReadGeneralNativeByteAsync(completion).ConfigureAwait(false);
                if (nativeOwners is { Length: 4 } && nativeOwners[^1] is TripleDemandDriver)
                    return await ReadTripleDemandByteAsync(completion).ConfigureAwait(false);
                if (nativeOwners is { Length: >= 3 } && nativeOwners[^1] is not TiffChainController)
                    return await ReadDualDemandByteAsync(completion).ConfigureAwait(false);
                while (cached < 0)
                {
                    var progress = false;
                    for (var i = 0; i < stages!.Length; i++)
                    {
                        current.Work(1, origin);
                        if (stages[i].Complete) continue;
                        progress |= await AdvanceAsync(i, completion).ConfigureAwait(false);
                        current.Work(1, origin);
                        if (cached >= 0) break;
                    }
                    if (cached >= 0) break;
                    current.Work(1, origin);
                    if (stages[^1].Complete) return -1;
                    if (!progress) throw current.Malformed(origin);
                }
                current.Work(1, origin); var value = cached; cached = -1; return value;
            }
            finally { current.ReleaseStorage(512); current = null!; }
        }
        private async ValueTask<bool> AdvanceAsync(int index, bool completion = false)
        {
            var current = budget!; current.Storage(512);
            try
            {
                current.Work(1, origin);
                if (index < edges!.Length && stages![index].Count == Capacity) return false;
                if (stages![index].Kind >= 3) return await AdvanceManagedAsync(index, completion).ConfigureAwait(false);
                if (stages![index].IsNative && nativeOwners is not null
                    && nativeOwners[^1] is TiffChainController { Prediction: not null } controller && controller.Index == index)
                    return await AdvanceTiffChainAsync(index, controller, completion).ConfigureAwait(false);
                if (stages![index].IsNative) return index == 0
                    ? await AdvanceNativeAsync().ConfigureAwait(false)
                    : await AdvanceUpstreamNativeAsync(index, completion).ConfigureAwait(false);
                if (stages![index].Is85 && stages[index].PendingCount > 0)
                {
                    Output(index, (int)(stages[index].Pending >> 24), completion);
                    stages[index].Pending <<= 8; stages[index].PendingCount--; return true;
                }
                // No reference to a descriptor is live across this source await.
                var value = await InputAsync(index).ConfigureAwait(false);
                current.Work(1, origin);
                if (value == -2) return false;
                ref var stage = ref stages[index];
                if (value == -1)
                {
                    if (!stage.Eod) throw current.Malformed(origin);
                    stage.Complete = true; return true;
                }
                if (AsyncContentWhite(value)) return true;
                if (stage.Eod) throw Unsupported(origin, budget!.OperationName);
                if (!stage.Is85)
                {
                    if (value == '>')
                    {
                        stage.Eod = true;
                        if (stage.High >= 0) { Output(index, stage.High << 4, completion); stage.High = -1; }
                        return true;
                    }
                    current.Work(1, origin);
                    var nibble = value is >= '0' and <= '9' ? value - '0' :
                        value is >= 'A' and <= 'F' ? value - 'A' + 10 : value is >= 'a' and <= 'f' ? value - 'a' + 10 : -1;
                    if (nibble < 0) throw current.Malformed(origin);
                    if (stage.High < 0) stage.High = nibble;
                    else { Output(index, (stage.High << 4) | nibble, completion); stage.High = -1; }
                    return true;
                }
                if (stage.MarkerPending)
                {
                    if (value != '>' || stage.Digits == 1) throw current.Malformed(origin);
                    stage.Eod = true;
                    if (stage.Digits > 1)
                    {
                        var emitted = stage.Digits - 1;
                        while (stage.Digits < 5) { current.Work(1, origin); stage.Tuple = stage.Tuple * 85 + 84; stage.Digits++; }
                        if (stage.Tuple > uint.MaxValue) throw current.Malformed(origin);
                        stage.Pending = (uint)stage.Tuple; stage.PendingCount = emitted;
                        current.AttachmentProduced(stage.Accepted + stage.PendingCount, index == edges.Length, origin);
                    }
                    return true;
                }
                if (value == '~') { stage.MarkerPending = true; return true; }
                if (value == 'z')
                {
                    if (stage.Digits != 0) throw current.Malformed(origin);
                    stage.Pending = 0; stage.PendingCount = 4;
                    current.AttachmentProduced(stage.Accepted + stage.PendingCount, index == edges.Length, origin);
                    return true;
                }
                if (value is < '!' or > 'u') throw current.Malformed(origin);
                current.Work(1, origin); stage.Tuple = stage.Tuple * 85 + (uint)(value - '!'); stage.Digits++;
                if (stage.Digits == 5)
                {
                    if (stage.Tuple > uint.MaxValue) throw current.Malformed(origin);
                    stage.Pending = (uint)stage.Tuple; stage.PendingCount = 4; stage.Tuple = 0; stage.Digits = 0;
                    current.AttachmentProduced(stage.Accepted + stage.PendingCount, index == edges.Length, origin);
                }
                return true;
            }
            finally { current.ReleaseStorage(512); current = null!; }
        }
        private async ValueTask<bool> AdvanceNativeAsync()
        {
            var current = budget!; current.Storage(512);
            var native = GetNative(0)!;
            var range = native.Range!;
            try
            {
                var room = Capacity - stages![0].Count;
                var remainingStage = current.Limits.MaxContentBytesPerStream - stages[0].Accepted;
                var remainingLife = allowance - accepted;
                var ownerAvailable = Math.Min(remainingStage, remainingLife);
                var available = current.DecodeAllowance(ownerAvailable);
                current.Work(1, origin);
                int returned;
                try
                {
                    returned = await native.Codec!.ReadAsync(available == 0 ? native.Quarantine!.AsMemory() :
                        native.Decoded!.AsMemory(0, (int)Math.Min(room, available)), current.Token).ConfigureAwait(false);
                }
                catch (AsyncFlateRange.Exhausted) { throw current.Malformed(origin); }
                catch (InvalidDataException error) when (!ReferenceEquals(error, range.SourceFailure))
                { throw current.Malformed(origin); }
                if (returned > 0) current.AttachmentProduced(stages![0].Accepted + returned, edges!.Length == 0, origin);
                current.Check(origin);
                if (returned > 0) current.Work(returned, origin);
                if (available == 0 && returned > 0)
                    throw current.DecodeLimit(remainingLife < remainingStage ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", ownerAvailable, origin);
                if (returned == 0)
                {
                    if (range.Consumed != range.Length) throw Unsupported(origin, budget!.OperationName);
                    range = null!; native = null!;
                    await DisposeNativeAsync(0, false).ConfigureAwait(false);
                    stages[0].Complete = true; return true;
                }
                current.AcceptDecoded(returned, origin);
                stages[0].Accepted += returned; accepted += returned;
                for (var i = 0; i < returned; i++)
                {
                    current.Work(1, origin); Forward(0, native.Decoded![i]);
                }
                return true;
            }
            finally { range = null!; native = null!; current.ReleaseStorage(512); current = null!; }
        }
        private async ValueTask<int> InputAsync(int index)
        {
            var current = budget!; current.Storage(512);
            try
            {
                current.Work(1, origin);
                if (index == 0)
                {
                    if (consumed == length) return -1;
                    var value = await input!.AtAsync(origin + consumed).ConfigureAwait(false);
                    consumed++; return value;
                }
                ref var upstream = ref stages![index - 1];
                if (upstream.Count == 0) return upstream.Complete ? -1 : -2;
                current.Work(1, origin);
                var next = edges![index - 1][upstream.Head];
                upstream.Head = (upstream.Head + 1) % Capacity; upstream.Count--; return next;
            }
            finally { current.ReleaseStorage(512); current = null!; }
        }
        private void Output(int index, int value, bool completion = false)
        {
            budget!.AttachmentProduced(stages![index].Accepted + 1, index == edges!.Length, origin);
            var current = budget!; current.Work(1, origin);
            if (completion && index == edges!.Length) throw current.Malformed(origin);
            ref var stage = ref stages![index];
            if (stage.Accepted == current.Limits.MaxContentBytesPerStream) throw current.Limit("MaxContentBytesPerStream", origin);
            if (accepted == allowance) throw current.Limit("MaxLifetimeContentBytes", origin);
            current.AcceptDecoded(1, origin);
            stage.Accepted++; accepted++;
            Forward(index, value);
        }
        private void Forward(int index, int value)
        {
            var current = budget!;
            ref var stage = ref stages![index];
            current.Work(1, origin);
            if (index == edges!.Length) cached = value;
            else
            {
                current.Work(1, origin); edges[index][(stage.Head + stage.Count) % Capacity] = (byte)value; stage.Count++;
            }
        }
        private static PdfException Unsupported(long origin, string operation)
            => new("UnsupportedFeature", operation, featureId: "PDF-002", sourceOffset: origin);
        private struct Stage
        {
            internal long Accepted;
            internal ulong Tuple;
            internal uint Pending;
            internal int High, Head, Count, Digits, PendingCount;
            internal int Header, HeaderCount;
            internal int NativeSlot;
            internal bool Eod, Complete, MarkerPending, Is85, IsNative;
            internal byte Kind;
            internal ManagedFilterState? Managed;
        }
        // Object plus method-group delegate fit the separately charged128 bytes.
        private sealed class AttachmentNativeProduction(Action<long, bool, long> production, bool final, long origin)
        {
            internal void Produced(long prefix) => production(prefix, final, origin);
        }
        // Logical64 within the already-admitted4096 native async bookkeeping.
        private sealed class NativeChainOwner
        {
            internal AsyncFlateRange? Range;
            internal PortableZlibDecoderStream? Codec;
            internal byte[]? Decoded, Quarantine;
            private bool closed;
            internal ChainDemand? Demand;
            internal int Index;
            internal NativeChainOwner(ReaderBudget budget, PdfAsyncLexer input, long origin, long length)
            {
                try
                {
                    Decoded = new byte[1024]; Quarantine = new byte[1];
                    Range = new AsyncFlateRange(budget, input, origin, length);
                    Codec = new PortableZlibDecoderStream(Range, leaveOpen: true, checkpoint: () => budget.Check(origin));
                }
                catch { ClearPlaintext(); Range?.Invalidate(); Range = null; throw; }
            }
            internal NativeChainOwner(ChainDemand demand, int index, ReaderBudget budget, long origin)
            {
                Demand = demand; Index = index;
                try
                {
                    Decoded = new byte[1024]; Quarantine = new byte[1];
                    Codec = new PortableZlibDecoderStream(demand.Supply!, leaveOpen: true, checkpoint: () => budget.Check(origin));
                }
                catch { ClearPlaintext(); demand.Invalidate(new ObjectDisposedException(nameof(NativeChainOwner))); demand.Clear(); Demand = null; throw; }
            }
            internal async ValueTask CloseAsync(bool abandoning, Exception? primary = null)
            {
                if (closed) return;
                closed = true;
                var range = Range; Range = null;
                var codec = Codec; Codec = null;
                var demand = Demand; Demand = null;
                if (abandoning) range?.Invalidate();
                try
                {
                    if (demand is not null) await demand.JoinAsync(primary ?? new ObjectDisposedException(nameof(NativeChainOwner))).ConfigureAwait(false);
                    if (codec is not null) await codec.DisposeAsync().ConfigureAwait(false);
                }
                finally
                {
                    range?.Invalidate(); range = null; codec = null;
                    ClearPlaintext();
                    demand?.Clear(); demand = null;
                }
            }
            private void ClearPlaintext()
            {
                CryptographicOperations.ZeroMemory(Decoded.AsSpan()); CryptographicOperations.ZeroMemory(Quarantine.AsSpan());
                Decoded = Quarantine = null;
            }
        }
    }
}
