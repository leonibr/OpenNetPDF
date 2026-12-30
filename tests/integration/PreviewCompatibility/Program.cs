using System.Reflection;
using System.Text.Json;
using OpenNetPdf;
using OpenNetPdf.Layout;

string inputs = args[0];
string output = args[1];
string classic = Path.Combine(inputs, "classic.pdf");
string streamed = Path.Combine(inputs, "mupdf-embedded-truetype.pdf");
string images = Path.Combine(inputs, "mupdf-default-images.pdf");
string font = Path.Combine(inputs, "ABeeZee-Regular.ttf");
string previous = args[2];
List<CaseResult> results = [];

foreach (bool asynchronous in new[] { false, true })
{
    string mode = asynchronous ? "async" : "sync";
    await RunCase("C01", mode, async () =>
    {
        await using var source = File.OpenRead(classic);
        await using var document = await OpenAsync(source, asynchronous);
        Require(document.GetDocumentInfo()?.Title == "Preview compatibility", "Incorrect document title.");
        await CheckPagesAsync(document, asynchronous, [(210, 280, "Third page"), (216, 288, "")]);
    });
    await RunCase("C02", mode, async () =>
    {
        await using var source = File.OpenRead(streamed);
        await using var document = await OpenAsync(source, asynchronous);
        await CheckPagesAsync(document, asynchronous,
            [(240, 320, "First page"), (300, 220, "Second page"), (210, 280, "Third page")]);
    });
    await RunCase("C03", mode, async () =>
    {
        await using var source = File.OpenRead(classic);
        var options = new PdfOpenOptions { MaxPages = 1, LeaveOpen = true };
        var refusal = await ExpectPdfExceptionAsync(async () =>
        {
            await using var document = asynchronous
                ? await PdfDocument.OpenAsync(source, options)
                : PdfDocument.Open(source, options);
        });
        Require(refusal.Code == "ResourceLimitExceeded" && refusal.LimitName == nameof(options.MaxPages),
            $"Unexpected refusal {refusal.Code} / {refusal.LimitName}.");
        Require(source.CanRead, "The quota refusal closed the caller-owned source.");
    });
    await RunCase("C04", mode, async () =>
    {
        await using var source = File.OpenRead(classic);
        var preview = asynchronous ? await PdfDocument.OpenPreviewAsync(source) : PdfDocument.OpenPreview(source);
        Require(preview.PageCount == 2, "Incorrect provisional page count.");
        var provisional = preview.GetPageInfo(1).MediaBox;
        await using (var document = asynchronous ? await preview.ValidateAsync() : preview.Validate())
        {
            Require(provisional == document.GetPageInfo(1).MediaBox, "Validation changed page geometry.");
            await CheckPagesAsync(document, asynchronous, [(210, 280, "Third page"), (216, 288, "")]);
        }
        Require(source.CanRead, "Validation closed the caller-owned source.");
    });
    await RunCase("C05", mode, async () =>
    {
        var bytes = await File.ReadAllBytesAsync(images);
        int end = bytes.AsSpan().IndexOf((ReadOnlySpan<byte>)[0xff, 0xd9]);
        Require(end >= 0, "The fixture is missing a JPEG end marker.");
        bytes[end] = 0;
        using var source = new MemoryStream(bytes, writable: false);
        var preview = asynchronous ? await PdfDocument.OpenPreviewAsync(source) : PdfDocument.OpenPreview(source);
        Require(preview.PageCount == 2, "Corrupt image affected provisional geometry.");
        var deferred = await ExpectPdfExceptionAsync(async () =>
        {
            await using var document = asynchronous ? await preview.ValidateAsync() : preview.Validate();
        });
        source.Position = 0;
        var strict = await ExpectPdfExceptionAsync(async () =>
        {
            await using var document = await OpenAsync(source, asynchronous);
        });
        Require(strict.Code == "MalformedInput" && deferred.Code == strict.Code
            && deferred.FeatureId == strict.FeatureId, "Validation and strict open disagreed on the refusal.");
        Require(source.CanRead, "The refusal closed the caller-owned source.");
    });
    await RunCase("C06", mode, async () =>
    {
        using var builder = PdfDocumentBuilder.Create();
        await ImportAsync(builder, classic, [1, 0], asynchronous);
        var refusal = await ExpectPdfExceptionAsync(() =>
            ImportAsync(builder, streamed, [1, 0], asynchronous, maxCopiedBytes: 1));
        Require(refusal.Code == "ResourceLimitExceeded" && refusal.LimitName == "MaxCopiedBytes",
            $"Unexpected import refusal {refusal.Code} / {refusal.LimitName}.");
        await ImportAsync(builder, streamed, [1, 1, 0], asynchronous);
        await using var destination = File.Create(Path.Combine(output, $"merge-{mode}.pdf"));
        await SaveAsync(builder, destination, asynchronous);
    });
    await RunCase("C07", mode, async () =>
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(PdfPageSize.Letter);
        using var limited = new MemoryStream();
        var refusal = await ExpectPdfExceptionAsync(() => SaveAsync(builder, limited, asynchronous, limit: 64));
        Require(refusal.Code == "ResourceLimitExceeded" && refusal.LimitName == "MaxOutputBytes",
            $"Unexpected save refusal {refusal.Code} / {refusal.LimitName}.");
        Require(limited.CanWrite && limited.Length <= 64, "The failure changed ownership or exceeded the quota.");

        using var cancelled = new MemoryStream();
        var token = new CancellationToken(canceled: true);
        try
        {
            await SaveAsync(builder, cancelled, asynchronous, cancellationToken: token);
            throw new InvalidOperationException("Expected save cancellation.");
        }
        catch (OperationCanceledException error)
        {
            Require(error.CancellationToken == token && cancelled.CanWrite && cancelled.Length == 0,
                "The canceled save did not preserve the token, stream ownership, or empty output.");
        }
    });
    await RunCase("C08", mode, async () =>
    {
        using var builder = PdfDocumentBuilder.Create();
        using var plan = PlanTable(builder, font, maxRows: 6);
        Require(plan.PageCount == 2, $"Expected two planned pages, got {plan.PageCount}.");
        PdfTableReportLayout.Emit(plan);
        await using var destination = File.Create(Path.Combine(output, $"table-{mode}.pdf"));
        await SaveAsync(builder, destination, asynchronous);
    });
    await RunCase("C11", mode, async () =>
    {
        await using var source = File.OpenRead(streamed);
        var options = new PdfOpenOptions { MaxInputBytes = 131_072, MaxPages = 3 };
        using var lazy = asynchronous
            ? await PdfDocument.OpenLazyAsync(source, options)
            : PdfDocument.OpenLazy(source, options);
        Require(lazy.PageCount == 3, "Incorrect provisional page count.");
        var cancelled = new CancellationToken(canceled: true);
        try
        {
            if (asynchronous)
                await lazy.GetPageTextAsync(2, cancellationToken: cancelled);
            else
                lazy.GetPageText(2, cancellationToken: cancelled);
            throw new InvalidOperationException("Expected selected-page cancellation.");
        }
        catch (OperationCanceledException error)
        {
            Require(error.CancellationToken == cancelled && source.CanRead,
                "Cancellation changed the token or source ownership.");
        }

        var selected = asynchronous ? await lazy.GetPageInfoAsync(2) : lazy.GetPageInfo(2);
        var text = asynchronous ? await lazy.GetPageTextAsync(2) : lazy.GetPageText(2);
        Require(selected.MediaBox == new PdfPageBox(0, 0, 210, 280), "Incorrect selected-page geometry.");
        Require(text.Text == "Third page" && text.FindText("Third page").Count == 1,
            "Incorrect selected-page text or search result.");
        await using (var document = asynchronous ? await lazy.ValidateAsync() : lazy.Validate())
            await CheckPagesAsync(document, asynchronous,
                [(240, 320, "First page"), (300, 220, "Second page"), (210, 280, "Third page")]);
        Require(source.CanRead, "Validation closed the caller-owned source.");
    });
    await RunCase("C12", mode, async () =>
    {
        using var builder = PdfDocumentBuilder.Create();
        await using var fontSource = File.OpenRead(font);
        var paragraphFont = asynchronous
            ? await builder.EmbedTrueTypeFontAsync(fontSource)
            : builder.EmbedTrueTypeFont(fontSource);
        var style = new PdfParagraphStyle { Font = paragraphFont };
        PdfParagraph[] paragraphs =
        [
            new("First line.\r\nSecond line.", style),
            new("Third line.\nFourth line.\nFifth line.", style)
        ];
        var pageSize = new PdfPageSize(240, 120);
        var refusal = await ExpectPdfExceptionAsync(() =>
        {
            using var rejected = PdfParagraphLayout.Plan(builder, paragraphs,
                new() { PageSize = pageSize, MaxPages = 1 });
            return Task.CompletedTask;
        });
        Require(refusal.Code == "ResourceLimitExceeded" && refusal.LimitName == "MaxPages",
            $"Unexpected paragraph refusal {refusal.Code} / {refusal.LimitName}.");

        using var plan = PdfParagraphLayout.Plan(builder, paragraphs,
            new() { PageSize = pageSize, MaxPages = 2 });
        Require(plan.PageCount == 2 && plan.Lines.Select(line => line.PageIndex)
            .SequenceEqual([0, 0, 0, 1, 1]), "Unexpected paragraph page breaks.");
        PdfParagraphLayout.Emit(plan);
        await using var destination = File.Create(Path.Combine(output, $"paragraph-{mode}.pdf"));
        await SaveAsync(builder, destination, asynchronous);
    });
    await RunCase("C10", mode, async () =>
    {
        await using var merged = File.OpenRead(Path.Combine(previous, $"merge-{mode}.pdf"));
        await using var mergedDocument = await OpenAsync(merged, asynchronous);
        await CheckPagesAsync(mergedDocument, asynchronous,
            [(216, 288, ""), (210, 280, "Third page"), (300, 220, "Second page"),
             (300, 220, "Second page"), (240, 320, "First page")]);
        await using var table = File.OpenRead(Path.Combine(previous, $"table-{mode}.pdf"));
        await using var tableDocument = await OpenAsync(table, asynchronous);
        await CheckPagesAsync(tableDocument, asynchronous,
            [(240, 172, "ItemRow 1Row 2Row 3Page 1 of 2"), (240, 172, "ItemRow 4Row 5Row 6Page 2 of 2")]);
        await using var paragraph = File.OpenRead(Path.Combine(previous, $"paragraph-{mode}.pdf"));
        await using var paragraphDocument = await OpenAsync(paragraph, asynchronous);
        await CheckPagesAsync(paragraphDocument, asynchronous,
            [(240, 120, "First line.Second line.Third line."), (240, 120, "Fourth line.Fifth line.")]);
    });
}

await RunCase("C09", "sync", async () =>
{
    using var builder = PdfDocumentBuilder.Create();
    var refusal = await ExpectPdfExceptionAsync(() =>
    {
        using var plan = PlanTable(builder, font, maxRows: 5);
        return Task.CompletedTask;
    });
    Require(refusal.Code == "ResourceLimitExceeded" && refusal.LimitName == "MaxRows",
        $"Unexpected layout refusal {refusal.Code} / {refusal.LimitName}.");
});

var report = new
{
    CoreAssembly = InformationalVersion(typeof(PdfDocument)),
    LayoutAssembly = InformationalVersion(typeof(PdfTableReportLayout)),
    Cases = results
};
await using (var stream = File.Create(Path.Combine(output, "consumer.json")))
    await JsonSerializer.SerializeAsync(stream, report, new JsonSerializerOptions { WriteIndented = true });

async Task RunCase(string id, string mode, Func<Task> run)
{
    try
    {
        await run();
        results.Add(new(id, mode, true, null));
    }
    catch (Exception error)
    {
        results.Add(new(id, mode, false, $"{error.GetType().Name}: {error.Message}"));
    }
}

static string? InformationalVersion(Type type) =>
    type.Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

static Task<PdfDocument> OpenAsync(Stream source, bool asynchronous)
{
    var options = new PdfOpenOptions { MaxInputBytes = 131_072, MaxPages = 8, LeaveOpen = true };
    return asynchronous
        ? PdfDocument.OpenAsync(source, options)
        : Task.FromResult(PdfDocument.Open(source, options));
}

static async Task CheckPagesAsync(PdfDocument document, bool asynchronous,
    (int Width, int Height, string Text)[] expected)
{
    Require(document.PageCount == expected.Length, $"Expected {expected.Length} pages, got {document.PageCount}.");
    for (int index = 0; index < expected.Length; index++)
    {
        var (width, height, text) = expected[index];
        var page = document.GetPageInfo(index);
        Require(page.MediaBox == new PdfPageBox(0, 0, width, height), $"Unexpected geometry on page {index}.");
        var extracted = asynchronous ? await document.GetPageTextAsync(index) : document.GetPageText(index);
        Require(extracted.Text == text, $"Expected '{text}' on page {index}, got '{extracted.Text}'.");
        if (text.Length > 0)
            Require(extracted.FindText(text).Count == 1, $"Literal search failed on page {index}.");
    }
}

static async Task ImportAsync(PdfDocumentBuilder builder, string path, int[] selection, bool asynchronous,
    long maxCopiedBytes = 131_072)
{
    await using var source = File.OpenRead(path);
    await using var document = await OpenAsync(source, asynchronous);
    var options = new PdfImportOptions { MaxPagesPerImport = 3, MaxCopiedBytes = maxCopiedBytes };
    if (asynchronous)
        await builder.ImportPagesAsync(document, selection, options);
    else
        builder.ImportPages(document, selection, options);
}

static async Task SaveAsync(PdfDocumentBuilder builder, Stream destination, bool asynchronous,
    long limit = 1_048_576, CancellationToken cancellationToken = default)
{
    var options = new PdfSaveOptions { MaxOutputBytes = limit, LeaveOpen = true };
    if (asynchronous)
        await builder.SaveAsync(destination, options, cancellationToken);
    else
        builder.Save(destination, options, cancellationToken);
}

static PdfTableReportPlan PlanTable(PdfDocumentBuilder builder, string path, int maxRows)
{
    using var source = File.OpenRead(path);
    var font = builder.EmbedTrueTypeFont(source);
    var style = new PdfParagraphStyle { Font = font, FontSize = 10, LineHeight = 12 };
    static PdfTableRow Row(string text) => new() { Cells = [new() { Text = text }] };
    var report = new PdfTableReport
    {
        Header = Row("Item"),
        Rows = [Row("Row 1"), Row("Row 2"), Row("Row 3"), Row("Row 4"), Row("Row 5"), Row("Row 6")],
        DefaultTextStyle = style,
        PageNumberStyle = style,
        ColumnWidths = [160]
    };
    return PdfTableReportLayout.Plan(builder, report,
        new() { PageSize = new PdfPageSize(240, 172), MaxRows = maxRows, MaxPages = 2 });
}

static async Task<PdfException> ExpectPdfExceptionAsync(Func<Task> operation)
{
    try
    {
        await operation();
    }
    catch (PdfException error)
    {
        return error;
    }
    throw new InvalidOperationException("Expected a PDF refusal.");
}

static void Require(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}

internal sealed record CaseResult(string Id, string Mode, bool Passed, string? Error);
