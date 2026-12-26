using System.Security.Cryptography;

namespace OpenNetPdf;

// Flat ASCII/Flate/managed descriptors and <=1024-byte edges. No stage callback
// invokes another stage; managed kind3 is RunLength, kind4/5 LZW EarlyChange1/0.
internal sealed class FilterChainContentCursor : DecodedVectorTokenCursor, IDisposable
{
    private const int Capacity = 1024;
    private readonly PdfLexer lexer;
    private readonly long length;
    private readonly ReadOnlyMemory<byte>? ownedInput;
    private long lifetimeRemaining;
    private readonly Stage[] stages;
    private readonly byte[][] edges;
    private readonly TiffPrediction?[] predictions;
    private long consumed, accepted;
    private int cached = -1;
    private bool exactEnd;
    internal override long Accepted => accepted;
    internal override void SetLifetimeAllowance(long allowance) => lifetimeRemaining = allowance;

    internal void RequireExactEnd()
    {
        budget.Work(1, origin);
        exactEnd = true;
        try { if (Peek() >= 0) throw budget.Malformed(origin); }
        finally { exactEnd = false; }
    }

    // Conservative CoreCLR x64: cursor128, descriptor128/entry+array32,
    // edge-reference array32+8/entry and byte-array32+1024 per live edge.
    // Native61440 retains the accepted I06 codec workspace. Additional768 covers
    // new adapter/supplier scalar objects and two owned fixed sentinels (logical,
    // not a physical heap/throw-stack bound).
    internal static long Storage(int count, int natives) => checked(192L + count * 128L + (count - 1L) * 1064L + natives * (61440L + 768));

    internal FilterChainContentCursor(ReaderBudget budget, PdfLexer lexer, long origin,
        long length, long lifetimeRemaining, byte[] nativeKinds, TiffPrediction?[] predictions,
        ReadOnlyMemory<byte>? ownedInput = null) : base(budget, origin)
    {
        this.lexer = lexer; this.length = length; this.lifetimeRemaining = lifetimeRemaining;
        this.ownedInput = ownedInput;
        this.predictions = predictions;
        stages = new Stage[nativeKinds.Length]; edges = new byte[nativeKinds.Length - 1][];
        for (var i = 0; i < stages.Length; i++)
        {
            budget.Work(1, origin); stages[i].High = -1;
            stages[i].IsNative = nativeKinds[i] == 1;
            stages[i].Is85 = nativeKinds[i] == 2;
            stages[i].Kind = nativeKinds[i];
            if (i < edges.Length) { budget.Work(1, origin); edges[i] = new byte[Capacity]; }
        }
    }

    protected override int Peek()
    {
        budget.Work(1, origin);
        if (cached >= 0) return cached;
        while (true)
        {
            var progress = false;
            for (var i = 0; i < stages.Length; i++)
            {
                budget.Work(1, origin);
                if (stages[i].Complete) continue;
                progress |= Advance(i);
                budget.Work(1, origin);
                if (cached >= 0) return cached;
            }
            budget.Work(1, origin);
            if (stages[^1].Complete) return -1;
            if (!progress) throw budget.Malformed(origin);
        }
    }

    private bool Advance(int index)
    {
        budget.Work(1, origin);
        ref var stage = ref stages[index];
        if (stage.Kind >= 3) return AdvanceManaged(index);
        if (stage.IsNative) return AdvanceNative(index);
        if (stage.Is85) return Advance85(index);
        // Never consume an input pair when its output edge has no room.
        if (index < edges.Length && stage.Count == Capacity) return false;
        var input = Input(index);
        budget.Work(1, origin);
        if (input == -2) return false; // Upstream pending; scheduler visits its index.
        if (input == -1)
        {
            if (!stage.Eod) throw budget.Malformed(origin);
            stage.Complete = true; return true;
        }
        if (White(input)) return true;
        if (stage.Eod) throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
        if (input == '>')
        {
            stage.Eod = true;
            if (stage.High >= 0) { Output(index, stage.High << 4); stage.High = -1; }
            return true;
        }
        budget.Work(1, origin);
        var nibble = input is >= '0' and <= '9' ? input - '0'
            : input is >= 'A' and <= 'F' ? input - 'A' + 10
            : input is >= 'a' and <= 'f' ? input - 'a' + 10 : -1;
        if (nibble < 0) throw budget.Malformed(origin);
        if (stage.High < 0) stage.High = nibble;
        else { Output(index, (stage.High << 4) | nibble); stage.High = -1; }
        return true;
    }

    private bool AdvanceManaged(int index)
    {
        ref var stage = ref stages[index];
        if (index < edges.Length && stage.Count == Capacity) return false;
        var managed = stage.Managed ??= new ManagedFilterState(budget, origin, stage.Kind, predictions[index]);
        if (managed.RowReady)
        {
            Forward(index, managed.TakeRowByte()); return true;
        }
        if (managed.Complete)
        {
            managed.ValidateEnd(); stage.Complete = true;
            managed.Dispose(); stage.Managed = null; return true;
        }
        var progress = false;
        if (managed.WantsInput)
        {
            var input = Input(index);
            if (input == -2) return false;
            managed.Supply(input); progress = true;
        }
        progress |= managed.Step(out var value);
        if (value < 0) return progress;
        if (managed.Prediction is not { } setup) { Output(index, value); return true; }
        budget.AttachmentProduced(managed.Inflated + 1, false, origin);
        var remainingStage = budget.Limits.MaxContentBytesPerStream - managed.Inflated;
        var remainingLifetime = lifetimeRemaining - accepted;
        var allowance = budget.DecodeAllowance(Math.Min(remainingStage, remainingLifetime));
        if (allowance == 0) throw budget.DecodeLimit(remainingLifetime < remainingStage
            ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", Math.Min(remainingStage, remainingLifetime), origin);
        budget.AcceptDecoded(1, origin); managed.Inflated++; accepted++;
        if (managed.AddPredictorByte(value))
        {
            if (exactEnd && index == edges.Length) throw budget.Malformed(origin);
            if (setup.RowBytes > budget.Limits.MaxContentBytesPerStream - stage.Accepted) throw budget.Limit("MaxContentBytesPerStream", origin);
            if (setup.RowBytes > lifetimeRemaining - accepted) throw budget.Limit("MaxLifetimeContentBytes", origin);
            budget.AcceptDecoded(setup.RowBytes, origin);
            stage.Accepted += setup.RowBytes; accepted += setup.RowBytes;
            managed.Reconstruct(stage.Accepted - setup.RowBytes, index == edges.Length);
            budget.AttachmentProduced(stage.Accepted, index == edges.Length, origin);
        }
        return true;
    }

    private bool Advance85(int index)
    {
        budget.Work(1, origin);
        ref var stage = ref stages[index];
        if (index < edges.Length && stage.Count == Capacity) return false;
        if (stage.PendingCount > 0)
        {
            Output(index, (int)(stage.Pending >> 24)); stage.Pending <<= 8; stage.PendingCount--;
            return true;
        }
        var input = Input(index);
        budget.Work(1, origin);
        if (input == -2) return false;
        if (input == -1)
        {
            if (!stage.Eod) throw budget.Malformed(origin);
            stage.Complete = true; return true;
        }
        if (White(input)) return true;
        if (stage.Eod) throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
        if (stage.MarkerPending)
        {
            if (input != '>' || stage.Digits == 1) throw budget.Malformed(origin);
            stage.Eod = true;
            if (stage.Digits > 1)
            {
                var emitted = stage.Digits - 1;
                while (stage.Digits < 5) { budget.Work(1, origin); stage.Tuple = stage.Tuple * 85 + 84; stage.Digits++; }
                if (stage.Tuple > uint.MaxValue) throw budget.Malformed(origin);
                stage.Pending = (uint)stage.Tuple; stage.PendingCount = emitted;
                budget.AttachmentProduced(stage.Accepted + stage.PendingCount, index == edges.Length, origin);
            }
            return true;
        }
        if (input == '~') { stage.MarkerPending = true; return true; }
        if (input == 'z')
        {
            if (stage.Digits != 0) throw budget.Malformed(origin);
            stage.Pending = 0; stage.PendingCount = 4;
            budget.AttachmentProduced(stage.Accepted + stage.PendingCount, index == edges.Length, origin);
            return true;
        }
        if (input is < '!' or > 'u') throw budget.Malformed(origin);
        budget.Work(1, origin);
        stage.Tuple = stage.Tuple * 85 + (uint)(input - '!'); stage.Digits++;
        if (stage.Digits == 5)
        {
            if (stage.Tuple > uint.MaxValue) throw budget.Malformed(origin);
            stage.Pending = (uint)stage.Tuple; stage.PendingCount = 4;
            budget.AttachmentProduced(stage.Accepted + stage.PendingCount, index == edges.Length, origin);
            stage.Tuple = 0; stage.Digits = 0;
        }
        return true;
    }

    private bool AdvanceNative(int index)
    {
        budget.Work(1, origin);
        ref var stage = ref stages[index];
        // Applies to admitted reconstructed rows as well as fresh native output.
        if (index < edges.Length && stage.Count == Capacity) return false;
        if (stage.NativeDone)
        {
            var trailing = Input(index);
            if (trailing == -2) return false;
            if (trailing >= 0) throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
            stage.Complete = true; return true;
        }
        if (stage.HeaderCount < 2)
        {
            var value = Input(index);
            if (value == -2) return false;
            if (value < 0) throw budget.Malformed(origin);
            stage.Header = (stage.Header << 8) | value; stage.HeaderCount++;
            if (stage.HeaderCount == 2)
            {
                var cmf = stage.Header >> 8; var flags = stage.Header & 255;
                if ((cmf & 15) != 8 || cmf >> 4 > 7 || stage.Header % 31 != 0) throw budget.Malformed(origin);
                if ((flags & 32) != 0) throw new PdfException("UnsupportedFeature", "Open", featureId: "PDF-002", sourceOffset: origin);
                FlateContentCursor.CheckHost(budget, origin);
                stage.Native = new NativeStage(this, index, stage.Header, predictions[index]);
            }
            return true;
        }
        var native = stage.Native!;
        if (native.Prediction is { } rowSetup && native.RowReady)
        {
            budget.Work(1, origin);
            Forward(index, native.CurrentRow![native.RowPosition++]);
            if (native.RowPosition == rowSetup.RowBytes) native.RowReady = false;
            return true;
        }
        var room = index == edges.Length ? 1 : Capacity - stage.Count;
        if (room == 0) return false;
        var remainingStage = budget.Limits.MaxContentBytesPerStream - (native.Prediction is null ? stage.Accepted : native.Inflated);
        var remainingLifetime = lifetimeRemaining - accepted;
        var ownerAllowance = Math.Min(remainingStage, remainingLifetime);
        var allowance = budget.DecodeAllowance(ownerAllowance);
        var priorInput = consumed;
        var priorEdge = index == 0 ? 0 : stages[index - 1].Count;
        int returned;
        budget.Work(1, origin);
        try
        {
            returned = native.Codec.Read(allowance == 0 || exactEnd && index == edges.Length && native.Prediction is null ? native.Quarantine.AsSpan()
                : native.Decoded.AsSpan(0, native.Prediction is null ? (int)Math.Min(room, allowance) : 1));
        }
        catch (Exception error) when (ReferenceEquals(error, native.Supply.NeedsInput))
        {
            return priorInput != consumed || index > 0 && priorEdge != stages[index - 1].Count;
        }
        catch (Exception error) when (ReferenceEquals(error, native.Supply.Exhausted)) { throw budget.Malformed(origin); }
        catch (InvalidDataException error) when (!ReferenceEquals(error, native.Supply.SourceFailure)) { throw budget.Malformed(origin); }
        if (returned > 0) budget.AttachmentProduced((native.Prediction is null ? stage.Accepted : native.Inflated) + returned,
            native.Prediction is null && index == edges.Length, origin);
        budget.Check(origin);
        if (returned == 0)
        {
            if (native.RowFill != 0 || native.HasTag) throw budget.Malformed(origin);
            stage.NativeDone = true; return true;
        }
        budget.Work(returned, origin);
        if (exactEnd && index == edges.Length && native.Prediction is null) throw budget.Malformed(origin);
        if (allowance == 0) throw budget.DecodeLimit(remainingLifetime < remainingStage ? "MaxLifetimeContentBytes" : "MaxContentBytesPerStream", ownerAllowance, origin);
        if (native.Prediction is { } setup)
        {
            budget.AcceptDecoded(1, origin);
            native.Inflated++; accepted++;
            var value = native.Decoded[0];
            if (setup.Predictor >= 10 && !native.HasTag)
            {
                if (value > 4) throw budget.Malformed(origin);
                native.Tag = value; native.HasTag = true;
                (native.PreviousRow, native.CurrentRow) = (native.CurrentRow, native.PreviousRow);
                return true;
            }
            budget.Work(1, origin); native.CurrentRow![native.RowFill++] = value;
            if (native.RowFill == setup.RowBytes)
            {
                if (setup.RowBytes > budget.Limits.MaxContentBytesPerStream - stage.Accepted) throw budget.Limit("MaxContentBytesPerStream", origin);
                if (setup.RowBytes > lifetimeRemaining - accepted) throw budget.Limit("MaxLifetimeContentBytes", origin);
                budget.AcceptDecoded(setup.RowBytes, origin);
                stage.Accepted += setup.RowBytes; accepted += setup.RowBytes;
                Reconstruct(native, setup, index);
                budget.AttachmentProduced(stage.Accepted, index == edges.Length, origin);
                native.RowFill = native.RowPosition = 0; native.RowReady = true; native.HasTag = false;
            }
        }
        else for (var i = 0; i < returned; i++) { budget.Work(1, origin); Output(index, native.Decoded[i]); }
        return true;
    }

    private void Reconstruct(NativeStage native, TiffPrediction setup, int stageIndex)
    {
        long attachmentRowBase = stages[stageIndex].Accepted - setup.RowBytes;
        bool attachmentFinal = stageIndex == edges.Length;
        if (setup.Predictor >= 10)
        {
            for (var i = 0; i < setup.RowBytes; i++)
            {
                budget.Work(1, origin);
                var value = native.CurrentRow![i]; var left = 0; var upper = 0;
                if (native.Tag is 1 or 3 or 4 && i >= setup.Stride) { budget.Work(1, origin); left = native.CurrentRow[i - setup.Stride]; }
                if (native.Tag is 2 or 3 or 4) { budget.Work(1, origin); upper = native.PreviousRow![i]; }
                var prior = native.Tag == 3 ? (left + upper) / 2 : native.Tag == 1 ? left : upper;
                if (native.Tag == 4)
                {
                    var corner = 0;
                    if (i >= setup.Stride) { budget.Work(1, origin); corner = native.PreviousRow![i - setup.Stride]; }
                    var estimate = left + upper - corner;
                    var dl = Math.Abs(estimate - left); var du = Math.Abs(estimate - upper); var dc = Math.Abs(estimate - corner);
                    prior = dl <= du && dl <= dc ? left : du <= dc ? upper : corner;
                }
                budget.Work(1, origin); native.CurrentRow[i] = (byte)((value + prior) & 255);
                if (budget.AttachmentProduction is not null)
                    budget.AttachmentProduced(attachmentRowBase + i + 1, attachmentFinal, origin);
            }
        }
        else for (long sample = 0; sample < setup.Samples; sample++)
        {
            budget.Work(1, origin);
            var value = ReadSample(sample); var left = sample >= setup.Colors ? ReadSample(sample - setup.Colors) : 0;
            var reconstructed = (value + left) & ((1 << setup.Bits) - 1);
            for (var bit = 0; bit < setup.Bits; bit++)
            {
                budget.Work(1, origin); var offset = sample * setup.Bits + bit;
                var index = (int)(offset / 8); var mask = 1 << (7 - (int)(offset % 8));
                native.CurrentRow![index] = (byte)((native.CurrentRow[index] & ~mask) | (((reconstructed >> (setup.Bits - bit - 1)) & 1) * mask));
                if ((offset & 7) == 7 && budget.AttachmentProduction is not null)
                    budget.AttachmentProduced(attachmentRowBase + (offset + 1) / 8, attachmentFinal, origin);
            }
        }
        int ReadSample(long sample)
        {
            var value = 0;
            for (var bit = 0; bit < setup.Bits; bit++)
            {
                budget.Work(1, origin); var offset = sample * setup.Bits + bit;
                value = (value << 1) | ((native.CurrentRow![(int)(offset / 8)] >> (7 - (int)(offset % 8))) & 1);
            }
            return value;
        }
    }

    private int Input(int index)
    {
        budget.Work(1, origin);
        if (index == 0)
        {
            if (consumed == length) return -1;
            return ownedInput is { } bytes ? bytes.Span[(int)consumed++] : lexer.At(origin + consumed++);
        }
        ref var upstream = ref stages[index - 1];
        if (upstream.Count == 0) return upstream.Complete ? -1 : -2;
        budget.Work(1, origin);
        var value = edges[index - 1][upstream.Head];
        upstream.Head = (upstream.Head + 1) % Capacity; upstream.Count--;
        return value;
    }

    private void Output(int index, int value)
    {
        budget.AttachmentProduced(stages[index].Accepted + 1, index == edges.Length, origin);
        budget.Work(1, origin);
        if (exactEnd && index == edges.Length) throw budget.Malformed(origin);
        ref var stage = ref stages[index];
        if (stage.Accepted == budget.Limits.MaxContentBytesPerStream) throw budget.Limit("MaxContentBytesPerStream", origin);
        if (accepted == lifetimeRemaining) throw budget.Limit("MaxLifetimeContentBytes", origin);
        budget.AcceptDecoded(1, origin);
        stage.Accepted++; accepted++;
        Forward(index, value);
    }

    private void Forward(int index, int value)
    {
        budget.Work(1, origin);
        if (exactEnd && index == edges.Length) throw budget.Malformed(origin);
        ref var stage = ref stages[index];
        if (index == edges.Length) cached = value;
        else
        {
            budget.Work(1, origin);
            edges[index][(stage.Head + stage.Count) % Capacity] = (byte)value;
            stage.Count++;
        }
    }

    protected override int Take()
    {
        var result = Peek();
        if (result >= 0) { budget.Work(1, origin); cached = -1; }
        return result;
    }
    public void Dispose()
    {
        cached = -1;
        Exception? first = null;
        for (var i = stages.Length - 1; i >= 0; i--)
        {
            var managed = stages[i].Managed; stages[i].Managed = null;
            var native = stages[i].Native; stages[i].Native = null;
            try { managed?.Dispose(); }
            catch (Exception failure) { first ??= failure; }
            try { native?.Dispose(); }
            catch (Exception failure) { first ??= failure; }
            if (i < edges.Length)
            {
                CryptographicOperations.ZeroMemory(edges[i].AsSpan()); edges[i] = null!;
            }
            stages[i] = default;
        }
        if (first is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(first).Throw();
    }
    private struct Stage
    {
        internal long Accepted;
        internal int High, Head, Count;
        internal int Header, HeaderCount;
        internal bool Eod, Complete, IsNative, NativeDone;
        internal NativeStage? Native;
        internal ulong Tuple;
        internal uint Pending;
        internal int Digits, PendingCount;
        internal bool MarkerPending, Is85;
        internal byte Kind;
        internal ManagedFilterState? Managed;
    }

    private sealed class NativeStage : IDisposable
    {
        internal readonly StageSupply Supply;
        internal readonly PortableZlibDecoderStream Codec;
        internal readonly byte[] Decoded = new byte[1024], Quarantine = new byte[1];
        internal readonly TiffPrediction? Prediction;
        internal byte[]? PreviousRow, CurrentRow;
        internal long Inflated;
        internal int RowFill, RowPosition, Tag;
        internal bool RowReady, HasTag;
        internal NativeStage(FilterChainContentCursor owner, int index, int header, TiffPrediction? prediction)
        {
            Prediction = prediction;
            if (prediction is { } setup) { PreviousRow = new byte[setup.RowBytes]; CurrentRow = new byte[setup.RowBytes]; }
            Supply = new StageSupply(owner, index, header);
            try { Codec = new PortableZlibDecoderStream(Supply, leaveOpen: true, checkpoint: () => owner.budget.Check(owner.origin)); }
            catch { try { Supply.Dispose(); } catch { } ClearPlaintext(); throw; }
        }
        public void Dispose()
        {
            try { Codec.Dispose(); }
            catch { try { Supply.Dispose(); } catch { } throw; }
            finally { ClearPlaintext(); }
            Supply.Dispose();
        }
        private void ClearPlaintext()
        {
            CryptographicOperations.ZeroMemory(Decoded); CryptographicOperations.ZeroMemory(Quarantine);
            CryptographicOperations.ZeroMemory(PreviousRow.AsSpan()); CryptographicOperations.ZeroMemory(CurrentRow.AsSpan());
            PreviousRow = CurrentRow = null; RowFill = RowPosition = Tag = 0; RowReady = HasTag = false;
        }
    }

    private sealed class StageSupply(FilterChainContentCursor owner, int index, int header) : Stream
    {
        internal readonly Exception NeedsInput = new IOException("Owned stage input pending.");
        internal readonly Exception Exhausted = new IOException("Owned stage input exhausted.");
        internal Exception? SourceFailure;
        private int headerPosition;
        private bool disposed;
        public override int Read(Span<byte> destination)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            try
            {
                owner.budget.Check(owner.origin);
                if (destination.Length == 0) return 0;
                owner.budget.Work(1, owner.origin);
                int value;
                if (headerPosition < 2) { value = headerPosition++ == 0 ? header >> 8 : header & 255; }
                else value = owner.Input(index); // Existing buffered edge only; never upstream Advance.
                if (value == -2) throw NeedsInput;
                if (value < 0) throw Exhausted;
                destination[0] = (byte)value; return 1;
            }
            catch (Exception failure) when (!ReferenceEquals(failure, NeedsInput) && !ReferenceEquals(failure, Exhausted))
            { SourceFailure = failure; throw; }
        }
        public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
        protected override void Dispose(bool disposing) { disposed = true; base.Dispose(disposing); }
        public override bool CanRead => !disposed;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin seekOrigin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
