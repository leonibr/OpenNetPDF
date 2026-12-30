namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // Acquisition port of JpegStructure.Reader: no coefficient/pixel decode.
    private sealed class AsyncJpegReader
    {
        private ReaderBudget? budget;
        private PdfAsyncLexer? input;
        private readonly long start;
        private readonly int length;
        private readonly JpegStructureLimits limits;
        private byte[]? state = new byte[20];
        private int at, markers, width, height, components, covered, restartInterval, adobe = -1;
        private bool frame, jfif;
        internal AsyncJpegReader(ReaderBudget budget, PdfAsyncLexer input, long start, int length, JpegStructureLimits limits)
        { this.budget = budget; this.input = input; this.start = start; this.length = length; this.limits = limits; }
        internal void Clear() { if (state is not null) System.Array.Clear(state); state = null; input = null; budget = null; }
        internal async ValueTask<JpegHeader> ReadAsync()
        {
            budget!.Storage(512, start);
            try
            {
            if ((await ByteAsync().ConfigureAwait(false)) != 0xFF || (await ByteAsync().ConfigureAwait(false)) != 0xD8) throw Malformed(0);
            CountMarker(0);
            while (true)
            {
                var origin = at;
                if ((await ByteAsync().ConfigureAwait(false)) != 0xFF) throw Malformed(origin);
                var marker = (await ByteAsync().ConfigureAwait(false));
                while (marker == 0xFF) marker = (await ByteAsync().ConfigureAwait(false));
                CountMarker(origin);
                if (marker == 0xD9)
                {
                    if (!frame || covered != components) throw Malformed(origin);
                    if (at != this.length) throw Unsupported(at);
                    return new(width, height, components, components == 1 ? 0 : adobe < 0 ? 1 : adobe);
                }
                if (marker is 0 or 0xD8 || marker is >= 0xD0 and <= 0xD7) throw Malformed(origin);
                if (marker == 0x01) throw Unsupported(origin);
                var length = (await WordAsync().ConfigureAwait(false));
                if (length < 2 || length - 2 > this.length - at) throw Malformed(origin);
                var end = at + length - 2;
                switch (marker)
                {
                    case 0xC0: await FrameAsync(end, origin).ConfigureAwait(false); break;
                    case 0xDB: await QuantizationAsync(end, origin).ConfigureAwait(false); break;
                    case 0xC4: await HuffmanAsync(end, origin).ConfigureAwait(false); break;
                    case 0xDD:
                        if (end - at != 2) throw Malformed(origin);
                        restartInterval = (await WordAsync().ConfigureAwait(false)); break;
                    case 0xDA: await ScanAsync(end, origin).ConfigureAwait(false); await EntropyAsync().ConfigureAwait(false); break;
                    case 0xE0: await Application0Async(end, origin).ConfigureAwait(false); break;
                    case 0xE1: throw Unsupported(origin);
                    case 0xE2:
                        if ((await PrefixAsync(end, "ICC_PROFILE\0").ConfigureAwait(false))) throw Unsupported(origin);
                        Skip(end); break;
                    case 0xEE: await Application14Async(end, origin).ConfigureAwait(false); break;
                    case >= 0xE3 and <= 0xEF: Skip(end); break;
                    case 0xFE: Skip(end); break;
                    default: throw Unsupported(origin);
                }
            }
        
            }
            finally { budget!.ReleaseStorage(512); }
        }

        private async ValueTask FrameAsync(int end, int origin)
        {
            budget!.Storage(512, start);
            try
            {
            if (frame || end - at < 6) throw Malformed(origin);
            var precision = (await ByteAsync().ConfigureAwait(false));
            height = (await WordAsync().ConfigureAwait(false)); width = (await WordAsync().ConfigureAwait(false)); components = (await ByteAsync().ConfigureAwait(false));
            if (width == 0 || components == 0 || end - at != 3 * components) throw Malformed(origin);
            if (precision != 8 || components is not 1 and not 3 || height == 0) throw Unsupported(origin);
            if (width > limits.MaxDimension || height > limits.MaxDimension) throw Limit("MaxDimension", origin);
            if (checked((long)width * height) > limits.MaxPixels) throw Limit("MaxPixels", origin);
            _ = checked((long)width * height * components);
            for (var i = 0; i < components; i++)
            {
                var id = (await ByteAsync().ConfigureAwait(false)); var sampling = (await ByteAsync().ConfigureAwait(false)); var table = (await ByteAsync().ConfigureAwait(false));
                budget!.Work(1, start);
                if (jfif && id != i + 1) throw Malformed(origin);
                for (var j = 0; j < i; j++) { budget!.Work(1, start); if (state![j] == id) throw Malformed(origin); }
                var h = sampling >> 4; var v = sampling & 15;
                if (h is < 1 or > 4 || v is < 1 or > 4 || table > 3) throw Malformed(origin);
                state![i] = (byte)id; state![3 + i] = (byte)h; state![6 + i] = (byte)v; state![9 + i] = (byte)table;
            }
            frame = true;
        
            }
            finally { budget!.ReleaseStorage(512); }
        }

        private async ValueTask QuantizationAsync(int end, int origin)
        {
            budget!.Storage(512, start);
            try
            {
            if (at == end) throw Malformed(origin);
            while (at < end)
            {
                var descriptor = (await ByteAsync().ConfigureAwait(false)); var precision = descriptor >> 4; var id = descriptor & 15;
                if (precision > 1 || id > 3 || end - at < 64 * (precision + 1)) throw Malformed(origin);
                if (precision != 0) throw Unsupported(origin);
                for (var i = 0; i < 64; i++) if ((await ByteAsync().ConfigureAwait(false)) == 0) throw Malformed(origin);
                state![12 + id] = 1;
            }
        
            }
            finally { budget!.ReleaseStorage(512); }
        }

        private async ValueTask HuffmanAsync(int end, int origin)
        {
            budget!.Storage(512, start);
            try
            {
            if (at == end) throw Malformed(origin);
            while (at < end)
            {
                var descriptor = (await ByteAsync().ConfigureAwait(false)); var kind = descriptor >> 4; var id = descriptor & 15;
                if (kind > 1 || id > 1 || end - at < 16) throw Malformed(origin);
                var remaining = 1; var symbols = 0;
                for (var i = 0; i < 16; i++)
                {
                    var count = (await ByteAsync().ConfigureAwait(false)); symbols += count;
                    remaining = 2 * remaining - count;
                    if (remaining <= 0) throw Malformed(origin); // Oversubscription or forbidden all-one code.
                }
                if (symbols == 0 || symbols > 256 || symbols > end - at) throw Malformed(origin);
                for (var i = 0; i < symbols; i++)
                {
                    var value = (await ByteAsync().ConfigureAwait(false));
                    if (kind == 0 ? value > 11 : (value & 15) > 10 || ((value & 15) == 0 && value is not 0 and not 0xF0))
                        throw Malformed(origin);
                }
                state![(kind == 0 ? 16 : 18) + id] = 1;
            }
        
            }
            finally { budget!.ReleaseStorage(512); }
        }

        private async ValueTask ScanAsync(int end, int origin)
        {
            budget!.Storage(512, start);
            try
            {
            if (!frame || at == end) throw Malformed(origin);
            var count = (await ByteAsync().ConfigureAwait(false));
            if (count < 1 || count > components || end - at != 2 * count + 3 || count > components - covered)
                throw Malformed(origin);
            var blocks = 0;
            for (var i = 0; i < count; i++)
            {
                var index = covered + i;
                var id = (await ByteAsync().ConfigureAwait(false)); var tables = (await ByteAsync().ConfigureAwait(false)); var dc = tables >> 4; var ac = tables & 15;
                if (id != state![index] || dc > 1 || ac > 1 || state![12 + state![9 + index]] == 0
                    || state![16 + dc] == 0 || state![18 + ac] == 0) throw Malformed(origin);
                blocks += state![3 + index] * state![6 + index];
            }
            if (count > 1 && blocks > 10) throw Malformed(origin);
            if ((await ByteAsync().ConfigureAwait(false)) != 0 || (await ByteAsync().ConfigureAwait(false)) != 63 || (await ByteAsync().ConfigureAwait(false)) != 0) throw Malformed(origin);
            covered += count;
        
            }
            finally { budget!.ReleaseStorage(512); }
        }

        private async ValueTask EntropyAsync()
        {
            budget!.Storage(512, start);
            try
            {
            var expectedRestart = 0;
            bool buffered = budget.OperationName == "GetPageTextAsync" && budget.Security is null;
            while (true)
            {
                if (buffered && input!.SkipBufferedJpegData(start, start + at,
                        Math.Min(256, length - at)) is > 0 and var skipped)
                {
                    at += skipped;
                    continue;
                }
                var origin = at;
                if ((await ByteAsync().ConfigureAwait(false)) != 0xFF) continue;
                var marker = (await ByteAsync().ConfigureAwait(false)); var fill = false;
                while (marker == 0xFF) { fill = true; marker = (await ByteAsync().ConfigureAwait(false)); }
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
            finally { budget!.ReleaseStorage(512); }
        }

        private async ValueTask Application0Async(int end, int origin)
        {
            budget!.Storage(512, start);
            try
            {
            if ((await PrefixAsync(end, "JFXX\0").ConfigureAwait(false))) throw Unsupported(origin);
            if (!(await PrefixAsync(end, "JFIF\0").ConfigureAwait(false))) { Skip(end); return; }
            if (end - at < 14) throw Malformed(origin);
            for (var i = 0; i < 5; i++) _ = (await ByteAsync().ConfigureAwait(false));
            var major = (await ByteAsync().ConfigureAwait(false)); var minor = (await ByteAsync().ConfigureAwait(false)); var units = (await ByteAsync().ConfigureAwait(false));
            var xDensity = (await WordAsync().ConfigureAwait(false)); var yDensity = (await WordAsync().ConfigureAwait(false));
            var xThumb = (await ByteAsync().ConfigureAwait(false)); var yThumb = (await ByteAsync().ConfigureAwait(false));
            if (units > 2 || xDensity == 0 || yDensity == 0 || end - at != 3 * xThumb * yThumb) throw Malformed(origin);
            if (major != 1 || minor is not (1 or 2)) throw Unsupported(origin);
            budget!.Work(2, start);
            if (jfif || markers != 2) throw Malformed(origin);
            jfif = true;
            Skip(end);
        
            }
            finally { budget!.ReleaseStorage(512); }
        }

        private async ValueTask Application14Async(int end, int origin)
        {
            budget!.Storage(512, start);
            try
            {
            if (!(await PrefixAsync(end, "Adobe\0").ConfigureAwait(false))) { Skip(end); return; }
            if (end - at < 12) throw Malformed(origin);
            for (var i = 0; i < 11; i++) _ = (await ByteAsync().ConfigureAwait(false));
            var transform = (await ByteAsync().ConfigureAwait(false));
            if (transform > 1 || (adobe >= 0 && adobe != transform)) throw Unsupported(origin);
            adobe = transform;
            Skip(end);
        
            }
            finally { budget!.ReleaseStorage(512); }
        }

        private async ValueTask<bool> PrefixAsync(int end, string prefix)
        {
            budget!.Storage(512, start);
            try
            {
                if (end - at < prefix.Length) return false;
                budget!.Work(prefix.Length, start);
                for (var i = 0; i < prefix.Length; i++)
                {
                    var relative = checked(at + i);
                    if (relative < 0 || relative >= length) throw Malformed(relative);
                    if (await input!.AtAsync(checked(start + relative)).ConfigureAwait(false) != prefix[i]) return false;
                }
                return true;
            }
            finally { budget!.ReleaseStorage(512); }
        }
        private void Skip(int end)
        { while (at < end) { var count = Math.Min(1024, end - at); budget!.Work(count, start); at += count; } }
        private async ValueTask<int> ByteAsync()
        {
            budget!.Storage(512, start);
            try
            {
                budget!.Work(1, start);
                if (at < 0 || at >= length) throw Malformed(at);
                var value = await input!.AtAsync(checked(start + at)).ConfigureAwait(false);
                if (value is < 0 or > 255) throw Malformed(at);
                at++; return value;
            }
            finally { budget!.ReleaseStorage(512); }
        }
        private async ValueTask<int> WordAsync()
        {
            budget!.Storage(512, start);
            try { return ((await ByteAsync().ConfigureAwait(false)) << 8) | (await ByteAsync().ConfigureAwait(false)); }
            finally { budget!.ReleaseStorage(512); }
        }
        private void CountMarker(int origin)
        { if (markers >= limits.MaxMarkers) throw Limit("MaxMarkers", origin); markers++; }
        private PdfException Malformed(int origin) => budget!.Malformed(checked(start + origin));
        private PdfException Unsupported(int origin) => budget!.Unsupported(checked(start + origin));
        private PdfException Limit(string name, int origin) => budget!.Limit(name switch {
            "MaxDimension" => "MaxImageDimension", "MaxPixels" => "MaxImagePixels", _ => "MaxImageMarkers" }, checked(start + origin));
    }
}
