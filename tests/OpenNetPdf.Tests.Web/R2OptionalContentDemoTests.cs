using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class R2OptionalContentDemoTests
{
    [Theory]
    [InlineData("")] [InlineData("/evaluate")] [InlineData("/create")]
    [InlineData("/extract")] [InlineData("/objects")] [InlineData("/assembly")]
    public async Task FixedLayerPagesExposeConsumersWithoutExternalNavigationOrUploads(string area)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync("/layers" + area, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Headers(response);
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("handler=", html); Assert.DoesNotContain("<input type=\"file\"", html);
        Assert.DoesNotContain("href=\"https://example.invalid", html);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task InventoryKeepsEqualNamesDistinctAndUsageTargetsOrderRadioLocksAndExpression(bool asynchronous)
    {
        using var json = await Json("", "Inspect", asynchronous); var root = json.RootElement;
        var groups = root.GetProperty("groups"); EqualNameGroups(groups, 2, "Same display name");
        string a = groups[0].GetProperty("id").GetString()!, b = groups[1].GetProperty("id").GetString()!;
        Assert.Equal("en-US", groups[0].GetProperty("usage").GetProperty("language").GetString());
        Assert.True(groups[0].GetProperty("usage").GetProperty("viewState").GetBoolean());
        Assert.False(groups[1].GetProperty("usage").GetProperty("printState").GetBoolean());
        Assert.Equal(.5, groups[1].GetProperty("usage").GetProperty("minimumZoom").GetDouble());
        Assert.Equal(2, groups[1].GetProperty("usage").GetProperty("maximumZoom").GetDouble());
        var config = root.GetProperty("defaultConfiguration"); Assert.Equal("Default", config.GetProperty("name").GetString());
        Assert.Equal("On", config.GetProperty("baseState").GetString()); Strings(config.GetProperty("offGroupIds"), b);
        var apps = config.GetProperty("usageApplications"); Assert.Equal(3, apps.GetArrayLength());
        Strings(apps[0].GetProperty("groupIds")); Strings(apps[1].GetProperty("groupIds")); Strings(apps[2].GetProperty("groupIds"), a);
        var folder = Assert.Single(config.GetProperty("order").EnumerateArray()); Assert.Equal("folder", folder.GetProperty("kind").GetString());
        Assert.Equal("Original folder", folder.GetProperty("label").GetString());
        Assert.Equal(new[] { a, b }, folder.GetProperty("children").EnumerateArray().Select(c => c.GetProperty("groupId").GetString()));
        Strings(Assert.Single(config.GetProperty("radioButtonGroups").EnumerateArray()), a, b); Strings(config.GetProperty("lockedGroupIds"), b);
        var alternate = Assert.Single(root.GetProperty("configurations").EnumerateArray());
        Assert.Equal("Alternate", alternate.GetProperty("name").GetString()); Assert.Equal("Off", alternate.GetProperty("baseState").GetString()); Strings(alternate.GetProperty("onGroupIds"), b);
        var membership = Assert.Single(root.GetProperty("memberships").EnumerateArray(), m => m.GetProperty("expression").ValueKind != JsonValueKind.Null);
        Assert.Equal("AnyOn", membership.GetProperty("policy").GetString()); Strings(membership.GetProperty("groupIds"), a, b);
        var expression = membership.GetProperty("expression"); Assert.Equal("or", expression.GetProperty("kind").GetString());
        Assert.Equal(a, expression.GetProperty("operands")[0].GetProperty("groupId").GetString());
        Assert.Equal("not", expression.GetProperty("operands")[1].GetProperty("kind").GetString());
        Assert.Equal(b, expression.GetProperty("operands")[1].GetProperty("operand").GetProperty("groupId").GetString());
    }

    [Fact]
    public async Task PurePolicyReportMatchesIndependentTruthTableIncludingEmptyAndIntentExcludedNegation()
    {
        using var json = await Json("/evaluate", "Run", true, "recipe=policies"); var rows = json.RootElement.GetProperty("rows");
        Assert.Equal(4, rows.GetArrayLength());
        for (int index = 0; index < 4; index++)
        {
            var row = rows[index]; bool a = index >= 2, b = index % 2 == 1;
            Assert.Equal(a, row.GetProperty("suppliedA").GetBoolean()); Assert.Equal(b, row.GetProperty("suppliedB").GetBoolean());
            var state = row.GetProperty("observed"); State(state, a, b);
            // Four policy decisions, Or(a, Not(b)), empty membership, excluded Design leaf.
            Visibility(state, "any-on", a || b); Visibility(state, "all-on", a && b);
            Visibility(state, "any-off", !a || !b); Visibility(state, "all-off", !a && !b);
            Visibility(state, "expression", a || !b); Visibility(state, "empty", true); Visibility(state, "intent-not", true);
        }
    }

    [Fact]
    public async Task EnvironmentRecommendationsRespectZoomEndpointsLanguageUserEventsAndManualOverride()
    {
        using var json = await Json("/evaluate", "Run", true, "recipe=environment"); var root = json.RootElement; var rows = root.GetProperty("rows");
        Assert.Equal(14, rows.GetArrayLength());
        for (int i = 0; i < 12; i++)
        {
            var row = rows[i]; double zoom = row.GetProperty("suppliedZoom").GetDouble(); string language = row.GetProperty("suppliedLanguage").GetString()!, user = row.GetProperty("suppliedUser").GetString()!;
            var state = row.GetProperty("observed"); Assert.Equal("Interactive", state.GetProperty("mode").GetString()); Assert.Equal("View", state.GetProperty("event").GetString());
            State(state, zoom == 1 && user == "Ashley", language == "en-GB" && user == "AM");
            Assert.Empty(state.GetProperty("manualOverrides").EnumerateArray()); Assert.NotEmpty(state.GetProperty("recommendations").EnumerateArray());
        }
        foreach (int index in new[] { 12, 13 }) { State(rows[index], true, false); Assert.Equal(index == 12 ? "Print" : "Export", rows[index].GetProperty("event").GetString()); }
        var manual = root.GetProperty("explicitOverride"); State(manual, true, true);
        var overridden = Assert.Single(manual.GetProperty("manualOverrides").EnumerateArray()); Assert.Equal("b", overridden.GetProperty("groupId").GetString()); Assert.True(overridden.GetProperty("enabled").GetBoolean());
    }

    [Fact]
    public async Task IntentAndUnchangedStatesRemainBoundToGraphAndPreservePreviousState()
    {
        using var json = await Json("/evaluate", "Run", true, "recipe=intents"); var root = json.RootElement;
        State(root.GetProperty("initial"), true, false); State(root.GetProperty("unchanged"), true, false);
        Assert.Equal("unchanged", root.GetProperty("unchanged").GetProperty("configurationId").GetString());
        Strings(root.GetProperty("emptyIntent").GetProperty("intents"));
        foreach (var membership in root.GetProperty("emptyIntent").GetProperty("memberships").EnumerateArray()) Assert.True(membership.GetProperty("visible").GetBoolean());
        Strings(root.GetProperty("allIntent").GetProperty("intents"), "All"); Visibility(root.GetProperty("allIntent"), "intent-not", false);
    }

    [Theory]
    [InlineData("affecting", false)] [InlineData("affecting", true)]
    [InlineData("empty-targets", false)] [InlineData("empty-targets", true)]
    [InlineData("excluded-intent", false)] [InlineData("excluded-intent", true)]
    public async Task NativeUnknownUsageIsScopedAfterSourceClosure(string sourceCase, bool asynchronous)
    {
        using var json = await Json("/evaluate", "Source", asynchronous, "sourceCase=" + sourceCase); var root = json.RootElement;
        foreach (string field in new[] { "initial", "print", "alternate" }) Assert.Equal(2, root.GetProperty(field).GetProperty("groupStates").GetArrayLength());
        if (sourceCase == "affecting") Diagnostic(root.GetProperty("view"), "UnsupportedFeature", "PDF-023", "Evaluate", null);
        else Assert.Equal(2, root.GetProperty("view").GetProperty("groupStates").GetArrayLength());
    }

    public static IEnumerable<object[]> AuthoredCases()
    {
        foreach (bool asynchronous in new[] { false, true })
        { yield return ["markers", asynchronous]; yield return ["programs", asynchronous]; }
    }

    [Theory] [MemberData(nameof(AuthoredCases))]
    public async Task AuthoringRetainsDeclaredGraphAndHiddenTextAfterTwoSaves(string recipe, bool asynchronous)
    {
        using var json = await Json("/create", "Report", asynchronous, "recipe=" + recipe); var root = json.RootElement;
        foreach (string field in new[] { "authored", "reopened" })
        {
            var graph = root.GetProperty(field); EqualNameGroups(graph.GetProperty("groups"), 2, "Shared display name");
            Assert.Equal(6, graph.GetProperty("memberships").GetArrayLength());
            var initial = graph.GetProperty("initial"); var states = initial.GetProperty("groupStates");
            Assert.Equal(1, states.EnumerateArray().Count(s => s.GetProperty("enabled").GetBoolean()));
            Assert.All(graph.GetProperty("alternate").GetProperty("groupStates").EnumerateArray(), s => Assert.False(s.GetProperty("enabled").GetBoolean()));
            Assert.Single(graph.GetProperty("memberships").EnumerateArray(), m => m.GetProperty("expression").ValueKind != JsonValueKind.Null);
        }
        var page = Assert.Single(root.GetProperty("allContentText").EnumerateArray()); string text = page.GetProperty("text").GetString()!;
        if (recipe == "markers") { Assert.Contains("Nested a AND b, including after Q", text); Assert.Contains("Only outer a remains here", text); Assert.Contains("Unconditional tail after both EMC operators", text); Assert.Equal(5, text.Split("Retained layer text").Length - 1); }
        else { Assert.Contains("Group program: a", text); Assert.Contains("Independent Form and tiling programs", text); }
        Assert.True(root.GetProperty("outputBytes").GetInt64() > 0); Assert.True(root.GetProperty("repeatedOutputBytes").GetInt64() > 0);
    }

    public static IEnumerable<object[]> ExtractionCases()
    {
        foreach (string recipe in new[] { "markers", "forms", "actual-visible", "actual-hidden", "mixed-all-on" })
            foreach (bool asynchronous in new[] { false, true }) yield return [recipe, asynchronous];
    }

    [Theory] [MemberData(nameof(ExtractionCases))]
    public async Task ExtractionDefaultsToAllContentAndExplicitVisibilityPreservesHiddenState(string recipe, bool asynchronous)
    {
        using var json = await Json("/extract", "Report", asynchronous, "recipe=" + recipe); var root = json.RootElement;
        string all = Text(root, "defaultAllContent"), explicitAll = Text(root, "explicitAllContent"), on = Text(root, "visibleAllOn");
        Assert.Equal(all, explicitAll); Assert.Equal(all, on);
        Assert.All(root.GetProperty("suppliedStates").GetProperty("allOn").EnumerateArray(), s => Assert.True(s.GetProperty("enabled").GetBoolean()));
        Assert.All(root.GetProperty("suppliedStates").GetProperty("allOff").EnumerateArray(), s => Assert.False(s.GetProperty("enabled").GetBoolean()));
        if (recipe == "mixed-all-on")
        {
            Assert.Contains("ONE-INDIVISIBLE-REPLACEMENT", all); Assert.DoesNotContain("VISIBLE-GLYPHS", all);
            Assert.Equal(JsonValueKind.Null, root.GetProperty("visibleInitial").ValueKind); Assert.Equal(JsonValueKind.Null, root.GetProperty("visibleAllOff").ValueKind); return;
        }
        string initial = Text(root, "visibleInitial"), off = Text(root, "visibleAllOff");
        switch (recipe)
        {
            case "markers":
                foreach (string retained in new[] { "PUBLIC-", "TAIL", "AFTER-EMC", "OUTER-", "OUTER-AFTER", "PUBLIC-END" }) Assert.Contains(retained, initial);
                foreach (string hidden in new[] { "HIDDEN-", "SPACE-", "Q-HIDDEN-", "STILL-HIDDEN-", "NESTED-", "PAIR-ALL-ON", "STREAM-ONE-", "STREAM-TWO" }) { Assert.Contains(hidden, all); Assert.DoesNotContain(hidden, initial); }
                Assert.DoesNotContain("OUTER-", off); Assert.Contains("TAIL", off);
                Assert.NotEmpty(root.GetProperty("defaultAllContent").GetProperty("search").GetProperty("matches").EnumerateArray());
                Assert.Empty(root.GetProperty("visibleInitial").GetProperty("search").GetProperty("matches").EnumerateArray());
                var allTail = GlyphAt(root.GetProperty("defaultAllContent"), all.IndexOf("TAIL", StringComparison.Ordinal));
                var visibleTail = GlyphAt(root.GetProperty("visibleInitial"), initial.IndexOf("TAIL", StringComparison.Ordinal));
                Assert.Equal(allTail.GetProperty("baseline").GetRawText(), visibleTail.GetProperty("baseline").GetRawText());
                Assert.Equal(allTail.GetProperty("advance").GetRawText(), visibleTail.GetProperty("advance").GetRawText());
                break;
            case "forms":
                Assert.Equal(2, all.Split("FORM-HIDDEN-").Length - 1); Assert.DoesNotContain("FORM-HIDDEN-", initial);
                Assert.Equal(1, initial.Split("FORM-OUTER-").Length - 1); Assert.DoesNotContain("FORM-OUTER-", off);
                Assert.Contains("PUBLIC-AFTER-FORMS", off); break;
            case "actual-visible":
                Assert.Contains("VISIBLE-REPLACEMENT", all); Assert.Contains("VISIBLE-REPLACEMENT", initial); Assert.DoesNotContain("VISIBLE-REPLACEMENT", off); break;
            case "actual-hidden":
                Assert.Contains("HIDDEN-REPLACEMENT", all); Assert.DoesNotContain("HIDDEN-REPLACEMENT", initial); Assert.DoesNotContain("HIDDEN-REPLACEMENT", off); break;
        }
        if (recipe.StartsWith("actual-", StringComparison.Ordinal))
        { Assert.DoesNotContain("UNDERLYING-GLYPHS", all); Assert.Contains("PUBLIC-BEFORE", off); Assert.Contains("PUBLIC-AFTER", off); }
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task ObjectMembershipKeepsGraphAndLinkIdentitySeparateFromPrintFlags(bool asynchronous)
    {
        using var json = await Json("/objects", "Report", asynchronous, "recipe=bindings"); var root = json.RootElement;
        foreach (string field in new[] { "authoredGraph", "reopenedGraph" }) EqualNameGroups(root.GetProperty(field).GetProperty("groups"), 2, "Shared display name");
        var decisions = root.GetProperty("authoredDecisions"); var initial = decisions.GetProperty("initial");
        Assert.True(initial.GetProperty("a").GetBoolean()); Assert.False(initial.GetProperty("b").GetBoolean()); Assert.True(initial.GetProperty("expression").GetBoolean()); Assert.True(initial.GetProperty("anyOff").GetBoolean());
        Assert.True(decisions.GetProperty("suppliedAllOn").GetProperty("b").GetBoolean()); Assert.False(decisions.GetProperty("suppliedAllOn").GetProperty("anyOff").GetBoolean());
        foreach (string field in new[] { "authoredLinks", "reopenedLinks" })
        {
            var links = Assert.Single(root.GetProperty(field).GetProperty("pageLinks").EnumerateArray()).GetProperty("links"); Assert.Equal(4, links.GetArrayLength());
            Assert.Equal(links[0].GetProperty("optionalContentMembershipId").GetString(), links[2].GetProperty("optionalContentMembershipId").GetString());
            Assert.NotEqual(links[0].GetProperty("optionalContentMembershipId").GetString(), links[1].GetProperty("optionalContentMembershipId").GetString());
            Assert.Equal(JsonValueKind.Null, links[3].GetProperty("optionalContentMembershipId").ValueKind);
            Assert.True(links[0].GetProperty("print").GetBoolean()); Assert.False(links[2].GetProperty("print").GetBoolean());
            Assert.Equal("https://example.invalid/optional-content", links[1].GetProperty("target").GetProperty("uri").GetString());
            Assert.Equal(0, links[0].GetProperty("target").GetProperty("destination").GetProperty("pageIndex").GetInt32());
        }
        Assert.Equal(3, root.GetProperty("allContentText").GetString()!.Split("Bound Form; internal marker a").Length - 1);
        Assert.True(root.GetProperty("outputBytes").GetInt64() > 0); Assert.True(root.GetProperty("repeatedOutputBytes").GetInt64() > 0);
    }

    public static IEnumerable<object[]> AssemblyCases()
    {
        foreach (string recipe in new[] { "adopt-off", "inline-membership", "empty-catalog", "shared-selection", "separate-imports", "merge-lifecycle", "set-graph", "prune-unused", "revision" })
            foreach (bool asynchronous in new[] { false, true }) yield return [recipe, asynchronous];
    }

    [Theory] [MemberData(nameof(AssemblyCases))]
    public async Task AssemblyRetainsOccurrenceIdentityAndConfigurationThroughEditsTwoSavesAndRevision(string recipe, bool asynchronous)
    {
        using var json = await Json("/assembly", "Report", asynchronous, "recipe=" + recipe); var root = json.RootElement;
        int count = recipe == "empty-catalog" ? 0 : recipe == "merge-lifecycle" ? 6 : recipe == "separate-imports" ? 4 : 2;
        foreach (string field in new[] { "afterImport", "afterEdits", "reopened" })
        {
            var graph = root.GetProperty(field).GetProperty("graph");
            EqualNameGroups(graph.GetProperty("groups"), count, recipe is "set-graph" or "prune-unused" && field != "afterImport" ? "Renamed retained group" : "Shared display name");
            Assert.Equal(count, graph.GetProperty("groupStates").GetArrayLength());
            if (recipe == "prune-unused" && field != "afterImport") Assert.Single(graph.GetProperty("memberships").EnumerateArray());
            if (count > 0) Assert.NotEmpty(graph.GetProperty("alternates").EnumerateArray());
        }
        var pages = root.GetProperty("reopened").GetProperty("pages");
        Assert.Equal(recipe == "merge-lifecycle" ? 3 : recipe == "shared-selection" || recipe == "separate-imports" ? 2 : 1, pages.GetArrayLength());
        foreach (var page in pages.EnumerateArray())
        {
            string all = page.GetProperty("allContent").GetString()!, visible = page.GetProperty("visibleOnly").GetString()!;
            if (recipe is "adopt-off" or "inline-membership" or "empty-catalog" or "set-graph") { Assert.Equal("", all); Assert.Equal("", visible); }
            else
            {
                Assert.Contains("Group b hidden by the initial configuration", all); Assert.DoesNotContain("Group b hidden by the initial configuration", visible);
                Assert.Contains("Unconditional assembly source", visible);
            }
        }
        if (recipe == "merge-lifecycle") Assert.Contains("Unconditional assembly stamp", pages[0].GetProperty("visibleOnly").GetString());
        if (recipe == "set-graph") Assert.All(root.GetProperty("afterEdits").GetProperty("graph").GetProperty("groupStates").EnumerateArray(), s => Assert.False(s.GetProperty("enabled").GetBoolean()));
        if (recipe == "empty-catalog")
        {
            Assert.Equal("Empty native catalog", root.GetProperty("reopened").GetProperty("graph").GetProperty("configuration").GetProperty("name").GetString());
            Assert.Equal("Original fixture", root.GetProperty("reopened").GetProperty("graph").GetProperty("configuration").GetProperty("creator").GetString());
            Assert.Equal(JsonValueKind.Null, root.GetProperty("explicitEmptyReopened").GetProperty("graph").GetProperty("configuration").GetProperty("name").ValueKind);
            Assert.Empty(root.GetProperty("afterExplicitEmptySet").GetProperty("groups").EnumerateArray());
        }
        if (recipe == "revision")
        { Assert.True(root.GetProperty("revision").GetProperty("appendedBytes").GetInt64() > 0); Assert.Equal(2, root.GetProperty("revised").GetProperty("graph").GetProperty("groups").GetArrayLength()); Assert.Equal(pages[0].GetProperty("allContent").GetString(), root.GetProperty("revised").GetProperty("pages")[0].GetProperty("allContent").GetString()); }
        Assert.True(root.GetProperty("firstSaveBytes").GetInt64() > 0); Assert.True(root.GetProperty("secondSaveOrRevisionBytes").GetInt64() > 0);
    }

    public static IEnumerable<object[]> Controls()
    {
        foreach (bool asynchronous in new[] { false, true })
        {
            foreach (string c in new[] { "missing-name", "group-cap" }) yield return ["", c, asynchronous];
            foreach (string c in new[] { "unmatched-end", "unfinished-save", "unknown-membership", "referenced-deletion", "inert-appearance-activation", "inert-appearance-import" }) yield return ["/create", c, asynchronous];
            foreach (string c in new[] { "mixed-actualtext", "foreign-state-visible", "foreign-state-all" }) yield return ["/extract", c, asynchronous];
            foreach (string c in new[] { "foreign-image", "unknown-image-membership", "unknown-form-membership", "unknown-link-membership", "remove-image-binding", "remove-form-binding", "remove-link-binding" }) yield return ["/objects", c, asynchronous];
            foreach (string c in new[] { "intent-conflict", "node-cap" }) yield return ["/assembly", c, asynchronous];
        }
        foreach (string c in new[] { "foreign-state", "duplicate-override", "unknown-group", "initial-environment", "missing-environment", "work" }) yield return ["/evaluate", c, true];
    }

    [Theory] [MemberData(nameof(Controls))]
    public async Task FixedControlsExposeExactOwningRefusalsAndRetainPriorGraphOrText(string area, string control, bool asynchronous)
    {
        using var json = await Json(area, "Control", asynchronous, "control=" + control, HttpStatusCode.UnprocessableEntity); var root = json.RootElement;
        Assert.Equal(control, root.GetProperty("control").GetString());
        if (area is "/extract" or "/objects")
        {
            var error = root.GetProperty("diagnostic");
            if (area == "/extract")
            {
                Assert.Equal(Text(root, "before"), Text(root, "after"));
                if (control == "mixed-actualtext") Diagnostic(error, "UnsupportedFeature", "PDF-023", asynchronous ? "GetPageTextAsync" : "GetPageText", null);
                else { Assert.Equal("ArgumentException", error.GetProperty("exception").GetString()); Assert.Equal("options", error.GetProperty("paramName").GetString()); }
            }
            else
            {
                Assert.Equal(root.GetProperty("before").GetRawText(), root.GetProperty("after").GetRawText());
                string? param = control switch { "foreign-image" => "image", "unknown-image-membership" => "membershipId", "unknown-form-membership" => "options", "unknown-link-membership" => "links", _ => null };
                Assert.Equal(param is null ? "InvalidOperationException" : "ArgumentException", error.GetProperty("exception").GetString());
                if (param is not null) Assert.Equal(param, error.GetProperty("paramName").GetString());
            }
            Assert.True(root.GetProperty("refused").GetBoolean()); return;
        }
        if (area == "/create")
        {
            Assert.True(root.GetProperty("refused").GetBoolean());
            if (control.StartsWith("inert-", StringComparison.Ordinal)) Assert.Equal(control == "inert-appearance-activation" ? 0 : 2, root.GetProperty("retainedGroupIds").GetArrayLength());
            else { Strings(root.GetProperty("observedGroupIds"), "a", "b"); Assert.Equal(control == "unknown-membership" ? "membershipId" : null, root.GetProperty("parameter").GetString()); }
            return;
        }
        if (area == "/evaluate" && control != "work")
        { Assert.True(root.GetProperty("refused").GetBoolean()); Assert.Equal(control == "foreign-state" ? "state" : "options", root.GetProperty("paramName").GetString()); return; }
        if (area == "/evaluate") Diagnostic(root, "ResourceLimitExceeded", "PDF-080", "Evaluate", "MaxWork");
        else if (area == "/assembly") Diagnostic(root, control == "node-cap" ? "ResourceLimitExceeded" : "UnsupportedFeature", control == "node-cap" ? "PDF-080" : "PDF-023", asynchronous ? "ImportPagesAsync" : "ImportPages", control == "node-cap" ? "MaxOptionalContentNodes" : null);
        else
        {
            Assert.Equal(control == "group-cap" ? "ResourceLimitExceeded" : "MalformedInput", root.GetProperty("code").GetString());
            Assert.Equal(control == "group-cap" ? "PDF-080" : "PDF-023", root.GetProperty("featureId").GetString());
            Assert.Equal(control == "group-cap" ? "MaxOptionalContentGroups" : null, root.GetProperty("limitName").GetString());
        }
    }

    [Theory]
    [InlineData("/create", "markers", "layers-created.pdf")] [InlineData("/create", "programs", "layers-created.pdf")]
    [InlineData("/objects", "bindings", "layers-objects.pdf")] [InlineData("/assembly", "adopt-off", "layers-assembled.pdf")]
    [InlineData("/assembly", "inline-membership", "layers-assembled.pdf")] [InlineData("/assembly", "empty-catalog", "layers-assembled.pdf")]
    [InlineData("/assembly", "revision", "layers-assembled.pdf")]
    public async Task DownloadsUseSafeConstantNamesAndRetainNativeInertMetadata(string area, string recipe, string filename)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/layers{area}?handler=Download&recipe={recipe}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Headers(response);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType); Assert.Equal(filename, response.Content.Headers.ContentDisposition?.FileNameStar);
        byte[] bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken); Assert.InRange(bytes.Length, 100, 1_048_576); Assert.True(bytes.AsSpan().StartsWith("%PDF-1."u8));
        if (recipe is "adopt-off" or "inline-membership")
        {
            string native = System.Text.Encoding.Latin1.GetString(bytes);
            foreach (string key in new[] { "/AMCatalog", "/AMConfiguration", "/AMGroup" }) Assert.Contains(key, native);
            Assert.Contains(recipe == "adopt-off" ? "/AMMember" : "/OCMD", native);
        }
    }

    [Theory]
    [InlineData("", "Control", "control=unknown")] [InlineData("/evaluate", "Run", "recipe=unknown")]
    [InlineData("/evaluate", "Source", "sourceCase=unknown")] [InlineData("/evaluate", "Control", "control=unknown")]
    [InlineData("/create", "Report", "recipe=unknown")] [InlineData("/create", "Download", "recipe=unknown")] [InlineData("/create", "Control", "control=unknown")]
    [InlineData("/extract", "Report", "recipe=unknown")] [InlineData("/extract", "Control", "control=unknown")]
    [InlineData("/objects", "Report", "recipe=unknown")] [InlineData("/objects", "Download", "recipe=unknown")] [InlineData("/objects", "Control", "control=unknown")]
    [InlineData("/assembly", "Report", "recipe=unknown")] [InlineData("/assembly", "Download", "recipe=unknown")] [InlineData("/assembly", "Control", "control=unknown")]
    public async Task UnknownSelectorsRefuseBeforeExecutingRecipes(string area, string handler, string query)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/layers{area}?handler={handler}&{query}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode); Headers(response);
    }

    [Theory] [InlineData(false)] [InlineData(true)]
    public async Task PreCanceledRequestPropagatesBeforeLayerImport(bool asynchronous)
    {
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        var page = new OpenNetPdf.Samples.Web.Pages.Layers.AssemblyModel { PageContext = new PageContext { HttpContext = new DefaultHttpContext { RequestAborted = canceled.Token } } };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => page.OnGetReportAsync("adopt-off", asynchronous));
    }

    private static JsonElement GlyphAt(JsonElement report, int utf16Start) => Assert.Single(report.GetProperty("glyphs").EnumerateArray(), g => g.GetProperty("utf16Start").GetInt32() == utf16Start);
    private static string Text(JsonElement root, string field) => root.GetProperty(field).GetProperty("text").GetString()!;
    private static void EqualNameGroups(JsonElement groups, int count, string name)
    { Assert.Equal(count, groups.GetArrayLength()); Assert.Equal(count, groups.EnumerateArray().Select(g => g.GetProperty("id").GetString()).Distinct(StringComparer.Ordinal).Count()); Assert.All(groups.EnumerateArray(), g => Assert.Equal(name, g.GetProperty("name").GetString())); }
    private static void State(JsonElement state, bool a, bool b)
    {
        foreach (var (id, enabled) in new[] { ("a", a), ("b", b) })
            Assert.Equal(enabled, Assert.Single(state.GetProperty("groupStates").EnumerateArray(), g => g.GetProperty("groupId").GetString() == id).GetProperty("enabled").GetBoolean());
    }
    private static void Visibility(JsonElement state, string id, bool visible) => Assert.Equal(visible, Assert.Single(state.GetProperty("memberships").EnumerateArray(), m => m.GetProperty("id").GetString() == id).GetProperty("visible").GetBoolean());
    private static void Strings(JsonElement array, params string[] values) => Assert.Equal(values, array.EnumerateArray().Select(v => v.GetString()));
    private static void Diagnostic(JsonElement error, string code, string feature, string operation, string? limit)
    { Assert.Equal(code, error.GetProperty("code").GetString()); Assert.Equal(feature, error.GetProperty("featureId").GetString()); Assert.Equal(operation, error.GetProperty("operation").GetString()); Assert.Equal(limit, error.GetProperty("limitName").GetString()); }
    private static void Headers(HttpResponseMessage response)
    { Assert.Equal("no-store", response.Headers.CacheControl?.ToString()); Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options"))); }
    private static async Task<JsonDocument> Json(string area, string handler, bool asynchronous, string extra = "", HttpStatusCode status = HttpStatusCode.OK)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/layers{area}?handler={handler}&asynchronous={asynchronous}&{extra}", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == status,
            $"Expected {status}; actual {response.StatusCode}: {body[..Math.Min(body.Length, 2000)]}");
        Headers(response); Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(body);
    }
}
