using System.Buffers.Binary;
using System.Security.Cryptography;

namespace OpenNetPdf;

internal static class PdfSecurityPasswordAuthentication
{
    internal static (byte[] Key, PdfSecurityAuthentication Authentication) Authenticate(
        ReaderBudget budget,int revision, ReadOnlySpan<byte> password, bool explicitPassword,
        ReadOnlySpan<byte> owner, ReadOnlySpan<byte> user, ReadOnlySpan<byte> ownerKey,
        ReadOnlySpan<byte> userKey, ReadOnlySpan<byte> permissions, int rawPermissions,
        bool encryptMetadata, long origin)
    {
        if(revision is not(5 or 6))throw new InvalidOperationException("Unsupported internal password protocol revision.");
        if (password.Length > 127 || owner.Length != 48 || user.Length != 48 ||
            ownerKey.Length != 32 || userKey.Length != 32 || permissions.Length != 16)
            throw PdfSecurityCrypto.Malformed(budget, origin);
        const long storage = 256;
        budget.Work(96,origin); // Prepay fixed initialization/secret retirement, including failure.
        budget.Storage(storage, origin);
        byte[]? key = null;
        var transferred = false;
        Span<byte> hash = stackalloc byte[32];
        Span<byte> decryptedPermissions = stackalloc byte[16];
        Span<byte> zeroIv = stackalloc byte[16]; zeroIv.Clear();
        try
        {
            var role = PdfSecurityAuthentication.None;
            if (explicitPassword)
            {
                Hash(budget,revision, password, owner.Slice(32, 8), user, hash, origin);
                budget.Work(32, origin);
                if (CryptographicOperations.FixedTimeEquals(hash, owner[..32])) role = PdfSecurityAuthentication.Owner;
            }
            if (role == PdfSecurityAuthentication.None)
            {
                Hash(budget,revision, password, user.Slice(32, 8), default, hash, origin);
                budget.Work(32, origin);
                if (CryptographicOperations.FixedTimeEquals(hash, user[..32])) role = PdfSecurityAuthentication.User;
            }
            if (role == PdfSecurityAuthentication.None)
                throw new PdfException(explicitPassword ? "InvalidPassword" : "PasswordRequired",
                    budget.OperationName, featureId: "PDF-050", sourceOffset: origin);

            var ownerRole = role == PdfSecurityAuthentication.Owner;
            Hash(budget,revision, password, (ownerRole ? owner : user).Slice(40, 8),
                ownerRole ? user : default, hash, origin);
            budget.Work(32, origin); key = new byte[32];
            PdfSecurityCrypto.Transform(budget, hash, ownerRole ? ownerKey : userKey, zeroIv, key, false, origin: origin);
            PdfSecurityCrypto.Transform(budget, key, permissions, default, decryptedPermissions, false, ecb: true, origin: origin);
            budget.Work(16, origin);
            var valid = BinaryPrimitives.ReadInt32LittleEndian(decryptedPermissions) == rawPermissions;
            for (var i = 4; i < 8; i++) valid &= decryptedPermissions[i] == 255;
            valid &= decryptedPermissions[8] == (encryptMetadata ? (byte)'T' : (byte)'F');
            valid &= decryptedPermissions[9] == 'a' && decryptedPermissions[10] == 'd' && decryptedPermissions[11] == 'b';
            if (!valid) throw PdfSecurityCrypto.Malformed(budget, origin);
            transferred = true;
            return (key, role);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(hash);
            CryptographicOperations.ZeroMemory(decryptedPermissions);
            if (!transferred && key is not null) CryptographicOperations.ZeroMemory(key);
            // The key's 64-byte array allowance transfers to the caller; the
            // rest of this fixed workspace is retired before publication.
            budget.ReleaseStorage(transferred ? storage - 64 : storage);
        }
    }

    private static void Hash(ReaderBudget budget,int revision, ReadOnlySpan<byte> password,
        ReadOnlySpan<byte> salt, ReadOnlySpan<byte> user, Span<byte> output, long origin)
    {
        budget.Storage(128, origin);
        try { Hash(new PdfSecurityCryptoBudget(budget), revision, password, salt, user, output, origin); }
        finally { budget.ReleaseStorage(128); }
    }

    internal static void Hash(PdfSecurityCryptoBudget budget,int revision, ReadOnlySpan<byte> password,
        ReadOnlySpan<byte> salt, ReadOnlySpan<byte> user, Span<byte> output, long? origin = null)
    {
        if (revision is not (5 or 6) || password.Length > 127 || salt.Length != 8 ||
            user.Length is not (0 or 48) || output.Length < 32)
            throw PdfSecurityCrypto.Malformed(budget, origin);
        if(revision==5)
        {
            // Adobe EL3 algorithms3.2a/3.8–3.13: one SHA-256, with no
            // repeated R6 AES/hash loop and no invented iteration allowance.
            const long providerStorage=2304;
            budget.Storage(providerStorage,origin);
            try
            {
                if(Digest(budget,HashAlgorithmName.SHA256,password,salt,user,output,origin)!=32)
                    throw PdfSecurityCrypto.Failure(budget,"CryptographicFailure",origin:origin);
            }
            finally{budget.ReleaseStorage(providerStorage);}
            return;
        }
        var maximumSequence = checked(password.Length + 64 + user.Length);
        var capacity = checked(maximumSequence * 64);
        var storage = checked(2304L + 2L * capacity);
        budget.Storage(storage, origin);
        byte[]? repeated = null, encrypted = null, state = null, next = null;
        try
        {
            PdfSecurityCrypto.Charge(budget, 2L * capacity + 128, origin);
            repeated = new byte[capacity]; encrypted = new byte[capacity];
            state = new byte[64]; next = new byte[64];
            var stateLength = Digest(budget, HashAlgorithmName.SHA256, password, salt, user, state, origin);
            for (var round = 1; ; round++)
            {
                budget.Work(1, origin);
                if (round > budget.MaxPasswordHashRounds) throw budget.Limit("MaxPasswordHashRounds", origin);
                var unit = password.Length + stateLength + user.Length;
                var length = checked(unit * 64);
                var at = 0;
                for (var repetition = 0; repetition < 64; repetition++)
                {
                    budget.Work(unit, origin);
                    password.CopyTo(repeated.AsSpan(at)); at += password.Length;
                    state.AsSpan(0, stateLength).CopyTo(repeated.AsSpan(at)); at += stateLength;
                    user.CopyTo(repeated.AsSpan(at)); at += user.Length;
                }
                PdfSecurityCrypto.Transform(budget, state.AsSpan(0, 16), repeated.AsSpan(0, length),
                    state.AsSpan(16, 16), encrypted.AsSpan(0, length), true, origin: origin);
                var selector = 0;
                for (var i = 0; i < 16; i++) { budget.Work(1, origin); selector = (selector + encrypted[i]) % 3; }
                var algorithm = selector == 0 ? HashAlgorithmName.SHA256 : selector == 1 ? HashAlgorithmName.SHA384 : HashAlgorithmName.SHA512;
                stateLength = Digest(budget, algorithm, encrypted.AsSpan(0, length), default, default, next, origin);
                CryptographicOperations.ZeroMemory(state);
                (state, next) = (next, state);
                if (round >= 64 && encrypted[length - 1] <= round - 32) break;
            }
            budget.Work(32, origin); state.AsSpan(0, 32).CopyTo(output);
        }
        finally
        {
            if (repeated is not null) CryptographicOperations.ZeroMemory(repeated);
            if (encrypted is not null) CryptographicOperations.ZeroMemory(encrypted);
            if (state is not null) CryptographicOperations.ZeroMemory(state);
            if (next is not null) CryptographicOperations.ZeroMemory(next);
            budget.ReleaseStorage(storage);
        }
    }

    private static int Digest(PdfSecurityCryptoBudget budget, HashAlgorithmName algorithm,
        ReadOnlySpan<byte> first, ReadOnlySpan<byte> second, ReadOnlySpan<byte> third,
        Span<byte> output, long? origin)
    {
        IncrementalHash? hash = null; Exception? primary = null;
        try
        {
            budget.Check(origin);
            hash = IncrementalHash.CreateHash(algorithm);
            Append(hash, budget, first, origin); Append(hash, budget, second, origin); Append(hash, budget, third, origin);
            budget.Check(origin);
            if (!hash.TryGetHashAndReset(output, out var count)) throw PdfSecurityCrypto.Failure(budget, "CryptographicFailure", origin: origin);
            budget.Work(count, origin);
            budget.Check(origin);
            return count;
        }
        catch (PlatformNotSupportedException) { primary = PdfSecurityCrypto.Failure(budget, "CryptoProviderUnavailable", true, origin); throw primary; }
        catch (CryptographicException) { primary = PdfSecurityCrypto.Failure(budget, "CryptographicFailure", origin: origin); throw primary; }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? cleanup = null;
            PdfSecurityCrypto.DisposeProvider(hash, budget, primary, ref cleanup, origin); hash = null;
            if (cleanup is not null) throw cleanup;
        }
    }
    private static void Append(IncrementalHash hash, PdfSecurityCryptoBudget budget, ReadOnlySpan<byte> input, long? origin)
    {
        for (var at = 0; at < input.Length; at += 1024)
        {
            var count = Math.Min(1024, input.Length - at);
            budget.Work(count, origin); hash.AppendData(input.Slice(at, count)); budget.Check(origin);
        }
    }
}
