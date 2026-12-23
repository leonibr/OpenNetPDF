namespace PdfLibrary;

// CPU-only state shared by synchronous and asynchronous iterative drivers.
// The caller accounts decoded acceptance, edges and predictors separately.
internal sealed class ManagedRunLengthStage : IDisposable
{
    private const long StorageBytes = 128;
    private ReaderBudget? budget;
    private readonly long origin;
    private int remaining;
    private bool literal, needsRepeatByte;
    private byte repeat;
    internal bool EodSeen { get; private set; }

    internal ManagedRunLengthStage(ReaderBudget budget, long origin)
    {
        budget.Check(origin);
        budget.Storage(StorageBytes, origin);
        this.budget = budget;
        this.origin = origin;
    }

    // inputComplete asserts this span ends the declared upstream extent. No span
    // is retained. Empty output can consume framing but never discard run bytes.
    internal ManagedStageStatus Step(ReadOnlySpan<byte> input, Span<byte> output,
        bool inputComplete, out int consumed, out int written)
    {
        var owner = budget ?? throw new ObjectDisposedException(nameof(ManagedRunLengthStage));
        consumed = written = 0;
        owner.Check(origin);
        while (true)
        {
            if (EodSeen)
            {
                if (consumed < input.Length) throw Failure(owner, "UnsupportedFeature");
                return inputComplete ? ManagedStageStatus.Complete : ManagedStageStatus.NeedInput;
            }
            if (needsRepeatByte)
            {
                if (consumed == input.Length) return NeedInput(owner, inputComplete);
                owner.Work(1, origin);
                repeat = input[consumed++]; needsRepeatByte = false;
            }
            if (remaining > 0)
            {
                if (literal && consumed == input.Length) return NeedInput(owner, inputComplete);
                if (written == output.Length) return ManagedStageStatus.NeedOutput;
                owner.Work(literal ? 2 : 1, origin);
                output[written++] = literal ? input[consumed++] : repeat;
                remaining--;
                continue;
            }
            if (consumed == input.Length) return NeedInput(owner, inputComplete);
            owner.Work(1, origin);
            var length = input[consumed++];
            if (length == 128) { EodSeen = true; continue; }
            literal = length < 128;
            remaining = literal ? length + 1 : 257 - length;
            needsRepeatByte = !literal;
        }
    }

    private ManagedStageStatus NeedInput(ReaderBudget owner, bool inputComplete)
    {
        if (inputComplete) throw Failure(owner, "MalformedInput");
        return ManagedStageStatus.NeedInput;
    }

    private PdfException Failure(ReaderBudget owner, string code)
        => new(code, owner.OperationName, featureId: "PDF-002", sourceOffset: origin);

    public void Dispose()
    {
        var owner = budget;
        budget = null;
        remaining = 0; repeat = 0; needsRepeatByte = false;
        owner?.ReleaseStorage(StorageBytes);
    }
}
