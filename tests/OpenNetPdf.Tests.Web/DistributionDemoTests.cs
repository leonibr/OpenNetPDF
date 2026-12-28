using System.Net;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.Testing;
using OpenNetPdf.Samples.Web.Pages.Release;
using Xunit;

namespace OpenNetPdf.Tests.Web;

public sealed class DistributionDemoTests
{
    [Fact]
    public async Task DistributionJourneyExplainsIdentityAndLinksExistingPublicApiExamples()
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        var html = await client.GetStringAsync("/release/distribution", TestContext.Current.CancellationToken);
        Assert.Contains("OpenNetPdf.Layout", html);
        Assert.Contains("Consumer namespaces are <code>OpenNetPdf</code> and <code>OpenNetPdf.Layout</code>", html);
        Assert.Contains("verification deferred", html);
        Assert.Contains("?handler=License", html);
        Assert.Contains("?handler=Notices", html);
        Assert.Contains("?handler=Guide", html);
        Assert.Contains("/features/PDF-003?handler=Download", html);
        Assert.Contains("/features/PDF-003?handler=Limit", html);
        Assert.Contains("SemVer with prereleases for early feedback", html);
        Assert.Contains("0.1.0-alpha.1", html);
        Assert.Contains("Windows x64 and Linux x64 on .NET 10", html);
        Assert.Contains("host evidence remains pending", html);
        Assert.Contains("OFL assets remain outside", html);
    }

    [Theory]
    [InlineData("License", "LICENSE", "Copyright (c) 2026 Ashley Marques")]
    [InlineData("Notices", "THIRD-PARTY-NOTICES", "OpenNetPDF THIRD-PARTY NOTICES")]
    [InlineData("Guide", "r1-guide.md", "# OpenNetPDF R1 consumer guide")]
    public async Task FixedNoticeDownloadReturnsFullBoundedTextDespiteUnrelatedFileQuery(
        string handler, string filename, string marker)
    {
        using var factory = new WebApplicationFactory<Program>();
        using var client = factory.CreateClient();
        using var response = await client.GetAsync(
            $"/release/distribution?handler={handler}&path=../../private-file",
            TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/plain", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", response.Content.Headers.ContentType?.CharSet);
        Assert.Equal("attachment", response.Content.Headers.ContentDisposition?.DispositionType);
        Assert.Equal(filename, response.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(response.Headers.CacheControl?.NoStore);
        var bytes = await response.Content.ReadAsByteArrayAsync(TestContext.Current.CancellationToken);
        Assert.InRange(bytes.Length, 1, 65_536);
        var text = new System.Text.UTF8Encoding(false, true).GetString(bytes);
        Assert.Contains(marker, text);
        Assert.DoesNotContain("private-file", text);
        if (handler == "Notices")
        {
            Assert.Contains("Copyright 2002-2019 Adobe", text);
            Assert.Contains("Copyright (c) 2017 Just van Rossum", text);
            Assert.Contains("UNICODE LICENSE V3", text);
            Assert.Contains("Unicode 3.2", text);
            Assert.Contains("Copyright (C) The Internet Society (2002)", text);
            Assert.Contains("The limited permissions granted above are perpetual", text);
            Assert.Contains("MERCHANTABILITY OR FITNESS FOR A PARTICULAR PURPOSE", text);
        }
        else if (handler == "License")
        {
            Assert.Contains("Permission is hereby granted, free of charge", text);
            Assert.Contains("AUTHORS OR COPYRIGHT HOLDERS BE LIABLE", text);
        }
        else
        {
            Assert.Contains("## Hostile-input defaults", text);
            Assert.Contains("MaxReferenceTraversalDepth", text);
            Assert.Contains("268,435,456", text);
            Assert.Contains("managed RFC 1950/1951", text);
            Assert.Contains("public-api-audit.md#first-release-support-decisions", text);
        }
    }

    [Theory]
    [InlineData("License")]
    [InlineData("Notices")]
    [InlineData("Guide")]
    public void PreCancelledDownloadPublishesNoHeaders(string handler)
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var context = new DefaultHttpContext { RequestAborted = cancellation.Token };
        var page = new DistributionModel { PageContext = new PageContext { HttpContext = context } };
        var error = Assert.Throws<OperationCanceledException>(() => handler switch
        {
            "License" => page.OnGetLicense(),
            "Notices" => page.OnGetNotices(),
            _ => page.OnGetGuide()
        });
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.Empty(context.Response.Headers);
        Assert.Equal(0, context.Response.Body.Length);
    }
}
