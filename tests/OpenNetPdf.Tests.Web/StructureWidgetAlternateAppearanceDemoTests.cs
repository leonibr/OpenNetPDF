using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class StructureWidgetAlternateAppearanceDemoTests
{
    [Fact]
    public async Task SharedAppearanceJourneyReportsRolloverAndDownDomainsWithoutCaptionsOrValues()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var page = await client.GetStringAsync("/structure/streams", TestContext.Current.CancellationToken);
        Assert.Contains("generated-widget-alternate", page, StringComparison.Ordinal);

        using var response = await client.GetAsync(
            "/structure/streams?handler=AppearanceReport&recipe=generated-widget-alternate",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.DoesNotContain("Fixed normal caption", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Fixed rollover caption", body, StringComparison.Ordinal);
        Assert.DoesNotContain("Fixed down caption", body, StringComparison.Ordinal);
        Assert.DoesNotContain("fixed.pushbutton", body, StringComparison.Ordinal);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.Equal(new[] { "Normal", "Rollover", "Down" }, root.GetProperty("associationOrder").EnumerateArray()
            .Select(item => item.GetString()));
        Assert.Equal("DuplicateAssociation", root.GetProperty("duplicateIssue").GetString());
        foreach (string snapshot in new[] { "beforeRegeneration", "afterRegeneration", "afterScale",
                     "afterReplacementAssociation", "reopened" })
        {
            var kinds = new List<string?>();
            CollectAppearanceKinds(root.GetProperty(snapshot), kinds);
            Assert.Equal(new[] { "Normal", "Rollover", "Down" }, kinds);
        }
        var afterReplacement=root.GetProperty("afterReplacement");
        var replacementForm=afterReplacement.GetProperty("structure").GetProperty("roots")[0].GetProperty("children")[0];
        var replacementObjr=replacementForm.GetProperty("children")[0];
        Assert.Equal("Object",replacementObjr.GetProperty("kind").GetString());
        var replacementWidget=afterReplacement.GetProperty("annotations")[0].GetProperty("items")[0];
        Assert.Equal(replacementWidget.GetProperty("index").GetInt32(),
            replacementObjr.GetProperty("annotationIndex").GetInt32());
        Assert.Single(replacementForm.GetProperty("children").EnumerateArray());
        var retiredKinds=new List<string?>();CollectAppearanceKinds(afterReplacement,retiredKinds);Assert.Empty(retiredKinds);
        AssertScaledWidgetRectangle(root.GetProperty("afterScale"));
        AssertScaledWidgetRectangle(root.GetProperty("reopened"));
        foreach(string snapshot in new[]{"afterRemoval","removedReopened"})
        {
            var value=root.GetProperty(snapshot);
            Assert.Empty(value.GetProperty("annotations")[0].GetProperty("items").EnumerateArray());
            var kinds=new List<string?>();CollectAppearanceKinds(value,kinds);Assert.Empty(kinds);
            var form=value.GetProperty("structure").GetProperty("roots")[0].GetProperty("children")[0];
            Assert.Equal("Form",form.GetProperty("resolvedStandardRole").GetString());
            Assert.Empty(form.GetProperty("children").EnumerateArray());
        }
        var refusal=root.GetProperty("removalRefusal");
        Assert.Equal("PDF-041",refusal.GetProperty("outcome").GetString());
        Assert.Equal(refusal.GetProperty("before").GetRawText(),refusal.GetProperty("after").GetRawText());
    }

    private static void AssertScaledWidgetRectangle(JsonElement snapshot)
    {
        var rectangle = snapshot.GetProperty("annotations")[0].GetProperty("items")[0]
            .GetProperty("rectangle");
        Assert.Equal(20, rectangle.GetProperty("left").GetDouble());
        Assert.Equal(325, rectangle.GetProperty("bottom").GetDouble());
        Assert.Equal(160, rectangle.GetProperty("right").GetDouble());
        Assert.Equal(345, rectangle.GetProperty("top").GetDouble());
    }

    private static void CollectAppearanceKinds(JsonElement value, List<string?> kinds)
    {
        if (value.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in value.EnumerateObject())
            {
                if (property.NameEquals("appearanceKind") && property.Value.ValueKind == JsonValueKind.String)
                    kinds.Add(property.Value.GetString());
                else CollectAppearanceKinds(property.Value, kinds);
            }
        }
        else if (value.ValueKind == JsonValueKind.Array)
            foreach (var item in value.EnumerateArray()) CollectAppearanceKinds(item, kinds);
    }
}
