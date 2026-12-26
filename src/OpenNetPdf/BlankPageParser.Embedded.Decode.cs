using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask<byte[]> ReadEmbeddedPayload(Reference reference, long origin, EmbeddedEvidenceKind kind,
        PdfEmbeddedEvidenceRequest request, bool asynchronous)
    {
        int maximum = kind switch { EmbeddedEvidenceKind.Certificate => request.CertificateBytes,
            EmbeddedEvidenceKind.Crl => request.CrlBytes, EmbeddedEvidenceKind.Ocsp => request.OcspBytes, _ => request.TimestampBytes };
        string limit = kind switch { EmbeddedEvidenceKind.Certificate => "MaxEmbeddedCertificateBytes",
            EmbeddedEvidenceKind.Crl => "MaxEmbeddedCrlBytes", EmbeddedEvidenceKind.Ocsp => "MaxEmbeddedOcspBytes", _ => "MaxEmbeddedTimestampBytes" };
        budget.Storage(512); var chunks = new List<byte[]>(); int length = 0; long produced = 0;
        ContentLease? sync = null; AsyncRawVectorLease? asyncLease = null; Exception? primary = null;
        var previousProduction = budget.AttachmentProduction;
        try
        {
            if (asynchronous)
                asyncLease = await OpenAsyncVectorLease(reference, allowAsciiHex: true, allowAscii85: true, allowFlate: true,
                    allowPrediction: true, allowPng: true, allowChain: true, allowNativeChain: true, allowUpstreamNative: true,
                    allowTwoNative: true, allowTwoUpstream: true, allowThreeNative: true, allowThreeUpstream: true,
                    allowActualNativeCount: true, allowChainPrediction: true, allowChainPng: true, patternResource: true).ConfigureAwait(false);
            else sync = new ContentLease(this, reference, patternResource: true);
            budget.AttachmentProduction = Production;
            while (true)
            {
                int next = asynchronous ? await Byte().ConfigureAwait(false) : sync!.ReadByte();
                if (next < 0) break;
                Production((long)length + 1, true, origin);
                if ((length & 1023) == 0)
                {
                    budget.Storage(1216); budget.Work(2048); byte[]? chunk = null;
                    try { chunk = new byte[1024]; chunks.Add(chunk); }
                    catch { if (chunk is not null) CryptographicOperations.ZeroMemory(chunk); budget.ReleaseStorage(1216); throw; }
                }
                budget.Work(1, origin); chunks[^1][length & 1023] = (byte)next; length++;
            }
            if (asynchronous) { await asyncLease!.SealAsync().ConfigureAwait(false); asyncLease = null; }
            else { sync!.Close(null, seal: true); sync = null; }
            budget.Storage(PatternPayloadStorage(length)); budget.Work(2L * length); byte[]? result = null;
            try
            {
                result = new byte[length]; int at = 0;
                foreach (var chunk in chunks)
                {
                    int take = Math.Min(1024, length - at); budget.Check(origin); budget.Work(take, origin);
                    chunk.AsSpan(0, take).CopyTo(result.AsSpan(at, take)); at += take;
                }
                budget.Storage(128); embeddedPayloads.Add(result); return result;
            }
            catch { if (result is not null) CryptographicOperations.ZeroMemory(result); budget.ReleaseStorage(PatternPayloadStorage(length)); throw; }
        }
        catch (Exception error) { primary = error; throw; }
        finally
        {
            try
            {
                if (asyncLease is not null && !asyncLease.IsClosed) await asyncLease.CloseAsync(true, primary).ConfigureAwait(false);
                sync?.Close(primary, seal: false);
            }
            catch (Exception) when (primary is not null) { MarkAsyncDecoderCleanupFailed(primary); }
            finally
            {
                budget.AttachmentProduction = previousProduction;
                foreach (var chunk in chunks) { CryptographicOperations.ZeroMemory(chunk); budget.ReleaseStorage(1216); }
                chunks.Clear(); budget.ReleaseStorage(512);
            }
        }

        void Production(long prefix, bool final, long offset)
        {
            budget.Work(1, offset); if (!final) return;
            if (prefix > produced) { embeddedDecoded = checked(embeddedDecoded + prefix - produced); produced = prefix; }
            if (prefix > maximum) throw budget.Limit(limit, offset);
            if (embeddedDecoded > request.DecodedBytes) throw budget.Limit("MaxEmbeddedDecodedBytes", offset);
        }
        async ValueTask<int> Byte()
        {
            if (asyncLease!.Chain is { } chain) return await chain.ReadByteAsync().ConfigureAwait(false);
            if (asyncLease.Flate is { } flate) return await flate.ReadByteAsync().ConfigureAwait(false);
            if (asyncLease.Hex is { } hex) return await hex.ReadByteAsync().ConfigureAwait(false);
            if (asyncLease.Base85 is { } base85) return await base85.ReadByteAsync().ConfigureAwait(false);
            budget.Work(1, origin); if (asyncLease.Consumed == asyncLease.Length) return -1;
            int value = await asyncLexer!.AtAsync(asyncLease.Start + asyncLease.Consumed).ConfigureAwait(false); asyncLease.Consumed++; return value;
        }
    }
}
