using System.Security.Cryptography;
using System.Runtime.InteropServices;

namespace OpenNetPdf;

internal static class PdfSecurityPassword
{
    internal static PdfSecurityPreparedPassword Prepare(ReadOnlySpan<char> input, int maxCodeUnits, PdfSecurityWork work)
    {
        work.Check();
        if (maxCodeUnits <= 0) throw new ArgumentOutOfRangeException("options");
        if (input.Length > maxCodeUnits) throw work.Limit("MaxPasswordCodeUnits");
        // Snapshot before examining characters or invoking normalization. Never
        // create immutable strings containing supplied or normalized credentials.
        long snapshotStorage = checked(64L + 2L * input.Length);
        work.Reserve(snapshotStorage);
        char[] snapshot = [];
        int[] normalized = [];
        long normalizedStorage = 0;
        byte[]? prepared = null;
        long preparedStorage = 0;
        try
        {
            Charge(work, 2L * input.Length); // allocation zeroing and eventual erasure
            snapshot = new char[input.Length];
            for (int at = 0; at < input.Length; at += 1024)
            {
                int count = Math.Min(1024, input.Length - at); Charge(work, count);
                input.Slice(at, count).CopyTo(snapshot.AsSpan(at, count));
            }
            // Printable ASCII (including empty) is already NFKC, contains no
            // mapping/prohibited/RandAL characters, and encodes byte-for-byte.
            // The complete pinned Unicode path remains below for other inputs.
            bool ascii = true;
            for (int i = 0; i < snapshot.Length; i++)
            {
                Charge(work, 1); char c = snapshot[i]; ascii &= c <= 0x7F;
                if (c is >= '\uD800' and <= '\uDBFF')
                {
                    if (++i >= snapshot.Length || snapshot[i] is < '\uDC00' or > '\uDFFF') throw Invalid();
                    Charge(work, 1);
                }
                else if (c is >= '\uDC00' and <= '\uDFFF') throw Invalid();
            }
            if (ascii)
            {
                foreach (char c in snapshot) { Charge(work, 1); if (c < 0x20 || c == 0x7F) throw Invalid(); }
                int count = Math.Min(127, snapshot.Length); long owned = 128L + count;
                work.Reserve(owned); preparedStorage = owned; Charge(work, 2L * count + 1);
                prepared = new byte[count];
                for (int i = 0; i < count; i++) { Charge(work, 1); prepared[i] = (byte)snapshot[i]; }
                work.Check(); var asciiResult = new PdfSecurityPreparedPassword(prepared, owned, work);
                prepared = null; preparedStorage = 0; return asciiResult;
            }
            using var tables = Unicode32Tables.Create(work);
            int used = 0;
            // Trusted pinned decomposition graph has bounded depth. Explicit
            // frames keep source scalar expansion separate from implied Hangul.
            work.Reserve(1024);
            Span<int> pending = stackalloc int[64];
            try
            {
                Charge(work, 128);
                for (int i = 0; i < snapshot.Length; i++)
                {
                    Charge(work, 1); int scalar = snapshot[i];
                    if (scalar is >= 0xD800 and <= 0xDBFF)
                    {
                        if (++i >= snapshot.Length || snapshot[i] is < '\uDC00' or > '\uDFFF') throw Invalid();
                        Charge(work, 1); scalar = 0x10000 + ((scalar - 0xD800) << 10) + snapshot[i] - 0xDC00;
                    }
                    else if (scalar is >= 0xDC00 and <= 0xDFFF) throw Invalid();
                    if (tables.Nothing(scalar)) continue;
                    if (tables.Space(scalar)) scalar = 0x20;
                    int depth = 0; pending[depth++] = scalar;
                    while (depth != 0)
                    {
                        Charge(work, 1); int cp = pending[--depth]; pending[depth] = 0;
                        if (cp is >= 0xAC00 and < 0xD7A4)
                        {
                            int syllable = cp - 0xAC00, trailing = syllable % 28;
                            Push(pending, ref depth, 0x1100 + syllable / 588, work); Push(pending, ref depth, 0x1161 + syllable % 588 / 28, work);
                            if (trailing != 0) Push(pending, ref depth, 0x11A7 + trailing, work);
                            // Hangul components are terminal. Append in source
                            // order directly instead of reversing this triple.
                            int count = trailing == 0 ? 2 : 3;
                            for (int p = depth - count; p < depth; p++) Append(pending[p]);
                            pending.Slice(depth - count, count).Clear(); depth -= count;
                            continue;
                        }
                        var decomposition = tables.Decomposition(cp);
                        if (!decomposition.IsEmpty)
                        {
                            for (int p = decomposition.Length - 1; p >= 0; p--) Push(pending, ref depth, decomposition[p], work);
                        }
                        else Append(cp);
                    }
                }
                pending.Clear();
            }
            finally { CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(pending)); work.Release(1024); }

            // Stable canonical ordering, stopping at every starter. Each move
            // is charged: adversarial combining runs cannot hide quadratic work.
            for (int i = 1; i < used; i++)
            {
                int cp = normalized[i], cc = tables.CombiningClass(cp);
                if (cc == 0) continue;
                int target = i;
                while (target > 0 && tables.CombiningClass(normalized[target - 1]) > cc)
                { Charge(work, 1); normalized[target] = normalized[target - 1]; target--; }
                normalized[target] = cp;
            }
            int length = used;
            if (length != 0)
            {
                int starterPosition = 0, starter = normalized[0], lastClass = tables.CombiningClass(starter);
                length = 1;
                for (int i = 1; i < used; i++)
                {
                    Charge(work, 1); int cp = normalized[i], cc = tables.CombiningClass(cp);
                    int composite = lastClass == 0 || lastClass < cc ? tables.Compose(starter, cp) : -1;
                    if (composite >= 0) { normalized[starterPosition] = starter = composite; }
                    else
                    {
                        if (cc == 0) { starterPosition = length; starter = cp; }
                        normalized[length++] = cp; lastClass = cc;
                    }
                }
            }
            bool randAl = false, leftToRight = false;
            int utf8Bytes = 0;
            for (int i = 0; i < length; i++)
            {
                Charge(work, 1); int cp = normalized[i];
                if (tables.Prohibited(cp)) throw Invalid();
                randAl |= tables.RandAl(cp); leftToRight |= tables.L(cp);
                int bytes = cp < 0x80 ? 1 : cp < 0x800 ? 2 : cp < 0x10000 ? 3 : 4;
                utf8Bytes = Math.Min(127, utf8Bytes + bytes);
            }
            if (randAl && (leftToRight || !tables.RandAl(normalized[0]) || !tables.RandAl(normalized[length - 1]))) throw Invalid();
            // Encode the complete normalized sequence as a byte stream, retaining
            // its first 127 bytes verbatim (possibly ending inside a scalar).
            long outputStorage = checked(128L + utf8Bytes); work.Reserve(outputStorage); preparedStorage = outputStorage;
            Charge(work, 2L * utf8Bytes + 1);
            prepared = new byte[utf8Bytes]; int output = 0;
            Span<byte> encoded = stackalloc byte[4];
            for (int i = 0; i < length; i++)
            {
                Charge(work, 12); int cp = normalized[i], n;
                if (cp < 0x80) { encoded[0] = (byte)cp; n = 1; }
                else if (cp < 0x800) { encoded[0] = (byte)(0xC0 | cp >> 6); encoded[1] = (byte)(0x80 | cp & 63); n = 2; }
                else if (cp < 0x10000)
                {
                    encoded[0] = (byte)(0xE0 | cp >> 12); encoded[1] = (byte)(0x80 | cp >> 6 & 63);
                    encoded[2] = (byte)(0x80 | cp & 63); n = 3;
                }
                else
                {
                    encoded[0] = (byte)(0xF0 | cp >> 18); encoded[1] = (byte)(0x80 | cp >> 12 & 63);
                    encoded[2] = (byte)(0x80 | cp >> 6 & 63); encoded[3] = (byte)(0x80 | cp & 63); n = 4;
                }
                int take = Math.Min(n, prepared.Length - output);
                encoded[..take].CopyTo(prepared.AsSpan(output)); output += take;
                CryptographicOperations.ZeroMemory(encoded);
            }
            work.Check(); var result = new PdfSecurityPreparedPassword(prepared, preparedStorage, work);
            prepared = null; preparedStorage = 0; return result;

            void Append(int cp)
            {
                Charge(work, 1);
                if (used == normalized.Length)
                {
                    int next = normalized.Length == 0 ? 32 : normalized.Length <= Array.MaxLength / 2 ? normalized.Length * 2 : Array.MaxLength;
                    if (next <= normalized.Length) throw work.Limit("MaxAccountedStorageBytes");
                    long nextStorage = checked(64L + 4L * next); work.Reserve(nextStorage);
                    int[] replacement = [];
                    try
                    {
                        Charge(work, 2L * next);
                        replacement = new int[next];
                        for (int at = 0; at < used; at += 1024)
                        {
                            int count = Math.Min(1024, used - at); Charge(work, count);
                            normalized.AsSpan(at, count).CopyTo(replacement.AsSpan(at, count));
                        }
                    }
                    catch { Zero(replacement); work.Release(nextStorage); throw; }
                    Zero(normalized); if (normalizedStorage != 0) work.Release(normalizedStorage);
                    normalized = replacement; normalizedStorage = nextStorage;
                }
                normalized[used++] = cp;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(snapshot.AsSpan())); work.Release(snapshotStorage);
            Zero(normalized); if (normalizedStorage != 0) work.Release(normalizedStorage);
            if (prepared is not null) CryptographicOperations.ZeroMemory(prepared);
            if (preparedStorage != 0) work.Release(preparedStorage);
        }
    }

    internal static void Charge(PdfSecurityWork work, long count)
    {
        while (count > 0) { work.Check(); long next = Math.Min(1024, count); work.Work(next); count -= next; }
    }
    private static void Push(Span<int> pending, ref int depth, int cp, PdfSecurityWork work)
    {
        if (depth == pending.Length) throw new InvalidOperationException("Pinned Unicode decomposition depth exceeded.");
        Charge(work, 1); pending[depth++] = cp;
    }
    private static void Zero(int[] values) => CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(values.AsSpan()));
    private static ArgumentException Invalid() => new("The password does not satisfy the required Unicode preparation profile.", "options");
}
