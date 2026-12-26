using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SecurityReadSample
{
    // Original deterministic teaching input, not a production encryption writer.
    // Fixed keys, salts and IVs intentionally make this unsuitable for real data.
    internal sealed record SignaturePrefixFacts(int Root, int Pages, int Info, int Encrypt,
        int NextObject, long Xref, string IdentifierHex, string CatalogEntries);

    internal static byte[] SignaturePrefix(CancellationToken token, Action<SignaturePrefixFacts> facts) =>
        Source("user", token, producerFacts: facts);

    private static byte[] Source(string recipe, CancellationToken token, int permissionWord = -4,
        Action<SignaturePrefixFacts>? producerFacts = null)
    {
        token.ThrowIfCancellationRequested();
        int revision=IsRevision5(recipe)?5:6;
        recipe=BaseRecipe(recipe);
        if(recipe=="one-hash-round")recipe="user";
        byte[] password = recipe is "absent-empty-user" or "explicit-empty-user" ? []
            : recipe == "unicode-mapped" ? Encoding.UTF8.GetBytes("IX")
            : recipe == "byte-truncation" ? TruncatedTeachingPassword()
            : Encoding.UTF8.GetBytes("sample-user");
        byte[] owner = Encoding.UTF8.GetBytes("sample-owner");
        byte[] key = Enumerable.Range(1, 32).Select(value => (byte)value).ToArray();
        byte[] userSalt = Enumerable.Range(32, 16).Select(value => (byte)value).ToArray();
        byte[] ownerSalt = Enumerable.Range(64, 16).Select(value => (byte)value).ToArray();
        byte[] user = [], userKey = [], ownerEntry = [], ownerKey = [], permissions = [], content = [], title = [];
        long work = 0;
        try {
            user = Entry(password, userSalt, []);
            userKey = WrappedKey(password, userSalt, []);
            ownerEntry = Entry(owner, ownerSalt, user);
            ownerKey = WrappedKey(owner, ownerSalt, user);
            byte[] clearPerms = [252, 255, 255, 255, 255, 255, 255, 255, 84, 97, 100, 98, 17, 34, 51, 68];
            BinaryPrimitives.WriteInt32LittleEndian(clearPerms, permissionWord);
            if(recipe=="mixed-metadata-clear")clearPerms[8]=70;
            try {
                using var aes = Aes.Create(); aes.Key = key;
                permissions = aes.EncryptEcb(clearPerms, PaddingMode.None);
            }
            finally { CryptographicOperations.ZeroMemory(clearPerms); }
            if (recipe == "bad-permissions") permissions[0] ^= 128;
            content = Encrypted(".15 .4 .85 rg 10 10 220 160 re f .9 .2 .1 rg 50 40 140 100 re f\n", 96,
                recipe == "bad-padding");
            title = Encrypted("Fixed encrypted teaching page", 112, false);
            bool indirectFilter=recipe=="indirect-filter-metadata";
            string filterName=recipe=="named-filter"?"PageCF":"StdCF";
            string encryption=Encryption((indirectFilter?" /CF 7 0 R":" /CF << /"+filterName+" << /CFM /AESV3 /Length 32 /AuthEvent /"
                +(recipe=="efopen"?"EFOpen":"DocOpen")+" >> >>")+" /StmF /"+filterName+" /StrF /"+filterName);
            if(recipe.StartsWith("mixed-",StringComparison.Ordinal))
                return MixedSource(recipe,revision,Encryption,(clear,seed)=>EncryptedBytes(clear,seed,false),Charge,token);
            if(recipe is "object-stream" or "object-stream-owner")
                return ObjectStreamSource(content,encryption,revision,(clear,seed)=>Encrypted(clear,seed,false),Charge,token);
            if(recipe is "font-image" or "import-font-image")return FontImageSource(encryption,title,
                revision,(clear,seed)=>EncryptedBytes(clear,seed,false),Charge,token,recipe=="import-font-image");
            using var output = new MemoryStream(new byte[65536], true); output.SetLength(0);
            var offsets = new List<long>(8) { 0 };
            Write("%PDF-1.7\n");
            output.Write([37,226,227,207,211,10]);
            bool navigation=recipe=="import-navigation";
            string catalogEntries="/Type /Catalog /Pages 2 0 R /Extensions << /ADBE << /BaseVersion /1.7 /ExtensionLevel "+Number(revision==5?3:8)+" >> >>"
                +(navigation?" /Dests << /Start [3 0 R /Fit] >> /Outlines 7 0 R":"");
            Object("<< "+catalogEntries+" >>");
            Object("<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Object("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 180] /Resources << >> /Contents 4 0 R"
                +(navigation?" /Annots [9 0 R]":"")+" >>");
            Begin(); Write("<< /Length " + Number(content.Length) + " >>\nstream\n");
            output.Write(content); Write("\nendstream\nendobj\n");
            // Direct Encrypt is trailer-local; object 5 is an unused null,
            // preserving the fixed Info object number without another descriptor.
            Object(recipe=="direct-encrypt"?"null":encryption);
            Object("<< /Title <" + Convert.ToHexString(title) + "> >>");
            if(navigation)
            {
                Object("<< /Type /Outlines /First 8 0 R /Last 8 0 R /Count 1 >>");
                Object("<< /Title <"+Convert.ToHexString(title)+"> /Parent 7 0 R /Dest /Start >>");
                Object("<< /Type /Annot /Subtype /Link /Rect [10 10 40 20] /Border [0 0 0] /Dest /Start >>");
            }
            if(indirectFilter)
            {
                Object("<< /StdCF 8 0 R >>");
                Object("<< /Type /CryptFilter /CFM 9 0 R /Length 10 0 R /AuthEvent 11 0 R >>");
                Object("/AESV3");Object("32");Object("/DocOpen");
            }
            long xref = output.Position;
            Write("xref\n0 " + Number(offsets.Count) + "\n0000000000 65535 f \n");
            for (int i = 1; i < offsets.Count; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            const string identifierHex="00112233445566778899AABBCCDDEEFF";
            Write("trailer\n<< /Size " + Number(offsets.Count) + " /Root 1 0 R /Info 6 0 R /Encrypt "
                +(recipe=="direct-encrypt"?encryption:"5 0 R")
                +" /ID [<"+identifierHex+"><"+identifierHex+">] >>\nstartxref\n" + Number(xref) + "\n%%EOF\n");
            producerFacts?.Invoke(new(1,2,6,5,offsets.Count,xref,identifierHex,catalogEntries));
            token.ThrowIfCancellationRequested(); return output.ToArray();

            void Begin() { token.ThrowIfCancellationRequested(); offsets.Add(output.Position); Write(Number(offsets.Count - 1) + " 0 obj\n"); }
            void Object(string body) { Begin(); Write(body + "\nendobj\n"); }
            void Write(string value) { token.ThrowIfCancellationRequested(); output.Write(Encoding.ASCII.GetBytes(value)); }
            string Encryption(string configuration)=>"<< /Filter /Standard /V 5 /R "+Number(revision)
                +(indirectFilter?"":" /Length 256")+" /P "+Number(permissionWord)+" /EncryptMetadata "+(recipe=="mixed-metadata-clear"?"false":"true")
                +configuration+" /U <"+Convert.ToHexString(user)+"> /UE <"+Convert.ToHexString(userKey)
                +"> /O <"+Convert.ToHexString(ownerEntry)+"> /OE <"+Convert.ToHexString(ownerKey)
                +"> /Perms <"+Convert.ToHexString(permissions)+"> >>";
        }
        finally {
            foreach (var bytes in new[] { password, owner, key, userSalt, ownerSalt, user, userKey, ownerEntry,
                ownerKey, permissions, content, title }) CryptographicOperations.ZeroMemory(bytes);
        }

        static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
        static byte[] TruncatedTeachingPassword() {
            byte[] complete=Encoding.UTF8.GetBytes(new string('A',126)+"é");
            try{return complete[..127];}
            finally{CryptographicOperations.ZeroMemory(complete);}
        }
        byte[] Entry(byte[] prepared, byte[] salts, byte[] userData) {
            byte[] hash = Hash(prepared, salts.AsSpan(0, 8), userData);
            try { byte[] result = new byte[48]; hash.CopyTo(result, 0); salts.CopyTo(result, 32); return result; }
            finally { CryptographicOperations.ZeroMemory(hash); }
        }
        byte[] WrappedKey(byte[] prepared, byte[] salts, byte[] userData) {
            byte[] wrapping = Hash(prepared, salts.AsSpan(8, 8), userData);
            try { using var aes = Aes.Create(); aes.Key = wrapping; return aes.EncryptCbc(key, new byte[16], PaddingMode.None); }
            finally { CryptographicOperations.ZeroMemory(wrapping); }
        }
        byte[] Encrypted(string value, byte seed, bool badPadding) {
            byte[] clear=Encoding.ASCII.GetBytes(value);
            try{return EncryptedBytes(clear,seed,badPadding);}
            finally{CryptographicOperations.ZeroMemory(clear);}
        }
        byte[] EncryptedBytes(byte[] clear,byte seed,bool badPadding) {
            byte[] iv = new byte[16], encoded = [];
            for (int i = 0; i < iv.Length; i++) iv[i] = (byte)(seed + i);
            try {
                using var aes = Aes.Create(); aes.Key = key;
                if (badPadding) {
                    byte[] invalid = new byte[checked((clear.Length / 16 + 1) * 16)]; clear.CopyTo(invalid, 0);
                    try { encoded = aes.EncryptCbc(invalid, iv, PaddingMode.None); }
                    finally { CryptographicOperations.ZeroMemory(invalid); }
                }
                else encoded = aes.EncryptCbc(clear, iv, PaddingMode.PKCS7);
                byte[] result = new byte[checked(16 + encoded.Length)]; iv.CopyTo(result, 0); encoded.CopyTo(result, 16); return result;
            }
            finally { CryptographicOperations.ZeroMemory(iv); CryptographicOperations.ZeroMemory(encoded); }
        }
        byte[] Hash(byte[] prepared, ReadOnlySpan<byte> salt, byte[] userData) {
            byte[] initial = new byte[checked(prepared.Length + salt.Length + userData.Length)], k = [];
            prepared.CopyTo(initial, 0); salt.CopyTo(initial.AsSpan(prepared.Length)); userData.CopyTo(initial, prepared.Length + salt.Length);
            try {
                Charge(initial.Length); k = SHA256.HashData(initial);
                if(revision==5)return k[..32]; // Historical EL3 uses this one digest, without the R6 loop.
                for (int round = 1; round <= 288; round++) {
                    int unit = checked(prepared.Length + k.Length + userData.Length);
                    byte[] repeated = new byte[checked(unit * 64)], encrypted = [], next = [], aesKey = k[..16];
                    try {
                        Charge(checked(3L * repeated.Length));
                        for (int i = 0; i < 64; i++) {
                            token.ThrowIfCancellationRequested(); int at = i * unit;
                            prepared.CopyTo(repeated, at); k.CopyTo(repeated, at + prepared.Length);
                            userData.CopyTo(repeated, at + prepared.Length + k.Length);
                        }
                        using (var aes = Aes.Create()) { aes.Key = aesKey; encrypted = aes.EncryptCbc(repeated, k.AsSpan(16, 16), PaddingMode.None); }
                        token.ThrowIfCancellationRequested(); int sum = 0;
                        for (int i = 0; i < 16; i++) sum += encrypted[i];
                        next = (sum % 3) switch { 0 => SHA256.HashData(encrypted), 1 => SHA384.HashData(encrypted), _ => SHA512.HashData(encrypted) };
                        bool stop = round >= 64 && encrypted[^1] <= round - 32;
                        CryptographicOperations.ZeroMemory(k); k = next; next = [];
                        if (stop) return k[..32];
                    }
                    finally {
                        CryptographicOperations.ZeroMemory(repeated); CryptographicOperations.ZeroMemory(encrypted);
                        CryptographicOperations.ZeroMemory(next); CryptographicOperations.ZeroMemory(aesKey);
                    }
                }
                throw new InvalidOperationException("The fixed teaching source exceeded its round ceiling.");
            }
            finally { CryptographicOperations.ZeroMemory(initial); CryptographicOperations.ZeroMemory(k); }
        }
        void Charge(long amount) {
            token.ThrowIfCancellationRequested(); work = checked(work + amount);
            if (work > 134217728) throw new InvalidOperationException("The fixed teaching source exceeded its work allowance.");
        }
    }
}
