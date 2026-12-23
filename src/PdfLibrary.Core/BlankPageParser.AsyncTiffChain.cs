namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Single predicted native owner plus controller map: B(2,8)=80.
    private bool ProbeAsyncTiffChain(Dictionary dictionary, long origin, out Array? filters, out int nativeIndex)
    {
        filters = null; nativeIndex = -1;
        budget.Work(1, origin);
        if (dictionary.Items is not AsyncValueMap map || map.FilterKey is not { } key) return false;
        budget.Work(1, origin);
        if (!dictionary.Items.TryGetValue(key, out var value)) return false;
        budget.Work(1, origin);
        if (value is not Array array || array.Items.Count < 2 || array.Items.Count > budget.Limits.MaxFilterChainLength)
            return false;
        for (var i = 0; i < array.Items.Count; i++)
        {
            budget.Work(1, origin);
            if (array.Items[i] is not Name name) return false;
            if (Matches(name.Bytes, "ASCIIHexDecode")) continue;
            if (Matches(name.Bytes, "ASCII85Decode")) continue;
            if (!Matches(name.Bytes, "FlateDecode") || nativeIndex >= 0) return false;
            nativeIndex = i;
        }
        if (nativeIndex < 0) return false;
        filters = array; return true;
    }

    private bool ProbeAsyncTwoFlatePrediction(Dictionary dictionary, long origin, out Array? filters, out int nativeIndex)
    {
        filters = null; nativeIndex = -1;
        budget.Work(1, origin);
        if (dictionary.Items is not AsyncValueMap map || map.FilterKey is not { } key) return false;
        budget.Work(1, origin);
        if (!dictionary.Items.TryGetValue(key, out var value)) return false;
        budget.Work(1, origin);
        if (value is not Array array || array.Items.Count < 2 || array.Items.Count > budget.Limits.MaxFilterChainLength)
            return false;
        for (var i = 0; i < array.Items.Count; i++)
        {
            budget.Work(1, origin);
            if (array.Items[i] is not Name name) return false;
            if (Matches(name.Bytes, "ASCIIHexDecode")) { if (i == 0) return false; continue; }
            if (Matches(name.Bytes, "ASCII85Decode")) { if (i == 0) return false; continue; }
            if (!Matches(name.Bytes, "FlateDecode")) return false;
            if (i == 0) continue;
            if (nativeIndex >= 0) return false;
            nativeIndex = i;
        }
        if (nativeIndex < 0) return false;
        filters = array; return true;
    }

    private sealed partial class AsyncAsciiChain
    {
        private async ValueTask DisposeTwoPredictionOwnersAsync(bool abandoning, Exception? primary)
        {
            Exception? failure = primary;
            var poison = failure ?? new ObjectDisposedException(nameof(AsyncAsciiChain));
            ChainDemand? joining = null;
            try
            {
                joining = ((NativeChainOwner?)nativeOwners![1])?.Demand;
                if (joining is not null)
                {
                    joining.Invalidate(poison);
                    await joining.JoinAsync(poison).ConfigureAwait(false);
                }
            }
            finally { joining = null; poison = null!; }
            // No owner disposal begins until the sole demand/result/notification join finishes.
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

        // Within the named512 controller payload of admitted2048 bookkeeping.
        // Prediction scalar allowance64; no common cursor/Stage/native-owner expansion.
        private sealed class TiffChainController
        {
            internal TiffPrediction? Prediction;
            internal byte[]? Row, Previous;
            internal long Inflated, ProductionBase;
            internal int Index, Position, Count, Fill, RowPosition, RowCount, Tag;
            internal bool Eof, HasTag, ProductionFinal;
            internal TiffChainController(TiffPrediction? prediction, int index)
            {
                Prediction = prediction; Index = index;
                if (prediction is { } setup)
                {
                    try { Row = new byte[setup.RowBytes]; Previous = new byte[setup.RowBytes]; }
                    catch { Clear(); throw; }
                }
            }
            internal void Clear()
            {
                Row = Previous = null; Prediction = null;
                Position = Count = Fill = RowPosition = RowCount = Tag = 0;
                Inflated = ProductionBase = 0; Index = -1; Eof = true; HasTag = ProductionFinal = false;
            }
        }

        private async ValueTask<bool> AdvanceTiffChainAsync(int index, TiffChainController controller, bool completion = false)
        {
            var current = budget!; current.Storage(512);
            try
            {
                var setup = controller.Prediction!.Value;
                if (controller.RowPosition < controller.RowCount)
                {
                    current.Work(1, origin);
                    Forward(index, controller.Row![controller.RowPosition++]);
                    return true;
                }
                while (controller.Fill < setup.RowBytes)
                {
                    if (controller.Position == controller.Count)
                    {
                        if (!await RefillTiffChainAsync(index, controller).ConfigureAwait(false))
                        {
                            if (controller.Fill != 0 || controller.HasTag) throw current.Malformed(origin);
                            if (index == 0)
                            {
                                var range = GetNative(index)!.Range!;
                                try { if (range.Consumed != range.Length) throw Unsupported(origin, current.OperationName); }
                                finally { range = null!; }
                            }
                            else if (await PrefixByteAsync(index).ConfigureAwait(false) >= 0) throw Unsupported(origin, current.OperationName);
                            await DisposeNativeAsync(index, false).ConfigureAwait(false);
                            stages![index].Complete = true;
                            return true;
                        }
                    }
                    var native = GetNative(index)!;
                    try
                    {
                        if (setup.Predictor >= 10 && !controller.HasTag)
                        {
                            current.Work(1, origin);
                            var tag = native.Decoded![controller.Position++];
                            if (tag > 4) throw current.Malformed(origin);
                            controller.Tag = tag; controller.HasTag = true;
                            (controller.Previous, controller.Row) = (controller.Row, controller.Previous);
                            continue;
                        }
                        current.Work(1, origin);
                        controller.Row![controller.Fill++] = native.Decoded![controller.Position++];
                    }
                    finally { native = null!; }
                }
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
                // Full T row is committed before any reconstruction arithmetic.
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
                return true;
            }
            finally { controller = null!; current.ReleaseStorage(512); current = null!; }
        }

        private async ValueTask<bool> RefillTiffChainAsync(int index, TiffChainController controller)
        {
            var current = budget!; current.Storage(512);
            NativeChainOwner? native = null;
            ChainDemand? demand = null;
            AsyncFlateRange? range = null;
            try
            {
                if (controller.Eof) return false;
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
                    if ((cmf & 15) != 8 || cmf >> 4 > 7 || header % 31 != 0) throw current.Malformed(origin);
                    if ((flags & 32) != 0) throw Unsupported(origin, current.OperationName);
                    AsyncFlate.CheckHost(current, origin);
                    demand = new ChainDemand(origin, header, current.Token, operationName: current.OperationName);
                    try { SetNative(index, new NativeChainOwner(demand, index, current, origin)); }
                    finally { demand = null; }
                }
                native = GetNative(index)!; demand = native.Demand; range = native.Range;
                var stageRemaining = current.Limits.MaxContentBytesPerStream - controller.Inflated;
                var lifeRemaining = allowance - accepted;
                var available = current.DecodeAllowance(Math.Min(stageRemaining, lifeRemaining));
                current.Work(1, origin);
                int returned;
                ValueTask<int> read;
                try
                {
                    read = native.Codec!.ReadAsync(available == 0 ? native.Quarantine!.AsMemory() :
                        native.Decoded!.AsMemory(0, (int)Math.Min(Capacity, available)), current.Token);
                }
                catch (AsyncFlateRange.Exhausted) { throw current.Malformed(origin); }
                catch (System.IO.InvalidDataException error) when (!ReferenceEquals(error, demand is null ? range!.SourceFailure : demand.SourceFailure))
                { throw current.Malformed(origin); }
                if (demand is null)
                {
                    try { returned = await read.ConfigureAwait(false); }
                    catch (AsyncFlateRange.Exhausted) { throw current.Malformed(origin); }
                    catch (System.IO.InvalidDataException error) when (!ReferenceEquals(error, range!.SourceFailure))
                    { throw current.Malformed(origin); }
                }
                else
                {
                    demand.Start(read);
                    while (!demand.ReadCompleted)
                    {
                        current.Check(origin);
                        if (demand.HasRequest)
                        {
                            demand.RequestToken.ThrowIfCancellationRequested(); current.Work(1, origin);
                            int value;
                            // Caller/prefix exceptions bypass codec corruption translation.
                            if (!demand.TryReplay(out value)) value = await PrefixByteAsync(index).ConfigureAwait(false);
                            if (value < 0) demand.SupplyFailure(new AsyncFlateRange.Exhausted());
                            else demand.SupplyByte(value);
                            continue;
                        }
                        await demand.WaitAsync().ConfigureAwait(false);
                        current.Check(origin);
                    }
                    try { returned = demand.ConsumeRead(); }
                    catch (AsyncFlateRange.Exhausted) { throw current.Malformed(origin); }
                    catch (System.IO.InvalidDataException error) when (!ReferenceEquals(error, demand.SourceFailure))
                    { throw current.Malformed(origin); }
                }
                if (returned > 0) current.AttachmentProduced(controller.Inflated + returned, false, origin);
                current.Check(origin);
                if (returned > 0) current.Work(returned, origin);
                stageRemaining = current.Limits.MaxContentBytesPerStream - controller.Inflated;
                lifeRemaining = allowance - accepted;
                if (available == 0 && returned > 0)
                    throw current.DecodeLimit(lifeRemaining == 0 ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", Math.Min(stageRemaining, lifeRemaining), origin);
                if (returned > stageRemaining) throw current.Limit("MaxContentBytesPerStream", origin);
                if (returned > lifeRemaining) throw current.Limit("MaxLifetimeContentBytes", origin);
                if (returned == 0) { controller.Eof = true; return false; }
                current.AcceptDecoded(returned, origin);
                controller.Inflated += returned; accepted += returned;
                controller.Position = 0; controller.Count = returned;
                return true;
            }
            catch (Exception error) { demand?.Invalidate(error); throw; }
            finally
            {
                native = null; demand = null; range = null; controller = null!;
                current.ReleaseStorage(512); current = null!;
            }
        }

        private int ReadTiffChainSample(ReaderBudget current, TiffChainController controller, long sample, int bits)
        {
            var value = 0;
            for (var bit = 0; bit < bits; bit++)
            {
                current.Work(1, origin); var offset = sample * bits + bit;
                value = (value << 1) | ((controller.Row![(int)(offset / 8)] >> (7 - (int)(offset % 8))) & 1);
            }
            return value;
        }
        private void ReconstructPngChain(ReaderBudget current, TiffChainController controller, TiffPrediction setup, bool firstByteOnly = false)
        {
            var tag = controller.Tag;
            for (var i = 0; i < (firstByteOnly ? 1 : setup.RowBytes); i++)
            {
                current.Work(1, origin);
                var value = controller.Row![i];
                var left = 0; var upper = 0;
                if (tag is 1 or 3 or 4 && i >= setup.Stride)
                { current.Work(1, origin); left = controller.Row[i - setup.Stride]; }
                if (tag is 2 or 3 or 4)
                { current.Work(1, origin); upper = controller.Previous![i]; }
                var prior = tag == 3 ? (left + upper) / 2 : tag == 1 ? left : upper;
                if (tag == 4)
                {
                    var corner = 0;
                    if (i >= setup.Stride)
                    { current.Work(1, origin); corner = controller.Previous![i - setup.Stride]; }
                    var estimate = left + upper - corner;
                    var dl = Math.Abs(estimate - left); var du = Math.Abs(estimate - upper); var dc = Math.Abs(estimate - corner);
                    prior = dl <= du && dl <= dc ? left : du <= dc ? upper : corner;
                }
                current.Work(1, origin); controller.Row[i] = (byte)((value + prior) & 255);
                if (current.AttachmentProduction is not null)
                    current.AttachmentProduced(controller.ProductionBase + i + 1, controller.ProductionFinal, origin);
            }
        }
        private void WriteTiffChainSample(ReaderBudget current, TiffChainController controller, long sample, int bits, int value)
        {
            for (var bit = 0; bit < bits; bit++)
            {
                current.Work(1, origin); var offset = sample * bits + bit;
                var index = (int)(offset / 8); var mask = 1 << (7 - (int)(offset % 8));
                controller.Row![index] = (byte)((controller.Row[index] & ~mask) | (((value >> (bits - bit - 1)) & 1) * mask));
                if ((offset & 7) == 7 && current.AttachmentProduction is not null)
                    current.AttachmentProduced(controller.ProductionBase + index + 1, controller.ProductionFinal, origin);
            }
        }
    }
}
