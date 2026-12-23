using System.Text;
using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace PdfLibrary.Core.Tests;

public sealed class VectorWriterTests
{
    [Theory]
    [InlineData(PdfFillRule.Nonzero, "nested-nonzero")]
    [InlineData(PdfFillRule.EvenOdd, "nested-evenodd")]
    public void SameDirectionNestedSquaresRetainSelectedFillRule(PdfFillRule rule, string name)
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        var token = TestContext.Current.CancellationToken;
        Rectangle(page, 10, 10, 90, 90, token); Rectangle(page, 30, 30, 70, 70, token);
        page.Fill(rule, token);
        using var output = new MemoryStream(); builder.Save(output, new PdfSaveOptions { MaxOutputBytes = 4096 }, token);
        Assert.Contains(rule == PdfFillRule.Nonzero ? "h\nf\n" : "h\nf*\n", Encoding.ASCII.GetString(output.ToArray()));
        using var oracle = OracleDocument.Open(output.ToArray()); Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Top);
        RetainVisualArtifact(name, output.ToArray());
    }

    [Fact]
    public void GraphicsStateRestoreAllowsMarkOutsidePriorClip()
    {
        using var builder = PdfDocumentBuilder.Create(); var page = builder.AddPage(new PdfPageSize(100, 100));
        var token = TestContext.Current.CancellationToken;
        page.SaveGraphicsState(token); Rectangle(page, 10, 10, 30, 30, token); page.Clip(PdfFillRule.Nonzero, token);
        Rectangle(page, 0, 0, 100, 100, token); page.Fill(PdfFillRule.Nonzero, token); page.RestoreGraphicsState(token);
        Rectangle(page, 60, 60, 80, 80, token); page.Fill(PdfFillRule.Nonzero, token);
        using var output = new MemoryStream(); builder.Save(output, new PdfSaveOptions { MaxOutputBytes = 4096 }, token);
        Assert.Contains("Q\n60 60 m\n", Encoding.ASCII.GetString(output.ToArray()));
        using var oracle = OracleDocument.Open(output.ToArray()); Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Top);
        RetainVisualArtifact("clip-restored", output.ToArray());
    }

    [Fact]
    public void TranslationThenScaleRetainsPdfConcatenationOrder()
    {
        using var builder = PdfDocumentBuilder.Create(); var page = builder.AddPage(new PdfPageSize(100, 150));
        var token = TestContext.Current.CancellationToken;
        page.Transform(1, 0, 0, 1, 10, 20, token); page.Transform(2, 0, 0, 3, 0, 0, token);
        page.MoveTo(10, 10, token); page.LineTo(30, 10, token); page.LineTo(30, 30, token); page.Fill(PdfFillRule.Nonzero, token);
        using var output = new MemoryStream(); builder.Save(output, new PdfSaveOptions { MaxOutputBytes = 4096 }, token);
        Assert.Contains("1 0 0 1 10 20 cm\n2 0 0 3 0 0 cm\n10 10 m\n", Encoding.ASCII.GetString(output.ToArray()));
        using var oracle = OracleDocument.Open(output.ToArray()); Assert.Equal(150, oracle.GetPage(1).MediaBox.Bounds.Top);
        RetainVisualArtifact("composed-transform", output.ToArray());
    }

    private static void Rectangle(PdfPageBuilder page, decimal left, decimal bottom, decimal right, decimal top, CancellationToken token)
    {
        page.MoveTo(left, bottom, token); page.LineTo(right, bottom, token);
        page.LineTo(right, top, token); page.LineTo(left, top, token); page.ClosePath(token);
    }
    [Fact]
    public void SixFractionalDigitsTrimZerosAndNegativeZeroUsesCanonicalAscii()
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        page.MoveTo(new decimal(0, 0, 0, true, 6), -0.000001m, TestContext.Current.CancellationToken);
        page.LineTo(1.230000m, -1000000m, TestContext.Current.CancellationToken);
        page.EndPath(TestContext.Current.CancellationToken);
        using var output = new MemoryStream(); builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Contains("0 -0.000001 m\n1.23 -1000000 l\nn\n", System.Text.Encoding.ASCII.GetString(output.ToArray()));
    }
    [Fact]
    public void ClipTerminatesPathAtomicallyAndEndPathClearsUnpaintedPath()
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        var token = TestContext.Current.CancellationToken;
        page.SaveGraphicsState(token);
        page.MoveTo(10, 10, token); page.LineTo(30, 10, token); page.LineTo(30, 30, token); page.LineTo(10, 30, token);
        page.Clip(PdfFillRule.EvenOdd, token);
        page.MoveTo(0, 0, token); page.LineTo(100, 0, token); page.LineTo(100, 100, token); page.LineTo(0, 100, token);
        page.Fill(PdfFillRule.EvenOdd, token); page.RestoreGraphicsState(token);
        page.MoveTo(50, 50, token); page.EndPath(token);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { MaxOutputBytes = 4096 }, token);
        var text = Encoding.ASCII.GetString(output.ToArray());
        Assert.Contains("10 30 l\nW* n\n0 0 m\n", text);
        Assert.Contains("f*\nQ\n50 50 m\nn\n", text);
        using var oracle = OracleDocument.Open(output.ToArray());
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Right);
        RetainVisualArtifact("clipped-fill", output.ToArray());
    }
    [Fact]
    public void TransformAndBalancedStateStreamDeclaredMatrixWithoutPretransformingPoints()
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(400, 400));
        var token = TestContext.Current.CancellationToken;
        page.SaveGraphicsState(token);
        page.Transform(2, 0, 0, 3, 100, 200, token);
        page.MoveTo(10, 10, token); page.LineTo(50, 10, token); page.LineTo(50, 40, token);
        page.Fill(PdfFillRule.Nonzero, token);
        page.RestoreGraphicsState(token);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { MaxOutputBytes = 4096 }, token);
        Assert.Contains("q\n2 0 0 3 100 200 cm\n10 10 m\n50 10 l\n50 40 l\nf\nQ\n", Encoding.ASCII.GetString(output.ToArray()));
        using var oracle = OracleDocument.Open(output.ToArray());
        Assert.Equal(400, oracle.GetPage(1).MediaBox.Bounds.Top);
        RetainVisualArtifact("transformed-triangle", output.ToArray());
    }
    [Fact]
    public void CubicStrokeRetainsSixLiteralControlCoordinates()
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        var token = TestContext.Current.CancellationToken;
        page.MoveTo(10, 10, token);
        page.CurveTo(10, 70, 70, 70, 70, 10, token);
        page.Stroke(token);
        using var output = new MemoryStream();
        builder.Save(output, new PdfSaveOptions { MaxOutputBytes = 4096 }, token);
        Assert.Contains("10 10 m\n10 70 70 70 70 10 c\nS\n", Encoding.ASCII.GetString(output.ToArray()));
        using var oracle = OracleDocument.Open(output.ToArray());
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Top);
        RetainVisualArtifact("cubic-stroke", output.ToArray());
    }
    [Fact]
    public void RectangleHasLiteralThirtySixByteStreamAndIndependentPageGeometry()
    {
        using var builder = PdfDocumentBuilder.Create();
        var page = builder.AddPage(new PdfPageSize(100, 100));
        var token = TestContext.Current.CancellationToken;
        page.MoveTo(10, 10, token);
        page.LineTo(30, 10, token);
        page.LineTo(30, 30, token);
        page.LineTo(10, 30, token);
        page.ClosePath(token);
        page.Fill(PdfFillRule.Nonzero, token);
        using var output = new MemoryStream();
        var report = builder.Save(output, new PdfSaveOptions { MaxOutputBytes = 4096 }, token);
        var bytes = output.ToArray();
        var text = Encoding.ASCII.GetString(bytes);
        Assert.Contains("/Contents 4 0 R", text);
        Assert.Contains("4 0 obj\n<< /Length 36 >>\nstream\n10 10 m\n30 10 l\n30 30 l\n10 30 l\nh\nf\n\nendstream\nendobj\n", text);
        Assert.Contains("xref\n0 5\n", text);
        Assert.Contains("/Size 5 /Root 1 0 R", text);
        Assert.Equal(bytes.Length, report.BytesWritten);
        using var oracle = OracleDocument.Open(bytes);
        Assert.Equal(1, oracle.NumberOfPages);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Right);
        Assert.Equal(100, oracle.GetPage(1).MediaBox.Bounds.Top);
        RetainVisualArtifact("rectangle", bytes);
    }

    private static readonly object CaptureLock = new();
    private static string? captureRoot;

    private static void RetainVisualArtifact(string name, byte[] bytes)
    {
        if (Environment.GetEnvironmentVariable("PDFLIBRARY_VECTOR_VISUAL_CAPTURE") != "1") return;
        Assert.InRange(bytes.Length, 1, 65_536);
        lock (CaptureLock)
        {
            var repository = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../"));
            if (captureRoot is null)
            {
                captureRoot = Path.Combine(repository, "docs/implementation/evidence", "I05-product-vector-" + Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(captureRoot);
                var archived = Path.Combine(captureRoot, "source"); Directory.CreateDirectory(archived);
                var identities = new List<object>();
                foreach (var source in Directory.GetFiles(Path.Combine(repository, "src/PdfLibrary.Core"), "*.cs").Order())
                {
                    var data = File.ReadAllBytes(source);
                    File.WriteAllBytes(Path.Combine(archived, Path.GetFileName(source)), data);
                    identities.Add(new { path = Path.GetRelativePath(repository, source), bytes = data.Length,
                        sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data)) });
                }
                var assembly = File.ReadAllBytes(typeof(PdfDocumentBuilder).Assembly.Location);
                var captureSource = File.ReadAllBytes(Path.Combine(repository, "tests/PdfLibrary.Core.Tests/VectorWriterTests.cs"));
                using var identityOutput = new FileStream(Path.Combine(captureRoot, "capture-identity.json"), FileMode.CreateNew);
                System.Text.Json.JsonSerializer.Serialize(identityOutput, new { status = "opt-in test artifact capture; original public writer workflows",
                    coreAssemblyBytes = assembly.Length, coreAssemblySha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(assembly)),
                    captureSourceSha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(captureSource)), sources = identities,
                    licenseStatus = "Internal artifacts; product redistribution license undecided" });
            }
            using var pdf = new FileStream(Path.Combine(captureRoot, "product-" + name + ".pdf"), FileMode.CreateNew);
            pdf.Write(bytes);
            using var proof = new FileStream(Path.Combine(captureRoot, "product-" + name + ".json"), FileMode.CreateNew);
            System.Text.Json.JsonSerializer.Serialize(proof, new { bytes = bytes.Length,
                sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)), creator = "AM",
                origin = "Public writer output, expectations independently literal; no renderer yet" });
        }
    }
}
