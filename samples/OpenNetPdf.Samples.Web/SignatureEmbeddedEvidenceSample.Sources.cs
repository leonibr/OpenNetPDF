using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureEmbeddedEvidenceSample
{
    internal static readonly string[] Recipes = ["global-crl", "global-ocsp", "both-global", "vri-padded", "vri-trimmed", "vri-lowercase",
        "vri-unknown", "vri-foreign", "vri-wrong-kind", "shared-refs", "chain-intermediate", "embedded-root-no-trust",
        "historical-removed", "historical-replaced", "defined-before-reference", "ambiguous-definitions", "malformed-der", "flate-evidence",
        "unsupported-filter", "external-locator", "ts-presence", "missing-extension", "other-extension", "arrays-wrong-shape",
        "current-only", "certificates-disabled", "revocation-disabled", "default-null"];
    private const string ExtensionEntries = " /Extensions << /ESIC << /BaseVersion /1.7 /ExtensionLevel 1 >> >>";
    private static readonly DateTimeOffset Instant = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private sealed class TeachingSource(byte[] pdf, byte[] anchor, object construction) : IDisposable
    {
        internal byte[] Pdf { get; } = pdf;
        internal byte[] Anchor { get; } = anchor;
        internal object Construction { get; } = construction;
        internal bool Closed;
        public void Dispose() { if (Closed) return; Closed = true; Array.Clear(Pdf); Array.Clear(Anchor); }
    }
    private static TeachingSource Create(string recipe, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        SignatureIntegritySample.ProducerFacts? facts = null;
        byte[]? pdf = null, anchor = null; var owned = new List<byte[]>();
        try
        {
            bool chain = recipe is "chain-intermediate" or "certificates-disabled";
            using var original = new SignatureOcspSample.ProviderTeachingSource(chain, token, value => facts = value);
            var f = facts ?? throw new InvalidOperationException("The original source supplied no producer facts.");
            using var writer = new AppendWriter(original.Pdf, f, token);
            anchor = original.Anchor.ToArray();
            byte[] crl = original.Initial(true, "issuer-name", token); owned.Add(crl);
            byte[] ocsp = original.Initial(false, "issuer-name", token); owned.Add(ocsp);
            byte[] hash = SHA1.HashData(f.PaddedContents.Span); owned.Add(hash); // VRI lookup only, never signature integrity.
            string key = Convert.ToHexString(hash);
            if (recipe == "vri-trimmed")
            {
                byte[] trimmed = SHA1.HashData(f.PaddedContents.Span[..f.ContentsUsedBytes]); owned.Add(trimmed); key = Convert.ToHexString(trimmed);
            }
            if (recipe == "vri-lowercase") key = key.ToLowerInvariant();
            if (recipe == "vri-unknown") key = new string('0', 40);
            string extension = recipe == "missing-extension" ? "" : recipe == "other-extension"
                ? " /Extensions << /ESIC << /BaseVersion /1.7 /ExtensionLevel 99 >> >>" : ExtensionEntries;
            int cert = writer.Allocate(), middle = chain ? writer.Allocate() : 0;
            int crlObject = writer.Allocate(), ocspObject = writer.Allocate(), foreign = writer.Allocate(), ts = writer.Allocate();
            int parentCrl = chain ? writer.Allocate() : 0;
            int dss = writer.Allocate();
            writer.Stream(cert, original.Anchor);
            if (chain) writer.Stream(middle, original.IntermediateDer);
            byte[] stored = recipe == "malformed-der" ? new byte[] { 0x30, 0x01, 0x00 } : crl;
            if (!ReferenceEquals(stored, crl)) owned.Add(stored);
            string streamEntries = recipe == "unsupported-filter" ? " /Filter /AMUnsupportedEvidenceFilter"
                : recipe == "external-locator" ? " /F (fixed-untrusted-locator)" : "";
            if (recipe == "flate-evidence") { stored = Flate(stored, token); owned.Add(stored); streamEntries = " /Filter /FlateDecode"; }
            writer.Stream(crlObject, stored, streamEntries); writer.Stream(ocspObject, ocsp);
            if (chain)
            {
                byte[] parent = original.Response(original.IntermediateDer, original.Anchor, true, default, "issuer-name", token); owned.Add(parent);
                writer.Stream(parentCrl, parent);
            }
            writer.Stream(foreign, crl); writer.Stream(ts, new byte[] { 0x30, 0x00 });
            if (recipe == "defined-before-reference") writer.Revision();
            string Ref(int value) => value.ToString(CultureInfo.InvariantCulture) + " 0 R";
            bool vri = recipe.StartsWith("vri-", StringComparison.Ordinal)
                || recipe is "shared-refs" or "ts-presence" or "ambiguous-definitions";
            string dssBody = "<< /Certs [" + Ref(cert) + (chain ? " " + Ref(middle) : "") + "]"
                + (recipe == "global-ocsp" ? "" : recipe == "arrays-wrong-shape" ? " /CRLs " + Ref(crlObject)
                    : " /CRLs [" + Ref(crlObject) + (chain ? " " + Ref(parentCrl) : "") + (recipe == "shared-refs" ? " " + Ref(crlObject) : "") + "]")
                + (recipe is "global-ocsp" or "both-global" ? " /OCSPs [" + Ref(ocspObject) + "]" : "");
            if (vri)
            {
                int selected = recipe == "vri-foreign" ? foreign : recipe == "vri-wrong-kind" ? cert : crlObject;
                dssBody += " /VRI << /" + key + " << /CRL [" + Ref(selected) + "] /Cert [" + Ref(cert)
                    + "] /TU (D:20260101000000Z)" + (recipe == "ts-presence" ? " /TS " + Ref(ts) : "") + " >>"
                    + (recipe == "shared-refs" ? " /" + new string('F', 40) + " << /CRL [" + Ref(crlObject) + "] >>" : "") + " >>";
            }
            dssBody += " >>";
            writer.Object(dss, dssBody); writer.Catalog(dss, extension); writer.Revision();
            if (recipe is "historical-removed" or "current-only") { writer.Catalog(null, extension); writer.Revision(); }
            if (recipe == "historical-replaced")
            {
                byte[] revoked = original.Initial(true, "revoked", token); owned.Add(revoked);
                writer.Stream(crlObject, revoked); writer.Object(dss, dssBody); writer.Catalog(dss, extension); writer.Revision();
            }
            if (recipe == "ambiguous-definitions")
            {
                // A distinct later signature definition repeats the same complete
                // Contents and original range values; it is not a new valid signature.
                string N(long value) => value.ToString(CultureInfo.InvariantCulture);
                writer.Object(f.SignatureObject, "<< /Type /Sig /Filter /Adobe.PPKLite /SubFilter /adbe.pkcs7.detached /ByteRange [0 "
                    + N(f.ContentsStart) + " " + N(f.ContentsEnd) + " " + N(original.Pdf.Length - f.ContentsEnd)
                    + "] /Contents <" + Convert.ToHexString(f.PaddedContents.Span) + "> >>");
                writer.Catalog(dss, extension); writer.Revision();
            }
            pdf = writer.Finish();
            var construction = new { originalBytes = original.Pdf.Length, signatureObject = f.SignatureObject,
                reservedContentsBytes = f.PaddedContents.Length, usedCmsBytes = f.ContentsUsedBytes,
                appendRevisionEnds = writer.RevisionLengths.ToArray(), embeddedIntermediate = chain,
                vriIdentifier = vri ? key : null,
                note = "Producer-recorded identities/offsets; VRI hashes complete padded Contents except the explicit trimmed counterexample. Stored TU is an untrusted claim; TS is inert shape data, not a timestamp token." };
            var result = new TeachingSource(pdf, anchor, construction); pdf = anchor = null; return result;
        }
        finally
        {
            facts?.Dispose(); if (pdf is not null) Array.Clear(pdf); if (anchor is not null) Array.Clear(anchor);
            foreach (var value in owned) Array.Clear(value);
        }
    }
    private static byte[] Flate(byte[] bytes, CancellationToken token)
    {
        byte[] backing = new byte[32768];
        try
        {
            using var output = new MemoryStream(backing, writable: true); output.SetLength(0);
            using (var encoder = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
            { token.ThrowIfCancellationRequested(); encoder.Write(bytes); }
            token.ThrowIfCancellationRequested(); return output.ToArray();
        }
        finally { Array.Clear(backing); }
    }
}
