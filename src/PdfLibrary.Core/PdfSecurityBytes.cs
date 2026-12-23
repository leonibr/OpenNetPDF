using System.Security.Cryptography;

namespace PdfLibrary;

// A plaintext window is never a replacement source file. The caller owns its
// exact lexical/codec role and must retire the window with that consumer.
internal sealed class PdfSecurityBytes(byte[] bytes, int length, long storage, ReaderBudget budget) : IDisposable
{
    private byte[]? owned = bytes;
    internal ReadOnlySpan<byte> Span => (owned ?? throw new ObjectDisposedException(nameof(PdfSecurityBytes))).AsSpan(0, Length);
    internal int Length { get; } = length;
    internal byte At(int index) => owned![index];
    public void Dispose()
    {
        if (owned is not { } current) return;
        owned = null;
        CryptographicOperations.ZeroMemory(current);
        budget.ReleaseStorage(storage);
    }
}
