using System.Runtime.ExceptionServices;
using System.Security.Cryptography;

namespace OpenNetPdf;

public static partial class PdfRevisionWriter
{
    internal static async ValueTask<PdfSignatureSigningIo> SignExternal(Stream input, Stream destination,
        PdfOpenOptions? options, PdfSignatureSigningRequest request, IPdfSignatureSigningConsumer consumer,
        bool asynchronous, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(input, "source"); ArgumentNullException.ThrowIfNull(destination);
        if (ReferenceEquals(input, destination)) throw new ArgumentException("Source and destination must be distinct.", nameof(destination));
        if (!input.CanRead || (input.CanSeek && input.Position != 0)) throw new ArgumentException("Source must be readable at position zero.", "source");
        if (!destination.CanWrite || (destination.CanSeek && (destination.Position != 0 || destination.Length != 0)))
            throw new ArgumentException("Destination must be writable and empty at position zero.", nameof(destination));
        if (asynchronous ? request.AsyncScratchFactory is null : request.ScratchFactory is null)
            throw new ArgumentException("The matching signing scratch factory is required.", "signingOptions");
        string operation = asynchronous ? "SignAsync" : "Sign";
        var sourceLimits = ReaderBudget.CopyOptions(options ?? new(), request.Deadline);
        using var opening = PdfSecurityOpening.Create(options ?? new(), sourceLimits, token, operation);
        long started = opening.Started;
        var guard = guards.GetValue(input, static _ => new SourceGuard());
        if (Interlocked.CompareExchange(ref guard.Active, 1, 0) != 0) throw new InvalidOperationException("A source operation is already active.");
        ReaderBudget? budget = null; IPdfScratchLease? lease = null; SigningScratchStream? scratch = null;
        PdfSignatureSigningContext? context = null; byte[]? buffer = null; Exception? primary = null;
        bool ownsSource = false, ownsDestination = false, success = false, cleanupFailed = false;
        try
        {
            token.ThrowIfCancellationRequested();
            long knownLength = input.CanSeek ? input.Length : 0;
            if (knownLength < 0) throw new PdfException("MalformedInput", operation, featureId: "PDF-001");
            ownsSource = ownsDestination = true;
            budget = new ReaderBudget(sourceLimits, input, knownLength, token, started, true, operation);
            budget.AttachSecurityOpening(opening); budget.SetSigningLimits(request);
            context = new PdfSignatureSigningContext(budget, asynchronous, request);
            try { consumer.Snapshot(context); }
            catch (ArgumentException) { ownsSource = ownsDestination = false; throw; }
            var maximum = Math.Min(request.ScratchBytes, sourceLimits.MaxScratchBytes);
            var inputMaximum = Math.Min(request.SourceBytes, sourceLimits.MaxInputBytes);
            if (knownLength > inputMaximum) throw budget.Limit(request.SourceBytes <= sourceLimits.MaxInputBytes ? "MaxSigningSourceBytes" : "MaxInputBytes");
            if (maximum > 536870912) throw budget.Limit("AggregateScratchBytes");
            budget.Work(2); budget.Storage(4096);
            var acquired = asynchronous ? await request.AsyncScratchFactory!.CreateAsync(new(maximum), token).ConfigureAwait(false)
                : request.ScratchFactory!.Create(new(maximum), token);
            if (acquired is null) throw ScratchContract();
            var stream = acquired.Stream;
            if (stream is null || ReferenceEquals(stream, input) || ReferenceEquals(stream, destination)) throw ScratchContract();
            if (guards.TryGetValue(stream, out var active) && Volatile.Read(ref active.Active) != 0) throw ScratchContract();
            lease = acquired;
            if (lease.MaximumBytes != maximum || !stream.CanRead || !stream.CanWrite || !stream.CanSeek || stream.Position != 0 || stream.Length != 0)
                throw ScratchContract();
            scratch = new SigningScratchStream(stream, budget, maximum);
            budget.Work(2048); budget.Storage(1152); buffer = new byte[1024];
            long copied = 0;
            while (true)
            {
                long remaining = Math.Min(inputMaximum, maximum) - copied;
                int demand = (int)Math.Min(1024, remaining); bool probe = demand == 0; if (probe) demand = 1;
                budget.Work(demand + 1L);
                int read = asynchronous ? await input.ReadAsync(buffer.AsMemory(0, demand), token).ConfigureAwait(false) : input.Read(buffer, 0, demand);
                budget.Check(); if (read < 0 || read > demand) throw new IOException("Source returned an invalid read count.");
                if (read == 0) break;
                if (probe) throw budget.Limit(inputMaximum <= maximum
                    ? request.SourceBytes <= sourceLimits.MaxInputBytes ? "MaxSigningSourceBytes" : "MaxInputBytes"
                    : request.ScratchBytes <= sourceLimits.MaxScratchBytes ? "MaxSigningScratchBytes" : "MaxScratchBytes");
                if (asynchronous) await scratch.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false); else scratch.Write(buffer, 0, read);
                copied += read;
                if (scratch.Position != copied || scratch.Length != copied) throw ScratchContract();
            }
            if (asynchronous) await scratch.FlushAsync(token).ConfigureAwait(false); else scratch.Flush();
            scratch.Position = 0; budget.StartScratchParsing(scratch, copied);
            if (!sourceLimits.LeaveOpen)
            {
                ownsSource = false;
                if (asynchronous) await input.DisposeAsync().ConfigureAwait(false); else input.Dispose();
            }
            var inspection = new PdfSignatureInspectionOptions {
                MaxInputBytes = Math.Min(request.SourceBytes, sourceLimits.MaxInputBytes), MaxScratchBytes = maximum,
                MaxAccountedStorageBytes = Math.Min(request.Storage, sourceLimits.MaxAccountedStorageBytes),
                MaxWorkPerOperation = Math.Min(request.Work, sourceLimits.MaxWorkPerOperation), Deadline = request.Deadline };
            await context.AcquireAsync(inspection).ConfigureAwait(false);
            var pending = consumer.SignAsync(context, token);
            if (!asynchronous && !pending.IsCompleted) throw new InvalidOperationException("Synchronous signing consumer suspended.");
            await pending.ConfigureAwait(false); context.Check();
            if (!context.CandidateReady || context.Facts is not { } facts) throw new InvalidOperationException("No verified candidate was staged.");
            if (facts.FileLength > request.OutputBytes) throw budget.Limit("MaxSigningOutputBytes");
            // No parser/provider remains active when caller output begins.
            scratch.Position = 0; copied = 0;
            while (copied < facts.FileLength)
            {
                int demand = (int)Math.Min(1024, facts.FileLength - copied); budget.Work(demand + 1L);
                int read = asynchronous ? await scratch.ReadAsync(buffer.AsMemory(0, demand), token).ConfigureAwait(false) : scratch.Read(buffer, 0, demand);
                budget.Check(); if (read <= 0 || read > demand) throw new IOException("Verified staging ended before its frozen length.");
                budget.Work(read + 1L);
                if (asynchronous) await destination.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false); else destination.Write(buffer, 0, read);
                budget.Check(); copied += read;
            }
            if (asynchronous) await destination.FlushAsync(token).ConfigureAwait(false); else destination.Flush();
            budget.Check(); success = true;
        }
        catch (Exception error) { primary = error; }
        finally
        {
            if (context is not null)
                try { await context.CloseParserAsync(primary).ConfigureAwait(false); } catch (Exception error) { Add(error); }
            try { consumer.Retire(); } catch (Exception error) { Add(error); }
            try { context?.Dispose(); } catch (Exception error) { Add(error); }
            if (scratch is not null && buffer is not null)
            {
                // Wiping was charged before each private write. Never consult a cancelled budget here.
                CryptographicOperations.ZeroMemory(buffer); scratch.Retiring = true;
                try
                {
                    scratch.Position = 0; long remaining = scratch.HighWater;
                    while (remaining > 0)
                    {
                        int count = (int)Math.Min(buffer.Length, remaining);
                        if (asynchronous) await scratch.WriteAsync(buffer.AsMemory(0, count), CancellationToken.None).ConfigureAwait(false);
                        else scratch.Write(buffer, 0, count);
                        remaining -= count;
                    }
                    if (asynchronous) await scratch.FlushAsync(CancellationToken.None).ConfigureAwait(false); else scratch.Flush();
                }
                catch (Exception error) { Add(error); }
            }
            if (lease is not null)
                try { if (asynchronous) await lease.DisposeAsync().ConfigureAwait(false); else lease.Dispose(); } catch (Exception error) { Add(error); }
            if (ownsSource && !sourceLimits.LeaveOpen)
                try { if (asynchronous) await input.DisposeAsync().ConfigureAwait(false); else input.Dispose(); } catch (Exception error) { Add(error); }
            if (ownsDestination && !request.LeaveOpen)
                try { if (asynchronous) await destination.DisposeAsync().ConfigureAwait(false); else destination.Dispose(); }
                catch (Exception error) { if (primary is null && success) cleanupFailed = true; else Add(error); }
            if (primary is null && budget is not null)
                try { budget.CheckCompletion(); } catch (Exception error) { Add(error); }
            if (buffer is not null) CryptographicOperations.ZeroMemory(buffer);
            budget?.ReleaseAllStorage(); Volatile.Write(ref guard.Active, 0);
        }
        if (primary is not null) ExceptionDispatchInfo.Capture(primary).Throw();
        return new(scratch?.ReadBytes ?? 0, scratch?.WrittenBytes ?? 0, scratch?.Seeks ?? 0, cleanupFailed);
        void Add(Exception error)
        {
            if (primary is null) primary = error;
            else { try { primary.Data["PdfLibrary.CleanupFailed"] = true; } catch { /* Keep the primary host failure. */ } }
        }
    }

    private sealed class SigningScratchStream(Stream inner, ReaderBudget budget, long maximum) : Stream
    {
        internal long ReadBytes, WrittenBytes, Seeks, HighWater;
        internal bool Retiring;
        private void Charge(long n) { if (!Retiring) { while (n > 0) { long part = Math.Min(1024, n); budget.Work(part); n -= part; } } }
        public override bool CanRead => inner.CanRead; public override bool CanWrite => inner.CanWrite; public override bool CanSeek => inner.CanSeek;
        public override long Length => inner.Length;
        public override long Position { get => inner.Position; set { Charge(1); inner.Position = value; Seeks++; } }
        public override long Seek(long offset, SeekOrigin origin) { Charge(1); long position = inner.Seek(offset, origin); Seeks++; return position; }
        public override int Read(byte[] bytes, int offset, int count) { Charge(count + 1L); int n = inner.Read(bytes, offset, count); ReadBytes = checked(ReadBytes + Math.Max(0, n)); return n; }
        public override int Read(Span<byte> bytes) { Charge(bytes.Length + 1L); int n = inner.Read(bytes); ReadBytes = checked(ReadBytes + Math.Max(0, n)); return n; }
        public override async ValueTask<int> ReadAsync(Memory<byte> bytes, CancellationToken token = default)
        { Charge(bytes.Length + 1L); int n = await inner.ReadAsync(bytes, token).ConfigureAwait(false); ReadBytes = checked(ReadBytes + Math.Max(0, n)); return n; }
        private void BeforeWrite(int count)
        {
            Charge(2L * count + 1); long at = inner.Position;
            if (at < 0 || count > maximum - at) throw budget.Limit("MaxSigningScratchBytes");
            HighWater = Math.Max(HighWater, at + count);
        }
        public override void Write(byte[] bytes, int offset, int count) { BeforeWrite(count); inner.Write(bytes, offset, count); WrittenBytes = checked(WrittenBytes + count); }
        public override void Write(ReadOnlySpan<byte> bytes) { BeforeWrite(bytes.Length); inner.Write(bytes); WrittenBytes = checked(WrittenBytes + bytes.Length); }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> bytes, CancellationToken token = default)
        { BeforeWrite(bytes.Length); await inner.WriteAsync(bytes, token).ConfigureAwait(false); WrittenBytes = checked(WrittenBytes + bytes.Length); }
        public override void Flush() { Charge(1); inner.Flush(); }
        public override async Task FlushAsync(CancellationToken token) { Charge(1); await inner.FlushAsync(token).ConfigureAwait(false); }
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
