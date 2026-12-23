namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private bool ProbeAsyncGeneralPrediction(Dictionary dictionary, long origin, out Array? filters)
    {
        filters = null;
        budget.Work(1, origin);
        if (dictionary.Items is not AsyncValueMap map || map.FilterKey is not { } key) return false;
        budget.Work(1, origin);
        if (!dictionary.Items.TryGetValue(key, out var value)) return false;
        budget.Work(1, origin);
        if (value is not Array array || array.Items.Count < 2 || array.Items.Count > budget.Limits.MaxFilterChainLength) return false;
        var natives = 0;
        for (var i = 0; i < array.Items.Count; i++)
        {
            budget.Work(1, origin);
            if (array.Items[i] is not Name name) return false;
            if (Matches(name.Bytes, "ASCIIHexDecode")) continue;
            if (Matches(name.Bytes, "ASCII85Decode")) continue;
            if (!Matches(name.Bytes, "FlateDecode")) return false;
            natives++;
        }
        if (natives < 2) return false;
        filters = array; return true;
    }

    private long GeneralPredictionStorage(Array filters, Array parameters, int nativeCount, long origin)
    {
        var k = filters.Items.Count;
        if (k < 2 || nativeCount < 2 || nativeCount > k || k > budget.Limits.MaxFilterChainLength
            || k > System.Array.MaxLength || (long)nativeCount + 1 > System.Array.MaxLength)
            throw budget.Limit("MaxFilterChainLength", origin);
        try
        {
            long rows = 0; var predictors = 0; var demands = nativeCount;
            for (var i = 0; i < k; i++)
            {
                budget.Work(1, origin);
                if (ReadAsyncAsciiChainKind((Name)filters.Items[i], origin, true) != 1) continue;
                if (i == 0) demands--;
                var prediction = parameters.Items[i] is Dictionary dictionary
                    ? ReadAsyncTiffPrediction(dictionary, origin, allowPng: true) : null;
                if (prediction is { } setup)
                {
                    if (setup.RowBytes > System.Array.MaxLength) throw budget.Limit("MaxFilterChainLength", origin);
                    predictors++; rows = checked(rows + 64L + 2L * setup.RowBytes);
                }
            }
            static long B(long n, int w) => checked((64L + checked(n * w) + 7L) & ~7L);
            return checked(32L + k + AsyncAsciiChain.Storage(k) + B((long)nativeCount + 1, 8)
                + B(nativeCount, 4) + B(nativeCount, 2) + B(nativeCount, 64) + B(nativeCount, 8)
                + 2048L + 512L * predictors + rows + 65536L * nativeCount + 4096L * demands);
        }
        catch (OverflowException) { throw budget.Limit("MaxAccountedStorageBytes", origin); }
    }

    private sealed partial class AsyncAsciiChain
    {
        // Five references plus header; within512 driver payload of admitted2048.
        private sealed class GeneralPredictionDriver
        {
            private const ushort Ended = 1, Quarantined = 2, SnapshotReady = 4;
            internal int[]? Indices;
            private ushort[]? state;
            private TiffPrediction?[]? configurations;
            internal TiffChainController?[]? Controllers;
            internal DualDemandWake? Wake;
            private ReaderBudget? managedBudget;
            private long managedStorage;
            internal int Count => Indices!.Length;
            // Managed mixed chains use this same flat scheduler for zero, one or
            // any admitted number of native stages. Reserve its complete native
            // overlap here; callers only reserve ordinary descriptors/edges.
            internal GeneralPredictionDriver(ReaderBudget current, byte[] kinds, TiffPrediction?[]? predictions, int count, long origin)
            {
                long rows = 0; var demands = count;
                for (var i = 0; i < kinds.Length; i++)
                {
                    current.Work(1, origin);
                    if (kinds[i] != 1) continue;
                    if (i == 0) demands--;
                    if (predictions?[i] is { } setup) rows = checked(rows + 640L + 2L * setup.RowBytes);
                }
                managedStorage = checked(2304L + 160L * count + 65536L * count + 4096L * demands + rows);
                current.Storage(managedStorage, origin); managedBudget = current;
                try
                {
                    current.Work(count, origin); Indices = new int[count];
                    current.Work(count, origin); state = new ushort[count];
                    current.Work(count, origin); configurations = new TiffPrediction?[count];
                    current.Work(count, origin); Controllers = new TiffChainController?[count];
                    var slot = 0;
                    for (var i = 0; i < kinds.Length; i++)
                    {
                        current.Work(1, origin);
                        if (kinds[i] != 1) continue;
                        var prediction = predictions?[i];
                        Indices[slot] = i; configurations[slot] = prediction;
                        if (prediction is { } setup)
                        {
                            current.Work(2L * setup.RowBytes, origin);
                            Controllers[slot] = new TiffChainController(prediction, i);
                        }
                        slot++;
                    }
                    Wake = new DualDemandWake();
                }
                catch { Close(); throw; }
            }
            internal GeneralPredictionDriver(BlankPageParser owner, byte[] kinds, Array parameters, int count, long origin)
            {
                var current = owner.budget;
                try
                {
                    current.Work(count, origin); Indices = new int[count];
                    current.Work(count, origin); state = new ushort[count];
                    current.Work(count, origin); configurations = new TiffPrediction?[count];
                    current.Work(count, origin); Controllers = new TiffChainController?[count];
                    var slot = 0;
                    for (var i = 0; i < kinds.Length; i++)
                    {
                        current.Work(1, origin);
                        if (kinds[i] != 1) continue;
                        var prediction = parameters.Items[i] is Dictionary dictionary
                            ? owner.ReadAsyncTiffPrediction(dictionary, origin, allowPng: true) : null;
                        current.Work(1, origin); Indices[slot] = i; configurations[slot] = prediction;
                        if (prediction is { } setup)
                        {
                            current.Work(1, origin); current.Work(2L * setup.RowBytes, origin);
                            Controllers[slot] = new TiffChainController(prediction, i);
                        }
                        slot++;
                    }
                    current.Work(1, origin); Wake = new DualDemandWake();
                }
                catch { Close(); throw; }
                finally { owner = null!; parameters = null!; current = null!; }
            }
            internal bool Eof(int slot) => (state![slot] & Ended) != 0;
            internal void SetEof(int slot) => state![slot] |= Ended;
            internal bool IsQuarantine(int slot) => (state![slot] & Quarantined) != 0;
            internal void Quarantine(int slot, bool value)
            { if (value) state![slot] |= Quarantined; else state![slot] &= unchecked((ushort)~Quarantined); }
            internal bool Ready(int slot) => (state![slot] & SnapshotReady) != 0;
            internal void SetReady(int slot, bool value)
            { if (value) state![slot] |= SnapshotReady; else state![slot] &= unchecked((ushort)~SnapshotReady); }
            internal void Close()
            {
                Wake?.Close(); Wake = null;
                if (Controllers is not null)
                    for (var slot = Controllers.Length - 1; slot >= 0; slot--)
                    { Controllers[slot]?.Clear(); Controllers[slot] = null; }
                Controllers = null; configurations = null; state = null; Indices = null;
                var owner = managedBudget; managedBudget = null;
                if (owner is not null) owner.ReleaseStorage(managedStorage);
                managedStorage = 0;
            }
        }

        private void PoisonPredictionOwners(GeneralPredictionDriver driver, Exception error)
        {
            for (var slot = driver.Count - 1; slot >= 0; slot--)
                ((NativeChainOwner?)nativeOwners![slot])?.Demand?.Invalidate(error);
        }
        private async ValueTask DisposePredictionOwnersAsync(GeneralPredictionDriver driver, bool abandoning, Exception? primary)
        {
            Exception? failure = primary;
            var poison = primary ?? new ObjectDisposedException(nameof(AsyncAsciiChain));
            ChainDemand? joining = null;
            try
            {
                PoisonPredictionOwners(driver, poison);
                for (var slot = driver.Count - 1; slot >= 0; slot--)
                {
                    joining = ((NativeChainOwner?)nativeOwners![slot])?.Demand;
                    if (joining is not null) await joining.JoinAsync(poison).ConfigureAwait(false);
                    joining = null;
                }
                for (var slot = driver.Count - 1; slot >= 0; slot--)
                {
                    try { await DisposeNativeSlotAsync(slot, abandoning, failure).ConfigureAwait(false); }
                    catch (Exception error)
                    {
                        if (failure is null) failure = error;
                        else MarkAsyncDecoderCleanupFailed(failure);
                    }
                }
                if (primary is null && failure is not null)
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
            finally { joining = null; poison = null!; failure = null; driver = null!; }
        }

        private async ValueTask<int> ReadGeneralPredictionByteAsync(bool completion = false)
        {
            var current = budget!; current.Storage(512);
            var driver = (GeneralPredictionDriver)nativeOwners![^1]!;
            try
            {
                while (cached < 0)
                {
                    var observed = driver.Wake!.Epoch;
                    for (var slot = 0; slot < driver.Count; slot++)
                    {
                        current.Work(1, origin);
                        driver.SetReady(slot, GetNative(driver.Indices![slot])?.Demand?.ReadCompleted == true);
                    }
                    var progress = false;
                    for (var i = 0; i < stages!.Length; i++)
                    {
                        current.Work(1, origin);
                        if (stages[i].Complete) continue;
                        progress |= stages[i].IsNative
                            ? await StepPredictionNativeAsync(i, driver, completion).ConfigureAwait(false)
                            : await AdvanceAsync(i, completion).ConfigureAwait(false);
                        current.Work(1, origin);
                        if (cached >= 0) break;
                    }
                    if (cached >= 0) break;
                    current.Work(1, origin);
                    if (stages[^1].Complete) return -1;
                    if (progress) continue;
                    var completed = false; var pending = false;
                    for (var slot = 0; slot < driver.Count; slot++)
                    {
                        current.Work(1, origin);
                        completed |= GetNative(driver.Indices![slot])?.Demand?.ReadCompleted == true;
                        pending |= GetNative(driver.Indices[slot])?.Demand?.HasRead == true;
                    }
                    if (completed) continue;
                    if (!pending) throw current.Malformed(origin);
                    await driver.Wake!.WaitAsync(observed).ConfigureAwait(false);
                    current.Check(origin);
                }
                current.Work(1, origin); var value = cached; cached = -1; return value;
            }
            catch (Exception error) { PoisonPredictionOwners(driver, error); throw; }
            finally { driver = null!; current.ReleaseStorage(512); current = null!; }
        }

        private async ValueTask<bool> StepPredictionNativeAsync(int index, GeneralPredictionDriver driver, bool completion = false)
        {
            var current = budget!; current.Storage(512);
            NativeChainOwner? native = null;
            ChainDemand? demand = null;
            AsyncFlateRange? range = null;
            TiffChainController? controller = null;
            try
            {
                var slot = stages![index].NativeSlot;
                controller = driver.Controllers![slot];
                var room = index == edges!.Length ? 1 : Capacity - stages[index].Count;
                if (controller is not null)
                {
                    if (controller.RowPosition < controller.RowCount)
                    {
                        if (room == 0) return false;
                        current.Work(1, origin); Forward(index, controller.Row![controller.RowPosition++]);
                        return true;
                    }
                    if (controller.Position < controller.Count)
                    {
                        native = GetNative(index)!;
                        var setup = controller.Prediction!.Value;
                        var transferred = 0;
                        while (controller.Position < controller.Count && controller.Fill < setup.RowBytes && transferred < Capacity)
                        {
                            current.Work(1, origin);
                            var value = native.Decoded![controller.Position++]; transferred++;
                            if (setup.Predictor >= 10 && !controller.HasTag)
                            {
                                if (value > 4) throw current.Malformed(origin);
                                controller.Tag = value; controller.HasTag = true;
                                (controller.Previous, controller.Row) = (controller.Row, controller.Previous);
                            }
                            else controller.Row![controller.Fill++] = value;
                        }
                        if (controller.Fill == setup.RowBytes) FinishPredictionRow(index, controller, setup, completion);
                        return true;
                    }
                }
                if (driver.Eof(slot))
                {
                    if (controller is not null && (controller.Fill != 0 || controller.HasTag)) throw current.Malformed(origin);
                    if (index == 0)
                    {
                        range = GetNative(index)!.Range!;
                        if (range.Consumed != range.Length) throw Unsupported(origin, current.OperationName);
                    }
                    else
                    {
                        var tail = await InputAsync(index).ConfigureAwait(false);
                        if (tail == -2) return false;
                        if (tail >= 0) throw Unsupported(origin, current.OperationName);
                    }
                    native = null; range = null;
                    await DisposeNativeAsync(index, false).ConfigureAwait(false);
                    stages[index].Complete = true; return true;
                }
                native = GetNative(index);
                if (native is null)
                {
                    if (index == 0)
                    {
                        if (length < 2) throw current.Malformed(origin);
                        var cmf = await input!.AtAsync(origin).ConfigureAwait(false);
                        var flags = await input.AtAsync(origin + 1).ConfigureAwait(false);
                        current.Work(2, origin);
                        if ((cmf & 15) != 8 || cmf >> 4 > 7 || ((cmf << 8) + flags) % 31 != 0) throw current.Malformed(origin);
                        if ((flags & 32) != 0) throw Unsupported(origin, current.OperationName);
                        AsyncFlate.CheckHost(current, origin);
                        current.Work(1025, origin);
                        SetNative(index, new NativeChainOwner(current, input, origin, length));
                    }
                    else
                    {
                        var value = await InputAsync(index).ConfigureAwait(false);
                        if (value == -2) return false;
                        if (value < 0) throw current.Malformed(origin);
                        current.Work(1, origin);
                        stages[index].Header = (stages[index].Header << 8) | value;
                        if (++stages[index].HeaderCount < 2) return true;
                        var header = stages[index].Header; var cmf = header >> 8; var flags = header & 255;
                        if ((cmf & 15) != 8 || cmf >> 4 > 7 || header % 31 != 0) throw current.Malformed(origin);
                        if ((flags & 32) != 0) throw Unsupported(origin, current.OperationName);
                        AsyncFlate.CheckHost(current, origin);
                        current.Work(1025, origin);
                        demand = new ChainDemand(origin, header, current.Token, driver.Wake, operationName: current.OperationName);
                        try { SetNative(index, new NativeChainOwner(demand, index, current, origin)); }
                        finally { demand = null; }
                    }
                    return true;
                }
                demand = native.Demand; range = native.Range;
                if (demand is not null && driver.Ready(slot))
                {
                    driver.SetReady(slot, false);
                    int returned;
                    try { returned = demand.ConsumeRead(); }
                    catch (AsyncFlateRange.Exhausted) { throw current.Malformed(origin); }
                    catch (System.IO.InvalidDataException error) when (!ReferenceEquals(error, demand.SourceFailure))
                    { throw current.Malformed(origin); }
                    AcceptPredictionBlock(index, driver, controller, native, returned, completion);
                    return true;
                }
                if (demand is not null && demand.HasRead)
                {
                    if (!demand.HasRequest) return false;
                    demand.RequestToken.ThrowIfCancellationRequested(); current.Work(1, origin);
                    if (!demand.TryReplay(out var value))
                    {
                        value = await InputAsync(index).ConfigureAwait(false);
                        if (value == -2) return false;
                    }
                    if (value < 0) demand.SupplyFailure(new AsyncFlateRange.Exhausted());
                    else demand.SupplyByte(value);
                    return true;
                }
                if (controller is null && room == 0) return false;
                var remainingStage = current.Limits.MaxContentBytesPerStream - (controller?.Inflated ?? stages[index].Accepted);
                var available = current.DecodeAllowance(Math.Min(remainingStage, allowance - accepted));
                var probe = completion && controller is null && index == edges.Length;
                current.Work(1, origin); driver.Quarantine(slot, available == 0 || probe);
                var count = (int)Math.Min(controller is null ? room : Capacity, available);
                if (demand is null)
                {
                    int returned;
                    try
                    {
                        returned = await native.Codec!.ReadAsync(available == 0 || probe ? native.Quarantine!.AsMemory() :
                            native.Decoded!.AsMemory(0, count), current.Token).ConfigureAwait(false);
                    }
                    catch (AsyncFlateRange.Exhausted) { throw current.Malformed(origin); }
                    catch (System.IO.InvalidDataException error) when (!ReferenceEquals(error, range!.SourceFailure))
                    { throw current.Malformed(origin); }
                    AcceptPredictionBlock(index, driver, controller, native, returned, completion);
                }
                else
                {
                    try { demand.Start(native.Codec!.ReadAsync(available == 0 || probe ? native.Quarantine!.AsMemory() :
                        native.Decoded!.AsMemory(0, count), current.Token)); }
                    catch (AsyncFlateRange.Exhausted) { throw current.Malformed(origin); }
                    catch (System.IO.InvalidDataException error) when (!ReferenceEquals(error, demand.SourceFailure))
                    { throw current.Malformed(origin); }
                }
                return true;
            }
            finally
            { native = null; demand = null; range = null; controller = null; driver = null!; current.ReleaseStorage(512); current = null!; }
        }

        private void AcceptPredictionBlock(int index, GeneralPredictionDriver driver, TiffChainController? controller,
            NativeChainOwner native, int returned, bool completion)
        {
            var current = budget!;
            if (returned > 0) current.AttachmentProduced((controller?.Inflated ?? stages![index].Accepted) + returned,
                controller is null && index == edges!.Length, origin);
            current.Check(origin);
            if (returned > 0) current.Work(returned, origin);
            if (completion && controller is null && index == edges!.Length && returned > 0) throw current.Malformed(origin);
            var remainingStage = current.Limits.MaxContentBytesPerStream - (controller?.Inflated ?? stages![index].Accepted);
            var remainingLife = allowance - accepted;
            if (driver.IsQuarantine(stages![index].NativeSlot) && returned > 0)
                throw current.DecodeLimit(controller is null
                    ? remainingLife < remainingStage ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream"
                    : remainingLife == 0 ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", Math.Min(remainingStage, remainingLife), origin);
            if (returned > remainingStage) throw current.Limit("MaxContentBytesPerStream", origin);
            if (returned > remainingLife) throw current.Limit("MaxLifetimeContentBytes", origin);
            if (returned == 0) { driver.SetEof(stages[index].NativeSlot); return; }
            current.AcceptDecoded(returned, origin);
            accepted += returned;
            if (controller is not null)
            { controller.Inflated += returned; controller.Position = 0; controller.Count = returned; }
            else
            {
                stages[index].Accepted += returned;
                for (var i = 0; i < returned; i++) { current.Work(1, origin); Forward(index, native.Decoded![i]); }
            }
        }

        private void FinishPredictionRow(int index, TiffChainController controller, TiffPrediction setup, bool completion = false)
        {
            var current = budget!;
            var finalProbe = completion && index == edges!.Length;
            if (!finalProbe)
            {
                if (setup.RowBytes > current.Limits.MaxContentBytesPerStream - stages![index].Accepted)
                    throw current.Limit("MaxContentBytesPerStream", origin);
                if (setup.RowBytes > allowance - accepted) throw current.Limit("MaxLifetimeContentBytes", origin);
                current.AcceptDecoded(setup.RowBytes, origin);
                stages[index].Accepted += setup.RowBytes; accepted += setup.RowBytes;
            }
            controller.ProductionBase = stages![index].Accepted - (finalProbe ? 0 : setup.RowBytes);
            controller.ProductionFinal = index == edges!.Length;
            if (setup.Predictor >= 10) ReconstructPngChain(current, controller, setup, finalProbe);
            else for (long sample = 0; sample < (finalProbe
                ? Math.Min(setup.Samples, Math.Max(1, 8 / setup.Bits)) : setup.Samples); sample++)
            {
                current.Work(1, origin);
                var bits = finalProbe && setup.Bits == 16 ? 8 : setup.Bits;
                var value = ReadTiffChainSample(current, controller, sample, bits);
                var left = sample >= setup.Colors ? ReadTiffChainSample(current, controller, sample - setup.Colors, bits) : 0;
                WriteTiffChainSample(current, controller, sample, bits, (value + left) & ((1 << bits) - 1));
            }
            if (finalProbe)
            {
                current.AttachmentProduced(stages![index].Accepted + 1, true, origin);
                current.Work(1, origin);
                throw current.Malformed(origin);
            }
            current.AttachmentProduced(stages![index].Accepted, index == edges!.Length, origin);
            controller.Fill = 0; controller.HasTag = false;
            controller.RowPosition = 0; controller.RowCount = setup.RowBytes;
        }
    }
}
