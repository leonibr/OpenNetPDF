using System.Diagnostics;
using System.Globalization;
using OpenNetPdf;
using OpenNetPdf.Tests;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["--render", var file, var number, var resolution, var mode])
{
    int index = int.Parse(number, CultureInfo.InvariantCulture) - 1;
    int dpi = int.Parse(resolution, CultureInfo.InvariantCulture);
    const long ceiling = 10_000_000_000;
    var deadline = TimeSpan.FromMinutes(4);
    var reportLimits = mode switch
    {
        "defaults" => new PdfOpenOptions(),
        "trusted" or "renderer" => new PdfOpenOptions
            { MaxWorkPerOperation = ceiling, MaxLifetimeWork = ceiling, Deadline = deadline },
        _ => throw new ArgumentException("Expected defaults, renderer or trusted.")
    };
    var render = new PdfRenderOptions
    {
        Dpi = dpi,
        Limits = mode == "trusted" ? new() { MaxWork = ceiling, Deadline = deadline } : new()
    };
    try
    {
        using var input = new MemoryStream(await File.ReadAllBytesAsync(file), writable: false);
        using var reader = await PdfDocument.OpenLazyAsync(input, reportLimits);
        using var process = Process.GetCurrentProcess();
        long initialRss = process.WorkingSet64;
        long before = GC.GetTotalAllocatedBytes(true);
        long start = Stopwatch.GetTimestamp();
        using var result = await PdfRasterizer.RenderLazyAsync(reader, index, render);
        double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        long allocated = GC.GetTotalAllocatedBytes(true) - before;
        process.Refresh();
        long peakIncrease = Math.Max(0, process.PeakWorkingSet64 - initialRss);
        // Benchmark-only observation before pixel copies add to the cumulative counter.
        var renderWork = ReadField(result, "copyWork");
        var readerWork = ReadField(ReadField(ReadField(reader, "owner"), "budget"), "operationWork");
        Console.WriteLine($"{Path.GetFileName(file)},{number},{dpi},{renderWork},{elapsed:F2},{allocated},{peakIncrease},{readerWork}");
        var rgba = new byte[result.Stride * result.Height];
        result.CopyPixels(rgba);
        Directory.CreateDirectory("artifacts/lazy-content");
        await File.WriteAllBytesAsync($"artifacts/lazy-content/{Path.GetFileNameWithoutExtension(file)}-{index + 1}-{dpi}.rgba", rgba);
    }
    catch (PdfException error) when (error.LimitName is not null)
    {
        Console.Error.WriteLine($"{Path.GetFileName(file)},{number},{dpi},{error.LimitName}");
        Environment.ExitCode = 1;
    }
    return;
}
if (args.Length != 0)
{
    if (args.Length != 2) throw new ArgumentException("Supply a report PDF and a one-based page number.");
    await CompareReportPage(args[0], int.Parse(args[1], CultureInfo.InvariantCulture) - 1);
    return;
}

Console.WriteLine("pages,operation,lazy,sample,ms,allocated_bytes,calls,bytes");
var limits = new PdfOpenOptions { MaxWorkPerOperation = 100_000_000 };
var options = new PdfRenderOptions { Dpi = 72 };
foreach (var pages in new[] { 10, 500 })
{
    var data = ContentFixture.Create(Path.Combine(AppContext.BaseDirectory, "simple-truetype-basic.pdf"), pages);
    byte[]? expected = null;
    foreach (bool render in new[] { false, true })
    foreach (bool lazy in new[] { false, true })
    for (int sample = 0; sample <= 3; sample++)
    {
        using var source = new Meter(data);
        var allocated = GC.GetTotalAllocatedBytes(true);
        long start = Stopwatch.GetTimestamp();
        using var full = lazy ? null : await PdfDocument.OpenAsync(source, limits);
        using var reader = lazy ? await PdfDocument.OpenLazyAsync(source, limits) : null;
        if (render)
        {
            using var result = lazy ? await PdfRasterizer.RenderLazyAsync(reader!, pages - 2, options)
                : await PdfRasterizer.RenderAsync(full!, pages - 2, options);
            var pixels = new byte[result.Stride * result.Height];
            result.CopyPixels(pixels);
            expected ??= pixels;
            if (pixels[100 * result.Stride + 60] == 255 || !pixels.AsSpan().SequenceEqual(expected))
                throw new InvalidDataException("Pixel mismatch.");
        }
        else
        {
            var text = lazy ? await reader!.GetPageTextAsync(pages - 1) : await full!.GetPageTextAsync(pages - 1);
            if (text.Text != "H A!") throw new InvalidDataException("Text mismatch.");
        }
        var ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        var bytes = GC.GetTotalAllocatedBytes(true) - allocated;
        if (sample > 0)
            Console.WriteLine($"{pages},{(render ? "render" : "text")},{lazy},{sample},{ms:F2},{bytes},{source.Calls},{source.Bytes}");
    }
}

static object ReadField(object instance, string name) =>
    instance.GetType().GetField(name, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)
        ?.GetValue(instance) ?? throw new MissingFieldException(instance.GetType().Name, name);

static async Task CompareReportPage(string path, int index)
{
    // These larger limits apply only to this opt-in comparison of trusted sample reports.
    var deadline = TimeSpan.FromMinutes(3);
    var limits = new PdfOpenOptions
    {
        MaxWorkPerOperation = 5_000_000_000, MaxLifetimeWork = 20_000_000_000, Deadline = deadline
    };
    var render = new PdfRenderOptions
    {
        Dpi = 18, Limits = new() { MaxWork = 5_000_000_000, Deadline = deadline }
    };
    using var source = new MemoryStream(await File.ReadAllBytesAsync(path), writable: false);
    using var lazy = await PdfDocument.OpenLazyAsync(source, limits);
    var text = await lazy.GetPageTextAsync(index);
    using var thumbnail = await PdfRasterizer.RenderLazyAsync(lazy, index, render);
    var actual = new byte[thumbnail.Stride * thumbnail.Height];
    thumbnail.CopyPixels(actual);

    using var strict = await lazy.ValidateAsync();
    var reference = await strict.GetPageTextAsync(index);
    using var page = await PdfRasterizer.RenderAsync(strict, index, render);
    var expected = new byte[page.Stride * page.Height];
    page.CopyPixels(expected);
    if (text.Text != reference.Text || !text.Glyphs.SequenceEqual(reference.Glyphs)
        || thumbnail.Width != page.Width || thumbnail.Height != page.Height || !actual.AsSpan().SequenceEqual(expected))
        throw new InvalidDataException("Lazy and strict output differ.");

    const string directory = "artifacts/lazy-content";
    Directory.CreateDirectory(directory);
    var output = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(path)}-{index + 1}.png");
    await using var destination = File.Create(output);
    await thumbnail.WritePngAsync(destination);
    Console.WriteLine($"Matched {text.Text.Length} characters and {actual.Length} RGBA bytes. Wrote {output}");
}

sealed class Meter(byte[] data) : MemoryStream(data, writable: false)
{
    internal int Calls { get; private set; }
    internal long Bytes { get; private set; }

    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var count = Read(buffer.Span);
        Calls++;
        Bytes += count;
        return new(count);
    }
}
