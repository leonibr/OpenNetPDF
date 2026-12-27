using System.IO.Compression;
using OpenNetPdf;

// The framework decoder is a test oracle only. Encoding uses ManagedReportDeflater.
internal static class ManagedCodecChecks
{
    internal static void Run()
    {
        var random = new Random(4137);
        var output = new byte[150000];
        var encoder = new ManagedReportDeflater();
        int tests = 0;
        foreach (int size in new[] { 0, 1, 2, 3, 5, 16, 258, 259, 1024, 4096, 16383, 16384, 16385, 32768, 65536, 131072, 140049 })
        {
            var source = new byte[size];
            var restored = new byte[size];
            for (int pattern = 0; pattern < 5; pattern++)
            {
                if (pattern == 1) random.NextBytes(source);
                if (pattern == 2)
                    for (int i = 0; i < source.Length; i++) source[i] = (byte)(i % 251);
                if (pattern == 3)
                    for (int i = 0; i < source.Length; i++) source[i] = (byte)random.Next(12);
                if (pattern == 4) random.NextBytes(source.AsSpan(0, size / 2));
                for (int trial = 1; trial <= 10; trial++)
                {
                    int length = encoder.Encode(source, output, trial, CancellationToken.None);
                    using var data = new MemoryStream(output, 0, length, writable: false);
                    using var decoder = new ZLibStream(data, CompressionMode.Decompress);
                    decoder.ReadExactly(restored);
                    if (decoder.ReadByte() != -1 || !restored.AsSpan().SequenceEqual(source))
                        throw new InvalidDataException($"Failed at {size}, {pattern}, {trial}.");
                    tests++;
                }
            }
        }
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        try
        {
            encoder.Encode("cancel"u8, output, 10, canceled.Token);
            throw new InvalidDataException("Expected cancellation.");
        }
        catch (OperationCanceledException e) when (e.CancellationToken == canceled.Token) { }
        encoder.Clear();
        Console.WriteLine($"{tests} managed DEFLATE round trips and cancellation passed.");
    }
}
