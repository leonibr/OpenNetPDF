using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class R2AnnotationDemoTests
{
    [Theory(Skip = "R2 rows 4-5 owned limitation; owner AM: fixed Amiri stamp inputs exceed ShapeParagraph MaxWork; unchanged joining glyphs also use the excluded rounded-composite ink profile. No Arabic stamp success claimed.")]
    [InlineData("arabic")]
    [InlineData("fallback-arabic")]
    public async Task FixedAmiriStampRecipesNeedAnEligibleBoundedFontInput(string recipe)
    {
        using var report = await Request("stamps", "Report", "recipe=" + recipe, true);
        AssertStamps(report.RootElement.GetProperty("after"), recipe);
        AssertStamps(report.RootElement.GetProperty("reopened"), recipe);
        AssertStamps(SecondReopened(report.RootElement), recipe);
    }

    [Theory]
    [InlineData("arabic")]
    [InlineData("fallback-arabic")]
    public async Task OriginalAmiriStampInputsRetainTheirDiagnosedWorkCeiling(string recipe)
    {
        var context = new Microsoft.AspNetCore.Http.DefaultHttpContext { RequestAborted = TestContext.Current.CancellationToken };
        var page = new OpenNetPdf.Samples.Web.Pages.Annotations.StampsModel
        { PageContext = new Microsoft.AspNetCore.Mvc.RazorPages.PageContext { HttpContext = context } };
        var error = await Assert.ThrowsAsync<PdfException>(() => page.OnGetReportAsync(recipe, true));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-013", error.FeatureId);
        Assert.Equal("ShapeParagraph", error.Operation);
        Assert.Equal("MaxWork", error.LimitName);
    }

    // These are fixed public recipe contracts, independent of the sample's arrays.
    public static IEnumerable<object[]> PositiveRecipes()
    {
        foreach (string recipe in new[] { "note", "icons", "popup", "rich-comment", "opacity", "transparent", "hidden", "replace-remove", "mixed-order", "source-close", "fixed-view-scale", "native-fallback", "native-unknown-icon", "native-reply" })
            yield return ["notes", "", "Text", recipe, "", true];
        foreach (string recipe in new[] { "highlight", "oriented", "multi-quad", "opacity", "transparent", "popup", "replace-remove", "mixed-order", "source-close", "scale-content", "native-producer-order", "native-appearance" })
            yield return ["markup", "Highlight", "Highlight", recipe, "", true];
        foreach (string kind in new[] { "Underline", "StrikeOut", "Squiggly" })
        {
            foreach (string recipe in new[] { "baseline", "oriented", "multi-quad", "opacity", "transparent", "popup", "replace-remove", "native-order", "source-close", "page-lifecycle" })
                yield return ["markup", kind, kind, recipe, "", true];
            if (kind == "Squiggly") yield return ["markup", kind, kind, "partial-wave", "", true];
        }
        foreach (string recipe in new[] { "strokes", "dashed", "opacity", "transparent", "popup", "replace-remove", "native-paths", "source-close", "page-lifecycle" })
            yield return ["ink", "", "Ink", recipe, "", true];
        foreach (string recipe in new[] { "line", "dashed", "oriented", "endings", "interior", "transparent", "opacity", "popup", "replace-remove", "source-close", "page-edits", "native-metadata", "native-fallback", "native-unknown-ending" })
            yield return ["lines", "", "Line", recipe, "", true];
        foreach (string shape in new[] { "square", "circle" })
            foreach (string recipe in new[] { "shape", "dashed", "interior", "opacity", "transparent", "zero-width", "zero-width-filled", "popup", "replace-remove", "source-close", "page-edits", "native-fallback", "native-fallback-scale", "native-rd", "native-rd-fallback", "native-rd-fallback-scale", "native-rd-scale", "native-solid-effect", "native-empty-effect", "native-ap" })
                yield return ["shapes", "", shape == "square" ? "Square" : "Circle", recipe, "shape=" + shape, true];
        foreach (string kind in new[] { "polygon", "polyline" })
            foreach (string recipe in new[] { "canonical", "dashed", "filled", "transparent", "width-zero-fill", "opacity", "oriented", "self-intersection", "popup", "replace-remove", "source-close", "page-edits", "native-metadata", "native-fallback", "native-scale", "native-fallback-scale", "native-inert-metadata", "endings" })
                if ((recipe != "endings" || kind == "polyline") && (recipe != "native-fallback-scale" || kind == "polygon"))
                    yield return ["paths", "", kind == "polygon" ? "Polygon" : "PolyLine", recipe, "kind=" + kind, true];
        foreach (string recipe in new[] { "text", "multiline", "names", "japanese", "chinese", "korean", "image", "image-empty-color", "opacity", "transparent-text", "popup", "replace-remove", "form-clear-survival", "image-page-removal", "source-close", "page-edits", "native-fallback", "native-unknown-name", "native-ap", "native-ap-scale" })
            yield return ["stamps", "", "Stamp", recipe, "", true];
        foreach (string recipe in new[] { "solid", "dashed", "beveled", "inset", "underline", "zero-width", "transparent", "gray", "cmyk", "highlight-none", "highlight-invert", "highlight-outline", "highlight-push", "quads", "named", "uri", "metadata-override", "replace-remove", "bulk-replace", "mixed-basic", "basic-wide", "source-close", "page-edits", "native-style", "native-style-scale" })
            yield return ["links", "", "Link", recipe, "", true];

        // Actual asynchronous source I/O and synchronous counterparts cross the
        // same ownership/transform/repeated-save boundaries, not artificial CPU APIs.
        foreach (var (route, prefix, kind, recipe, query) in new[] {
            ("notes", "", "Text", "source-close", ""), ("notes", "", "Text", "fixed-view-scale", ""),
            ("notes", "", "Text", "mixed-order", ""),
            ("markup", "Highlight", "Highlight", "scale-content", ""),
            ("markup", "Underline", "Underline", "page-lifecycle", ""),
            ("markup", "StrikeOut", "StrikeOut", "page-lifecycle", ""),
            ("markup", "Squiggly", "Squiggly", "page-lifecycle", ""),
            ("ink", "", "Ink", "page-lifecycle", ""), ("ink", "", "Ink", "native-paths", ""),
            ("lines", "", "Line", "page-edits", ""),
            ("shapes", "", "Square", "page-edits", "shape=square"),
            ("shapes", "", "Circle", "native-rd-fallback-scale", "shape=circle"),
            ("paths", "", "Polygon", "page-edits", "kind=polygon"),
            ("paths", "", "PolyLine", "native-scale", "kind=polyline"),
            ("stamps", "", "Stamp", "source-close", ""), ("stamps", "", "Stamp", "form-clear-survival", ""),
            ("stamps", "", "Stamp", "image-page-removal", ""),
            ("links", "", "Link", "source-close", ""), ("links", "", "Link", "page-edits", "") })
            yield return [route, prefix, kind, recipe, query, false];
    }

    [Theory]
    [MemberData(nameof(PositiveRecipes))]
    public async Task FixedRecipesKeepLiteralAnnotationFactsAcrossBothSaves(string route, string prefix, string kind, string recipe, string query, bool asynchronous)
    {
        using var report = await Request(route, prefix + "Report", "recipe=" + recipe + "&" + query, asynchronous);
        var root = report.RootElement;
        Assert.Equal(recipe, root.GetProperty("recipe").GetString());
        Assert.Equal(asynchronous, root.GetProperty("asynchronous").GetBoolean());
        foreach (var pages in new[] { root.GetProperty("after"), root.GetProperty("reopened"), SecondReopened(root) })
        {
            AssertPageIndices(pages);
            switch (route)
            {
                case "notes": AssertNotes(pages, recipe); break;
                case "markup": AssertMarkup(pages, kind, recipe); break;
                case "ink": AssertInk(pages, recipe); break;
                case "lines" or "shapes" or "paths": AssertVectors(pages, kind, recipe); break;
                case "stamps": AssertStamps(pages, recipe); break;
                case "links": AssertLinks(pages, recipe); break;
            }
        }
        if (route == "links" && recipe == "page-edits")
            Assert.Equal(JsonValueKind.Null, root.GetProperty("original").ValueKind);
        else if (recipe is "source-close" or "fixed-view-scale" or "scale-content" or "page-lifecycle" or "page-edits" || recipe.StartsWith("native-", StringComparison.Ordinal))
            Assert.Equal(0, root.GetProperty("original").GetProperty("pageIndex").GetInt32());
    }

    private static void AssertNotes(JsonElement pages, string recipe)
    {
        if (recipe == "icons")
        {
            AssertCounts(pages, 4, 3);
            Assert.Equal(new[] { "Comment", "Key", "Note", "Help", "NewParagraph", "Paragraph", "Insert" }, All(pages).Select(a => a.GetProperty("note").GetProperty("iconName").GetString()));
            Assert.All(All(pages), a => Assert.True(a.GetProperty("appearance").GetProperty("hasNormal").GetBoolean()));
            return;
        }
        bool native = recipe.StartsWith("native-", StringComparison.Ordinal);
        bool popup = native || recipe is "popup" or "rich-comment" or "replace-remove" or "source-close" or "fixed-view-scale" or "mixed-order";
        if (recipe == "source-close") AssertCounts(pages, 2, 0, 2);
        else if (recipe == "fixed-view-scale") AssertCounts(pages, 2, 2);
        else if (recipe == "mixed-order") AssertCounts(pages, 6, 0);
        else if (native) AssertCounts(pages, recipe == "native-reply" ? 3 : 2, recipe == "native-reply" ? 3 : 2);
        else AssertCounts(pages, popup ? 2 : 1, 0);
        var first = Items(pages[0])[recipe == "mixed-order" ? 1 : 0];
        Assert.Equal("Text", Kind(first));
        Assert.Equal(recipe == "fixed-view-scale" ? "first" : recipe == "mixed-order" ? "before-widget" : native ? "fixed-native" : recipe == "replace-remove" ? "replacement" : recipe is "rich-comment" or "opacity" or "transparent" or "hidden" ? recipe : "first", first.GetProperty("name").GetString());
        if (recipe == "fixed-view-scale") Box(first.GetProperty("rectangle"), 15, 313, 39, 337);
        else if (recipe == "replace-remove") Box(first.GetProperty("rectangle"), 60, 610, 84, 634);
        else Box(first.GetProperty("rectangle"), 30, 650, 54, 674);
        var note = first.GetProperty("note");
        Assert.Equal(recipe == "replace-remove" ? "Comment" : recipe == "native-unknown-icon" ? "FutureIcon" : "Note", note.GetProperty("iconName").GetString());
        Assert.Equal(!native, first.GetProperty("appearance").GetProperty("hasNormal").GetBoolean());
        if (native)
        {
            Assert.Equal("Native fixed comment\nunchanged LF", first.GetProperty("contents").GetString());
            Assert.Equal(JsonValueKind.Null, note.GetProperty("author").ValueKind);
        }
        else if (recipe == "rich-comment")
        {
            Assert.Equal("Literal <b>comment</b>\rIndependent plain text", first.GetProperty("contents").GetString());
            Assert.Contains("<p>Independent <b>rich</b> comment</p>", note.GetProperty("richTextXml").GetString());
        }
        else if (recipe is "opacity" or "transparent" or "hidden")
        {
            Assert.Equal("Fixed visibility and color data", first.GetProperty("contents").GetString());
            Assert.Equal(recipe == "opacity" ? .4m : 1m, note.GetProperty("opacity").GetDecimal());
            Assert.Equal(recipe == "hidden" ? 6 : 4, first.GetProperty("flags").GetInt32());
            if (recipe == "transparent") Assert.Empty(note.GetProperty("color").GetProperty("components").EnumerateArray());
        }
        else if (recipe == "replace-remove") Assert.Equal("Whole replacement comment", first.GetProperty("contents").GetString());
        else
        {
            Assert.Equal("Fixed plain comment\rA separate paragraph", first.GetProperty("contents").GetString());
            Assert.Equal("Sample author", note.GetProperty("author").GetString());
            Assert.Equal("Original bounded note", note.GetProperty("subject").GetString());
        }
        if (popup)
        {
            Assert.Equal(recipe == "mixed-order" ? 2 : 1, note.GetProperty("popupIndex").GetInt32());
            var child = Items(pages[0])[recipe == "mixed-order" ? 2 : 1];
            Assert.Equal("Popup", Kind(child));
            Assert.Equal(recipe == "mixed-order" ? 1 : 0, child.GetProperty("popup").GetProperty("parentIndex").GetInt32());
        }
        if (recipe == "mixed-order") Assert.Equal(new[] { "Link", "Text", "Popup", "Widget", "Text", "Link" }, Items(pages[0]).EnumerateArray().Select(Kind));
        if (recipe == "native-reply")
        {
            var reply = Items(pages[0])[2]; Assert.Equal("fixed-reply", reply.GetProperty("name").GetString());
            Assert.Equal(0, reply.GetProperty("note").GetProperty("replyToIndex").GetInt32());
            Assert.Equal("Accepted", reply.GetProperty("note").GetProperty("state").GetString());
            Assert.Equal("Review", reply.GetProperty("note").GetProperty("stateModel").GetString());
        }
    }

    private static void AssertMarkup(JsonElement pages, string kind, string recipe)
    {
        bool highlight = kind == "Highlight", native = recipe.StartsWith("native-", StringComparison.Ordinal);
        bool popup = !highlight && recipe is "popup" or "source-close" or "page-lifecycle" || !highlight && native || highlight && recipe == "popup";
        if (recipe == "mixed-order") AssertCounts(pages, 5, 0);
        else if (native && highlight) AssertCounts(pages, 1, 1);
        else if (native || recipe == "source-close") AssertCounts(pages, popup ? 2 : 1, 0, popup ? 2 : 1);
        else if (recipe is "scale-content" or "page-lifecycle") AssertCounts(pages, highlight ? 1 : 2, highlight ? 1 : 2);
        else AssertCounts(pages, popup ? 2 : 1, 0);
        var item = Items(pages[0])[recipe == "mixed-order" ? 1 : 0];
        Assert.Equal(kind, Kind(item));
        string property = kind.ToLowerInvariant();
        var facts = item.GetProperty(property);
        Assert.Equal(native && highlight ? "Fixed native author" : recipe == "replace-remove" ? null : "Sample author", facts.GetProperty("author").GetString());
        Assert.Equal(recipe == "replace-remove" ? "replacement" : native ? highlight ? "fixed-native" : "native-" + property : "fixed-" + property, item.GetProperty("name").GetString());
        Assert.Equal(recipe == "opacity" ? highlight ? .35m : .4m : native ? highlight ? .6m : .5m : 1m, facts.GetProperty("opacity").GetDecimal());
        Assert.Equal(recipe == "multi-quad" || highlight && recipe is "source-close" or "scale-content" ? 2 : 1, facts.GetProperty("quads").GetArrayLength());
        var quad = facts.GetProperty("quads")[0];
        if (recipe == "scale-content")
        {
            Box(item.GetProperty("rectangle"), 20, 435, 235, 547.5);
            Point(quad.GetProperty("p1"), 30, 487.5); Point(quad.GetProperty("p2"), 195, 487.5);
        }
        else if (recipe == "page-lifecycle")
        {
            Box(item.GetProperty("rectangle"), 15, 315, 115, 365);
            Point(quad.GetProperty("p1"), 20, 325); Point(quad.GetProperty("p2"), 105, 325);
        }
        else if (native)
        {
            Point(quad.GetProperty("p1"), highlight ? 60 : 40, highlight ? 674 : 650);
            Point(quad.GetProperty("p3"), highlight ? 60 : 40, highlight ? 650 : 670);
        }
        else if (recipe == "oriented")
        {
            Point(quad.GetProperty("p1"), highlight ? 70 : 60, highlight ? 610 : 650);
            Point(quad.GetProperty("p2"), highlight ? 350 : 180, highlight ? 650 : 680);
        }
        else
        {
            double y = recipe == "replace-remove" ? highlight ? 620 : 680 : 650;
            Point(quad.GetProperty("p1"), highlight ? 60 : 40, y);
            Point(quad.GetProperty("p2"), highlight ? 390 : 210, y);
        }
        if (recipe == "transparent") Assert.Empty(facts.GetProperty("color").GetProperty("components").EnumerateArray());
        if (native && (!highlight || recipe == "native-appearance"))
            AssertStates(item, highlight ? "Unmatched" : "Keep", highlight ? ["Off", "On"] : ["Keep", "Other"]);
        else Assert.Equal(!(native && highlight), item.GetProperty("appearance").GetProperty("hasNormal").GetBoolean());
        if (recipe == "mixed-order") Assert.Equal(new[] { "Link", "Highlight", "Text", "Widget", "Link" }, Items(pages[0]).EnumerateArray().Select(Kind));
    }

    private static void AssertInk(JsonElement pages, string recipe)
    {
        if (recipe == "native-paths") AssertCounts(pages, 2, 0, 2);
        else if (recipe == "source-close") AssertCounts(pages, 3, 0, 3);
        else if (recipe == "page-lifecycle") AssertCounts(pages, 3, 3);
        else AssertCounts(pages, recipe == "popup" ? 3 : 2, 0);
        var item = Items(pages[0])[0]; var ink = item.GetProperty("ink");
        Assert.Equal("Ink", Kind(item));
        Assert.Equal(recipe == "replace-remove" ? "replacement-ink" : recipe == "native-paths" ? "native-ink" : "fixed-ink", item.GetProperty("name").GetString());
        Assert.Equal(recipe == "replace-remove" ? "Whole replacement comment" : recipe == "native-paths" ? "Independent native ink comment" : "Independent ink comment\rSecond paragraph", item.GetProperty("contents").GetString());
        Assert.Equal(2, ink.GetProperty("strokes").GetArrayLength());
        Assert.Equal(5, ink.GetProperty("strokes")[0].GetArrayLength()); Assert.Equal(3, ink.GetProperty("strokes")[1].GetArrayLength());
        bool scaled = recipe == "page-lifecycle";
        Point(ink.GetProperty("strokes")[0][0], scaled ? 22.5 : 45, scaled ? 327.5 : 655);
        Point(ink.GetProperty("strokes")[0][4], scaled ? 102.5 : 205, scaled ? 332.5 : 665);
        Point(ink.GetProperty("strokes")[1][2], scaled ? 100 : 200, scaled ? 362.5 : 725);
        Assert.Equal(recipe == "opacity" ? .4m : recipe == "native-paths" ? .5m : 1m, ink.GetProperty("opacity").GetDecimal());
        if (recipe == "native-paths") AssertStates(item, "Keep", ["Keep", "Other"]);
        else Assert.True(item.GetProperty("appearance").GetProperty("hasNormal").GetBoolean());
        if (recipe != "native-paths") Assert.Equal("Text", Kind(Items(pages[0])[Items(pages[0]).GetArrayLength() - 1]));
    }

    private static void AssertVectors(JsonElement pages, string kind, string recipe)
    {
        bool native = recipe.StartsWith("native-", StringComparison.Ordinal), shape = kind is "Square" or "Circle";
        if (recipe == "endings")
        {
            AssertCounts(pages, 5, 5);
            string property = kind == "Line" ? "line" : "polyline";
            Assert.Equal(new[] { "None", "Square", "Circle", "Diamond", "OpenArrow", "ClosedArrow", "Butt", "ROpenArrow", "RClosedArrow", "Slash" }, All(pages).Select(a => a.GetProperty(property).GetProperty("startEndingName").GetString()));
            return;
        }
        if (native) AssertCounts(pages, 1, 1);
        else if (recipe == "source-close") AssertCounts(pages, 2, 0, 2);
        else if (recipe == "page-edits") AssertCounts(pages, 2, 2);
        else AssertCounts(pages, recipe == "popup" ? 2 : 1, 0);
        var item = Items(pages[0])[0]; Assert.Equal(kind, Kind(item));
        string propertyName = shape ? "shape" : kind.ToLowerInvariant(); var facts = item.GetProperty(propertyName);
        Assert.Equal(native ? "Independent stored comment" : recipe == "replace-remove" && kind == "Line" ? null : shape ? "Fixed independent comment\rSeparate paragraph" : kind == "Line" ? "Fixed independent comment\rNot a painted line caption" : kind == "Polygon" ? "Independent polygon comment" : "Independent polyline comment", item.GetProperty("contents").GetString());
        bool scaled = recipe is "page-edits" or "native-scale" or "native-fallback-scale" or "native-rd-scale" or "native-rd-fallback-scale";
        if (shape && recipe == "replace-remove") Box(item.GetProperty("rectangle"), 100, 520, 480, 700);
        else if (shape) Box(item.GetProperty("rectangle"), scaled ? 35 : 70, scaled ? 250 : 500, scaled ? 260 : 520, scaled ? 365 : 730);
        else Box(item.GetProperty("rectangle"), scaled ? 20 : 40, scaled ? 260 : 520, scaled ? 275 : 550, scaled ? 372.5 : 745);
        if (kind == "Line")
        {
            Point(facts.GetProperty("start"), scaled ? 50 : 100, scaled ? 305 : recipe == "replace-remove" ? 580 : 610);
            Point(facts.GetProperty("end"), scaled ? 235 : recipe == "replace-remove" ? 450 : 470, scaled ? 305 : recipe == "oriented" ? 690 : recipe == "replace-remove" ? 680 : 610);
            Assert.Equal(recipe == "native-unknown-ending" ? "ProducerEnding" : recipe == "replace-remove" ? "Square" : "Circle", facts.GetProperty("startEndingName").GetString());
            if (recipe == "native-metadata")
            {
                Assert.True(facts.GetProperty("caption").GetBoolean()); Assert.Equal(-12, facts.GetProperty("leaderLineLength").GetDouble());
                Assert.Equal("Top", facts.GetProperty("captionPosition").GetString());
            }
        }
        else if (!shape)
        {
            Assert.Equal(4, facts.GetProperty("vertices").GetArrayLength());
            var first = facts.GetProperty("vertices")[0];
            Point(first, scaled ? 50 : 100, scaled ? 300 : recipe is "oriented" or "replace-remove" ? 560 : 600);
            if (kind == "PolyLine") Assert.Equal(recipe == "native-inert-metadata" ? "ProducerEnding" : "Circle", facts.GetProperty("startEndingName").GetString());
        }
        bool fallback = native && recipe.Contains("fallback", StringComparison.Ordinal);
        Assert.Equal(!fallback, item.GetProperty("appearance").GetProperty("hasNormal").GetBoolean());
        if (recipe == "native-ap") AssertStates(item, "Unmatched", ["Chosen", "Other"]);
        if (recipe == "transparent") Assert.Empty(facts.GetProperty("color").GetProperty("components").EnumerateArray());
    }

    private static void AssertStamps(JsonElement pages, string recipe)
    {
        if (recipe == "names")
        {
            AssertCounts(pages, 7, 7);
            Assert.Equal(new[] { "Approved", "Experimental", "NotApproved", "AsIs", "Expired", "NotForPublicRelease", "Confidential", "Final", "Sold", "Departmental", "ForComment", "TopSecret", "Draft", "ForPublicRelease" }, All(pages).Select(a => a.GetProperty("stamp").GetProperty("stampName").GetString()));
            return;
        }
        bool native = recipe.StartsWith("native-", StringComparison.Ordinal);
        if (native || recipe == "page-edits") AssertCounts(pages, 1, 1);
        else if (recipe == "source-close") AssertCounts(pages, 1, 0, 1);
        else AssertCounts(pages, recipe == "popup" ? 2 : 1, 0);
        var item = Items(pages[0])[0]; var stamp = item.GetProperty("stamp"); Assert.Equal("Stamp", Kind(item));
        Assert.Equal(native ? "Independent native comment" : "Independent fixed comment\rNot inferred artwork", item.GetProperty("contents").GetString());
        Assert.Equal(recipe == "native-fallback" ? null : recipe == "native-unknown-name" ? "ProducerStamp" : native ? "Approved" : "Draft", stamp.GetProperty("stampName").GetString());
        Assert.Equal(!native || recipe is "native-ap" or "native-ap-scale", item.GetProperty("appearance").GetProperty("hasNormal").GetBoolean());
        if (recipe is "native-fallback" or "native-unknown-name")
            Assert.Equal(JsonValueKind.Null, stamp.GetProperty("opacity").ValueKind);
        else Assert.Equal(recipe == "opacity" ? .35m : recipe is "native-ap" or "native-ap-scale" ? .6m : 1m, stamp.GetProperty("opacity").GetDecimal());
        bool scaled = recipe is "page-edits" or "native-ap-scale";
        Box(item.GetProperty("rectangle"), scaled ? 40 : 80, scaled ? 250 : 500, scaled ? 260 : 520, scaled ? 350 : 700);
        if (recipe is "image-empty-color" or "transparent-text") Assert.Empty(stamp.GetProperty("color").GetProperty("components").EnumerateArray());
    }

    private static void AssertLinks(JsonElement pages, string recipe)
    {
        if (recipe == "source-close") AssertCounts(pages, 1, 0, 1);
        else if (recipe == "page-edits") AssertCounts(pages, 1);
        else if (recipe == "mixed-basic") AssertCounts(pages, 3, 0);
        else if (recipe.StartsWith("native-", StringComparison.Ordinal)) AssertCounts(pages, 1, 1);
        else AssertCounts(pages, 1, 0);
        var item = Items(pages[0])[0]; Assert.Equal("Link", Kind(item));
        bool native = recipe.StartsWith("native-", StringComparison.Ordinal), scaled = recipe is "page-edits" or "native-style-scale";
        if (recipe == "basic-wide") Box(item.GetProperty("rectangle"), 1000060, 1000540, 1000520, 1000700);
        else if (recipe is "bulk-replace" or "mixed-basic") Box(item.GetProperty("rectangle"), 60, 300, 520, 380);
        else Box(item.GetProperty("rectangle"), scaled ? 30 : 60, scaled ? 270 : 540, scaled ? 260 : 520, scaled ? 350 : 700);
        if (recipe == "mixed-basic") Assert.Equal(new[] { "Link", "Text", "Link" }, Items(pages[0]).EnumerateArray().Select(Kind));
        var link = item.GetProperty("link");
        if (recipe is not ("basic-wide" or "mixed-basic" or "bulk-replace"))
        {
            Assert.Equal(native ? "Independent native comment" : recipe == "metadata-override" ? "Explicit definition metadata" : "Independent inert comment", item.GetProperty("contents").GetString());
            Assert.Equal(4, item.GetProperty("flags").GetInt32());
            Assert.Equal(recipe == "zero-width" ? 0 : scaled ? 2 : 4, link.GetProperty("border").GetProperty("width").GetDecimal());
            Assert.Equal(recipe == "quads" ? 2 : 0, link.GetProperty("quads").GetArrayLength());
        }
        if (recipe == "uri") Assert.Equal("https://example.invalid/pdf", link.GetProperty("link").GetProperty("target").GetProperty("uri").GetString());
        if (recipe == "transparent") Assert.Empty(link.GetProperty("color").GetProperty("components").EnumerateArray());
        if (recipe == "gray") Assert.Equal(new[] { .4 }, link.GetProperty("color").GetProperty("components").EnumerateArray().Select(x => x.GetDouble()));
        if (recipe == "cmyk") Assert.Equal(new[] { .7, .2, .1, .05 }, link.GetProperty("color").GetProperty("components").EnumerateArray().Select(x => x.GetDouble()));
    }

    [Theory]
    [InlineData("notes-add-remove", true)]
    [InlineData("popup-replacement", true)]
    [InlineData("text-stamps-add-remove", true)]
    [InlineData("subset-replacement", true)]
    [InlineData("image-replacement", true)]
    [InlineData("shared-font", true)]
    [InlineData("shared-image", true)]
    [InlineData("flattened-survivor", true)]
    [InlineData("native-shared-ap", true)]
    [InlineData("popup-replacement", false)]
    [InlineData("shared-font", false)]
    [InlineData("native-shared-ap", false)]
    public async Task FortyEightRetirementCyclesPreserveOtherConsumersAndDetachedOldSnapshots(string recipe, bool asynchronous)
    {
        using var report = await Request("retirement", "Report", "recipe=" + recipe, asynchronous);
        var root = report.RootElement;
        Assert.Equal(48, root.GetProperty("cycles").GetInt32());
        Assert.Equal(48, root.GetProperty("observations").GetArrayLength());
        bool removeEach = recipe is "notes-add-remove" or "text-stamps-add-remove" or "shared-image" or "flattened-survivor";
        int surviving = recipe is "shared-font" or "shared-image" ? 1 : recipe == "native-shared-ap" ? 2 : 0;
        for (int cycle = 0; cycle < 48; cycle++)
        {
            var observation = root.GetProperty("observations")[cycle];
            Assert.Equal(cycle, observation.GetProperty("cycle").GetInt32());
            Assert.Equal(surviving + (recipe is "shared-font" or "shared-image" ? 2 : removeEach ? 1 : recipe == "native-shared-ap" ? 1 : 2), Items(observation.GetProperty("during")).GetArrayLength());
            Assert.Equal(surviving + (removeEach ? 0 : recipe == "shared-font" ? 2 : recipe == "native-shared-ap" ? 1 : 2), Items(observation.GetProperty("after")).GetArrayLength());
        }
        Assert.Equal(root.GetProperty("before")[0].GetRawText(), root.GetProperty("oldAfterEdits").GetRawText());
        foreach (var save in new[] { root.GetProperty("reopened"), root.GetProperty("secondReopened") })
        {
            Assert.Equal(2, save.GetArrayLength());
            var annotations = save[0].GetProperty("annotations");
            Assert.Equal(surviving + (removeEach ? 0 : recipe == "shared-font" ? 2 : recipe == "native-shared-ap" ? 1 : 2), Items(annotations).GetArrayLength());
            if (recipe is "shared-font" or "shared-image")
            {
                var survivor = Assert.Single(Items(annotations).EnumerateArray(), a => a.GetProperty("name").GetString() == "surviving-stamp");
                Assert.True(survivor.GetProperty("appearance").GetProperty("hasNormal").GetBoolean());
                if (recipe == "shared-font") Assert.Contains("日本語", save[1].GetProperty("ordinaryTextEscaped").GetString());
                else Assert.Contains(save[1].GetProperty("ordinaryAssets").EnumerateArray(), a => a.GetProperty("kind").GetString() == "Image");
            }
            if (recipe == "flattened-survivor") Assert.Contains("日本語", save[1].GetProperty("ordinaryTextEscaped").GetString());
            if (recipe == "native-shared-ap")
            {
                Assert.Equal(2, Items(save[1].GetProperty("annotations")).GetArrayLength());
                Assert.Contains(Items(annotations).EnumerateArray(), a => a.GetProperty("name").GetString() == "surviving-native" && a.GetProperty("contents").GetString() == "Original independent survivor");
            }
        }
    }

    public static IEnumerable<object[]> RefusalControls()
    {
        foreach (string control in new[] { "contents-lf", "invalid-rectangle", "invalid-icon", "unknown-flags", "locked-remove", "locked-replace", "popup-direct", "reply-member", "point-cap" })
            yield return ["notes", "", "", control, true];
        foreach (string prefix in new[] { "Highlight", "Underline", "StrikeOut", "Squiggly" })
            foreach (string control in new[] { "clockwise", "locked-remove", "point-cap" })
                yield return ["markup", prefix, "", control, true];
        foreach (string control in new[] { "scale-nozoom", "native-malformed-quads", "native-action", "native-tag" })
            yield return ["markup", "Highlight", "", control, true];
        foreach (string control in new[] { "no-strokes", "locked-remove", "point-cap", "native-odd-coordinates" })
            yield return ["ink", "", "", control, true];
        foreach (string control in new[] { "coincident", "invalid-ending", "popup-direct", "native-measure", "native-tag" })
            yield return ["lines", "", "", control, true];
        foreach (string shape in new[] { "square", "circle" })
            foreach (string control in new[] { "stroke-fit", "point-cap", "nonuniform-fallback", "native-tag" })
                yield return ["shapes", "", "shape=" + shape, control, true];
        foreach (string kind in new[] { "polygon", "polyline" })
            foreach (string control in new[] { "too-few", "wrong-subtype", "point-cap" })
                yield return ["paths", "", "kind=" + kind, control, true];
        foreach (string control in new[] { "foreign-paragraph", "disposed-paragraph", "foreign-image", "invalid-name", "appearance-cap", "font-cap", "native-fallback-scale", "native-tag" })
            yield return ["stamps", "", "", control, true];
        yield return ["notes", "", "", "reply-member", false];
        yield return ["markup", "Highlight", "", "native-action", false];
        yield return ["ink", "", "", "native-odd-coordinates", false];
    }

    [Theory]
    [MemberData(nameof(RefusalControls))]
    public async Task RefusalsReportTheOwningDiagnosticAndLeavePublishedStateUnchanged(string route, string prefix, string query, string control, bool asynchronous)
    {
        using var report = await Request(route, prefix + "Control", "control=" + control + "&" + query, asynchronous, HttpStatusCode.UnprocessableEntity);
        var root = report.RootElement; var diagnostic = root.GetProperty("diagnostic");
        if (root.TryGetProperty("refused", out var refused)) Assert.True(refused.GetBoolean());
        if (root.TryGetProperty("before", out var before)) Assert.Equal(before.GetRawText(), root.GetProperty("after").GetRawText());
        if (control is "point-cap" or "appearance-cap" or "font-cap")
        {
            AssertDiagnostic(diagnostic, "ResourceLimitExceeded", "PDF-080", "AddAnnotation");
            Assert.Equal(control == "point-cap" ? "MaxAnnotationPoints" : control == "appearance-cap" ? "MaxAnnotationAppearanceBytes" : "MaxFonts", diagnostic.GetProperty("limitName").GetString());
        }
        else if (control is "popup-direct" or "scale-nozoom" or "nonuniform-fallback" or "native-fallback-scale")
            AssertDiagnostic(diagnostic, "UnsupportedFeature", "PDF-043", control == "popup-direct" ? "RemoveAnnotation" : "ResizePage");
        else if (control.StartsWith("native-", StringComparison.Ordinal))
            AssertDiagnostic(diagnostic, control is "native-malformed-quads" or "native-odd-coordinates" ? "MalformedInput" : "UnsupportedFeature", control == "native-tag" ? "PDF-055" : "PDF-043",
                control == "native-tag" ? asynchronous ? "GetAnnotationsAsync" : "GetAnnotations" : asynchronous ? "OpenAsync" : "Open");
        else
        {
            Assert.Equal(control is "locked-remove" or "locked-replace" or "reply-member" ? "InvalidOperationException" : control == "disposed-paragraph" ? "ObjectDisposedException" : control is "invalid-icon" or "unknown-flags" or "invalid-name" ? "ArgumentOutOfRangeException" : "ArgumentException", diagnostic.GetProperty("exception").GetString());
            if (diagnostic.TryGetProperty("paramName", out var parameter)) Assert.Equal("annotation", parameter.GetString());
            if (control == "disposed-paragraph") Assert.Equal("PdfShapedParagraph", diagnostic.GetProperty("objectName").GetString());
        }
    }

    [Theory]
    [InlineData("empty-rectangle", "ArgumentException", "annotation")]
    [InlineData("nonfinite-rectangle", "ArgumentException", "annotation")]
    [InlineData("stroke-fit", "ArgumentException", "annotation")]
    [InlineData("quad-outside", "ArgumentException", "annotation")]
    [InlineData("quad-nonconvex", "ArgumentException", "annotation")]
    [InlineData("invalid-highlight", "ArgumentException", "annotation")]
    [InlineData("unsafe-uri", "ArgumentException", "annotation")]
    [InlineData("unknown-name", "ArgumentException", "annotation")]
    [InlineData("wrong-subtype", "ArgumentException", "annotation")]
    [InlineData("locked-remove", "InvalidOperationException", null)]
    [InlineData("locked-bulk", "InvalidOperationException", null)]
    [InlineData("annotation-index", "ArgumentOutOfRangeException", "annotationIndex")]
    public async Task LinkControlsKeepTargetPolicyAndOtherOwnerSlots(string control, string exception, string? parameter)
    {
        using var report = await Request("links", "Control", "control=" + control, true, HttpStatusCode.UnprocessableEntity);
        var root = report.RootElement;
        Assert.Equal(exception, root.GetProperty("exceptionType").GetString()); Assert.Equal(parameter, root.GetProperty("parameter").GetString());
        Assert.Equal(root.GetProperty("before").GetRawText(), root.GetProperty("after").GetRawText());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeLinkScalarStylesRefuseNonuniformScalingAfterSourceClose(bool asynchronous)
    {
        using var report = await Request("links", "StyleControl", "", asynchronous, HttpStatusCode.UnprocessableEntity);
        var root = report.RootElement;
        Assert.Equal("native-nonuniform-style", root.GetProperty("control").GetString());
        AssertDiagnostic(root.GetProperty("diagnostic"), "UnsupportedFeature", "PDF-043", "ResizePage");
        Assert.Equal(root.GetProperty("before").GetRawText(), root.GetProperty("after").GetRawText());
    }

    [Theory]
    [InlineData("notes", "Download", "note", "", "fixed-annotation-notes.pdf")]
    [InlineData("markup", "HighlightDownload", "highlight", "", "fixed-highlight-annotations.pdf")]
    [InlineData("ink", "Download", "strokes", "", "fixed-ink-annotations.pdf")]
    [InlineData("lines", "Download", "line", "", "fixed-line-annotations.pdf")]
    [InlineData("shapes", "Download", "shape", "shape=circle", "fixed-circle-annotations.pdf")]
    [InlineData("paths", "Download", "canonical", "kind=polygon", "fixed-polygon-annotations.pdf")]
    [InlineData("stamps", "Download", "image", "", "fixed-stamp-annotations.pdf")]
    [InlineData("links", "Download", "solid", "", "fixed-styled-link-annotations.pdf")]
    public async Task DownloadsHaveFixedPdfNamesAndSafeResponseHeaders(string route, string handler, string recipe, string query, string filename)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/annotations/{route}?handler={handler}&recipe={recipe}&{query}&asynchronous=true", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode); Headers(response);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(filename, response.Content.Headers.ContentDisposition?.FileNameStar);
        byte[] bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
    }

    [Theory]
    [InlineData("notes", "Report")]
    [InlineData("markup", "HighlightReport")]
    [InlineData("ink", "Report")]
    [InlineData("lines", "Report")]
    [InlineData("shapes", "Report")]
    [InlineData("paths", "Report")]
    [InlineData("stamps", "Report")]
    [InlineData("links", "Report")]
    [InlineData("retirement", "Report")]
    public async Task UnknownRecipesAreNotFound(string route, string handler)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient();
        using var response = await client.GetAsync($"/annotations/{route}?handler={handler}&recipe=not-a-fixed-recipe", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode); Headers(response);
    }

    private static JsonElement Items(JsonElement page) => page.GetProperty("items");
    private static IEnumerable<JsonElement> All(JsonElement pages) => pages.EnumerateArray().SelectMany(p => Items(p).EnumerateArray());
    private static string Kind(JsonElement item) => item.GetProperty("kind").GetString()!.Replace("Pdf", "", StringComparison.Ordinal).Replace("AnnotationInfo", "", StringComparison.Ordinal);
    private static JsonElement SecondReopened(JsonElement root) => root.TryGetProperty("secondReopened", out var second) ? second : root.GetProperty("repeatedReopened");
    private static void AssertCounts(JsonElement pages, params int[] counts)
    {
        Assert.Equal(counts.Length, pages.GetArrayLength());
        for (int i = 0; i < counts.Length; i++) Assert.Equal(counts[i], Items(pages[i]).GetArrayLength());
    }
    private static void AssertPageIndices(JsonElement pages)
    {
        for (int i = 0; i < pages.GetArrayLength(); i++)
        {
            Assert.Equal(i, pages[i].GetProperty("pageIndex").GetInt32());
            Assert.Equal(Enumerable.Range(0, Items(pages[i]).GetArrayLength()), Items(pages[i]).EnumerateArray().Select(a => a.GetProperty("index").GetInt32()));
        }
    }
    private static void AssertStates(JsonElement item, string state, string[] names)
    {
        var appearance = item.GetProperty("appearance");
        Assert.True(appearance.GetProperty("hasNormal").GetBoolean()); Assert.True(appearance.GetProperty("hasRollover").GetBoolean()); Assert.True(appearance.GetProperty("hasDown").GetBoolean());
        Assert.True(appearance.GetProperty("normalIsStateDictionary").GetBoolean()); Assert.Equal(state, appearance.GetProperty("appearanceState").GetString());
        Assert.Equal(names, appearance.GetProperty("normalStates").EnumerateArray().Select(n => n.GetString()).Order(StringComparer.Ordinal));
    }
    private static void AssertDiagnostic(JsonElement diagnostic, string code, string feature, string operation)
    {
        Assert.Equal(code, diagnostic.GetProperty("code").GetString()); Assert.Equal(feature, diagnostic.GetProperty("featureId").GetString()); Assert.Equal(operation, diagnostic.GetProperty("operation").GetString());
    }
    private static void Box(JsonElement box, double left, double bottom, double right, double top)
    {
        Assert.Equal(left, box.GetProperty("left").GetDouble()); Assert.Equal(bottom, box.GetProperty("bottom").GetDouble());
        Assert.Equal(right, box.GetProperty("right").GetDouble()); Assert.Equal(top, box.GetProperty("top").GetDouble());
    }
    private static void Point(JsonElement point, double x, double y)
    { Assert.Equal(x, point.GetProperty("x").GetDouble()); Assert.Equal(y, point.GetProperty("y").GetDouble()); }
    private static void Headers(HttpResponseMessage response)
    { Assert.True(response.Headers.CacheControl?.NoStore); Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options"))); }
    private static async Task<JsonDocument> Request(string route, string handler, string query, bool asynchronous, HttpStatusCode status = HttpStatusCode.OK)
    {
        using var factory = new WebApplicationFactory<Program>(); using var client = factory.CreateClient(); client.Timeout = TimeSpan.FromMinutes(6);
        using var response = await client.GetAsync($"/annotations/{route}?handler={handler}&{query}&asynchronous={asynchronous}", TestContext.Current.CancellationToken);
        string body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.True(response.StatusCode == status, $"{route}/{handler}/{query}: {response.StatusCode}: {body}"); Headers(response);
        return JsonDocument.Parse(body);
    }
}
