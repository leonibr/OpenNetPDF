using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class TextExtractionTests
{
    [Fact]
    public void ZeroAreaFormBBoxDoesNotFilterDeclaredTextByVisibility()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","I12","simple-nested-repeated-form-resource-scope.pdf"));
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(bytes,new Dictionary<int,string>{
            [11]="BT /F1 10 Tf 1 0 0 1 0 0 Tm (A) Tj ET /Inner Do\n"},new Dictionary<int,string>{
            [11]=" /Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 0 0] /Matrix [1 0 0 1 10 20] /Resources << /Font << /F1 13 0 R >> /XObject << /Inner 12 0 R >> >>"}),writable:false);
        using var document = PdfDocument.Open(source,cancellationToken:TestContext.Current.CancellationToken);
        var text = document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken);
        Assert.Equal("XAXA",text.Text);
        Assert.Equal(4,text.Glyphs.Count);
        Assert.Equal(50,text.Glyphs[0].Baseline.X,8); Assert.Equal(629.2,text.Glyphs[0].MetricQuad.TopRight.Y,8);
    }

    [Fact]
    public void FormBBoxMustRemainFiniteAtEveryTransformedCorner()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","I12","simple-nested-repeated-form-resource-scope.pdf"));
        var huge = "1" + new string('0',308) + ".0";
        var header = $" /Type /XObject /Subtype /Form /FormType 1 /BBox [-{huge} -{huge} {huge} {huge}] /Matrix [1 0 -1 1 0 0]";
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(bytes,new Dictionary<int,string>{[11]=""},
            new Dictionary<int,string>{[11]=header}),writable:false);
        var error = Assert.Throws<PdfException>(()=>PdfDocument.Open(source,cancellationToken:TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput",error.Code); Assert.Equal("PDF-001",error.FeatureId);
    }

    [Fact]
    public void ActiveFormCycleIsMalformedWhileRepeatedSharedFormRemainsLegal()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory,"Fixtures","I12","simple-form-active-cycle.pdf"));
        var error = Assert.Throws<PdfException>(()=>PdfDocument.Open(source,cancellationToken:TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput",error.Code); Assert.Equal("PDF-001",error.FeatureId); Assert.Equal("Open",error.Operation);
    }

    [Theory]
    [InlineData(1,4,"MaxFormDepth")]
    [InlineData(2,3,"MaxFormInvocations")]
    public void FormLimitsRefuseBeforePublicationAndAllowSameDocumentRetry(int depth, int invocations, string name)
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory,"Fixtures","I12","simple-nested-repeated-form-resource-scope.pdf"));
        using var document = PdfDocument.Open(source,cancellationToken:TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(()=>document.GetPageText(0,
            new(){MaxFormDepth=depth,MaxFormInvocations=invocations},TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded",error.Code); Assert.Equal("PDF-080",error.FeatureId);
        Assert.Equal("GetPageText",error.Operation); Assert.Equal(name,error.LimitName);
        Assert.Equal("XAXA",document.GetPageText(0,new(){MaxFormDepth=2,MaxFormInvocations=4},TestContext.Current.CancellationToken).Text);
    }

    [Theory]
    [InlineData(false,4520,true)]
    [InlineData(false,4519,false)]
    [InlineData(true,4520,true)]
    [InlineData(true,4519,false)]
    public void NestedRawAndFlateFormsShareExactDecodedLifetime(bool compressed, long limit, bool admitted)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","I12","simple-nested-repeated-form-resource-scope.pdf"));
        if (compressed) bytes = CompressLiteralStreams(bytes,4,10,11,12,14);
        using var source = new MemoryStream(bytes,writable:false);
        using var document = PdfDocument.Open(source,new(){MaxLifetimeContentBytes=limit},TestContext.Current.CancellationToken);
        // Each parse consumes page42 + two Outer48 + two Inner38 =214 content bytes.
        // Each Outer header admits its unused scoped-font map329; its show reads
        // that map329 again, and Inner's root-resource fallback reads map365.
        // Simple-font maps are not cached: 214 + 2*(329+329+365) =2260 per parse.
        // Open2260 + extraction2260 =4520; one byte below must fail in extraction.
        if (admitted) Assert.Equal("XAXA",document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken).Text);
        else
        {
            var error = Assert.Throws<PdfException>(()=>document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded",error.Code); Assert.Equal("PDF-080",error.FeatureId);
            Assert.Equal("GetPageText",error.Operation); Assert.Equal("MaxLifetimeContentBytes",error.LimitName);
        }
    }

    [Fact]
    public void ExplicitEmptyFormResourcesDoNotMergeRootFonts()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","I12","simple-nested-repeated-form-resource-scope.pdf"));
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(bytes,
            new Dictionary<int,string>{[11]="BT /F1 10 Tf (A) Tj ET\n"},
            new Dictionary<int,string>{[11]=" /Type /XObject /Subtype /Form /BBox [0 0 200 200] /Resources << >>"}),writable:false);
        var error = Assert.Throws<PdfException>(()=>PdfDocument.Open(source,cancellationToken:TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput",error.Code); Assert.Equal("Open",error.Operation);
    }

    [Fact]
    public void FormInheritsFontAndTextParametersWithoutReselectingScopedNames()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory,"Fixtures","I12","simple-nested-repeated-form-resource-scope.pdf"));
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(bytes,new Dictionary<int,string>{
            [4]="q /F1 10 Tf 2 Tc 50 Tz 3 Ts 2 0 0 1 40 600 cm /Outer Do /Outer Do BT (H) Tj ET Q\n",
            [11]="BT (A) Tj ET /Inner Do\n",[12]="BT (A) Tj ET\n"},new Dictionary<int,string>{
            [11]=" /Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 200 200] /Matrix [1 0 0 1 10 20] /Resources << /Font << /F1 13 0 R >> /XObject << /Inner 12 0 R >> >>",
            [12]=" /Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 200 200] /Matrix [1 0 0 1 3 4]"}),writable:false);
        using var document = PdfDocument.Open(source,cancellationToken:TestContext.Current.CancellationToken);
        var text = document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken);
        Assert.Equal("AAAAH",text.Text);
        var x = new[]{60d,66,60,66,40}; var y = new[]{623d,627,623,627,603};
        for(var i=0;i<5;i++)
        { Assert.Equal(x[i],text.Glyphs[i].Baseline.X,8); Assert.Equal(y[i],text.Glyphs[i].Baseline.Y,8); }
        Assert.Equal(8.68,text.Glyphs[0].Advance.X,8); Assert.Equal(9.15,text.Glyphs[4].Advance.X,8);
    }

    [Fact]
    public void FormInsideBTIsMalformedPlacementBeforeResourceLookup()
    {
        using var source = TextContentSource("BT /F1 10 Tf /Absent Do ET\n");
        var error = Assert.Throws<PdfException>(()=>PdfDocument.Open(source,cancellationToken:TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput",error.Code); Assert.Equal("PDF-001",error.FeatureId);
    }

    [Fact]
    public void NestedRepeatedFormsUseCompleteResourcesOrRootPageFallbackAndComposeMatrices()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory,"Fixtures","I12","simple-nested-repeated-form-resource-scope.pdf"));
        using var document = PdfDocument.Open(source,cancellationToken:TestContext.Current.CancellationToken);
        var text = document.GetPageText(0,cancellationToken:TestContext.Current.CancellationToken);
        Assert.Equal("XAXA",text.Text);
        Assert.Equal(4,text.Glyphs.Count);
        var x = new[] {50d,53,50,53}; var y = new[] {620d,624,620,624};
        var objects = new long[] {11,12,11,12};
        for (var i=0;i<4;i++)
        {
            Assert.Equal(x[i],text.Glyphs[i].Baseline.X,8); Assert.Equal(y[i],text.Glyphs[i].Baseline.Y,8);
            Assert.Equal(6.68,text.Glyphs[i].Advance.X,8);
            Assert.Equal(x[i]+6.68,text.Glyphs[i].MetricQuad.TopRight.X,8);
            Assert.Equal(y[i]+9.2,text.Glyphs[i].MetricQuad.TopRight.Y,8);
            Assert.Equal(objects[i],text.Glyphs[i].SourceObject); Assert.Equal(0,text.Glyphs[i].SourceGeneration);
        }
    }

    [Fact]
    public void SupportedStructureWithBase14Type1FontRefusesTypedTextFeatureAtExtraction()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        var raw = System.Text.Encoding.Latin1.GetString(bytes);
        var start = raw.IndexOf("5 0 obj\n", StringComparison.Ordinal);
        var end = raw.IndexOf("\nendobj\n", start, StringComparison.Ordinal) + 8;
        var replacement = "5 0 obj\n<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>\nendobj\n";
        Assert.True(start >= 0 && end > start && replacement.Length <= end-start);
        // A complete Base14 dictionary needs no embedded font program. Keep xref byte positions.
        var literal = raw[..start] + replacement.PadRight(end-start) + raw[end..];
        using var source = new MemoryStream(System.Text.Encoding.Latin1.GetBytes(literal), writable:false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-030", error.FeatureId);
        Assert.Equal("GetPageText", error.Operation);
    }

    [Fact]
    public void ValidMarkedContentPointOperatorPreservesTextExtraction()
    {
        using var source = TextContentSource("BT /F1 10 Tf /Span MP (H) Tj ET\n");
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("H", document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text);
    }

    [Fact]
    public void SpacingCursorOverflowRefusesInsteadOfReturningAnUnusableState()
    {
        var huge = "17" + new string('0', 307) + ".0";
        using var source = TextContentSource($"BT /F1 10 Tf {huge} Tc 1 0 0 1 {huge} 700 Tm (H) Tj ET\n");
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("GetPageText", error.Operation);
    }

    [Theory]
    [InlineData("BT /F1 10 Tf 1 0 0 1 40 700 Tm <482> Tj ET\n", "H ")]
    [InlineData("BT /F1 10 Tf 1 0 0 1 40 700 Tm (H\\040A\\041) Tj ET\n", "H A!")]
    [InlineData("BT /F1 10 Tf 1 0 0 1 40 700 Tm (H\\\n A!) Tj ET\n", "H A!")]
    public void SharedLiteralAndOddHexStringSyntaxRemainsSupported(string content, string expected)
    {
        using var source = TextContentSource(content);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expected, document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text);
    }

    [Fact]
    public void FiniteNegativeAndZeroScalarsPreserveDirectedMetricCorners()
    {
        using var source = TextContentSource("BT /F1 -10 Tf -50 Tz -4 Ts 1 0 0 1 40 700 Tm (H) Tj 0 Tz (A) Tj ET\n");
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("HA", text.Text);
        Assert.Equal(3.575, text.Glyphs[0].Advance.X, 8);
        Assert.Equal(696, text.Glyphs[0].Baseline.Y, 8);
        Assert.Equal(698.62, text.Glyphs[0].MetricQuad.BottomLeft.Y, 8);
        Assert.Equal(686.8, text.Glyphs[0].MetricQuad.TopLeft.Y, 8);
        Assert.Equal(0, text.Glyphs[1].Advance.X, 8);
    }

    [Theory]
    [InlineData("Q\n", "MalformedInput")]
    [InlineData("q\n", "MalformedInput")]
    [InlineData("BT BT ET\n", "MalformedInput")]
    [InlineData("ET\n", "MalformedInput")]
    [InlineData("1 2 Td\n", "MalformedInput")]
    [InlineData("BT /F1 10 Tf (H) 2 Tj ET\n", "MalformedInput")]
    [InlineData("BT /F1 10 Tf [(H) true] TJ ET\n", "MalformedInput")]
    [InlineData("BT /F1 10 Tf 3 (H) \" ET\n", "MalformedInput")]
    [InlineData("0 0 m q\n", "MalformedInput")]
    [InlineData("0 0 m 10 10 l\n", "MalformedInput")]
    [InlineData("W 0 0 m n\n", "UnsupportedFeature")]
    public void TextAndVectorStateFaultsRemainExplicit(string content, string code)
    {
        using var source = TextContentSource(content);
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code);
        Assert.Equal("Open", error.Operation);
    }

    [Theory]
    [InlineData(4)]
    [InlineData(7)]
    public void TextClippingModesDeferRefusalUntilTextExtraction(int mode)
    {
        using var source = TextContentSource($"BT /F1 10 Tf {mode} Tr (H) Tj ET\n");
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-030", error.FeatureId);
        Assert.Equal("GetPageText", error.Operation);
    }

    [Fact]
    public void TextGraphicsStackUsesExistingDepthAdmission()
    {
        using var source = TextContentSource("q q BT /F1 10 Tf (H) Tj ET Q Q\n");
        var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source,
            new() { MaxGraphicsStateDepth = 1 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxGraphicsStateDepth", error.LimitName);
    }

    private static MemoryStream TextContentSource(string content)
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        return new MemoryStream(ReplaceLiteralStreamBodies(literal, new Dictionary<int,string> { [4] = content }), writable:false);
    }

    [Fact]
    public void SkewedTextAndRotatedCTMComposeInTheDeclaredOrder()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-skew-rotation-spacing.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("A B", text.Text);
        var baselines = new[] { new PdfTextPoint(176,112), new PdfTextPoint(174.915,116.34), new PdfTextPoint(173.915,120.34) };
        var advances = new[] { new PdfTextPoint(-1.085,4.34), new PdfTextPoint(-1,4), new PdfTextPoint(-1.0375,4.15) };
        var corners = new[] {
            new[] { new PdfTextPoint(178.62,110.69), new PdfTextPoint(177.785,114.03), new PdfTextPoint(165.965,119.94), new PdfTextPoint(166.8,116.6) },
            new[] { new PdfTextPoint(177.535,115.03), new PdfTextPoint(177.16,116.53), new PdfTextPoint(165.34,122.44), new PdfTextPoint(165.715,120.94) },
            new[] { new PdfTextPoint(176.535,119.03), new PdfTextPoint(175.7475,122.18), new PdfTextPoint(163.9275,128.09), new PdfTextPoint(164.715,124.94) } };
        Assert.Equal(3, text.Glyphs.Count);
        for (var i = 0; i < 3; i++)
        {
            AssertPoint(baselines[i], text.Glyphs[i].Baseline); AssertPoint(advances[i], text.Glyphs[i].Advance);
            var quad = text.Glyphs[i].MetricQuad;
            AssertPoint(corners[i][0], quad.BottomLeft); AssertPoint(corners[i][1], quad.BottomRight);
            AssertPoint(corners[i][2], quad.TopRight); AssertPoint(corners[i][3], quad.TopLeft);
        }
        static void AssertPoint(PdfTextPoint expected, PdfTextPoint actual)
        { Assert.Equal(expected.X, actual.X, 8); Assert.Equal(expected.Y, actual.Y, 8); }
    }

    [Fact]
    public void GraphicsRestoreKeepsAdvancedTextMatrixAndBTResetsOnlyMatrices()
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(literal,
            new Dictionary<int, string> { [4] = "/F1 10 Tf 1 Tc BT 1 0 0 1 40 700 Tm (H) Tj q 2 Tc 2 0 0 1 100 200 Tm (A) Tj Q (!) Tj ET 0 0 m 10 10 l S BT (H) Tj ET\n" }), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("HA!H", text.Text);
        Assert.Equal(117.36, text.Glyphs[2].Baseline.X, 8);
        Assert.Equal(200, text.Glyphs[2].Baseline.Y, 8);
        Assert.Equal(8.28, text.Glyphs[2].Advance.X, 8);
        Assert.Equal(new PdfTextPoint(0,0), text.Glyphs[3].Baseline);
        Assert.Equal(8.15, text.Glyphs[3].Advance.X, 8);
    }

    [Fact]
    public void TJAndQuotesUseDeclaredAdjustmentsAndLineMovementWithoutSeparators()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-tj-quotes.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("ABHA B", text.Text);
        var baselines = new[] { new PdfTextPoint(40,700), new PdfTextPoint(45.48,700),
            new PdfTextPoint(40,688), new PdfTextPoint(40,676), new PdfTextPoint(48.68,676), new PdfTextPoint(56.68,676) };
        var advances = new[] { 6.68, 6.3, 7.15, 8.68, 8, 8.3 };
        Assert.Equal(6, text.Glyphs.Count);
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(baselines[i].X, text.Glyphs[i].Baseline.X, 8);
            Assert.Equal(baselines[i].Y, text.Glyphs[i].Baseline.Y, 8);
            Assert.Equal(advances[i], text.Glyphs[i].Advance.X, 8);
        }
        Assert.Equal(46.68, text.Glyphs[3].MetricQuad.TopRight.X, 8);
    }

    [Fact]
    public void LineMovesUseLineMatrixRatherThanTheAdvancedTextMatrix()
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(literal,
            new Dictionary<int, string> { [4] = "BT /F1 10 Tf 12 TL 1 0 0 1 40 700 Tm (H) Tj 10 -20 Td (A) Tj T* (!) Tj 5 -15 TD (H) Tj T* (A) Tj ET\n" }), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("HA!HA", text.Text);
        var baselines = new[] { new PdfTextPoint(40,700), new PdfTextPoint(50,680),
            new PdfTextPoint(50,668), new PdfTextPoint(55,653), new PdfTextPoint(55,638) };
        Assert.Equal(baselines, text.Glyphs.Select(g => g.Baseline));
    }

    [Fact]
    public void IdentityHTwoByteSpaceDoesNotReceiveWordSpacing()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "type0-word-spacing-distinction.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("A B", text.Text);
        Assert.Equal(3, text.Glyphs.Count);
        Assert.Equal(44.34, text.Glyphs[1].Baseline.X, 8);
        Assert.Equal(2.5, text.Glyphs[1].Advance.X, 8);
        Assert.Equal(46.84, text.Glyphs[2].Baseline.X, 8);
        Assert.Equal(45.84, text.Glyphs[1].MetricQuad.BottomRight.X, 8);
    }

    [Fact]
    public void SpacingScalingAndRiseAffectAdvanceWithoutExpandingDeclaredWidthQuad()
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(literal,
            new Dictionary<int, string> { [4] = "BT /F1 10 Tf 2 Tc 3 Tw 50 Tz 4 Ts 1 0 0 1 40 700 Tm (H A!) Tj ET\n" }), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("H A!", text.Text);
        Assert.Equal(4, text.Glyphs.Count);
        var baselines = new[] { 40d, 44.575, 48.575, 52.915 };
        var advances = new[] { 4.575, 4, 4.34, 2.57 };
        for (var i = 0; i < 4; i++)
        {
            Assert.Equal(baselines[i], text.Glyphs[i].Baseline.X, 8);
            Assert.Equal(704, text.Glyphs[i].Baseline.Y, 8);
            Assert.Equal(advances[i], text.Glyphs[i].Advance.X, 8);
        }
        Assert.Equal(43.575, text.Glyphs[0].MetricQuad.BottomRight.X, 8);
        Assert.Equal(701.38, text.Glyphs[0].MetricQuad.BottomRight.Y, 8);
        Assert.Equal(713.2, text.Glyphs[0].MetricQuad.TopRight.Y, 8);
    }

    [Fact]
    public void ScaleAndTranslationMatrixPreserveWidthOnlyMetricExtent()
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(literal,
            new Dictionary<int, string> { [4] = "BT /F1 10 Tf 2 0 0 3 10 20 Tm (H) Tj ET\n" }), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var glyph = Assert.Single(document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Glyphs);
        Assert.Equal(new PdfTextPoint(10, 20), glyph.Baseline);
        Assert.Equal(14.3, glyph.Advance.X, 8);
        Assert.Equal(12.14, glyph.MetricQuad.BottomLeft.Y, 8);
        Assert.Equal(24.3, glyph.MetricQuad.TopRight.X, 8);
        Assert.Equal(47.6, glyph.MetricQuad.TopRight.Y, 8);
    }

    [Fact]
    public void RotatedTextMatrixTransformsBaselineAdvanceAndDeclaredMetricCorners()
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(literal,
            new Dictionary<int, string> { [4] = "BT /F1 10 Tf 0 1 -1 0 40 700 Tm (H) Tj ET\n" }), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("H", text.Text);
        var glyph = Assert.Single(text.Glyphs);
        Assert.Equal(new PdfTextPoint(40, 700), glyph.Baseline);
        Assert.Equal(new PdfTextPoint(0, 7.15), glyph.Advance);
        Assert.Equal(new PdfTextPoint(42.62, 700), glyph.MetricQuad.BottomLeft);
        Assert.Equal(new PdfTextPoint(42.62, 707.15), glyph.MetricQuad.BottomRight);
        Assert.Equal(new PdfTextPoint(30.8, 707.15), glyph.MetricQuad.TopRight);
        Assert.Equal(new PdfTextPoint(30.8, 700), glyph.MetricQuad.TopLeft);
    }

    [Theory]
    [InlineData("/CIDInit /ProcSet findresource begin", "")]
    [InlineData("/CMapName /AM-Literal-UCS def", "")]
    [InlineData("CMapName currentdict /CMap defineresource pop", "")]
    public void RequiredCMapFramingCannotBeSilentlySkipped(string before, string after)
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        var raw = System.Text.Encoding.Latin1.GetString(literal);
        var start = raw.IndexOf("\nstream\n", raw.IndexOf("10 0 obj\n", StringComparison.Ordinal), StringComparison.Ordinal) + 8;
        var body = raw.Substring(start, 365);
        Assert.Contains(before, body);
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(literal,
            new Dictionary<int, string> { [10] = body.Replace(before, after, StringComparison.Ordinal) }), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("GetPageText", error.Operation);
    }

    [Fact]
    public void StandardCMapStreamTypeAndNameMetadataDoNotBecomeVectorOperators()
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        var raw = System.Text.Encoding.Latin1.GetString(literal);
        var start = raw.IndexOf("\nstream\n", raw.IndexOf("10 0 obj\n", StringComparison.Ordinal), StringComparison.Ordinal) + 8;
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(literal,
            new Dictionary<int, string> { [10] = raw.Substring(start, 365) },
            new Dictionary<int, string> { [10] = " /Type /CMap /CMapName /AM-Literal-UCS" }), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("H A!", document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text);
    }

    [Fact]
    public void MappingEntryBudgetIsNotResetWhenAnotherFontSelectionReparsesMapping()
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(literal, new Dictionary<int, string>
            { [4] = "BT /F1 10 Tf 1 0 0 1 40 700 Tm (H) Tj /F1 10 Tf (A) Tj ET\n" }), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => document.GetPageText(0, new() { MaxCMapEntries = 4 }, TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxCMapEntries", error.LimitName);
        Assert.Equal("GetPageText", error.Operation);
        Assert.Equal("HA", document.GetPageText(0, new() { MaxCMapEntries = 8 }, TestContext.Current.CancellationToken).Text);
    }

    [Theory]
    [InlineData("/ToUnicode 10 0 R", "/NoUnicode 10 0 R", "UnsupportedFeature", "PDF-030")]
    [InlineData("/ToUnicode 10 0 R", "/ToUnicode 10 1 R", "MalformedInput", "PDF-001")]
    [InlineData("/Ascent 920", "/Absent 920", "UnsupportedFeature", "PDF-030")]
    [InlineData("/FirstChar 32", "/NoFirstCh 32", "UnsupportedFeature", "PDF-030")]
    public void RequiredFontAndMappingReferencesUseTheirActualErrorDomain(string before, string after, string code, string feature)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        var raw = System.Text.Encoding.Latin1.GetString(bytes);
        Assert.Equal(before.Length, after.Length);
        Assert.Equal(1, raw.Split(before, StringSplitOptions.None).Length - 1);
        using var source = new MemoryStream(System.Text.Encoding.Latin1.GetBytes(raw.Replace(before, after, StringComparison.Ordinal)), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(code, error.Code);
        Assert.Equal(feature, error.FeatureId);
        Assert.Equal("GetPageText", error.Operation);
    }

    [Fact]
    public void ResultGrowthFinalCopyAndFailureRetryKeepDetachedReadOnlyOutput()
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        var bytes = ReplaceLiteralStreamBodies(literal, new Dictionary<int, string>
            { [4] = "BT /F1 10 Tf 1 0 0 1 40 700 Tm (" + new string('A', 300) + ") Tj ET\n" });
        PdfPageText text;
        using (var source = new MemoryStream(bytes, writable: false))
        using (var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken))
        {
            var error = Assert.Throws<PdfException>(() => document.GetPageText(0, new() { MaxTextCodeUnits = 299, MaxGlyphs = 300 }, TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("MaxTextCodeUnits", error.LimitName);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("GetPageText", error.Operation);
            text = document.GetPageText(0, new() { MaxTextCodeUnits = 300, MaxGlyphs = 300 }, TestContext.Current.CancellationToken);
        }
        Assert.Equal(new string('A', 300), text.Text);
        Assert.Equal(300, text.Glyphs.Count);
        Assert.Equal(2037.32, text.Glyphs[299].Baseline.X, 8);
        Assert.Equal((299, 1), (text.Glyphs[299].Utf16Start, text.Glyphs[299].Utf16Length));
        Assert.Throws<NotSupportedException>(() => ((IList<PdfTextGlyph>)text.Glyphs)[0] = default);
    }

    [Fact]
    public void CMapTypeDefinitionRequiresNumericTypeRatherThanIgnoringWrongValue()
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        var raw = System.Text.Encoding.Latin1.GetString(literal);
        var start = raw.IndexOf("\nstream\n", raw.IndexOf("10 0 obj\n", StringComparison.Ordinal), StringComparison.Ordinal) + 8;
        var body = raw.Substring(start, 365).Replace("/CMapType 2 def", "/CMapType /WrongType def", StringComparison.Ordinal);
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(literal, new Dictionary<int, string> { [10] = body }), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("GetPageText", error.Operation);
    }

    [Fact]
    public void CMapInheritanceIsExplicitlyUnsupportedTextRatherThanVectorFeature()
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        var raw = System.Text.Encoding.Latin1.GetString(literal);
        var at = raw.IndexOf("10 0 obj\n", StringComparison.Ordinal);
        Assert.True(at >= 0);
        var start = raw.IndexOf("\nstream\n", at, StringComparison.Ordinal) + 8;
        var body = raw.Substring(start, 365);
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(literal,
            new Dictionary<int, string> { [10] = body }, new Dictionary<int, string> { [10] = " /UseCMap /Adobe-Identity-UCS" }), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("UnsupportedFeature", error.Code);
        Assert.Equal("PDF-030", error.FeatureId);
        Assert.Equal("GetPageText", error.Operation);
    }

    [Theory]
    [InlineData(false, 364, false)]
    [InlineData(false, 365, true)]
    [InlineData(true, 364, false)]
    [InlineData(true, 365, true)]
    public void ConcatenatedStreamsKeepIndividualDecodedByteCaps(bool compressed, int limit, bool admitted)
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-ordered-content-array.pdf"));
        var bytes = ReplaceLiteralStreamBodies(literal,
            new Dictionary<int, string> { [4] = "BT /F1 10 Tf 1 0 0 1 40 700 Tm (A", [11] = "BA) Tj ET\n" });
        if (compressed) bytes = CompressLiteralStreams(bytes, 4, 10, 11);
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, new() { MaxContentBytesPerStream = limit }, TestContext.Current.CancellationToken);
        if (admitted) Assert.Equal("ABA", document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text);
        else
        {
            var error = Assert.Throws<PdfException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal("MaxContentBytesPerStream", error.LimitName);
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("GetPageText", error.Operation);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NameTokenCanCrossStreamBoundaryWithoutChangingShowingSource(bool compressed)
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-ordered-content-array.pdf"));
        var bytes = ReplaceLiteralStreamBodies(literal,
            new Dictionary<int, string> { [4] = "BT /F", [11] = "1 10 Tf 1 0 0 1 40 700 Tm (ABA) Tj ET\n" });
        if (compressed) bytes = CompressLiteralStreams(bytes, 4, 10, 11);
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("ABA", text.Text);
        Assert.All(text.Glyphs, glyph => Assert.Equal(11, glyph.SourceObject));
    }

    [Fact]
    public void SourceReadFailureRemainsPrimaryAndExtractionCanRetry()
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-ordered-content-array.pdf"));
        using var source = new FaultingTextSource(bytes);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        source.FailRead = true;
        var error = Assert.Throws<IOException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Same(source.Failure, error);
        source.FailRead = false;
        Assert.Equal("ABA", document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text);
    }

    private sealed class FaultingTextSource(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        internal bool FailRead;
        internal readonly IOException Failure = new("Fixed source read failure.");
        public override int Read(byte[] buffer, int offset, int count)
            => FailRead ? throw Failure : base.Read(buffer, offset, count);
    }

    [Fact]
    public void ContentArrayConcatenatesBytesInsideLiteralStringWithoutSpool()
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-ordered-content-array.pdf"));
        using var source = new MemoryStream(ReplaceLiteralStreamBodies(literal,
            new Dictionary<int, string> { [4] = "BT /F1 10 Tf 1 0 0 1 40 700 Tm (A", [11] = "BA) Tj ET\n" }), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("ABA", text.Text);
        Assert.Equal(3, text.Glyphs.Count);
        Assert.Equal(52.98, text.Glyphs[2].Baseline.X, 8);
        Assert.All(text.Glyphs, glyph =>
        {
            Assert.Null(glyph.SourceObject);
            Assert.Null(glyph.SourceGeneration);
            Assert.Null(glyph.SourceOffset);
        });
    }

    [Theory]
    [InlineData(false, 450, false)]
    [InlineData(false, 451, true)]
    [InlineData(true, 450, false)]
    [InlineData(true, 451, true)]
    public void ConcatenatedByteLifetimeChargesEveryLeaseAndNestedMapExactlyOnce(bool compressed, int limit, bool admitted)
    {
        // Different split-string workflow:33+10 bytes per pass, plus365 CMap =451.
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-ordered-content-array.pdf"));
        var bytes = ReplaceLiteralStreamBodies(literal,
            new Dictionary<int, string> { [4] = "BT /F1 10 Tf 1 0 0 1 40 700 Tm (A", [11] = "BA) Tj ET\n" });
        if (compressed) bytes = CompressLiteralStreams(bytes, 4, 10, 11);
        using var source = new MemoryStream(bytes, writable: false);
        using var document = PdfDocument.Open(source, new() { MaxLifetimeContentBytes = limit }, TestContext.Current.CancellationToken);
        if (admitted) Assert.Equal("ABA", document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text);
        else
        {
            var error = Assert.Throws<PdfException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("GetPageText", error.Operation);
            Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
        }
    }

    private static byte[] ReplaceLiteralStreamBodies(byte[] pdf, IReadOnlyDictionary<int, string> replacements,
        IReadOnlyDictionary<int, string>? dictionarySuffixes = null)
    {
        var raw = System.Text.Encoding.Latin1.GetString(pdf);
        var tail = System.Text.RegularExpressions.Regex.Match(raw, @"startxref\n(\d+)\n%%EOF\n$");
        Assert.True(tail.Success);
        var xref = int.Parse(tail.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var rows = raw[xref..].Split('\n');
        var count = int.Parse(rows[1].Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
        var offsets = rows.Skip(3).Take(count - 1).Select(row => int.Parse(row[..10], System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        using var output = new MemoryStream();
        void Write(string value) => output.Write(System.Text.Encoding.Latin1.GetBytes(value));
        Write("%PDF-1.7\n%\u00e2\u00e3\u00cf\u00d3\n");
        var newOffsets = new long[offsets.Length];
        for (var i = 0; i < offsets.Length; i++)
        {
            newOffsets[i] = output.Position;
            if (replacements.TryGetValue(i + 1, out var body))
            {
                var suffix = dictionarySuffixes is not null && dictionarySuffixes.TryGetValue(i + 1, out var supplied) ? supplied : string.Empty;
                Write($"{i + 1} 0 obj\n<< /Length {body.Length}{suffix} >>\nstream\n{body}\nendstream\nendobj\n");
            }
            else Write(raw[offsets[i]..(i + 1 == offsets.Length ? xref : offsets[i + 1])]);
        }
        var newXref = output.Position;
        Write($"xref\n0 {count}\n0000000000 65535 f \n");
        foreach (var offset in newOffsets) Write($"{offset:0000000000} 00000 n \n");
        Write($"trailer\n<< /Size {count} /Root 1 0 R >>\nstartxref\n{newXref}\n%%EOF\n");
        return output.ToArray();
    }

    [Fact]
    public void OrderedContentArrayKeepsOneTextProgramAndSourceProvenance()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-ordered-content-array.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("ABA", text.Text);
        Assert.Equal(3, text.Glyphs.Count);
        Assert.Equal(46.68, text.Glyphs[1].Baseline.X, 8);
        Assert.Equal(52.98, text.Glyphs[2].Baseline.X, 8);
        Assert.Equal(4, text.Glyphs[0].SourceObject);
        Assert.Equal(11, text.Glyphs[1].SourceObject);
    }

    [Theory]
    [InlineData(452, false)]
    [InlineData(453, true)]
    public void NestedDecodedMappingIncludesLiveParentAcceptedBytes(int limit, bool admitted)
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        using var source = new MemoryStream(CompressLiteralStreams(literal, 4, 10), writable: false);
        using var document = PdfDocument.Open(source, new() { MaxLifetimeContentBytes = limit }, TestContext.Current.CancellationToken);
        if (admitted) Assert.Equal("H A!", document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text);
        else
        {
            var error = Assert.Throws<PdfException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Equal("ResourceLimitExceeded", error.Code);
            Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
            Assert.Equal("PDF-080", error.FeatureId);
            Assert.Equal("GetPageText", error.Operation);
        }
    }

    [Fact]
    public void FlateContentAndToUnicodeUseSharedBoundedDecodePath()
    {
        var literal = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        using var source = new MemoryStream(CompressLiteralStreams(literal, 4, 10), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("H A!", text.Text);
        Assert.Equal(4, text.Glyphs.Count);
        Assert.Equal(56.83, text.Glyphs[3].Baseline.X, 8);
        Assert.InRange(text.Glyphs[0].SourceOffset!.Value, 0, source.Length - 1);
    }

    private static byte[] CompressLiteralStreams(byte[] pdf, params int[] streamObjects)
    {
        var raw = System.Text.Encoding.Latin1.GetString(pdf);
        var tail = System.Text.RegularExpressions.Regex.Match(raw, @"startxref\n(\d+)\n%%EOF\n$");
        Assert.True(tail.Success);
        var xref = int.Parse(tail.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
        var rows = raw[xref..].Split('\n');
        var count = int.Parse(rows[1].Split(' ')[1], System.Globalization.CultureInfo.InvariantCulture);
        var offsets = rows.Skip(3).Take(count - 1).Select(row => int.Parse(row[..10], System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        using var output = new MemoryStream();
        void Write(string value) => output.Write(System.Text.Encoding.Latin1.GetBytes(value));
        Write("%PDF-1.7\n%\u00e2\u00e3\u00cf\u00d3\n");
        var newOffsets = new long[offsets.Length];
        for (var i = 0; i < offsets.Length; i++)
        {
            newOffsets[i] = output.Position;
            var end = i + 1 == offsets.Length ? xref : offsets[i + 1];
            var obj = raw[offsets[i]..end];
            if (!streamObjects.Contains(i + 1)) { Write(obj); continue; }
            var first = obj.IndexOf("\nstream\n", StringComparison.Ordinal) + 8;
            var length = int.Parse(System.Text.RegularExpressions.Regex.Match(obj, @"/Length (\d+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            using var encoded = new MemoryStream();
            using (var codec = new System.IO.Compression.ZLibStream(encoded, System.IO.Compression.CompressionLevel.SmallestSize, leaveOpen: true))
                codec.Write(pdf.AsSpan(offsets[i] + first, length));
            var header = System.Text.RegularExpressions.Regex.Replace(obj[..(first-8)],@"/Length \d+",$"/Length {encoded.Length}");
            Assert.DoesNotContain("/Filter",header,StringComparison.Ordinal);
            var close = header.LastIndexOf(">>",StringComparison.Ordinal);
            Assert.True(close >= 0);
            Write(header.Insert(close," /Filter /FlateDecode ")+"\nstream\n");
            encoded.Position = 0; encoded.CopyTo(output);
            Write("\nendstream\nendobj\n");
        }
        var newXref = output.Position;
        Write($"xref\n0 {count}\n0000000000 65535 f \n");
        foreach (var offset in newOffsets) Write($"{offset:0000000000} 00000 n \n");
        Write($"trailer\n<< /Size {count} /Root 1 0 R >>\nstartxref\n{newXref}\n%%EOF\n");
        return output.ToArray();
    }

    [Fact]
    public void RectangularCodespaceUsesPerByteMembershipWithoutCompressedRanks()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "type0-rectangular-codespace.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("ABCD", text.Text);
        Assert.Equal(new[] { 257, 258, 513, 514 }, text.Glyphs.Select(glyph => glyph.CharacterCode));
    }

    [Theory]
    [InlineData("type0-cross-byte-last-wins", "<0300> <0302> <0061>", "<0300> <0302> <00FF>")]
    [InlineData("type0-cross-byte-last-wins", "<0200> <0058>", "<0200> <D800>")]
    [InlineData("type0-cross-byte-last-wins", "2 beginbfrange", "3 beginbfrange")]
    [InlineData("type0-rectangular-codespace", "<0101> <0102> <0041>", "<0101> <0103> <0041>")]
    public void InvalidMappingsRefuseTypedMalformedWithoutChangingFixtureFraming(string fixture, string before, string after)
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", fixture + ".pdf"));
        var literal = System.Text.Encoding.Latin1.GetString(bytes);
        Assert.Equal(before.Length, after.Length);
        Assert.Equal(1, literal.Split(before, StringSplitOptions.None).Length - 1);
        using var source = new MemoryStream(System.Text.Encoding.Latin1.GetBytes(literal.Replace(before, after, StringComparison.Ordinal)), writable: false);
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("MalformedInput", error.Code);
        Assert.Equal("PDF-001", error.FeatureId);
        Assert.Equal("GetPageText", error.Operation);
    }

    [Fact]
    public void MappingBudgetsChargeOverwrittenAndExpandedEntries()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "type0-cross-byte-last-wins.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        // Four array entries, three scalar successors and one later overwrite consume8.
        var error = Assert.Throws<PdfException>(() => document.GetPageText(0, new() { MaxCMapEntries = 7 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxCMapEntries", error.LimitName);
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("GetPageText", error.Operation);
        Assert.Equal("ABXDabc", document.GetPageText(0, new() { MaxCMapEntries = 8 }, TestContext.Current.CancellationToken).Text);
    }

    [Fact]
    public void CrossByteSourceRangeUsesArrayRanksAndLaterMappingsWin()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "type0-cross-byte-last-wins.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("ABXDabc", text.Text);
        Assert.Equal(new[] { 510, 511, 512, 513, 768, 769, 770 }, text.Glyphs.Select(glyph => glyph.CharacterCode));
        Assert.Equal(7, text.Glyphs.Count);
        Assert.Equal(52.98, text.Glyphs[2].Baseline.X, 8);
        Assert.Equal(6.07, text.Glyphs[2].Advance.X, 8);
        Assert.Equal((6, 1), (text.Glyphs[6].Utf16Start, text.Glyphs[6].Utf16Length));
    }

    [Fact]
    public void IdentityHUsesTwoByteCodesAndDeclaredWidthRangeWithDefault1000()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "type0-width-range-default.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("HHH", text.Text);
        Assert.Equal(new[] { 1, 2, 3 }, text.Glyphs.Select(glyph => glyph.CharacterCode));
        Assert.Equal(47.15, text.Glyphs[1].Baseline.X, 8);
        Assert.Equal(54.3, text.Glyphs[2].Baseline.X, 8);
        Assert.Equal(10, text.Glyphs[2].Advance.X);
        Assert.Equal(new PdfTextPoint(64.3, 709.2), text.Glyphs[2].MetricQuad.TopRight);
    }

    [Fact]
    public void EmptyUnicodeDestinationKeepsGlyphAndDeclaredAdvanceWithoutUsingTextQuota()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-empty-destination.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, new() { MaxTextCodeUnits = 1 }, TestContext.Current.CancellationToken);
        Assert.Equal("A", text.Text);
        Assert.Equal(2, text.Glyphs.Count);
        Assert.Equal((1, 0), (text.Glyphs[1].Utf16Start, text.Glyphs[1].Utf16Length));
        Assert.Equal(66, text.Glyphs[1].CharacterCode);
        Assert.Equal(46.68, text.Glyphs[1].Baseline.X, 8);
        Assert.Equal(6.3, text.Glyphs[1].Advance.X, 8);
    }

    [Fact]
    public void OneSourceCodeRetainsLigatureAndSupplementaryUtf16SpansInInvisibleText()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-unicode-spans.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("Afi\U0001f600éABA", text.Text);
        Assert.Equal(9, text.Text.Length);
        Assert.Equal(5, text.Glyphs.Count);
        Assert.Equal((1, 2), (text.Glyphs[1].Utf16Start, text.Glyphs[1].Utf16Length));
        Assert.Equal((3, 2), (text.Glyphs[2].Utf16Start, text.Glyphs[2].Utf16Length));
        Assert.Equal((6, 3), (text.Glyphs[4].Utf16Start, text.Glyphs[4].Utf16Length));
        Assert.All(text.Glyphs, glyph => Assert.Equal(3, glyph.RenderingMode));
        Assert.Equal(52.98, text.Glyphs[2].Baseline.X, 8);
    }

    [Fact]
    public void IndirectEmptyResourcesNowAdmitDetachedEmptyText()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "indirect-resources.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(1, document.PageCount);
        Assert.Equal(string.Empty, text.Text);
        Assert.Empty(text.Glyphs);
    }

    [Theory]
    [InlineData(452, false)]
    [InlineData(453, true)]
    public void ContentLifetimeIncludesOpenAndExtractionAndCannotResetOnReparse(int limit, bool admitted)
    {
        // Independent literal streams: object4 has44 bytes, object10 has365 bytes.
        // Open44 + one selected content44 + ToUnicode365 =453 accepted bytes.
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        using var document = PdfDocument.Open(source, new PdfOpenOptions { MaxLifetimeContentBytes = limit }, TestContext.Current.CancellationToken);
        if (admitted)
        {
            Assert.Equal("H A!", document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text);
        }
        var error = Assert.Throws<PdfException>(() => document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("MaxLifetimeContentBytes", error.LimitName);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("GetPageText", error.Operation);
        using var fresh = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        using var reopened = PdfDocument.Open(fresh, new PdfOpenOptions { MaxLifetimeContentBytes = 453 }, TestContext.Current.CancellationToken);
        Assert.Equal("H A!", reopened.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken).Text);
    }

    [Fact]
    public void GlyphRefusalReturnsNoPartialResultAndAllowsFreshOperation()
    {
        using var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf"));
        using var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken);
        var error = Assert.Throws<PdfException>(() => document.GetPageText(0, new() { MaxGlyphs = 3 }, TestContext.Current.CancellationToken));
        Assert.Equal("MaxGlyphs", error.LimitName);
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal("GetPageText", error.Operation);
        Assert.Equal("H A!", document.GetPageText(0, new() { MaxGlyphs = 4 }, TestContext.Current.CancellationToken).Text);
    }

    [Fact]
    public void LiteralTrueTypeTextHasDetachedUnicodeAndDeclaredMetrics()
    {
        PdfPageText text;
        using (var source = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Fixtures", "I12", "simple-truetype-basic.pdf")))
        using (var document = PdfDocument.Open(source, cancellationToken: TestContext.Current.CancellationToken))
            text = document.GetPageText(0, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("H A!", text.Text);
        Assert.Equal(4, text.Glyphs.Count);
        var glyph = text.Glyphs[0];
        Assert.Equal(72, glyph.CharacterCode);
        Assert.Equal(0, glyph.Utf16Start);
        Assert.Equal(1, glyph.Utf16Length);
        Assert.Equal(new PdfTextPoint(40, 700), glyph.Baseline);
        Assert.Equal(7.15, glyph.Advance.X, 8);
        Assert.Equal(0, glyph.Advance.Y);
        Assert.Equal(new PdfTextPoint(40, 697.38), glyph.MetricQuad.BottomLeft);
        Assert.Equal(new PdfTextPoint(47.15, 709.2), glyph.MetricQuad.TopRight);
        Assert.Equal(new PdfTextPoint(56.83, 700), text.Glyphs[3].Baseline);
    }
}
