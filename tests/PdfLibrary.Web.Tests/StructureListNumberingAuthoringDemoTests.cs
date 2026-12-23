using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace PdfLibrary.Web.Tests;

public sealed class StructureListNumberingAuthoringDemoTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task SharedJourneyShowsSetClearFinalAndSavedListNumbering()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/foundation", TestContext.Current.CancellationToken);
        Assert.Contains("list-numbering-edit", page, StringComparison.Ordinal);
        Assert.Contains("List numbering", page, StringComparison.OrdinalIgnoreCase);

        using var response = await client.GetAsync(
            "/structure/foundation?handler=Report&recipe=list-numbering-edit",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal("Decimal", FindList(root.GetProperty("listNumberingSet")));
        Assert.Equal("None", FindList(root.GetProperty("listNumberingCleared")));
        Assert.Equal("LowerRoman", FindList(root.GetProperty("after")));
        Assert.Equal("LowerRoman", FindList(root.GetProperty("reopened")));
    }

    [Fact]
    public async Task SharedJourneyShowsNonListRoleRefusal()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            "/structure/foundation?handler=Control&control=list-numbering-role",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        Assert.Equal("ListNumberingRequiresListRole", json.RootElement.GetProperty("diagnostic").GetString());
    }

    private static string? FindList(JsonElement projection)
    {
        foreach (var root in projection.GetProperty("roots").EnumerateArray())
        {
            var found = FindListElement(root);
            if (found is not null) return found;
        }
        return null;
    }

    private static string? FindListElement(JsonElement element)
    {
        if (element.GetProperty("role").GetString() == "L")
            return element.GetProperty("listNumbering").GetString();
        foreach (var child in element.GetProperty("children").EnumerateArray())
        {
            if (child.TryGetProperty("role", out _))
            {
                var found = FindListElement(child);
                if (found is not null) return found;
            }
        }
        return null;
    }
}
