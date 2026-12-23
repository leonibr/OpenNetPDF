namespace PdfLibrary;

// A bounded marker walk selects the stronger, newly admitted SOF2 path. It does
// not validate entropy or replace either authoritative JPEG admission grammar.
internal static class JpegProgressiveProbe
{
    internal static bool Read(int length, Func<int, int> readAt, int markerLimit,
        Action<long> work, string operation)
    {
        var at = 0; var markers = 0;
        if (Byte() != 255 || Byte() != 216) throw Bad();
        while (true)
        {
            var origin = at;
            if (++markers > markerLimit) throw new PdfException("ResourceLimitExceeded", operation, "MaxImageMarkers", "PDF-080", origin);
            if (Byte() != 255) throw Bad();
            var marker = Byte(); while (marker == 255) marker = Byte();
            if (marker == 194) return true;
            if (marker == 192) return false;
            if (marker is 0 or 216 or 217 or 218 || marker is >= 208 and <= 215) throw Bad();
            if (marker == 1 || marker is >= 193 and <= 207 && marker is not 196 and not 200 and not 204) return false;
            var size = (Byte() << 8) | Byte();
            if (size < 2 || size - 2 > length - at) throw Bad();
            work(size - 2); at += size - 2;
        }
        int Byte() { work(1); if ((uint)at >= (uint)length) throw Bad(); return readAt(at++); }
        PdfException Bad() => new("MalformedInput", operation, featureId: "PDF-014", sourceOffset: at);
    }
    internal static async ValueTask<bool> ReadAsync(int length, Func<int, ValueTask<int>> readAt,
        int markerLimit, Action<long> work, string operation)
    {
        var at = 0; var markers = 0;
        if (await Byte().ConfigureAwait(false) != 255 || await Byte().ConfigureAwait(false) != 216) throw Bad();
        while (true)
        {
            var origin = at;
            if (++markers > markerLimit) throw new PdfException("ResourceLimitExceeded", operation, "MaxImageMarkers", "PDF-080", origin);
            if (await Byte().ConfigureAwait(false) != 255) throw Bad();
            var marker = await Byte().ConfigureAwait(false);
            while (marker == 255) marker = await Byte().ConfigureAwait(false);
            if (marker == 194) return true;
            if (marker == 192) return false;
            if (marker is 0 or 216 or 217 or 218 || marker is >= 208 and <= 215) throw Bad();
            if (marker == 1 || marker is >= 193 and <= 207 && marker is not 196 and not 200 and not 204) return false;
            var size = ((await Byte().ConfigureAwait(false)) << 8) | await Byte().ConfigureAwait(false);
            if (size < 2 || size - 2 > length - at) throw Bad();
            work(size - 2); at += size - 2;
        }
        async ValueTask<int> Byte()
        { work(1); if ((uint)at >= (uint)length) throw Bad(); return await readAt(at++).ConfigureAwait(false); }
        PdfException Bad() => new("MalformedInput", operation, featureId: "PDF-014", sourceOffset: at);
    }
}
