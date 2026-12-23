using System.Security.Cryptography;

namespace PdfLibrary;

internal sealed class PdfSecurityPreparedPassword(byte[] owned,long storage,PdfSecurityWork work):IDisposable
{
    private byte[]? bytes=owned;
    internal ReadOnlySpan<byte> Bytes=>bytes??throw new ObjectDisposedException(nameof(PdfSecurityPreparedPassword));
    internal long Storage=>storage;
    public void Dispose()
    {
        if(bytes is not { } current)return;
        bytes=null;CryptographicOperations.ZeroMemory(current);work.Release(storage);
    }
}
