using System.Formats.Asn1;
using System.Security.Cryptography;

namespace PdfLibrary;

internal sealed partial class SignatureSigningConsumer
{
    private PdfTimestampProvider? timestampProvider;
    private PdfTimestampProviderAsync? timestampProviderAsync;
    private string? timestampPolicy;
    private int timestampRequestLimit, timestampResponseLimit;
    internal PdfSignatureTimestampReport Timestamp = PdfSignatureTimestampReport.Disabled;

    private static void ValidateTimestamp(PdfSignatureTimestampOptions? options, bool asynchronous)
    {
        if (options is null) return;
        if (options.MaxRequestBytes <= 0 || options.MaxResponseBytes <= 0
            || options.MaxRequestBytes > Array.MaxLength || options.MaxResponseBytes > Array.MaxLength)
            throw new ArgumentOutOfRangeException("signingOptions", "Positive bounded timestamp limits are required.");
        if (asynchronous ? options.AsyncProvider is null : options.Provider is null)
            throw new ArgumentException("The selected timestamp mode requires its matching provider.", "signingOptions");
        if (options.RequestedPolicyOid is { } policy)
        {
            if (policy.Length is < 3 or > 256) throw new ArgumentException("Invalid timestamp policy OID.", "signingOptions");
            int components = 1;
            foreach (char value in policy) if (value == '.' && ++components > 32)
                throw new ArgumentException("Timestamp policy OID exceeds 32 components.", "signingOptions");
            // Validate before destination ownership. This bounded writer never receives credentials.
            var writer = new AsnWriter(AsnEncodingRules.DER, 512);
            try { writer.WriteObjectIdentifier(policy); }
            catch (ArgumentException) { throw new ArgumentException("Invalid timestamp policy OID.", "signingOptions"); }
            finally { writer.Reset(); }
        }
    }

    private async ValueTask<(byte[] Response, ReadOnlyMemory<byte> Token, byte[] Nonce)> AcquireTimestamp(
        byte[] signature, SignatureBudget b, CancellationToken token)
    {
        byte[]? nonce = null, imprint = null, request = null, response = null;
        bool transferred = false;
        try
        {
            // Both possible RNG calls and secret retirement are admitted before the first call.
            nonce = b.Bytes(32); b.Reserve(131072); b.Work(8192 + 64);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                b.Check();
                try { RandomNumberGenerator.Fill(nonce); }
                catch (Exception error) when (IsProvider(error)) { throw Fail("TimestampCryptoProviderUnavailable"); }
                b.Check(); bool zero = true;
                for (int i = 0; i < nonce.Length; i++) zero &= nonce[i] == 0;
                if (!zero) break;
                if (attempt == 1) throw Fail("TimestampNonceUnavailable");
            }
            imprint = SignatureTimestamp.Hash(signature, HashAlgorithmName.SHA256, b);
            const int maximumRequest = 1024; b.Reserve(4096); b.Work(8192);
            var writer = new AsnWriter(AsnEncodingRules.DER, maximumRequest);
            try
            {
                using (writer.PushSequence())
                {
                    writer.WriteInteger(1);
                    using (writer.PushSequence())
                    { Algorithm(writer, "2.16.840.1.101.3.4.2.1"); writer.WriteOctetString(imprint); }
                    if (timestampPolicy is not null) writer.WriteObjectIdentifier(timestampPolicy);
                    writer.WriteIntegerUnsigned(nonce); writer.WriteBoolean(true);
                }
                int size = writer.GetEncodedLength();
                if (size > timestampRequestLimit) throw b.Limit("MaxRequestBytes");
                if (size > maximumRequest) throw new InvalidOperationException("Timestamp request bound exceeded.");
                request = b.Bytes(size); writer.Encode(request);
            }
            finally { writer.Reset(); }
            b.Check(); ReadOnlyMemory<byte> returned;
            try
            {
                returned = asynchronous ? await timestampProviderAsync!(request, token).ConfigureAwait(false)
                    : timestampProvider!(request, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (Exception) { throw Fail("TimestampProviderFailure"); }
            b.Check();
            if (returned.Length > timestampResponseLimit) throw b.Limit("MaxResponseBytes");
            response = b.Bytes(returned.Length);
            try
            {
                for (int offset = 0; offset < returned.Length;)
                {
                    int take = Math.Min(1024, returned.Length - offset); b.Work(take);
                    returned.Span.Slice(offset, take).CopyTo(response.AsSpan(offset)); offset += take;
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
            catch (PdfException) { throw; }
            catch (Exception) { throw Fail("TimestampProviderFailure"); }
            ReadOnlyMemory<byte> encodedToken;
            try { encodedToken = ReadTimestampResponse(response, b); }
            catch (CmsFault fault) { throw Fail(fault.Status == PdfCmsIntegrityStatus.UnsupportedProfile ? "TimestampUnsupportedProfile" : "TimestampMalformed"); }
            catch (AsnContentException) { throw Fail("TimestampMalformed"); }
            b.TimestampToken();
            b.Reserve(128);
            var report = SignatureTimestamp.Verify(encodedToken, signature, b, new(signature, nonce, timestampPolicy));
            if (report.Status != PdfTimestampIntegrityStatus.Verified) throw Fail("Timestamp" + report.Status);
            Timestamp = report; transferred = true; return (response, encodedToken, nonce);
        }
        catch (Exception error) when (IsProvider(error)) { throw Fail("TimestampCryptoProviderUnavailable"); }
        finally
        {
            b.Clear(request); b.Clear(imprint);
            if (!transferred) { b.Clear(response); b.Clear(nonce); }
        }
        PdfException Fail(string reason) => PdfSignatureSigningBridge.Failure(b.Operation, reason);
    }

    private static ReadOnlyMemory<byte> ReadTimestampResponse(ReadOnlyMemory<byte> response, SignatureBudget b)
    {
        var encoded = SignatureDer.Container(response, b);
        if (encoded.Length != response.Length) throw CmsFault.Invalid();
        var input = SignatureDer.Reader(encoded, b); var r = input.ReadSequence(); input.ThrowIfNotEmpty();
        var statusInfo = r.ReadSequence(); int status = SignatureDer.SmallInteger(statusInfo);
        if (status is < 0 or > 5) throw CmsFault.Invalid();
        if (SignatureCms.Tag(statusInfo, TagClass.Universal, 16))
        {
            var text = statusInfo.ReadSequence(); if (!text.HasData) throw CmsFault.Invalid();
            while (text.HasData)
            {
                // Canonical UTF8 was validated by the common DER preflight; do not materialize host text.
                if (!SignatureCms.Tag(text, TagClass.Universal, 12)) throw CmsFault.Invalid();
                b.Work(1); text.ReadEncodedValue();
            }
        }
        bool failureBits = false;
        if (statusInfo.HasData)
        {
            if (!statusInfo.TryReadPrimitiveBitString(out _, out var bits)) throw CmsFault.Invalid();
            foreach (byte value in bits.Span) { b.Work(1); failureBits |= value != 0; }
        }
        statusInfo.ThrowIfNotEmpty();
        if (status is not 0 and not 1)
        {
            if (r.HasData) throw CmsFault.Invalid();
            throw PdfSignatureSigningBridge.Failure(b.Operation, "TimestampProviderRejected");
        }
        if (failureBits) throw CmsFault.Invalid();
        var token = r.ReadEncodedValue(); r.ThrowIfNotEmpty(); return token;
    }
}
