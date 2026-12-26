using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace OpenNetPdf;

// No I/O, callbacks, recursion or retained caller buffers. This one state machine
// serves both drivers; the driver alone accounts acceptance of produced bytes.
internal sealed class ManagedLzwStage : IDisposable
{
    private const int Slots = 4096;
    private const long StorageBytes = 32_768;
    private ReaderBudget? budget;
    private readonly long origin;
    private readonly int earlyChange;
    private ushort[]? prefix, lengths;
    private byte[]? suffix, expansion;
    private uint bits;
    private int bitCount, width = 9, nextFree = 258, previous = -1, pending;
    private bool initialClear;
    internal bool EodSeen { get; private set; }

    internal ManagedLzwStage(ReaderBudget budget, long origin, int earlyChange = 1)
    {
        if (earlyChange is not (0 or 1)) throw new ArgumentOutOfRangeException(nameof(earlyChange));
        budget.Check(origin);
        budget.Storage(StorageBytes, origin);
        try
        {
            // Actual zero initialization of all four arrays is work too.
            budget.Work(24_576, origin);
            prefix = new ushort[Slots]; suffix = new byte[Slots];
            lengths = new ushort[Slots]; expansion = new byte[Slots];
            for (var i = 0; i < 256; i++)
            {
                budget.Work(1, origin); suffix[i] = (byte)i; lengths[i] = 1;
            }
            this.budget = budget; this.origin = origin; this.earlyChange = earlyChange;
        }
        catch
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(prefix.AsSpan()));
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(lengths.AsSpan()));
            CryptographicOperations.ZeroMemory(suffix.AsSpan()); CryptographicOperations.ZeroMemory(expansion.AsSpan());
            prefix = lengths = null; suffix = expansion = null;
            budget.ReleaseStorage(StorageBytes);
            throw;
        }
    }

    // inputComplete means no upstream byte remains after this span. EOD alone
    // is insufficient for Complete: final padding and upstream extent must pass.
    internal ManagedStageStatus Step(ReadOnlySpan<byte> input, Span<byte> output,
        bool inputComplete, out int consumed, out int written)
    {
        var owner = budget ?? throw new ObjectDisposedException(nameof(ManagedLzwStage));
        consumed = written = 0;
        owner.Check(origin);
        while (true)
        {
            while (pending > 0)
            {
                if (written == output.Length) return ManagedStageStatus.NeedOutput;
                owner.Work(1, origin);
                output[written++] = expansion![--pending];
            }
            if (EodSeen)
            {
                if (consumed < input.Length) throw Failure(owner, "UnsupportedFeature");
                return inputComplete ? ManagedStageStatus.Complete : ManagedStageStatus.NeedInput;
            }
            while (bitCount < width)
            {
                if (consumed == input.Length)
                {
                    if (inputComplete) throw Failure(owner, "MalformedInput");
                    return ManagedStageStatus.NeedInput;
                }
                owner.Work(1, origin);
                bits = (bits << 8) | input[consumed++]; bitCount += 8;
            }
            owner.Work(1, origin);
            bitCount -= width;
            var code = (int)(bits >> bitCount);
            bits &= (1u << bitCount) - 1;
            if (!initialClear)
            {
                if (code != 256) throw Failure(owner, "MalformedInput");
                initialClear = true;
            }
            if (code == 256)
            {
                // Invalidating old slots is constant work, not a full array clear.
                owner.Work(1, origin);
                width = 9; nextFree = 258; previous = -1;
                continue;
            }
            if (code == 257)
            {
                if (bits != 0) throw Failure(owner, "MalformedInput");
                EodSeen = true;
                continue;
            }
            if (nextFree == Slots) throw Failure(owner, "MalformedInput");
            if (previous < 0 && code > 255) throw Failure(owner, "MalformedInput");
            var special = code == nextFree;
            if (code > nextFree || (special && previous < 0)) throw Failure(owner, "MalformedInput");
            Expand(owner, special ? previous : code);
            var first = expansion![pending - 1];
            if (special)
            {
                if (pending == Slots) throw Failure(owner, "MalformedInput");
                for (var i = pending; i > 0; i--)
                {
                    owner.Work(1, origin); expansion[i] = expansion[i - 1];
                }
                owner.Work(1, origin); expansion[0] = first; pending++;
            }
            if (previous >= 0)
            {
                owner.Work(1, origin);
                var sequenceLength = lengths![previous] + 1;
                if (sequenceLength > Slots) throw Failure(owner, "MalformedInput");
                prefix![nextFree] = (ushort)previous;
                suffix![nextFree] = first; lengths[nextFree] = (ushort)sequenceLength;
                nextFree++;
                if (width < 12 && nextFree + earlyChange == (1 << width)) width++;
            }
            previous = code;
        }
    }

    private void Expand(ReaderBudget owner, int code)
    {
        if (code < 0 || code >= nextFree || code is 256 or 257) throw Failure(owner, "MalformedInput");
        var expected = (int)lengths![code];
        if (expected is < 1 or > Slots) throw Failure(owner, "MalformedInput");
        var cursor = code;
        pending = 0;
        while (cursor >= 258)
        {
            owner.Work(1, origin);
            if (cursor >= nextFree || pending >= expected - 1 || lengths[cursor] != expected - pending)
                throw Failure(owner, "MalformedInput");
            expansion![pending++] = suffix![cursor];
            var parent = (int)prefix![cursor];
            // Entries refer only to an earlier defined descriptor; this also
            // rules out cycles without another visited allocation.
            if (parent >= cursor || parent is 256 or 257) throw Failure(owner, "MalformedInput");
            cursor = parent;
        }
        owner.Work(1, origin);
        if (cursor > 255 || pending != expected - 1) throw Failure(owner, "MalformedInput");
        expansion![pending++] = (byte)cursor;
    }

    private PdfException Failure(ReaderBudget owner, string code)
        => new(code, owner.OperationName, featureId: "PDF-002", sourceOffset: origin);

    public void Dispose()
    {
        var owner = budget; budget = null;
        CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(prefix.AsSpan()));
        CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(lengths.AsSpan()));
        CryptographicOperations.ZeroMemory(suffix.AsSpan()); CryptographicOperations.ZeroMemory(expansion.AsSpan());
        prefix = lengths = null; suffix = expansion = null;
        bits = 0; pending = bitCount = 0;
        previous = -1;
        owner?.ReleaseStorage(StorageBytes);
    }
}
