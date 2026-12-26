using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class StructureTextFlowAttributesDemoTests
{
    [Fact(Skip = R1PausedStructureQuarantine.Reason)]
    public async Task SharedJourneyShowsTextFlowSetClearReplacementAndReopen()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        var page = await client.GetStringAsync("/structure/foundation", TestContext.Current.CancellationToken);
        Assert.Contains("text-flow-layout-edit", page, StringComparison.Ordinal);
        Assert.Contains("text-flow-layout-role", page, StringComparison.Ordinal);

        using var response = await client.GetAsync(
            "/structure/foundation?handler=Report&recipe=text-flow-layout-edit",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal("Block", FindParagraph(root.GetProperty("textFlowSet")).GetProperty("placement").GetString());
        Assert.Equal(6, FindParagraph(root.GetProperty("textFlowSet")).GetProperty("spaceBefore").GetDouble());
        Assert.Null(FindParagraph(root.GetProperty("textFlowCleared")).GetProperty("placement").GetString());
        Assert.Equal("Block", FindParagraph(root.GetProperty("after")).GetProperty("placement").GetString());
        Assert.Equal(4, FindParagraph(root.GetProperty("reopened")).GetProperty("spaceAfter").GetDouble());
        Assert.Equal("Normal", FindParagraph(root.GetProperty("reopened")).GetProperty("lineHeightKind").GetString());
    }

    [Fact]
    public async Task SharedControlShowsRoleRefusalWithoutMutation()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync(
            "/structure/foundation?handler=Control&control=text-flow-layout-role",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal("TextFlowAlignmentRequiresCellRole", root.GetProperty("diagnostic").GetString());
        Assert.Equal(root.GetProperty("before").GetRawText(), root.GetProperty("after").GetRawText());
    }

    private static JsonElement FindParagraph(JsonElement projection)
    {
        foreach (var root in projection.GetProperty("roots").EnumerateArray())
        {
            var found = FindParagraphElement(root);
            if (found.ValueKind != JsonValueKind.Undefined) return found;
        }
        throw new InvalidOperationException("The paragraph was not found in the structure projection.");
    }

    private static JsonElement FindParagraphElement(JsonElement element)
    {
        if (element.GetProperty("role").GetString() == "P") return element.GetProperty("layoutTextFlow");
        foreach (var child in element.GetProperty("children").EnumerateArray())
        {
            if (child.TryGetProperty("role", out _))
            {
                var found = FindParagraphElement(child);
                if (found.ValueKind != JsonValueKind.Undefined) return found;
            }
        }
        return default;
    }
}
