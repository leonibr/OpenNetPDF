namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed partial class AsyncAsciiChain
    {
        private async ValueTask<bool> DrivePrefixAsync(int stop)
        {
            var current = budget!; current.Storage(512);
            try
            {
                var progress = false;
                for (var i = 0; i < stop; i++)
                {
                    current.Work(1, origin);
                    if (stages![i].Complete) continue;
                    // The only admitted native prefix producer is direct external stage0.
                    progress |= await AdvanceAsync(i).ConfigureAwait(false);
                    current.Work(1, origin);
                }
                current.Work(1, origin); return progress;
            }
            finally { current.ReleaseStorage(512); current = null!; }
        }
        private async ValueTask<int> PrefixByteAsync(int index)
        {
            var current = budget!; current.Storage(512);
            try
            {
                while (true)
                {
                    var value = await InputAsync(index).ConfigureAwait(false);
                    if (value != -2) return value;
                    if (!await DrivePrefixAsync(index).ConfigureAwait(false)) throw current.Malformed(origin);
                }
            }
            finally { current.ReleaseStorage(512); current = null!; }
        }
        private async ValueTask<bool> AdvanceUpstreamNativeAsync(int index, bool completion = false)
        {
            var current = budget!; current.Storage(512);
            NativeChainOwner? native = null;
            ChainDemand? demand = null;
            try
            {
                if (GetNative(index) is null)
                {
                    while (stages![index].HeaderCount < 2)
                    {
                        var value = await PrefixByteAsync(index).ConfigureAwait(false);
                        if (value < 0) throw current.Malformed(origin);
                        current.Work(1, origin);
                        stages[index].Header = (stages[index].Header << 8) | value;
                        stages[index].HeaderCount++;
                    }
                    var header = stages[index].Header;
                    var cmf = header >> 8; var flags = header & 255;
                    if ((cmf & 15) != 8 || (cmf >> 4) > 7 || header % 31 != 0) throw current.Malformed(origin);
                    if ((flags & 32) != 0) throw Unsupported(origin, current.OperationName);
                    AsyncFlate.CheckHost(current, origin);
                    demand = new ChainDemand(origin, header, current.Token, operationName: current.OperationName);
                    try { SetNative(index, new NativeChainOwner(demand, index, current, origin)); }
                    finally { demand = null; }
                }
                native = GetNative(index);
                demand = native!.Demand!;
                var room = index == edges!.Length ? 1 : Capacity - stages![index].Count;
                var stageRemaining = current.Limits.MaxContentBytesPerStream - stages![index].Accepted;
                var lifeRemaining = allowance - accepted;
                var available = current.DecodeAllowance(Math.Min(stageRemaining, lifeRemaining));
                current.Work(1, origin);
                var probe = completion && index == edges.Length;
                demand.Start(native.Codec!.ReadAsync(available == 0 || probe ? native.Quarantine!.AsMemory() :
                    native.Decoded!.AsMemory(0, (int)Math.Min(room, available)), current.Token));
                while (!demand.ReadCompleted)
                {
                    current.Check(origin);
                    if (demand.HasRequest)
                    {
                        demand.RequestToken.ThrowIfCancellationRequested(); current.Work(1, origin);
                        int value;
                        if (!demand.TryReplay(out value)) value = await PrefixByteAsync(index).ConfigureAwait(false);
                        if (value < 0) demand.SupplyFailure(new AsyncFlateRange.Exhausted());
                        else demand.SupplyByte(value);
                        continue;
                    }
                    await demand.WaitAsync().ConfigureAwait(false);
                    current.Check(origin);
                }
                int returned;
                try { returned = demand.ConsumeRead(); }
                catch (AsyncFlateRange.Exhausted) { throw current.Malformed(origin); }
                catch (InvalidDataException error) when (!ReferenceEquals(error, demand.SourceFailure))
                { throw current.Malformed(origin); }
                if (returned > 0) current.AttachmentProduced(stages![index].Accepted + returned, index == edges!.Length, origin);
                current.Check(origin);
                if (returned > 0) current.Work(returned, origin);
                if (probe && returned > 0) throw current.Malformed(origin);
                // Prefix acceptance can have changed aggregate capacity during the read.
                stageRemaining = current.Limits.MaxContentBytesPerStream - stages[index].Accepted;
                lifeRemaining = allowance - accepted;
                if (available == 0 && returned > 0)
                    throw current.DecodeLimit(lifeRemaining < stageRemaining ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", Math.Min(stageRemaining, lifeRemaining), origin);
                if (returned > stageRemaining) throw current.Limit("MaxContentBytesPerStream", origin);
                if (returned > lifeRemaining) throw current.Limit("MaxLifetimeContentBytes", origin);
                if (returned == 0)
                {
                    if (await PrefixByteAsync(index).ConfigureAwait(false) >= 0) throw Unsupported(origin, current.OperationName);
                    native = null; demand = null;
                    await DisposeNativeAsync(index, false).ConfigureAwait(false);
                    stages[index].Complete = true; return true;
                }
                current.AcceptDecoded(returned, origin);
                stages[index].Accepted += returned; accepted += returned;
                for (var i = 0; i < returned; i++)
                {
                    current.Work(1, origin); Forward(index, native.Decoded![i]);
                }
                return true;
            }
            catch (Exception error)
            {
                demand?.Invalidate(error);
                throw;
            }
            finally { native = null; demand = null; current.ReleaseStorage(512); current = null!; }
        }
    }
}
