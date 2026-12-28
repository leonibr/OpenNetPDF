namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureRevocationProviderSample
{
    private sealed class TeachingProviderFailure : Exception { }
    private sealed class Host : IDisposable
    {
        internal readonly SignatureOcspSample.ProviderTeachingSource Source;
        private readonly string recipe;
        private readonly string? control;
        private readonly CancellationTokenSource? cancellation;
        private readonly List<byte[]> responses = [], originals = [];
        private readonly List<object> calls = [];
        private byte[]? cached;
        internal readonly List<PdfSignatureRevocationEvidence> Initial = [];
        internal int SyncCalls, AsyncCalls;
        internal bool Closed;
        internal Host(string recipe, string? control, CancellationTokenSource? cancellation, CancellationToken token)
        {
            this.recipe = recipe; this.control = control; this.cancellation = cancellation;
            Source = new(recipe == "chain-targets" || control == "calls-cap", token);
            try
            {
                if (recipe is "stale-ocsp" or "stale-crl" or "fresh-no-call" or "revoked-no-call" or "unknown-no-call" or "conflict-no-call")
                {
                    string profile = recipe is "stale-ocsp" or "stale-crl" ? "stale" : recipe is "revoked-no-call" or "conflict-no-call" ? "revoked"
                        : recipe == "unknown-no-call" ? "unknown" : "issuer-name";
                    bool crl = recipe == "stale-crl";
                    Initial.Add(new(crl ? PdfSignatureRevocationEvidenceKind.Crl : PdfSignatureRevocationEvidenceKind.Ocsp,
                        Track(Source.Initial(crl, profile, token))));
                    if (recipe == "conflict-no-call") Initial.Add(new(PdfSignatureRevocationEvidenceKind.Ocsp,
                        Track(Source.Initial(false, "issuer-name", token))));
                }
            }
            catch { Dispose(); throw; }
        }
        private byte[] Track(byte[] owned)
        {
            if (responses.Count >= 16 || owned.Length > 16384)
            { Array.Clear(owned); throw new InvalidOperationException("The fixed in-memory host exceeded its response bound."); }
            responses.Add(owned); originals.Add(owned.ToArray()); return owned;
        }
        internal bool ResponsesIntact()
        {
            for (int at = 0; at < responses.Count; at++) if (!responses[at].AsSpan().SequenceEqual(originals[at])) return false;
            return true;
        }
        internal object Facts() => new { SyncCalls, AsyncCalls, Closed, ownedBuffers = responses.Count,
            ownedBytes = responses.Sum(value => value.Length), buffersIntactBeforeOwnerRetirement = !Closed && ResponsesIntact(),
            cachedDer = cached is not null, calls = calls.ToArray() };
        internal PdfRevocationProviderResult Resolve(PdfRevocationProviderRequest request, CancellationToken token)
        { SyncCalls++; return ResolveCore(request, token); }
        internal async ValueTask<PdfRevocationProviderResult> ResolveAsync(PdfRevocationProviderRequest request, CancellationToken token)
        {
            AsyncCalls++;
            if (recipe == "async-yield") await Task.Yield();
            return ResolveCore(request, token);
        }
        private PdfRevocationProviderResult ResolveCore(PdfRevocationProviderRequest request, CancellationToken token)
        {
            if (Closed) throw new ObjectDisposedException(nameof(Host));
            token.ThrowIfCancellationRequested();
            // Retain only bounded scalar observations; request buffers remain
            // borrowed and never escape this invocation or its awaited return.
            calls.Add(new { kind = request.Kind.ToString(), request.Purpose, request.EvaluationTime,
                targetBytes = request.TargetCertificateDer.Length, issuerBytes = request.IssuerCertificateDer.Length,
                requestBytes = request.OcspRequestDer.Length, nonceBytes = request.Nonce.Length });
            if (control == "provider-throw") throw new TeachingProviderFailure();
            if (control == "provider-cancel") { cancellation!.Cancel(); token.ThrowIfCancellationRequested(); }
            if (recipe == "unavailable") return PdfRevocationProviderResult.Unavailable;
            if (control == "invalid-result") return new((PdfRevocationProviderStatus)999, []);
            bool crl = request.Kind == PdfSignatureRevocationEvidenceKind.Crl;
            if (control == "wrong-kind") crl = !crl;
            var kind = crl ? PdfSignatureRevocationEvidenceKind.Crl : PdfSignatureRevocationEvidenceKind.Ocsp;
            byte[] nonce = request.Nonce.ToArray();
            try
            {
                if (recipe == "nonce-missing") { Array.Clear(nonce); nonce = []; }
                else if (recipe == "nonce-wrong" && nonce.Length != 0) nonce[0] ^= 1;
                byte[] der;
                if (recipe == "cache-replay" && cached is not null) der = cached;
                else
                {
                    der = Track(Source.Response(request.TargetCertificateDer, request.IssuerCertificateDer, crl, nonce, "issuer-name", token));
                    if (recipe == "cache-replay") cached = der;
                }
                var evidence = new List<PdfSignatureRevocationEvidence> { new(kind, der) };
                if (control is "provider-artifacts-cap" or "artifacts-cap") evidence.Add(new(kind, Track(der.ToArray())));
                return new(PdfRevocationProviderStatus.Available, evidence);
            }
            finally { Array.Clear(nonce); }
        }
        public void Dispose()
        {
            if (Closed) return; Closed = true;
            try { Source.Dispose(); }
            finally
            {
                foreach (var value in responses) Array.Clear(value);
                foreach (var value in originals) Array.Clear(value);
                Initial.Clear(); cached = null;
            }
        }
    }
}
