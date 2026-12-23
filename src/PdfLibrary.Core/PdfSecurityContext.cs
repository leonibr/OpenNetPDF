using System.Security.Cryptography;

namespace PdfLibrary;

internal sealed class PdfSecurityContext : IDisposable
{
    private byte[]? key;
    private byte[]? descriptorBinding;
    private readonly ReaderBudget budget;
    internal PdfSecurityInfo Info { get; }
    internal long? EncryptionObject { get; }
    internal int? EncryptionGeneration { get; }

    internal bool FilterDecrypts(ReadOnlySpan<byte> name,bool embedded)
    {
        if(Equal(name,"Identity"))return false;
        foreach(var filter in Info.CryptFilters)
        {
            budget.Work(1);
            if(!Equal(name,filter.Name))continue;
            if(filter.AuthenticationEvent=="EFOpen"&&!embedded
                &&filter.Name!=Info.StreamFilter&&filter.Name!=Info.StringFilter)
                throw Unsupported("SecurityAuthenticationEventRole");
            return true;
        }
        throw PdfSecurityCrypto.Malformed(budget);

        bool Equal(ReadOnlySpan<byte> value,string text)
        {
            budget.Work(1);if(value.Length!=text.Length)return false;
            for(int i=0;i<value.Length;i++){budget.Work(1);if(value[i]!=text[i])return false;}
            return true;
        }
    }
    internal bool DefaultStreamDecrypts=>Info.StreamFilter!="Identity";
    private PdfException Unsupported(string reason)
    {var error=new PdfException("UnsupportedFeature",budget.OperationName,featureId:"PDF-050");error.Data["PdfLibrary.SecurityReason"]=reason;return error;}

    internal void RequireExtract(string operation)
    {
        if (Info.EffectivePermissions.Extract) return;
        var error = new PdfException("PermissionDenied", operation, featureId: "PDF-050");
        error.Data["PdfLibrary.Permission"] = "Extract"; throw error;
    }

    internal void RefuseCopyOrEdit(string operation)
    {
        RequireExtract(operation);
        if (!Info.EffectivePermissions.Assemble && !Info.EffectivePermissions.Modify)
        {
            var denied = new PdfException("PermissionDenied", operation, featureId: "PDF-050");
            denied.Data["PdfLibrary.Permission"] = "AssembleOrModify"; throw denied;
        }
        var error = new PdfException("UnsupportedFeature", operation, featureId: "PDF-050");
        error.Data["PdfLibrary.SecurityReason"] = "EncryptedCopyEditUnavailable"; throw error;
    }

    internal void RequireImport(string operation, bool attachments)
    {
        RequireExtract(operation);
        if (!attachments && !Info.EffectivePermissions.Assemble && !Info.EffectivePermissions.Modify)
        {
            var error = new PdfException("PermissionDenied", operation, featureId: "PDF-050");
            error.Data["PdfLibrary.Permission"] = "AssembleOrModify"; throw error;
        }
    }

    internal void RequireOperation(string operation)
    {
        if (operation is "Render" or "RenderAsync" or "GetSecurityInfo" or "GetSecurityInfoAsync"
            or "GetPageInfo" or "GetVersionInfo" or "GetDocumentInfo") return;
        if (operation is "ImportPages" or "ImportPagesAsync" or "ImportPagesWithNavigation" or "ImportPagesWithNavigationAsync"
            or "ImportAttachments" or "ImportAttachmentsAsync")
        { RequireImport(operation, operation is "ImportAttachments" or "ImportAttachmentsAsync"); return; }
        if (operation.StartsWith("Import", StringComparison.Ordinal) || operation.StartsWith("SaveRevision", StringComparison.Ordinal))
        { RefuseCopyOrEdit(operation); return; }
        // Reader operations that publish source text, decoded assets, attached
        // files or form data all consume cooperative extraction permission.
        RequireExtract(operation);
    }

    // The caller has reserved the complete persistent context/snapshot floor.
    internal PdfSecurityContext(ReaderBudget budget, byte[] ownedKey, PdfSecurityInfo info,
        long? encryptionObject, int? encryptionGeneration,byte[] ownedBinding)
    {
        this.budget = budget; key = ownedKey; Info = info;
        EncryptionObject = encryptionObject; EncryptionGeneration = encryptionGeneration;
        descriptorBinding=ownedBinding;
    }

    internal void ValidateBinding(ReadOnlySpan<byte> candidate,long origin)
    {
        budget.Work(32,origin);
        if(descriptorBinding is null||!CryptographicOperations.FixedTimeEquals(descriptorBinding,candidate))
            throw Unsupported("SecurityContextRevisionChange");
    }

    internal PdfSecurityBytes Decrypt(ReadOnlySpan<byte> ciphertext, long? origin = null)
    {
        var actualKey = key ?? throw new ObjectDisposedException(nameof(PdfSecurityContext));
        if (ciphertext.Length < 32 || (ciphertext.Length - 16) % 16 != 0)
            throw PdfSecurityCrypto.Malformed(budget, origin);
        var length = ciphertext.Length - 16;
        budget.SecurityDecrypted(length, origin);
        var storage = checked(96L + length);
        budget.Storage(storage, origin);
        byte[]? plain = null;
        var transferred = false;
        try
        {
            PdfSecurityCrypto.Charge(budget, length, origin);
            plain = new byte[length];
            PdfSecurityCrypto.Transform(budget, actualKey, ciphertext[16..], ciphertext[..16], plain, false, origin: origin, admitDecrypted: false);
            var padding = plain[^1];
            var invalid = padding is < 1 or > 16 ? 1 : 0;
            for (var i = 1; i <= 16; i++)
            {
                budget.Work(1, origin);
                if (i <= padding) invalid |= plain[length - i] ^ padding;
            }
            if (invalid != 0) throw PdfSecurityCrypto.Malformed(budget, origin);
            var publishedLength = length - padding;
            var result = new PdfSecurityBytes(plain, publishedLength, storage, budget);
            plain = null; transferred = true;
            return result;
        }
        finally
        {
            if (plain is not null) CryptographicOperations.ZeroMemory(plain);
            if (!transferred) budget.ReleaseStorage(storage);
        }
    }

    public void Dispose()
    {
        if (key is not { } current) return;
        key = null;
        CryptographicOperations.ZeroMemory(current);
        if(descriptorBinding is { } binding)CryptographicOperations.ZeroMemory(binding);
        descriptorBinding=null;
    }
}
