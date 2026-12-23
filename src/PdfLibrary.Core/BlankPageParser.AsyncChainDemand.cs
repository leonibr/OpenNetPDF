using System.Threading.Tasks.Sources;

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed class ChainDemand
    {
        private readonly object gate = new();
        private readonly DemandRequest request;
        private readonly DemandWake wake;
        private Action? nativeCompleted;
        private CancellationTokenRegistration cancellation;
        private ValueTask<int> read;
        private bool hasRead, registered, notified, invalid;
        private Exception? failure, sourceFailure;
        private readonly int header;
        private readonly string operation;
        private int headerPosition;
        private long produced;
        internal Action<long>? Production;
        internal Stream? Supply;
        private DualDemandWake? sharedWake;
        internal ChainDemand(long origin, int header, CancellationToken token, DualDemandWake? sharedWake = null, string operationName = "OpenAsync")
        {
            this.header = header; this.operation = operationName;
            this.sharedWake = sharedWake;
            wake = new DemandWake(gate); request = new DemandRequest(gate);
            nativeCompleted = NotifyNative;
            Supply = new DemandStream(this, origin);
            if (token.CanBeCanceled) cancellation = token.UnsafeRegister(static state => ((ChainDemand)state!).SignalCancellation(), this);
        }
        private void SignalCancellation()
        { lock (gate) { wake.Signal(); sharedWake?.Signal(); } }
        internal Exception? SourceFailure { get { lock (gate) return sourceFailure; } }
        private void NotifyNative()
        {
            lock (gate)
            {
                // Signal uses this same gate and queues continuations asynchronously.
                // Publish only after its final slot access; consumers also take gate.
                wake.Signal();
                sharedWake?.Signal();
                notified = true;
            }
        }
        internal void Start(ValueTask<int> operation)
        {
            lock (gate)
            {
                if (hasRead) throw new InvalidOperationException("Native read already pending.");
                read = operation; hasRead = true; registered = !operation.IsCompleted; notified = !registered;
            }
            if (registered) operation.ConfigureAwait(false).GetAwaiter().UnsafeOnCompleted(nativeCompleted!);
        }
        internal bool ReadCompleted
        {
            get { lock (gate) return hasRead && read.IsCompleted && (!registered || notified); }
        }
        internal bool HasRead { get { lock (gate) return hasRead; } }
        internal int ConsumeRead()
        {
            ValueTask<int> operation;
            lock (gate)
            {
                if (!hasRead || !read.IsCompleted || registered && !notified) throw new InvalidOperationException("Native read is not ready.");
                operation = read; read = default; hasRead = false;
            }
            // The notification never consumes the result or registers a second continuation.
            int returned = operation.GetAwaiter().GetResult();
            if (returned > 0 && Production is { } production)
            {
                produced = checked(produced + returned);
                production(produced);
            }
            return returned;
        }
        internal ValueTask<bool> WaitAsync() => wake.WaitAsync();
        internal bool HasRequest => request.Pending;
        internal CancellationToken RequestToken => request.Token;
        internal bool TryReplay(out int value)
        {
            if (headerPosition == 2) { value = 0; return false; }
            value = headerPosition++ == 0 ? header >> 8 : header & 255; return true;
        }
        internal void SupplyByte(int value) => request.Complete(value);
        internal void SupplyFailure(Exception error)
        {
            lock (gate) sourceFailure = error;
            request.Fail(error);
        }
        internal void Invalidate(Exception error)
        {
            lock (gate) { invalid = true; failure ??= error; sourceFailure ??= error; }
            lock (gate) { request.Fail(error); wake.Signal(); sharedWake?.Signal(); }
        }
        internal async ValueTask JoinAsync(Exception error)
        {
            Invalidate(error);
            while (true)
            {
                bool pending;
                lock (gate) pending = hasRead;
                if (!pending) return;
                if (ReadCompleted) { try { ConsumeRead(); } catch (Exception) { } return; }
                await wake.WaitAsync().ConfigureAwait(false);
            }
        }
        internal void Clear()
        {
            cancellation.Dispose(); cancellation = default;
            request.Clear(); wake.Close(); Supply = null; nativeCompleted = null;
            Production = null; produced = 0;
            lock (gate) { failure = sourceFailure = null; read = default; hasRead = false; sharedWake = null; }
        }
        private ValueTask<int> RequestAsync(Memory<byte> buffer, CancellationToken token)
        {
            ValueTask<int> result;
            lock (gate)
            {
                if (invalid) throw failure ?? new ObjectDisposedException(nameof(ChainDemand));
                if (buffer.IsEmpty) return ValueTask.FromResult(0);
                result = request.Begin(buffer, token);
                if (sharedWake is not null) { wake.Signal(); sharedWake.Signal(); return result; }
            }
            wake.Signal(); return result;
        }
        private Exception RejectArray(long origin)
        {
            var error = new PdfException("UnsupportedFeature", operation, featureId: "PDF-002", sourceOffset: origin);
            lock (gate) sourceFailure = error;
            return error;
        }
        private sealed class DemandStream(ChainDemand owner, long origin) : Stream
        {
            public override bool CanRead => true;
            public override bool CanSeek => false;
            public override bool CanWrite => false;
            public override long Length => throw new NotSupportedException();
            public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
                => owner.RequestAsync(buffer, cancellationToken);
            public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
                => throw owner.RejectArray(origin);
            public override int Read(byte[] buffer, int offset, int count) => throw owner.RejectArray(origin);
            public override int Read(Span<byte> buffer) => throw owner.RejectArray(origin);
            public override int ReadByte() => throw owner.RejectArray(origin);
            public override void Flush() { }
            public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
            public override void SetLength(long value) => throw new NotSupportedException();
            public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        }
        private sealed class DemandRequest : IValueTaskSource<int>
        {
            private readonly object gate;
            private ManualResetValueTaskSourceCore<int> core;
            private Memory<byte> buffer;
            private CancellationToken token;
            private bool active, pending;
            internal DemandRequest(object gate) { this.gate = gate; core.RunContinuationsAsynchronously = true; }
            internal bool Pending { get { lock (gate) return pending; } }
            internal CancellationToken Token { get { lock (gate) return token; } }
            internal ValueTask<int> Begin(Memory<byte> destination, CancellationToken cancellationToken)
            {
                lock (gate)
                {
                    if (active) throw new InvalidOperationException("Supplier request already active.");
                    core.Reset(); buffer = destination; token = cancellationToken; active = pending = true;
                    return new ValueTask<int>(this, core.Version);
                }
            }
            internal void Complete(int value)
            {
                lock (gate)
                {
                    if (!pending) throw new InvalidOperationException("No supplier request.");
                    buffer.Span[0] = (byte)value; buffer = default; pending = false; core.SetResult(1);
                }
            }
            internal void Fail(Exception error)
            {
                lock (gate)
                {
                    if (!pending) return;
                    buffer = default; pending = false; core.SetException(error);
                }
            }
            internal void Clear() { lock (gate) { buffer = default; token = default; if (!active) core.Reset(); } }
            public int GetResult(short version)
            {
                lock (gate) { try { return core.GetResult(version); } finally { active = false; buffer = default; token = default; } }
            }
            public ValueTaskSourceStatus GetStatus(short version) { lock (gate) return core.GetStatus(version); }
            public void OnCompleted(Action<object?> continuation, object? state, short version, ValueTaskSourceOnCompletedFlags flags)
            { lock (gate) core.OnCompleted(continuation, state, version, flags); }
        }
        private sealed class DemandWake : IValueTaskSource<bool>
        {
            private readonly object gate;
            private ManualResetValueTaskSourceCore<bool> core;
            private bool active, ready, closed;
            internal DemandWake(object gate) { this.gate = gate; core.RunContinuationsAsynchronously = true; }
            internal void Signal()
            {
                lock (gate)
                {
                    if (closed || ready) return;
                    ready = true;
                    if (active) core.SetResult(true);
                }
            }
            internal ValueTask<bool> WaitAsync()
            {
                lock (gate)
                {
                    if (ready) { ready = false; return ValueTask.FromResult(true); }
                    if (closed) return ValueTask.FromResult(true);
                    if (active) throw new InvalidOperationException("Driver wait already active.");
                    core.Reset(); active = true;
                    return new ValueTask<bool>(this, core.Version);
                }
            }
            internal void Close() { lock (gate) { closed = true; if (!active) core.Reset(); } }
            public bool GetResult(short version)
            {
                lock (gate) { try { return core.GetResult(version); } finally { active = false; ready = false; } }
            }
            public ValueTaskSourceStatus GetStatus(short version) { lock (gate) return core.GetStatus(version); }
            public void OnCompleted(Action<object?> continuation, object? state, short version, ValueTaskSourceOnCompletedFlags flags)
            { lock (gate) core.OnCompleted(continuation, state, version, flags); }
        }
    }
}
