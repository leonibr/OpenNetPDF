using System.Security.Cryptography;

namespace PdfLibrary;

// One ordinary PDF value, one IV and one CBC state. Returned chunks remain owned
// here until the next call/disposal; async callers must await each actual write.
internal sealed class PdfEncryptionCipher : IDisposable
{
    private const long Storage = 8192;
    private readonly PdfEncryptionContext owner;
    private byte[] input = [], output = [], key = [], iv = [];
    private Aes? aes;
    private ICryptoTransform? transform;
    private long remaining;
    private int pending;
    private bool finished, disposed;
    private PdfEncryptionCipher(PdfEncryptionContext owner, long length) { this.owner = owner; remaining = length; }
    internal ReadOnlyMemory<byte> InitializationVector => !disposed ? iv : throw new ObjectDisposedException(nameof(PdfEncryptionCipher));

    internal static PdfEncryptionCipher Create(PdfEncryptionContext owner, long length, bool stream)
    {
        owner.Check(); owner.MeasureValue(length, stream);
        owner.Work(4608); owner.Reserve(Storage);
        PdfEncryptionCipher? cipher = null;
        try
        {
            cipher = new(owner, length);
            cipher.input = new byte[1040]; cipher.output = new byte[1040];
            cipher.iv = new byte[16]; cipher.key = owner.FileKey.ToArray();
            owner.AdmitValue(length, stream); owner.Random(cipher.iv);
            cipher.aes = Aes.Create(); cipher.aes.Key = cipher.key;
            cipher.aes.IV = cipher.iv; cipher.aes.Mode = CipherMode.CBC; cipher.aes.Padding = PaddingMode.None;
            owner.Check(); cipher.transform = cipher.aes.CreateEncryptor(); owner.Check();
            return cipher;
        }
        catch (Exception error)
        {
            Exception primary = Sanitize(owner, error);
            if (cipher is not null) cipher.Dispose(primary); else owner.Release(Storage);
            if (ReferenceEquals(primary, error)) throw;
            throw primary;
        }
    }

    internal ReadOnlyMemory<byte> Append(ReadOnlySpan<byte> bytes)
    {
        owner.Check(); ObjectDisposedException.ThrowIf(disposed, this);
        if (finished || bytes.Length > 1024 || bytes.Length > remaining)
            throw new InvalidOperationException("Invalid encrypted-value chunk.");
        owner.Work(checked(3L * bytes.Length + 32));
        bytes.CopyTo(input.AsSpan(pending)); pending += bytes.Length; remaining -= bytes.Length;
        int count = pending / 16 * 16;
        if (count == 0) return ReadOnlyMemory<byte>.Empty;
        try
        {
            owner.Check(); int written = transform!.TransformBlock(input, 0, count, output, 0); owner.Check();
            if (written != count) throw PdfSecurityCrypto.Failure(owner.Crypto, "CryptographicFailure");
            int rest = pending - count; input.AsSpan(count, rest).CopyTo(input);
            input.AsSpan(rest, pending - rest).Clear(); pending = rest;
            return output.AsMemory(0, written);
        }
        catch (PlatformNotSupportedException) { throw PdfSecurityCrypto.Failure(owner.Crypto, "CryptoProviderUnavailable", true); }
        catch (CryptographicException) { throw PdfSecurityCrypto.Failure(owner.Crypto, "CryptographicFailure"); }
    }

    internal ReadOnlyMemory<byte> Finish()
    {
        owner.Check(); ObjectDisposedException.ThrowIf(disposed, this);
        if (finished || remaining != 0) throw new InvalidOperationException("Encrypted value has an incomplete extent.");
        owner.Work(64); input.AsSpan(pending, 16 - pending).Fill((byte)(16 - pending));
        byte[]? final = null;
        try
        {
            owner.Check(); int written = transform!.TransformBlock(input, 0, 16, output, 0);
            owner.Check(); final = transform.TransformFinalBlock(Array.Empty<byte>(), 0, 0); owner.Check();
            if (written != 16 || final.Length != 0) throw PdfSecurityCrypto.Failure(owner.Crypto, "CryptographicFailure");
            finished = true; input.AsSpan().Clear(); pending = 0;
            return output.AsMemory(0, written);
        }
        catch (PlatformNotSupportedException) { throw PdfSecurityCrypto.Failure(owner.Crypto, "CryptoProviderUnavailable", true); }
        catch (CryptographicException) { throw PdfSecurityCrypto.Failure(owner.Crypto, "CryptographicFailure"); }
        finally { if (final is not null) CryptographicOperations.ZeroMemory(final); }
    }

    private static Exception Sanitize(PdfEncryptionContext owner, Exception error)
        => error is PlatformNotSupportedException ? PdfSecurityCrypto.Failure(owner.Crypto, "CryptoProviderUnavailable", true)
            : error is CryptographicException ? PdfSecurityCrypto.Failure(owner.Crypto, "CryptographicFailure") : error;

    public void Dispose() => Dispose(null);
    internal void Dispose(Exception? primary)
    {
        if (disposed) return;
        disposed = true; Exception? cleanup = null;
        try
        {
            PdfSecurityCrypto.DisposeProvider(transform, owner.Crypto, primary, ref cleanup, null); transform = null;
            PdfSecurityCrypto.DisposeProvider(aes, owner.Crypto, primary, ref cleanup, null); aes = null;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(input); CryptographicOperations.ZeroMemory(output);
            CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(iv);
            input = output = key = iv = [];
            try { owner.Release(Storage); }
            catch when (primary is not null || cleanup is not null)
            { (primary ?? cleanup!).Data["PdfLibrary.CleanupFailed"] = true; }
        }
        if (cleanup is not null) throw cleanup;
    }
}
