using System.Security.Cryptography;

namespace PdfLibrary;

// Independently owned copied byte allocations only, never reader windows or borrowed graph data.
// The retained buffer floor remains funded even if an import normalization drops a graph alias.
internal sealed class PdfImportPlaintext
{
    internal sealed class Allocation(byte[] bytes, Allocation? next)
    {
        internal readonly byte[] Bytes = bytes;
        internal Allocation? Next = next;
        internal bool Retired;
    }
    private Allocation? first, last;
    internal bool IsEmpty => first is null;

    internal sealed class Retirement(PdfImportPlaintext owner, Allocation[] retired, long released)
    {
        internal long Apply()
        {
            foreach (var item in retired)
            { CryptographicOperations.ZeroMemory(item.Bytes); item.Retired = true; }
            Allocation? previous = null;
            for (var item = owner.first; item is not null;)
            {
                var next = item.Next;
                if (item.Retired) { if (previous is null) owner.first = next; else previous.Next = next; item.Next = null; }
                else previous = item;
                item = next;
            }
            owner.last = previous;
            return released;
        }
    }

    // All allocations, traversal and wiping work are funded before the graph commit.
    internal Retirement StageRetirement(HashSet<byte[]> live, Action<long> reserve, Action<long> work)
    {
        int count = 0;
        for (var item = first; item is not null; item = item.Next)
        { work(2); if (!live.Contains(item.Bytes)) count++; }
        reserve(checked(128L + ((64L + 8L * count + 7) & ~7L))); work(count);
        var retired = new Allocation[count]; int at = 0; long released = 0;
        for (var item = first; item is not null; item = item.Next)
        {
            work(2); if (live.Contains(item.Bytes)) continue;
            work(item.Bytes.LongLength); retired[at++] = item;
            released = checked(released + 64L + ((64L + item.Bytes.LongLength + 7) & ~7L));
        }
        return new(this, retired, released);
    }

    internal static PdfImportPlaintext? Create(bool encrypted, Action<long> reserve)
    {
        if (!encrypted) return null;
        reserve(128); return new();
    }

    internal void Own(byte[] bytes, Action<long> reserve)
    {
        try
        {
            // Keep the complete byte allocation separately funded from graph ownership:
            // graph rewriting may retire an alias before this final cleanup owner.
            reserve(checked(64L + ((64L + bytes.LongLength + 7) & ~7L)));
            first = new(bytes, first);
            last ??= first;
        }
        catch { CryptographicOperations.ZeroMemory(bytes); throw; }
    }

    internal void Clear()
    {
        while (first is { } allocation)
        {
            first = allocation.Next;
            CryptographicOperations.ZeroMemory(allocation.Bytes);
        }
        last = null;
    }

    internal void Append(PdfImportPlaintext incoming)
    {
        if(incoming.first is null)return;
        incoming.last!.Next=first;first=incoming.first;last??=incoming.last;
        incoming.first=incoming.last=null;
    }
}
