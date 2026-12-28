namespace OpenNetPdf;

internal readonly record struct JpegStructureLimits(int MaxDimension, long MaxPixels, int MaxMarkers);

// Structural envelope only: this does not decode entropy coefficients or pixels.
internal static class JpegStructure
{
    internal static JpegHeader Read(ReadOnlySpan<byte> bytes, PdfJpegOptions limits, Action<long> charge, string operation = "AddJpeg")
    {
        charge(20);
        Span<byte> tablesAndComponents = stackalloc byte[20];
        tablesAndComponents.Clear();
        charge(1);
        var structural = new JpegStructureLimits(limits.MaxDimension, limits.MaxPixels, limits.MaxMarkers);
        var reader = new Reader(bytes, structural, charge, tablesAndComponents, operation);
        return reader.Read();
    }

    internal static JpegHeader Read(int length, Func<int, int> readAt, JpegStructureLimits limits, Action<long> charge,
        Func<int, int, int>? skipEntropy = null)
    {
        charge(20);
        Span<byte> state = stackalloc byte[20]; state.Clear();
        charge(1);
        var reader = new Reader(length, readAt, limits, charge, state) { SkipEntropy = skipEntropy };
        return reader.Read();
    }

    private ref struct Reader
    {
        private readonly ReadOnlySpan<byte> bytes;
        private readonly Func<int, int>? readAt;
        private readonly int length;
        private readonly JpegStructureLimits limits;
        private readonly Action<long> charge;
        private readonly string operation;
        // IDs[0..3], H[3..6], V[6..9], Q[9..12], DQT[12..16], DC[16..18], AC[18..20].
        private readonly Span<byte> state;
        private int at, markers, width, height, components, covered, restartInterval, adobe = -1;
        private bool frame, jfif;

        internal Reader(ReadOnlySpan<byte> bytes, JpegStructureLimits limits, Action<long> charge, Span<byte> state, string operation = "AddJpeg")
        { this.bytes = bytes; length = bytes.Length; this.limits = limits; this.charge = charge; this.state = state; this.operation = operation; }

        internal Reader(int length, Func<int, int> readAt, JpegStructureLimits limits, Action<long> charge, Span<byte> state, string operation = "AddJpeg")
        { this.length = length; this.readAt = readAt; this.limits = limits; this.charge = charge; this.state = state; this.operation = operation; }

        internal JpegHeader Read()
        {
            if (Byte() != 0xFF || Byte() != 0xD8) throw Malformed(0);
            CountMarker(0);
            while (true)
            {
                var origin = at;
                if (Byte() != 0xFF) throw Malformed(origin);
                var marker = Byte();
                while (marker == 0xFF) marker = Byte();
                CountMarker(origin);
                if (marker == 0xD9)
                {
                    if (!frame || covered != components) throw Malformed(origin);
                    if (at != this.length) throw Unsupported(at);
                    return new(width, height, components, components == 1 ? 0 : adobe < 0 ? 1 : adobe);
                }
                if (marker is 0 or 0xD8 || marker is >= 0xD0 and <= 0xD7) throw Malformed(origin);
                if (marker == 0x01) throw Unsupported(origin);
                var length = Word();
                if (length < 2 || length - 2 > this.length - at) throw Malformed(origin);
                var end = at + length - 2;
                switch (marker)
                {
                    case 0xC0: Frame(end, origin); break;
                    case 0xDB: Quantization(end, origin); break;
                    case 0xC4: Huffman(end, origin); break;
                    case 0xDD:
                        if (end - at != 2) throw Malformed(origin);
                        restartInterval = Word(); break;
                    case 0xDA: Scan(end, origin); Entropy(); break;
                    case 0xE0: Application0(end, origin); break;
                    case 0xE1: throw Unsupported(origin);
                    case 0xE2:
                        if (Prefix(end, "ICC_PROFILE\0"u8)) throw Unsupported(origin);
                        Skip(end); break;
                    case 0xEE: Application14(end, origin); break;
                    case >= 0xE3 and <= 0xEF: Skip(end); break;
                    case 0xFE: Skip(end); break;
                    default: throw Unsupported(origin);
                }
            }
        }

        private void Frame(int end, int origin)
        {
            if (frame || end - at < 6) throw Malformed(origin);
            var precision = Byte();
            height = Word(); width = Word(); components = Byte();
            if (width == 0 || components == 0 || end - at != 3 * components) throw Malformed(origin);
            if (precision != 8 || components is not 1 and not 3 || height == 0) throw Unsupported(origin);
            if (width > limits.MaxDimension || height > limits.MaxDimension) throw Limit("MaxDimension", origin);
            if (checked((long)width * height) > limits.MaxPixels) throw Limit("MaxPixels", origin);
            _ = checked((long)width * height * components);
            for (var i = 0; i < components; i++)
            {
                var id = Byte(); var sampling = Byte(); var table = Byte();
                charge(1);
                if (jfif && id != i + 1) throw Malformed(origin);
                for (var j = 0; j < i; j++) { charge(1); if (state[j] == id) throw Malformed(origin); }
                var h = sampling >> 4; var v = sampling & 15;
                if (h is < 1 or > 4 || v is < 1 or > 4 || table > 3) throw Malformed(origin);
                state[i] = (byte)id; state[3 + i] = (byte)h; state[6 + i] = (byte)v; state[9 + i] = (byte)table;
            }
            frame = true;
        }

        private void Quantization(int end, int origin)
        {
            if (at == end) throw Malformed(origin);
            while (at < end)
            {
                var descriptor = Byte(); var precision = descriptor >> 4; var id = descriptor & 15;
                if (precision > 1 || id > 3 || end - at < 64 * (precision + 1)) throw Malformed(origin);
                if (precision != 0) throw Unsupported(origin);
                for (var i = 0; i < 64; i++) if (Byte() == 0) throw Malformed(origin);
                state[12 + id] = 1;
            }
        }

        private void Huffman(int end, int origin)
        {
            if (at == end) throw Malformed(origin);
            while (at < end)
            {
                var descriptor = Byte(); var kind = descriptor >> 4; var id = descriptor & 15;
                if (kind > 1 || id > 1 || end - at < 16) throw Malformed(origin);
                var remaining = 1; var symbols = 0;
                for (var i = 0; i < 16; i++)
                {
                    var count = Byte(); symbols += count;
                    remaining = 2 * remaining - count;
                    if (remaining <= 0) throw Malformed(origin); // Oversubscription or forbidden all-one code.
                }
                if (symbols == 0 || symbols > 256 || symbols > end - at) throw Malformed(origin);
                for (var i = 0; i < symbols; i++)
                {
                    var value = Byte();
                    if (kind == 0 ? value > 11 : (value & 15) > 10 || ((value & 15) == 0 && value is not 0 and not 0xF0))
                        throw Malformed(origin);
                }
                state[(kind == 0 ? 16 : 18) + id] = 1;
            }
        }

        private void Scan(int end, int origin)
        {
            if (!frame || at == end) throw Malformed(origin);
            var count = Byte();
            if (count < 1 || count > components || end - at != 2 * count + 3 || count > components - covered)
                throw Malformed(origin);
            var blocks = 0;
            for (var i = 0; i < count; i++)
            {
                var index = covered + i;
                var id = Byte(); var tables = Byte(); var dc = tables >> 4; var ac = tables & 15;
                if (id != state[index] || dc > 1 || ac > 1 || state[12 + state[9 + index]] == 0
                    || state[16 + dc] == 0 || state[18 + ac] == 0) throw Malformed(origin);
                blocks += state[3 + index] * state[6 + index];
            }
            if (count > 1 && blocks > 10) throw Malformed(origin);
            if (Byte() != 0 || Byte() != 63 || Byte() != 0) throw Malformed(origin);
            covered += count;
        }

        internal Func<int, int, int>? SkipEntropy { get; init; }

        private void Entropy()
        {
            var expectedRestart = 0;
            while (true)
            {
                if (SkipEntropy is not null) at += SkipEntropy(at, length - at);
                var origin = at;
                if (Byte() != 0xFF) continue;
                var marker = Byte(); var fill = false;
                while (marker == 0xFF) { fill = true; marker = Byte(); }
                if (marker == 0)
                {
                    if (fill) throw Malformed(origin);
                    continue;
                }
                if (marker is >= 0xD0 and <= 0xD7)
                {
                    CountMarker(origin);
                    if (restartInterval == 0 || marker != 0xD0 + expectedRestart) throw Malformed(origin);
                    expectedRestart = (expectedRestart + 1) & 7;
                    continue;
                }
                at = origin; // Caller consumes/counts the next marker; no entropy spool or recovery.
                return;
            }
        }

        private void Application0(int end, int origin)
        {
            if (Prefix(end, "JFXX\0"u8)) throw Unsupported(origin);
            if (!Prefix(end, "JFIF\0"u8)) { Skip(end); return; }
            if (end - at < 14) throw Malformed(origin);
            for (var i = 0; i < 5; i++) _ = Byte();
            var major = Byte(); var minor = Byte(); var units = Byte();
            var xDensity = Word(); var yDensity = Word();
            var xThumb = Byte(); var yThumb = Byte();
            if (units > 2 || xDensity == 0 || yDensity == 0 || end - at != 3 * xThumb * yThumb) throw Malformed(origin);
            if (major != 1 || minor is not (1 or 2)) throw Unsupported(origin);
            charge(2);
            if (jfif || markers != 2) throw Malformed(origin);
            jfif = true;
            Skip(end);
        }

        private void Application14(int end, int origin)
        {
            if (!Prefix(end, "Adobe\0"u8)) { Skip(end); return; }
            if (end - at < 12) throw Malformed(origin);
            for (var i = 0; i < 11; i++) _ = Byte();
            var transform = Byte();
            if (transform > 1 || (adobe >= 0 && adobe != transform)) throw Unsupported(origin);
            adobe = transform;
            Skip(end);
        }

        private bool Prefix(int end, ReadOnlySpan<byte> prefix)
        {
            if (end - at < prefix.Length) return false;
            charge(prefix.Length);
            if (readAt is null) return bytes.Slice(at, prefix.Length).SequenceEqual(prefix);
            for (var i = 0; i < prefix.Length; i++) if (readAt(at + i) != prefix[i]) return false;
            return true;
        }
        private void Skip(int end)
        {
            while (at < end) { var count = Math.Min(1024, end - at); charge(count); at += count; }
        }
        private int Byte()
        {
            charge(1);
            if (at >= length) throw Malformed(at);
            var value = readAt is null ? bytes[at] : readAt(at);
            if (value is < 0 or > 255) throw Malformed(at);
            at++;
            return value;
        }
        private int Word() => (Byte() << 8) | Byte();
        private void CountMarker(int origin)
        {
            if (markers >= limits.MaxMarkers) throw Limit("MaxMarkers", origin);
            markers++;
        }
        private PdfException Malformed(int origin) => new("MalformedInput", operation, featureId: "PDF-014", sourceOffset: origin);
        private PdfException Unsupported(int origin) => new("UnsupportedFeature", operation, featureId: "PDF-014", sourceOffset: origin);
        private PdfException Limit(string name, int origin) => new("ResourceLimitExceeded", operation, name, "PDF-080", origin);
    }
}
