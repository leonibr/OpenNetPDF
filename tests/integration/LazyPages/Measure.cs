#:project ../../../src/OpenNetPdf/OpenNetPdf.csproj
#:property PublishAot=false

using System.Diagnostics;
using System.Globalization;
using System.Text;
using OpenNetPdf;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
Console.WriteLine("fixture,operation,sample,ms,allocated_bytes,read_calls,bytes_read");
foreach (var nested in new[] { false, true })
{
    var data = MakeTree(nested);
    foreach (var lazy in new[] { false, true })
    for (int sample = 0; sample <= 4; sample++)
    {
        using var stream = new Meter(data);
        var name = nested ? "branches" : "flat";
        var start = Begin();
        using var reader = lazy ? await PdfDocument.OpenLazyAsync(stream) : null;
        var preview = lazy ? null : await PdfDocument.OpenPreviewAsync(stream);
        var page = lazy ? await reader!.GetPageInfoAsync(499) : preview!.GetPageInfo(499);
        if (page.MediaBox.Right != 999) throw new InvalidDataException();
        Report(name, lazy ? "lazy-last" : "preview-last", sample, start, stream);
        if (!lazy) continue;

        stream.Reset();
        start = Begin();
        for (int i = 0; i < 100; i++)
            if (await reader!.GetPageInfoAsync(499) != page) throw new InvalidDataException();
        Report(name, "repeat-100", sample, start, stream);
        if (stream.Calls != 0) throw new InvalidDataException("Repeated page required source I/O.");
    }
}

foreach (var path in args)
{
    var data = await File.ReadAllBytesAsync(path);
    for (int sample = 0; sample <= 3; sample++)
    {
        using var stream = new Meter(data);
        var preview = await PdfDocument.OpenPreviewAsync(stream, new PdfOpenOptions { MaxWorkPerOperation = 100_000_000 });
        stream.Reset();
        var start = Begin();
        await using var document = await preview.ValidateAsync();
        Report(Path.GetFileName(path), "validation", sample, start, stream);
        if (document.PageCount != preview.PageCount) throw new InvalidDataException();
        for (int i = 0; i < document.PageCount; i++)
            if (document.GetPageInfo(i).MediaBox != preview.GetPageInfo(i).MediaBox) throw new InvalidDataException();
    }
}

static (long Allocated, long Time) Begin() => (GC.GetTotalAllocatedBytes(true), Stopwatch.GetTimestamp());

static void Report(string name, string operation, int sample, (long Allocated, long Time) start, Meter stream)
{
    var elapsed = Stopwatch.GetElapsedTime(start.Time);
    long allocated = GC.GetTotalAllocatedBytes(true) - start.Allocated;
    if (sample > 0)
        Console.WriteLine($"{name},{operation},{sample},{elapsed.TotalMilliseconds:F3},{allocated},{stream.Calls},{stream.Bytes}");
}

static byte[] MakeTree(bool nested)
{
    var text = new StringBuilder("%PDF-1.4\n");
    var offsets = new List<int>();
    void ObjectBody(string body)
    {
        offsets.Add(text.Length);
        text.Append($"{offsets.Count} 0 obj\n<< {body} >>\nendobj\n");
    }
    static string Kids(int start, int count) => string.Join(" ", Enumerable.Range(start, count).Select(i => $"{i} 0 R"));
    int branches = nested ? 20 : 0;
    ObjectBody("/Type /Catalog /Pages 2 0 R");
    ObjectBody($"/Type /Pages /Count 500 /Kids [{Kids(3, nested ? branches : 500)}]");
    for (int i = 0; i < branches; i++)
        ObjectBody($"/Type /Pages /Parent 2 0 R /Count 25 /Kids [{Kids(3 + branches + i * 25, 25)}]");
    for (int i = 0; i < 500; i++)
        ObjectBody($"/Type /Page /Parent {(nested ? 3 + i / 25 : 2)} 0 R /MediaBox [0 0 {500 + i} 792]");
    int start = text.Length;
    text.Append($"xref\n0 {offsets.Count + 1}\n0000000000 65535 f \n");
    foreach (int offset in offsets) text.Append($"{offset:D10} 00000 n \n");
    text.Append($"trailer\n<< /Root 1 0 R /Size {offsets.Count + 1} >>\nstartxref\n{start}\n%%EOF\n");
    return Encoding.ASCII.GetBytes(text.ToString());
}

sealed class Meter(byte[] data) : MemoryStream(data, writable: false)
{
    internal long Bytes { get; private set; }
    internal int Calls { get; private set; }
    internal void Reset() { Bytes = 0; Calls = 0; }
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        int count = Read(buffer.Span);
        Bytes += count;
        Calls++;
        return new(count);
    }
}
