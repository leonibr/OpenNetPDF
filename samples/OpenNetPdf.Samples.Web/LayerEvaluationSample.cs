namespace OpenNetPdf.Samples.Web;

internal static class LayerEvaluationSample
{
    internal const string Status = "Implemented; verification deferred";
    internal static readonly string[] Recipes = ["policies", "environment", "intents"];
    internal static readonly string[] SourceCases = ["affecting", "empty-targets", "excluded-intent"];
    internal static readonly string[] Controls = ["foreign-state", "duplicate-override", "unknown-group", "initial-environment", "missing-environment", "work"];

    private static PdfOptionalContent Graph()
    {
        PdfOptionalContentGroup[] groups =
        [
            new("a", "Shared display name", ["View"], new PdfOptionalContentUsage(
                Language: "en-US", PreferredLanguage: true, ViewState: true, PrintState: true,
                ExportState: true, MinimumZoom: 1, MaximumZoom: 2,
                UserType: PdfOptionalContentUserType.Individual, UserNames: ["Ashley"])),
            new("b", "Shared display name", ["View"], new PdfOptionalContentUsage(
                Language: "en", PreferredLanguage: true, ViewState: true, PrintState: false,
                ExportState: false, MinimumZoom: 1, MaximumZoom: 3,
                UserType: PdfOptionalContentUserType.Individual, UserNames: ["AM"])),
            new("design", "Design only", ["Design"])
        ];
        PdfOptionalContentMembership[] memberships =
        [
            new("any-on", ["a", "b"], PdfOptionalContentPolicy.AnyOn),
            new("all-on", ["a", "b"], PdfOptionalContentPolicy.AllOn),
            new("any-off", ["a", "b"], PdfOptionalContentPolicy.AnyOff),
            new("all-off", ["a", "b"], PdfOptionalContentPolicy.AllOff),
            new("empty", [], PdfOptionalContentPolicy.AnyOn),
            new("expression", [], Expression: new PdfOptionalContentOr(
                [new PdfOptionalContentGroupExpression("a"),
                    new PdfOptionalContentNot(new PdfOptionalContentGroupExpression("b"))])),
            new("intent-not", [], Expression: new PdfOptionalContentNot(
                new PdfOptionalContentGroupExpression("design")))
        ];
        var configuration = new PdfOptionalContentConfiguration("default", OffGroupIds: ["b"],
            UsageApplications:
            [
                new(PdfOptionalContentEvent.View, ["a", "b"],
                    [PdfOptionalContentUsageCategory.View, PdfOptionalContentUsageCategory.Zoom,
                        PdfOptionalContentUsageCategory.Language, PdfOptionalContentUsageCategory.User]),
                new(PdfOptionalContentEvent.View, [], [PdfOptionalContentUsageCategory.Zoom]),
                new(PdfOptionalContentEvent.Print, ["a", "b"], [PdfOptionalContentUsageCategory.Print]),
                new(PdfOptionalContentEvent.Export, ["a", "b"], [PdfOptionalContentUsageCategory.Export])
            ]);
        return new(groups, memberships, configuration,
        [
            new("unchanged", BaseState: PdfOptionalContentBaseState.Unchanged),
            new("empty-intent", Intents: []),
            new("all-intent", Intents: ["All"])
        ]);
    }

    private static object Describe(PdfOptionalContent graph, PdfOptionalContentState state, CancellationToken token)
        => new { state.ConfigurationId, mode = state.Mode.ToString(), @event = state.Event.ToString(),
            state.Intents, state.GroupStates, state.ManualOverrides, state.Recommendations,
            memberships = graph.Memberships.Select(membership => new
            {
                membership.Id, policy = membership.Policy.ToString(),
                visible = graph.IsVisible(membership.Id, state, token)
            }).ToArray() };

    internal static object Run(string recipe, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30)); token = deadline.Token;
        var graph = Graph();
        if (recipe == "policies")
        {
            var rows = new List<object>(4);
            foreach (var a in new[] { false, true })
            foreach (var b in new[] { false, true })
            {
                token.ThrowIfCancellationRequested();
                var state = graph.Evaluate(new PdfOptionalContentEvaluationOptions
                { Overrides = [new("a", a), new("b", b)] }, token);
                rows.Add(new { suppliedA = a, suppliedB = b, observed = Describe(graph, state, token) });
            }
            return new { status = Status, recipe, rows,
                limitation = "Four explicit input combinations report actual policy/VE results without truth-table assertions. Empty membership has no visibility constraint. No pixels or extracted text are produced." };
        }
        if (recipe == "environment")
        {
            var rows = new List<object>(14);
            foreach (var zoom in new[] { 1.0, 2.0 })
            foreach (var language in new[] { "en-US", "EN-us", "en-GB" })
            foreach (var user in new[] { "Ashley", "AM" })
            {
                var state = graph.Evaluate(new PdfOptionalContentEvaluationOptions
                {
                    Mode = PdfOptionalContentEvaluationMode.Interactive, Magnification = zoom,
                    Language = language, UserType = PdfOptionalContentUserType.Individual, UserName = user
                }, token);
                rows.Add(new { suppliedZoom = zoom, suppliedLanguage = language, suppliedUser = user,
                    observed = Describe(graph, state, token) });
            }
            foreach (var selectedEvent in new[] { PdfOptionalContentEvent.Print, PdfOptionalContentEvent.Export })
            {
                var state = graph.Evaluate(new PdfOptionalContentEvaluationOptions
                { Mode = PdfOptionalContentEvaluationMode.Interactive, Event = selectedEvent }, token);
                rows.Add(Describe(graph, state, token));
            }
            var overridden = graph.Evaluate(new PdfOptionalContentEvaluationOptions
            {
                Mode = PdfOptionalContentEvaluationMode.Interactive, Event = PdfOptionalContentEvent.Print,
                Overrides = [new("b", true)]
            }, token);
            return new { status = Status, recipe, rows, explicitOverride = Describe(graph, overridden, token),
                limitation = "Environment facts are literal caller inputs, never OS/browser/account/printer probes. Zoom endpoints and exact/preferred language inputs are observations; recommendations and manual overrides are separate. No UI click/radio behavior or rendering is simulated." };
        }
        var initial = graph.Evaluate(cancellationToken: token);
        var unchanged = graph.Evaluate(new PdfOptionalContentEvaluationOptions
        { ConfigurationId = "unchanged", PreviousState = initial }, token);
        var emptyIntent = graph.Evaluate(new PdfOptionalContentEvaluationOptions { ConfigurationId = "empty-intent" }, token);
        var allIntent = graph.Evaluate(new PdfOptionalContentEvaluationOptions { ConfigurationId = "all-intent" }, token);
        return new { status = Status, recipe, initial = Describe(graph, initial, token),
            unchanged = Describe(graph, unchanged, token), emptyIntent = Describe(graph, emptyIntent, token),
            allIntent = Describe(graph, allIntent, token),
            limitation = "States bind this immutable graph identity. Unchanged receives an explicit previous state. Intent participation may remove a whole constraint, including a negated leaf; no invented OFF bit is negated. Older snapshots remain historical data. Equal display names are not identity." };
    }

    internal static async Task<object> RunSource(string sourceCase, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(SourceCases, sourceCase) < 0) throw new ArgumentOutOfRangeException(nameof(sourceCase));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30)); token = deadline.Token;
        using var input = LayerInventorySample.Fixture(sourceCase switch
        {
            "empty-targets" => "layers-empty-unknown-category",
            "excluded-intent" => "layers-excluded-unknown-category",
            _ => "layers-unknown-category"
        });
        var document = asynchronous
            ? await PdfDocument.OpenAsync(input, LayerInventorySample.Options(false), token).ConfigureAwait(false)
            : PdfDocument.Open(input, LayerInventorySample.Options(false), token);
        PdfOptionalContent graph;
        try
        {
            graph = asynchronous ? await document.GetOptionalContentAsync(token).ConfigureAwait(false)
                : document.GetOptionalContent(token);
        }
        finally { if (asynchronous) await document.DisposeAsync().ConfigureAwait(false); else document.Dispose(); }
        input.Dispose();
        var initial = Describe(graph, graph.Evaluate(cancellationToken: token), token);
        var print = Describe(graph, graph.Evaluate(new PdfOptionalContentEvaluationOptions
        { Mode = PdfOptionalContentEvaluationMode.Interactive, Event = PdfOptionalContentEvent.Print }, token), token);
        var alternate = Describe(graph, graph.Evaluate(new PdfOptionalContentEvaluationOptions
        { Mode = PdfOptionalContentEvaluationMode.Interactive, ConfigurationId = graph.Configurations[0].Id }, token), token);
        object view;
        if (sourceCase != "affecting")
            view = Describe(graph, graph.Evaluate(new PdfOptionalContentEvaluationOptions
            {
                Mode = PdfOptionalContentEvaluationMode.Interactive,
                ConfigurationId = sourceCase == "excluded-intent" ? graph.Configurations[1].Id : null
            }, token), token);
        else
        {
            try
            {
                graph.Evaluate(new PdfOptionalContentEvaluationOptions
                { Mode = PdfOptionalContentEvaluationMode.Interactive }, token);
                throw new InvalidOperationException("The fixed unknown-category control unexpectedly succeeded.");
            }
            catch (PdfException error) when (error.Code == "UnsupportedFeature" && error.FeatureId == "PDF-023"
                && error.Operation == "Evaluate" && error.LimitName is null)
            { view = new { refused = true, error.Code, error.FeatureId, error.Operation, error.LimitName }; }
        }
        return new { status = Status, sourceCase, asynchronous, initial, print, alternate, view,
            limitation = "Original owners close before evaluation. An unknown native category remains associated with its own application; it does not block initial mode, another event/configuration, an empty target list or wholly intent-excluded targets. Only the affecting fixed case accepts the narrow unsupported diagnostic. Observations are unverified; no rendering or permanent removal occurs." };
    }

    internal static object Control(string control, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(30)); token = deadline.Token;
        var graph = Graph();
        try
        {
            if (control == "foreign-state")
                graph.IsVisible("any-on", Graph().Evaluate(cancellationToken: token), token);
            else
                graph.Evaluate(control switch
                {
                    "duplicate-override" => new PdfOptionalContentEvaluationOptions { Overrides = [new("a", true), new("a", false)] },
                    "unknown-group" => new PdfOptionalContentEvaluationOptions { Overrides = [new("absent", true)] },
                    "initial-environment" => new PdfOptionalContentEvaluationOptions { Magnification = 1 },
                    "missing-environment" => new PdfOptionalContentEvaluationOptions { Mode = PdfOptionalContentEvaluationMode.Interactive },
                    "work" => new PdfOptionalContentEvaluationOptions { MaxWork = 1 },
                    _ => throw new ArgumentOutOfRangeException(nameof(control))
                }, token);
        }
        catch (ArgumentException error) when (control != "work"
            && error.ParamName == (control == "foreign-state" ? "state" : "options"))
        {
            return new { status = Status, control, refused = true, error.ParamName,
                limitation = "Only the intended argument diagnostic is accepted; unexpected success and unrelated errors propagate. No verification ran." };
        }
        catch (PdfException error) when (control == "work" && error.Code == "ResourceLimitExceeded"
            && error.FeatureId == "PDF-080" && error.Operation == "Evaluate" && error.LimitName == "MaxWork")
        {
            return new { status = Status, control, refused = true, error.Code, error.FeatureId,
                error.Operation, error.LimitName, limitation = "A positive one-unit work cap is reported without comparisons. This consumer has not run." };
        }
        throw new InvalidOperationException("A fixed negative layer evaluation control unexpectedly succeeded.");
    }
}
