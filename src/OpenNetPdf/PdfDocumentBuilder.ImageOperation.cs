using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed class ImageOwnerOperation : IDisposable
    {
        private readonly PdfDocumentBuilder owner;
        private readonly CancellationToken token;
        private readonly long started;
        private long work, owned, retained;
        internal readonly string Name;
        internal readonly ImageCodecBudget Budget;
        private ImageOwnerOperation(PdfDocumentBuilder owner, string operation, CancellationToken token, long started)
        {
            this.owner = owner; Name = operation; this.token = token; this.started = started;
            owned = 2048;
            Budget = new(ImageCodecLimits.From(owner.options), Work, Check, ChangeStorage, Produced, operation);
        }
        internal static ImageOwnerOperation Begin(PdfDocumentBuilder owner, string name, CancellationToken token,
            AuthorizationAccess access = AuthorizationAccess.Unclassified)
        {
            owner.EnterOperation(name, access); var started = Stopwatch.GetTimestamp(); var reserved = false;
            try
            {
                owner.ThrowIfDisposed(); CheckBoundary(token, started, owner.options.Deadline, name);
                RequireCapacity(owner.options.MaxAccountedStorageBytes - owner.liveStorage, 2048, "MaxAccountedStorageBytes", name);
                owner.liveStorage += 2048; reserved = true;
                var result = new ImageOwnerOperation(owner, name, token, started); result.Work(1); return result;
            }
            catch { if (reserved) owner.liveStorage -= 2048; owner.ExitOperation(); throw; }
        }
        internal void Check() => CheckBoundary(token, started, owner.options.Deadline, Name);
        internal void Work(long amount)
        { Check(); while (amount > 0) { var step = Math.Min(1024, amount); owner.ChargeContentWork(step, ref work, Name); amount -= step; Check(); } }
        internal void Reserve(long amount)
        { Check(); RequireCapacity(owner.options.MaxAccountedStorageBytes - owner.liveStorage, amount, "MaxAccountedStorageBytes", Name); owner.liveStorage += amount; owned += amount; }
        internal void Release(long amount) { owner.liveStorage -= amount; owned -= amount; }
        private void ChangeStorage(long delta) { if (delta >= 0) Reserve(delta); else Release(-delta); }
        private void Produced(long amount)
        {
            var remaining = owner.options.MaxLifetimeImageDecodedBytes - owner.lifetimeImageDecodedBytes;
            owner.lifetimeImageDecodedBytes += Math.Min(amount, remaining); Check();
            if (amount > remaining) throw Budget.Limit("MaxLifetimeImageDecodedBytes");
        }
        internal void Commit(long retainedBytes) { Check(); Work(1); retained = retainedBytes; }
        internal async ValueTask<(byte[] Bytes, int Length)> Acquire(Stream source, bool asynchronous, long? maximumBytes = null)
        {
            var limit = Math.Min(owner.options.MaxImageEncodedBytes, maximumBytes ?? long.MaxValue); byte[] bytes = []; byte[]? probe = null; var probeReserved = false;
            try
            {
                Reserve(ArrayStorage(1)); probeReserved = true; Work(1); probe = new byte[1]; var count = 0;
                while (true)
                {
                    Check();
                    if (count == limit)
                    {
                        Work(1); var extra = asynchronous ? await source.ReadAsync(probe.AsMemory(), token).ConfigureAwait(false) : source.Read(probe.AsSpan()); Check();
                        if (extra is < 0 or > 1) throw new IOException("Invalid image input read count.");
                        if (extra != 0) throw Budget.Limit("MaxImageEncodedBytes");
                        return (bytes, count);
                    }
                    if (count == bytes.Length)
                    {
                        var capacity = (int)Math.Min(Math.Min(limit, Array.MaxLength), Math.Max(1024L, 2L * count));
                        if (capacity <= count) throw Budget.Limit("MaxImageEncodedBytes");
                        Reserve(ArrayStorage(capacity)); Work(capacity); var next = new byte[capacity];
                        for (var at = 0; at < count; at += 1024)
                        { var n = Math.Min(1024, count - at); Work(n); bytes.AsSpan(at, n).CopyTo(next.AsSpan(at, n)); }
                        var previous = bytes.Length; bytes = next; if (previous != 0) Release(ArrayStorage(previous));
                    }
                    var requested = (int)Math.Min(Math.Min(1024, bytes.Length - count), limit - count);
                    Work(requested); var read = asynchronous ? await source.ReadAsync(bytes.AsMemory(count, requested), token).ConfigureAwait(false) : source.Read(bytes.AsSpan(count, requested)); Check();
                    if (read < 0 || read > requested) throw new IOException("Invalid image input read count.");
                    if (read == 0) return (bytes, count);
                    count += read;
                }
            }
            finally { bytes = []; probe = null; if (probeReserved) Release(ArrayStorage(1)); }
        }
        public void Dispose() { owner.liveStorage -= owned - retained; owner.ExitOperation(); }
    }
}
