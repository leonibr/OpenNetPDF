namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Scalar decoder state96; each live awaited helper is separately admitted512.
    private sealed class AsyncAsciiHex
    {
        private ReaderBudget? budget;
        private PdfAsyncLexer? input;
        private readonly long origin, length, allowance;
        private long consumed, accepted, debited;
        private int cached = -1;
        private bool complete, closed;
        internal AsyncAsciiHex(ReaderBudget budget, PdfAsyncLexer input, long origin, long length)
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
            cached = -1; complete = true; input = null; budget = null;
        }
        private async ValueTask<int> InputAsync()
        {
            var current = budget!;
            current.Storage(512);
            try
            {
                current.Work(1, origin);
                if (consumed == length) return -1;
                var value = await input!.AtAsync(origin + consumed).ConfigureAwait(false);
                consumed++;
                return value;
            }
            finally { current.ReleaseStorage(512); current = null!; }
        }
        private int Output(int value, bool completion)
        {
            budget!.AttachmentProduced(accepted + 1, true, origin);
            var current = budget!;
            current.Work(1, origin);
            if (completion) throw current.Malformed(origin);
            if (accepted == current.Limits.MaxContentBytesPerStream) throw current.Limit("MaxContentBytesPerStream", origin);
            if (accepted == allowance) throw current.Limit("MaxLifetimeContentBytes", origin);
            current.AcceptDecoded(1, origin);
            accepted++;
            return cached = value;
        }
        private async ValueTask<int> PeekAsync(bool completion)
        {
            var current = budget!;
            current.Storage(512);
            try
            {
                current.Work(1, origin);
                if (cached >= 0) return cached;
                if (complete) return -1;
                var high = -1;
                while (true)
                {
                    var value = await InputAsync().ConfigureAwait(false);
                    current.Work(1, origin);
                    if (value < 0) throw current.Malformed(origin);
                    if (AsyncContentWhite(value)) continue;
                    if (value == '>')
                    {
                        while (true)
                        {
                            var tail = await InputAsync().ConfigureAwait(false);
                            current.Work(1, origin);
                            if (tail < 0) break;
                            if (!AsyncContentWhite(tail))
                                throw new PdfException("UnsupportedFeature", budget!.OperationName, featureId: "PDF-002", sourceOffset: origin);
                        }
                        complete = true;
                        return high < 0 ? -1 : Output(high << 4, completion);
                    }
                    current.Work(1, origin);
                    var nibble = value is >= '0' and <= '9' ? value - '0'
                        : value is >= 'A' and <= 'F' ? value - 'A' + 10
                        : value is >= 'a' and <= 'f' ? value - 'a' + 10 : -1;
                    if (nibble < 0) throw current.Malformed(origin);
                    if (high < 0) high = nibble;
                    else return Output((high << 4) | nibble, completion);
                }
            }
            finally { current.ReleaseStorage(512); current = null!; }
        }
        internal async ValueTask<int> ReadByteAsync(bool completion = false)
        {
            var current = budget!;
            current.Storage(512);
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
