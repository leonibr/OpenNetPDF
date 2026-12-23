using System.Security.Cryptography;
using System.Text;

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private bool securityBootstrap;
    private bool securityObjectPending;
    private long securityObjectOrigin;
    private bool securitySyntaxOnly = true;
    private int securityOrdinaryValueDepth;
    private bool SecurityAlreadyPlainText => budget.Security is not null && !securitySyntaxOnly
        && !securityBootstrap && securityOrdinaryValueDepth == 0;

    private Value DecryptSecurityValue(Value value, int depth, long origin)
    {
        budget.Work(1, origin);
        if (depth > budget.Limits.MaxDirectNesting) throw budget.Limit("MaxDirectNesting", origin);
        if (value is Text text)
        {
            if(budget.Security!.Info.StringFilter=="Identity")
            {budget.Storage(64,origin);budget.OwnSecurityPlaintext(text.RawBytes);return value;}
            budget.Storage(64, origin);
            return text with { SecurityOwner = this, SecurityOrigin = origin };
        }
        if (value is Array array)
        {
            budget.Storage(checked(128L + 32L * array.Items.Count), origin);
            var items = new List<Value>(array.Items.Count);
            foreach (var item in array.Items) items.Add(DecryptSecurityValue(item, depth + 1, origin));
            return new Array(items);
        }
        if (value is Dictionary dictionary)
        {
            if (TryGet(dictionary, "Type", out var type) && type is Name name && Matches(name.Bytes, "XRef")) return value;
            var signature = type is Name signatureType && Matches(signatureType.Bytes, "Sig");
            budget.Storage(checked(128L + 96L * dictionary.Items.Count), origin);
            var items = new SortedDictionary<byte[], Value>(dictionary.Items.Comparer);
            foreach (var pair in dictionary.Items)
            {
                budget.Work(1, origin);
                items.Add(pair.Key, signature && Matches(pair.Key, "Contents") && pair.Value is Text contents ? contents with { SignatureContentsRole = true }
                    : DecryptSecurityValue(pair.Value, depth + 1, origin));
            }
            return new Dictionary(items) { EscapedKeys = dictionary.EscapedKeys };
        }
        return value;
    }

    private byte[] DecryptSecurityText(byte[] ciphertext, long origin)
    {
        using var plain = budget.Security!.Decrypt(ciphertext, origin);
        budget.Storage(checked(96L + plain.Length), origin);
        PdfSecurityCrypto.Charge(budget, plain.Length, origin);
        var owned = new byte[plain.Length];
        try
        {
            for (var at = 0; at < owned.Length; at += 1024)
            {
                var length = Math.Min(1024, owned.Length - at);
                budget.Work(length, origin);
                plain.Span.Slice(at, length).CopyTo(owned.AsSpan(at, length));
            }
            budget.Check(origin);
            budget.OwnSecurityPlaintext(owned);
            return owned;
        }
        catch { CryptographicOperations.ZeroMemory(owned); throw; }
    }

    private void ClearSecurityPlainValues()
    {
        budget.RetireSecurityPlaintext();
        securityStreamHeaders=null;securityEmbeddedFiles=null;directSecurityDescriptors=null;
    }

    private void RefuseUnkeyedSecurityEnvelope(Dictionary trailer)
    {
        if(budget.Security is null&&TryGet(trailer,"Encrypt",out var value)&&value is not Null)
            throw SecurityUnsupported(budget.OperationName.StartsWith("SaveRevision",StringComparison.Ordinal)
                ?"EncryptedRevisionOutputUnavailable":"EncryptedInspectionUnavailable");
    }

    // Kept separate from the xref-envelope acquisition: xref streams, trailer
    // identifiers and the Encrypt dictionary are never decrypted strings.
    private async ValueTask BootstrapSecurity(Dictionary trailer, bool asynchronous,long trailerOrigin)
    {
        if (!TryGet(trailer, "Encrypt", out var raw) || raw is Null)
        {
            if (budget.Security is not null) throw SecurityUnsupported("SecurityContextRevisionChange");
            budget.CompleteUnencryptedSecurity(); securitySyntaxOnly = false; return;
        }
        if (Recovery is not null || budget.OperationName is "OpenRecovered" or "OpenRecoveredAsync")
            throw SecurityUnsupported("EncryptedRecoveryUnavailable");
        Reference? reference=raw as Reference;Entry entry=default;long origin=trailerOrigin;
        if(reference is not null)
        {
            if(!RevisionEntry(reference.Object,asynchronous,out entry)||!entry.InUse||entry.Generation!=reference.Generation)
                throw PdfSecurityCrypto.Malformed(budget);
            origin=entry.Offset;
        }
        else if(raw is not Dictionary)throw PdfSecurityCrypto.Malformed(budget,trailerOrigin);
        if (!TryGet(trailer, "ID", out var identifier) || identifier is Null) throw PdfSecurityCrypto.Malformed(budget, origin);
        ValidateRevisionIdentifier(identifier);
        var catalogReference=RequiredReference(trailer,"Root");
        if(!RevisionEntry(catalogReference.Object,asynchronous,out var catalogEntry)||catalogEntry.Generation!=catalogReference.Generation)
            throw PdfSecurityCrypto.Malformed(budget);
        if(catalogEntry.Kind==EntryKind.Compressed)throw PdfSecurityCrypto.Malformed(budget);
        if (budget.Security is { } existing)
        {
            if (existing.EncryptionObject != reference?.Object || existing.EncryptionGeneration != reference?.Generation)
                throw SecurityUnsupported("SecurityContextRevisionChange", origin);
        }
        securityBootstrap = true;
        securityDictionaryGraphBytes=0;
        Dictionary? dictionary = null;
        try
        {
            if(reference is null)
            {dictionary=(Dictionary)raw;securityDictionaryGraphBytes=DirectSecuritySize(dictionary);}
            else dictionary = await ReadRawSecurityDictionary(reference, entry, budget.Length, asynchronous).ConfigureAwait(false);
            dictionary=await NormalizeSecurityDescriptor(dictionary,asynchronous,origin).ConfigureAwait(false);
            AdmitSecurityDictionary(dictionary, reference, origin);
            securitySyntaxOnly = false;
        }
        finally
        {
            securityBootstrap = false;
            budget.SecurityDictionaryStart = budget.SecurityDictionaryEnd = null;
            // Bootstrap is deliberately outside the ordinary resolved-object
            // cache: no cached COS value may outlive these credential bytes.
            if (dictionary is not null) ClearRawSecurityDictionary(dictionary);
            ClearSecurityDescriptorObjects();
        }
    }

    private PdfException SecurityUnsupported(string reason, long? origin = null)
    {
        var error = new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-050", sourceOffset: origin);
        error.Data["PdfLibrary.SecurityReason"] = reason; return error;
    }

    private void AdmitSecurityDictionary(Dictionary dictionary, Reference? reference, long origin)
    {
        var count = 0L;
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, origin); count = checked(count + pair.Key.Length + 32);
            if (pair.Value is Text text) count = checked(count + text.Bytes.Length);
            if (count > budget.Limits.MaxEncryptionDictionaryBytes) throw budget.Limit("MaxEncryptionDictionaryBytes", origin);
        }
        foreach (var pair in dictionary.Items)
        {
            budget.Work(1, origin);
            if(pair.Value is Null)continue;
            if (Matches(pair.Key, "Filter") || Matches(pair.Key, "V") || Matches(pair.Key, "Length") ||
                Matches(pair.Key, "R") || Matches(pair.Key, "O") || Matches(pair.Key, "U") ||
                Matches(pair.Key, "OE") || Matches(pair.Key, "UE") || Matches(pair.Key, "Perms") ||
                Matches(pair.Key, "P") || Matches(pair.Key, "EncryptMetadata") || Matches(pair.Key, "CF") ||
                Matches(pair.Key, "StmF") || Matches(pair.Key, "StrF") || Matches(pair.Key, "EFF")) continue;
            throw SecurityUnsupported("SecurityDictionaryProfile", origin);
        }
        var filter = DirectName(dictionary, "Filter");
        if (!Matches(filter.Bytes, "Standard")) throw SecurityUnsupported("SecurityHandlerUnavailable", origin);
        var version = DirectInteger(dictionary, "V"); var revision = DirectInteger(dictionary, "R");
        if(budget.Security is { } previous&&previous.Info.Revision!=revision)
            throw SecurityUnsupported("SecurityContextRevisionChange",origin);
        if (revision is >= 2 and <= 4) throw SecurityUnsupported("LegacySecurityHandlerUnavailable", origin);
        if (revision == 5&&!budget.Limits.AllowRevision5)throw SecurityUnsupported("Revision5Disabled",origin);
        if (version != 5 || revision is not(5 or 6)) throw SecurityUnsupported("SecurityHandlerUnavailable", origin);
        if(TryGet(dictionary,"Length",out var length)&&length is not Null&&DirectInteger(dictionary,"Length")!=256)
            throw SecurityUnsupported("SecurityKeyLengthProfile",origin);
        var permissionInteger = DirectInteger(dictionary, "P");
        // The selected revision uses signed int32 P: reserved bits1–2 are zero,
        // bits7–8 and13–32 are one. Only the other flags grant permissions.
        if (permissionInteger < int.MinValue || permissionInteger >= 0) throw PdfSecurityCrypto.Malformed(budget, origin);
        var permissions = (int)permissionInteger;
        if ((unchecked((uint)permissions) & 0xfffff0c3u) != 0xfffff0c0u)
            throw PdfSecurityCrypto.Malformed(budget, origin);
        var metadata = true;
        if (TryGet(dictionary, "EncryptMetadata", out var metadataValue) && metadataValue is not Null)
            metadata = metadataValue is Boolean boolean ? boolean.IsTrue : throw PdfSecurityCrypto.Malformed(budget, origin);
        var stream = FilterName("StmF"); var str = FilterName("StrF");
        var embedded = TryGet(dictionary, "EFF", out var eff) && eff is not Null
            ? eff as Name ?? throw PdfSecurityCrypto.Malformed(budget, origin) : stream;
        Dictionary filters;
        if(!TryGet(dictionary,"CF",out var rawFilters)||rawFilters is Null)
        {budget.Storage(128,origin);filters=new(new SortedDictionary<byte[],Value>(dictionary.Items.Comparer));}
        else filters=rawFilters as Dictionary??throw PdfSecurityCrypto.Malformed(budget,origin);
        if (filters.Items.Count > budget.Limits.MaxCryptFilters) throw budget.Limit("MaxCryptFilters", origin);
        ValidateSelection(stream);ValidateSelection(str);ValidateSelection(embedded);
        var retained = checked(1536L + filters.Items.Count * 512L);
        budget.Storage(retained, origin);
        var published = false; byte[]? key = null;byte[]? binding=null; var nameStorage = 0L;
        try
        {
            int filterCount=0;
            foreach(var item in filters.Items){budget.Work(1,origin);if(!Matches(item.Key,"Identity")&&item.Value is not Null)filterCount++;}
            var facts = new PdfSecurityCryptFilterInfo[filterCount]; var at = 0;
            foreach (var pair in filters.Items)
            {
                budget.Work(1, origin);
                if (Matches(pair.Key, "Identity")||pair.Value is Null) continue;
                if(revision==5&&!Matches(pair.Key,"StdCF"))throw SecurityUnsupported("SecurityCryptFilterProfile",origin);
                if (pair.Value is not Dictionary cf) throw PdfSecurityCrypto.Malformed(budget, origin);
                foreach (var item in cf.Items)
                {
                    budget.Work(1, origin);
                    if(item.Value is Null)continue;
                    if (!Matches(item.Key, "CFM") && !Matches(item.Key, "Length") && !Matches(item.Key, "AuthEvent")&&!Matches(item.Key,"Type"))
                        throw SecurityUnsupported("SecurityCryptFilterProfile", origin);
                }
                if(TryGet(cf,"Type",out var type)&&type is not Null&&(type is not Name typeName||!Matches(typeName.Bytes,"CryptFilter")))
                    throw PdfSecurityCrypto.Malformed(budget,origin);
                var method = DirectName(cf, "CFM");
                if (!Matches(method.Bytes, "AESV3")) throw SecurityUnsupported("SecurityCryptFilterUnavailable", origin);
                if (DirectInteger(cf, "Length") != 32) throw SecurityUnsupported("SecurityKeyLengthProfile", origin);
                var auth = TryGet(cf, "AuthEvent", out var authValue) && authValue is not Null
                    ? authValue as Name ?? throw PdfSecurityCrypto.Malformed(budget, origin) : null;
                if (auth is not null && !Matches(auth.Bytes, "DocOpen")&&!Matches(auth.Bytes,"EFOpen")) throw SecurityUnsupported("SecurityAuthenticationEventProfile", origin);
                if(revision==5&&auth is not null&&!Matches(auth.Bytes,"DocOpen"))throw SecurityUnsupported("SecurityAuthenticationEventProfile",origin);
                facts[at++] = new(OwnedName(pair.Key), "AESV3", 32, auth is not null&&Matches(auth.Bytes,"EFOpen")?"EFOpen":"DocOpen");
            }
            var streamName=OwnedName(stream.Bytes);var stringName=OwnedName(str.Bytes);var embeddedName=OwnedName(embedded.Bytes);
            binding=PdfSecurityBinding.Create(budget,(int)revision,permissions,metadata,Bytes("O",48),Bytes("U",48),Bytes("OE",32),Bytes("UE",32),Bytes("Perms",16),
                streamName,stringName,embeddedName,facts,origin);
            if(budget.Security is { } existing)
            {existing.ValidateBinding(binding,origin);return;}
            var opening = budget.SecurityOpening ?? throw SecurityUnsupported("SecurityCredentialContextUnavailable", origin);
            var authenticated = PdfSecurityPasswordAuthentication.Authenticate(budget,(int)revision, opening.Password.Bytes, opening.ExplicitPassword,
                Bytes("O", 48), Bytes("U", 48), Bytes("OE", 32), Bytes("UE", 32), Bytes("Perms", 16), permissions, metadata, origin);
            key = authenticated.Key;
            var declared = new PdfSecurityPermissions(Bit(3), Bit(4), Bit(5), Bit(6), Bit(9), Bit(10), Bit(11), Bit(12));
            var unrestricted = new PdfSecurityPermissions(true, true, true, true, true, true, true, true);
            var effective = new PdfSecurityPermissions(Bit(3), Bit(4), Bit(5), Bit(6), Bit(6) || Bit(9),
                Bit(10), Bit(4) || Bit(11), Bit(3) && Bit(12));
            var info = new PdfSecurityInfo(true, revision==5?"Standard-AESV3-R5":"Standard-AESV3-R6", 5, (int)revision, 256, authenticated.Authentication,
                !opening.ExplicitPassword, permissions, declared,
                authenticated.Authentication == PdfSecurityAuthentication.Owner ? unrestricted : effective,
                metadata, System.Array.AsReadOnly(facts), streamName,stringName,embeddedName, revision==5);
            var context = new PdfSecurityContext(budget, key, info, reference?.Object, reference?.Generation,binding);
            budget.PublishSecurity(context, checked(retained + nameStorage + 64+PdfSecurityBinding.Storage)); key = null;binding=null; published = true;
        }
        finally
        {
            if (key is not null) { CryptographicOperations.ZeroMemory(key); budget.ReleaseStorage(64); }
            if(binding is not null){CryptographicOperations.ZeroMemory(binding);budget.ReleaseStorage(PdfSecurityBinding.Storage);}
            if (!published) budget.ReleaseStorage(retained + nameStorage);
        }
        bool Bit(int position) => (permissions & (1 << (position - 1))) != 0;
        Name FilterName(string name)
        {
            if(TryGet(dictionary,name,out var value)&&value is not Null)return value as Name??throw PdfSecurityCrypto.Malformed(budget,origin);
            budget.Storage(96,origin);return new Name("Identity"u8.ToArray());
        }
        void ValidateSelection(Name name)
        {
            if(revision==5&&!Matches(name.Bytes,"Identity")&&!Matches(name.Bytes,"StdCF"))throw SecurityUnsupported("SecurityCryptFilterProfile",origin);
            if(!Matches(name.Bytes,"Identity")&&(!filters.Items.TryGetValue(name.Bytes,out var value)||value is Null))throw PdfSecurityCrypto.Malformed(budget,origin);
        }
        ReadOnlySpan<byte> Bytes(string name, int length)
        {
            if (SecurityRequired(dictionary, name) is not Text text || text.Bytes.Length != length) throw PdfSecurityCrypto.Malformed(budget, origin);
            return text.Bytes;
        }
        Name DirectName(Dictionary value, string name)
            => SecurityRequired(value, name) as Name ?? throw PdfSecurityCrypto.Malformed(budget, origin);
        long DirectInteger(Dictionary value, string name)
            => SecurityRequired(value, name) is Number { Integer: { } integer } ? integer : throw PdfSecurityCrypto.Malformed(budget, origin);
        Value SecurityRequired(Dictionary value, string name)
            => TryGet(value, name, out var present) && present is not Null ? present : throw PdfSecurityCrypto.Malformed(budget, origin);
        string OwnedName(byte[] bytes)
        {
            count = checked(count + bytes.Length);
            if (count > budget.Limits.MaxEncryptionDictionaryBytes) throw budget.Limit("MaxEncryptionDictionaryBytes", origin);
            var storage = checked(32L + 2L * bytes.Length);
            budget.Storage(storage, origin); nameStorage += storage;
            PdfSecurityCrypto.Charge(budget, bytes.Length, origin);
            return Encoding.Latin1.GetString(bytes);
        }
    }
}
