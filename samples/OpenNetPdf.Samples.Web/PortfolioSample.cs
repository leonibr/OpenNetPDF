using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static class PortfolioSample
{
    internal const string Status = "Implemented; verification deferred";
    internal static readonly string[] Recipes = ["create", "source", "scalar-sort"];
    internal static readonly string[] Controls = ["type", "schema", "budget"];
    private const int PdfLimit = 262_144;
    private const decimal AuthoredAmount = 0.1234567890123456789012345678m;
    internal sealed record Result(byte[] Pdf, object Description);

    private static MemoryStream Slab()
    { var stream = new MemoryStream(new byte[PdfLimit], writable: true); stream.SetLength(0); return stream; }
    private static PdfDocumentBuilder Builder() => PdfDocumentBuilder.Create(new PdfBuildOptions
    {
        MaxPages = 2, MaxIndirectObjects = 128, MaxAttachments = 8,
        MaxAttachmentEncodedBytes = 8192, MaxAttachmentAggregateEncodedBytes = 32_768,
        MaxAttachmentDecodedBytes = 8192, MaxAttachmentAggregateBytes = 32_768,
        MaxLifetimeAttachmentDecodedBytes = 65_536, MaxAttachmentCompressionRatio = 32,
        MaxAttachmentTextBytes = 16_384, MaxAttachmentTreeDepth = 8,
        MaxPortfolioFields = 16, MaxPortfolioValues = 64, MaxAccountedStorageBytes = 8_388_608,
        MaxWorkPerOperation = 10_000_000, MaxLifetimeWork = 50_000_000, Deadline = TimeSpan.FromSeconds(30)
    });
    private static PdfOpenOptions Options(bool budgetControl = false) => new()
    {
        LeaveOpen = true, MaxInputBytes = PdfLimit, MaxPages = 2, MaxIndirectObjects = 128,
        MaxAttachments = 8, MaxAttachmentEncodedBytes = 8192,
        MaxAttachmentAggregateEncodedBytes = 32_768, MaxAttachmentDecodedBytes = 8192,
        MaxAttachmentAggregateBytes = 32_768, MaxLifetimeAttachmentDecodedBytes = 65_536,
        MaxAttachmentCompressionRatio = 32, MaxAttachmentTextBytes = 16_384,
        MaxAttachmentTreeDepth = 8, MaxPortfolioFields = budgetControl ? 1 : 16,
        MaxPortfolioValues = 64, MaxAccountedStorageBytes = 8_388_608,
        MaxWorkPerOperation = 10_000_000, MaxLifetimeWork = 50_000_000, Deadline = TimeSpan.FromSeconds(30)
    };
    private static Stream Fixture(string name) => typeof(PortfolioSample).Assembly
        .GetManifestResourceStream($"sample-attachment/portfolio-{name}.pdf")
        ?? throw new InvalidOperationException("The fixed original portfolio fixture is missing.");
    private static async Task<PdfDocument> Open(Stream source, bool asynchronous, CancellationToken token, bool budgetControl = false)
        => asynchronous ? await PdfDocument.OpenAsync(source, Options(budgetControl), token).ConfigureAwait(false)
            : PdfDocument.Open(source, Options(budgetControl), token);
    private static async Task Close(PdfDocument document, bool asynchronous)
    { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }
    private static async Task<PdfPortfolio?> Read(PdfDocument document, bool asynchronous, CancellationToken token)
        => asynchronous ? await document.GetPortfolioAsync(token).ConfigureAwait(false) : document.GetPortfolio(token);

    // Explicit projections keep typed value contents visible without Core JSON attributes.
    internal static object? View(PdfPortfolio? value) => value is null ? null : new
    {
        view = value.View.ToString(), value.InitialAttachmentName,
        fields = value.Fields.Select(field => new { field.Key, field.Title, kind = field.Kind.ToString(), field.Order, field.Visible, field.Editable }).ToArray(),
        value.Sort,
        items = value.Items.Select(item => new { item.AttachmentName,
            values = item.Values.Select(entry => new { entry.FieldKey, entry.Prefix, value = Value(entry.Value) }).ToArray() }).ToArray()
    };
    private static object? Value(PdfPortfolioValue? value) => value switch
    {
        null => null,
        PdfPortfolioTextValue text => new { kind = "Text", text.Value },
        PdfPortfolioDateValue date => new { kind = "Date", date.Value },
        PdfPortfolioNumberValue number => new { kind = "Number", number.Value,
            exactDecimal = number.Value.ToString(CultureInfo.InvariantCulture) },
        _ => throw new InvalidOperationException("The fixed consumer received an unselected portfolio value type.")
    };
    private static async Task Save(PdfDocumentBuilder builder, Stream output, bool asynchronous, CancellationToken token)
    {
        var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = PdfLimit, Deadline = TimeSpan.FromSeconds(30) };
        if (asynchronous) await builder.SaveAsync(output, options, token).ConfigureAwait(false);
        else builder.Save(output, options, token);
    }
    private static async Task<object> Reopen(byte[] pdf, bool asynchronous, CancellationToken token)
    {
        using var input = new MemoryStream(pdf, writable: false);
        var document = await Open(input, asynchronous, token).ConfigureAwait(false);
        PdfPortfolio? portfolio; IReadOnlyList<PdfAttachmentInfo> attachments;
        try
        {
            portfolio = await Read(document, asynchronous, token).ConfigureAwait(false);
            attachments = asynchronous ? await document.GetAttachmentsAsync(token).ConfigureAwait(false) : document.GetAttachments(token);
        }
        finally { await Close(document, asynchronous).ConfigureAwait(false); }
        input.Dispose(); return new { portfolio = View(portfolio), attachments };
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        if (recipe != "create")
        {
            using var input = Fixture(recipe == "source" ? "native" : recipe);
            if (!input.CanSeek || input.Length > PdfLimit) throw new InvalidOperationException("The fixed portfolio input exceeds the sample limit.");
            var pdf = new byte[checked((int)input.Length)];
            if (asynchronous) await input.ReadExactlyAsync(pdf, token).ConfigureAwait(false);
            else { token.ThrowIfCancellationRequested(); input.ReadExactly(pdf); }
            var observed = await Reopen(pdf, asynchronous, token).ConfigureAwait(false);
            return new(pdf, new { status = Status, recipe, asynchronous, observed,
                declaredFixture = new { fields = 10, kinds = 8, key = "file", amount = 12.5m,
                    sourceInitial = recipe == "source" ? "missing-member" : "file",
                    initialPolicy = recipe == "source" ? "container fallback" : "member hint",
                    sortPolicy = recipe == "source" ? "Title descending; omitted Amount direction defaults ascending" : "scalar Title descending" },
                limitation = "Original fixture design literals are separate from observed snapshots. No comparisons or verification ran. View, sorting and initial selection are inert metadata, without opening a member or changing inventory order." });
        }
        using var builder = Builder(); builder.AddPage(new PdfPageSize(200, 100));
        foreach (var name in new[] { "notes", "empty" })
        {
            using var data = new MemoryStream(name == "empty" ? [] : Encoding.UTF8.GetBytes("Original portfolio notes.\n"), writable: false);
            var options = new PdfAttachmentOptions { FileName = name + ".txt", MediaType = "text/plain",
                Description = "Original portfolio member", CreationDate = "D:20261018090000Z", ModificationDate = "D:20261018093000Z" };
            if (asynchronous) await builder.AddAttachmentAsync(name, data, options, token).ConfigureAwait(false);
            else builder.AddAttachment(name, data, options, token);
        }
        PdfPortfolioField[] fields =
        [
            new("Title", "Title", PdfPortfolioFieldKind.Text, 0, true, true),
            new("EventDate", "Event date", PdfPortfolioFieldKind.Date, 1),
            new("Amount", "Amount", PdfPortfolioFieldKind.Number, 2),
            new("FileName", "File", PdfPortfolioFieldKind.FileName, 3),
            new("Description", "Description", PdfPortfolioFieldKind.Description, 4),
            new("Modified", "Modified", PdfPortfolioFieldKind.ModificationDate, 5),
            new("Created", "Created", PdfPortfolioFieldKind.CreationDate, 6),
            new("ByteSize", "Bytes", PdfPortfolioFieldKind.Size, 7),
            new("PrefixOnly", "Prefix only", PdfPortfolioFieldKind.Text, 8),
            new("Empty", "Empty subitem", PdfPortfolioFieldKind.Text, 9)
        ];
        PdfPortfolioItemValue[] values = [new("Title", new PdfPortfolioTextValue("Owned notes — ação"), "Label: "),
            new("EventDate", new PdfPortfolioDateValue("D:20261018090000Z")), new("Amount", new PdfPortfolioNumberValue(AuthoredAmount)),
            new("PrefixOnly", null, "Pending: "), new("Empty", null)];
        var requested = new PdfPortfolio(PdfPortfolioView.Details, "notes", fields,
            [new PdfPortfolioSort("Title", false), new PdfPortfolioSort("Amount")], [new PdfPortfolioItem("notes", values)]);
        builder.SetPortfolio(requested, token);
        fields[0] = new("Mutated", "Caller mutation", PdfPortfolioFieldKind.Text);
        values[0] = new("Title", new PdfPortfolioTextValue("Caller mutation"));
        var authored = View(builder.GetPortfolio(token));
        using var output = Slab(); await Save(builder, output, asynchronous, token).ConfigureAwait(false);
        var pdfBytes = output.ToArray(); var reopened = await Reopen(pdfBytes, asynchronous, token).ConfigureAwait(false);
        builder.RemoveAttachment("notes", token);
        var afterMemberRemoval = View(builder.GetPortfolio(token));
        builder.SetPortfolio(null, token);
        var afterCollectionRemoval = View(builder.GetPortfolio(token));
        var remainingAttachments = builder.GetAttachments(token);
        using var cleared = Slab(); await Save(builder, cleared, asynchronous, token).ConfigureAwait(false);
        var clearedReopened = await Reopen(cleared.ToArray(), asynchronous, token).ConfigureAwait(false);
        builder.Dispose();
        return new(pdfBytes, new { status = Status, recipe, asynchronous, authored, reopened,
            afterMemberRemoval, afterCollectionRemoval, remainingAttachments, clearedReopened,
            declared = new { kinds = 8, fields = 10, amount = AuthoredAmount, initial = "notes", containerFallbackAfterInitialRemoval = true },
            limitation = "Reports are observations when invoked, without comparisons. Constructors and Set snapshot caller data. Collection membership is the entire attachment tree; missing custom values stay absent. Removing Collection retains attachments. Member removal changes reachability only. No viewer is launched and no checks ran." });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(120)); token = deadline.Token;
        using var input = Fixture(control); PdfDocument? document = null;
        try
        {
            document = await Open(input, asynchronous, token, control == "budget").ConfigureAwait(false);
            await Read(document, asynchronous, token).ConfigureAwait(false);
        }
        catch (PdfException error) when ((error.Operation is "Open" or "OpenAsync" or "GetPortfolio" or "GetPortfolioAsync")
            && ((control == "budget" && error.Code == "ResourceLimitExceeded" && error.FeatureId == "PDF-080" && error.LimitName == "MaxPortfolioFields")
                || (control != "budget" && error.Code == "MalformedInput" && error.FeatureId == "PDF-023" && error.LimitName is null)))
        {
            return new { status = Status, control, asynchronous, refused = true, error.Code,
                error.Operation, error.FeatureId, error.LimitName };
        }
        finally { if (document is not null) await Close(document, asynchronous).ConfigureAwait(false); }
        throw new InvalidOperationException("A fixed negative portfolio control unexpectedly succeeded.");
    }
}
