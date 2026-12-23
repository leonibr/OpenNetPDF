using System.Globalization;
using System.IO.Compression;
using System.Text;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class R2AttachmentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static readonly byte[] Abc = [97, 98, 99];
    // A complete empty ZIP archive, copied as an inert embedded file rather than unpacked.
    private static readonly byte[] EmptyZip = [80, 75, 5, 6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeNamesRemainInertAndInventorySnapshotsSurviveSourceClosure(bool asynchronous)
    {
        IReadOnlyList<PdfAttachmentInfo> first;
        using (var input = new Input(Pdf(Abc, file: "/F <00FF80> /UF <FEFF002E002E002F8CC76599002E007400780074>"), asynchronous))
        {
            await using var document = await Open(input, asynchronous);
            first = await Inventory(document, asynchronous);
            var info = Assert.Single(first);
            Assert.Equal("key", info.Name);
            Assert.Equal("../資料.txt", info.DisplayName);
            Assert.Equal("../資料.txt", info.UnicodeFileName);
            Assert.Equal(new byte[] { 0, 255, 128 }, info.OriginalFileNameBytes);
            Assert.Equal(".._資料.txt", info.SuggestedFileName);
            Assert.Equal("Original description", info.Description);
            Assert.Equal("text/plain", info.MediaType);
            Assert.Equal("D:20240231-08'00", info.CreationDate);
            Assert.Equal("D:0000Z", info.ModificationDate);
            Assert.Equal(3L, info.DeclaredDecodedBytes);
            info.OriginalFileNameBytes![0] = 42;
            var second = Assert.Single(await Inventory(document, asynchronous));
            Assert.Equal(new byte[] { 0, 255, 128 }, second.OriginalFileNameBytes);
        }
        Assert.Equal("../資料.txt", Assert.Single(first).DisplayName);
        Assert.Equal(42, Assert.Single(first).OriginalFileNameBytes![0]);
    }

    [Theory]
    [InlineData(false, "<8081A0>", "•†€", "•†€")]
    [InlineData(true, "<8081A0>", "•†€", "•†€")]
    [InlineData(false, "(../CON.txt)", "../CON.txt", ".._CON.txt")]
    [InlineData(true, "(CON.txt)", "CON.txt", "_CON.txt")]
    public async Task FallbackFilenameUsesFixedPdfDocEncodingWithoutPathResolution(bool asynchronous, string name, string display, string suggestion)
    {
        using var input = new Input(Pdf(Abc, file: "/F " + name), asynchronous);
        await using var document = await Open(input, asynchronous);
        var info = Assert.Single(await Inventory(document, asynchronous));
        Assert.Null(info.UnicodeFileName);
        Assert.Equal(display, info.DisplayName);
        Assert.Equal(suggestion, info.SuggestedFileName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SameFilespecDecodedAliasesCoalesceButDistinctNamesRemainIndependent(bool asynchronous)
    {
        using var input = new Input(Pdf(Abc, names: "(key) 4 0 R <FEFF006B00650079> 4 0 R"), asynchronous);
        await using var document = await Open(input, asynchronous);
        Assert.Equal("key", Assert.Single(await Inventory(document, asynchronous)).Name);
        Assert.Equal(Abc, await Copy(document, "key", asynchronous));
        using var differentInput = new Input(Pdf(Abc, names: "(alias) 4 0 R (key) 4 0 R"), asynchronous);
        await using var different = await Open(differentInput, asynchronous);
        Assert.Equal(new[] { "alias", "key" }, (await Inventory(different, asynchronous)).Select(x => x.Name));
        Assert.Equal(Abc, await Copy(different, "alias", asynchronous));
        Assert.Equal(Abc, await Copy(different, "key", asynchronous));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task DuplicateRawKeysAndDistinctFilespecIdentityNeverUseFirstMatch(bool asynchronous, bool conflictingIdentity)
    {
        var names = conflictingIdentity ? "(key) 4 0 R <FEFF006B00650079> 6 0 R" : "(key) 4 0 R (key) 4 0 R";
        using var input = new Input(Pdf(Abc, names: names, extraObjects: [Ascii("<< /Type /Filespec /F (other.txt) /EF << /F 5 0 R >> >>")]), asynchronous);
        var error = await Assert.ThrowsAsync<PdfException>(() => Open(input, asynchronous));
        Diagnostic(error, conflictingIdentity ? "UnsupportedFeature" : "MalformedInput", "PDF-023", asynchronous ? "OpenAsync" : "Open");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AliasCoalescingDoesNotEvadeRawEntryCountQuota(bool asynchronous)
    {
        using var input = new Input(Pdf(Abc, names: "(key) 4 0 R <FEFF006B00650079> 4 0 R"), asynchronous);
        var error = await Assert.ThrowsAsync<PdfException>(() => Open(input, asynchronous, new() { LeaveOpen = true, MaxAttachments = 1 }));
        Diagnostic(error, "ResourceLimitExceeded", "PDF-080", asynchronous ? "OpenAsync" : "Open", "MaxAttachments");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EmptyNativeKeyIsAddressableAndExplicitImportPrefixCreatesAValidAuthoredKey(bool asynchronous)
    {
        using var input = new Input(Pdf(Abc, names: "() 4 0 R"), asynchronous);
        await using var source = await Open(input, asynchronous);
        Assert.Equal("", Assert.Single(await Inventory(source, asynchronous)).Name);
        Assert.Equal(Abc, await Copy(source, "", asynchronous));
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(100, 100));
        var report = await Import(builder, source, [""], new() { NamePrefix = "prefixed/" }, asynchronous);
        Assert.Equal(new PdfAttachmentNameRemap("", "prefixed/"), Assert.Single(report.Names));
        Assert.Equal(Abc, await Copy(builder, "prefixed/", asynchronous));
        builder.RemoveAttachment("prefixed/", Token); Assert.Empty(builder.GetAttachments(Token));
    }

    [Theory]
    [InlineData(false, "text")]
    [InlineData(true, "text")]
    [InlineData(false, "binary")]
    [InlineData(true, "binary")]
    [InlineData(false, "empty")]
    [InlineData(true, "empty")]
    [InlineData(false, "zip")]
    [InlineData(true, "zip")]
    [InlineData(false, "flate")]
    [InlineData(true, "flate")]
    public async Task ExplicitCopyReturnsExactFileBytesAndLeavesCallerStreamsOpen(bool asynchronous, string kind)
    {
        byte[] raw = kind switch
        {
            "text" => Encoding.UTF8.GetBytes("Independent attachment\n資料"),
            "binary" => [0, 1, 127, 128, 254, 255, 10, 13],
            "empty" => [], "zip" => EmptyZip, _ => Abc
        };
        var encoded = kind == "flate" ? Compress(raw) : raw;
        using var input = new Input(Pdf(encoded, parameters: "/Size " + raw.Length, filter: kind == "flate" ? "/Filter /FlateDecode" : ""), asynchronous);
        await using var document = await Open(input, asynchronous);
        using var output = new Output(asynchronous);
        var result = asynchronous ? await document.CopyAttachmentToAsync("key", output, Token) : document.CopyAttachmentTo("key", output, Token);
        Assert.Equal(raw.Length, result.BytesWritten);
        Assert.Equal(raw, output.Bytes);
        Assert.False(input.Disposed); Assert.False(output.Disposed);
        Assert.True(input.CanRead); Assert.True(output.CanWrite);
        if (asynchronous) { Assert.True(input.AsyncReads > 0); Assert.True(raw.Length == 0 || output.AsyncWrites > 0); }
    }

    [Theory]
    [InlineData(false, "/Size 2")]
    [InlineData(true, "/Size 4")]
    [InlineData(false, "/Size 3 /CheckSum <00000000000000000000000000000000>")]
    [InlineData(true, "/Size 3 /CheckSum <00000000000000000000000000000000>")]
    public async Task SizeAndProductChecksumMismatchFailAfterCopyWithoutClosingDestination(bool asynchronous, string parameters)
    {
        using var input = new Input(Pdf(Abc, parameters: parameters), asynchronous);
        await using var document = await Open(input, asynchronous);
        Assert.Single(await Inventory(document, asynchronous)); // Metadata is a declaration, not measured truth.
        using var output = new Output(asynchronous);
        var error = await Assert.ThrowsAsync<PdfException>(async () =>
        {
            if (asynchronous) await document.CopyAttachmentToAsync("key", output, Token);
            else document.CopyAttachmentTo("key", output, Token);
        });
        Diagnostic(error, "MalformedInput", "PDF-023", asynchronous ? "CopyAttachmentToAsync" : "CopyAttachmentTo");
        Assert.Equal(Abc, output.Bytes); Assert.False(output.Disposed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FixedKnownMd5DigestVerifiesProductPayloadOnly(bool asynchronous)
    {
        using var input = new Input(Pdf(Abc, parameters: "/Size 3 /CheckSum <900150983CD24FB0D6963F7D28E17F72>"), asynchronous);
        await using var document = await Open(input, asynchronous);
        Assert.Equal(Abc, await Copy(document, "key", asynchronous));
    }

    [Theory]
    [InlineData(false, "decoded")]
    [InlineData(true, "decoded")]
    [InlineData(false, "ratio")]
    [InlineData(true, "ratio")]
    [InlineData(false, "encoded")]
    [InlineData(true, "encoded")]
    public async Task DistinctPayloadLimitsKeepTheirActualOwningDiagnostic(bool asynchronous, string quota)
    {
        var raw = Enumerable.Repeat((byte)65, 4096).ToArray();
        var encoded = quota == "ratio" ? Compress(raw) : raw;
        var options = quota switch
        {
            "decoded" => new PdfOpenOptions { LeaveOpen = true, MaxAttachmentDecodedBytes = 4095 },
            "ratio" => new PdfOpenOptions { LeaveOpen = true, MaxAttachmentCompressionRatio = 2 },
            _ => new PdfOpenOptions { LeaveOpen = true, MaxAttachmentEncodedBytes = 4095 }
        };
        using var input = new Input(Pdf(encoded, parameters: "", filter: quota == "ratio" ? "/Filter /FlateDecode" : ""), asynchronous);
        if (quota == "encoded")
        {
            var encodedError = await Assert.ThrowsAsync<PdfException>(() => Open(input, asynchronous, options));
            Diagnostic(encodedError, "ResourceLimitExceeded", "PDF-080", asynchronous ? "OpenAsync" : "Open", "MaxAttachmentEncodedBytes");
            Assert.False(input.Disposed);
            return;
        }
        await using var document = await Open(input, asynchronous, options);
        var error = await Assert.ThrowsAsync<PdfException>(() => Copy(document, "key", asynchronous));
        var cap = quota == "decoded" ? "MaxAttachmentDecodedBytes" : quota == "ratio" ? "MaxAttachmentCompressionRatio" : "MaxAttachmentEncodedBytes";
        Diagnostic(error, "ResourceLimitExceeded", "PDF-080", asynchronous ? "CopyAttachmentToAsync" : "CopyAttachmentTo", cap);
        Assert.False(input.Disposed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UniquePayloadAggregateAndRepeatedDecodeLifetimeAreSeparateBounds(bool asynchronous)
    {
        using var input = new Input(TwoPayloads(), asynchronous);
        await using var document = await Open(input, asynchronous, new() { LeaveOpen = true, MaxAttachmentAggregateBytes = 5 });
        Assert.Equal(Abc, await Copy(document, "a", asynchronous));
        Assert.Equal(Abc, await Copy(document, "a", asynchronous)); // Unique high-water is still three.
        var aggregate = await Assert.ThrowsAsync<PdfException>(() => Copy(document, "b", asynchronous));
        Diagnostic(aggregate, "ResourceLimitExceeded", "PDF-080", asynchronous ? "CopyAttachmentToAsync" : "CopyAttachmentTo", "MaxAttachmentAggregateBytes");
        using var lifetimeInput = new Input(Pdf(Abc), asynchronous);
        await using var lifetime = await Open(lifetimeInput, asynchronous, new() { LeaveOpen = true, MaxLifetimeAttachmentDecodedBytes = 5 });
        Assert.Equal(Abc, await Copy(lifetime, "key", asynchronous));
        var repeated = await Assert.ThrowsAsync<PdfException>(() => Copy(lifetime, "key", asynchronous));
        Diagnostic(repeated, "ResourceLimitExceeded", "PDF-080", asynchronous ? "CopyAttachmentToAsync" : "CopyAttachmentTo", "MaxLifetimeAttachmentDecodedBytes");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EncodedAggregateCountsDistinctStreamsButSharedAliasesOnlyOnce(bool asynchronous)
    {
        var options = new PdfOpenOptions { LeaveOpen = true, MaxAttachmentAggregateEncodedBytes = 5 };
        using var sharedInput = new Input(Pdf(Abc, names: "(a) 4 0 R (b) 4 0 R"), asynchronous);
        await using var shared = await Open(sharedInput, asynchronous, options);
        Assert.Equal(2, (await Inventory(shared, asynchronous)).Count);
        using var separateInput = new Input(TwoPayloads(), asynchronous);
        var error = await Assert.ThrowsAsync<PdfException>(() => Open(separateInput, asynchronous, options));
        Diagnostic(error, "ResourceLimitExceeded", "PDF-080", asynchronous ? "OpenAsync" : "Open", "MaxAttachmentAggregateEncodedBytes");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LiveDocumentSourceFaultIsPropagatedAndDoesNotCloseCopyDestination(bool asynchronous)
    {
        var fault = new IOException("Controlled attachment backing source failure");
        using var input = new Input(Pdf(Abc), asynchronous) { Failure = fault };
        await using var document = await Open(input, asynchronous);
        input.FailReads = true;
        using var output = new Output(asynchronous);
        var error = await Assert.ThrowsAsync<IOException>(async () =>
        { if (asynchronous) await document.CopyAttachmentToAsync("key", output, Token); else document.CopyAttachmentTo("key", output, Token); });
        Assert.Same(fault, error); Assert.False(output.Disposed); Assert.False(input.Disposed);
        input.FailReads = false;
        Assert.Equal(Abc, await Copy(document, "key", asynchronous));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CopyFailuresAndCancellationPreserveCallerOwnershipAndPrimaryFault(bool asynchronous)
    {
        var raw = Enumerable.Range(0, 3000).Select(x => (byte)x).ToArray();
        using var input = new Input(Pdf(raw, parameters: ""), asynchronous);
        await using var document = await Open(input, asynchronous);
        var fault = new IOException("Controlled attachment destination failure");
        using var failed = new Output(asynchronous) { FailureAfter = 1024, Failure = fault };
        var actual = await Assert.ThrowsAsync<IOException>(async () =>
        { if (asynchronous) await document.CopyAttachmentToAsync("key", failed, Token); else document.CopyAttachmentTo("key", failed, Token); });
        Assert.Same(fault, actual); Assert.Equal(raw[..1024], failed.Bytes); Assert.False(failed.Disposed);
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var partial = new Output(asynchronous) { AfterWrite = () => canceled.Cancel() };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        { if (asynchronous) await document.CopyAttachmentToAsync("key", partial, canceled.Token); else document.CopyAttachmentTo("key", partial, canceled.Token); });
        Assert.Equal(raw[..1024], partial.Bytes); Assert.False(partial.Disposed);
        Assert.Equal(raw, await Copy(document, "key", asynchronous));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CopyRefusesBackingSourceReadOnlyDestinationsAndMissingNames(bool asynchronous)
    {
        using var input = new Input(Pdf(Abc), asynchronous);
        await using var document = await Open(input, asynchronous);
        await Assert.ThrowsAsync<ArgumentException>(async () =>
        { if (asynchronous) await document.CopyAttachmentToAsync("key", input, Token); else document.CopyAttachmentTo("key", input, Token); });
        using var readOnly = new MemoryStream([], false);
        await Assert.ThrowsAsync<ArgumentException>(async () =>
        { if (asynchronous) await document.CopyAttachmentToAsync("key", readOnly, Token); else document.CopyAttachmentTo("key", readOnly, Token); });
        await Assert.ThrowsAsync<ArgumentException>(() => Copy(document, "absent", asynchronous));
        Assert.Equal(Abc, await Copy(document, "key", asynchronous));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AddOwnsCurrentPositionBytesAndSupportsNonseekableInputsAndRepeatedSaves(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(100, 100));
        byte[] caller = [9, 8, 0, 1, 254, 255];
        using var source = new Input(caller, asynchronous) { Position = 2 };
        var info = await Add(builder, "資料", source, new() { FileName = "資料.bin", LeaveOpen = false }, asynchronous);
        Assert.True(source.Disposed);
        caller.AsSpan().Fill(42);
        Assert.Equal("資料.bin", info.DisplayName);
        Assert.Equal(Ascii("attachment.bin"), info.OriginalFileNameBytes);
        Assert.Equal(new byte[] { 0, 1, 254, 255 }, await Copy(builder, "資料", asynchronous));
        using var nonseekable = new NonseekableInput(Abc, asynchronous);
        await Add(builder, "second", nonseekable, new() { FileName = "same.bin" }, asynchronous);
        Assert.False(nonseekable.Disposed);
        var first = await Save(builder, asynchronous);
        Assert.Equal(first, await Save(builder, asynchronous));
        using var savedInput = new Input(first, asynchronous);
        await using var saved = await Open(savedInput, asynchronous);
        Assert.Equal(new[] { "second", "資料" }, (await Inventory(saved, asynchronous)).Select(x => x.Name));
        Assert.Equal(new byte[] { 0, 1, 254, 255 }, await Copy(saved, "資料", asynchronous));
        Assert.Equal(Abc, await Copy(saved, "second", asynchronous));
    }

    [Theory]
    [InlineData(false, "duplicate")]
    [InlineData(true, "duplicate")]
    [InlineData(false, "key-control")]
    [InlineData(true, "key-control")]
    [InlineData(false, "filename")]
    [InlineData(true, "filename")]
    [InlineData(false, "date")]
    [InlineData(true, "date")]
    [InlineData(false, "mime")]
    [InlineData(true, "mime")]
    public async Task InvalidAuthoringPublishesNothingAndDoesNotTakeInputOwnership(bool asynchronous, string invalid)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(100, 100));
        using var initial = new MemoryStream(Abc); builder.AddAttachment("keep", initial, new() { FileName = "keep.txt" }, Token);
        var before = await Save(builder, asynchronous);
        using var input = new Input(Abc, asynchronous);
        var options = new PdfAttachmentOptions
        {
            FileName = invalid == "filename" ? "../escape.txt" : "valid.txt", LeaveOpen = false,
            CreationDate = invalid == "date" ? "D:202413" : null,
            MediaType = invalid == "mime" ? "text/plain; charset=utf-8" : null
        };
        var name = invalid == "duplicate" ? "keep" : invalid == "key-control" ? "bad\u0085key" : "candidate";
        await Assert.ThrowsAnyAsync<ArgumentException>(() => Add(builder, name, input, options, asynchronous));
        Assert.False(input.Disposed); Assert.Equal(0, input.Position);
        Assert.Equal("keep", Assert.Single(builder.GetAttachments(Token)).Name);
        Assert.Equal(before, await Save(builder, asynchronous));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task FailedOrCanceledAddClosesOwnedInputAndKeepsExistingState(bool asynchronous, bool cancellation)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(100, 100));
        using var initial = new MemoryStream(Abc); builder.AddAttachment("keep", initial, new() { FileName = "keep.txt" }, Token);
        var before = await Save(builder, asynchronous);
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var fault = new IOException("Controlled attachment source failure");
        using var input = new Input(new byte[3000], asynchronous) { FailureAfter = 1024, Failure = fault,
            AfterRead = cancellation ? () => canceled.Cancel() : null };
        if (cancellation)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Add(builder, "candidate", input, new() { FileName = "x.bin", LeaveOpen = false }, asynchronous, canceled.Token));
        else
            Assert.Same(fault, await Assert.ThrowsAsync<IOException>(() => Add(builder, "candidate", input, new() { FileName = "x.bin", LeaveOpen = false }, asynchronous)));
        Assert.True(input.Disposed);
        Assert.Equal("keep", Assert.Single(builder.GetAttachments(Token)).Name);
        Assert.Equal(before, await Save(builder, asynchronous));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AuthoringQuotaFailureAndSaveOutputBoundKeepOwnedPayloadUsable(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxAttachmentAggregateBytes = 5 }); builder.AddPage(new(100, 100));
        using var one = new MemoryStream(Abc); builder.AddAttachment("keep", one, new() { FileName = "same.txt" }, Token);
        using var two = new Input(Abc, asynchronous);
        var error = await Assert.ThrowsAsync<PdfException>(() => Add(builder, "candidate", two, new() { FileName = "same.txt", LeaveOpen = false }, asynchronous));
        Diagnostic(error, "ResourceLimitExceeded", "PDF-080", asynchronous ? "AddAttachmentAsync" : "AddAttachment", "MaxAttachmentAggregateBytes");
        Assert.True(two.Disposed); Assert.Single(builder.GetAttachments(Token));
        using var output = new MemoryStream();
        var saveError = await Assert.ThrowsAsync<PdfException>(async () =>
        {
            var options = new PdfSaveOptions { LeaveOpen = true, MaxOutputBytes = 64 };
            if (asynchronous) await builder.SaveAsync(output, options, Token); else builder.Save(output, options, Token);
        });
        Diagnostic(saveError, "ResourceLimitExceeded", "PDF-080", asynchronous ? "SaveAsync" : "Save", "MaxOutputBytes");
        Assert.True(output.CanWrite); Assert.Equal(Abc, await Copy(builder, "keep", asynchronous));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TypedPortfolioAndRemovalPreserveSchemaSortAndContainerFallback(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(100, 100));
        using var a = new MemoryStream(Abc); builder.AddAttachment("a", a, new() { FileName = "a.txt" }, Token);
        using var b = new MemoryStream([]); builder.AddAttachment("b", b, new() { FileName = "b.txt" }, Token);
        var fields = new[]
        {
            new PdfPortfolioField("label", "Label", PdfPortfolioFieldKind.Text, -2, true, true),
            new PdfPortfolioField("date", "Date", PdfPortfolioFieldKind.Date),
            new PdfPortfolioField("number", "Number", PdfPortfolioFieldKind.Number),
            new PdfPortfolioField("file", "File", PdfPortfolioFieldKind.FileName),
            new PdfPortfolioField("description", "Description", PdfPortfolioFieldKind.Description),
            new PdfPortfolioField("modified", "Modified", PdfPortfolioFieldKind.ModificationDate),
            new PdfPortfolioField("created", "Created", PdfPortfolioFieldKind.CreationDate),
            new PdfPortfolioField("size", "Size", PdfPortfolioFieldKind.Size)
        };
        builder.SetPortfolio(new(PdfPortfolioView.Tiles, "a", fields, [new("number", false), new("label")],
            [new("a", [new("label", new PdfPortfolioTextValue("Original"), "prefix:"), new("date", new PdfPortfolioDateValue("D:20240231-08'00")), new("number", new PdfPortfolioNumberValue(12.50m))]),
             new("b", [new("label", null, "prefix only"), new("number", null)])]), Token);
        fields[0] = new("replaced", "Mutated caller array", PdfPortfolioFieldKind.Text);
        Assert.Equal("Label", Assert.Single(builder.GetPortfolio(Token)!.Fields, field => field.Key == "label").Title);
        Assert.DoesNotContain(builder.GetPortfolio(Token)!.Fields, field => field.Key == "replaced");
        var bytes = await Save(builder, asynchronous);
        using var input = new Input(bytes, asynchronous); await using var document = await Open(input, asynchronous);
        var portfolio = Assert.IsType<PdfPortfolio>(asynchronous ? await document.GetPortfolioAsync(Token) : document.GetPortfolio(Token));
        Assert.Equal(PdfPortfolioView.Tiles, portfolio.View); Assert.Equal("a", portfolio.InitialAttachmentName);
        Assert.Equal(8, portfolio.Fields.Count);
        var label = Assert.Single(portfolio.Fields, field => field.Key == "label");
        Assert.Equal("Label", label.Title); Assert.Equal(-2, label.Order); Assert.True(label.Visible); Assert.True(label.Editable);
        Assert.Equal(new[] { new PdfPortfolioSort("number", false), new PdfPortfolioSort("label") }, portfolio.Sort);
        var values = portfolio.Items.Single(x => x.AttachmentName == "a").Values;
        Assert.Equal("Original", Assert.IsType<PdfPortfolioTextValue>(values.Single(x => x.FieldKey == "label").Value).Value);
        Assert.Equal("prefix:", values.Single(x => x.FieldKey == "label").Prefix);
        Assert.Equal("D:20240231-08'00", Assert.IsType<PdfPortfolioDateValue>(values.Single(x => x.FieldKey == "date").Value).Value);
        Assert.Equal(12.50m, Assert.IsType<PdfPortfolioNumberValue>(values.Single(x => x.FieldKey == "number").Value).Value);
        var missing = portfolio.Items.Single(x => x.AttachmentName == "b").Values;
        Assert.Null(missing.Single(x => x.FieldKey == "label").Value); Assert.Equal("prefix only", missing.Single(x => x.FieldKey == "label").Prefix);
        Assert.Null(missing.Single(x => x.FieldKey == "number").Value); Assert.Null(missing.Single(x => x.FieldKey == "number").Prefix);
        builder.RemoveAttachment("a", Token);
        Assert.Null(builder.GetPortfolio(Token)!.InitialAttachmentName);
        Assert.Equal("b", Assert.Single(builder.GetPortfolio(Token)!.Items).AttachmentName);
        Assert.Equal("a", portfolio.InitialAttachmentName); // Detached earlier projection.
        builder.SetPortfolio(null, Token); Assert.Null(builder.GetPortfolio(Token));
        Assert.Equal("b", Assert.Single(builder.GetAttachments(Token)).Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task InvalidPortfolioTypesAndValueBudgetAreAtomic(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(new PdfBuildOptions { MaxPortfolioValues = 2 }); builder.AddPage(new(100, 100));
        using var source = new MemoryStream(Abc); builder.AddAttachment("key", source, new() { FileName = "a.txt" }, Token);
        var initial = new PdfPortfolio(PdfPortfolioView.Details, null, [new("text", "Text", PdfPortfolioFieldKind.Text)], [], []);
        builder.SetPortfolio(initial, Token); var before = await Save(builder, asynchronous);
        Assert.Throws<ArgumentException>(() => builder.SetPortfolio(new(PdfPortfolioView.Details, null, initial.Fields, [],
            [new("key", [new("text", new PdfPortfolioNumberValue(1))])]), Token));
        var error = Assert.Throws<PdfException>(() => builder.SetPortfolio(new(PdfPortfolioView.Details, null, initial.Fields, [],
            [new("key", [new("text", new PdfPortfolioTextValue("x"), "p")])]), Token));
        Diagnostic(error, "ResourceLimitExceeded", "PDF-080", "SetPortfolio", "MaxPortfolioValues");
        Assert.Equal(before, await Save(builder, asynchronous));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NativeCollectionProjectsTypedCiAndSortDefaultsWithoutReorderingInventory(bool asynchronous)
    {
        const string schema = "/Collection << /Type /Collection /View /D /D (absent) /Schema << "
            + "/title << /Type /CollectionField /Subtype /S /N (Title) >> "
            + "/date << /Subtype /D /N (Date) >> /number << /Subtype /N /N (Number) >> "
            + "/prefix << /Subtype /S /N (Prefix) >> /empty << /Subtype /N /N (Empty) >> >> "
            + "/Sort << /Type /CollectionSort /S [/number /title] /A [false] >> >>";
        const string filespec = "<< /Type /Filespec /F (payload.txt) /EF << /F 5 0 R >> /CI << /Type /CollectionItem "
            + "/title (Original title) /date << /Type /CollectionSubitem /D (D:2024+) >> "
            + "/number 12.5 /prefix << /P (prefix only) >> /empty << >> >> >>";
        using var input = new Input(Pdf(Abc, filespec: filespec, catalog: schema), asynchronous);
        await using var source = await Open(input, asynchronous);
        var portfolio = Assert.IsType<PdfPortfolio>(asynchronous ? await source.GetPortfolioAsync(Token) : source.GetPortfolio(Token));
        Assert.Null(portfolio.InitialAttachmentName); Assert.Equal(PdfPortfolioView.Details, portfolio.View);
        Assert.Equal(new[] { new PdfPortfolioSort("number", false), new PdfPortfolioSort("title") }, portfolio.Sort);
        var item = Assert.Single(portfolio.Items); Assert.Equal("key", item.AttachmentName);
        Assert.Equal("Original title", Assert.IsType<PdfPortfolioTextValue>(item.Values.Single(x => x.FieldKey == "title").Value).Value);
        Assert.Equal("D:2024+", Assert.IsType<PdfPortfolioDateValue>(item.Values.Single(x => x.FieldKey == "date").Value).Value);
        Assert.Equal(12.5m, Assert.IsType<PdfPortfolioNumberValue>(item.Values.Single(x => x.FieldKey == "number").Value).Value);
        Assert.Null(item.Values.Single(x => x.FieldKey == "prefix").Value); Assert.Equal("prefix only", item.Values.Single(x => x.FieldKey == "prefix").Prefix);
        Assert.Null(item.Values.Single(x => x.FieldKey == "empty").Value); Assert.Null(item.Values.Single(x => x.FieldKey == "empty").Prefix);
        Assert.Equal("key", Assert.Single(await Inventory(source, asynchronous)).Name);
        Assert.Equal(Abc, await Copy(source, "key", asynchronous));
    }

    [Theory]
    [InlineData(false, "unknown")]
    [InlineData(true, "unknown")]
    [InlineData(false, "derived")]
    [InlineData(true, "derived")]
    [InlineData(false, "mismatch")]
    [InlineData(true, "mismatch")]
    public async Task NativeCollectionDoesNotSilentlyDropUnsupportedOrMalformedCi(bool asynchronous, string variant)
    {
        string schema = variant == "unknown" ? "" : "/Schema << /field << /N (Field) /Subtype /" + (variant == "derived" ? "F" : "N") + " >> >>";
        const string file = "<< /Type /Filespec /F (payload.txt) /EF << /F 5 0 R >> /CI << /field (text) >> >>";
        using var input = new Input(Pdf(Abc, filespec: file, catalog: "/Collection << " + schema + " >>"), asynchronous);
        var error = await Assert.ThrowsAsync<PdfException>(() => Open(input, asynchronous));
        Diagnostic(error, variant == "mismatch" ? "MalformedInput" : "UnsupportedFeature", "PDF-023", asynchronous ? "OpenAsync" : "Open");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ExplicitNativeImportPreservesMetadataAndPayloadAfterSourceClosure(bool asynchronous)
    {
        using var builder = PdfDocumentBuilder.Create(); builder.AddPage(new(100, 100));
        PdfAttachmentImportReport report;
        using (var input = new Input(Pdf(Compress(Abc), filter: "/Filter /FlateDecode"), asynchronous))
        {
            await using var source = await Open(input, asynchronous);
            report = await Import(builder, source, ["key"], new() { NamePrefix = "packet/" }, asynchronous);
            Assert.False(report.PortfolioImported);
            Assert.Equal(new PdfAttachmentNameRemap("key", "packet/key"), Assert.Single(report.Names));
            var before = await Save(builder, asynchronous);
            await Assert.ThrowsAsync<ArgumentException>(() => Import(builder, source, ["key"], new() { NamePrefix = "packet/" }, asynchronous));
            Assert.Equal(before, await Save(builder, asynchronous));
            await Import(builder, source, ["key"], new() { NamePrefix = "second/" }, asynchronous);
        }
        Assert.Equal(Abc, await Copy(builder, "packet/key", asynchronous));
        builder.RemoveAttachment("second/key", Token);
        var saved = await Save(builder, asynchronous); Assert.Equal(saved, await Save(builder, asynchronous));
        using var reopenedInput = new Input(saved, asynchronous); await using var reopened = await Open(reopenedInput, asynchronous);
        var info = Assert.Single(await Inventory(reopened, asynchronous));
        Assert.Equal("packet/key", info.Name); Assert.Equal("Original description", info.Description);
        Assert.Equal("D:20240231-08'00", info.CreationDate); Assert.Equal(Ascii("payload.txt"), info.OriginalFileNameBytes);
        Assert.Equal(Abc, await Copy(reopened, "packet/key", asynchronous));
        Assert.Equal("packet/key", Assert.Single(report.Names).DestinationName);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task PortfolioImportRequiresExplicitWholeMembershipAndNamespace(bool asynchronous)
    {
        using var sourceBuilder = PdfDocumentBuilder.Create(); sourceBuilder.AddPage(new(100, 100));
        foreach (string key in new[] { "a", "b" })
        { using var payload = new MemoryStream(Abc); sourceBuilder.AddAttachment(key, payload, new() { FileName = key + ".txt" }, Token); }
        sourceBuilder.SetPortfolio(new(PdfPortfolioView.Hidden, "a", [new("label", "Label", PdfPortfolioFieldKind.Text)], [new("label", false)],
            [new("a", [new("label", new PdfPortfolioTextValue("A"))])]), Token);
        using var input = new Input(await Save(sourceBuilder, asynchronous), asynchronous); await using var source = await Open(input, asynchronous);
        using var destination = PdfDocumentBuilder.Create(); destination.AddPage(new(100, 100));
        var before = await Save(destination, asynchronous);
        await Assert.ThrowsAsync<ArgumentException>(() => Import(destination, source, ["a"], new() { NamePrefix = "p/", IncludePortfolio = true }, asynchronous));
        Assert.Equal(before, await Save(destination, asynchronous));
        var report = await Import(destination, source, ["a", "b"], new() { NamePrefix = "p/", IncludePortfolio = true }, asynchronous);
        Assert.True(report.PortfolioImported); Assert.Equal(2, report.Names.Count);
        var portfolio = destination.GetPortfolio(Token)!;
        Assert.Equal("p/a", portfolio.InitialAttachmentName); Assert.Equal(PdfPortfolioView.Hidden, portfolio.View);
        Assert.Equal("p/a", Assert.Single(portfolio.Items).AttachmentName);
        Assert.Equal("A", Assert.IsType<PdfPortfolioTextValue>(Assert.Single(Assert.Single(portfolio.Items).Values).Value).Value);
        using var ordinary = PdfDocumentBuilder.Create();
        if (asynchronous) await ordinary.ImportPagesAsync(source, [0], cancellationToken: Token); else ordinary.ImportPages(source, [0], cancellationToken: Token);
        Assert.Empty(ordinary.GetAttachments(Token)); Assert.Null(ordinary.GetPortfolio(Token));
        await Import(ordinary, source, ["a"], new() { NamePrefix = "files/" }, asynchronous);
        Assert.Null(ordinary.GetPortfolio(Token)); Assert.Equal("files/a", Assert.Single(ordinary.GetAttachments(Token)).Name);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ImportMinimumSourceCapsCancellationAndInvalidPrefixCannotPublishCandidates(bool asynchronous)
    {
        using var input = new Input(Pdf(Abc), asynchronous);
        await using var source = await Open(input, asynchronous, new() { LeaveOpen = true, MaxAttachments = 1 });
        using var destination = PdfDocumentBuilder.Create(); destination.AddPage(new(100, 100));
        using var keep = new MemoryStream(Abc); destination.AddAttachment("keep", keep, new() { FileName = "keep.txt" }, Token);
        var before = await Save(destination, asynchronous);
        var cap = await Assert.ThrowsAsync<PdfException>(() => Import(destination, source, ["key"], new() { NamePrefix = "p/" }, asynchronous));
        Diagnostic(cap, "ResourceLimitExceeded", "PDF-080", asynchronous ? "ImportAttachmentsAsync" : "ImportAttachments", "MaxAttachments");
        Assert.Equal(before, await Save(destination, asynchronous));
        await Assert.ThrowsAsync<ArgumentException>(() => Import(destination, source, ["key"], new() { NamePrefix = "bad\u0001" }, asynchronous));
        using var canceled = CancellationTokenSource.CreateLinkedTokenSource(Token); canceled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
        {
            if (asynchronous) await destination.ImportAttachmentsAsync(source, ["key"], new() { NamePrefix = "cancel/" }, canceled.Token);
            else destination.ImportAttachments(source, ["key"], new() { NamePrefix = "cancel/" }, canceled.Token);
        });
        Assert.Equal(before, await Save(destination, asynchronous));
    }

    [Theory]
    [InlineData(false, "af")]
    [InlineData(true, "af")]
    [InlineData(false, "external")]
    [InlineData(true, "external")]
    [InlineData(false, "legacy")]
    [InlineData(true, "legacy")]
    public async Task HeldAttachmentVariantsRefuseSemanticInventoryWithoutExtraction(bool asynchronous, string variant)
    {
        var file = variant switch
        {
            "af" => "<< /Type /Filespec /F (a.txt) /EF << /F 5 0 R >> /AFRelationship /Data >>",
            "legacy" => "<< /Type /Filespec /F (a.txt) /EF << /F 5 0 R >> /RF << >> >>",
            _ => "<< /Type /Filespec /F (https://example.invalid/never-read) >>"
        };
        using var input = new Input(Pdf(Abc, filespec: file), asynchronous);
        var error = await Assert.ThrowsAsync<PdfException>(() => Open(input, asynchronous));
        Diagnostic(error, "UnsupportedFeature", "PDF-023", asynchronous ? "OpenAsync" : "Open");
        Assert.False(input.Disposed);
    }

    private static void Diagnostic(PdfException error, string code, string feature, string operation, string? cap = null)
    { Assert.Equal(code, error.Code); Assert.Equal(feature, error.FeatureId); Assert.Equal(operation, error.Operation); Assert.Equal(cap, error.LimitName); }

    private static Task<PdfDocument> Open(Stream input, bool asynchronous, PdfOpenOptions? options = null)
        => asynchronous ? PdfDocument.OpenAsync(input, options ?? new() { LeaveOpen = true }, Token)
            : Task.FromResult(PdfDocument.Open(input, options ?? new() { LeaveOpen = true }, Token));
    private static Task<IReadOnlyList<PdfAttachmentInfo>> Inventory(PdfDocument document, bool asynchronous)
        => asynchronous ? document.GetAttachmentsAsync(Token) : Task.FromResult(document.GetAttachments(Token));
    private static Task<PdfAttachmentInfo> Add(PdfDocumentBuilder builder, string key, Stream input, PdfAttachmentOptions options, bool asynchronous, CancellationToken? token = null)
        => asynchronous ? builder.AddAttachmentAsync(key, input, options, token ?? Token) : Task.FromResult(builder.AddAttachment(key, input, options, token ?? Token));
    private static Task<PdfAttachmentImportReport> Import(PdfDocumentBuilder builder, PdfDocument source, string[] names, PdfAttachmentImportOptions options, bool asynchronous)
        => asynchronous ? builder.ImportAttachmentsAsync(source, names, options, Token) : Task.FromResult(builder.ImportAttachments(source, names, options, Token));
    private static async Task<byte[]> Copy(PdfDocument document, string key, bool asynchronous)
    { using var output = new Output(asynchronous); var result = asynchronous ? await document.CopyAttachmentToAsync(key, output, Token) : document.CopyAttachmentTo(key, output, Token); Assert.Equal(output.Bytes.Length, result.BytesWritten); return output.Bytes; }
    private static async Task<byte[]> Copy(PdfDocumentBuilder builder, string key, bool asynchronous)
    { using var output = new Output(asynchronous); var result = asynchronous ? await builder.CopyAttachmentToAsync(key, output, Token) : builder.CopyAttachmentTo(key, output, Token); Assert.Equal(output.Bytes.Length, result.BytesWritten); return output.Bytes; }
    private static async Task<byte[]> Save(PdfDocumentBuilder builder, bool asynchronous)
    { using var output = new MemoryStream(); if (asynchronous) await builder.SaveAsync(output, new() { LeaveOpen = true }, Token); else builder.Save(output, new() { LeaveOpen = true }, Token); return output.ToArray(); }
    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);
    private static byte[] Compress(byte[] raw)
    { using var output = new MemoryStream(); using (var zlib = new ZLibStream(output, CompressionLevel.SmallestSize, true)) zlib.Write(raw); return output.ToArray(); }
    private static byte[] Pdf(byte[] payload, string names = "(key) 4 0 R", string file = "/F (payload.txt)", string parameters = "/Size 3", string filter = "", string? filespec = null, byte[][]? extraObjects = null, string catalog = "")
    {
        var objects = new List<byte[]>
        {
            Ascii("<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [" + names + "] >> >> " + catalog + " >>"),
            Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
            Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> >>"),
            Ascii(filespec ?? "<< /Type /Filespec " + file + " /Desc (Original description) /EF << /F 5 0 R >> >>"),
            Embedded(payload, parameters, filter)
        };
        if (extraObjects is not null) objects.AddRange(extraObjects);
        return Objects(objects);
    }
    private static byte[] TwoPayloads() => Objects([
        Ascii("<< /Type /Catalog /Pages 2 0 R /Names << /EmbeddedFiles << /Names [(a) 4 0 R (b) 6 0 R] >> >> >>"),
        Ascii("<< /Type /Pages /Kids [3 0 R] /Count 1 >>"),
        Ascii("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << >> >>"),
        Ascii("<< /Type /Filespec /F (a.txt) /EF << /F 5 0 R >> >>"), Embedded(Abc, "/Size 3", ""),
        Ascii("<< /Type /Filespec /F (b.txt) /EF << /F 7 0 R >> >>"), Embedded(Abc, "/Size 3", "")]);
    private static byte[] Embedded(byte[] payload, string parameters, string filter)
    {
        using var output = new MemoryStream(); output.Write(Ascii("<< /Type /EmbeddedFile /Subtype /text#2Fplain /Length " + payload.Length.ToString(CultureInfo.InvariantCulture)
            + " " + filter + " /Params << " + parameters + " /CreationDate (D:20240231-08'00) /ModDate (D:0000Z) >> >>\nstream\n"));
        output.Write(payload); output.Write(Ascii("\nendstream")); return output.ToArray();
    }
    private static byte[] Objects(IReadOnlyList<byte[]> objects)
    {
        using var pdf = new MemoryStream(); void Write(string text) => pdf.Write(Ascii(text));
        Write("%PDF-1.7\n"); var offsets = new long[objects.Count + 1];
        for (int i = 0; i < objects.Count; i++)
        { offsets[i + 1] = pdf.Position; Write($"{i + 1} 0 obj\n"); pdf.Write(objects[i]); Write("\nendobj\n"); }
        var xref = pdf.Position; Write($"xref\n0 {offsets.Length}\n0000000000 65535 f \n");
        foreach (var offset in offsets.Skip(1)) Write(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
        Write($"trailer\n<< /Size {offsets.Length} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n"); return pdf.ToArray();
    }

    private class Input(byte[] bytes, bool asynchronous) : MemoryStream(bytes, writable: true)
    {
        public bool Disposed { get; private set; }
        public int AsyncReads { get; private set; }
        public long FailureAfter { get; init; } = long.MaxValue;
        public IOException? Failure { get; init; }
        public bool FailReads { get; set; }
        public Action? AfterRead { get; init; }
        public override int Read(byte[] buffer, int offset, int count)
        { if (asynchronous) throw new InvalidOperationException("Synchronous attachment source read on async path"); return ReadCore(buffer.AsSpan(offset, count)); }
        public override int Read(Span<byte> buffer)
        { if (asynchronous) throw new InvalidOperationException("Synchronous attachment source read on async path"); return ReadCore(buffer); }
        public override int ReadByte()
        {
            if (asynchronous) throw new InvalidOperationException("Synchronous attachment source read on async path");
            if ((FailReads || Position >= FailureAfter) && Failure is not null) throw Failure;
            var value = base.ReadByte(); AfterRead?.Invoke(); return value;
        }
        private int ReadCore(Span<byte> buffer)
        {
            if ((FailReads || Position >= FailureAfter) && Failure is not null) throw Failure;
            int count = (int)Math.Min(buffer.Length, Length - Position);
            for (int i = 0; i < count; i++) buffer[i] = (byte)base.ReadByte();
            AfterRead?.Invoke(); return count;
        }
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        { await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); AsyncReads++; return ReadCore(buffer.Span); }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        protected override void Dispose(bool disposing) { Disposed = true; base.Dispose(disposing); }
    }
    private sealed class NonseekableInput(byte[] bytes, bool asynchronous) : Input(bytes, asynchronous)
    {
        public override bool CanSeek => false;
        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }
    private sealed class Output(bool asynchronous) : Stream
    {
        private readonly MemoryStream bytes = new();
        public byte[] Bytes => bytes.ToArray();
        public bool Disposed { get; private set; }
        public int AsyncWrites { get; private set; }
        public long FailureAfter { get; init; } = long.MaxValue;
        public IOException? Failure { get; init; }
        public Action? AfterWrite { get; init; }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => !Disposed;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Write(byte[] buffer, int offset, int count)
        { if (asynchronous) throw new InvalidOperationException("Synchronous attachment destination write on async path"); WriteCore(buffer.AsSpan(offset, count)); }
        public override void Write(ReadOnlySpan<byte> buffer)
        { if (asynchronous) throw new InvalidOperationException("Synchronous attachment destination write on async path"); WriteCore(buffer); }
        private void WriteCore(ReadOnlySpan<byte> buffer)
        { if (bytes.Length >= FailureAfter && Failure is not null) throw Failure; bytes.Write(buffer); AfterWrite?.Invoke(); }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        { await Task.Yield(); cancellationToken.ThrowIfCancellationRequested(); AsyncWrites++; WriteCore(buffer.Span); }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { Disposed = true; if (disposing) bytes.Dispose(); base.Dispose(disposing); }
    }
}
