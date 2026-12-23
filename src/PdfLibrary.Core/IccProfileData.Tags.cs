namespace PdfLibrary;

internal static partial class IccProfileData
{
    private sealed partial class Reader
    {
        private int At(Tag tag, long relative, long length)
        {
            if (relative < 0 || length < 0 || relative > tag.Length || length > tag.Length - relative)
                throw budget.Malformed(tag.Offset);
            return tag.Offset + (int)relative;
        }
        private uint Word(Tag tag, long relative) => U32(At(tag, relative, 4));
        private ushort Half(Tag tag, long relative) => U16(At(tag, relative, 2));
        private void Size(Tag tag, long required)
        { if (tag.Length != required) throw budget.Malformed(tag.Offset); }
        private void Type(Tag tag, string expected)
        { if (Word(tag, 0) != Sig(expected)) throw budget.Unsupported(tag.Offset); }
        private Tag? Find(string signature)
        {
            var wanted = Sig(signature);
            foreach (var tag in tags) { budget.Work(); if (tag.Signature == wanted) return tag; }
            return null;
        }
        private Tag Required(string signature) => Find(signature) ?? throw budget.Malformed(128);

        // Returns inverse eligibility; every admitted curve has a forward descriptor.
        // Curve entries stay borrowed and are never expanded/evaluated as a CMM.
        private bool Curve(Tag tag)
        {
            var type = Word(tag, 0);
            if (type == Sig("curv"))
            {
                var count = Word(tag, 8);
                if (count > budget.Limits.MaxIccCurveSamples) throw budget.Limit("MaxIccCurveSamples");
                Size(tag, 12L + count * 2L); budget.Entries(count);
                if (count == 0) return true;
                var first = Half(tag, 12); var previous = first; var direction = 0; var monotonic = true;
                for (var i = 1L; i < count; i++)
                {
                    var value = Half(tag, 12 + i * 2);
                    var difference = Math.Sign((int)value - previous);
                    if (difference == 0 || direction != 0 && difference != direction) monotonic = false;
                    if (direction == 0) direction = difference;
                    previous = value;
                }
                return count == 1 ? first > 0 : monotonic && direction != 0;
            }
            if (type != Sig("para") || major != 4) throw budget.Unsupported(tag.Offset);
            var function = Half(tag, 8); Zero(At(tag, 10, 2), 2);
            var parameters = function switch { 0 => 1, 1 => 3, 2 => 4, 3 => 5, 4 => 7, _ => 0 };
            if (parameters == 0) throw budget.Unsupported(tag.Offset + 8);
            Size(tag, 12 + parameters * 4); budget.Entries(parameters);
            Span<int> coefficients = stackalloc int[7]; coefficients.Clear();
            for (var i = 0; i < parameters; i++) coefficients[i] = I32(At(tag, 12 + i * 4, 4));
            return ParametricCurve(tag, function, coefficients);
        }

        private void Xyz(Tag tag, bool single)
        {
            Type(tag, "XYZ ");
            if (tag.Length < 20 || (tag.Length - 8) % 12 != 0 || single && tag.Length != 20)
                throw budget.Malformed(tag.Offset);
            var count = (tag.Length - 8) / 4; budget.Entries(count);
            for (var i = 0; i < count; i++) _ = I32(At(tag, 8 + 4L * i, 4));
        }
        private void Adaptation(Tag tag)
        {
            Type(tag, "sf32"); Size(tag, 44); budget.Entries(9);
            // Integer determinant preserves exact s15Fixed16 singularity and
            // fits Int128 (three signed32 products and six summed terms).
            var a = (Int128)I32(At(tag, 8, 4)); var b = (Int128)I32(At(tag, 12, 4));
            var c = (Int128)I32(At(tag, 16, 4)); var d = (Int128)I32(At(tag, 20, 4));
            var e = (Int128)I32(At(tag, 24, 4)); var f = (Int128)I32(At(tag, 28, 4));
            var g = (Int128)I32(At(tag, 32, 4)); var h = (Int128)I32(At(tag, 36, 4));
            var i = (Int128)I32(At(tag, 40, 4)); budget.Work(32);
            if (a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g) == 0)
                throw budget.Malformed(tag.Offset);
        }
        private void Ascii(Tag tag, long relative, long count, bool terminated)
        {
            var start = At(tag, relative, count);
            if (terminated && (count == 0 || Byte(start + (int)count - 1) != 0)) throw budget.Malformed(start);
            for (var i = 0; i < count; i++) if (Byte(start + i) > 127) throw budget.Malformed(start + i);
        }
        private void Unicode(Tag tag, long relative, long bytes, bool terminated)
        {
            var start = At(tag, relative, bytes);
            if ((bytes & 1) != 0 || terminated && (bytes == 0 || U16(start + (int)bytes - 2) != 0))
                throw budget.Malformed(start);
            for (var i = 0; i < bytes; i += 2)
            {
                var value = U16(start + i);
                if (value is >= 0xDC00 and <= 0xDFFF) throw budget.Malformed(start + i);
                if (value is < 0xD800 or > 0xDBFF) continue;
                if (i + 4 > bytes || U16(start + i + 2) is < 0xDC00 or > 0xDFFF) throw budget.Malformed(start + i);
                i += 2;
            }
        }
        private void Description(Tag tag)
        {
            Type(tag, "desc"); var ascii = Word(tag, 8); Ascii(tag, 12, ascii, true);
            var unicodeStart = 12L + ascii; _ = Word(tag, unicodeStart);
            var unicode = Word(tag, unicodeStart + 4); Unicode(tag, unicodeStart + 8, unicode * 2L, unicode != 0);
            var scriptStart = unicodeStart + 8 + unicode * 2L;
            var script = Half(tag, scriptStart); var count = Byte(At(tag, scriptStart + 2, 1));
            Size(tag, scriptStart + 70);
            if (count > 67) throw budget.Malformed(tag.Offset);
            if (count != 0)
            {
                if (Byte(At(tag, scriptStart + 2 + count, 1)) != 0) throw budget.Malformed(tag.Offset);
                // Macintosh Roman has a mapping for each non-NUL byte. Other
                // selected encodings require their own explicit grammar.
                if (script != 0) throw budget.Unsupported(tag.Offset);
                for (var i = 0; i < count - 1; i++) _ = Byte(At(tag, scriptStart + 3 + i, 1));
            }
        }
        private void Localized(Tag tag)
        {
            Type(tag, "mluc"); var count = Word(tag, 8);
            if (Word(tag, 12) != 12) throw budget.Malformed(tag.Offset);
            var strings = 16L + count * 12L; At(tag, 0, strings); budget.Entries(count);
            for (var i = 0L; i < count; i++)
            {
                var record = 16L + i * 12; budget.Work();
                for (var code = 0; code < 4; code++)
                {
                    var value = Byte(At(tag, record + code, 1));
                    if (value != 0 && value is not (>= 65 and <= 90) and not (>= 97 and <= 122))
                        throw budget.Malformed(tag.Offset);
                }
                var length = Word(tag, record + 4); var offset = Word(tag, record + 8);
                if (offset < strings) throw budget.Malformed(tag.Offset);
                Unicode(tag, offset, length, false);
            }
        }
        private void Text(Tag tag)
        { Type(tag, "text"); Ascii(tag, 8, tag.Length - 8, true); }
    }
}
