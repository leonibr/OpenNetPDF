using System.Globalization;
using System.Text;
using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class R2FormDataExportTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static IEnumerable<object[]> ExportModes()
    {
        foreach (var format in new[] { PdfFormDataFormat.Fdf, PdfFormDataFormat.Xfdf })
        foreach (var builder in new[] { false, true })
        foreach (var asynchronous in new[] { false, true })
            yield return [format, builder, asynchronous];
    }

    [Theory]
    [MemberData(nameof(ExportModes))]
    public async Task ExactCanonicalWirePreservesUnicodeAndEscapesSyntax(PdfFormDataFormat format, bool builder, bool asynchronous)
    {
        var input = new NativeForm();
        input.Field("/FT /Tx /T " + Text("n&\"<>") + " /V " + Text("Ω😀\r\n<&>\"") + " /DV (Never export this default)");
        await using var owner = await Owner.Open(input.Finish(), builder, asynchronous);
        using var output = new Output(asynchronous);
        var result = await owner.Export(output, format, null, asynchronous);
        var expected = Encoding.UTF8.GetBytes(format == PdfFormDataFormat.Fdf
            ? "%FDF-1.2\n1 0 obj\n<< /FDF << /Fields [\n<< /T <FEFF006E00260022003C003E> /V <FEFF03A9D83DDE00000D000A003C0026003E0022> >>\n] >> >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"
            : "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<xfdf xmlns=\"http://ns.adobe.com/xfdf/\" xml:space=\"preserve\"><fields><field name=\"n&amp;&quot;&lt;&gt;\"><value>Ω😀&#xD;\n&lt;&amp;&gt;\"</value></field></fields></xfdf>\n");
        Assert.Equal(expected, output.Bytes);
        Assert.Equal(expected.LongLength, result.BytesWritten);
        Assert.Equal(new[] { "n&\"<>" }, result.WrittenFieldNames);
        Assert.Empty(result.NameOnlyFieldNames); Assert.Empty(result.OmittedFields);
        Assert.Equal(asynchronous ? 0 : 1, output.SyncFlushes);
        Assert.Equal(asynchronous ? 1 : 0, output.AsyncFlushes);
        Assert.False(output.Closed);

        using var again = new Output(!asynchronous);
        var repeated = await owner.Export(again, format, new() { MaxOutputBytes = expected.LongLength }, !asynchronous);
        Assert.Equal(expected, again.Bytes); Assert.Equal(result.BytesWritten, repeated.BytesWritten);
        using var tooSmall = new Output(asynchronous);
        var failure = await Assert.ThrowsAsync<PdfException>(() => owner.Export(tooSmall, format,
            new() { MaxOutputBytes = expected.LongLength - 1 }, asynchronous));
        Limit(failure, "MaxOutputBytes", asynchronous); Assert.Empty(tooSmall.Bytes); Assert.Equal(0, tooSmall.Writes);
    }

    [Theory]
    [MemberData(nameof(ExportModes))]
    public async Task CurrentLogicalValuesAndDomainsDetermineInclusionRatherThanVisualMetadata(PdfFormDataFormat format, bool builder, bool asynchronous)
    {
        await using var owner = await Owner.Open(AllKinds(), builder, asynchronous);
        using var output = new Output(asynchronous);
        var result = await owner.Export(output, format, null, asynchronous);
        Assert.Equal(new[] { "group.inherited", "shared", "widgetless", "empty", "readonly", "hidden", "file", "check", "radio", "combo", "editable", "list", "clear-list" }, result.WrittenFieldNames);
        Assert.Equal(new[] { "widgetless", "clear-list" }, result.NameOnlyFieldNames);
        Assert.Equal(new[] { "password", "noexport", "push-noexport", "push", "unsigned" }, result.OmittedFields.Select(x => x.FullName));
        Assert.Equal(new[] { PdfFormDataOmissionReason.Password, PdfFormDataOmissionReason.NoExport, PdfFormDataOmissionReason.NoExport,
            PdfFormDataOmissionReason.NoValueFieldType, PdfFormDataOmissionReason.NoValueFieldType }, result.OmittedFields.Select(x => x.Reason));
        Assert.Equal(output.Bytes.LongLength, result.BytesWritten);
        var wire = Encoding.UTF8.GetString(output.Bytes);
        if (format == PdfFormDataFormat.Fdf)
        {
            Assert.Contains("<< /T <FEFF00670072006F00750070> /Kids [\n<< /T <FEFF0069006E0068006500720069007400650064> /V <FEFF0049006E0068006500720069007400650064002003A9> >>\n] >>\n", wire, StringComparison.Ordinal);
            Assert.Contains("<< /T <FEFF007300680061007200650064> /V <FEFF005300680061007200650064> >>", wire, StringComparison.Ordinal);
            Assert.Contains("<< /T <FEFF007700690064006700650074006C006500730073>>", wire, StringComparison.Ordinal);
            Assert.Contains("<< /T <FEFF0065006D007000740079> /V <FEFF> >>", wire, StringComparison.Ordinal);
            Assert.Contains("<< /T <FEFF0063006800650063006B> /V /Yes#2F#20#23 >>", wire, StringComparison.Ordinal);
            Assert.Contains("<< /T <FEFF0072006100640069006F> /V /1 >>", wire, StringComparison.Ordinal);
            Assert.Contains("<< /T <FEFF0063006F006D0062006F> /V <FEFF0042006500740061>  /Opt [<FEFF0041006C007000680061> <FEFF0042006500740061> <FEFF00470061006D006D0061> ]>>", wire, StringComparison.Ordinal);
            Assert.Contains(" /V [<FEFF0041006C007000680061> <FEFF00470061006D006D0061> ] /Opt [<FEFF0041006C007000680061> <FEFF0042006500740061> <FEFF00470061006D006D0061> ]", wire, StringComparison.Ordinal);
            Assert.DoesNotContain("/DV", wire, StringComparison.Ordinal); Assert.DoesNotContain("/AP", wire, StringComparison.Ordinal);
            foreach (var forbidden in new[] { "synthetic-secret", "Do not export", "id-a", "id-b", "radio-export-1", "Reset ancestor" })
                Assert.DoesNotContain(Text(forbidden), wire, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("<field name=\"group\"><field name=\"inherited\"><value>Inherited Ω</value></field></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"shared\"><value>Shared</value></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"widgetless\"></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"empty\"><value></value></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"readonly\"><value>Read only</value></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"hidden\"><value>Hidden</value></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"file\"><value>C:\\private\\never-open.txt</value></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"check\"><value>Yes/ #</value></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"radio\"><value>1</value></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"combo\"><value>Beta</value></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"editable\"><value>Outside options</value></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"list\"><value>Alpha</value><value>Gamma</value></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"clear-list\"></field>", wire, StringComparison.Ordinal);
            foreach (var forbidden in new[] { "synthetic-secret", "Do not export", "id-a", "id-b", "radio-export", "Reset" })
                Assert.DoesNotContain(forbidden, wire, StringComparison.Ordinal);
        }
        // Reports contain names/reasons only and remain detached after both owner kinds close.
        Assert.Throws<NotSupportedException>(() => ((IList<string>)result.WrittenFieldNames)[0] = "changed");
        Assert.Throws<NotSupportedException>(() => ((IList<string>)result.NameOnlyFieldNames).Clear());
        Assert.Throws<NotSupportedException>(() => ((IList<PdfFormDataOmission>)result.OmittedFields).Clear());
        await owner.DisposeAsync();
        Assert.Equal("group.inherited", result.WrittenFieldNames[0]); Assert.Equal("password", result.OmittedFields[0].FullName);
    }

    [Theory]
    [MemberData(nameof(ExportModes))]
    public async Task SelectionUsesExactTerminalNamesButRetainsSourceOrderAndFrozenSelectors(PdfFormDataFormat format, bool builder, bool asynchronous)
    {
        await using var owner = await Owner.Open(AllKinds(), builder, asynchronous);
        string[] selected = ["empty", "password", "group.inherited"];
        using var output = new Output(asynchronous) { BeforeWrite = () => selected[0] = "unknown-after-preflight" };
        var result = await owner.Export(output, format, new() { FieldNames = selected }, asynchronous);
        Assert.Equal(new[] { "group.inherited", "empty" }, result.WrittenFieldNames);
        Assert.Empty(result.NameOnlyFieldNames);
        Assert.Equal(PdfFormDataOmissionReason.Password, Assert.Single(result.OmittedFields).Reason);
        foreach (var selection in new[] { new[] { "group" }, new[] { "EMPTY" }, new[] { "empty", "empty" }, new[] { "empty", "missing" } })
        {
            using var refused = new Output(asynchronous);
            var error = await Assert.ThrowsAsync<ArgumentException>(() => owner.Export(refused, format, new() { FieldNames = selection }, asynchronous));
            Assert.Equal("options", error.ParamName); Assert.Empty(refused.Bytes); Assert.Equal(0, refused.Writes);
        }
        using var none = new Output(asynchronous);
        var empty = await owner.Export(none, format, new() { FieldNames = [] }, asynchronous);
        Assert.Empty(empty.WrittenFieldNames); Assert.Empty(empty.NameOnlyFieldNames); Assert.Empty(empty.OmittedFields);
        Assert.Equal(Encoding.UTF8.GetBytes(EmptyWire(format)), none.Bytes);
    }

    [Theory]
    [MemberData(nameof(ExportModes))]
    public async Task AbsentAndPresentEmptyFormsProduceTheSameValidEmptyInterchange(PdfFormDataFormat format, bool builder, bool asynchronous)
    {
        foreach (bool present in new[] { false, true })
        {
            await using var owner = await Owner.Open(new NativeForm().Finish(present), builder, asynchronous);
            using var output = new Output(asynchronous);
            var result = await owner.Export(output, format, null, asynchronous);
            Assert.Equal(Encoding.UTF8.GetBytes(EmptyWire(format)), output.Bytes);
            Assert.Empty(result.WrittenFieldNames); Assert.Empty(result.NameOnlyFieldNames); Assert.Empty(result.OmittedFields);
            Assert.Equal(output.Bytes.LongLength, result.BytesWritten);
        }
    }

    [Theory]
    [MemberData(nameof(ExportModes))]
    public async Task RichValuePreservesPlainProjectionAndAdmittedBodyWithoutExportingDefaultStyle(PdfFormDataFormat format, bool builder, bool asynchronous)
    {
        const string rich = "<body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0\" xfa:contentType=\"text/html\" xfa:APIVersion=\"AM:1.0\" xfa:spec=\"XFA 2.4\"><p><b>Rich</b></p></body>";
        var input = new NativeForm();
        input.Field("/FT /Tx /Ff 33554432 /T (rich) /V (Rich) /RV " + Text(rich) + " /DS (font-size:12pt)");
        await using var owner = await Owner.Open(input.Finish(), builder, asynchronous);
        using var output = new Output(asynchronous);
        var result = await owner.Export(output, format, null, asynchronous);
        Assert.Equal(new[] { "rich" }, result.WrittenFieldNames); Assert.Empty(result.NameOnlyFieldNames);
        string wire = Encoding.UTF8.GetString(output.Bytes);
        if (format == PdfFormDataFormat.Fdf)
        {
            Assert.StartsWith("%FDF-1.2\n1 0 obj\n<< /Version /1.5 /FDF", wire, StringComparison.Ordinal);
            Assert.Contains(" /V <FEFF0052006900630068>  /RV " + Text(rich), wire, StringComparison.Ordinal);
            Assert.DoesNotContain("/DS", wire, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("<field name=\"rich\"><value>Rich</value><value-richtext>" + rich + "</value-richtext></field>", wire, StringComparison.Ordinal);
            Assert.DoesNotContain("font-size", wire, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(ExportModes))]
    public async Task AmbiguousDisplayAndButtonIdentityRefuseBeforeAnyOutput(PdfFormDataFormat format, bool builder, bool asynchronous)
    {
        foreach (var variant in new[] { "combo", "list", "radio", "state-mismatch", "rich-mismatch", "unnamed" })
        {
            var input = new NativeForm();
            if (variant == "combo") input.Field("/FT /Ch /Ff 131072 /T (ambiguous) /Opt [[(one) (Same)] [(two) (Same)]] /V (Same)");
            else if (variant == "list") input.Field("/FT /Ch /T (ambiguous) /Opt [(Same) (Same)] /V (Same) /I [0]");
            else if (variant == "rich-mismatch")
                input.Field("/FT /Tx /Ff 33554432 /T (ambiguous) /V (Wrong) /DS (font-size:12pt) /RV " + Text("<body xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:xfa=\"http://www.xfa.org/schema/xfa-data/1.0\" xfa:contentType=\"text/html\" xfa:APIVersion=\"AM:1.0\" xfa:spec=\"XFA 2.4\"><p>Right</p></body>"));
            else if (variant == "unnamed") input.Field("/FT /Tx /V (No invented identity)");
            else
            {
                var parent = input.Add("");
                var a = input.Widget($"/Parent {parent} 0 R /AS /Yes /AP << /N << /Off 6 0 R /Yes 6 0 R >> >>");
                var b = input.Widget($"/Parent {parent} 0 R /AS /{(variant == "state-mismatch" ? "Off" : "Yes")} /AP << /N << /Off 6 0 R /Yes 6 0 R >> >>");
                input.Replace(parent, $"<< /FT /Btn /Ff 32768 /T (ambiguous) /V /Yes /Kids [{a} 0 R {b} 0 R] >>"); input.Root(parent);
            }
            await using var owner = await Owner.Open(input.Finish(), builder, asynchronous);
            using var output = new Output(asynchronous);
            var error = await Assert.ThrowsAsync<PdfException>(() => owner.Export(output, format, null, asynchronous));
            Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-042", error.FeatureId);
            Assert.Equal(asynchronous ? "ExportFormDataAsync" : "ExportFormData", error.Operation);
            Assert.Empty(output.Bytes); Assert.Equal(0, output.Writes);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task XmlIllegalTextRemainsFdfRepresentableButXfdfFailsWithoutReplacement(bool asynchronous)
    {
        var input = new NativeForm(); input.Field("/FT /Tx /T (control) /V <FEFF004100010042>");
        await using var owner = await Owner.Open(input.Finish(), false, asynchronous);
        using var fdf = new Output(asynchronous);
        await owner.Export(fdf, PdfFormDataFormat.Fdf, null, asynchronous);
        Assert.Contains(" /V <FEFF004100010042> ", Encoding.ASCII.GetString(fdf.Bytes), StringComparison.Ordinal);
        using var xfdf = new Output(asynchronous);
        var error = await Assert.ThrowsAsync<PdfException>(() => owner.Export(xfdf, PdfFormDataFormat.Xfdf, null, asynchronous));
        Assert.Equal("UnsupportedFeature", error.Code); Assert.Equal("PDF-042", error.FeatureId);
        Assert.Empty(xfdf.Bytes); Assert.Equal(0, xfdf.Writes);
    }

    [Theory]
    [MemberData(nameof(ExportModes))]
    public async Task OffAndAbsentStatesStayDistinctAndUnisonNamesRemainRepresentable(PdfFormDataFormat format, bool builder, bool asynchronous)
    {
        var input = new NativeForm();
        input.Field("/FT /Btn /T (off) /V /Off /AS /Off /AP << /N << /Off 6 0 R /Yes 6 0 R >> >>", true);
        input.Field("/FT /Btn /T (absent) /DV /Off");
        int radio = input.Add("");
        int a = input.Widget($"/Parent {radio} 0 R /AS /Yes /AP << /N << /Off 6 0 R /Yes 6 0 R >> >>");
        int b = input.Widget($"/Parent {radio} 0 R /AS /Yes /AP << /N << /Off 6 0 R /Yes 6 0 R >> >>");
        input.Replace(radio, $"<< /FT /Btn /Ff 33587200 /T (unison) /V /Yes /Kids [{a} 0 R {b} 0 R] >>"); input.Root(radio);
        await using var owner = await Owner.Open(input.Finish(), builder, asynchronous);
        using var output = new Output(asynchronous);
        var report = await owner.Export(output, format, null, asynchronous);
        Assert.Equal(new[] { "off", "absent", "unison" }, report.WrittenFieldNames);
        Assert.Equal(new[] { "absent" }, report.NameOnlyFieldNames);
        var wire = Encoding.UTF8.GetString(output.Bytes);
        if (format == PdfFormDataFormat.Fdf)
        {
            Assert.Contains("<< /T <FEFF006F00660066> /V /Off >>", wire, StringComparison.Ordinal);
            Assert.Contains("<< /T <FEFF0061006200730065006E0074>>", wire, StringComparison.Ordinal);
            Assert.Contains("<< /T <FEFF0075006E00690073006F006E> /V /Yes >>", wire, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains("<field name=\"off\"><value>Off</value></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"absent\"></field>", wire, StringComparison.Ordinal);
            Assert.Contains("<field name=\"unison\"><value>Yes</value></field>", wire, StringComparison.Ordinal);
        }
    }

    [Theory]
    [MemberData(nameof(ExportModes))]
    public async Task OutputQuotasArePreflightedAndFailedExportsLeaveOwnerUsable(PdfFormDataFormat format, bool builder, bool asynchronous)
    {
        await using var owner = await Owner.Open(AllKinds(), builder, asynchronous);
        var limits = new (string Name, PdfFormDataExportOptions Options)[]
        {
            ("MaxFields", new() { MaxFields = 1 }), ("MaxDepth", new() { MaxDepth = 1 }),
            ("MaxValues", new() { MaxValues = 1 }), ("MaxTextBytes", new() { MaxTextBytes = 1 }),
            ("MaxNodes", new() { MaxNodes = 1 }), ("MaxTokenBytes", new() { MaxTokenBytes = 1 }),
            ("MaxWork", new() { MaxWork = 1 }), ("MaxAccountedStorageBytes", new() { MaxAccountedStorageBytes = 1 })
        };
        foreach (var (name, options) in limits)
        {
            using var output = new Output(asynchronous);
            var error = await Assert.ThrowsAsync<PdfException>(() => owner.Export(output, format, options, asynchronous));
            Limit(error, name, asynchronous); Assert.Empty(output.Bytes); Assert.Equal(0, output.Writes); Assert.False(output.Closed);
        }
        using var after = new Output(asynchronous);
        var result = await owner.Export(after, format, null, asynchronous);
        Assert.Equal(13, result.WrittenFieldNames.Count); Assert.NotEmpty(after.Bytes);
    }

    [Theory]
    [MemberData(nameof(ExportModes))]
    public async Task AppendingCurrentPositionOwnershipAndRuntimeFailuresUseRealIo(PdfFormDataFormat format, bool builder, bool asynchronous)
    {
        var input = new NativeForm(); input.Field("/FT /Tx /T (value) /V (Retained)");
        await using var owner = await Owner.Open(input.Finish(), builder, asynchronous);
        using var output = new Output(asynchronous, [0xCA, 0xFE]);
        var result = await owner.Export(output, format, new() { LeaveOpen = false }, asynchronous);
        Assert.Equal(new byte[] { 0xCA, 0xFE }, output.Bytes[..2]);
        Assert.Equal(output.Bytes.LongLength - 2, result.BytesWritten);
        Assert.True(output.Closed); Assert.Equal(asynchronous ? 1 : 0, output.AsyncCloses); Assert.Equal(asynchronous ? 0 : 1, output.SyncCloses);

        var io = new IOException("original output failure");
        using var partial = new Output(asynchronous) { FailAfter = 17, WriteFailure = io, CleanupFailure = new IOException("secondary cleanup") };
        var error = await Assert.ThrowsAsync<IOException>(() => owner.Export(partial, format, new() { LeaveOpen = false }, asynchronous));
        Assert.Same(io, error); Assert.Equal(17, partial.Bytes.Length); Assert.True(partial.Closed);
        Assert.Equal(asynchronous ? 1 : 0, partial.AsyncCloses); Assert.Equal(asynchronous ? 0 : 1, partial.SyncCloses);
        partial.CleanupFailure = null;

        using var cleanup = new Output(asynchronous) { CleanupFailure = new IOException("cleanup failed") };
        var closeError = await Assert.ThrowsAsync<IOException>(() => owner.Export(cleanup, format, new() { LeaveOpen = false }, asynchronous));
        Assert.Same(cleanup.CleanupFailure, closeError); Assert.NotEmpty(cleanup.Bytes); cleanup.CleanupFailure = null;
        using var usable = new Output(asynchronous);
        Assert.Equal(new[] { "value" }, (await owner.Export(usable, format, null, asynchronous)).WrittenFieldNames);
    }

    [Theory]
    [MemberData(nameof(ExportModes))]
    public async Task CancellationBeforeAndDuringOutputIsObservableWithoutSuccessfulReport(PdfFormDataFormat format, bool builder, bool asynchronous)
    {
        var input = new NativeForm(); input.Field("/FT /Tx /T (value) /V (Retained)");
        await using var owner = await Owner.Open(input.Finish(), builder, asynchronous);
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(Token); cancelled.Cancel();
        using var before = new Output(asynchronous);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => owner.Export(before, format, null, asynchronous, cancelled.Token));
        Assert.Empty(before.Bytes); Assert.Equal(0, before.Writes);
        using var duringToken = CancellationTokenSource.CreateLinkedTokenSource(Token);
        using var during = new Output(asynchronous) { AfterWrite = duringToken.Cancel };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => owner.Export(during, format, null, asynchronous, duringToken.Token));
        Assert.NotEmpty(during.Bytes); Assert.False(during.Closed);
        using var after = new Output(asynchronous); await owner.Export(after, format, null, asynchronous);
        Assert.Equal(after.Bytes, during.Bytes);
    }

    [Fact]
    public async Task ReaderAsyncExportAcquiresLazyFormThroughAsyncReadsAndRejectsItsOwnSourceAsDestination()
    {
        var input = new NativeForm(); input.Field("/FT /Tx /T (value) /V (Async only)");
        await using var source = new AsyncSource(input.Finish());
        await using var reader = await PdfDocument.OpenAsync(source, new PdfOpenOptions { LeaveOpen = true }, Token);
        source.Reads = 0;
        using var output = new Output(true);
        var result = await reader.ExportFormDataAsync(output, PdfFormDataFormat.Xfdf, cancellationToken: Token);
        Assert.True(source.Reads > 0); Assert.Equal(new[] { "value" }, result.WrittenFieldNames);
        Assert.Contains("<value>Async only</value>", Encoding.UTF8.GetString(output.Bytes), StringComparison.Ordinal);
        var error = await Assert.ThrowsAsync<ArgumentException>(() => reader.ExportFormDataAsync(source, PdfFormDataFormat.Fdf, cancellationToken: Token));
        Assert.Equal("destination", error.ParamName); Assert.False(source.Closed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ArgumentErrorsPrecedeOutputAndDoNotAcquireInvalidDestinations(bool builder)
    {
        var input = new NativeForm(); input.Field("/FT /Tx /T (value) /V (Retained)");
        await using var owner = await Owner.Open(input.Finish(), builder, false);
        foreach (bool asynchronous in new[] { false, true })
        {
            using var output = new Output(asynchronous);
            var format = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => owner.Export(output, (PdfFormDataFormat)42, null, asynchronous));
            Assert.Equal("format", format.ParamName); Assert.Empty(output.Bytes);
            var options = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => owner.Export(output, PdfFormDataFormat.Fdf,
                new() { MaxIndirectObjects = 0 }, asynchronous));
            Assert.Equal("options", options.ParamName); Assert.Empty(output.Bytes);
            foreach (var selection in new IReadOnlyList<string>[] { new string[] { null! }, new[] { "bad\nname" }, new[] { "\uD800" } })
            {
                var selector = await Assert.ThrowsAsync<ArgumentException>(() => owner.Export(output, PdfFormDataFormat.Fdf,
                    new() { FieldNames = selection }, asynchronous));
                Assert.Equal("options", selector.ParamName); Assert.Empty(output.Bytes);
            }
            using var unreadable = new Output(asynchronous) { Writable = false };
            var stream = await Assert.ThrowsAsync<ArgumentException>(() => owner.Export(unreadable, PdfFormDataFormat.Fdf,
                new() { LeaveOpen = false }, asynchronous));
            Assert.Equal("destination", stream.ParamName); Assert.False(unreadable.Closed); Assert.Empty(unreadable.Bytes);
        }
    }

    private static void Limit(PdfException error, string name, bool asynchronous)
    {
        Assert.Equal("ResourceLimitExceeded", error.Code); Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal(name, error.LimitName); Assert.Equal(asynchronous ? "ExportFormDataAsync" : "ExportFormData", error.Operation);
    }

    private static string EmptyWire(PdfFormDataFormat format) => format == PdfFormDataFormat.Fdf
        ? "%FDF-1.2\n1 0 obj\n<< /FDF << /Fields [\n] >> >>\nendobj\ntrailer\n<< /Root 1 0 R >>\n%%EOF\n"
        : "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<xfdf xmlns=\"http://ns.adobe.com/xfdf/\" xml:space=\"preserve\"><fields></fields></xfdf>\n";

    private static byte[] AllKinds()
    {
        var f = new NativeForm();
        var parent = f.Add(""); var child = f.Add($"<< /T (inherited) /Parent {parent} 0 R >>");
        f.Replace(parent, "<< /T (group) /FT /Tx /V <FEFF0049006E0068006500720069007400650064002003A9> /DV (Reset ancestor) /Kids [" + child + " 0 R] >>"); f.Root(parent);
        var shared = f.Add("");
        var first = f.Widget($"/Parent {shared} 0 R /FT /Tx /V (Shared)");
        var second = f.Widget($"/Parent {shared} 0 R /FT /Tx /V (Shared)");
        f.Replace(shared, $"<< /T (shared) /FT /Tx /V (Shared) /Kids [{first} 0 R {second} 0 R] >>"); f.Root(shared);
        f.Field("/FT /Tx /T (widgetless) /DV (Reset absent)");
        f.Field("/FT /Tx /T (empty) /V () /DV (Reset empty)");
        f.Field("/FT /Tx /T (readonly) /Ff 1 /V (Read only)");
        f.Field("/FT /Tx /T (hidden) /V (Hidden)", true, 34);
        f.Field("/FT /Tx /T (file) /Ff 1048576 /V " + Text("C:\\private\\never-open.txt"));
        f.Field("/FT /Btn /T (check) /V /Yes#2F#20#23 /DV /Off /AS /Yes#2F#20#23 /AP << /N << /Off 6 0 R /Yes#2F#20#23 6 0 R >> >>", true);
        var radio = f.Add("");
        first = f.Widget($"/Parent {radio} 0 R /AS /Off /AP << /N << /Off 6 0 R /0 6 0 R >> >>");
        second = f.Widget($"/Parent {radio} 0 R /AS /1 /AP << /N << /Off 6 0 R /1 6 0 R >> >>");
        f.Replace(radio, $"<< /FT /Btn /Ff 32768 /T (radio) /V /1 /DV /0 /Opt [(radio-export-0) (radio-export-1)] /Kids [{first} 0 R {second} 0 R] >>"); f.Root(radio);
        const string options = "/Opt [[(id-a) (Alpha)] [(id-b) (Beta)] [(id-c) (Gamma)]]";
        f.Field("/FT /Ch /Ff 131072 /T (combo) " + options + " /V (Beta) /DV (Alpha)");
        f.Field("/FT /Ch /Ff 393216 /T (editable) " + options + " /V (Outside options)");
        f.Field("/FT /Ch /Ff 2097152 /T (list) " + options + " /V [(Alpha) (Gamma)] /I [0 2] /DV (Beta) /TI 1");
        f.Field("/FT /Ch /Ff 2097152 /T (clear-list) " + options);
        f.Field("/FT /Tx /Ff 8196 /T (password) /V (synthetic-secret) /DV (synthetic-reset)");
        f.Field("/FT /Tx /Ff 4 /T (noexport) /V (Do not export)");
        f.Field("/FT /Btn /Ff 65540 /T (push-noexport)");
        f.Field("/FT /Btn /Ff 65536 /T (push)"); f.Field("/FT /Sig /T (unsigned)");
        return f.Finish();
    }

    // The original native input has its own small PDF syntax writer. Expected
    // interchange bytes above are literal; they are never parsed by this library.
    private static string Text(string text) => "<FEFF" + Convert.ToHexString(Encoding.BigEndianUnicode.GetBytes(text)) + ">";

    private sealed class NativeForm
    {
        private readonly List<string> objects = ["", "", "", "", "", ""];
        private readonly List<int> fields = [], widgets = [];
        internal int Add(string value) { objects.Add(value); return objects.Count; }
        internal void Replace(int number, string value) => objects[number - 1] = value;
        internal void Root(int number) => fields.Add(number);
        internal int Widget(string body, int flags = 4)
        { var n = Add($"<< /Type /Annot /Subtype /Widget /P 3 0 R /Rect [10 10 100 30] /F {flags} {body} >>"); widgets.Add(n); return n; }
        internal void Field(string body, bool widget = false, int flags = 4) => Root(widget ? Widget(body, flags) : Add("<< " + body + " >>"));
        internal byte[] Finish(bool present = true)
        {
            string Refs(IEnumerable<int> numbers) => string.Join(" ", numbers.Select(n => n.ToString(CultureInfo.InvariantCulture) + " 0 R"));
            Replace(1, "<< /Type /Catalog /Pages 2 0 R" + (present ? " /AcroForm 4 0 R" : "") + " >>");
            Replace(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 >>");
            Replace(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << >> /Annots [" + Refs(widgets) + "] >>");
            Replace(4, "<< /Fields [" + Refs(fields) + "] /DA (/F1 12 Tf 0 g) /DR << /Font << /F1 5 0 R >> >> >>");
            Replace(5, "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>");
            Replace(6, "<< /Type /XObject /Subtype /Form /BBox [0 0 10 10] /Resources << >> /Length 0 >>\nstream\nendstream");
            using var output = new MemoryStream();
            void Write(string text) => output.Write(Encoding.ASCII.GetBytes(text));
            Write("%PDF-1.7\n"); var offsets = new long[objects.Count + 1];
            for (int i = 0; i < objects.Count; i++)
            { offsets[i + 1] = output.Position; Write($"{i + 1} 0 obj\n" + objects[i] + "\nendobj\n"); }
            long start = output.Position; Write($"xref\n0 {offsets.Length}\n0000000000 65535 f \n");
            foreach (var offset in offsets.Skip(1)) Write(offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Write($"trailer\n<< /Size {offsets.Length} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n"); return output.ToArray();
        }
    }

    private sealed class Owner : IAsyncDisposable
    {
        private PdfDocument? reader;
        private PdfDocumentBuilder? builder;
        private MemoryStream? source;
        internal static async Task<Owner> Open(byte[] pdf, bool asBuilder, bool asynchronous)
        {
            var owner = new Owner { source = new MemoryStream(pdf, false) };
            owner.reader = asynchronous ? await PdfDocument.OpenAsync(owner.source, new PdfOpenOptions { LeaveOpen = true }, Token)
                : PdfDocument.Open(owner.source, new PdfOpenOptions { LeaveOpen = true }, Token);
            if (asBuilder)
            {
                owner.builder = PdfDocumentBuilder.Create();
                if (asynchronous) await owner.builder.ImportPagesAsync(owner.reader, [0], cancellationToken: Token);
                else owner.builder.ImportPages(owner.reader, [0], cancellationToken: Token);
                await owner.reader.DisposeAsync(); owner.reader = null; owner.source.Dispose(); owner.source = null;
            }
            return owner;
        }
        internal async Task<PdfFormDataExportResult> Export(Stream output, PdfFormDataFormat format,
            PdfFormDataExportOptions? options, bool asynchronous, CancellationToken? cancellationToken = null)
        {
            var token = cancellationToken ?? Token;
            if (builder is not null) return asynchronous ? await builder.ExportFormDataAsync(output, format, options, token) : builder.ExportFormData(output, format, options, token);
            return asynchronous ? await reader!.ExportFormDataAsync(output, format, options, token) : reader!.ExportFormData(output, format, options, token);
        }
        public async ValueTask DisposeAsync()
        { if (reader is not null) await reader.DisposeAsync(); reader = null; builder?.Dispose(); builder = null; source?.Dispose(); source = null; }
    }

    private sealed class Output(bool asynchronous, byte[]? prefix = null) : Stream
    {
        private readonly List<byte> bytes = prefix is null ? [] : [.. prefix];
        internal byte[] Bytes => bytes.ToArray();
        internal bool Closed, Writable = true;
        internal int Writes, SyncCloses, AsyncCloses, SyncFlushes, AsyncFlushes;
        internal int FailAfter = int.MaxValue;
        internal Exception? WriteFailure, CleanupFailure;
        internal Action? BeforeWrite, AfterWrite;
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => Writable && !Closed;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        private void Append(ReadOnlySpan<byte> buffer)
        {
            BeforeWrite?.Invoke(); BeforeWrite = null; Writes++;
            int take = Math.Min(buffer.Length, Math.Max(0, FailAfter - bytes.Count));
            for (int i = 0; i < take; i++) bytes.Add(buffer[i]);
            if (take != buffer.Length) throw WriteFailure ?? new IOException("bounded destination failure");
            AfterWrite?.Invoke();
        }
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        { if (asynchronous) throw new InvalidOperationException("Synchronous output used by async export."); Append(buffer); }
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        { if (!asynchronous) throw new InvalidOperationException("Async output used by sync export."); cancellationToken.ThrowIfCancellationRequested(); await Task.Yield(); Append(buffer.Span); }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override void Flush() { if (asynchronous) throw new InvalidOperationException("Synchronous flush used by async export."); SyncFlushes++; }
        public override async Task FlushAsync(CancellationToken cancellationToken)
        { if (!asynchronous) throw new InvalidOperationException("Async flush used by sync export."); cancellationToken.ThrowIfCancellationRequested(); await Task.Yield(); AsyncFlushes++; }
        protected override void Dispose(bool disposing)
        { if (!Closed) { Closed = true; SyncCloses++; if (CleanupFailure is not null) throw CleanupFailure; } base.Dispose(disposing); }
        public override async ValueTask DisposeAsync()
        { await Task.Yield(); if (!Closed) { Closed = true; AsyncCloses++; if (CleanupFailure is not null) throw CleanupFailure; } GC.SuppressFinalize(this); }
    }

    private sealed class AsyncSource(byte[] bytes) : Stream
    {
        private int position;
        internal int Reads;
        internal bool Closed;
        public override bool CanRead => !Closed;
        public override bool CanSeek => !Closed;
        public override bool CanWrite => !Closed;
        public override long Length => bytes.LongLength;
        public override long Position { get => position; set => position = checked((int)value); }
        public override long Seek(long offset, SeekOrigin origin)
        { Position = (origin == SeekOrigin.Begin ? 0 : origin == SeekOrigin.Current ? position : bytes.Length) + offset; return position; }
        public override int Read(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Synchronous source read.");
        public override int Read(Span<byte> buffer) => throw new InvalidOperationException("Synchronous source read.");
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested(); await Task.Yield(); Reads++;
            int count = Math.Min(Math.Min(buffer.Length, 23), bytes.Length - position);
            bytes.AsMemory(position, count).CopyTo(buffer); position += count; return count;
        }
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
        public override void Write(byte[] buffer, int offset, int count) => throw new InvalidOperationException("Reader source must never be written.");
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Flush() => throw new InvalidOperationException("Unexpected flush.");
        protected override void Dispose(bool disposing) { Closed = true; base.Dispose(disposing); }
        public override ValueTask DisposeAsync() { Closed = true; GC.SuppressFinalize(this); return ValueTask.CompletedTask; }
    }
}
