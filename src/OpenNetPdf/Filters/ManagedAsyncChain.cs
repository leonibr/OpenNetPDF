namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed partial class AsyncAsciiChain
    {
        private async ValueTask<bool> AdvanceManagedAsync(int index, bool completion)
        {
            var current = budget!;
            current.Storage(512, origin);
            ManagedFilterState? managed = null;
            try
            {
                if (index < edges!.Length && stages![index].Count == Capacity) return false;
                managed = stages![index].Managed!;
                if (managed.RowReady)
                {
                    if (completion && index == edges.Length) throw current.Malformed(origin);
                    Forward(index, managed.TakeRowByte()); return true;
                }
                if (managed.Complete)
                {
                    managed.ValidateEnd(); stages[index].Complete = true;
                    managed.Dispose(); stages[index].Managed = null; return true;
                }
                var progress = false;
                if (managed.WantsInput)
                {
                    var value = await InputAsync(index).ConfigureAwait(false);
                    if (value == -2) return false;
                    managed.Supply(value); progress = true;
                }
                progress |= managed.Step(out var produced);
                if (produced < 0) return progress;
                if (managed.Prediction is not { } setup)
                {
                    Output(index, produced, completion); return true;
                }
                current.AttachmentProduced(managed.Inflated + 1, false, origin);
                var remainingStage = current.Limits.MaxContentBytesPerStream - managed.Inflated;
                var remainingLifetime = allowance - accepted;
                var available = current.DecodeAllowance(Math.Min(remainingStage, remainingLifetime));
                if (available == 0) throw current.DecodeLimit(remainingLifetime < remainingStage
                    ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", Math.Min(remainingStage, remainingLifetime), origin);
                current.AcceptDecoded(1, origin); managed.Inflated++; accepted++;
                if (managed.AddPredictorByte(produced))
                {
                    if (completion && index == edges.Length) throw current.Malformed(origin);
                    if (setup.RowBytes > current.Limits.MaxContentBytesPerStream - stages[index].Accepted)
                        throw current.Limit("MaxContentBytesPerStream", origin);
                    if (setup.RowBytes > allowance - accepted) throw current.Limit("MaxLifetimeContentBytes", origin);
                    current.AcceptDecoded(setup.RowBytes, origin);
                    stages[index].Accepted += setup.RowBytes; accepted += setup.RowBytes;
                    managed.Reconstruct(stages[index].Accepted - setup.RowBytes, index == edges.Length);
                    current.AttachmentProduced(stages[index].Accepted, index == edges.Length, origin);
                }
                return true;
            }
            finally { managed = null; current.ReleaseStorage(512); current = null!; }
        }
    }
}
