namespace PdfLibrary;

internal sealed partial class ReaderBudget
{
    internal PdfSecurityContext? Security { get; private set; }
    internal PdfSecurityOpening? SecurityOpening { get; private set; }
    private long securityStorage;
    private long operationDecryptedBytes, lifetimeDecryptedBytes;
    internal long? SecurityDictionaryStart, SecurityDictionaryEnd;
    internal PdfSecurityStreamWindow? SecurityWindow;
    internal bool SecurityPlaintextCleanup=>Security is not null||SecurityDictionaryStart is not null;
    private SecurityPlaintext? securityPlaintext;
    private sealed record SecurityPlaintext(byte[] Bytes, SecurityPlaintext? Next);
    internal void OwnSecurityPlaintext(byte[] owned) => securityPlaintext = new(owned, securityPlaintext);
    internal void RetireSecurityPlaintext()
    {
        while (SecurityWindow is { } window)
        {
            SecurityWindow = window.Previous;
            window.Dispose();
        }
        while (securityPlaintext is { } current)
        {
            securityPlaintext = current.Next;
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(current.Bytes);
        }
    }
    private long? SecurityOrigin(long? offset)
    {
        if (offset is not { } position) return null;
        for (var window = SecurityWindow; window is not null; window = window.Previous)
            if (window.TryRead(position, out _)) return window.Start;
        return offset;
    }
    internal void SecurityEncodedOffset(long offset)
    {
        if (SecurityDictionaryStart is { } start && SecurityDictionaryEnd is { } end && (offset < start || offset >= end))
            throw Limit("MaxEncryptionDictionaryBytes", start);
    }

    internal void AttachSecurityOpening(PdfSecurityOpening opening)
    {
        opening.Attach(this);
        SecurityOpening = opening;
    }
    internal void PublishSecurity(PdfSecurityContext context, long retainedStorage)
    {
        if (Security is not null) throw new InvalidOperationException("Security context is already published.");
        Security = context; securityStorage = retainedStorage;
        SecurityOpening?.Dispose(); SecurityOpening = null;
    }
    internal void CompleteUnencryptedSecurity()
    { SecurityOpening?.Dispose(); SecurityOpening = null; }
    internal void SecurityDecrypted(long count, long? origin)
    {
        Check(origin);
        if (count > Limits.MaxDecryptedBytesPerOperation - operationDecryptedBytes)
            throw Limit("MaxDecryptedBytesPerOperation", origin);
        if (count > Limits.MaxLifetimeDecryptedBytes - lifetimeDecryptedBytes)
            throw Limit("MaxLifetimeDecryptedBytes", origin);
        operationDecryptedBytes += count; lifetimeDecryptedBytes += count;
    }
    internal void ClearSecurity()
    {
        RetireSecurityPlaintext();
        SecurityOpening?.Dispose(); SecurityOpening = null;
        Security?.Dispose(); Security = null; securityStorage = 0;
    }
}
