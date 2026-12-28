using System.Security.Cryptography;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private long ValidateImportedAttachmentPayload(AttachmentPayloadValidation validation, CancellationToken token,
        long started, TimeSpan deadline, string operation, Action<long> reserve, Action<long> release)
    {
        const long storage = 8192;
        reserve(storage);
        AttachmentOwnedDecoder? decoder = null;
        IncrementalHash? digest = null;
        byte[]? buffer = null, actual = null, checksum = null;
        Exception? primary = null;
        long count = 0;
        try
        {
            var dictionary = NativeAttachmentRoot(validation.Payload.Object.Value, validation.Work);
            var rawParameters = Field(dictionary, "Params");
            long? declared = null;
            if (rawParameters is not null && rawParameters.Kind != CopiedPdfKind.Null)
            {
                var parameters = NativeAttachmentRoot(rawParameters, validation.Work);
                if (parameters.Kind != CopiedPdfKind.Dictionary) Malformed();
                var size = Field(parameters, "Size");
                if (size is not null)
                {
                    size = NativeAttachmentRoot(size, validation.Work);
                    if (size.Kind != CopiedPdfKind.Null)
                    { if (size.Kind != CopiedPdfKind.Number || size.Integer is not >= 0) Malformed(); declared = size.Integer; }
                }
                var hash = Field(parameters, "CheckSum");
                if (hash is not null)
                {
                    hash = NativeAttachmentRoot(hash, validation.Work);
                    if (hash.Kind != CopiedPdfKind.Null)
                    { if (hash.Kind != CopiedPdfKind.String || hash.Bytes.Length != 16) Malformed(); checksum = hash.Bytes; }
                }
            }
            if (declared != validation.Info.DeclaredDecodedBytes) Malformed();
            if (checksum is not null) { digest = IncrementalHash.CreateHash(HashAlgorithmName.MD5); actual = new byte[16]; }
            buffer = new byte[1024];
            decoder = new(this, validation.Payload.Object, validation.Work, token, started, deadline, operation,
                validation.Production, ChangeStorage, validation.Decoded);
            int length;
            while ((length = decoder.Read(buffer)) != 0)
            { validation.Work(length); digest?.AppendData(buffer, 0, length); count = checked(count + length); }
            if (declared is { } expected && expected != count) Malformed();
            if (digest is not null)
            {
                validation.Work(16);
                if (!digest.TryGetHashAndReset(actual!, out int lengthWritten) || lengthWritten != 16
                    || !CryptographicOperations.FixedTimeEquals(actual!, checksum!)) Malformed();
            }
            validation.Work(1); return count;
        }
        catch (PdfException error) when (error.SourceOffset is null && error.Code is "MalformedInput" or "UnsupportedFeature")
        {
            var translated = new PdfException(error.Code, operation, error.LimitName, "PDF-023", validation.Origin);
            if (error.Data.Contains("PdfLibrary.CleanupFailed")) translated.Data["PdfLibrary.CleanupFailed"] = true;
            primary = translated; throw translated;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try { decoder?.Dispose(); }
            catch (Exception) when (primary is not null) { MarkFailure(primary); }
            finally
            {
                decoder = null;
                try { digest?.Dispose(); }
                catch (Exception) when (primary is not null) { MarkFailure(primary); }
                finally { digest = null; buffer = actual = checksum = null; validation = default; release(storage); }
            }
        }
        CopiedPdfValue? Field(CopiedPdfValue dictionary, string key)
        {
            if (dictionary.Kind != CopiedPdfKind.Dictionary) Malformed();
            foreach (var entry in dictionary.Entries)
            { validation.Work(1); if (CopiedKey(entry.Name, key, validation.Work)) return entry.Value; }
            return null;
        }
        void ChangeStorage(long amount) { if (amount >= 0) reserve(amount); else release(-amount); }
        void Malformed() => throw new PdfException("MalformedInput", operation, featureId: "PDF-023", sourceOffset: validation.Origin);
        static void MarkFailure(Exception error)
        { try { error.Data["PdfLibrary.CleanupFailed"] = true; } catch { } }
    }
}
