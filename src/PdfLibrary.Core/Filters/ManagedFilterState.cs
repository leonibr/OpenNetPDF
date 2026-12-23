using System.Security.Cryptography;

namespace PdfLibrary;

// Bounded driver state. The codec owns CPU storage; this owner reserves its
// one-byte quarantine/input buffers and optional overlapping predictor rows.
// Acceptance is exclusively the driver’s responsibility.
internal sealed class ManagedFilterState : IDisposable
{
    private ReaderBudget? budget;
    private readonly long origin, storage;
    private ManagedRunLengthStage? run;
    private ManagedLzwStage? lzw;
    private byte[]? input, output, row, previous;
    private int inputCount, fill, position, tag;
    private bool inputComplete, hasTag;
    internal readonly TiffPrediction? Prediction;
    internal bool WantsInput { get; private set; } = true;
    internal bool Complete { get; private set; }
    internal bool RowReady { get; private set; }
    internal long Inflated;

    internal ManagedFilterState(ReaderBudget budget, long origin, byte kind, TiffPrediction? prediction)
    {
        this.origin = origin; Prediction = prediction;
        storage = checked(512L + (prediction is { } setup ? 128L + 2L * setup.RowBytes : 0));
        budget.Storage(storage, origin);
        try
        {
            this.budget = budget;
            budget.Work(2, origin); input = new byte[1]; output = new byte[1];
            if (prediction is { } rows)
            {
                budget.Work(2L * rows.RowBytes, origin);
                row = new byte[rows.RowBytes]; previous = new byte[rows.RowBytes];
            }
            if (kind == 3) run = new ManagedRunLengthStage(budget, origin);
            else if (kind is 4 or 5) lzw = new ManagedLzwStage(budget, origin, kind == 4 ? 1 : 0);
            else throw new ArgumentOutOfRangeException(nameof(kind));
        }
        catch { try { Dispose(); } catch { } throw; }
    }

    internal void Supply(int value)
    {
        if (!WantsInput || inputCount != 0 || inputComplete) throw new InvalidOperationException("Unexpected managed input.");
        if (value < 0) inputComplete = true;
        else { input![0] = (byte)value; inputCount = 1; }
        WantsInput = false;
    }

    // A produced byte is quarantined here until the driver admits its quota.
    internal bool Step(out int value)
    {
        int consumed, written;
        var status = run is not null
            ? run.Step(input.AsSpan(0, inputCount), output!, inputComplete, out consumed, out written)
            : lzw!.Step(input.AsSpan(0, inputCount), output!, inputComplete, out consumed, out written);
        inputCount -= consumed;
        WantsInput = status == ManagedStageStatus.NeedInput;
        if (status == ManagedStageStatus.Complete)
        {
            Complete = true;
        }
        value = written == 0 ? -1 : output![0];
        return consumed != 0 || written != 0 || Complete;
    }

    internal void ValidateEnd()
    {
        if (fill != 0 || hasTag) throw Malformed();
    }

    internal bool AddPredictorByte(int value)
    {
        var owner = budget!;
        var setup = Prediction!.Value;
        owner.Work(1, origin);
        if (setup.Predictor >= 10 && !hasTag)
        {
            if (value > 4) throw Malformed();
            tag = value; hasTag = true;
            (previous, row) = (row, previous);
            return false;
        }
        row![fill++] = (byte)value;
        return fill == setup.RowBytes;
    }

    internal void Reconstruct(long attachmentRowBase, bool attachmentFinal)
    {
        var owner = budget!;
        var setup = Prediction!.Value;
        if (setup.Predictor >= 10)
        {
            for (var i = 0; i < setup.RowBytes; i++)
            {
                owner.Work(1, origin);
                var left = 0; var upper = 0;
                if (tag is 1 or 3 or 4 && i >= setup.Stride) { owner.Work(1, origin); left = row![i - setup.Stride]; }
                if (tag is 2 or 3 or 4) { owner.Work(1, origin); upper = previous![i]; }
                var prior = tag == 3 ? (left + upper) / 2 : tag == 1 ? left : upper;
                if (tag == 4)
                {
                    var corner = 0;
                    if (i >= setup.Stride) { owner.Work(1, origin); corner = previous![i - setup.Stride]; }
                    var estimate = left + upper - corner;
                    var dl = Math.Abs(estimate - left); var du = Math.Abs(estimate - upper); var dc = Math.Abs(estimate - corner);
                    prior = dl <= du && dl <= dc ? left : du <= dc ? upper : corner;
                }
                owner.Work(1, origin); row![i] = (byte)((row[i] + prior) & 255);
                if (owner.AttachmentProduction is not null)
                    owner.AttachmentProduced(attachmentRowBase + i + 1, attachmentFinal, origin);
            }
        }
        else for (long sample = 0; sample < setup.Samples; sample++)
        {
            owner.Work(1, origin);
            var value = ReadSample(sample);
            var left = sample >= setup.Colors ? ReadSample(sample - setup.Colors) : 0;
            var reconstructed = (value + left) & ((1 << setup.Bits) - 1);
            for (var bit = 0; bit < setup.Bits; bit++)
            {
                owner.Work(1, origin); var offset = sample * setup.Bits + bit;
                var index = (int)(offset / 8); var mask = 1 << (7 - (int)(offset % 8));
                row![index] = (byte)((row[index] & ~mask) | (((reconstructed >> (setup.Bits - bit - 1)) & 1) * mask));
                if ((offset & 7) == 7 && owner.AttachmentProduction is not null)
                    owner.AttachmentProduced(attachmentRowBase + (offset + 1) / 8, attachmentFinal, origin);
            }
        }
        if (owner.AttachmentProduction is not null)
            owner.AttachmentProduced(attachmentRowBase + setup.RowBytes, attachmentFinal, origin);
        fill = position = 0; hasTag = false; RowReady = true;

        int ReadSample(long sample)
        {
            var value = 0;
            for (var bit = 0; bit < setup.Bits; bit++)
            {
                owner.Work(1, origin); var offset = sample * setup.Bits + bit;
                value = (value << 1) | ((row![(int)(offset / 8)] >> (7 - (int)(offset % 8))) & 1);
            }
            return value;
        }
    }

    internal int TakeRowByte()
    {
        budget!.Work(1, origin);
        var value = row![position++];
        if (position == Prediction!.Value.RowBytes) RowReady = false;
        return value;
    }

    public void Dispose()
    {
        var owner = budget; budget = null;
        var currentRun = run; run = null; var currentLzw = lzw; lzw = null;
        Exception? first = null;
        try { currentRun?.Dispose(); } catch (Exception failure) { first = failure; }
        try { currentLzw?.Dispose(); } catch (Exception failure) { first ??= failure; }
        CryptographicOperations.ZeroMemory(input.AsSpan()); CryptographicOperations.ZeroMemory(output.AsSpan());
        CryptographicOperations.ZeroMemory(row.AsSpan()); CryptographicOperations.ZeroMemory(previous.AsSpan());
        input = output = row = previous = null;
        inputCount = fill = position = tag = 0; inputComplete = hasTag = RowReady = WantsInput = false; Complete = true;
        try { owner?.ReleaseStorage(storage); } catch (Exception failure) { first ??= failure; }
        if (first is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(first).Throw();
    }

    private PdfException Malformed() => new("MalformedInput", budget!.OperationName,
        featureId: "PDF-002", sourceOffset: origin);
}
