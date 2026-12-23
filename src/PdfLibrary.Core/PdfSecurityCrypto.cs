using System.Security.Cryptography;

namespace PdfLibrary;

internal static class PdfSecurityCrypto
{
    internal static PdfException Failure(ReaderBudget budget, string reason, bool unsupported = false, long? origin = null)
    {
        var error = new PdfException(unsupported ? "UnsupportedFeature" : "CryptographicFailure",
            budget.OperationName, featureId: "PDF-050", sourceOffset: origin);
        error.Data["PdfLibrary.SecurityReason"] = reason;
        return error;
    }

    internal static PdfException Malformed(ReaderBudget budget, long? origin = null)
        => new("MalformedInput", budget.OperationName, featureId: "PDF-050", sourceOffset: origin);

    internal static PdfException Failure(PdfSecurityCryptoBudget budget, string reason,
        bool unsupported = false, long? origin = null)
    {
        var error = new PdfException(unsupported ? "UnsupportedFeature" : "CryptographicFailure",
            budget.OperationName, featureId: "PDF-050", sourceOffset: origin);
        error.Data["PdfLibrary.SecurityReason"] = reason;
        return error;
    }

    internal static PdfException Malformed(PdfSecurityCryptoBudget budget, long? origin = null)
        => new("MalformedInput", budget.OperationName, featureId: "PDF-050", sourceOffset: origin);

    // The protocol caller supplies the actual AES key, IV, mode and extent.
    // Provider objects/temporary key copies are funded and disposed before the
    // allowance is refunded. No provider exception text escapes this boundary.
    internal static void Transform(ReaderBudget budget, ReadOnlySpan<byte> key,
        ReadOnlySpan<byte> input, ReadOnlySpan<byte> iv, Span<byte> output,
        bool encrypt, bool ecb = false, long? origin = null, bool admitDecrypted = true)
    {
        if (input.Length == 0 || input.Length % 16 != 0 || output.Length < input.Length ||
            key.Length is not (16 or 32) || (!ecb && iv.Length != 16))
            throw Malformed(budget, origin);
        if (!encrypt && admitDecrypted) budget.SecurityDecrypted(input.Length, origin);
        budget.Storage(128, origin);
        try { Transform(new PdfSecurityCryptoBudget(budget), key, input, iv, output, encrypt, ecb, origin); }
        finally { budget.ReleaseStorage(128); }
    }

    internal static void Transform(PdfSecurityCryptoBudget budget, ReadOnlySpan<byte> key,
        ReadOnlySpan<byte> input, ReadOnlySpan<byte> iv, Span<byte> output,
        bool encrypt, bool ecb = false, long? origin = null)
    {
        if (input.Length == 0 || input.Length % 16 != 0 || output.Length < input.Length ||
            key.Length is not (16 or 32) || (!ecb && iv.Length != 16))
            throw Malformed(budget, origin);
        const long providerStorage = 6400;
        budget.Storage(providerStorage, origin);
        byte[]? keyCopy = null, ivCopy = null, blockInput = null, blockOutput = null, final = null;
        Aes? aes = null; ICryptoTransform? transform = null;
        Exception? primary = null;
        try
        {
            Charge(budget, 2064, origin);
            blockInput = new byte[1024]; blockOutput = new byte[1040];
            budget.Work(key.Length + iv.Length, origin); keyCopy = key.ToArray();
            aes = Aes.Create();
            aes.Key = keyCopy;
            aes.Padding = PaddingMode.None;
            aes.Mode = ecb ? CipherMode.ECB : CipherMode.CBC;
            if (!ecb) { ivCopy = iv.ToArray(); aes.IV = ivCopy; }
            budget.Check(origin);
            transform = encrypt ? aes.CreateEncryptor() : aes.CreateDecryptor();
            var written = 0;
            for (var at = 0; at < input.Length; at += 1024)
            {
                var count = Math.Min(1024, input.Length - at);
                budget.Work(count, origin); input.Slice(at, count).CopyTo(blockInput);
                Charge(budget, count, origin);
                budget.Check(origin);
                var produced = transform.TransformBlock(blockInput, 0, count, blockOutput, 0);
                budget.Check(origin);
                if (produced < 0 || produced > blockOutput.Length || produced > output.Length - written)
                    throw Failure(budget, "CryptographicFailure", origin: origin);
                Charge(budget, produced, origin); blockOutput.AsSpan(0, produced).CopyTo(output[written..]); written += produced;
            }
            budget.Check(origin); final = transform.TransformFinalBlock(System.Array.Empty<byte>(), 0, 0); budget.Check(origin);
            if (final.Length > output.Length - written) throw Failure(budget, "CryptographicFailure", origin: origin);
            Charge(budget, final.Length, origin); final.AsSpan().CopyTo(output[written..]); written += final.Length;
            budget.Check(origin);
            if (written != input.Length) throw Failure(budget, "CryptographicFailure", origin: origin);
        }
        catch (PlatformNotSupportedException) { primary = Failure(budget, "CryptoProviderUnavailable", true, origin); throw primary; }
        catch (CryptographicException) { primary = Failure(budget, "CryptographicFailure", origin: origin); throw primary; }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? cleanup = null;
            try
            {
                DisposeProvider(transform, budget, primary, ref cleanup, origin); transform = null;
                DisposeProvider(aes, budget, primary, ref cleanup, origin); aes = null;
            }
            finally
            {
                if (keyCopy is not null) CryptographicOperations.ZeroMemory(keyCopy);
                if (ivCopy is not null) CryptographicOperations.ZeroMemory(ivCopy);
                if (blockInput is not null) CryptographicOperations.ZeroMemory(blockInput);
                if (blockOutput is not null) CryptographicOperations.ZeroMemory(blockOutput);
                if (final is not null) CryptographicOperations.ZeroMemory(final);
                try { budget.ReleaseStorage(providerStorage); }
                catch when (primary is not null || cleanup is not null) { MarkCleanup(primary ?? cleanup!); }
            }
            if (cleanup is not null) throw cleanup;
        }
    }

    internal static void DisposeProvider(IDisposable? provider, ReaderBudget budget, Exception? primary,
        ref Exception? cleanup, long? origin)
    {
        try { provider?.Dispose(); }
        catch (Exception error)
        {
            if (primary is not null) MarkCleanup(primary);
            else if (cleanup is not null) MarkCleanup(cleanup);
            else cleanup = Failure(budget, error is PlatformNotSupportedException ? "CryptoProviderUnavailable" : "CryptographicFailure",
                error is PlatformNotSupportedException, origin);
        }
    }
    private static void MarkCleanup(Exception error)
    { try { error.Data["PdfLibrary.CleanupFailed"] = true; } catch (Exception) { } }

    internal static void DisposeProvider(IDisposable? provider, PdfSecurityCryptoBudget budget,
        Exception? primary, ref Exception? cleanup, long? origin)
    {
        try { provider?.Dispose(); }
        catch (Exception error)
        {
            if (primary is not null) MarkCleanup(primary);
            else if (cleanup is not null) MarkCleanup(cleanup);
            else cleanup = Failure(budget, error is PlatformNotSupportedException ? "CryptoProviderUnavailable" : "CryptographicFailure",
                error is PlatformNotSupportedException, origin);
        }
    }

    internal static void Charge(PdfSecurityCryptoBudget budget, long count, long? origin = null)
    {
        while (count > 0)
        {
            var part = Math.Min(1024, count);
            budget.Work(part, origin); count -= part;
        }
    }

    internal static void Charge(ReaderBudget budget, long count, long? origin = null)
    {
        while (count > 0)
        {
            var part = Math.Min(1024, count);
            budget.Work(part, origin); count -= part;
        }
    }
}
