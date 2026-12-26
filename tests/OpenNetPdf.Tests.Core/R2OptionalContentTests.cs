using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2OptionalContentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false, false, false, false, true, true)]
    [InlineData(false, true, true, false, true, false)]
    [InlineData(true, false, true, false, true, false)]
    [InlineData(true, true, true, true, false, false)]
    public void FourPoliciesHaveIndependentLiteralTruthTables(bool a, bool b, bool anyOn, bool allOn, bool anyOff, bool allOff)
    {
        var graph = Graph();
        var state = graph.Evaluate(new() { Overrides = [new("a", a), new("b", b)] }, Token);
        Assert.Equal(new[] { new PdfOptionalContentOverride("a", a), new("b", b) }, state.GroupStates);
        Assert.Equal(anyOn, graph.IsVisible("any-on", state, Token));
        Assert.Equal(allOn, graph.IsVisible("all-on", state, Token));
        Assert.Equal(anyOff, graph.IsVisible("any-off", state, Token));
        Assert.Equal(allOff, graph.IsVisible("all-off", state, Token));
        foreach (var id in new[] { "empty-any-on", "empty-all-on", "empty-any-off", "empty-all-off" })
            Assert.True(graph.IsVisible(id, state, Token));
        Assert.Equal(2, state.ManualOverrides.Count);
        Assert.Empty(state.Recommendations);
    }

    [Theory]
    [InlineData(false, false, false, false, true)]
    [InlineData(false, true, false, true, true)]
    [InlineData(true, false, true, true, false)]
    [InlineData(true, true, true, false, false)]
    public void ExpressionsUseGroupIdentityNegationAndSharedAcyclicOperands(bool a, bool b, bool leaf, bool xor, bool notA)
    {
        var shared = new PdfOptionalContentGroupExpression("a");
        var graph = new PdfOptionalContent([new("a", "Same", ["View"]), new("b", "Same", ["View"])],
            [new("leaf", [], Expression: shared),
             new("not", [], Expression: new PdfOptionalContentNot(shared)),
             new("xor", ["a", "b"], PdfOptionalContentPolicy.AllOff,
                 new PdfOptionalContentOr([
                     new PdfOptionalContentAnd([shared, new PdfOptionalContentNot(new PdfOptionalContentGroupExpression("b"))]),
                     new PdfOptionalContentAnd([new PdfOptionalContentNot(shared), new PdfOptionalContentGroupExpression("b")])]))],
            new("default"), []);
        var state = graph.Evaluate(new() { Overrides = [new("a", a), new("b", b)] }, Token);
        Assert.Equal(leaf, graph.IsVisible("leaf", state, Token));
        Assert.Equal(notA, graph.IsVisible("not", state, Token));
        Assert.Equal(xor, graph.IsVisible("xor", state, Token));
    }

    [Fact]
    public void ExcludedIntentsAreNeutralEvenInsideNegationAndOffPolicies()
    {
        var graph = new PdfOptionalContent([new("design", "Design", ["Design"]), new("empty", "No intent", [])],
            [new("not-design", [], Expression: new PdfOptionalContentNot(new PdfOptionalContentGroupExpression("design"))),
             new("off", ["design", "empty"], PdfOptionalContentPolicy.AllOff),
             new("mixed", [], Expression: new PdfOptionalContentAnd([
                 new PdfOptionalContentNot(new PdfOptionalContentGroupExpression("design")),
                 new PdfOptionalContentGroupExpression("empty")]))],
            new("default", OffGroupIds: ["design", "empty"]), []);
        var state = graph.Evaluate(cancellationToken: Token);
        Assert.All(state.GroupStates, item => Assert.False(item.Enabled));
        foreach (var id in new[] { "design", "empty", "not-design", "off", "mixed" })
            Assert.True(graph.IsVisible(id, state, Token));
    }

    [Fact]
    public void ConfigurationsAndOverridesRetainPreviousStatesWithoutChangingInitialState()
    {
        var graph = Graph();
        var initial = graph.Evaluate(cancellationToken: Token);
        Assert.Equal("default", initial.ConfigurationId);
        Assert.Equal(new[] { "View" }, initial.Intents);
        Assert.True(graph.IsVisible("a", initial, Token)); Assert.False(graph.IsVisible("b", initial, Token));
        var off = graph.Evaluate(new() { ConfigurationId = "off" }, Token);
        Assert.All(off.GroupStates, item => Assert.False(item.Enabled));
        var changed = graph.Evaluate(new()
        {
            ConfigurationId = "unchanged", Mode = PdfOptionalContentEvaluationMode.Interactive,
            PreviousState = off, Overrides = [new("a", true)]
        }, Token);
        Assert.True(graph.IsVisible("a", changed, Token)); Assert.True(graph.IsVisible("b", changed, Token));
        Assert.Equal(new[] { new PdfOptionalContentOverride("a", true) }, changed.ManualOverrides);
        Assert.Empty(changed.Recommendations);
        Assert.False(graph.IsVisible("b", initial, Token));
        Assert.Equal("options", Assert.Throws<ArgumentException>(() => graph.Evaluate(new() { ConfigurationId = "unchanged" }, Token)).ParamName);
    }

    [Theory]
    [InlineData(0.49, false)]
    [InlineData(0.5, true)]
    [InlineData(1.99, true)]
    [InlineData(2.0, false)]
    public void InteractiveZoomUsesInclusiveMinimumExclusiveMaximumAndManualPrecedence(double zoom, bool expected)
    {
        var graph = UsageGraph(new(MinimumZoom: .5, MaximumZoom: 2), PdfOptionalContentUsageCategory.Zoom);
        var initial = graph.Evaluate(cancellationToken: Token);
        Assert.True(graph.IsVisible("a", initial, Token)); Assert.Empty(initial.Recommendations);
        var automatic = graph.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive, Magnification = zoom }, Token);
        Assert.Equal(expected, graph.IsVisible("a", automatic, Token));
        Assert.Equal(new[] { new PdfOptionalContentOverride("a", expected) }, automatic.Recommendations);
        var manual = graph.Evaluate(new()
        {
            Mode = PdfOptionalContentEvaluationMode.Interactive, Magnification = zoom,
            Overrides = [new("a", !expected)]
        }, Token);
        Assert.Equal(!expected, graph.IsVisible("a", manual, Token));
        Assert.Equal(automatic.Recommendations, manual.Recommendations);
        Assert.Equal(new[] { new PdfOptionalContentOverride("a", !expected) }, manual.ManualOverrides);
    }

    [Theory]
    [InlineData("en-us", true, false, false)]
    [InlineData("EN-gb", false, true, false)]
    [InlineData("en-AU", true, false, false)]
    [InlineData("enochian", false, false, false)]
    [InlineData("fr", false, false, true)]
    public void LanguageRecommendationsPreferExactCaseInsensitiveTagsBeforePreferredPrimaryMatches(string language, bool us, bool gb, bool fr)
    {
        var graph = new PdfOptionalContent([
            new("us", "US", ["View"], new(Language: "en-US", PreferredLanguage: true)),
            new("gb", "GB", ["View"], new(Language: "en-GB")),
            new("fr", "French", ["View"], new(Language: "fr"))], [],
            new("default", UsageApplications: [new(PdfOptionalContentEvent.View, ["us", "gb", "fr"], [PdfOptionalContentUsageCategory.Language])]), []);
        var state = graph.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive, Language = language }, Token);
        Assert.Equal(new[] { new PdfOptionalContentOverride("us", us), new("gb", gb), new("fr", fr) }, state.Recommendations);
        Assert.Equal(us, graph.IsVisible("us", state, Token));
        Assert.Equal(gb, graph.IsVisible("gb", state, Token));
        Assert.Equal(fr, graph.IsVisible("fr", state, Token));
    }

    [Theory]
    [InlineData(PdfOptionalContentEvent.View, false)]
    [InlineData(PdfOptionalContentEvent.Print, true)]
    [InlineData(PdfOptionalContentEvent.Export, false)]
    public void UsageEventsAreExplicitAndMultipleRecommendationsCombineWithAnd(PdfOptionalContentEvent @event, bool expected)
    {
        var graph = new PdfOptionalContent([new("a", "A", ["View"], new(ViewState: false, PrintState: true, ExportState: false))], [],
            new("default", UsageApplications: [
                new(PdfOptionalContentEvent.View, ["a"], [PdfOptionalContentUsageCategory.View, PdfOptionalContentUsageCategory.Print]),
                new(PdfOptionalContentEvent.Print, ["a"], [PdfOptionalContentUsageCategory.Print]),
                new(PdfOptionalContentEvent.Export, ["a"], [PdfOptionalContentUsageCategory.Export])]), []);
        var state = graph.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive, Event = @event }, Token);
        Assert.Equal(@event, state.Event);
        Assert.Equal(expected, graph.IsVisible("a", state, Token));
        Assert.Single(state.Recommendations);
    }

    [Theory]
    [InlineData(PdfOptionalContentUserType.Individual, "Ashley", true)]
    [InlineData(PdfOptionalContentUserType.Individual, "ashley", false)]
    [InlineData(PdfOptionalContentUserType.Organization, "Ashley", false)]
    public void UserRecommendationRequiresExactNameAndType(PdfOptionalContentUserType type, string name, bool expected)
    {
        var graph = UsageGraph(new(UserType: PdfOptionalContentUserType.Individual, UserNames: ["Ashley"]), PdfOptionalContentUsageCategory.User);
        var state = graph.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive, UserType = type, UserName = name }, Token);
        Assert.Equal(expected, graph.IsVisible("a", state, Token));
    }

    [Theory]
    [InlineData(PdfOptionalContentUsageCategory.Zoom)]
    [InlineData(PdfOptionalContentUsageCategory.Language)]
    [InlineData(PdfOptionalContentUsageCategory.User)]
    public void MissingEnvironmentIsAnOptionsErrorOnlyWhenTheUsageActuallyApplies(PdfOptionalContentUsageCategory category)
    {
        var usage = new PdfOptionalContentUsage(MinimumZoom: 1, Language: "en", UserType: PdfOptionalContentUserType.Individual, UserNames: ["Ashley"]);
        var graph = UsageGraph(usage, category);
        Assert.Equal("options", Assert.Throws<ArgumentException>(() => graph.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive }, Token)).ParamName);
        Assert.Empty(graph.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive, Event = PdfOptionalContentEvent.Print }, Token).Recommendations);
        var empty = new PdfOptionalContent(graph.Groups, [], new("default", UsageApplications: [new(PdfOptionalContentEvent.View, [], [category])]), []);
        Assert.Empty(empty.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive }, Token).Recommendations);
        var noUsage = UsageGraph(null, category);
        Assert.Empty(noUsage.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive }, Token).Recommendations);
    }

    [Fact]
    public void ConstructorsAndEvaluationCopyCallerListsIncludingNestedLists()
    {
        string[] intents = ["View"]; string[] ids = ["a"];
        PdfOptionalContentGroup[] groups = [new("a", "Original", intents)];
        PdfOptionalContentOrderNode[] children = [new PdfOptionalContentOrderGroup("a")];
        IReadOnlyList<string>[] radios = [ids];
        var graph = new PdfOptionalContent(groups, [], new("default", Order: [new PdfOptionalContentOrderFolder(null, children)], RadioButtonGroups: radios), []);
        intents[0] = "Design"; ids[0] = "missing"; groups[0] = new("wrong", "Changed", ["Design"]); children[0] = new PdfOptionalContentOrderGroup("missing");
        PdfOptionalContentOverride[] overrides = [new("a", false)];
        var state = graph.Evaluate(new() { Overrides = overrides }, Token); overrides[0] = new("a", true);
        Assert.Equal("Original", Assert.Single(graph.Groups).Name);
        Assert.Equal(new[] { "View" }, graph.Groups[0].Intents);
        Assert.Equal("a", Assert.IsType<PdfOptionalContentOrderGroup>(Assert.Single(Assert.IsType<PdfOptionalContentOrderFolder>(Assert.Single(graph.DefaultConfiguration.Order)).Children)).GroupId);
        Assert.Equal(new[] { "a" }, Assert.Single(graph.DefaultConfiguration.RadioButtonGroups));
        Assert.False(Assert.Single(state.ManualOverrides).Enabled);
        Assert.False(graph.IsVisible("a", state, Token));
        Assert.False(graph.Groups is PdfOptionalContentGroup[]);
        Assert.False(state.GroupStates is PdfOptionalContentOverride[]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeInventoryKeepsEqualNamesDistinctAndDetachedMetadataAndStableSnapshotIdentity(bool asynchronous)
    {
        PdfOptionalContent graph; PdfOptionalContentState state;
        using (var input = new MemoryStream(Native(), false))
        {
            await using var reader = await Open(input, asynchronous);
            graph = await Inventory(reader, asynchronous); state = graph.Evaluate(cancellationToken: Token);
            var repeated = await Inventory(reader, asynchronous);
            Assert.True(repeated.IsVisible(repeated.Groups[0].Id, state, Token));
        }
        AssertNativeGraph(graph);
        Assert.True(graph.IsVisible(graph.Groups[0].Id, state, Token));
        Assert.False(graph.IsVisible(graph.Groups[1].Id, state, Token));
        var alternate = graph.Evaluate(new() { ConfigurationId = Assert.Single(graph.Configurations).Id }, Token);
        Assert.False(graph.IsVisible(graph.Groups[0].Id, alternate, Token));
        Assert.True(graph.IsVisible(graph.Groups[1].Id, alternate, Token));
    }

    [Theory]
    [InlineData(false, "absent")]
    [InlineData(false, "null")]
    [InlineData(false, "empty")]
    [InlineData(false, "one")]
    [InlineData(true, "absent")]
    [InlineData(true, "null")]
    [InlineData(true, "empty")]
    [InlineData(true, "one")]
    public async Task NativeUsageMissingNullAndEmptyTargetsAffectNoGroupsAndRetainSpellingOnCopy(bool asynchronous, string mode)
    {
        using var input = new MemoryStream(Native(usageTargets: mode), false);
        using var builder = PdfDocumentBuilder.Create();
        await using (var reader = await Open(input, asynchronous))
        {
            var graph = await Inventory(reader, asynchronous);
            var application = Assert.Single(graph.DefaultConfiguration.UsageApplications);
            if (mode == "one") Assert.Equal(new[] { graph.Groups[0].Id }, application.GroupIds); else Assert.Empty(application.GroupIds);
            var state = graph.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive }, Token);
            Assert.Equal(mode == "one" ? 1 : 0, state.Recommendations.Count);
            Assert.Equal(mode != "one", graph.IsVisible(graph.Groups[0].Id, state, Token));
            await Import(builder, reader, [0], asynchronous);
        }
        var bytes = await Save(builder, asynchronous);
        using var output = new MemoryStream(bytes, false); await using var reopened = await Open(output, asynchronous);
        var copied = await Inventory(reopened, asynchronous);
        Assert.Equal(mode == "one" ? 1 : 0, Assert.Single(copied.DefaultConfiguration.UsageApplications).GroupIds.Count);
        var nativeText = Encoding.Latin1.GetString(bytes);
        RetainedText("application-extra", nativeText);
        RetainedText("owned-extra", nativeText);
        RetainedText("catalog-extra", nativeText);
        var applicationBody = Regex.Match(nativeText, @"/AS\s*\[\s*<<(?<body>.*?)>>", RegexOptions.Singleline).Groups["body"].Value;
        Assert.NotEmpty(applicationBody);
        if (mode == "absent") Assert.DoesNotContain("/OCGs", applicationBody);
        else if (mode == "null") Assert.Matches(@"/OCGs\s+null\b", applicationBody);
        else if (mode == "empty") Assert.Matches(@"/OCGs\s*\[\s*\]", applicationBody);
        else Assert.Matches(@"/OCGs\s*\[\s*\d+\s+\d+\s+R\s*\]", applicationBody);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SourceDefaultOffIsAdoptedAndRepeatedSelectionsShareGroupsOnlyWithinTheirImport(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        using (var input = new MemoryStream(Native(defaultOff: true), false))
        {
            await using var source = await Open(input, asynchronous);
            await Import(builder, source, [0, 0], asynchronous);
            Assert.Equal(2, builder.GetOptionalContent(Token).Groups.Count);
            await Import(builder, source, [0], asynchronous);
        }
        var graph = builder.GetOptionalContent(Token);
        Assert.Equal(4, graph.Groups.Count); Assert.Equal(4, graph.Groups.Select(group => group.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(graph.Evaluate(cancellationToken: Token).GroupStates, item => Assert.False(item.Enabled));
        var historical = graph.Evaluate(cancellationToken: Token);
        builder.ReorderPages([2, 0, 1], Token); builder.SetPageRotation(0, 90, Token);
        builder.SetPageCropBox(0, new(5, 5, 190, 95), Token);
        builder.ResizePage(1, new(100, 50), PdfPageResizeMode.ScaleContent, Token);
        builder.RemovePage(2, cancellationToken: Token);
        Assert.False(builder.GetOptionalContent(Token).IsVisible(graph.Groups[0].Id, historical, Token));
        var first = await Save(builder, asynchronous); var second = await Save(builder, asynchronous);
        foreach (var bytes in new[] { first, second })
        {
            using var input = new MemoryStream(bytes, false); await using var reader = await Open(input, asynchronous);
            Assert.Equal(2, reader.PageCount);
            var reopened = await Inventory(reader, asynchronous);
            Assert.Equal(4, reopened.Groups.Count);
            Assert.All(reopened.Evaluate(cancellationToken: Token).GroupStates, item => Assert.False(item.Enabled));
            RetainedText("owned-extra", Encoding.Latin1.GetString(bytes));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MergedAlternateConfigurationsOnlyChangeImportedGroups(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(200, 100));
        builder.SetOptionalContent(new([new("destination", "Same", ["View"])], [], new("default"), []), Token);
        using (var input = new MemoryStream(Native(), false))
        {
            await using var source = await Open(input, asynchronous); await Import(builder, source, [0], asynchronous);
        }
        var graph = builder.GetOptionalContent(Token); Assert.Equal(3, graph.Groups.Count);
        var initial = graph.Evaluate(cancellationToken: Token);
        Assert.True(graph.IsVisible("destination", initial, Token));
        var alternate = Assert.Single(graph.Configurations);
        Assert.Equal(PdfOptionalContentBaseState.Unchanged, alternate.BaseState);
        var changed = graph.Evaluate(new() { ConfigurationId = alternate.Id, Mode = PdfOptionalContentEvaluationMode.Interactive, PreviousState = initial }, Token);
        Assert.Equal(new[] { true, false, true }, changed.GroupStates.Select(item => item.Enabled));
        var bytes = await Save(builder, asynchronous);
        using var output = new MemoryStream(bytes, false); await using var reader = await Open(output, asynchronous);
        var reopened = await Inventory(reader, asynchronous);
        var reopenedState = reopened.Evaluate(cancellationToken: Token);
        var switched = reopened.Evaluate(new() { ConfigurationId = Assert.Single(reopened.Configurations).Id,
            Mode = PdfOptionalContentEvaluationMode.Interactive, PreviousState = reopenedState }, Token);
        Assert.Equal(new[] { true, false, true }, switched.GroupStates.Select(item => item.Enabled));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InlineMembershipsRetainDistinctSyntacticInstancesThroughSourceCloseAndTwoSaves(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        using (var input = new MemoryStream(Native(inline: true), false))
        {
            await using var source = await Open(input, asynchronous);
            var native = await Inventory(source, asynchronous);
            Assert.Equal(3, native.Memberships.Count);
            Assert.Equal(3, native.Memberships.Select(item => item.Id).Distinct(StringComparer.Ordinal).Count());
            await Import(builder, source, [0, 0], asynchronous);
        }
        Assert.Equal(3, builder.GetOptionalContent(Token).Memberships.Count);
        foreach (var bytes in new[] { await Save(builder, asynchronous), await Save(builder, asynchronous) })
        {
            using var input = new MemoryStream(bytes, false); await using var reader = await Open(input, asynchronous);
            var graph = await Inventory(reader, asynchronous);
            Assert.Equal(3, graph.Memberships.Count); Assert.Equal(2, graph.Groups.Count);
            var state = graph.Evaluate(cancellationToken: Token);
            Assert.All(graph.Memberships, item => Assert.True(graph.IsVisible(item.Id, state, Token)));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LayeredImagesAndMasksKeepSeparateResourceCeilings(bool asynchronous)
    {
        foreach (int count in new[] { 1, 2 })
        {
            using var builder = PdfDocumentBuilder.Create(); builder.SetOptionalContent(Graph(), Token);
            var page = builder.AddPage(new(100, 100));
            page.BeginOptionalContent("b", Token);
            for (int i = 0; i < count; i++)
            {
                using var png = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "R1Png", "rgba.png"));
                var image = asynchronous ? await builder.AddPngAsync(png, cancellationToken: Token) : builder.AddPng(png, cancellationToken: Token);
                page.DrawImage(image, 10 + 20 * i, 10, 10, 10, Token);
            }
            page.EndOptionalContent(Token);
            var bytes = await Save(builder, asynchronous);
            using var input = new MemoryStream(bytes, false);
            var options = new PdfOpenOptions { LeaveOpen = true, MaxImageResources = count, MaxImageMaskResources = 1 };
            if (count == 1)
            {
                await using var reader = asynchronous ? await PdfDocument.OpenAsync(input, options, Token) : PdfDocument.Open(input, options, Token);
                Assert.Equal(2, (await Inventory(reader, asynchronous)).Groups.Count);
                Assert.Equal("", (await Text(reader, new() { OptionalContentMode = PdfOptionalContentMode.VisibleOnly }, asynchronous)).Text);
            }
            else
            {
                var error = asynchronous
                    ? await Assert.ThrowsAsync<PdfException>(() => PdfDocument.OpenAsync(input, options, Token))
                    : Assert.Throws<PdfException>(() => PdfDocument.Open(input, options, Token));
                Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
                Assert.Equal("MaxImageMaskResources", error.LimitName);
                Assert.Equal(asynchronous ? "OpenAsync" : "Open", error.Operation);
            }
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuthoringMarkersFormsObjectImagesLinksAndUnconditionalStampsPreserveHiddenText(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.SetOptionalContent(Graph(), Token);
        var font = await Font(builder, asynchronous);
        using var png = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "R1Png", "rgba.png"));
        var image = asynchronous ? await builder.AddPngAsync(png, cancellationToken: Token) : builder.AddPng(png, cancellationToken: Token);
        var hiddenImage = builder.WithImageOptionalContent(image, "b", Token);
        var group = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 140, 50), OptionalContentMembershipId = "a" }, Token);
        group.BeginOptionalContent("b", Token); group.DrawText(font, "FORM-HIDDEN", 2, 22, 10, Token); group.EndOptionalContent(Token);
        group.DrawText(font, "FORM-PUBLIC", 2, 7, 10, Token); var form = group.Complete(Token);
        var page = builder.AddPage(new(300, 300));
        page.DrawText(font, "PUBLIC", 10, 270, 12, Token);
        page.BeginOptionalContent("b", Token); page.SaveGraphicsState(Token);
        page.DrawText(font, "SECRET", 10, 245, 12, Token); page.RestoreGraphicsState(Token);
        page.EndOptionalContent(Token);
        page.DrawTransparencyGroup(form, 1, 0, 0, 1, 10, 150, Token);
        page.DrawImage(image, 10, 100, 20, 20, Token); page.DrawImage(hiddenImage, 40, 100, 20, 20, Token);
        builder.SetPageLinks(0, [new(new(10, 40, 140, 60), new PdfUriTarget("https://example.invalid/inert"), "Hidden link", Print: false)
            { OptionalContentMembershipId = "b" }], Token);
        builder.AddTextStamp(0, font, "STAMP", new() { X = 10, Y = 20, FontSize = 10 }, Token);
        foreach (var bytes in new[] { await Save(builder, asynchronous), await Save(builder, asynchronous) })
        {
            using var input = new MemoryStream(bytes, false); await using var reader = await Open(input, asynchronous);
            var graph = await Inventory(reader, asynchronous);
            var all = await Text(reader, new(), asynchronous);
            Assert.Contains("PUBLIC", all.Text); Assert.Contains("SECRET", all.Text);
            Assert.Contains("FORM-HIDDEN", all.Text); Assert.Contains("FORM-PUBLIC", all.Text); Assert.Contains("STAMP", all.Text);
            var visible = await Text(reader, new() { OptionalContentMode = PdfOptionalContentMode.VisibleOnly }, asynchronous);
            Assert.Contains("PUBLIC", visible.Text); Assert.DoesNotContain("SECRET", visible.Text);
            Assert.DoesNotContain("FORM-HIDDEN", visible.Text); Assert.Contains("FORM-PUBLIC", visible.Text); Assert.Contains("STAMP", visible.Text);
            var on = graph.Evaluate(new() { Overrides = graph.Groups.Select(item => new PdfOptionalContentOverride(item.Id, true)).ToArray() }, Token);
            var visibleOn = await Text(reader, new() { OptionalContentMode = PdfOptionalContentMode.VisibleOnly, OptionalContentState = on }, asynchronous);
            Assert.Contains("SECRET", visibleOn.Text); Assert.Contains("FORM-HIDDEN", visibleOn.Text);
            var navigation = asynchronous ? await reader.GetNavigationAsync(Token) : reader.GetNavigation(Token);
            var link = Assert.Single(Assert.Single(navigation.PageLinks).Links);
            Assert.False(link.Print); Assert.NotNull(link.OptionalContentMembershipId);
            Assert.False(graph.IsVisible(link.OptionalContentMembershipId, graph.Evaluate(cancellationToken: Token), Token));
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DefaultExtractionRetainsHiddenGlyphsAndVisibleOnlyRetainsPublicCoordinates(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.SetOptionalContent(Graph(), Token);
        var font = await Font(builder, asynchronous); var page = builder.AddPage(new(200, 100));
        page.BeginOptionalContent("b", Token); page.DrawText(font, "HIDDEN", 10, 60, 12, Token); page.EndOptionalContent(Token);
        page.DrawText(font, "TAIL", 90, 60, 12, Token);
        var bytes = await Save(builder, asynchronous);
        using var input = new MemoryStream(bytes, false); await using var reader = await Open(input, asynchronous);
        var all = await Text(reader, new(), asynchronous);
        var visible = await Text(reader, new() { OptionalContentMode = PdfOptionalContentMode.VisibleOnly }, asynchronous);
        Assert.Equal("HIDDENTAIL", all.Text); Assert.Equal("TAIL", visible.Text);
        Assert.Equal(10, all.Glyphs.Count); Assert.Equal(4, visible.Glyphs.Count);
        Assert.Equal(new PdfTextPoint(90, 60), visible.Glyphs[0].Baseline);
        Assert.Single(all.FindText("HIDDEN", cancellationToken: Token));
        Assert.Empty(visible.FindText("HIDDEN", cancellationToken: Token));
        var foreign = Graph().Evaluate(cancellationToken: Token);
        foreach (var mode in new[] { PdfOptionalContentMode.AllContent, PdfOptionalContentMode.VisibleOnly })
        {
            var error = asynchronous
                ? await Assert.ThrowsAsync<ArgumentException>(() => reader.GetPageTextAsync(0, new() { OptionalContentMode = mode, OptionalContentState = foreign }, Token))
                : Assert.Throws<ArgumentException>(() => reader.GetPageText(0, new() { OptionalContentMode = mode, OptionalContentState = foreign }, Token));
            Assert.Equal("options", error.ParamName);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HiddenProgramsStillValidateUnknownOperatorsAndBalancedMarkers(bool asynchronous)
    {
        using var input = new MemoryStream(Native(program: "/OC /B BDC 1 2 forbiddenHiddenOperator EMC\n"), false);
        var error = asynchronous
            ? await Assert.ThrowsAsync<PdfException>(() => Open(input, true))
            : Assert.Throws<PdfException>(() => PdfDocument.Open(input, new() { LeaveOpen = true }, Token));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal(asynchronous ? "OpenAsync" : "Open", error.Operation);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HiddenShowsAdvanceTheSameTextObjectAndQDoesNotEndOptionalContent(bool asynchronous)
    {
        const string program = "BT /F1 10 Tf 1 0 0 1 20 60 Tm (A) Tj /OC /B BDC (HIDDEN) Tj EMC (Z) Tj ET\n"
            + "q /OC /B BDC Q BT /F1 10 Tf 1 0 0 1 20 30 Tm (STILL-HIDDEN) Tj ET EMC\n";
        using var input = new MemoryStream(Native(program: program, textFont: true), false);
        await using var reader = await Open(input, asynchronous);
        var all = await Text(reader, new(), asynchronous);
        Assert.Equal("AHIDDENZSTILL-HIDDEN", all.Text);
        var visible = await Text(reader, new() { OptionalContentMode = PdfOptionalContentMode.VisibleOnly }, asynchronous);
        Assert.Equal("AZ", visible.Text);
        Assert.Equal(new PdfTextPoint(20, 60), visible.Glyphs[0].Baseline);
        Assert.Equal(new PdfTextPoint(55, 60), visible.Glyphs[1].Baseline);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ActualTextWithUniformVisibilityIsAnIndivisibleReplacement(bool asynchronous, bool hidden)
    {
        var program = (hidden ? "/OC /B BDC\n" : "") + "/Span << /ActualText <FEFF005200450050004C004100430045004D0045004E0054> >> BDC BT /F1 10 Tf 1 0 0 1 20 50 Tm (original) Tj ET EMC\n" + (hidden ? "EMC\n" : "");
        using var input = new MemoryStream(Native(program: program, textFont: true), false);
        await using var reader = await Open(input, asynchronous);
        Assert.Equal("REPLACEMENT", (await Text(reader, new(), asynchronous)).Text);
        Assert.Equal(hidden ? "" : "REPLACEMENT", (await Text(reader, new() { OptionalContentMode = PdfOptionalContentMode.VisibleOnly }, asynchronous)).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MixedVisibilityActualTextRefusesProjectionWithoutLosingAllContent(bool asynchronous)
    {
        const string program = "/Span << /ActualText <FEFF005200450050004C004100430045004D0045004E0054> >> BDC BT /F1 10 Tf 1 0 0 1 20 50 Tm (PUBLIC) Tj /OC /B BDC (HIDDEN) Tj EMC ET EMC\n";
        using var input = new MemoryStream(Native(program: program, textFont: true), false);
        await using var reader = await Open(input, asynchronous);
        Assert.Equal("REPLACEMENT", (await Text(reader, new(), asynchronous)).Text);
        var error = asynchronous
            ? await Assert.ThrowsAsync<PdfException>(() => reader.GetPageTextAsync(0, new() { OptionalContentMode = PdfOptionalContentMode.VisibleOnly }, Token))
            : Assert.Throws<PdfException>(() => reader.GetPageText(0, new() { OptionalContentMode = PdfOptionalContentMode.VisibleOnly }, Token));
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-023", error.FeatureId);
        Assert.Equal(asynchronous ? "GetPageTextAsync" : "GetPageText", error.Operation); Assert.Null(error.LimitName);
        Assert.Equal("REPLACEMENT", (await Text(reader, new(), asynchronous)).Text);
        var graph = await Inventory(reader, asynchronous);
        var on = graph.Evaluate(new() { Overrides = graph.Groups.Select(group => new PdfOptionalContentOverride(group.Id, true)).ToArray() }, Token);
        Assert.Equal("REPLACEMENT", (await Text(reader, new() { OptionalContentMode = PdfOptionalContentMode.VisibleOnly, OptionalContentState = on }, asynchronous)).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnknownUsageCategoriesRefuseOnlySelectedEventsWithParticipatingTargets(bool asynchronous)
    {
        using var input = new MemoryStream(Native(usageTargets: "one", unknownCategory: true), false);
        await using var reader = await Open(input, asynchronous); var graph = await Inventory(reader, asynchronous);
        Assert.Empty(graph.Evaluate(cancellationToken: Token).Recommendations);
        var error = Assert.Throws<PdfException>(() => graph.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive }, Token));
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-023", error.FeatureId);
        Assert.Equal("Evaluate", error.Operation); Assert.Null(error.LimitName);
        Assert.Empty(graph.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive, Event = PdfOptionalContentEvent.Print }, Token).Recommendations);
        Assert.Empty(graph.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive,
            ConfigurationId = Assert.Single(graph.Configurations).Id }, Token).Recommendations);
        using var emptyInput = new MemoryStream(Native(usageTargets: "empty", unknownCategory: true), false);
        await using var emptyReader = await Open(emptyInput, asynchronous); var emptyGraph = await Inventory(emptyReader, asynchronous);
        Assert.Empty(emptyGraph.Evaluate(new() { Mode = PdfOptionalContentEvaluationMode.Interactive }, Token).Recommendations);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RootOnlyNativeCatalogKeepsMetadataUntilAnExplicitEmptyReplacement(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        using (var input = new MemoryStream(Native(emptyCatalog: true), false))
        {
            await using var source = await Open(input, asynchronous); var graph = await Inventory(source, asynchronous);
            Assert.Empty(graph.Groups); Assert.Equal("Native default", graph.DefaultConfiguration.Name);
            await Import(builder, source, [0], asynchronous);
        }
        foreach (var bytes in new[] { await Save(builder, asynchronous), await Save(builder, asynchronous) })
        {
            using var input = new MemoryStream(bytes, false); await using var reader = await Open(input, asynchronous);
            var graph = await Inventory(reader, asynchronous);
            Assert.Empty(graph.Groups); Assert.Equal("Native default", graph.DefaultConfiguration.Name);
            RetainedText("catalog-extra", Encoding.Latin1.GetString(bytes));
        }
        builder.SetOptionalContent(new([], [], new("default"), []), Token);
        var removed = await Save(builder, asynchronous);
        Assert.DoesNotContain("/OCProperties", Encoding.Latin1.GetString(removed));
        using var removedInput = new MemoryStream(removed, false); await using var removedReader = await Open(removedInput, asynchronous);
        var empty = await Inventory(removedReader, asynchronous); Assert.Empty(empty.Groups); Assert.Null(empty.DefaultConfiguration.Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConflictingNativeCatalogExtrasAndCanceledImportsLeavePriorPagesAndGraphUntouched(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        using (var input = new MemoryStream(Native(), false))
        { await using var source = await Open(input, asynchronous); await Import(builder, source, [0], asynchronous); }
        var before = await Save(builder, asynchronous); var old = builder.GetOptionalContent(Token); var oldState = old.Evaluate(cancellationToken: Token);
        using var conflictInput = new MemoryStream(Native(catalogExtra: "different-extra"), false);
        await using var conflict = await Open(conflictInput, asynchronous);
        var error = asynchronous
            ? await Assert.ThrowsAsync<PdfException>(() => builder.ImportPagesAsync(conflict, [0], cancellationToken: Token))
            : Assert.Throws<PdfException>(() => builder.ImportPages(conflict, [0], cancellationToken: Token));
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-023", error.FeatureId);
        Assert.Equal(asynchronous ? "ImportPagesAsync" : "ImportPages", error.Operation); Assert.Null(error.LimitName);
        Assert.Equal(before, await Save(builder, asynchronous));
        Assert.True(builder.GetOptionalContent(Token).IsVisible(old.Groups[0].Id, oldState, Token));
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        if (asynchronous) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => builder.ImportPagesAsync(conflict, [0], cancellationToken: canceled.Token));
        else Assert.ThrowsAny<OperationCanceledException>(() => builder.ImportPages(conflict, [0], cancellationToken: canceled.Token));
        Assert.Equal(before, await Save(builder, asynchronous));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PatternMarkersAndCopiedHiddenProgramsKeepTheirBindingsAfterOwnerClosure(bool asynchronous)
    {
        byte[] original;
        using (var author = PdfDocumentBuilder.Create())
        {
            author.SetOptionalContent(Graph(), Token); var font = await Font(author, asynchronous);
            var cell = author.BeginTilingPattern(new() { Bounds = new(0, 0, 20, 20), XStep = 25, YStep = 25 }, Token);
            cell.BeginOptionalContent("b", Token); cell.MoveTo(0, 0, Token); cell.LineTo(15, 15, Token); cell.Stroke(Token); cell.EndOptionalContent(Token);
            var pattern = cell.Complete(Token); var page = author.AddPage(new(200, 100));
            page.SaveGraphicsState(Token); page.SetFillPattern(pattern, default, Token); Box(page); page.RestoreGraphicsState(Token);
            page.BeginOptionalContent("b", Token); page.DrawText(font, "COPIED-SECRET", 10, 60, 10, Token); page.EndOptionalContent(Token);
            page.DrawText(font, "COPIED-PUBLIC", 10, 30, 10, Token);
            original = await Save(author, asynchronous);
        }
        using var builder = PdfDocumentBuilder.Create();
        using (var input = new MemoryStream(original, false))
        {
            await using var source = await Open(input, asynchronous); await Import(builder, source, [0, 0], asynchronous);
        }
        var fontStamp = await Font(builder, asynchronous);
        builder.AddTextStamp(0, fontStamp, "UNCONDITIONAL", new() { X = 10, Y = 10, FontSize = 8 }, Token);
        builder.ReorderPages([1, 0], Token); builder.RemovePage(0, cancellationToken: Token);
        foreach (var bytes in new[] { await Save(builder, asynchronous), await Save(builder, asynchronous) })
        {
            using var input = new MemoryStream(bytes, false); await using var reader = await Open(input, asynchronous);
            var graph = await Inventory(reader, asynchronous); Assert.Equal(2, graph.Groups.Count);
            var all = await Text(reader, new(), asynchronous);
            Assert.Contains("COPIED-SECRET", all.Text); Assert.Contains("COPIED-PUBLIC", all.Text); Assert.Contains("UNCONDITIONAL", all.Text);
            var visible = await Text(reader, new() { OptionalContentMode = PdfOptionalContentMode.VisibleOnly }, asynchronous);
            Assert.DoesNotContain("COPIED-SECRET", visible.Text); Assert.Contains("COPIED-PUBLIC", visible.Text); Assert.Contains("UNCONDITIONAL", visible.Text);
            Assert.Contains("/Pattern", Encoding.Latin1.GetString(bytes));
        }
    }

    [Fact]
    public void SuccessfulReplacementChangesGraphIdentityAndOldSnapshotsRemainUsableTogether()
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(100, 100)); builder.SetOptionalContent(Graph(), Token);
        var old = builder.GetOptionalContent(Token); var state = old.Evaluate(cancellationToken: Token);
        Assert.False(builder.GetOptionalContent(Token).IsVisible("b", state, Token));
        builder.SetOptionalContent(Graph(), Token);
        var current = builder.GetOptionalContent(Token);
        Assert.Equal("state", Assert.Throws<ArgumentException>(() => current.IsVisible("b", state, Token)).ParamName);
        Assert.Equal("options", Assert.Throws<ArgumentException>(() => current.Evaluate(new() { PreviousState = state }, Token)).ParamName);
        Assert.False(old.IsVisible("b", state, Token));
        Assert.False(current.IsVisible("b", current.Evaluate(new() { Overrides = [new("b", false)] }, Token), Token));
    }

    [Theory]
    [InlineData("marker")]
    [InlineData("form")]
    [InlineData("link")]
    public async Task UsedIdentityDeletionRefusesAtomicallyButUnusedDefinitionsCanBePruned(string owner)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.SetOptionalContent(Graph(), Token);
        var page = builder.AddPage(new(200, 100));
        if (owner == "marker") { page.BeginOptionalContent("b", Token); Box(page); page.EndOptionalContent(Token); }
        else if (owner == "form")
        {
            var form = builder.BeginTransparencyGroup(new() { Bounds = new(0, 0, 20, 20), OptionalContentMembershipId = "b" }, Token);
            form.MoveTo(0, 0, Token); form.LineTo(10, 10, Token); form.Stroke(Token);
            page.DrawTransparencyGroup(form.Complete(Token), 1, 0, 0, 1, 10, 10, Token);
        }
        else builder.SetPageLinks(0, [new(new(0, 0, 20, 20), new PdfUriTarget("https://example.invalid")) { OptionalContentMembershipId = "b" }], Token);
        var before = await Save(builder, false); var previous = builder.GetOptionalContent(Token);
        Assert.Throws<InvalidOperationException>(() => builder.SetOptionalContent(new([new("a", "A", ["View"])], [], new("default"), []), Token));
        Assert.Equal(before, await Save(builder, false)); Assert.Equal(2, builder.GetOptionalContent(Token).Groups.Count);
        builder.SetOptionalContent(new(previous.Groups, [], new("default", OffGroupIds: ["b"]), []), Token);
        Assert.Empty(builder.GetOptionalContent(Token).Memberships);
        Assert.Equal(2, builder.GetOptionalContent(Token).Groups.Count);
    }

    [Fact]
    public async Task MarkerFailureAndCancellationDoNotAppendCommandsOrChangeGraph()
    {
        using var builder = PdfDocumentBuilder.Create(); builder.SetOptionalContent(Graph(), Token); var page = builder.AddPage(new(100, 100));
        var before = await Save(builder, false);
        Assert.Throws<InvalidOperationException>(() => page.EndOptionalContent(Token));
        Assert.Equal("membershipId", Assert.Throws<ArgumentException>(() => page.BeginOptionalContent("unknown", Token)).ParamName);
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => page.BeginOptionalContent("a", canceled.Token));
        Assert.ThrowsAny<OperationCanceledException>(() => builder.SetOptionalContent(Graph(), canceled.Token));
        Assert.Equal(before, await Save(builder, false));
        page.BeginOptionalContent("a", Token);
        using var output = new MemoryStream();
        Assert.Throws<InvalidOperationException>(() => builder.Save(output, new() { LeaveOpen = true }, Token));
        Assert.Equal(0, output.Length); page.EndOptionalContent(Token);
        Assert.NotEmpty(await Save(builder, false));
    }

    [Theory]
    [InlineData("duplicate")]
    [InlineData("unknown-group")]
    [InlineData("empty-and")]
    [InlineData("null-not")]
    [InlineData("bad-intent")]
    [InlineData("bad-name-byte")]
    public void InvalidGraphsHaveDistinctSetterAndPureReceiverDiagnostics(string mode)
    {
        var graph = mode switch
        {
            "duplicate" => new PdfOptionalContent([new("a", "A", ["View"]), new("a", "B", ["View"])], [], new("default"), []),
            "unknown-group" => new([new("a", "A", ["View"])], [new("m", ["missing"])], new("default"), []),
            "empty-and" => new([new("a", "A", ["View"])], [new("m", [], Expression: new PdfOptionalContentAnd([]))], new("default"), []),
            "null-not" => new([new("a", "A", ["View"])], [new("m", [], Expression: new PdfOptionalContentNot(null!))], new("default"), []),
            "bad-intent" => new([new("a", "A", ["Execute"])], [], new("default"), []),
            _ => new([new("a", "A", ["View"], new(Creator: "AM", CreatorSubtype: "\u0100"))], [], new("default"), [])
        };
        using var builder = PdfDocumentBuilder.Create(); builder.SetOptionalContent(Graph(), Token);
        Assert.Equal("content", Assert.Throws<ArgumentException>(() => builder.SetOptionalContent(graph, Token)).ParamName);
        Assert.Throws<InvalidOperationException>(() => graph.Evaluate(cancellationToken: Token));
        Assert.Equal(2, builder.GetOptionalContent(Token).Groups.Count);
    }

    [Theory]
    [InlineData("unknown-override")]
    [InlineData("duplicate-override")]
    [InlineData("null-overrides")]
    [InlineData("environment-in-initial")]
    [InlineData("foreign-previous")]
    [InlineData("unknown-config")]
    public void InvalidEvaluationOptionsIdentifyOptionsAndDoNotMutateGraph(string mode)
    {
        var graph = Graph();
        var options = mode switch
        {
            "unknown-override" => new PdfOptionalContentEvaluationOptions { Overrides = [new("missing", true)] },
            "duplicate-override" => new() { Overrides = [new("a", true), new("a", false)] },
            "null-overrides" => new() { Overrides = null! },
            "environment-in-initial" => new() { Magnification = 1 },
            "foreign-previous" => new() { PreviousState = Graph().Evaluate(cancellationToken: Token) },
            _ => new() { ConfigurationId = "missing" }
        };
        Assert.Equal("options", Assert.Throws<ArgumentException>(() => graph.Evaluate(options, Token)).ParamName);
        Assert.Equal(new[] { true, false }, graph.Evaluate(cancellationToken: Token).GroupStates.Select(item => item.Enabled));
    }

    [Theory]
    [InlineData("work", "MaxWork")]
    [InlineData("storage", "MaxAccountedStorageBytes")]
    public void DetachedEvaluationUsesItsExplicitFiniteBudgets(string mode, string limit)
    {
        var options = mode == "work" ? new PdfOptionalContentEvaluationOptions { MaxWork = 1 }
            : new PdfOptionalContentEvaluationOptions { MaxAccountedStorageBytes = 1 };
        var error = Assert.Throws<PdfException>(() => Graph().Evaluate(options, Token));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("Evaluate", error.Operation); Assert.Equal(limit, error.LimitName);
        using var canceled = new CancellationTokenSource(); canceled.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => Graph().Evaluate(cancellationToken: canceled.Token));
    }

    [Theory]
    [InlineData("groups", "MaxOptionalContentGroups")]
    [InlineData("memberships", "MaxOptionalContentMemberships")]
    [InlineData("configurations", "MaxOptionalContentConfigurations")]
    [InlineData("nodes", "MaxOptionalContentNodes")]
    [InlineData("depth", "MaxOptionalContentDepth")]
    [InlineData("text", "MaxOptionalContentTextBytes")]
    public void AuthoringStructuralCapsAreOwningLimitsAndSetterFailureIsAtomic(string mode, string limit)
    {
        var options = new PdfBuildOptions
        {
            MaxOptionalContentGroups = mode == "groups" ? 1 : 4096,
            MaxOptionalContentMemberships = mode == "memberships" ? 1 : 16384,
            MaxOptionalContentConfigurations = mode == "configurations" ? 1 : 128,
            MaxOptionalContentNodes = mode == "nodes" ? 1 : 262144,
            MaxOptionalContentDepth = mode == "depth" ? 1 : 64,
            MaxOptionalContentTextBytes = mode == "text" ? 1 : 1048576
        };
        using var builder = PdfDocumentBuilder.Create(options);
        var error = Assert.Throws<PdfException>(() => builder.SetOptionalContent(Graph(), Token));
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("SetOptionalContent", error.Operation); Assert.Equal(limit, error.LimitName);
        Assert.Empty(builder.GetOptionalContent(Token).Groups);
    }

    [Theory]
    [InlineData(false, "missing-name")]
    [InlineData(false, "bad-type")]
    [InlineData(false, "bad-expression")]
    [InlineData(false, "unlisted-group")]
    [InlineData(true, "missing-name")]
    [InlineData(true, "bad-type")]
    [InlineData(true, "bad-expression")]
    [InlineData(true, "unlisted-group")]
    public async Task InvalidNativeGraphsRefuseWithTheirLayerOwner(bool asynchronous, string mode)
    {
        using var input = new MemoryStream(Native(invalid: mode), false);
        PdfException error;
        try
        {
            await using var source = await Open(input, asynchronous);
            error = asynchronous ? await Assert.ThrowsAsync<PdfException>(() => source.GetOptionalContentAsync(Token))
                : Assert.Throws<PdfException>(() => source.GetOptionalContent(Token));
        }
        catch (PdfException opening) { error = opening; }
        Assert.Equal("MalformedInput", error.Code); Assert.Equal("PDF-023", error.FeatureId); Assert.Null(error.LimitName);
        Assert.Contains(error.Operation, asynchronous ? new[] { "OpenAsync", "GetOptionalContentAsync" } : new[] { "Open", "GetOptionalContent" });
    }

    private static PdfOptionalContent Graph() => new(
        [new("a", "Same display name", ["View"]), new("b", "Same display name", ["View"])],
        [new("any-on", ["a", "b"], PdfOptionalContentPolicy.AnyOn), new("all-on", ["a", "b"], PdfOptionalContentPolicy.AllOn),
         new("any-off", ["a", "b"], PdfOptionalContentPolicy.AnyOff), new("all-off", ["a", "b"], PdfOptionalContentPolicy.AllOff),
         new("empty-any-on", [], PdfOptionalContentPolicy.AnyOn), new("empty-all-on", [], PdfOptionalContentPolicy.AllOn),
         new("empty-any-off", [], PdfOptionalContentPolicy.AnyOff), new("empty-all-off", [], PdfOptionalContentPolicy.AllOff)],
        new("default", OffGroupIds: ["b"], Order: [new PdfOptionalContentOrderFolder("Both", [new PdfOptionalContentOrderGroup("a"), new PdfOptionalContentOrderGroup("b")])]),
        [new("off", BaseState: PdfOptionalContentBaseState.Off), new("unchanged", BaseState: PdfOptionalContentBaseState.Unchanged, OnGroupIds: ["b"])]);

    private static PdfOptionalContent UsageGraph(PdfOptionalContentUsage? usage, PdfOptionalContentUsageCategory category)
        => new([new("a", "A", ["View"], usage)], [], new("default", UsageApplications: [new(PdfOptionalContentEvent.View, ["a"], [category])]), []);

    private static void AssertNativeGraph(PdfOptionalContent graph)
    {
        Assert.Equal(2, graph.Groups.Count); Assert.Equal(graph.Groups[0].Name, graph.Groups[1].Name);
        Assert.Equal("Same", graph.Groups[0].Name); Assert.NotEqual(graph.Groups[0].Id, graph.Groups[1].Id);
        Assert.Equal(new[] { "View", "Design" }, graph.Groups[1].Intents);
        Assert.Equal("en-US", graph.Groups[0].Usage!.Language); Assert.True(graph.Groups[0].Usage!.PreferredLanguage);
        Assert.False(graph.Groups[0].Usage!.ViewState); Assert.Equal(.5, graph.Groups[1].Usage!.MinimumZoom);
        Assert.Equal(2, graph.Groups[1].Usage!.MaximumZoom);
        Assert.Equal("Native default", graph.DefaultConfiguration.Name); Assert.Equal("AM", graph.DefaultConfiguration.Creator);
        Assert.Equal(PdfOptionalContentListMode.VisiblePages, graph.DefaultConfiguration.ListMode);
        var folder = Assert.IsType<PdfOptionalContentOrderFolder>(Assert.Single(graph.DefaultConfiguration.Order));
        Assert.Equal("Folder", folder.Label);
        Assert.Equal(new[] { graph.Groups[0].Id, graph.Groups[1].Id }, folder.Children.Select(item => Assert.IsType<PdfOptionalContentOrderGroup>(item).GroupId));
        Assert.Equal(new[] { graph.Groups[0].Id, graph.Groups[1].Id }, Assert.Single(graph.DefaultConfiguration.RadioButtonGroups));
        Assert.Equal(new[] { graph.Groups[1].Id }, graph.DefaultConfiguration.LockedGroupIds);
        var membership = Assert.Single(graph.Memberships); Assert.IsType<PdfOptionalContentOr>(membership.Expression);
        Assert.Equal(PdfOptionalContentPolicy.AnyOn, membership.Policy);
        var alternate = Assert.Single(graph.Configurations); Assert.Equal("Alternate", alternate.Name);
        Assert.Equal(PdfOptionalContentBaseState.Off, alternate.BaseState);
        Assert.Single(alternate.Order); Assert.Single(alternate.RadioButtonGroups);
    }

    private static void Box(PdfPageBuilder page)
    { page.MoveTo(0, 0, Token); page.LineTo(10, 0, Token); page.LineTo(10, 10, Token); page.ClosePath(Token); page.Fill(PdfFillRule.Nonzero, Token); }

    private static async Task<PdfFont> Font(PdfDocumentBuilder builder, bool asynchronous)
    {
        using var input = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
        var options = new PdfFontOptions { EmbeddingMode = PdfFontEmbeddingMode.Subset };
        return asynchronous ? await builder.EmbedTrueTypeFontAsync(input, options, Token) : builder.EmbedTrueTypeFont(input, options, Token);
    }

    private static Task<PdfDocument> Open(Stream input, bool asynchronous) => asynchronous
        ? PdfDocument.OpenAsync(input, new PdfOpenOptions { LeaveOpen = true }, Token)
        : Task.FromResult(PdfDocument.Open(input, new PdfOpenOptions { LeaveOpen = true }, Token));
    private static Task<PdfOptionalContent> Inventory(PdfDocument document, bool asynchronous) => asynchronous
        ? document.GetOptionalContentAsync(Token) : Task.FromResult(document.GetOptionalContent(Token));
    private static Task<PdfPageText> Text(PdfDocument document, PdfTextExtractionOptions options, bool asynchronous) => asynchronous
        ? document.GetPageTextAsync(0, options, Token) : Task.FromResult(document.GetPageText(0, options, Token));
    private static async Task Import(PdfDocumentBuilder builder, PdfDocument source, int[] pages, bool asynchronous)
    { if (asynchronous) await builder.ImportPagesAsync(source, pages, cancellationToken: Token); else builder.ImportPages(source, pages, cancellationToken: Token); }
    private static async Task<byte[]> Save(PdfDocumentBuilder builder, bool asynchronous)
    {
        using var output = new MemoryStream(); var options = new PdfSaveOptions { LeaveOpen = true, ContentCompression = PdfContentCompression.None };
        if (asynchronous) await builder.SaveAsync(output, options, Token); else builder.Save(output, options, Token);
        return output.ToArray();
    }

    private static void RetainedText(string expected, string pdf)
        => Assert.True(pdf.Contains("(" + expected + ")", StringComparison.Ordinal)
            || pdf.Contains("<" + Convert.ToHexString(Encoding.Latin1.GetBytes(expected)) + ">", StringComparison.OrdinalIgnoreCase),
            "The native text bytes must survive either literal or hexadecimal PDF string serialization.");

    // Original tiny native PDF: no renderer, private parser, fixture oracle or implementation-generated expectation.
    private static byte[] Native(bool defaultOff = false, string? usageTargets = null, bool inline = false, string? program = null,
        string? invalid = null, bool textFont = false, bool unknownCategory = false, bool emptyCatalog = false, string catalogExtra = "catalog-extra")
    {
        var usage = usageTargets is null ? "" : " /AS [<< /Event /View /Category [" + (unknownCategory ? "/FutureCategory" : "/View") + "] /AMExtra (application-extra) " + (usageTargets switch
        { "null" => "/OCGs null", "empty" => "/OCGs []", "one" => "/OCGs [5 0 R]", _ => "" }) + " >>]";
        var content = program ?? (inline
            ? "/OC << /Type /OCMD /OCGs [5 0 R 6 0 R] /P /AnyOn >> BDC 0 0 10 10 re f EMC\n/OC << /Type /OCMD /OCGs [5 0 R 6 0 R] /P /AnyOn >> BDC 20 0 10 10 re f EMC\n/OC /Pair BDC 40 0 10 10 re f EMC\n"
            : "/OC /Pair BDC 0 0 20 20 re f EMC\n");
        if (textFont)
            content = Regex.Replace(content, @"\(([^()]*)\) Tj", match =>
                "<" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(match.Groups[1].Value)) + "> Tj");
        List<string> objects = [
            "<< /Type /Catalog /Pages 2 0 R /OCProperties << /AMExtra (catalog-extra) /OCGs " + (invalid == "unlisted-group" ? "[5 0 R]" : "[5 0 R 6 0 R]") +
                " /D << /Name (Native default) /Creator (AM) /BaseState /" + (defaultOff ? "OFF" : "ON") + " /OFF [6 0 R] /Intent /View /Order [[(Folder) 5 0 R 6 0 R]] /RBGroups [[5 0 R 6 0 R]] /Locked [6 0 R] /ListMode /VisiblePages" + usage +
                " >> /Configs [<< /Name (Alternate) /BaseState /OFF /ON [6 0 R] /Intent /View >>] >> >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Resources << " + (textFont ? "/Font << /F1 8 0 R >> " : "") + "/Properties << /Pair 7 0 R /B 6 0 R >> >> /Contents 4 0 R >>",
            "<< /Length " + Encoding.ASCII.GetByteCount(content).ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + content + "endstream",
            "<< /Type /" + (invalid == "bad-type" ? "NotOCG" : "OCG") + (invalid == "missing-name" ? "" : " /Name (Same)") +
                " /Intent /View /Usage << /Language << /Lang (en-US) /Preferred /ON >> /View << /ViewState /OFF >> >> /AMExtra (owned-extra) >>",
            "<< /Type /OCG /Name (Same) /Intent [/View /Design] /Usage << /Zoom << /min 0.5 /max 2 >> >> >>",
            "<< /Type /OCMD /OCGs [5 0 R 6 0 R] /P /AnyOn /VE " + (invalid == "bad-expression" ? "[/Not 5 0 R 6 0 R]" : "[/Or 5 0 R [/Not 6 0 R]]") + " >>"
        ];
        if (catalogExtra != "catalog-extra") objects[0] = objects[0].Replace("(catalog-extra)", "(" + catalogExtra + ")", StringComparison.Ordinal);
        if (emptyCatalog)
        {
            objects[0] = "<< /Type /Catalog /Pages 2 0 R /OCProperties << /OCGs [] /AMExtra (catalog-extra) /D << /Name (Native default) /Creator (AM) /BaseState /ON /Intent /View >> >> >>";
            objects[2] = "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 100] /Resources << >> >>";
        }
        if (textFont)
        {
            var fontBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "ABeeZee-Regular.ttf"));
            const string cmap = "/CIDInit /ProcSet findresource begin 12 dict begin begincmap /CIDSystemInfo << /Registry (Adobe) /Ordering (UCS) /Supplement 0 >> def /CMapName /AMFixedAscii def /CMapType 2 def 1 begincodespacerange <0020> <007E> endcodespacerange 1 beginbfrange <0020> <007E> <0020> endbfrange endcmap CMapName currentdict /CMap defineresource pop end end\n";
            objects.Add("<< /Type /Font /Subtype /Type0 /BaseFont /ABeeZee-Regular /Encoding /Identity-H /DescendantFonts [9 0 R] /ToUnicode 12 0 R >>");
            objects.Add("<< /Type /Font /Subtype /CIDFontType2 /BaseFont /ABeeZee-Regular /CIDSystemInfo << /Registry (Adobe) /Ordering (Identity) /Supplement 0 >> /DW 500 /CIDToGIDMap 13 0 R /FontDescriptor 10 0 R >>");
            objects.Add("<< /Type /FontDescriptor /FontName /ABeeZee-Regular /Flags 4 /FontBBox [-85 -262 977 920] /ItalicAngle 0 /Ascent 920 /Descent -262 /CapHeight 700 /StemV 95 /FontFile2 11 0 R >>");
            objects.Add("<< /Length " + fontBytes.Length.ToString(CultureInfo.InvariantCulture) + " /Length1 " + fontBytes.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + Encoding.Latin1.GetString(fontBytes) + "\nendstream");
            objects.Add("<< /Length " + Encoding.ASCII.GetByteCount(cmap).ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + cmap + "endstream");
            // Fixed ABeeZee cmap mapping: ASCII CIDs retain their original glyph IDs.
            var glyphMap = Convert.FromHexString("0000000000000000000000000000000000000000000000000000009F00000000000000000000000000000000000000000000000000000000000000000000000000A100A800C700AF00D400E500CA00C800B700B800AE00D900A400B200A300B0008D008E008F009000910092009300940095009600A500A600DF00DD00DE00AA00C900010009000A000C000E0013001400150016001D001F0020002300240027002F00310032003600370038003D003E003F0040004200BB00B100BC00E300B600F30043004B004C004E00500055005600570059006100640067006A006B006E007600780079007C007E007F0084008500860087008A00B900D000BA00E1");
            objects.Add("<< /Length " + glyphMap.Length.ToString(CultureInfo.InvariantCulture) + " >>\nstream\n" + Encoding.Latin1.GetString(glyphMap) + "\nendstream");
        }
        var pdf = new StringBuilder("%PDF-1.7\n"); var offsets = new List<int>();
        for (int i = 0; i < objects.Count; i++)
        { offsets.Add(Encoding.Latin1.GetByteCount(pdf.ToString())); pdf.Append(i + 1).Append(" 0 obj\n").Append(objects[i]).Append("\nendobj\n"); }
        var xref = Encoding.Latin1.GetByteCount(pdf.ToString());
        pdf.Append("xref\n0 ").Append(objects.Count + 1).Append("\n0000000000 65535 f \n");
        foreach (var offset in offsets) pdf.Append(offset.ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        pdf.Append("trailer\n<< /Size ").Append(objects.Count + 1).Append(" /Root 1 0 R >>\nstartxref\n").Append(xref).Append("\n%%EOF\n");
        return Encoding.Latin1.GetBytes(pdf.ToString());
    }
}
