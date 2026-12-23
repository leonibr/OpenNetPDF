using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using PdfLibrary.Web.Pages.Navigation;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class R2NavigationDemoTests
{
    private const string SharedName = "章/Résumé/東京";
    private const string InertUri = "https://example.invalid/manual?q=%E6%9D%B1%E4%BA%AC";
    // Independent literal packet, including the U+FEFF inside xpacket, comment,
    // whitespace and unknown property. Never compare against reported expectations.
    private const string Packet = """
        <?xml version="1.0" encoding="utf-8"?>
        <?xpacket begin="﻿" id="W5M0MpCehiHzreSzNTczkc9d"?>
        <x:xmpmeta xmlns:x="adobe:ns:meta/">
          <!-- Preserve this comment and the original whitespace. -->
          <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
            <rdf:Description rdf:about="" xmlns:dc="http://purl.org/dc/elements/1.1/" xmlns:demo="urn:pdf-library:sample">
              <dc:title><rdf:Alt><rdf:li xml:lang="pt-BR">Biblioteca PDF — ação</rdf:li><rdf:li xml:lang="ja">東京の文書</rdf:li></rdf:Alt></dc:title>
              <demo:inert>https://example.invalid/never-fetched &amp; unknown-property</demo:inert>
            </rdf:Description>
          </rdf:RDF>
        </x:xmpmeta>
        <?xpacket end="w"?>
        """;

    public static IEnumerable<object[]> AuthoredRecipes()
    {
        foreach (string recipe in new[] { "xmp", "destinations", "page-labels", "bookmarks", "links", "assembly" })
            foreach (bool asynchronous in new[] { false, true }) yield return [recipe, asynchronous];
    }

    [Theory]
    [InlineData("xmp")] [InlineData("destinations")] [InlineData("page-labels")]
    [InlineData("bookmarks")] [InlineData("links")] [InlineData("assembly")]
    public async Task PagesOfferFixedConsumersAndKeepExternalUrisInert(string recipe)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync("/navigation/" + recipe, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Headers(response);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        string html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("handler=Run&amp;asynchronous=true", html); Assert.Contains("handler=Run&amp;asynchronous=false", html);
        Assert.Contains("handler=Run&amp;output=pdf", html);
        Assert.DoesNotContain("href=\"https://example.invalid", html);
        Assert.DoesNotContain("href=\"mailto:", html);
        if (recipe is "destinations" or "links") Assert.Contains("preset=native-source", html);
    }

    [Theory]
    [MemberData(nameof(AuthoredRecipes))]
    public async Task ReportsExposeLiteralValuesAfterEditsImportSourceCloseAndReopen(string recipe, bool asynchronous)
    {
        using var response = await Report(recipe, asynchronous);
        var root = response.RootElement;
        Assert.Equal(recipe, root.GetProperty("recipe").GetString());
        Assert.Equal(asynchronous, root.GetProperty("asynchronous").GetBoolean());
        Assert.True(root.GetProperty("repeatedSaveBytes").GetInt64() > 0);
        switch (recipe)
        {
            case "xmp":
                foreach (string field in new[] { "sourcePacket", "copiedPacket" }) PacketBytes(root.GetProperty(field));
                foreach (string field in new[] { "sourceInfo", "copiedInfo", "retainedInfo" }) IndependentInfo(root.GetProperty(field));
                foreach (string field in new[] { "removedPacket", "omittedPacket", "omittedInfo" })
                    Assert.Equal(JsonValueKind.Null, root.GetProperty(field).ValueKind);
                break;
            case "destinations":
                Destinations(root.GetProperty("authored"), "", reversed: false);
                Destinations(root.GetProperty("edited"), "", reversed: true);
                Destinations(root.GetProperty("read"), "", reversed: true);
                Destinations(root.GetProperty("copied"), "copy/", reversed: false);
                break;
            case "page-labels":
                string[] original = ["Cover", "Cover", "Part-9", "Part-10", "IV", "V", "ix", "x", "Z", "AA", "zz", "aaa"];
                Labels(root.GetProperty("authored"), original);
                Labels(root.GetProperty("inserted"), ["aaa", "2", "zz", "AA", "Z", "x", "ix", "V", "IV", "Part-10", "Part-9", "Cover", "Cover"]);
                Labels(root.GetProperty("edited"), original.Reverse().ToArray());
                Labels(root.GetProperty("read"), original.Reverse().ToArray());
                Labels(root.GetProperty("copied"), original);
                break;
            case "bookmarks":
                Bookmarks(root.GetProperty("authored"), "", 7);
                Bookmarks(root.GetProperty("edited"), "", 0);
                Bookmarks(root.GetProperty("read"), "", 0);
                Bookmarks(root.GetProperty("copied"), "copy/", 7);
                break;
            case "links":
                Links(root.GetProperty("declared").GetProperty("beforeScale"), "", 0, false);
                Links(root.GetProperty("declared").GetProperty("afterScale"), "", 0, true);
                Links(root.GetProperty("authored"), "", 0, true);
                Links(root.GetProperty("edited"), "", 7, true);
                Links(root.GetProperty("read"), "", 7, true);
                Links(root.GetProperty("copied"), "copy/", 0, true);
                break;
            case "assembly": Assembly(root); break;
        }
        if (recipe is not ("xmp" or "assembly"))
        {
            var mappings = root.GetProperty("import").GetProperty("pageMappings");
            int count = recipe == "page-labels" ? 12 : 8;
            Assert.Equal(count, mappings.GetArrayLength());
            for (int i = 0; i < count; i++) Mapping(mappings[i], count - i - 1, 0, i);
            Assert.Empty(root.GetProperty("import").GetProperty("changes").EnumerateArray());
        }
    }

    private static void Destinations(JsonElement nav, string prefix, bool reversed)
    {
        var names = nav.GetProperty("namedDestinations"); Assert.Equal(8, names.GetArrayLength());
        string[] identifiers = [SharedName, "Fit", "FitH", "FitV", "FitR", "FitB", "FitBH", "FitBV"];
        for (int kind = 0; kind < 8; kind++)
        {
            var destination = Named(nav, prefix + identifiers[kind]);
            Destination(destination, reversed ? 7 - kind : kind, kind,
                left: kind is 0 ? 24 : kind is 3 ? 20 : kind is 4 ? 10 : null,
                bottom: kind == 4 ? 20 : null, right: kind == 4 ? 290 : null,
                top: kind == 0 ? 340 : kind == 4 ? 380 : kind == 6 ? 350 : null,
                zoom: kind == 0 ? 0 : null);
        }
        var page = Assert.Single(nav.GetProperty("pageLinks").EnumerateArray().Where(p => p.GetProperty("links").GetArrayLength() != 0));
        Assert.Equal(reversed ? 7 : 0, page.GetProperty("pageIndex").GetInt32());
        var links = page.GetProperty("links"); Assert.Equal(8, links.GetArrayLength());
        for (int i = 0; i < 8; i++)
        {
            Assert.Equal(prefix + identifiers[i], links[i].GetProperty("target").GetProperty("name").GetString());
            Assert.Equal(identifiers[i], links[i].GetProperty("contents").GetString());
            Box(links[i].GetProperty("rectangle"), 20, 20 + i * 25, 260, 40 + i * 25);
        }
    }

    private static void Labels(JsonElement nav, string[] expected)
    {
        var labels = nav.GetProperty("pageLabels"); Assert.Equal(expected.Length, labels.GetArrayLength());
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.Equal(i, labels[i].GetProperty("pageIndex").GetInt32());
            Assert.Equal(expected[i], labels[i].GetProperty("text").GetString());
        }
    }

    private static void Bookmarks(JsonElement nav, string prefix, int directPage)
    {
        var roots = nav.GetProperty("bookmarks"); Assert.Equal(2, roots.GetArrayLength());
        var group = roots[0]; Assert.Equal("Résumé / 東京", group.GetProperty("title").GetString());
        Assert.True(group.GetProperty("expanded").GetBoolean());
        Assert.Equal(JsonValueKind.Null, group.GetProperty("target").ValueKind);
        var children = group.GetProperty("children"); Assert.Equal(3, children.GetArrayLength());
        var chapter = children[0]; Assert.Equal("Shared chapter", chapter.GetProperty("title").GetString());
        Assert.Equal(prefix + SharedName, chapter.GetProperty("target").GetProperty("name").GetString());
        Assert.True(chapter.GetProperty("bold").GetBoolean()); Assert.False(chapter.GetProperty("italic").GetBoolean());
        var color = chapter.GetProperty("color");
        Assert.Equal(.2, color.GetProperty("red").GetDouble()); Assert.Equal(.4, color.GetProperty("green").GetDouble()); Assert.Equal(.6, color.GetProperty("blue").GetDouble());
        var collapsed = children[1]; Assert.Equal("Closed grouping", collapsed.GetProperty("title").GetString());
        Assert.False(collapsed.GetProperty("expanded").GetBoolean());
        Assert.Equal(JsonValueKind.Null, collapsed.GetProperty("target").ValueKind);
        var grandchildren = collapsed.GetProperty("children"); Assert.Equal(2, grandchildren.GetArrayLength());
        Assert.Equal("Direct target", grandchildren[0].GetProperty("title").GetString());
        Assert.True(grandchildren[0].GetProperty("italic").GetBoolean());
        Destination(grandchildren[0].GetProperty("target").GetProperty("destination"), directPage, 0, top: 320);
        Assert.Equal(InertUri, grandchildren[1].GetProperty("target").GetProperty("uri").GetString());
        Assert.Equal("mailto:reader@example.invalid?subject=PDF", children[2].GetProperty("target").GetProperty("uri").GetString());
        Assert.Equal("", roots[1].GetProperty("title").GetString());
        Assert.Equal(JsonValueKind.Null, roots[1].GetProperty("target").ValueKind);
        Assert.Empty(roots[1].GetProperty("children").EnumerateArray());
    }

    private static void Links(JsonElement nav, string prefix, int pageIndex, bool scaled)
    {
        var page = Assert.Single(nav.GetProperty("pageLinks").EnumerateArray().Where(p => p.GetProperty("links").GetArrayLength() != 0));
        Assert.Equal(pageIndex, page.GetProperty("pageIndex").GetInt32());
        var links = page.GetProperty("links"); Assert.Equal(3, links.GetArrayLength());
        Box(links[0].GetProperty("rectangle"), scaled ? 40 : 20, scaled ? 20 : 40, scaled ? 240 : 120, scaled ? 40 : 80);
        Destination(links[0].GetProperty("target").GetProperty("destination"), pageIndex, 0, left: scaled ? 40 : 20, top: scaled ? 180 : 360);
        Assert.Equal("Self target", links[0].GetProperty("contents").GetString());
        Assert.Equal(prefix + SharedName, links[1].GetProperty("target").GetProperty("name").GetString());
        Box(links[1].GetProperty("rectangle"), scaled ? 40 : 20, scaled ? 50 : 100, scaled ? 520 : 260, scaled ? 70 : 140);
        Destination(Named(nav, prefix + SharedName), pageIndex, 4, left: scaled ? 40 : 20, bottom: scaled ? 20 : 40, right: scaled ? 520 : 260, top: scaled ? 180 : 360);
        Assert.Equal(InertUri, links[2].GetProperty("target").GetProperty("uri").GetString());
        Assert.False(links[2].GetProperty("print").GetBoolean());
    }

    private static void Assembly(JsonElement root)
    {
        var repeated = root.GetProperty("repeated"); var maps = repeated.GetProperty("pageMappings");
        Assert.Equal(3, maps.GetArrayLength()); Mapping(maps[0], 1, 0, 0); Mapping(maps[1], 0, 0, 1); Mapping(maps[2], 1, 1, 2);
        NameMap(repeated, "repeat", "A/repeat"); NameMap(repeated, "start", "A/start");
        Assert.Equal(2, repeated.GetProperty("nameMappings").GetArrayLength());
        Assert.Equal(3, repeated.GetProperty("changes").GetArrayLength());
        Assert.All(repeated.GetProperty("changes").EnumerateArray(), change =>
        { Assert.Equal("MissingTarget", change.GetProperty("reason").GetString()); Assert.Equal(2, change.GetProperty("sourcePageIndex").GetInt32()); });
        var second = root.GetProperty("secondNamespace"); Mapping(Assert.Single(second.GetProperty("pageMappings").EnumerateArray()), 2, 0, 3);
        NameMap(second, "outside", "B/outside");
        var split = root.GetProperty("splitReport"); Mapping(Assert.Single(split.GetProperty("pageMappings").EnumerateArray()), 0, 0, 0);
        NameMap(split, "start", "split/start");
        Assert.Contains(split.GetProperty("changes").EnumerateArray(), c => c.GetProperty("path").GetString() == "/Bookmarks" && c.GetProperty("reason").GetString() == "BookmarksOmitted");
        Assert.Contains(split.GetProperty("changes").EnumerateArray(), c => c.GetProperty("path").GetString() == "/PageLabels" && c.GetProperty("reason").GetString() == "PageLabelsOmitted");
        var imported = root.GetProperty("imported"); Labels(imported, ["p-v", "p-iv", "p-v", "p-vi"]);
        Destination(Named(imported, "A/repeat"), 0, 1); Destination(Named(imported, "A/start"), 1, 1); Destination(Named(imported, "B/outside"), 3, 1);
        AssemblyLinks(imported, 0, 0, 1, false); AssemblyLinks(imported, 2, 2, 1, false);
        var before = root.GetProperty("beforeRemoval"); Labels(before, ["p-vi", "p-v", "p-iv", "p-v"]);
        AssemblyLinks(before, 1, 1, 2, true); AssemblyLinks(before, 3, 3, 2, false);
        foreach (string field in new[] { "afterRemoval", "copied" })
        {
            var nav = root.GetProperty(field); Labels(nav, ["p-v", "p-iv", "p-v"]);
            Assert.Equal(2, nav.GetProperty("namedDestinations").GetArrayLength());
            Destination(Named(nav, "A/repeat"), 2, 1); Destination(Named(nav, "A/start"), 1, 1);
            AssemblyLinks(nav, 0, 0, 1, true); AssemblyLinks(nav, 2, 2, 1, false);
            var bookmarks = nav.GetProperty("bookmarks"); Assert.Equal(2, bookmarks.GetArrayLength());
            foreach (var container in bookmarks.EnumerateArray())
            {
                Assert.Equal("Container", container.GetProperty("title").GetString());
                Assert.Equal(2, container.GetProperty("children").GetArrayLength());
                Assert.Equal(JsonValueKind.Null, container.GetProperty("children")[1].GetProperty("target").ValueKind);
            }
        }
        var changes = root.GetProperty("removal").GetProperty("changes"); Assert.NotEmpty(changes.EnumerateArray());
        Assert.All(changes.EnumerateArray(), c => { Assert.Equal("RemovedPageTarget", c.GetProperty("reason").GetString()); Assert.Equal(0, c.GetProperty("sourcePageIndex").GetInt32()); });
        Assert.Equal(JsonValueKind.Null, root.GetProperty("mergedPacket").ValueKind);
        var splitNav = root.GetProperty("splitNavigation"); Labels(splitNav, ["1"]);
        Assert.Empty(splitNav.GetProperty("bookmarks").EnumerateArray()); Destination(Named(splitNav, "split/start"), 0, 1);
        var revised = root.GetProperty("revisedNavigation"); Labels(revised, ["p-iv", "p-v", "p-vi"]);
        Destination(Named(revised, "start"), 0, 1); Destination(Named(revised, "repeat"), 1, 1); Destination(Named(revised, "outside"), 2, 1);
        Assert.Equal(3, PageLinks(revised, 1).GetArrayLength()); PacketBytes(root.GetProperty("revisedPacket"));
        var revision = root.GetProperty("revisionReport"); Assert.Equal(3, revision.GetProperty("pageCount").GetInt32());
        Assert.True(revision.GetProperty("originalBytes").GetInt64() > 0); Assert.True(revision.GetProperty("appendedBytes").GetInt64() > 0);
        Assert.False(revision.GetProperty("cleanupFailed").GetBoolean());
    }

    private static void AssemblyLinks(JsonElement nav, int page, int self, int named, bool scaled)
    {
        var links = PageLinks(nav, page); Assert.Equal(2, links.GetArrayLength());
        Destination(links[0].GetProperty("target").GetProperty("destination"), self, 1);
        Assert.Equal("Self repeated occurrence", links[0].GetProperty("contents").GetString());
        Box(links[0].GetProperty("rectangle"), scaled ? 40 : 20, scaled ? 10 : 20, scaled ? 200 : 100, scaled ? 30 : 60);
        Assert.Equal("A/start", links[1].GetProperty("target").GetProperty("name").GetString());
        Destination(Named(nav, "A/start"), named, 1);
    }

    [Theory]
    [InlineData("destinations", false)] [InlineData("destinations", true)]
    [InlineData("links", false)] [InlineData("links", true)]
    public async Task NativeSourceReportsRetainLegacyUnicodeTargetsAndRemappedLinkGeometry(string recipe, bool asynchronous)
    {
        using var response = await Report(recipe, asynchronous, "native-source"); var root = response.RootElement;
        Assert.Equal("native-source", root.GetProperty("preset").GetString());
        Assert.Equal(asynchronous, root.GetProperty("asynchronous").GetBoolean());
        var report = root.GetProperty("report"); var maps = report.GetProperty("pageMappings");
        Assert.Equal(2, maps.GetArrayLength()); Mapping(maps[0], 1, 0, 0); Mapping(maps[1], 0, 0, 1);
        Assert.Empty(report.GetProperty("changes").EnumerateArray());
        if (recipe == "links")
        {
            var refusal = root.GetProperty("nonuniformRefusal");
            Assert.Equal("UnsupportedFeature", refusal.GetProperty("code").GetString());
            Assert.Equal("PDF-043", refusal.GetProperty("featureId").GetString());
            Assert.Equal("ResizePage", refusal.GetProperty("operation").GetString());
            Assert.Equal(JsonValueKind.Null, refusal.GetProperty("limitName").ValueKind);
            Assert.Equal("I45-link-nonuniform-border-scaling", refusal.GetProperty("boundary").GetString());
            Assert.Equal(root.GetProperty("beforeRefusal").GetRawText(), root.GetProperty("afterRefusal").GetRawText());
            Box(PageLinks(root.GetProperty("afterRefusal"), 1)[0].GetProperty("rectangle"), 20, 40, 120, 80);
        }
        foreach (var (field, prefix, page) in new[] { ("original", "", 0), ("copied", "native/", 1) })
        {
            var nav = root.GetProperty(field); var links = PageLinks(nav, page); Assert.Equal(2, links.GetArrayLength());
            if (recipe == "destinations")
            {
                Destination(Named(nav, prefix + "Legacy"), page, 1);
                Destination(Named(nav, prefix + "章/東京"), 1 - page, 2);
                Assert.Equal(prefix + "Legacy", links[0].GetProperty("target").GetProperty("name").GetString());
                Assert.Equal(prefix + "章/東京", links[1].GetProperty("target").GetProperty("name").GetString());
            }
            else
            {
                bool scaled = field == "copied";
                Box(links[0].GetProperty("rectangle"), scaled ? 40 : 20, scaled ? 80 : 40, scaled ? 240 : 120, scaled ? 160 : 80);
                // This target is the other, unscaled page, so coordinates stay fixed.
                Destination(links[0].GetProperty("target").GetProperty("destination"), 1 - page, 0, left: 20, top: 360);
                Assert.Equal("https://example.invalid/native", links[1].GetProperty("target").GetProperty("uri").GetString());
            }
        }
    }

    public static IEnumerable<object[]> Downloads()
    {
        foreach (object[] row in AuthoredRecipes()) yield return [row[0], row[1], "authored"];
        foreach (string recipe in new[] { "destinations", "links" })
            foreach (bool asynchronous in new[] { false, true }) yield return [recipe, asynchronous, "native-source"];
    }

    [Theory]
    [MemberData(nameof(Downloads))]
    public async Task DownloadsUseSafeHeadersFixedNamesAndExposeActualMetadataAndAnnotations(string recipe, bool asynchronous, string preset)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/navigation/{recipe}?handler=Run&output=pdf&preset={preset}&asynchronous={asynchronous}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Headers(response);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal($"navigation-{recipe}-{preset}.pdf", response.Content.Headers.ContentDisposition?.FileNameStar);
        Assert.False(response.Headers.Contains("Accept-Ranges"));
        byte[] bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 5, 1_048_576); Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
        using var input = new MemoryStream(bytes, false);
        using var document = PdfDocument.Open(input, new PdfOpenOptions { LeaveOpen = true, MaxInputBytes = 1_048_576, MaxPages = 24,
            MaxIndirectObjects = 1024, MaxAccountedStorageBytes = 33_554_432, MaxWorkPerOperation = 20_000_000, Deadline = TimeSpan.FromSeconds(30) }, TestContext.Current.CancellationToken);
        Assert.Equal(preset == "native-source" ? 2 : recipe is "xmp" ? 2 : recipe == "page-labels" ? 12 : recipe == "assembly" ? 3 : 8, document.PageCount);
        if (recipe == "xmp")
        {
            Assert.Equal(Encoding.UTF8.GetBytes(Packet), document.GetXmpMetadata(TestContext.Current.CancellationToken));
            Assert.Equal("Independent Info title", document.GetDocumentInfo(TestContext.Current.CancellationToken)?.Title);
        }
        else Assert.Null(document.GetXmpMetadata(TestContext.Current.CancellationToken));
        var nav = document.GetNavigation(TestContext.Current.CancellationToken);
        if (recipe == "bookmarks")
        {
            var root = nav.Bookmarks[0]; Assert.Equal("Résumé / 東京", root.Title);
            Assert.Equal(InertUri, Assert.IsType<PdfUriTarget>(root.Children[1].Children[1].Target).Uri);
        }
        if (recipe == "links" && preset == "native-source")
        {
            var annotations = document.GetAnnotations(1, TestContext.Current.CancellationToken);
            Assert.Equal(2, annotations.Items.Count);
            var first = Assert.IsType<PdfLinkAnnotationInfo>(annotations.Items[0]);
            Assert.Equal(new PdfPageBox(40, 80, 240, 160), first.Rectangle);
            Assert.Equal("Native red appearance", first.Contents); Assert.True(first.Appearance.HasNormal);
            Assert.Equal(PdfLinkHighlightMode.Push, first.HighlightMode);
            Assert.Equal(new double[] { 1, 0, 0 }, first.Color!.Components);
            Assert.Equal(4, first.LegacyBorder!.Width);
            var quad = Assert.Single(first.Quads);
            Assert.Equal(new PdfAnnotationQuad(new(40, 80), new(240, 80), new(240, 160), new(40, 160)), quad);
            var target = Assert.IsType<PdfPageDestinationTarget>(first.Link.Target);
            Assert.Equal(new PdfDestination(0, PdfDestinationKind.Xyz, Left: 20, Top: 360), target.Destination);
            var second = Assert.IsType<PdfLinkAnnotationInfo>(annotations.Items[1]);
            Assert.Equal(PdfLinkHighlightMode.None, second.HighlightMode); Assert.False(second.Appearance.HasNormal);
            Assert.Equal(2, second.LegacyBorder!.Width);
            Assert.Equal("https://example.invalid/native", Assert.IsType<PdfUriTarget>(second.Link.Target).Uri);
        }
        if (recipe == "links" && preset == "authored")
        {
            var annotations = document.GetAnnotations(0, TestContext.Current.CancellationToken); Assert.Equal(3, annotations.Items.Count);
            foreach (var annotation in annotations.Items)
            {
                var link = Assert.IsType<PdfLinkAnnotationInfo>(annotation);
                Assert.Equal(PdfLinkHighlightMode.None, link.HighlightMode); Assert.Equal(0, link.LegacyBorder!.Width);
            }
        }
    }

    public static IEnumerable<object[]> Controls()
    {
        foreach (bool asynchronous in new[] { false, true })
        {
            foreach (string control in new[] { "xmp-dtd", "xmp-entity", "xmp-depth" }) yield return ["xmp", control, asynchronous];
            foreach (string control in new[] { "destination-missing", "destination-duplicate" }) yield return ["destinations", control, asynchronous];
            foreach (string control in new[] { "labels-missing-zero", "labels-unsorted" }) yield return ["page-labels", control, asynchronous];
            foreach (string control in new[] { "outline-cycle", "outline-javascript" }) yield return ["bookmarks", control, asynchronous];
            foreach (string control in new[] { "link-rectangle", "link-launch", "link-next" }) yield return ["links", control, asynchronous];
            foreach (string control in new[] { "import-missing", "import-collision", "remove-referenced", "revision-referenced" }) yield return ["assembly", control, asynchronous];
        }
    }

    [Theory]
    [MemberData(nameof(Controls))]
    public async Task FixedRefusalsExposeOwningDiagnosticsAndPreservePriorState(string recipe, string control, bool asynchronous)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/navigation/{recipe}?handler=Control&control={control}&asynchronous={asynchronous}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode); Headers(response);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement; var error = root.TryGetProperty("refusal", out var refusal) ? refusal : root;
        Assert.Equal(control, error.GetProperty("control").GetString()); Assert.Equal(asynchronous, error.GetProperty("asynchronous").GetBoolean());
        Assert.True(error.GetProperty("refused").GetBoolean());
        string expectedCode = control == "xmp-depth" ? "ResourceLimitExceeded"
            : recipe == "assembly" || control is "outline-javascript" or "link-launch" or "link-next" ? "UnsupportedFeature" : "MalformedInput";
        Assert.Equal(expectedCode, error.GetProperty("code").GetString());
        Assert.Equal(control == "xmp-depth" ? "PDF-080" : control == "revision-referenced" ? "PDF-004" : "PDF-022", error.GetProperty("featureId").GetString());
        if (control == "xmp-depth") Assert.Equal("MaxXmpDepth", error.GetProperty("limitName").GetString());
        else Assert.Equal(JsonValueKind.Null, error.GetProperty("limitName").ValueKind);
        string operation = error.GetProperty("operation").GetString()!;
        if (recipe == "xmp")
        {
            Assert.Equal("SetXmpMetadata", operation);
            Assert.Equal(Encoding.UTF8.GetBytes("<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'/>"), root.GetProperty("retainedPacket").GetBytesFromBase64());
            Assert.DoesNotContain("never-open-sample", root.GetRawText()); Assert.DoesNotContain("never-expand", root.GetRawText());
        }
        else if (recipe == "assembly")
        {
            Assert.Equal(control == "remove-referenced" ? "RemovePage" : control == "revision-referenced"
                ? asynchronous ? "SaveRevisionAsync" : "SaveRevision"
                : asynchronous ? "ImportPagesWithNavigationAsync" : "ImportPagesWithNavigation", operation);
            if (control == "revision-referenced") Assert.Equal(0, root.GetProperty("outputBytes").GetInt64());
            else Assert.Equal(root.GetProperty("before").GetRawText(), root.GetProperty("after").GetRawText());
        }
        else Assert.Equal(asynchronous ? "OpenAsync" : "Open", operation);
    }

    [Theory]
    [InlineData("/navigation/not-a-recipe", 404)]
    [InlineData("/navigation/xmp?handler=Run&preset=native-source", 400)]
    [InlineData("/navigation/links?handler=Run&preset=unknown", 400)]
    [InlineData("/navigation/links?handler=Run&output=unknown", 400)]
    [InlineData("/navigation/unknown?handler=Run", 400)]
    [InlineData("/navigation/xmp?handler=Control&control=outline-cycle", 404)]
    [InlineData("/navigation/links?handler=Control&control=unknown", 404)]
    public async Task InvalidSelectorsCannotChooseArbitraryResources(string url, int expected)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync(url, TestContext.Current.CancellationToken);
        Assert.Equal(expected, (int)response.StatusCode); Headers(response);
    }

    [Theory]
    [InlineData("page")] [InlineData("report")] [InlineData("download")] [InlineData("control")]
    public async Task PrecanceledRequestsStopBeforeStartingAWorkflow(string kind)
    {
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new RecipeModel { PageContext = new PageContext { HttpContext = context } };
        if (kind == "page") Assert.Throws<OperationCanceledException>(() => page.OnGet("xmp"));
        else if (kind == "control") await Assert.ThrowsAnyAsync<OperationCanceledException>(() => page.OnGetControlAsync("xmp", "xmp-dtd"));
        else await Assert.ThrowsAnyAsync<OperationCanceledException>(() => page.OnGetRunAsync("xmp", output: kind == "download" ? "pdf" : "report"));
    }

    private static async Task<JsonDocument> Report(string recipe, bool asynchronous, string preset = "authored")
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/navigation/{recipe}?handler=Run&preset={preset}&asynchronous={asynchronous}", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Headers(response);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }
    private static void Headers(HttpResponseMessage response)
    {
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
    }
    private static void PacketBytes(JsonElement bytes) => Assert.Equal(Encoding.UTF8.GetBytes(Packet), bytes.GetBytesFromBase64());
    private static void IndependentInfo(JsonElement info)
    {
        Assert.Equal("Independent Info title", info.GetProperty("title").GetString()); Assert.Equal("AM", info.GetProperty("author").GetString());
        foreach (string field in new[] { "subject", "keywords", "creator", "producer" })
            Assert.Equal(JsonValueKind.Null, info.GetProperty(field).ValueKind);
    }
    private static JsonElement Named(JsonElement nav, string name)
        => Assert.Single(nav.GetProperty("namedDestinations").EnumerateArray().Where(n => n.GetProperty("name").GetString() == name)).GetProperty("destination");
    private static JsonElement PageLinks(JsonElement nav, int page)
        => Assert.Single(nav.GetProperty("pageLinks").EnumerateArray().Where(p => p.GetProperty("pageIndex").GetInt32() == page)).GetProperty("links");
    private static void Destination(JsonElement value, int page, int kind, double? left = null, double? bottom = null, double? right = null, double? top = null, double? zoom = null)
    {
        Assert.Equal(page, value.GetProperty("pageIndex").GetInt32()); Assert.Equal(kind, value.GetProperty("kind").GetInt32());
        Number(value.GetProperty("left"), left); Number(value.GetProperty("bottom"), bottom); Number(value.GetProperty("right"), right);
        Number(value.GetProperty("top"), top); Number(value.GetProperty("zoom"), zoom);
    }
    private static void Number(JsonElement value, double? expected)
    { if (expected is { } number) Assert.Equal(number, value.GetDouble()); else Assert.Equal(JsonValueKind.Null, value.ValueKind); }
    private static void Box(JsonElement value, double left, double bottom, double right, double top)
    {
        Assert.Equal(left, value.GetProperty("left").GetDouble()); Assert.Equal(bottom, value.GetProperty("bottom").GetDouble());
        Assert.Equal(right, value.GetProperty("right").GetDouble()); Assert.Equal(top, value.GetProperty("top").GetDouble());
    }
    private static void Mapping(JsonElement map, int source, int occurrence, int destination)
    {
        Assert.Equal(source, map.GetProperty("sourcePageIndex").GetInt32()); Assert.Equal(occurrence, map.GetProperty("occurrence").GetInt32());
        Assert.Equal(destination, map.GetProperty("destinationPageIndex").GetInt32());
    }
    private static void NameMap(JsonElement report, string source, string destination)
    {
        var map = Assert.Single(report.GetProperty("nameMappings").EnumerateArray(), m => m.GetProperty("sourceName").GetString() == source);
        Assert.Equal(destination, map.GetProperty("destinationName").GetString());
    }
}
