using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed class CmsFault(PdfCmsIntegrityStatus status) : Exception
{
    internal readonly PdfCmsIntegrityStatus Status = status;
    internal static CmsFault Invalid() => new(PdfCmsIntegrityStatus.InvalidCms);
    internal static CmsFault Unsupported() => new(PdfCmsIntegrityStatus.UnsupportedProfile);
}

internal sealed class SignatureBudget(SignatureVerificationSettings settings, string operation,
    Action<long> work, Action<long> reserve, Action<long> release, Action check) : IDisposable
{
    internal readonly SignatureVerificationSettings Limits = settings;
    private long held, nodes, certificateBytes, hashed;
    private int certificates, tokens;
    private int documentTokens;
    private readonly List<(string Name, long Used)> admissions = new();
    internal void TimestampToken(bool document = false)
    {
        Work(1);
        int maximum = Limits.TimestampTokens ?? Limits.DocumentTimestamps?.Tokens ?? 0;
        if (Limits.DocumentTimestamps is { } documents) maximum = Math.Min(maximum, documents.Tokens);
        if (document && documentTokens == Limits.DocumentTimestamps!.Tokens) throw Limit("MaxDocumentTimestamps");
        if (tokens == maximum) throw Limit(Limits.TimestampTokens is { } signatureMaximum
            && signatureMaximum <= (Limits.DocumentTimestamps?.Tokens ?? int.MaxValue) ? "MaxTokens" : "MaxDocumentTimestamps");
        if (document) documentTokens++;
        tokens++;
    }
    internal void Admit(string name, long amount, long maximum)
    {
        Work(1);
        if (Limits.Trust is { } approval) maximum = Bound(name, maximum, approval);
        if (Limits.DocumentTimestamps?.Trust is { } tsa) maximum = Bound(name, maximum, tsa);
        int index = -1; long used = 0;
        for (int i = 0; i < admissions.Count; i++) { Work(1); if (admissions[i].Name == name) { index = i; used = admissions[i].Used; break; } }
        if (amount < 0 || amount > maximum - used) throw Limit(name);
        if (index < 0) Add(admissions, (name, amount)); else admissions[index] = (name, used + amount);
    }
    private static long Bound(string name, long maximum, SignatureTrustSettings trust)
    {
        maximum = Math.Min(maximum, name switch {
            "MaxChainBuilds" => trust.Builds, "MaxIntermediateCertificates" => trust.MaxIntermediates,
            "MaxTrustAnchors" => trust.MaxAnchors, "MaxAggregateCertificateBytes" => trust.TotalBytes, _ => maximum });
        if (trust.Revocation is not { } r) return maximum;
        return Math.Min(maximum, name switch {
            "MaxRevocationArtifacts" => r.Artifacts, "MaxRevocationTargets" => r.Targets,
            "MaxAggregateRevocationBytes" => r.Bytes, "MaxCrlEntries" => r.Entries,
            "MaxRevocationExtensions" => r.Extensions, "MaxOcspResponses" => r.Responses,
            "MaxRevocationPublicKeyChecks" => r.PublicKeyChecks, "MaxRevocationProviderCalls" => r.ProviderCalls,
            _ => maximum });
    }
    internal string Operation => operation;
    internal PdfException Limit(string name) => PdfException.ResourceLimit(operation, name);
    internal void Check() => check();
    internal void Work(long count)
    {
        if (count < 0) throw new InvalidOperationException("Invalid signature work.");
        check();
        while (count != 0) { long n = Math.Min(1024, count); work(n); count -= n; }
        check();
    }
    internal void Reserve(long bytes)
    {
        if (bytes < 0 || bytes > long.MaxValue - held) throw Limit("MaxAccountedStorageBytes");
        Work(1); reserve(bytes); held += bytes;
    }
    internal void Release(long bytes) { held -= bytes; release(bytes); }
    internal byte[] Bytes(int count)
    {
        if (count < 0 || count > Array.MaxLength) throw Limit("MaxAccountedStorageBytes");
        Work(2L * count); Reserve(64L + count); return new byte[count];
    }
    internal void Clear(byte[]? bytes)
    { if (bytes is not null) { CryptographicOperations.ZeroMemory(bytes); Release(64L + bytes.Length); } }
    internal void Node()
    { Work(1); if (nodes == Limits.Nodes) throw Limit("MaxAsn1Nodes"); nodes++; }
    internal void Certificate(int bytes)
    {
        Work(1);
        if (certificates == Limits.Certificates) throw Limit("MaxCertificates");
        if (bytes > Limits.CertificateBytes) throw Limit("MaxCertificateBytes");
        if (bytes > Limits.TotalCertificates - certificateBytes) throw Limit("MaxAggregateCertificateBytes");
        certificates++; certificateBytes += bytes;
    }
    internal void HashBytes(int count, int algorithms = 1)
    {
        long bytes = checked((long)count * algorithms);
        if (bytes > Limits.HashedBytes - hashed) throw Limit("MaxHashedBytes");
        Work(bytes); hashed += bytes;
    }
    internal void Add<T>(List<T> items, T value)
    {
        if (items.Count == items.Capacity)
        {
            int capacity = checked(Math.Max(4, items.Capacity * 2));
            if (capacity > Array.MaxLength) throw Limit("MaxAccountedStorageBytes");
            Reserve(checked(64L + capacity * (long)System.Runtime.CompilerServices.Unsafe.SizeOf<T>()));
            Work(capacity); items.Capacity = capacity;
        }
        Work(1); items.Add(value);
    }
    internal bool Equal(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right)
    {
        Work(1); if (left.Length != right.Length) return false;
        for (int at = 0; at < left.Length;)
        {
            int count = Math.Min(1024, left.Length - at); Work(count);
            if (!left.Slice(at, count).SequenceEqual(right.Slice(at, count))) return false;
            at += count;
        }
        return true;
    }
    public void Dispose() { long bytes = held; held = 0; release(bytes); }
}
