using System.Buffers.Binary;

namespace OpenNetPdf;

// Validation-only native profile parser. Validate includes the envelope, all
// selected tag structures and role admission; it never invokes a CMM.
internal static partial class IccProfileData
{
    private sealed partial class Reader(ReadOnlyMemory<byte> profile, IccProfileBudget budget) : IDisposable
    {
        private ReadOnlyMemory<byte> data = profile;
        private Tag[] tags = [];
        private long storage;
        private int major, minor, bugfix, components;
        private uint profileClass, pcs;
        private readonly record struct Tag(uint Signature, int Offset, int Length);

        internal void ReadEnvelope()
        {
            budget.Check();
            if (data.Length > budget.Limits.MaxIccProfileBytes) throw budget.Limit("MaxIccProfileBytes");
            Range(0, 132);
            if (U32(0) != data.Length || U32(36) != Sig("acsp")) throw budget.Malformed(0);
            major = Byte(8); var revision = Byte(9); minor = revision >> 4; bugfix = revision & 15;
            if (minor > 9 || bugfix > 9) throw budget.Malformed(9);
            Zero(10, 2);
            if (major is not (2 or 4) || minor > (major == 2 ? 4 : 2)) throw budget.Unsupported(8);
            profileClass = U32(12);
            if (profileClass != Sig("scnr") && profileClass != Sig("mntr") && profileClass != Sig("prtr") && profileClass != Sig("spac"))
                throw budget.Unsupported(12);
            var color = U32(16);
            components = color == Sig("GRAY") ? 1 : color == Sig("RGB ") ? 3 : color == Sig("CMYK") ? 4 : 0;
            if (components == 0) throw budget.Unsupported(16);
            pcs = U32(20);
            if (pcs != Sig("XYZ ") && pcs != Sig("Lab ")) throw budget.Malformed(20);
            Date(24);
            var platform = U32(40);
            if (platform != 0 && platform != Sig("APPL") && platform != Sig("MSFT") && platform != Sig("SGI ")
                && platform != Sig("SUNW") && !(major == 2 && platform == Sig("TGNT"))) throw budget.Unsupported(40);
            if ((U32(44) & 0x0000FFFC) != 0 || (U32(60) & 0xFFFFFFF0) != 0 || U32(64) > 3)
                throw budget.Malformed(44);
            if (U32(68) != 0x0000F6D6 || U32(72) != 0x00010000 || U32(76) != 0x0000D32D)
                throw budget.Malformed(68);
            // v2's tail is reserved; v4's profile ID is inert retained metadata.
            Zero(major == 2 ? 84 : 100, major == 2 ? 44 : 28);
            var count = U32(128);
            if (count > budget.Limits.MaxIccTags) throw budget.Limit("MaxIccTags");
            if (count == 0) throw budget.Malformed(128);
            var directoryEnd = 132L + 12L * count; Range(0, directoryEnd);
            var bytes = 64L + 16L * count; budget.Reserve(bytes); storage += bytes;
            budget.Work(count); tags = new Tag[(int)count];
            for (var i = 0; i < tags.Length; i++)
            {
                budget.Work(); var at = 132 + 12 * i; var offset = U32(at + 4); var length = U32(at + 8);
                if (offset < directoryEnd || (offset & 3) != 0 || length < 8) throw budget.Malformed(at);
                Range(offset, length); Zero((int)offset + 4, 4);
                tags[i] = new(U32(at), (int)offset, (int)length);
            }
            Sort(false);
            for (var i = 1; i < tags.Length; i++)
            { budget.Work(); if (tags[i - 1].Signature == tags[i].Signature) throw budget.Malformed(128); }
            Sort(true);
            long end = directoryEnd; Tag? previous = null;
            foreach (var tag in tags)
            {
                budget.Work();
                if (previous is { } shared && shared.Offset == tag.Offset && shared.Length == tag.Length) continue;
                if (tag.Offset < end) throw budget.Malformed(tag.Offset);
                if (major == 4)
                {
                    if (tag.Offset != (end + 3) / 4 * 4) throw budget.Malformed(tag.Offset);
                    Zero((int)end, tag.Offset - (int)end);
                }
                end = (long)tag.Offset + tag.Length; previous = tag;
            }
            if (major == 4)
            {
                if (data.Length != (end + 3) / 4 * 4) throw budget.Malformed(end);
                Zero((int)end, data.Length - (int)end);
            }
        }

        // Two in-place bounded heapsorts: signatures first, then byte intervals.
        // No reliance on directory order or uncharged comparer/sort allocations.
        private void Sort(bool offsets)
        {
            for (var root = tags.Length / 2 - 1; root >= 0; root--) Sift(root, tags.Length);
            for (var end = tags.Length - 1; end > 0; end--)
            { budget.Work(); (tags[0], tags[end]) = (tags[end], tags[0]); Sift(0, end); }
            void Sift(int root, int end)
            {
                while ((long)root * 2 + 1 < end)
                {
                    budget.Work(); var child = root * 2 + 1;
                    if (child + 1 < end && Compare(tags[child], tags[child + 1]) < 0) child++;
                    if (Compare(tags[root], tags[child]) >= 0) return;
                    (tags[root], tags[child]) = (tags[child], tags[root]); root = child;
                }
            }
            int Compare(Tag a, Tag b)
            {
                budget.Work();
                if (!offsets) return a.Signature.CompareTo(b.Signature);
                var order = a.Offset.CompareTo(b.Offset); return order != 0 ? order : a.Length.CompareTo(b.Length);
            }
        }
        private void Range(long at, long length)
        { if (at < 0 || length < 0 || at > data.Length || length > data.Length - at) throw budget.Malformed(at); }
        private int Byte(int at) { Range(at, 1); budget.Work(); return data.Span[at]; }
        private ushort U16(int at) { Range(at, 2); budget.Work(); return BinaryPrimitives.ReadUInt16BigEndian(data.Span.Slice(at, 2)); }
        private uint U32(int at) { Range(at, 4); budget.Work(); return BinaryPrimitives.ReadUInt32BigEndian(data.Span.Slice(at, 4)); }
        private int I32(int at) => unchecked((int)U32(at));
        private void Zero(int at, int length)
        { Range(at, length); for (var i = 0; i < length; i++) if (Byte(at + i) != 0) throw budget.Malformed(at + i); }
        private void Date(int at)
        {
            var year = U16(at); var month = U16(at + 2); var day = U16(at + 4);
            var leap = year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);
            var days = month == 2 ? (leap ? 29 : 28) : month is 4 or 6 or 9 or 11 ? 30 : 31;
            if (year == 0 || month is < 1 or > 12 || day < 1 || day > days
                || U16(at + 6) > 23 || U16(at + 8) > 59 || U16(at + 10) > 59) throw budget.Malformed(at);
        }
        public void Dispose()
        { data = default; tags = []; var bytes = storage; storage = 0; if (bytes != 0) budget.Release(bytes); }
    }
    private static uint Sig(string text) => ((uint)text[0] << 24) | ((uint)text[1] << 16) | ((uint)text[2] << 8) | text[3];
}
