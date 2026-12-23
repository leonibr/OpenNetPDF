namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private EncryptionAuthorization? saveEncryptionAuthorization;
    private int saveEncryptionObject;
    private const string EncryptionCatalogEntry = " /Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel 8 >> >>";

    // These are protocol values, not ordinary strings. The admitted context owns
    // one generated descriptor throughout counting and actual emission.
    private int FormatEncryptionDescriptorFragment(int stage, Span<char> buffer, long? origin = null)
    {
        var context = saveEncryption ?? throw new InvalidOperationException("Output encryption is unavailable.");
        var authorization = saveEncryptionAuthorization ?? throw new InvalidOperationException("Output encryption authorization is unavailable.");
        if (saveEncryptionObject <= 0) throw new InvalidOperationException("Output encryption object is unnumbered.");
        context.Check();
        switch (stage)
        {
            case 0:
                int length = FormatColorPatternObject(buffer, 0, saveEncryptionObject, origin);
                length = Append(buffer, length, " 0 obj\n<< /Filter /Standard /V 5 /R 6 /Length 256 /P ");
                return AppendNumber(buffer, length, authorization.RawPermissions);
            case 1: return FormatEncryptionProtocolBytes(buffer, " /O ", context.OwnerRecord);
            case 2: return FormatEncryptionProtocolBytes(buffer, " /U ", context.UserRecord);
            case 3: return FormatEncryptionProtocolBytes(buffer, " /OE ", context.OwnerKey);
            case 4: return FormatEncryptionProtocolBytes(buffer, " /UE ", context.UserKey);
            case 5: return FormatEncryptionProtocolBytes(buffer, " /Perms ", context.Permissions);
            case 6: return Append(buffer, 0, " /EncryptMetadata true /CF << /StdCF << /Type /CryptFilter /CFM /AESV3 /Length 32 /AuthEvent /DocOpen >> >> /StmF /StdCF /StrF /StdCF /EFF /StdCF >>\nendobj\n");
            default: return 0;
        }
    }

    private static int FormatEncryptionProtocolBytes(Span<char> buffer, string prefix, ReadOnlySpan<byte> bytes)
    {
        int length = Append(buffer, 0, prefix);
        buffer[length++] = '<';
        length += FormatStructureBytes(bytes, buffer[length..]);
        buffer[length++] = '>';
        return length;
    }

    private long CountEncryptionDescriptor(Action<long> charge)
    {
        if (saveEncryption is null) return 0;
        Span<char> buffer = stackalloc char[256];
        long bytes = 0;
        for (int stage = 0, length; (length = FormatEncryptionDescriptorFragment(stage, buffer)) != 0; stage++)
        { charge(length); bytes = checked(bytes + length); }
        return bytes;
    }

    private void EmitEncryptionDescriptor(long[] offsets, Func<long> position, TextFragment emit, Action<long> charge)
    {
        if (saveEncryption is null) return;
        Span<char> buffer = stackalloc char[256];
        offsets[saveEncryptionObject] = position();
        for (int stage = 0, length; (length = FormatEncryptionDescriptorFragment(stage, buffer, position())) != 0; stage++)
        { charge(length); emit(buffer[..length]); }
    }

    private async ValueTask WriteEncryptionDescriptorAsync(BlankAsyncWriter writer, long[] offsets)
    {
        try
        {
            if (saveEncryption is null) return;
            offsets[saveEncryptionObject] = writer.BytesWritten;
            for (int stage = 0, length; (length = FormatEncryptionDescriptorFragment(stage, writer.Characters!, writer.BytesWritten)) != 0; stage++)
            {
                writer.ChargeGeometry(length);
                await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
            }
        }
        finally { writer = null!; offsets = null!; }
    }

    private void EmitEncryptionCatalog(TextFragment emit, Action<long> charge)
    {
        if (saveEncryption is null) return;
        saveEncryption.Check(); charge(EncryptionCatalogEntry.Length); emit(EncryptionCatalogEntry);
    }

    private async ValueTask WriteEncryptionCatalogAsync(BlankAsyncWriter writer)
    {
        try
        {
            if (saveEncryption is null) return;
            saveEncryption.Check(); writer.ChargeGeometry(EncryptionCatalogEntry.Length);
            await WriteAsyncLiteral(writer, EncryptionCatalogEntry).ConfigureAwait(false);
        }
        finally { writer = null!; }
    }

    private int FormatEncryptionTrailerFragment(Span<char> buffer)
    {
        var context = saveEncryption ?? throw new InvalidOperationException("Output encryption is unavailable.");
        if (saveEncryptionObject <= 0) throw new InvalidOperationException("Output encryption object is unnumbered.");
        context.Check();
        int length = AppendObjectReference(buffer, Append(buffer, 0, " /Encrypt "), saveEncryptionObject);
        length += FormatEncryptionProtocolBytes(buffer[length..], " /ID [", context.Identifier);
        length += FormatEncryptionProtocolBytes(buffer[length..], " ", context.Identifier);
        return Append(buffer, length, "]");
    }

    private void EmitEncryptionTrailer(TextFragment emit, Action<long> charge)
    {
        if (saveEncryption is null) return;
        Span<char> buffer = stackalloc char[128];
        int length = FormatEncryptionTrailerFragment(buffer); charge(length); emit(buffer[..length]);
    }

    private async ValueTask WriteEncryptionTrailerAsync(BlankAsyncWriter writer)
    {
        try
        {
            if (saveEncryption is null) return;
            int length = FormatEncryptionTrailerFragment(writer.Characters!); writer.ChargeGeometry(length);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false);
        }
        finally { writer = null!; }
    }

    private PdfEncryptedSaveInfo? CreateEncryptedSaveInfo()
    {
        if (saveEncryption is null) return null;
        var authorization = saveEncryptionAuthorization ?? throw new InvalidOperationException("Output encryption authorization is unavailable.");
        return saveEncryption.Report(authorization.RawPermissions, authorization.EncryptedOrigin,
            authorization.ExplicitPermissions, authorization.Declared, authorization.Effective,
            authorization.InputDeclared, authorization.InputEffective);
    }
}
