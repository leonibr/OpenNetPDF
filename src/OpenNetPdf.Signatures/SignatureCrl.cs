using System.Formats.Asn1;
using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed class CrlFault : Exception { }
internal sealed record SignatureCrlEntry(DateTimeOffset Time, int? Reason);

internal sealed class SignatureCrl
{
    internal ReadOnlyMemory<byte> Tbs, Issuer, KeyIdentifier, Signature;
    internal CmsAlgorithm Algorithm = new("", false);
    internal DateTimeOffset ThisUpdate;
    internal DateTimeOffset? NextUpdate, Expiry;
    internal bool Unsupported;
    internal readonly Dictionary<string, SignatureCrlEntry> Entries = new(StringComparer.Ordinal);

    internal static SignatureCrl Parse(ReadOnlyMemory<byte> der, SignatureRevocationSession session, SignatureBudget budget)
    {
        SignatureDer.Preflight(der, budget, AsnEncodingRules.DER);
        budget.Reserve(512); var result = new SignatureCrl();
        var input = SignatureDer.Reader(der, budget); var outer = input.ReadSequence(); input.ThrowIfNotEmpty();
        result.Tbs = outer.PeekEncodedValue(); var tbs = outer.ReadSequence();
        if (!tbs.HasData || !tbs.PeekTag().HasSameClassAndValue(Asn1Tag.Integer)) result.Unsupported = true;
        else if (SignatureDer.SmallInteger(tbs) != 1) result.Unsupported = true;
        var tbsAlgorithmEncoding = tbs.PeekEncodedValue(); result.Algorithm = SignatureCms.Algorithm(tbs, budget);
        result.Issuer = tbs.ReadEncodedValue(); SignatureCms.CrlName(result.Issuer, budget);
        result.ThisUpdate = Time(tbs);
        if (IsTime(tbs)) result.NextUpdate = Time(tbs); else result.Unsupported = true;
        if (tbs.HasData && tbs.PeekTag().HasSameClassAndValue(Asn1Tag.Sequence))
        {
            var entries = tbs.ReadSequence();
            if (!entries.HasData) throw new CrlFault();
            while (entries.HasData)
            {
                session.Entry(); budget.Reserve(256);
                var entry = entries.ReadSequence(); var serial = Serial(entry.ReadIntegerBytes(), false);
                string key = SerialKey(serial, budget); var revoked = Time(entry); int? reason = null;
                if (entry.HasData) reason = result.Extensions(entry.ReadSequence(), true, session, budget);
                entry.ThrowIfNotEmpty(); budget.Work(key.Length);
                if (!result.Entries.TryAdd(key, new(revoked, reason))) throw new CrlFault();
            }
        }
        bool number = false;
        if (tbs.HasData)
        {
            var explicitExtensions = tbs.ReadSequence(new Asn1Tag(TagClass.ContextSpecific, 0, true));
            var extensions = explicitExtensions.ReadSequence(); explicitExtensions.ThrowIfNotEmpty();
            result.Extensions(extensions, false, session, budget, value => number = value);
        }
        tbs.ThrowIfNotEmpty();
        if (!number || result.KeyIdentifier.IsEmpty) result.Unsupported = true;
        var outerEncoding = outer.PeekEncodedValue(); var outerAlgorithm = SignatureCms.Algorithm(outer, budget);
        if (result.Algorithm != outerAlgorithm || (!outerAlgorithm.SelectedParameters
            && !budget.Equal(tbsAlgorithmEncoding.Span, outerEncoding.Span))) throw new CrlFault();
        if (!outer.TryReadPrimitiveBitString(out int unused, out result.Signature) || unused != 0 || result.Signature.IsEmpty)
            throw new CrlFault();
        outer.ThrowIfNotEmpty();
        if (result.NextUpdate is { } next && next < result.ThisUpdate) throw new CrlFault();
        if (result.NextUpdate is { } until)
        {
            DateTimeOffset policy = result.ThisUpdate.Add(session.Settings.Age);
            result.Expiry = until < policy ? until : policy;
            // Validate every later freshness operation now, before any findings/native work.
            _ = result.Expiry.Value.Add(session.Settings.Skew);
        }
        if (!SelectedAlgorithm(result.Algorithm)) result.Unsupported = true;
        return result;
    }

    private int? Extensions(AsnReader extensions, bool entry, SignatureRevocationSession session,
        SignatureBudget budget, Action<bool>? number = null)
    {
        if (!extensions.HasData) throw new CrlFault();
        budget.Reserve(128); var seen = new List<string>(); int? reason = null;
        while (extensions.HasData)
        {
            session.Extension(); budget.Reserve(192);
            var extension = extensions.ReadSequence(); string oid = SignatureDer.Oid(extension, budget);
            foreach (string prior in seen) { budget.Work(oid.Length + 1L); if (prior == oid) throw new CrlFault(); }
            budget.Add(seen, oid); bool critical = false;
            if (extension.HasData && extension.PeekTag().HasSameClassAndValue(new Asn1Tag(UniversalTagNumber.Boolean)))
            { critical = extension.ReadBoolean(); if (!critical) throw new CrlFault(); }
            var value = SignatureDer.Octets(extension); extension.ThrowIfNotEmpty();
            SignatureDer.Preflight(value, budget, AsnEncodingRules.DER);
            var decoded = SignatureDer.Reader(value, budget);
            if (!entry && oid == "2.5.29.35")
            {
                var aki = decoded.ReadSequence();
                if (aki.HasData && aki.PeekTag().HasSameClassAndValue(new Asn1Tag(TagClass.ContextSpecific, 0)))
                    KeyIdentifier = SignatureDer.Octets(aki, new Asn1Tag(TagClass.ContextSpecific, 0));
                // This profile binds keyIdentifier only; issuer/serial alternatives are not guessed.
                if (aki.HasData) { Unsupported = true; while (aki.HasData) { budget.Work(1); aki.ReadEncodedValue(); } }
                if (critical) Unsupported = true;
            }
            else if (!entry && oid == "2.5.29.20")
            {
                Serial(decoded.ReadIntegerBytes(), true); number?.Invoke(true);
                if (critical) Unsupported = true;
            }
            else if (entry && oid == "2.5.29.21")
            {
                var encoded = decoded.ReadEnumeratedBytes();
                if (encoded.Length != 1 || encoded.Span[0] is 7 or > 10) throw new CrlFault();
                reason = encoded.Span[0]; if (reason == 8 || critical) Unsupported = true;
            }
            else if (entry && oid == "2.5.29.24")
            {
                decoded.ReadGeneralizedTime(); if (critical) Unsupported = true;
            }
            else
            {
                decoded.ReadEncodedValue();
                if (critical || oid is "2.5.29.27" or "2.5.29.28" or "2.5.29.29" or "2.5.29.46") Unsupported = true;
            }
            decoded.ThrowIfNotEmpty();
        }
        return reason;
    }

    internal static ReadOnlyMemory<byte> Serial(ReadOnlyMemory<byte> serial, bool zeroAllowed)
    {
        if (serial.IsEmpty || (serial.Span[0] & 128) != 0) throw new CrlFault();
        if (serial.Span[0] == 0) serial = serial[1..];
        if (serial.IsEmpty && !zeroAllowed) throw new CrlFault();
        return serial;
    }
    internal static string SerialKey(ReadOnlyMemory<byte> serial, SignatureBudget budget)
    { budget.Reserve(96L + 8L * serial.Length); budget.Work(2L * serial.Length); return Convert.ToHexString(serial.Span); }
    private static bool IsTime(AsnReader reader) => reader.HasData && reader.PeekTag().TagClass == TagClass.Universal
        && reader.PeekTag().TagValue is 23 or 24;
    private static DateTimeOffset Time(AsnReader reader)
        => reader.PeekTag().HasSameClassAndValue(new Asn1Tag(UniversalTagNumber.UtcTime))
            ? reader.ReadUtcTime().ToUniversalTime() : reader.ReadGeneralizedTime().ToUniversalTime();
    internal static bool SelectedAlgorithm(CmsAlgorithm algorithm) => algorithm.SelectedParameters && algorithm.Oid is
        "1.2.840.113549.1.1.11" or "1.2.840.113549.1.1.12" or "1.2.840.113549.1.1.13";
    internal static HashAlgorithmName Hash(CmsAlgorithm algorithm) => algorithm.Oid == "1.2.840.113549.1.1.11"
        ? HashAlgorithmName.SHA256 : algorithm.Oid == "1.2.840.113549.1.1.12" ? HashAlgorithmName.SHA384 : HashAlgorithmName.SHA512;
}

internal static partial class SignatureCms
{
    internal static void CrlName(ReadOnlyMemory<byte> name, SignatureBudget budget) => ValidateName(name, budget);
}
