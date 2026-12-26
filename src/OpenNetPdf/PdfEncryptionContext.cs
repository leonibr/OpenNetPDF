using System.Buffers.Binary;
using System.Security.Cryptography;

namespace OpenNetPdf;

// Operation-local output secrets. No source-reader key or caller backing memory
// is retained. Prepare caller credentials before acquiring destination ownership;
// generate the descriptor only after the save's permission/profile admission.
internal sealed class PdfEncryptionContext : IDisposable
{
    private readonly EncryptionSettings limits;
    private readonly PdfSecurityWork parent;
    private readonly string operation;
    private readonly PdfSecurityCryptoBudget crypto;
    private readonly PdfSecurityWork accounting;
    private PdfSecurityPreparedPassword? user, owner;
    private byte[] key = [], userRecord = [], ownerRecord = [], userKey = [], ownerKey = [], permissions = [], identifier = [];
    private long storage, work, randomBytes, encryptedBytes, stringCount, streamCount;
    private bool disposed, generated;
    // Only the private pre-optimization layout census may request hypothetical
    // extents. It performs no cipher admission or output and restores this flag.
    internal bool LinearizationBaselineCounting { get; set; }
    private const long ContextStorage = 4096;
    internal bool OwnerWasGenerated { get; private set; }
    internal bool EmptyUserPassword => user is { } prepared && prepared.Bytes.IsEmpty;
    internal PdfSecurityCryptoBudget Crypto => crypto;
    internal ReadOnlySpan<byte> FileKey => generated && !disposed ? key : throw new InvalidOperationException("Output key is unavailable.");
    internal ReadOnlySpan<byte> UserRecord => generated && !disposed ? userRecord : throw new InvalidOperationException("Output descriptor is unavailable.");
    internal ReadOnlySpan<byte> OwnerRecord => generated && !disposed ? ownerRecord : throw new InvalidOperationException("Output descriptor is unavailable.");
    internal ReadOnlySpan<byte> UserKey => generated && !disposed ? userKey : throw new InvalidOperationException("Output descriptor is unavailable.");
    internal ReadOnlySpan<byte> OwnerKey => generated && !disposed ? ownerKey : throw new InvalidOperationException("Output descriptor is unavailable.");
    internal ReadOnlySpan<byte> Permissions => generated && !disposed ? permissions : throw new InvalidOperationException("Output descriptor is unavailable.");
    internal ReadOnlySpan<byte> Identifier => generated && !disposed ? identifier : throw new InvalidOperationException("Output descriptor is unavailable.");

    private PdfEncryptionContext(EncryptionSettings limits, PdfSecurityWork parent, string operation)
    {
        this.limits = limits; this.parent = parent; this.operation = operation;
        // The factory reserves this extent before allocating this context, its
        // delegates, adapter and fixed protocol arrays. Wiping is prepaid too.
        storage = ContextStorage;
        accounting = new(Work, Reserve, Release, Check, Limit);
        crypto = new(accounting, operation, limits.PasswordHashRounds);
        key = new byte[32]; userRecord = new byte[48]; ownerRecord = new byte[48];
        userKey = new byte[32]; ownerKey = new byte[32]; permissions = new byte[16]; identifier = new byte[16];
    }

    internal static PdfEncryptionContext Prepare(PdfEncryptionOptions options, EncryptionSettings limits,
        PdfSecurityWork parent, string operation)
    {
        if (ContextStorage > limits.Storage) throw parent.Limit("MaxEncryptionAccountedStorageBytes");
        if (1024 > limits.Work) throw parent.Limit("MaxEncryptionWork");
        parent.Check(); parent.Work(1024); parent.Reserve(ContextStorage);
        PdfEncryptionContext? context = null;
        try
        {
            context = new(limits, parent, operation); context.work = 1024;
            context.user = PdfSecurityPassword.Prepare(options.UserPassword!.Value.Span, limits.PasswordCodeUnits, context.accounting);
            if (context.user.Bytes.IsEmpty && !limits.AllowEmptyUserPassword)
                throw new ArgumentException("An empty prepared user credential requires explicit opt-in.", "options");
            if (options.OwnerPassword is { } supplied)
            {
                context.owner = PdfSecurityPassword.Prepare(supplied.Span, limits.PasswordCodeUnits, context.accounting);
                if (context.owner.Bytes.IsEmpty || context.EqualCredentials())
                    throw new ArgumentException("Owner and user credentials must prepare to distinct values, with a nonempty owner credential.", "options");
            }
            return context;
        }
        catch
        {
            if (context is not null) context.Dispose(); else parent.Release(ContextStorage);
            throw;
        }
    }

    private bool EqualCredentials()
    {
        var first = user!.Bytes; var second = owner!.Bytes;
        Work(Math.Max(first.Length, second.Length));
        return first.Length == second.Length && CryptographicOperations.FixedTimeEquals(first, second);
    }

    internal void GenerateDescriptor(int rawPermissions)
    {
        Check();
        if (generated) throw new InvalidOperationException("An output descriptor was already generated.");
        Span<byte> entropy = stackalloc byte[32];
        Span<char> characters = stackalloc char[64];
        Span<byte> salts = stackalloc byte[16];
        Span<byte> hash = stackalloc byte[32];
        Span<byte> clearPermissions = stackalloc byte[16];
        Span<byte> zeroIv = stackalloc byte[16]; zeroIv.Clear();
        try
        {
            if (owner is null)
            {
                OwnerWasGenerated = true;
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    Random(entropy);
                    const string hex = "0123456789abcdef";
                    Work(64);
                    for (int i = 0; i < entropy.Length; i++)
                    { characters[2 * i] = hex[entropy[i] >> 4]; characters[2 * i + 1] = hex[entropy[i] & 15]; }
                    owner = PdfSecurityPassword.Prepare(characters, 64, accounting);
                    if (!EqualCredentials()) break;
                    owner.Dispose(); owner = null;
                }
                if (owner is null) throw PdfSecurityCrypto.Failure(crypto, "CryptographicFailure");
            }
            Random(key); Random(salts);
            salts.CopyTo(userRecord.AsSpan(32));
            PdfSecurityPasswordAuthentication.Hash(crypto, 6, user!.Bytes, salts[..8], default, userRecord.AsSpan(0, 32));
            PdfSecurityPasswordAuthentication.Hash(crypto, 6, user.Bytes, salts[8..], default, hash);
            PdfSecurityCrypto.Transform(crypto, hash, key, zeroIv, userKey, true);
            Random(salts); salts.CopyTo(ownerRecord.AsSpan(32));
            PdfSecurityPasswordAuthentication.Hash(crypto, 6, owner.Bytes, salts[..8], userRecord, ownerRecord.AsSpan(0, 32));
            PdfSecurityPasswordAuthentication.Hash(crypto, 6, owner.Bytes, salts[8..], userRecord, hash);
            PdfSecurityCrypto.Transform(crypto, hash, key, zeroIv, ownerKey, true);
            BinaryPrimitives.WriteInt32LittleEndian(clearPermissions, rawPermissions);
            clearPermissions.Slice(4, 4).Fill(255);
            clearPermissions[8] = (byte)'T'; clearPermissions[9] = (byte)'a';
            clearPermissions[10] = (byte)'d'; clearPermissions[11] = (byte)'b';
            Random(clearPermissions[12..]);
            PdfSecurityCrypto.Transform(crypto, key, clearPermissions, default, permissions, true, ecb: true);
            Random(identifier); generated = true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(entropy);
            System.Runtime.InteropServices.MemoryMarshal.AsBytes(characters).Clear();
            CryptographicOperations.ZeroMemory(salts); CryptographicOperations.ZeroMemory(hash);
            CryptographicOperations.ZeroMemory(clearPermissions); CryptographicOperations.ZeroMemory(zeroIv);
        }
    }

    internal void Random(Span<byte> destination)
    {
        Work(checked(2L * destination.Length));
        if (destination.Length > limits.RandomBytes - randomBytes) throw Limit("MaxRandomBytes");
        randomBytes += destination.Length;
        try { Check(); RandomNumberGenerator.Fill(destination); Check(); }
        catch (PlatformNotSupportedException) { throw PdfSecurityCrypto.Failure(crypto, "CryptoProviderUnavailable", true); }
        catch (CryptographicException) { throw PdfSecurityCrypto.Failure(crypto, "CryptographicFailure"); }
    }

    internal void Check() { ObjectDisposedException.ThrowIf(disposed, this); parent.Check(); }
    internal PdfException Limit(string name) => new("ResourceLimitExceeded", operation, name, "PDF-080");
    internal void Work(long amount)
    {
        if (amount < 0) throw new InvalidOperationException("Invalid encryption work extent.");
        if (amount > limits.Work - work) throw Limit("MaxEncryptionWork");
        work += amount;
        while (amount != 0) { long count = Math.Min(1024, amount); parent.Work(count); amount -= count; }
    }
    internal void Reserve(long amount)
    {
        if (amount < 0) throw new InvalidOperationException("Invalid encryption storage extent.");
        if (amount > limits.Storage - storage) throw Limit("MaxEncryptionAccountedStorageBytes");
        parent.Reserve(amount); storage += amount;
    }
    internal void Release(long amount)
    {
        if (amount < 0 || amount > storage) throw new InvalidOperationException("Invalid encryption storage release.");
        storage -= amount; parent.Release(amount);
    }
    internal static long CiphertextLength(long plaintextLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(plaintextLength);
        return checked(16 + checked(16 * checked(plaintextLength / 16 + 1)));
    }
    internal long AdmitValue(long plaintextLength, bool stream)
    {
        if (LinearizationBaselineCounting) throw new InvalidOperationException("A layout baseline cannot admit a cipher value.");
        long length = MeasureValue(plaintextLength, stream);
        if (stringCount + streamCount >= limits.Values) throw Limit("MaxEncryptedValues");
        if (length > (stream ? limits.StreamBytes : limits.StringBytes))
            throw Limit(stream ? "MaxEncryptedStreamBytes" : "MaxEncryptedStringBytes");
        if (length > limits.Bytes - encryptedBytes) throw Limit("MaxEncryptedBytes");
        if (stream) streamCount++; else stringCount++;
        encryptedBytes += length; return length;
    }

    internal long MeasureValue(long plaintextLength, bool stream)
    {
        Check();
        long length;
        try { length = CiphertextLength(plaintextLength); }
        catch (OverflowException)
        {
            if (LinearizationBaselineCounting)
            {
                var failure = new PdfException("UnsupportedFeature", operation, featureId: "PDF-061");
                failure.Data["PdfLibrary.LinearizationReason"] = "I54-offset-profile";
                throw failure;
            }
            throw Limit(stream ? "MaxEncryptedStreamBytes" : "MaxEncryptedStringBytes");
        }
        if (LinearizationBaselineCounting) return length;
        if (length > (stream ? limits.StreamBytes : limits.StringBytes))
            throw Limit(stream ? "MaxEncryptedStreamBytes" : "MaxEncryptedStringBytes");
        return length;
    }

    internal PdfEncryptedSaveInfo Report(int rawPermissions, bool encryptedOrigin, bool explicitPermissions,
        PdfSecurityPermissions declared, PdfSecurityPermissions effective,
        PdfSecurityPermissions inputDeclared, PdfSecurityPermissions inputEffective)
    {
        Check(); Reserve(512); Work(64);
        return new(rawPermissions, encryptedOrigin, OwnerWasGenerated, EmptyUserPassword,
            explicitPermissions, declared, effective, inputDeclared, inputEffective,
            stringCount, streamCount, encryptedBytes, randomBytes);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        try { user?.Dispose(); }
        finally
        {
            user = null;
            try { owner?.Dispose(); }
            finally
            {
                owner = null;
                CryptographicOperations.ZeroMemory(key); CryptographicOperations.ZeroMemory(userRecord);
                CryptographicOperations.ZeroMemory(ownerRecord); CryptographicOperations.ZeroMemory(userKey);
                CryptographicOperations.ZeroMemory(ownerKey); CryptographicOperations.ZeroMemory(permissions);
                CryptographicOperations.ZeroMemory(identifier);
                key = userRecord = ownerRecord = userKey = ownerKey = permissions = identifier = [];
                long remaining = storage; storage = 0; parent.Release(remaining);
            }
        }
    }
}
