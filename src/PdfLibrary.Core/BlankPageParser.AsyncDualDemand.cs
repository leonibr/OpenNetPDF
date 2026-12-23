using System.Threading.Tasks.Sources;

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Retained in the last map slot; logical512 plus separately named shared wake.
    private sealed class DualDemandDriver(int first, int second)
    {
        internal readonly int First = first, Second = second;
        internal readonly DualDemandWake Wake = new();
        private bool firstEof, secondEof, firstQuarantine, secondQuarantine;
        internal bool Eof(int index) => index == First ? firstEof : secondEof;
        internal void SetEof(int index) { if (index == First) firstEof = true; else secondEof = true; }
        internal bool Quarantine(int index) => index == First ? firstQuarantine : secondQuarantine;
        internal void SetQuarantine(int index, bool value)
        { if (index == First) firstQuarantine = value; else secondQuarantine = value; }
        internal void Close() => Wake.Close();
    }

    // One waiter. Context gates may enter this gate; the driver never holds it
    // while taking a context gate, examining stages or awaiting an operation.
    private sealed class DualDemandWake : IValueTaskSource<bool>
    {
        private readonly object gate = new();
        private ManualResetValueTaskSourceCore<bool> core;
        private ulong epoch;
        private bool active, signaled, closed;
        internal DualDemandWake() { core.RunContinuationsAsynchronously = true; }
        internal ulong Epoch { get { lock (gate) return epoch; } }
        internal void Signal()
        {
            lock (gate)
            {
                if (closed) return;
                epoch++;
                if (active && !signaled) { signaled = true; core.SetResult(true); }
            }
        }
        internal ValueTask<bool> WaitAsync(ulong observed)
        {
            lock (gate)
            {
                if (closed || epoch != observed) return ValueTask.FromResult(true);
                if (active) throw new InvalidOperationException("Shared driver wait already active.");
                core.Reset(); active = true; signaled = false;
                return new ValueTask<bool>(this, core.Version);
            }
        }
        internal void Close()
        {
            lock (gate)
            {
                if (active) throw new InvalidOperationException("Shared driver wait remains active.");
                closed = true; core.Reset();
            }
        }
        public bool GetResult(short version)
        {
            lock (gate)
            { try { return core.GetResult(version); } finally { active = false; signaled = false; } }
        }
        public ValueTaskSourceStatus GetStatus(short version) { lock (gate) return core.GetStatus(version); }
        public void OnCompleted(Action<object?> continuation, object? state, short version, ValueTaskSourceOnCompletedFlags flags)
        { lock (gate) core.OnCompleted(continuation, state, version, flags); }
    }

    private sealed partial class AsyncAsciiChain
    {
        private async ValueTask<int> ReadDualDemandByteAsync(bool completion = false)
        {
            var current = budget!; current.Storage(512);
            var driver = (DualDemandDriver)nativeOwners![^1]!;
            try
            {
                while (cached < 0)
                {
                    var observed = driver.Wake.Epoch;
                    var progress = false;
                    for (var i = 0; i < stages!.Length; i++)
                    {
                        current.Work(1, origin);
                        if (stages[i].Complete) continue;
                        if (nativeOwners.Length == 4 && i == 0)
                            progress |= await AdvanceAsync(0, completion).ConfigureAwait(false);
                        else progress |= stages[i].IsNative
                                ? await StepDualNativeAsync(i, driver, completion).ConfigureAwait(false)
                                : await AdvanceAsync(i, completion).ConfigureAwait(false);
                        current.Work(1, origin);
                        if (cached >= 0) break;
                    }
                    if (cached >= 0) break;
                    current.Work(1, origin);
                    if (stages[^1].Complete) return -1;
                    if (progress) continue;
                    if (GetNative(driver.First)?.Demand?.ReadCompleted == true || GetNative(driver.Second)?.Demand?.ReadCompleted == true)
                        continue;
                    // Neither context gate is held while entering shared wake.
                    if (GetNative(driver.First)?.Demand?.HasRead == true || GetNative(driver.Second)?.Demand?.HasRead == true)
                    {
                        await driver.Wake.WaitAsync(observed).ConfigureAwait(false);
                        current.Check(origin);
                        continue;
                    }
                    throw current.Malformed(origin);
                }
                current.Work(1, origin); var value = cached; cached = -1; return value;
            }
            catch (Exception error)
            {
                GetNative(driver.Second)?.Demand?.Invalidate(error);
                GetNative(driver.First)?.Demand?.Invalidate(error);
                throw;
            }
            finally { driver = null!; current.ReleaseStorage(512); current = null!; }
        }

        // One finite native state-machine step; never drives another prefix.
        private async ValueTask<bool> StepDualNativeAsync(int index, DualDemandDriver driver, bool completion = false)
        {
            var current = budget!; current.Storage(512);
            NativeChainOwner? native = null;
            ChainDemand? demand = null;
            try
            {
                if (driver.Eof(index))
                {
                    var tail = await InputAsync(index).ConfigureAwait(false);
                    if (tail == -2) return false;
                    if (tail >= 0) throw Unsupported(origin, current.OperationName);
                    await DisposeNativeAsync(index, false).ConfigureAwait(false);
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
                    demand = new ChainDemand(origin, header, current.Token, driver.Wake, operationName: current.OperationName);
                    try { SetNative(index, new NativeChainOwner(demand, index, current, origin)); }
                    finally { demand = null; }
                    return true;
                }
                demand = native.Demand!;
                if (index == driver.Second && GetNative(driver.First)?.Demand?.ReadCompleted == true) return false;
                if (demand.ReadCompleted)
                {
                    int returned;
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
                    if (driver.Quarantine(index) && returned > 0)
                        throw current.DecodeLimit(lifeRemaining < stageRemaining ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", Math.Min(stageRemaining, lifeRemaining), origin);
                    if (returned > stageRemaining) throw current.Limit("MaxContentBytesPerStream", origin);
                    if (returned > lifeRemaining) throw current.Limit("MaxLifetimeContentBytes", origin);
                    if (returned == 0) { driver.SetEof(index); return true; }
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
                current.Work(1, origin); driver.SetQuarantine(index, available == 0 || probe);
                demand.Start(native.Codec!.ReadAsync(available == 0 || probe ? native.Quarantine!.AsMemory() :
                    native.Decoded!.AsMemory(0, (int)Math.Min(room, available)), current.Token));
                return true;
            }
            finally { native = null; demand = null; driver = null!; current.ReleaseStorage(512); current = null!; }
        }
    }
}
