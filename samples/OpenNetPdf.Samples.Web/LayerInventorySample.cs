namespace OpenNetPdf.Samples.Web;

internal static class LayerInventorySample
{
    internal const string Status = "Implemented; verification deferred";
    internal static readonly string[] Controls = ["missing-name", "group-cap"];

    internal static Stream Fixture(string name) => typeof(LayerInventorySample).Assembly
        .GetManifestResourceStream($"sample-layers/{name}.pdf")
        ?? throw new InvalidOperationException("The fixed original layer fixture is missing.");
    internal static PdfOpenOptions Options(bool groupCap) => new()
    {
        LeaveOpen = true, MaxInputBytes = 65_536, MaxPages = 2, MaxIndirectObjects = 64,
        MaxOptionalContentGroups = groupCap ? 1 : 8, MaxOptionalContentMemberships = 8,
        MaxOptionalContentConfigurations = 4, MaxOptionalContentNodes = 256,
        MaxOptionalContentDepth = 16, MaxOptionalContentTextBytes = 8192,
        MaxAccountedStorageBytes = 8_388_608, MaxWorkPerOperation = 5_000_000,
        MaxLifetimeWork = 10_000_000, Deadline = TimeSpan.FromSeconds(15)
    };
    private static async Task Close(PdfDocument document, bool asynchronous)
    { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }

    // Project expression variants explicitly so JSON retains their distinct shapes.
    private static object Expression(PdfOptionalContentExpression expression) => expression switch
    {
        PdfOptionalContentGroupExpression group => new { kind = "group", group.GroupId },
        PdfOptionalContentNot negation => new { kind = "not", operand = Expression(negation.Operand) },
        PdfOptionalContentAnd conjunction => new { kind = "and", operands = conjunction.Operands.Select(Expression).ToArray() },
        PdfOptionalContentOr disjunction => new { kind = "or", operands = disjunction.Operands.Select(Expression).ToArray() },
        _ => throw new InvalidOperationException("An unknown optional-content expression was returned.")
    };

    private static object Order(PdfOptionalContentOrderNode node) => node switch
    {
        PdfOptionalContentOrderGroup group => new { kind = "group", group.GroupId },
        PdfOptionalContentOrderFolder folder => new { kind = "folder", folder.Label,
            children = folder.Children.Select(Order).ToArray() },
        _ => throw new InvalidOperationException("An unknown optional-content order node was returned.")
    };

    private static object Configuration(PdfOptionalContentConfiguration configuration) => new
    {
        configuration.Id, configuration.Name, configuration.Creator,
        baseState = configuration.BaseState.ToString(), configuration.OnGroupIds,
        configuration.OffGroupIds, configuration.Intents,
        usageApplications = configuration.UsageApplications.Select(application => new
        {
            @event = application.Event.ToString(), application.GroupIds,
            categories = application.Categories.Select(category => category.ToString()).ToArray()
        }).ToArray(),
        order = configuration.Order.Select(Order).ToArray(), configuration.RadioButtonGroups,
        configuration.LockedGroupIds, listMode = configuration.ListMode.ToString()
    };

    internal static async Task<object> Run(bool asynchronous, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30)); token = deadline.Token;
        using var input = Fixture("layers-inventory");
        var document = asynchronous
            ? await PdfDocument.OpenAsync(input, Options(false), token).ConfigureAwait(false)
            : PdfDocument.Open(input, Options(false), token);
        PdfOptionalContent graph;
        try
        {
            graph = asynchronous ? await document.GetOptionalContentAsync(token).ConfigureAwait(false)
                : document.GetOptionalContent(token);
        }
        finally { await Close(document, asynchronous).ConfigureAwait(false); }
        input.Dispose(); token.ThrowIfCancellationRequested();
        return new { status = Status, asynchronous, groups = graph.Groups,
            memberships = graph.Memberships.Select(m => new { m.Id, m.GroupIds, policy = m.Policy.ToString(),
                expression = m.Expression is null ? null : Expression(m.Expression) }).ToArray(),
            defaultConfiguration = Configuration(graph.DefaultConfiguration),
            configurations = graph.Configurations.Select(Configuration).ToArray(),
            limitation = "Detached inventory is consumed after source closure. Duplicate display names remain separate identities. Names and configuration hints are inert. Native future metadata is present in the input; the public projection does not expose every native field. No visibility evaluation, extraction, rendering, actions or preservation checks run here. Hidden content remains in the source; layers are not redaction. Results are observations without comparisons." };
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30)); token = deadline.Token;
        using var input = Fixture(control == "missing-name" ? "layers-missing-name" : "layers-inventory");
        PdfDocument? document = null;
        try
        {
            document = asynchronous
                ? await PdfDocument.OpenAsync(input, Options(control == "group-cap"), token).ConfigureAwait(false)
                : PdfDocument.Open(input, Options(control == "group-cap"), token);
            if (asynchronous) await document.GetOptionalContentAsync(token).ConfigureAwait(false);
            else document.GetOptionalContent(token);
        }
        catch (PdfException error) when (
            (error.Operation is "Open" or "OpenAsync" or "GetOptionalContent" or "GetOptionalContentAsync")
            && (control == "missing-name" && error.Code == "MalformedInput"
                    && error.FeatureId == "PDF-023" && error.LimitName is null
                || control == "group-cap" && error.Code == "ResourceLimitExceeded"
                    && error.FeatureId == "PDF-080" && error.LimitName == "MaxOptionalContentGroups"))
        {
            return new { status = Status, control, asynchronous, refused = true,
                error.Code, error.FeatureId, error.LimitName, error.Operation,
                limitation = "Only the fixed expected diagnostic is accepted; unrelated failures propagate. No consumer or verification ran while this example was authored." };
        }
        finally { if (document is not null) await Close(document, asynchronous).ConfigureAwait(false); }
        throw new InvalidOperationException("A fixed negative layer inventory control unexpectedly succeeded.");
    }
}
