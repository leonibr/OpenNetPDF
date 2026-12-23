using System.Formats.Asn1;
using System.Security.Cryptography;

namespace PdfLibrary;

internal static class SignatureOcspRequest
{
    internal static byte[] Build(CmsCertificate target, CmsCertificate issuer, ReadOnlyMemory<byte> nonce,
        int limit, SignatureBudget budget)
    {
        var serial = SignatureCrl.Serial(target.Serial, false);
        if (serial.Length > limit) throw budget.Limit("MaxRevocationRequestBytes");
        long allowance = checked(4096L + 4L * (serial.Length + 512L));
        budget.Reserve(allowance); budget.Work(serial.Length + 256L);
        var writer = new AsnWriter(AsnEncodingRules.DER); var nonceWriter = new AsnWriter(AsnEncodingRules.DER);
        byte[]? name = null, key = null, encodedNonce = null, result = null; Exception? primary = null;
        try
        {
            name = Hash(issuer.Subject, budget); key = Hash(SignatureCms.OcspMetadata(issuer, budget).Key, budget);
            nonceWriter.WriteOctetString(nonce.Span); encodedNonce = budget.Bytes(nonceWriter.GetEncodedLength());
            if (!nonceWriter.TryEncode(encodedNonce, out int nonceLength) || nonceLength != encodedNonce.Length)
                throw new InvalidOperationException("OCSP nonce encoding length changed.");
            writer.PushSequence(); writer.PushSequence(); writer.PushSequence(); writer.PushSequence(); writer.PushSequence();
            writer.PushSequence(); writer.WriteObjectIdentifier("2.16.840.1.101.3.4.2.1"); writer.WriteNull(); writer.PopSequence();
            writer.WriteOctetString(name); writer.WriteOctetString(key); writer.WriteIntegerUnsigned(serial.Span);
            writer.PopSequence(); writer.PopSequence(); writer.PopSequence();
            var extensions = new Asn1Tag(TagClass.ContextSpecific, 2, true);
            writer.PushSequence(extensions); writer.PushSequence(); writer.PushSequence();
            writer.WriteObjectIdentifier("1.3.6.1.5.5.7.48.1.2"); writer.WriteOctetString(encodedNonce);
            writer.PopSequence(); writer.PopSequence(); writer.PopSequence(extensions);
            writer.PopSequence(); writer.PopSequence();
            int length = writer.GetEncodedLength();
            if (length > limit) throw budget.Limit("MaxRevocationRequestBytes");
            result = budget.Bytes(length); budget.Work(length);
            if (!writer.TryEncode(result, out int written) || written != length)
                throw new InvalidOperationException("OCSP request encoding length changed.");
            budget.Check(); return result;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? cleanup = null;
            try { writer.Reset(); } catch (Exception error) { cleanup = error; }
            try { nonceWriter.Reset(); } catch (Exception error) { cleanup ??= error; }
            budget.Clear(encodedNonce); budget.Clear(key); budget.Clear(name); budget.Release(allowance);
            if (primary is not null || cleanup is not null) budget.Clear(result);
            if (primary is null && cleanup is not null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
        }
    }

    private static byte[] Hash(ReadOnlyMemory<byte> data, SignatureBudget budget)
    {
        budget.Reserve(131072); byte[]? digest = null; IncrementalHash? hash = null; Exception? primary = null;
        try
        {
            digest = budget.Bytes(32); budget.Work(4096); budget.Check();
            hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256); budget.Check(); budget.HashBytes(data.Length);
            for (int at = 0; at < data.Length;)
            {
                int take = Math.Min(1024, data.Length - at); budget.Check();
                hash.AppendData(data.Span.Slice(at, take)); at += take;
            }
            budget.Check();
            if (!hash.TryGetHashAndReset(digest, out int length) || length != 32)
                throw new CryptographicException("OCSP identifier hash provider returned an invalid result.");
            budget.Check(); return digest;
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            Exception? cleanup = null;
            try { hash?.Dispose(); } catch (Exception error) { cleanup = error; }
            budget.Release(131072);
            if (primary is not null || cleanup is not null) budget.Clear(digest);
            if (primary is null && cleanup is not null)
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cleanup).Throw();
        }
    }
}
