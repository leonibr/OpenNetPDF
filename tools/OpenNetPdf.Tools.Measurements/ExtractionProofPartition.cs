using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Encodings.Web;

internal static class ExtractionProofPartition
{
    internal const string IndexHash = "F774EAAE4914FA2FC640D53EFBB2CC52D44C51C6883C62677FEAEC74A19356C8";
    internal const string SemanticHash = "34F7A96F15530EB447F6DE80997B6EBA15CF1051A4A155CD85908D5C25934EF6";
    internal static readonly string[] Profiles = ["simple-short", "identity-short", "form-short", "simple-long", "identity-long", "form-repeated"];
    private static readonly JsonSerializerOptions Strings = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    internal static JsonElement Validate(Func<string, byte[]> read)
    {
        void Require(bool value) => MultipageEvidence.Require(value);
        var indexBytes = read("extraction-proof-partition-index.json");
        Require(indexBytes.Length is > 0 and <= 4194304);
        using var indexDocument = JsonDocument.Parse(indexBytes); var index = indexDocument.RootElement;
        Require(index.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal).SetEquals(new[]
        {
            "representation", "originalProof", "canonicalEncoding", "canonicalCombinedSemanticBytes", "canonicalCombinedSemanticSha256",
            "rootFieldOrder", "profileOrder", "expectedDomains", "parts", "partBytesTotal", "fileLimitBytes", "archiveAggregateLimitBytes", "producerSha256"
        }) && index.EnumerateObject().Count() == 13);
        Require(index.GetProperty("representation").GetString() == "I12-lossless-per-profile-proof-v1" &&
            index.GetProperty("originalProof").GetProperty("bytes").GetInt32() == 14446595 &&
            index.GetProperty("originalProof").GetProperty("sha256").GetString() == "C646990298047C35DEE927D51142C53A0F12950EE9292403D46B4E7BE189A8B4" &&
            index.GetProperty("canonicalCombinedSemanticSha256").GetString() == SemanticHash &&
            index.GetProperty("fileLimitBytes").GetInt32() == 4194304 && index.GetProperty("archiveAggregateLimitBytes").GetInt32() == 67108864);
        Require(index.GetProperty("profileOrder").EnumerateArray().Select(row => row.GetString()).SequenceEqual(Profiles));
        var parts = index.GetProperty("parts").EnumerateArray().ToArray(); Require(parts.Length == 7);
        var domains = index.GetProperty("expectedDomains").EnumerateArray().ToArray(); Require(domains.Length == 6);
        var sharedIdentity = parts[0];
        Require(sharedIdentity.GetProperty("role").GetString() == "shared" && sharedIdentity.GetProperty("profile").ValueKind == JsonValueKind.Null &&
            sharedIdentity.GetProperty("ordinal").GetInt32() == 0 && sharedIdentity.GetProperty("path").GetString() == "extraction-proof-parts/shared.json" &&
            sharedIdentity.GetProperty("glyphExtent").ValueKind == JsonValueKind.Null && sharedIdentity.GetProperty("matchExtent").ValueKind == JsonValueKind.Null);
        long total = 0; long semanticBytes = 0;
        byte[] Part(JsonElement identity, string expectedPath)
        {
            Require(identity.GetProperty("path").GetString() == expectedPath);
            Require(identity.EnumerateObject().Count() == 8 && identity.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal)
                .SetEquals(new[] { "path", "role", "profile", "ordinal", "bytes", "sha256", "glyphExtent", "matchExtent" }));
            var length = identity.GetProperty("bytes").GetInt64(); Require(length is > 0 and <= 4194304 && total <= 67108864 - length);
            var bytes = read(expectedPath);
            Require(bytes.LongLength == length && Convert.ToHexString(SHA256.HashData(bytes)) == identity.GetProperty("sha256").GetString());
            total += length; return bytes;
        }
        using var sharedDocument = JsonDocument.Parse(Part(sharedIdentity, "extraction-proof-parts/shared.json"));
        var shared = sharedDocument.RootElement;
        var keys = index.GetProperty("rootFieldOrder").EnumerateArray().Select(row => row.GetString()!).ToArray();
        Require(keys.Length == shared.EnumerateObject().Count() + 1 && keys.Distinct(StringComparer.Ordinal).Count() == keys.Length &&
            keys.Count(key => key == "profiles") == 1 && keys.Where(key => key != "profiles").ToHashSet(StringComparer.Ordinal)
                .SetEquals(shared.EnumerateObject().Select(property => property.Name)));
        using var combined = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Append(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value); Require(semanticBytes <= 67108864 - bytes.Length);
            semanticBytes += bytes.Length; combined.AppendData(bytes);
        }
        void Value(JsonElement value)
        {
            switch (value.ValueKind)
            {
                case JsonValueKind.Object:
                    Append("{"); var objectIndex = 0;
                    foreach (var property in value.EnumerateObject())
                    {
                        if (objectIndex++ != 0) Append(","); Append(JsonSerializer.Serialize(property.Name, Strings)); Append(":"); Value(property.Value);
                    }
                    Append("}"); break;
                case JsonValueKind.Array:
                    Append("["); var arrayIndex = 0;
                    foreach (var item in value.EnumerateArray()) { if (arrayIndex++ != 0) Append(","); Value(item); }
                    Append("]"); break;
                case JsonValueKind.String: Append(JsonSerializer.Serialize(value.GetString(), Strings)); break;
                case JsonValueKind.Number: Append(Number(value.GetRawText())); break;
                case JsonValueKind.True: Append("true"); break;
                case JsonValueKind.False: Append("false"); break;
                case JsonValueKind.Null: Append("null"); break;
                default: throw new InvalidDataException();
            }
        }
        Append("{");
        for (var keyIndex = 0; keyIndex < keys.Length; keyIndex++)
        {
            if (keyIndex != 0) Append(",");
            Append(JsonSerializer.Serialize(keys[keyIndex])); Append(":");
            if (keys[keyIndex] != "profiles") { Value(shared.GetProperty(keys[keyIndex])); continue; }
            Append("[");
            for (var profileIndex = 0; profileIndex < Profiles.Length; profileIndex++)
            {
                var name = Profiles[profileIndex]; var identity = parts[profileIndex + 1]; var domain = domains[profileIndex];
                Require(identity.GetProperty("role").GetString() == "profile" && identity.GetProperty("profile").GetString() == name &&
                    identity.GetProperty("ordinal").GetInt32() == profileIndex + 1 && domain.GetProperty("profile").GetString() == name);
                using var profileDocument = JsonDocument.Parse(Part(identity, "extraction-proof-parts/" + name + ".json"));
                var profile = profileDocument.RootElement;
                Require(profile.GetProperty("profile").GetString() == name);
                foreach (var (extentName, dataName, countName) in new[] { ("glyphExtent", "expectedGlyphs", "glyphCount"), ("matchExtent", "expectedMatches", "matchCount") })
                {
                    var extent = identity.GetProperty(extentName); var count = profile.GetProperty(dataName).GetArrayLength();
                    Require(extent.EnumerateObject().Count() == 2 && extent.GetProperty("start").GetInt32() == 0 &&
                        extent.GetProperty("count").GetInt32() == count && domain.GetProperty(countName).GetInt32() == count);
                }
                foreach (var (declared, actual) in new[] { ("glyphDigest", "expectedGlyphDigest"), ("matchDigest", "expectedMatchDigest"), ("inputSha256", "inputSha256") })
                    Require(domain.GetProperty(declared).GetString() == profile.GetProperty(actual).GetString());
                if (profileIndex != 0) Append(",");
                // One bounded part at a time; never materialize the complete original proof.
                Value(profile);
            }
            Append("]");
        }
        Append("}");
        Require(total == index.GetProperty("partBytesTotal").GetInt64() && total <= 67108864 - indexBytes.Length &&
            semanticBytes == index.GetProperty("canonicalCombinedSemanticBytes").GetInt64() &&
            Convert.ToHexString(combined.GetHashAndReset()) == SemanticHash);
        return index.Clone();
    }

    private static string Number(string raw)
    {
        // Exact decimal spelling normalization; no Double/Decimal rounding or large exponent allocation.
        if (raw.Length > 1024) throw new InvalidDataException();
        var negative = raw.StartsWith('-'); var value = negative ? raw[1..] : raw;
        var exponentAt = value.IndexOfAny(['e', 'E']); var exponent = 0;
        if (exponentAt >= 0)
        {
            var text = value[(exponentAt + 1)..];
            if (text.Length > 5 || !int.TryParse(text, out exponent) || exponent is < -1024 or > 1024) throw new InvalidDataException();
            value = value[..exponentAt];
        }
        var dot = value.IndexOf('.'); var position = (dot >= 0 ? dot : value.Length) + exponent;
        var digits = value.Replace(".", "", StringComparison.Ordinal);
        var leading = 0; while (leading < digits.Length && digits[leading] == '0') leading++;
        position -= leading; digits = digits[leading..].TrimEnd('0');
        if (digits.Length == 0) return "0";
        if (position is < -1024 or > 1024) throw new InvalidDataException();
        var result = position <= 0 ? "0." + new string('0', -position) + digits :
            position >= digits.Length ? digits + new string('0', position - digits.Length) : digits[..position] + "." + digits[position..];
        return negative ? "-" + result : result;
    }
}
