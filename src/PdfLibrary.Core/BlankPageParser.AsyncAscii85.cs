namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Scalar96 includes uint pending bytes; awaited helper records are separate512.
    private sealed class AsyncAscii85
    {
        private ReaderBudget? budget;
        private PdfAsyncLexer? input;
        private readonly long origin, length, allowance;
        private long consumed, accepted, debited;
        private uint pending;
        private int pendingCount, cached = -1;
        private bool complete, closed;
        internal AsyncAscii85(ReaderBudget budget, PdfAsyncLexer input, long origin, long length)
        {
            this.budget = budget; this.input = input; this.origin = origin; this.length = length;
            allowance = budget.Limits.MaxLifetimeContentBytes - budget.LifetimeContentBytes;
        }
        internal void Close()
        {
            if (closed) return;
            closed = true;
            var current = budget!;
            current.LifetimeContentBytes += accepted - debited; debited = accepted;
            pending = 0; pendingCount = 0; cached = -1; complete = true;
            input = null; budget = null;
        }
        private async ValueTask<int> InputAsync()
        {
            var current = budget!; current.Storage(512);
            try
            {
                current.Work(1, origin);
                if (consumed == length) return -1;
                var value = await input!.AtAsync(origin + consumed).ConfigureAwait(false);
                consumed++; return value;
            }
            finally { current.ReleaseStorage(512); current = null!; }
        }
        private int Output(bool completion)
        {
            budget!.AttachmentProduced(accepted + pendingCount, true, origin);
            var current = budget!; current.Work(1, origin);
            if (completion) throw current.Malformed(origin);
            if (accepted == current.Limits.MaxContentBytesPerStream) throw current.Limit("MaxContentBytesPerStream", origin);
            if (accepted == allowance) throw current.Limit("MaxLifetimeContentBytes", origin);
            current.AcceptDecoded(1, origin);
            accepted++; pendingCount--;
            cached = (int)(pending >> 24); pending <<= 8;
            return cached;
        }
        private async ValueTask<int> PeekAsync(bool completion)
        {
            var current = budget!; current.Storage(512);
            try
            {
                current.Work(1, origin);
                if (cached >= 0) return cached;
                if (pendingCount > 0) return Output(completion);
                if (complete) return -1;
                ulong tuple = 0; var digits = 0;
                while (true)
                {
                    var value = await InputAsync().ConfigureAwait(false); current.Work(1, origin);
                    if (value < 0) throw current.Malformed(origin);
                    if (AsyncContentWhite(value)) continue;
                    if (value == '~')
                    {
                        do { value = await InputAsync().ConfigureAwait(false); current.Work(1, origin); } while (AsyncContentWhite(value));
                        if (value != '>' || digits == 1) throw current.Malformed(origin);
                        if (digits != 0)
                        {
                            var outputCount = digits - 1;
                            while (digits < 5) { current.Work(1, origin); tuple = tuple * 85 + 84; digits++; }
                            current.Work(1, origin);
                            if (tuple > uint.MaxValue) throw current.Malformed(origin);
                            pending = (uint)tuple; pendingCount = outputCount;
                            current.AttachmentProduced(accepted + pendingCount, true, origin);
                        }
                        while (true)
                        {
                            var tail = await InputAsync().ConfigureAwait(false); current.Work(1, origin);
                            if (tail < 0) break;
                            if (!AsyncContentWhite(tail))
                                throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
                        }
                        complete = true;
                        return pendingCount == 0 ? -1 : Output(completion);
                    }
                    if (value == 'z')
                    {
                        if (digits != 0) throw current.Malformed(origin);
                        current.Work(1, origin); pending = 0; pendingCount = 4;
                        current.AttachmentProduced(accepted + pendingCount, true, origin);
                        return Output(completion);
                    }
                    if (value is < '!' or > 'u') throw current.Malformed(origin);
                    current.Work(1, origin); tuple = tuple * 85 + (uint)(value - '!'); digits++;
                    if (digits == 5)
                    {
                        current.Work(1, origin);
                        if (tuple > uint.MaxValue) throw current.Malformed(origin);
                        pending = (uint)tuple; pendingCount = 4;
                        current.AttachmentProduced(accepted + pendingCount, true, origin);
                        return Output(completion);
                    }
                }
            }
            finally { current.ReleaseStorage(512); current = null!; }
        }
        internal async ValueTask<int> ReadByteAsync(bool completion = false)
        {
            var current = budget!; current.Storage(512);
            try
            {
                var value = await PeekAsync(completion).ConfigureAwait(false);
                if (value >= 0) { current.Work(1, origin); cached = -1; }
                return value;
            }
            finally { current.ReleaseStorage(512); current = null!; }
        }
    }
}
