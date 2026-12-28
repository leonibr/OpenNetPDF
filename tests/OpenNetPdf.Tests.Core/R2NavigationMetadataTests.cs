using System.Globalization;
using System.Text;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2NavigationMetadataTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private const string Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";

    [Theory]
    [InlineData(false, "utf8")]
    [InlineData(true, "utf8")]
    [InlineData(false, "utf16le")]
    [InlineData(true, "utf16le")]
    [InlineData(false, "utf16be")]
    [InlineData(true, "utf16be")]
    public async Task ExactInertPacketSurvivesOwnershipCopyReplacementRemovalAndSourceClosure(bool asynchronous, string encoding)
    {
        var expected = Packet(encoding);
        var supplied = expected.ToArray();
        using var original = PdfDocumentBuilder.Create();
        original.AddPage(new(120, 180));
        original.SetDocumentInfo(new() { Title = "Independent Ω😀", Author = "作者" }, Token);
        original.SetXmpMetadata(supplied, Token);
        Array.Fill(supplied, (byte)'!');
        using var firstInput = new MemoryStream(await Save(original, asynchronous));
        await using var source = await Open(firstInput, asynchronous);
        var detached = await Xmp(source, asynchronous);
        Assert.Equal(expected, detached);
        Assert.Equal("Independent Ω😀", source.GetDocumentInfo(Token)!.Title);
        detached![0] ^= 0x7f;
        Assert.Equal(expected, await Xmp(source, asynchronous));

        using var target = PdfDocumentBuilder.Create();
        target.SetDocumentInfo(new() { Title = "Chosen destination Info" }, Token);
        if (asynchronous) await target.ImportPagesAsync(source, [0], cancellationToken: Token);
        else target.ImportPages(source, [0], cancellationToken: Token);
        using (var unchosenInput = new MemoryStream(await Save(target, asynchronous)))
        await using (var unchosen = await Open(unchosenInput, asynchronous))
            Assert.Null(await Xmp(unchosen, asynchronous));
        var chosen = await Xmp(source, asynchronous);
        target.SetXmpMetadata(chosen, Token);
        await source.DisposeAsync();
        Array.Fill(chosen!, (byte)'?');
        for (var i = 0; i < 2; i++)
        {
            using var input = new MemoryStream(await Save(target, asynchronous));
            await using var reopened = await Open(input, asynchronous);
            Assert.Equal(expected, await Xmp(reopened, asynchronous));
            Assert.Equal("Chosen destination Info", reopened.GetDocumentInfo(Token)!.Title);
        }
        var replacement = Packet("utf8", "replacement-property");
        target.SetXmpMetadata(replacement, Token);
        using (var input = new MemoryStream(await Save(target, asynchronous)))
        await using (var reopened = await Open(input, asynchronous))
            Assert.Equal(replacement, await Xmp(reopened, asynchronous));
        target.SetXmpMetadata(null, Token);
        using var removedInput = new MemoryStream(await Save(target, asynchronous));
        await using var removed = await Open(removedInput, asynchronous);
        Assert.Null(await Xmp(removed, asynchronous));
        Assert.Equal("Chosen destination Info", removed.GetDocumentInfo(Token)!.Title);
    }

    [Theory]
    [InlineData(false, "utf8")]
    [InlineData(true, "utf8")]
    [InlineData(false, "utf16le")]
    [InlineData(true, "utf16le")]
    [InlineData(false, "utf16be")]
    [InlineData(true, "utf16be")]
    public async Task IndependentlyAuthoredMetadataStreamRetainsExactDecodedBytes(bool asynchronous, string encoding)
    {
        var packet = Packet(encoding);
        var stream = Ascii($"<< /Type /Metadata /Subtype /XML /Length {packet.Length} >>\nstream\n")
            .Concat(packet).Concat(Ascii("\nendstream")).ToArray();
        using var input = new MemoryStream(Native("/Metadata 4 0 R", stream));
        await using var reader = await Open(input, asynchronous);
        Assert.Equal(packet, await Xmp(reader, asynchronous));
        var detached = await Xmp(reader, asynchronous);
        await reader.DisposeAsync();
        Assert.Equal(packet, detached);
        Assert.Throws<ObjectDisposedException>(() => reader.GetXmpMetadata(Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<not-rdf/>")]
    [InlineData("<rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'><unclosed></rdf:RDF>")]
    [InlineData("<!DOCTYPE rdf:RDF [<!ENTITY secret 'HOSTILE_SENTINEL'>]><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'>&secret;</rdf:RDF>")]
    [InlineData("<!DOCTYPE rdf:RDF SYSTEM 'https://invalid.example/never-fetch'><rdf:RDF xmlns:rdf='http://www.w3.org/1999/02/22-rdf-syntax-ns#'/>")]
    public async Task MalformedXmlAndDtdRefusalsAreAtomicAndDoNotEchoPacket(string invalid)
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(120, 180));
        var original = Packet("utf8");
        builder.SetXmpMetadata(original, Token);
        var error = Assert.Throws<PdfException>(() => builder.SetXmpMetadata(Encoding.UTF8.GetBytes(invalid), Token));
        AssertError(error, "MalformedInput", "PDF-022", "SetXmpMetadata");
        Assert.DoesNotContain("HOSTILE_SENTINEL", error.ToString());
        Assert.DoesNotContain("never-fetch", error.ToString());
        using var input = new MemoryStream(await Save(builder, false));
        using var reader = PdfDocument.Open(input, cancellationToken: Token);
        Assert.Equal(original, reader.GetXmpMetadata(Token));
    }

    [Theory]
    [InlineData("MaxXmpDepth")]
    [InlineData("MaxXmpNodes")]
    [InlineData("MaxXmpAttributes")]
    [InlineData("MaxXmpBytes")]
    [InlineData("MaxXmpCharacters")]
    public async Task EachXmpDimensionRefusesCandidateAndKeepsPriorPacket(string limit)
    {
        var options = limit switch
        {
            "MaxXmpDepth" => new PdfBuildOptions { MaxXmpDepth = 2 },
            "MaxXmpNodes" => new PdfBuildOptions { MaxXmpNodes = 5 },
            "MaxXmpAttributes" => new PdfBuildOptions { MaxXmpAttributes = 1 },
            "MaxXmpBytes" => new PdfBuildOptions { MaxXmpBytes = 100 },
            _ => new PdfBuildOptions { MaxXmpCharacters = 100 }
        };
        using var builder = PdfDocumentBuilder.Create(options);
        builder.AddPage(new(120, 180));
        var prior = Encoding.UTF8.GetBytes($"<r:RDF xmlns:r='{Rdf}'/>");
        builder.SetXmpMetadata(prior, Token);
        var candidate = limit switch
        {
            "MaxXmpDepth" => $"<r:RDF xmlns:r='{Rdf}'><a><b/></a></r:RDF>",
            "MaxXmpNodes" => $"<r:RDF xmlns:r='{Rdf}'><a/><b/><c/><d/></r:RDF>",
            "MaxXmpAttributes" => $"<r:RDF xmlns:r='{Rdf}' a='1' b='2'/>",
            _ => $"<r:RDF xmlns:r='{Rdf}'><a>{new string('x', 150)}</a></r:RDF>"
        };
        var error = Assert.Throws<PdfException>(() => builder.SetXmpMetadata(Encoding.UTF8.GetBytes(candidate), Token));
        AssertError(error, "ResourceLimitExceeded", "PDF-080", "SetXmpMetadata", limit);
        using var input = new MemoryStream(await Save(builder, false));
        using var reader = PdfDocument.Open(input, cancellationToken: Token);
        Assert.Equal(prior, reader.GetXmpMetadata(Token));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AllDestinationKindsPreserveNullZeroAndUnicodeIdentityAcrossReorderAndRepeatedSaves(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(120, 180)); builder.AddPage(new(120, 180));
        var destinations = Destinations(1);
        builder.SetNamedDestinations(destinations, Token);
        var detached = builder.GetNavigation(Token);
        destinations[0] = new("caller mutation", new(0, PdfDestinationKind.Fit));
        builder.ReorderPages([1, 0], Token);
        Assert.Equal(1, Find(detached, "XYZ-null").Destination.PageIndex);
        for (var i = 0; i < 2; i++)
        {
            using var input = new MemoryStream(await Save(builder, asynchronous));
            await using var reader = await Open(input, asynchronous);
            AssertDestinations(await Navigation(reader, asynchronous), 0);
        }
        builder.SetNamedDestinations([], Token);
        Assert.Equal(9, detached.NamedDestinations.Count);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task NativeLegacyAndNameTreeDestinationsResolveAllFitKindsAndUnicodeNames(bool asynchronous, bool legacy)
    {
        var values = new[] { "[3 0 R /XYZ null null null]", "[3 0 R /XYZ 0 180 0]", "[3 0 R /Fit]",
            "[3 0 R /FitH null]", "[3 0 R /FitV 0]", "[3 0 R /FitR 1 2 100 160]", "[3 0 R /FitB]",
            "[3 0 R /FitBH 175]", "[3 0 R /FitBV null]" };
        var names = new[] { "XYZ-null", "XYZ-zero", "Fit", "FitH", "FitV", "FitR", "FitB", "FitBH", "FitBV" };
        var pairs = names.Select((name, i) => (Name: name, Key: legacy ? "/" + name : Hex(name), Value: values[i])).ToList();
        pairs.Add((legacy ? "café" : "Ω😀", legacy ? "/caf#E9" : Hex("Ω😀"), "<< /D [3 0 R /Fit] >>"));
        var catalog = legacy ? "/Dests 4 0 R" : "/Names << /Dests 4 0 R >>";
        var dictionary = legacy ? "<< " + string.Join(" ", pairs.Select(x => x.Key + " " + x.Value)) + " >>"
            // Equal UTF-16BE BOMs leave unsigned UTF-16 code-unit ordering.
            // Sorting the PDF token spelling would put FitB before Fit because
            // the closing '>' sorts after the longer key's next hex digit.
            : "<< /Names [" + string.Join(" ", pairs.OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => x.Key + " " + x.Value)) + "] >>";
        using var input = new MemoryStream(Native(catalog, Ascii(dictionary)));
        await using var reader = await Open(input, asynchronous);
        var navigation = await Navigation(reader, asynchronous);
        AssertDestinations(navigation, 0);
        Assert.Equal(new PdfDestination(0, PdfDestinationKind.Fit), Find(navigation, legacy ? "café" : "Ω😀").Destination);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnicodeDestinationNamesRemainOrdinalWithoutCaseOrNormalizationFolding(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(120, 180));
        builder.SetNamedDestinations([
            new("é", new(0, PdfDestinationKind.Fit)), new("e\u0301", new(0, PdfDestinationKind.FitH, Top: 10)),
            new("章Ω😀", new(0, PdfDestinationKind.FitB)), new("É", new(0, PdfDestinationKind.FitV, Left: 20))], Token);
        using var input = new MemoryStream(await Save(builder, asynchronous));
        await using var reader = await Open(input, asynchronous);
        var names = (await Navigation(reader, asynchronous)).NamedDestinations;
        Assert.Equal(new[] { "e\u0301", "É", "é", "章Ω😀" }, names.Select(x => x.Name));
        Assert.Equal(PdfDestinationKind.FitH, Assert.Single(names, x => x.Name == "e\u0301").Destination.Kind);
        Assert.Equal(PdfDestinationKind.Fit, Assert.Single(names, x => x.Name == "é").Destination.Kind);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DistinctNativeByteEncodingsOfOneNameCoalesceOnlyWhenDestinationsAgree(bool conflict)
    {
        var secondKind = conflict ? "/FitB" : "/Fit";
        using var input = new MemoryStream(Native("/Names << /Dests 4 0 R >>", Ascii(
            $"<< /Names [(same) [3 0 R /Fit] <FEFF00730061006D0065> [3 0 R {secondKind}]] >>")));
        if (conflict)
        {
            var error = Assert.Throws<PdfException>(() =>
            { using var reader = PdfDocument.Open(input, cancellationToken: Token); _ = reader.GetNavigation(Token); });
            Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-022", error.FeatureId); Assert.Null(error.LimitName);
            Assert.Contains(error.Operation, new[] { "Open", "GetNavigation" });
        }
        else
        {
            using var reader = PdfDocument.Open(input, cancellationToken: Token);
            Assert.Equal(new PdfNamedDestination("same", new(0, PdfDestinationKind.Fit)), Assert.Single(reader.GetNavigation(Token).NamedDestinations));
        }
    }

    [Theory]
    [InlineData(PdfPageLabelStyle.None, 1L, "P-", "P-", "P-")]
    [InlineData(PdfPageLabelStyle.Decimal, 9L, "P-9", "P-10", "P-11")]
    [InlineData(PdfPageLabelStyle.UpperRoman, 8L, "P-VIII", "P-IX", "P-X")]
    [InlineData(PdfPageLabelStyle.LowerRoman, 8L, "P-viii", "P-ix", "P-x")]
    [InlineData(PdfPageLabelStyle.UpperLetters, 26L, "P-Z", "P-AA", "P-BB")]
    [InlineData(PdfPageLabelStyle.LowerLetters, 26L, "P-z", "P-aa", "P-bb")]
    [InlineData(PdfPageLabelStyle.UpperLetters, 51L, "P-YY", "P-ZZ", "P-AAA")]
    [InlineData(PdfPageLabelStyle.LowerLetters, 51L, "P-yy", "P-zz", "P-aaa")]
    public async Task LiteralPageLabelStylesFollowPageIdentityAndDetachedSnapshots(PdfPageLabelStyle style,
        long start, string first, string second, string third)
    {
        using var builder = PdfDocumentBuilder.Create();
        for (var i = 0; i < 3; i++) builder.AddPage(new(120, 180));
        builder.SetPageLabels([new(0, style, "P-", start)], Token);
        var detached = builder.GetNavigation(Token);
        Assert.Equal(new[] { first, second, third }, detached.PageLabels.Select(x => x.Text));
        builder.InsertPage(1, new(120, 180), Token);
        Assert.Equal(new[] { first, "2", second, third }, builder.GetNavigation(Token).PageLabels.Select(x => x.Text));
        builder.ReorderPages([3, 0, 2, 1], Token);
        Assert.Equal(new[] { third, first, second, "4" }, builder.GetNavigation(Token).PageLabels.Select(x => x.Text));
        builder.RemovePage(3, Token);
        for (var i = 0; i < 2; i++)
        {
            using var input = new MemoryStream(await Save(builder, i == 1));
            await using var reader = await Open(input, i == 1);
            Assert.Equal(new[] { third, first, second }, (await Navigation(reader, i == 1)).PageLabels.Select(x => x.Text));
        }
        Assert.Equal(new[] { first, second, third }, detached.PageLabels.Select(x => x.Text));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeNumberTreePageLabelsUseLiteralPrefixAndRomanRules(bool asynchronous)
    {
        using var input = new MemoryStream(Native("/PageLabels 4 0 R", Ascii("<< /Nums [0 << /S /r /P <FEFF03A9> /St 9 >>] >>")));
        await using var reader = await Open(input, asynchronous);
        var navigation = await Navigation(reader, asynchronous);
        Assert.Equal("Ωix", Assert.Single(navigation.PageLabels).Text);
        Assert.Equal(new PdfPageLabelRange(0, PdfPageLabelStyle.LowerRoman, "Ω", 9), Assert.Single(navigation.PageLabelRanges));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task BookmarkGroupingEmptyTitlesStylesAndInertTargetsSurviveCallerMutationAndRepeatedSave(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(120, 180)); builder.AddPage(new(120, 180));
        builder.SetNamedDestinations([new("章Ω", new(1, PdfDestinationKind.Fit))], Token);
        var children = new[]
        {
            new PdfBookmark("", new PdfPageDestinationTarget(new(1, PdfDestinationKind.Xyz, Zoom: 0)), []),
            new PdfBookmark("Named", new PdfNamedDestinationTarget("章Ω"), []),
            new PdfBookmark("URI", new PdfUriTarget("https://example.invalid/%CE%A9?q=1#part"), [], false)
        };
        builder.SetBookmarks([new("Group Ω😀", null, children, false, true, true, new(.2, .4, .6))], Token);
        var detached = builder.GetNavigation(Token);
        children[0] = new("Caller mutation", null, []);
        builder.ReorderPages([1, 0], Token);
        for (var i = 0; i < 2; i++)
        {
            using var input = new MemoryStream(await Save(builder, asynchronous));
            await using var reader = await Open(input, asynchronous);
            AssertBookmarks(await Navigation(reader, asynchronous), 0);
        }
        AssertBookmarks(detached, 1);
        builder.SetBookmarks([], Token);
        Assert.Equal("Group Ω😀", Assert.Single(detached.Bookmarks).Title);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeOutlineTopologyPreservesGroupingStyleAndInertUri(bool asynchronous)
    {
        using var input = new MemoryStream(Native("/Outlines 4 0 R",
            Ascii("<< /Type /Outlines /First 5 0 R /Last 5 0 R /Count 1 >>"),
            Ascii("<< /Title <FEFF004703A9> /Parent 4 0 R /First 6 0 R /Last 7 0 R /Count -2 /F 3 /C [0.2 0.4 0.6] >>"),
            Ascii("<< /Title () /Parent 5 0 R /Next 7 0 R /Dest [3 0 R /XYZ null 0 0] >>"),
            Ascii("<< /Title (URI) /Parent 5 0 R /Prev 6 0 R /A << /S /URI /URI (mailto:am@example.invalid?subject=Inert) >> >>")));
        await using var reader = await Open(input, asynchronous);
        var group = Assert.Single((await Navigation(reader, asynchronous)).Bookmarks);
        Assert.Equal("GΩ", group.Title); Assert.Null(group.Target); Assert.False(group.Expanded);
        Assert.True(group.Bold); Assert.True(group.Italic); Assert.Equal(new PdfBookmarkColor(.2, .4, .6), group.Color);
        Assert.Equal(2, group.Children.Count); Assert.Equal("", group.Children[0].Title);
        Assert.Equal(new PdfPageDestinationTarget(new(0, PdfDestinationKind.Xyz, Top: 0, Zoom: 0)), group.Children[0].Target);
        Assert.Equal(new PdfUriTarget("mailto:am@example.invalid?subject=Inert"), group.Children[1].Target);
    }

    [Theory]
    [InlineData("action", "UnsupportedFeature")]
    [InlineData("parent", "MalformedInput")]
    [InlineData("cycle", "MalformedInput")]
    [InlineData("count", "MalformedInput")]
    public void NativeBookmarkActionAndTopologyRefusalsHaveOwningDiagnostics(string variant, string expectedCode)
    {
        var item = variant switch
        {
            "action" => "<< /Title (Hostile) /Parent 4 0 R /A << /S /JavaScript /JS (HOSTILE_SENTINEL) >> >>",
            "parent" => "<< /Title (Broken) /Parent 3 0 R >>",
            "cycle" => "<< /Title (Cycle) /Parent 4 0 R /Next 5 0 R >>",
            _ => "<< /Title (Count) /Parent 4 0 R /Count 1 >>"
        };
        using var input = new MemoryStream(Native("/Outlines 4 0 R",
            Ascii("<< /Type /Outlines /First 5 0 R /Last 5 0 R /Count 1 >>"), Ascii(item)));
        var error = Assert.Throws<PdfException>(() =>
        {
            using var reader = PdfDocument.Open(input, cancellationToken: Token);
            _ = reader.GetNavigation(Token);
        });
        Assert.Equal(expectedCode, error.Code); Assert.Equal("PDF-022", error.FeatureId); Assert.Null(error.LimitName);
        Assert.Contains(error.Operation, new[] { "Open", "GetNavigation" });
        Assert.DoesNotContain("HOSTILE_SENTINEL", error.ToString());
    }

    [Theory]
    [InlineData("depth")]
    [InlineData("nodes")]
    [InlineData("text")]
    public void BookmarkLimitsKeepPriorTreeAndAllowRecovery(string dimension)
    {
        var options = dimension switch
        {
            "depth" => new PdfBuildOptions { MaxNavigationDepth = 2 },
            "nodes" => new PdfBuildOptions { MaxNavigationNodes = 4 },
            _ => new PdfBuildOptions { MaxNavigationTextBytes = 8 }
        };
        using var builder = PdfDocumentBuilder.Create(options);
        builder.AddPage(new(120, 180));
        builder.SetBookmarks([new("ok", null, [])], Token);
        PdfBookmark[] candidate = dimension switch
        {
            "depth" => [new("a", null, [new("b", null, [new("c", null, [])])])],
            "nodes" => [new("a", null, []), new("b", null, []), new("c", null, []), new("d", null, []), new("e", null, [])],
            _ => [new("ΩΩΩΩΩ", null, [])]
        };
        var error = Assert.Throws<PdfException>(() => builder.SetBookmarks(candidate, Token));
        AssertError(error, "ResourceLimitExceeded", "PDF-080", "SetBookmarks", dimension switch
        { "depth" => "MaxNavigationDepth", "nodes" => "MaxNavigationNodes", _ => "MaxNavigationTextBytes" });
        Assert.Equal("ok", Assert.Single(builder.GetNavigation(Token).Bookmarks).Title);
        builder.SetBookmarks([new("new", null, [])], Token);
        Assert.Equal("new", Assert.Single(builder.GetNavigation(Token).Bookmarks).Title);
    }

    [Fact]
    public async Task CancelledSettersAndReaderCallsRetainPriorStateAndRecover()
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(120, 180));
        builder.SetXmpMetadata(Packet("utf8"), Token);
        builder.SetNamedDestinations([new("keep", new(0, PdfDestinationKind.Fit))], Token);
        builder.SetPageLabels([new(0, PdfPageLabelStyle.Decimal, "Keep-", 9)], Token);
        builder.SetBookmarks([new("keep", null, [])], Token);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => builder.SetXmpMetadata(null, cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => builder.SetNamedDestinations([], cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => builder.SetPageLabels([], cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => builder.SetBookmarks([], cancellation.Token));
        using var input = new MemoryStream(await Save(builder, true));
        await using var reader = await PdfDocument.OpenAsync(input, cancellationToken: Token);
        Assert.Throws<OperationCanceledException>(() => reader.GetNavigation(cancellation.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(() => reader.GetNavigationAsync(cancellation.Token));
        Assert.Throws<OperationCanceledException>(() => reader.GetXmpMetadata(cancellation.Token));
        await Assert.ThrowsAsync<OperationCanceledException>(() => reader.GetXmpMetadataAsync(cancellation.Token));
        Assert.Equal(Packet("utf8"), await reader.GetXmpMetadataAsync(Token));
        var navigation = await reader.GetNavigationAsync(Token);
        Assert.Equal("keep", Assert.Single(navigation.NamedDestinations).Name);
        Assert.Equal("keep", Assert.Single(navigation.Bookmarks).Title);
        Assert.Equal("Keep-9", Assert.Single(navigation.PageLabels).Text);
    }

    [Fact]
    public void InvalidPublicNavigationArgumentsLeaveEachExistingCollectionUnchanged()
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(120, 180));
        builder.SetNamedDestinations([new("keep", new(0, PdfDestinationKind.Fit))], Token);
        builder.SetPageLabels([new(0, PdfPageLabelStyle.Decimal, "P-")], Token);
        builder.SetBookmarks([new("keep", null, [])], Token);
        Assert.Throws<ArgumentException>(() => builder.SetNamedDestinations([new("outside", new(1, PdfDestinationKind.Fit))], Token));
        Assert.Throws<ArgumentException>(() => builder.SetNamedDestinations([new("bad", new(0, PdfDestinationKind.Xyz, Zoom: -1))], Token));
        Assert.Throws<ArgumentException>(() => builder.SetNamedDestinations([new("bad", new(0, PdfDestinationKind.FitR, 1, 1, 1, 3))], Token));
        Assert.Throws<ArgumentException>(() => builder.SetNamedDestinations([new("bad", new(0, PdfDestinationKind.Fit, Left: 1))], Token));
        Assert.Throws<ArgumentException>(() => builder.SetBookmarks([new("unsafe", new PdfUriTarget("javascript:alert(1)"), [])], Token));
        Assert.Throws<ArgumentException>(() => builder.SetBookmarks([new("missing", new PdfNamedDestinationTarget("missing"), [])], Token));
        Assert.Throws<ArgumentException>(() => builder.SetBookmarks([new("color", null, [], Color: new(double.NaN, 0, 0))], Token));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.SetPageLabels([new(0, PdfPageLabelStyle.None, StartNumber: 2)], Token));
        Assert.Equal("keep", Assert.Single(builder.GetNavigation(Token).NamedDestinations).Name);
        Assert.Equal("keep", Assert.Single(builder.GetNavigation(Token).Bookmarks).Title);
        Assert.Equal("P-1", Assert.Single(builder.GetNavigation(Token).PageLabels).Text);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecimalLabelsBeyondInt32RetainExactNumbersAndRejectInt64OverflowAtomically(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(new(120, 180)); builder.AddPage(new(120, 180));
        builder.SetPageLabels([new(0, PdfPageLabelStyle.Decimal, StartNumber: 2147483647)], Token);
        Assert.Equal(new[] { "2147483647", "2147483648" }, builder.GetNavigation(Token).PageLabels.Select(x => x.Text));
        builder.ReorderPages([1, 0], Token);
        var error = Assert.Throws<ArgumentOutOfRangeException>(() =>
            builder.SetPageLabels([new(0, PdfPageLabelStyle.Decimal, StartNumber: long.MaxValue)], Token));
        Assert.Equal("ranges", error.ParamName);
        using var input = new MemoryStream(await Save(builder, asynchronous));
        await using var reader = await Open(input, asynchronous);
        Assert.Equal(new[] { "2147483648", "2147483647" }, (await Navigation(reader, asynchronous)).PageLabels.Select(x => x.Text));
    }

    [Theory]
    [InlineData(PdfPageLabelStyle.UpperRoman)]
    [InlineData(PdfPageLabelStyle.UpperLetters)]
    public void HugeRepresentableLabelNumbersRefuseUnderTextBudgetWithoutReplacingLabels(PdfPageLabelStyle style)
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxNavigationTextBytes = 32 });
        builder.AddPage(new(120, 180));
        builder.SetPageLabels([new(0, PdfPageLabelStyle.Decimal)], Token);
        var error = Assert.Throws<PdfException>(() => builder.SetPageLabels([new(0, style, StartNumber: long.MaxValue)], Token));
        AssertError(error, "ResourceLimitExceeded", "PDF-080", "SetPageLabels", "MaxNavigationTextBytes");
        Assert.Equal("1", Assert.Single(builder.GetNavigation(Token).PageLabels).Text);
    }

    [Theory]
    [InlineData("/Names << /Dests 4 0 R >>", "<< /Names [(dup) [3 0 R /Fit] (dup) [3 0 R /Fit]] >>", "MalformedInput")]
    [InlineData("/Dests 4 0 R", "<< /bad [3 0 R /FitR 1 2 1 8] >>", "MalformedInput")]
    [InlineData("/Dests 4 0 R", "<< /bad [3 0 R /XYZ null null -1] >>", "MalformedInput")]
    [InlineData("/Dests 4 0 R", "<< /bad [1 0 R /Fit] >>", "MalformedInput")]
    [InlineData("/PageLabels 4 0 R", "<< /Nums [0 << /S /D /St 0 >>] >>", "MalformedInput")]
    [InlineData("/PageLabels 4 0 R", "<< /Nums [1 << /S /D >>] >>", "MalformedInput")]
    [InlineData("/PageLabels 4 0 R", "<< /Nums [0 << /S /D /St 9223372036854775808 >>] >>", "UnsupportedFeature")]
    public void NativeDestinationAndLabelRefusalsRetainPreciseOwningDiagnostics(string catalog, string value, string expectedCode)
    {
        using var input = new MemoryStream(Native(catalog, Ascii(value)));
        var error = Assert.Throws<PdfException>(() =>
        {
            using var reader = PdfDocument.Open(input, cancellationToken: Token);
            _ = reader.GetNavigation(Token);
        });
        Assert.Equal(expectedCode, error.Code); Assert.Equal("PDF-022", error.FeatureId); Assert.Null(error.LimitName);
        Assert.Contains(error.Operation, new[] { "Open", "GetNavigation" });
    }

    [Fact]
    public async Task AsyncMetadataAndNavigationInspectionAwaitReadsWithoutCallingSynchronousIo()
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(120, 180));
        builder.SetXmpMetadata(Packet("utf8"), Token);
        builder.SetNamedDestinations([new("Ω", new(0, PdfDestinationKind.Fit))], Token);
        using var input = new AwaitedReadStream(await Save(builder, true));
        await using var reader = await PdfDocument.OpenAsync(input, cancellationToken: Token);
        var afterOpen = input.AsyncReads;
        Assert.Equal(Packet("utf8"), await reader.GetXmpMetadataAsync(Token));
        Assert.True(input.AsyncReads > afterOpen);
        var afterMetadata = input.AsyncReads;
        Assert.Equal("Ω", Assert.Single((await reader.GetNavigationAsync(Token)).NamedDestinations).Name);
        Assert.True(input.AsyncReads > afterMetadata);
    }

    private sealed class AwaitedReadStream(byte[] bytes) : Stream
    {
        private readonly MemoryStream input = new(bytes, writable: false);
        internal int AsyncReads;
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => input.Length;
        public override long Position { get => input.Position; set => input.Position = value; }
        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Unexpected synchronous read.");
        public override int Read(Span<byte> buffer) => throw new InvalidOperationException("Unexpected synchronous read.");
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        { await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); AsyncReads++; return await input.ReadAsync(buffer, cancellationToken); }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override long Seek(long offset, SeekOrigin origin) => input.Seek(offset, origin);
        public override void Flush() => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) input.Dispose(); base.Dispose(disposing); }
    }

    private static PdfNamedDestination[] Destinations(int page) =>
    [
        new("XYZ-null", new(page, PdfDestinationKind.Xyz)),
        new("XYZ-zero", new(page, PdfDestinationKind.Xyz, Left: 0, Top: 180, Zoom: 0)),
        new("Fit", new(page, PdfDestinationKind.Fit)), new("FitH", new(page, PdfDestinationKind.FitH)),
        new("FitV", new(page, PdfDestinationKind.FitV, Left: 0)),
        new("FitR", new(page, PdfDestinationKind.FitR, 1, 2, 100, 160)),
        new("FitB", new(page, PdfDestinationKind.FitB)), new("FitBH", new(page, PdfDestinationKind.FitBH, Top: 175)),
        new("FitBV", new(page, PdfDestinationKind.FitBV))
    ];

    private static PdfNamedDestination Find(PdfNavigation navigation, string name) => Assert.Single(navigation.NamedDestinations, x => x.Name == name);
    private static void AssertDestinations(PdfNavigation navigation, int page)
    {
        foreach (var expected in Destinations(page)) Assert.Equal(expected.Destination, Find(navigation, expected.Name).Destination);
    }

    private static void AssertBookmarks(PdfNavigation navigation, int targetPage)
    {
        var group = Assert.Single(navigation.Bookmarks);
        Assert.Equal("Group Ω😀", group.Title); Assert.Null(group.Target); Assert.False(group.Expanded);
        Assert.True(group.Bold); Assert.True(group.Italic); Assert.Equal(new PdfBookmarkColor(.2, .4, .6), group.Color);
        Assert.Equal(3, group.Children.Count); Assert.Equal("", group.Children[0].Title);
        Assert.Equal(new PdfPageDestinationTarget(new(targetPage, PdfDestinationKind.Xyz, Zoom: 0)), group.Children[0].Target);
        Assert.Equal(new PdfNamedDestinationTarget("章Ω"), group.Children[1].Target);
        Assert.Equal(new PdfUriTarget("https://example.invalid/%CE%A9?q=1#part"), group.Children[2].Target);
    }

    private static byte[] Packet(string encoding, string property = "unknown-property")
    {
        var declaration = encoding == "utf8" ? "UTF-8" : "UTF-16";
        var xml = $"<?xml version='1.0' encoding='{declaration}'?>\r\n<?xpacket begin='\ufeff' id='AM-inert-packet'?>\n" +
            $"<x:xmpmeta xmlns:x='adobe:ns:meta/'><r:RDF xmlns:r='{Rdf}'>\n" +
            $"<!-- exact whitespace and unknown property -->\n<r:Description xmlns:u='urn:am:unknown' u:{property}='Ω😀'>" +
            "<u:value>  raw &amp; inert 日本語  </u:value></r:Description>\n</r:RDF></x:xmpmeta>\r\n<?xpacket end='w'?>  \n";
        Encoding codec = encoding switch { "utf16le" => new UnicodeEncoding(false, true), "utf16be" => new UnicodeEncoding(true, true), _ => new UTF8Encoding(false) };
        return codec.GetPreamble().Concat(codec.GetBytes(xml)).ToArray();
    }

    private static async Task<byte[]> Save(PdfDocumentBuilder builder, bool asynchronous)
    {
        using var output = new MemoryStream();
        if (asynchronous) await builder.SaveAsync(output, cancellationToken: Token);
        else builder.Save(output, cancellationToken: Token);
        return output.ToArray();
    }
    private static async Task<PdfDocument> Open(Stream input, bool asynchronous) => asynchronous
        ? await PdfDocument.OpenAsync(input, cancellationToken: Token) : PdfDocument.Open(input, cancellationToken: Token);
    private static async Task<byte[]?> Xmp(PdfDocument reader, bool asynchronous) => asynchronous
        ? await reader.GetXmpMetadataAsync(Token) : reader.GetXmpMetadata(Token);
    private static async Task<PdfNavigation> Navigation(PdfDocument reader, bool asynchronous) => asynchronous
        ? await reader.GetNavigationAsync(Token) : reader.GetNavigation(Token);
    private static void AssertError(PdfException error, string code, string feature, string operation, string? limit = null)
    { Assert.Equal(code, error.Code); Assert.Equal(feature, error.FeatureId); Assert.Equal(operation, error.Operation); Assert.Equal(limit, error.LimitName); }

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);
    private static string Hex(string text) => "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text)) + ">";

    // Original bounded PDF syntax: no production serializer participates in native-input expectations.
    private static byte[] Native(string catalogEntries, params byte[][] extraObjects)
    {
        var objects = new[]
        {
            Ascii($"<< /Type /Catalog /Pages 2 0 R {catalogEntries} >>"),
            Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 120 180] /Resources << >> >>")
        }.Concat(extraObjects).ToArray();
        using var output = new MemoryStream();
        void Write(string text) => output.Write(Ascii(text));
        Write("%PDF-1.7\n");
        var offsets = new long[objects.Length + 1];
        for (var i = 0; i < objects.Length; i++)
        { offsets[i + 1] = output.Position; Write($"{i + 1} 0 obj\n"); output.Write(objects[i]); Write("\nendobj\n"); }
        var xref = output.Position;
        Write($"xref\n0 {offsets.Length}\n0000000000 65535 f \n");
        for (var i = 1; i < offsets.Length; i++) Write(offsets[i].ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Length} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return output.ToArray();
    }
}
