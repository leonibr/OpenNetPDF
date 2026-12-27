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
        int columns = 255, rows = 255;
        if (grid is not null)
        {
            budget.Work(6);
            columns = component.Columns[x >> 3];
            rows = component.Rows[stripIndex * component.V + (y >> 3)];
            if (columns == 0 || rows == 0) return;
        }
        budget.Work(64);
        // Constant blocks still require both rounding steps.
        if (coefficients[1..64].IndexOfAnyExcept(0) < 0)
        {
            budget.Work(72);
            long dc = ((long)coefficients[0] * component.Quantization[0] * Basis[0] + 8192) >> 14;
            byte value = ToSample(dc * Basis[0]);
            for (int line = 0; line < 8; line++)
                component.Strip.AsSpan((y + line) * component.Stride + x, 8).Fill(value);
            return;
        }
        Span<long> intermediate = stackalloc long[64];
        Span<long> frequencies = stackalloc long[8];
        Span<long> samples = stackalloc long[8];
        for (int v = 0; v < 8; v++)
        {
            budget.Work(24);
            for (int u = 0; u < 8; u++)
            {
                int k = v * 8 + u;
                frequencies[u] = (long)coefficients[k] * component.Quantization[k];
            }
            TransformLine(frequencies, samples);
            for (int column = 0; column < 8; column++)
                intermediate[column * 8 + v] = (samples[column] + 8192) >> 14;
        }
        for (int column = 0; column < 8; column++)
        {
            if ((columns & (1 << column)) == 0) continue;
            var lineInput = intermediate.Slice(column * 8, 8);
            if (System.Numerics.BitOperations.PopCount((uint)rows) <= 2)
            {
                WriteSelectedLines(lineInput, component, x + column, y, rows);
                continue;
            }
            TransformLine(lineInput, samples);
            budget.Work(8);
            for (int line = 0; line < 8; line++)
                component.Strip[(y + line) * component.Stride + x + column] = ToSample(samples[line]);
        }
    }

    // For one or two vertical taps a direct dot product avoids the
    // intermediate even/odd sums. Keep both integer rounding stages.
    private void WriteSelectedLines(ReadOnlySpan<long> input, Component component, int x, int y, int rows)
    {
        while (rows != 0)
        {
            budget.Work(28);
            int line = System.Numerics.BitOperations.TrailingZeroCount((uint)rows);
            rows &= rows - 1;
            long sum = 0;
            for (int i = 0; i < 8; i++) sum += input[i] * Basis[i * 8 + line];
            component.Strip[(y + line) * component.Stride + x] = ToSample(sum);
        }
    }

    // Mirrored basis entries are equal at even frequencies and negated at odd
    // frequencies. Combine the two halves before rounding, including negative ties.
    private void TransformLine(ReadOnlySpan<long> frequencies, Span<long> samples)
    {
        budget.Work(24);
        long dc = frequencies[0] * Basis[0];
        if (frequencies[1..].IndexOfAnyExcept(0L) < 0)
        {
            samples.Fill(dc);
            return;
        }
        Span<long> even = samples[..4], odd = samples[4..];
        even.Fill(dc);
        odd.Clear();
        budget.Work(16);
        for (int i = 1; i < 8; i++)
        {
            long amplitude = frequencies[i];
            if (amplitude == 0) continue;
            budget.Work(12);
            var sums = (i & 1) == 0 ? even : odd;
            for (int j = 0; j < 4; j++)
                sums[j] += amplitude * Basis[i * 8 + j];
        }
        for (int j = 0; j < 4; j++)
        {
            long difference = even[j] - odd[j];
            even[j] += odd[j];
            odd[j] = difference;
        }
        odd.Reverse();
    }

    private static byte ToSample(long sum) =>
        (byte)Math.Clamp(((sum + 32768) >> 16) + 128, 0L, 255L);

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
