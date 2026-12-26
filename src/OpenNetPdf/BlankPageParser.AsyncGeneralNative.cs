namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed class GeneralNativeDriver
    {
        private const byte NativeReserved = 1, DemandReserved = 2, Ended = 4, IsQuarantine = 8, IsReady = 16;
        internal int[]? Indices;
        private byte[]? flags;
        internal DualDemandWake? Wake;
        internal int Count => Indices!.Length;
        private static long B(long count, int width) => checked((64L + checked(count * width) + 7) & ~7L);
        internal static long InventoryStorage(int count, int nativeCount, ReaderBudget budget, long origin)
        {
            if (nativeCount < 4 || nativeCount > count || count > budget.Limits.MaxFilterChainLength
                || count > System.Array.MaxLength || (long)nativeCount + 1 > System.Array.MaxLength)
                throw budget.Limit("MaxFilterChainLength", origin);
            return checked(2048L + B((long)nativeCount + 1, 8) + B(nativeCount, 4) + B(nativeCount, 1));
        }
        internal GeneralNativeDriver(ReaderBudget budget, byte[] kinds, int nativeCount, long origin)
        {
            try
            {
                budget.Work(nativeCount, origin); Indices = new int[nativeCount];
                budget.Work(nativeCount, origin); flags = new byte[nativeCount];
                var slot = 0;
                for (var i = 0; i < kinds.Length; i++)
                {
                    budget.Work(1, origin);
                    if (kinds[i] == 1) Indices[slot++] = i;
                }
                Wake = new DualDemandWake();
            }
            catch { Indices = null; flags = null; Wake = null; throw; }
        }
        internal bool Eof(int slot) => (flags![slot] & Ended) != 0;
        internal void SetEof(int slot) => flags![slot] |= Ended;
        internal bool Quarantine(int slot) => (flags![slot] & IsQuarantine) != 0;
        internal void SetQuarantine(int slot, bool value)
        { if (value) flags![slot] |= IsQuarantine; else flags![slot] &= unchecked((byte)~IsQuarantine); }
        internal bool Ready(int slot) => (flags![slot] & IsReady) != 0;
        internal void SetReady(int slot, bool value)
        { if (value) flags![slot] |= IsReady; else ClearReady(slot); }
        internal void ClearReady(int slot) => flags![slot] &= unchecked((byte)~IsReady);
        internal void ReserveSlot(ReaderBudget budget, int slot, bool demand, long origin)
        {
            budget.Work(1, origin); budget.Storage(65536, origin); flags![slot] |= NativeReserved;
            if (demand) { budget.Work(1, origin); budget.Storage(4096, origin); flags[slot] |= DemandReserved; }
        }
        internal void ReleaseSlot(ReaderBudget budget, int slot)
        {
            if ((flags![slot] & DemandReserved) != 0)
            { flags[slot] &= unchecked((byte)~DemandReserved); budget.ReleaseStorage(4096); }
            if ((flags[slot] & NativeReserved) != 0)
            { flags[slot] &= unchecked((byte)~NativeReserved); budget.ReleaseStorage(65536); }
        }
        internal void Close(ReaderBudget budget)
        {
            Wake?.Close(); Wake = null;
            if (flags is not null) for (var slot = flags.Length - 1; slot >= 0; slot--) ReleaseSlot(budget, slot);
            flags = null; Indices = null;
        }
    }

    private sealed partial class AsyncAsciiChain
    {
        private void PoisonGeneralOwners(GeneralNativeDriver driver, Exception primary)
        {
            for (var slot = driver.Count - 1; slot >= 0; slot--)
                ((NativeChainOwner?)nativeOwners![slot])?.Demand?.Invalidate(primary);
        }
        private async ValueTask DisposeGeneralOwnersAsync(GeneralNativeDriver driver, bool abandoning, Exception? primary)
        {
            Exception? failure = primary;
            var poison = primary ?? new ObjectDisposedException(nameof(AsyncAsciiChain));
            ChainDemand? joining = null;
            try
            {
                PoisonGeneralOwners(driver, poison);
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
                    // Owner close clears its borrows even when disposal faults.
                    driver.ReleaseSlot(budget!, slot);
                }
                if (primary is null && failure is not null)
                    System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            }
            finally { joining = null; poison = null!; failure = null; driver = null!; }
        }
        private async ValueTask<int> ReadGeneralNativeByteAsync(bool completion = false)
        {
            var current = budget!; current.Storage(512);
            var driver = (GeneralNativeDriver)nativeOwners![^1]!;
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
                        if (i == 0 && stages[i].IsNative)
                            progress |= await StepGeneralExternalAsync(driver).ConfigureAwait(false);
                        else progress |= stages[i].IsNative
                            ? await StepGeneralNativeAsync(i, driver, completion).ConfigureAwait(false)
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
            catch (Exception error) { PoisonGeneralOwners(driver, error); throw; }
            finally { driver = null!; current.ReleaseStorage(512); current = null!; }
        }
        private async ValueTask<bool> StepGeneralExternalAsync(GeneralNativeDriver driver)
        {
            var current = budget!; current.Storage(512);
            NativeChainOwner? native = null;
            AsyncFlateRange? range = null;
            try
            {
                if (stages![0].Count == Capacity) return false;
                native = GetNative(0);
                if (native is null)
                {
                    if (length < 2) throw current.Malformed(origin);
                    var cmf = await input!.AtAsync(origin).ConfigureAwait(false);
                    var flags = await input.AtAsync(origin + 1).ConfigureAwait(false);
                    current.Work(2, origin);
                    if ((cmf & 15) != 8 || (cmf >> 4) > 7 || ((cmf << 8) + flags) % 31 != 0) throw current.Malformed(origin);
                    if ((flags & 32) != 0) throw Unsupported(origin, current.OperationName);
                    AsyncFlate.CheckHost(current, origin);
                    driver.ReserveSlot(current, stages[0].NativeSlot, false, origin);
                    SetNative(0, new NativeChainOwner(current, input, origin, length));
                    return true;
                }
                range = native.Range!;
                var stageRemaining = current.Limits.MaxContentBytesPerStream - stages[0].Accepted;
                var lifeRemaining = allowance - accepted;
                var available = current.DecodeAllowance(Math.Min(stageRemaining, lifeRemaining));
                current.Work(1, origin);
                int returned;
                try
                {
                    returned = await native.Codec!.ReadAsync(available == 0 ? native.Quarantine!.AsMemory() :
                        native.Decoded!.AsMemory(0, (int)Math.Min(Capacity - stages[0].Count, available)), current.Token).ConfigureAwait(false);
                }
                catch (AsyncFlateRange.Exhausted) { throw current.Malformed(origin); }
                catch (InvalidDataException error) when (!ReferenceEquals(error, range.SourceFailure))
                { throw current.Malformed(origin); }
                if (returned > 0) current.AttachmentProduced(stages![0].Accepted + returned, edges!.Length == 0, origin);
                current.Check(origin);
                if (returned > 0) current.Work(returned, origin);
                if (available == 0 && returned > 0)
                    throw current.DecodeLimit(lifeRemaining < stageRemaining ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", Math.Min(stageRemaining, lifeRemaining), origin);
                if (returned == 0)
                {
                    if (range.Consumed != range.Length) throw Unsupported(origin, current.OperationName);
                    native = null; range = null;
                    await DisposeNativeAsync(0, false).ConfigureAwait(false);
                    driver.ReleaseSlot(current, stages[0].NativeSlot);
                    stages[0].Complete = true; return true;
                }
                current.AcceptDecoded(returned, origin);
                stages[0].Accepted += returned; accepted += returned;
                for (var i = 0; i < returned; i++) { current.Work(1, origin); Forward(0, native.Decoded![i]); }
                return true;
            }
            finally { native = null; range = null; driver = null!; current.ReleaseStorage(512); current = null!; }
        }
        // One finite native state-machine step; never drives another prefix.
        private async ValueTask<bool> StepGeneralNativeAsync(int index, GeneralNativeDriver driver, bool completion = false)
        {
            var current = budget!; current.Storage(512);
            NativeChainOwner? native = null;
            ChainDemand? demand = null;
            try
            {
                if (driver.Eof(stages![index].NativeSlot))
                {
                    var tail = await InputAsync(index).ConfigureAwait(false);
                    if (tail == -2) return false;
                    if (tail >= 0) throw Unsupported(origin, current.OperationName);
                    await DisposeNativeAsync(index, false).ConfigureAwait(false);
                    driver.ReleaseSlot(current, stages![index].NativeSlot);
                    stages![index].Complete = true; return true;
                }
                native = GetNative(index);
                if (native is null)
                {
                    var value = await InputAsync(index).ConfigureAwait(false);
                    if (value == -2) return false;
                    if (value < 0) throw current.Malformed(origin);
                    current.Work(1, origin);
                    stages![index].Header = (stages[index].Header << 8) | value;
                    if (++stages[index].HeaderCount < 2) return true;
                    var header = stages[index].Header;
                    var cmf = header >> 8; var flags = header & 255;
                    if ((cmf & 15) != 8 || (cmf >> 4) > 7 || header % 31 != 0) throw current.Malformed(origin);
                    if ((flags & 32) != 0) throw Unsupported(origin, current.OperationName);
                    AsyncFlate.CheckHost(current, origin);
                    driver.ReserveSlot(current, stages[index].NativeSlot, index != 0, origin);
                    demand = new ChainDemand(origin, header, current.Token, driver.Wake, operationName: current.OperationName);
                    try { SetNative(index, new NativeChainOwner(demand, index, current, origin)); }
                    finally { demand = null; }
                    return true;
                }
                demand = native.Demand!;
                if (driver.Ready(stages![index].NativeSlot))
                {
                    int returned;
                    driver.ClearReady(stages![index].NativeSlot);
                    try { returned = demand.ConsumeRead(); }
                    catch (AsyncFlateRange.Exhausted) { throw current.Malformed(origin); }
                    catch (InvalidDataException error) when (!ReferenceEquals(error, demand.SourceFailure))
                    { throw current.Malformed(origin); }
                    if (returned > 0) current.AttachmentProduced(stages![index].Accepted + returned, index == edges!.Length, origin);
                    current.Check(origin);
                    if (returned > 0) current.Work(returned, origin);
                    if (completion && index == edges!.Length && returned > 0) throw current.Malformed(origin);
                    var stageRemaining = current.Limits.MaxContentBytesPerStream - stages![index].Accepted;
                    var lifeRemaining = allowance - accepted;
                    if (driver.Quarantine(stages![index].NativeSlot) && returned > 0)
                        throw current.DecodeLimit(lifeRemaining < stageRemaining ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", Math.Min(stageRemaining, lifeRemaining), origin);
                    if (returned > stageRemaining) throw current.Limit("MaxContentBytesPerStream", origin);
                    if (returned > lifeRemaining) throw current.Limit("MaxLifetimeContentBytes", origin);
                    if (returned == 0) { driver.SetEof(stages![index].NativeSlot); return true; }
                    current.AcceptDecoded(returned, origin);
                    stages[index].Accepted += returned; accepted += returned;
                    for (var i = 0; i < returned; i++)
                    { current.Work(1, origin); Forward(index, native.Decoded![i]); }
                    return true;
                }
                if (demand.HasRead)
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
                var room = index == edges!.Length ? 1 : Capacity - stages![index].Count;
                if (room == 0) return false;
                var available = current.DecodeAllowance(Math.Min(current.Limits.MaxContentBytesPerStream - stages![index].Accepted, allowance - accepted));
                var probe = completion && index == edges.Length;
                current.Work(1, origin); driver.SetQuarantine(stages![index].NativeSlot, available == 0 || probe);
                demand.Start(native.Codec!.ReadAsync(available == 0 || probe ? native.Quarantine!.AsMemory() :
                    native.Decoded!.AsMemory(0, (int)Math.Min(room, available)), current.Token));
                return true;
            }
            finally { native = null; demand = null; driver = null!; current.ReleaseStorage(512); current = null!; }
        }
    }
}
