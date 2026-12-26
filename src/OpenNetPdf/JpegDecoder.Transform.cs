namespace OpenNetPdf;

internal sealed partial class JpegDecoder
{
    private void LoadRetainedStrip(int strip)
    {
        for (var i = 0; i < Components; i++)
        {
            var c = components[i]!;
            for (var vy = 0; vy < c.V && strip * c.V + vy < c.BlockRows; vy++)
                for (var bx = 0; bx < c.BlockColumns; bx++)
                {
                    var offset = checked(((strip * c.V + vy) * c.PaddedColumns + bx) * 64);
                    InverseDct(c.Coefficients.AsSpan(offset, 64), c, bx * 8, vy * 8);
                }
        }
    }

    // Deterministic separable integer IDCT. Basis is round(16384*C(u)*cos(...)),
    // C(0)=1/sqrt(2), others 1, transposed by frequency. First pass rounds at
    // 14 bits, second at 16 bits (the additional factor of four from T.81 A.3.3).
    // Both ties go toward +infinity, followed by +128 level shift and byte clamp.
    // Coefficient rows and intermediate samples are never retained as full images.
    private void InverseDct(ReadOnlySpan<int> coefficients, Component component, int x, int y)
    {
        budget.Work(64);
        Span<long> intermediate = stackalloc long[64];
        for (var v = 0; v < 8; v++)
            for (var column = 0; column < 8; column++)
            {
                long sum = 0;
                for (var u = 0; u < 8; u++)
                {
                    budget.Work(4);
                    var k = v * 8 + u;
                    sum += (long)coefficients[k] * component.Quantization[k] * Basis[u * 8 + column];
                }
                intermediate[v * 8 + column] = (sum + 8192) >> 14;
            }
        for (var line = 0; line < 8; line++)
            for (var column = 0; column < 8; column++)
            {
                long sum = 0;
                for (var v = 0; v < 8; v++)
                {
                    budget.Work(3);
                    sum += intermediate[v * 8 + column] * Basis[v * 8 + line];
                }
                var value = ((sum + 32768) >> 16) + 128;
                budget.Work(1);
                component.Strip[(y + line) * component.Stride + x + column] = (byte)Math.Clamp(value, 0L, 255L);
            }
    }

    private static ReadOnlySpan<short> Basis =>
    [
        11585,11585,11585,11585,11585,11585,11585,11585,
        16069,13623,9102,3196,-3196,-9102,-13623,-16069,
        15137,6270,-6270,-15137,-15137,-6270,6270,15137,
        13623,-3196,-16069,-9102,9102,16069,3196,-13623,
        11585,-11585,-11585,11585,11585,-11585,-11585,11585,
        9102,-16069,3196,13623,-13623,-3196,16069,-9102,
        6270,-15137,15137,-6270,-6270,15137,-15137,6270,
        3196,-9102,13623,-16069,16069,-13623,9102,-3196
    ];
}
