using PdfLibrary;
using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace PdfLibrary.Core.Tests;

public sealed class IntegratedRegenerationTests
{
    [Fact]
    public void RegeneratesLetterInSeparateOutputUsingDetachedPageInformation()
    {
        using var outputA = new MemoryStream(4096);
        using var outputB = new MemoryStream(4096);
        Assert.NotSame(outputA, outputB);
        var token = TestContext.Current.CancellationToken;
        using (var builderA = PdfDocumentBuilder.Create())
        {
            builderA.AddPage(new PdfPageSize(612, 792));
            var reportA = builderA.Save(outputA,
                new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true }, token);
            Assert.Equal(1, reportA.PageCount);
            Assert.Equal(outputA.Length, reportA.BytesWritten);
            Assert.False(reportA.CleanupFailed);
        }
        var originalBytes = outputA.ToArray();
        Assert.InRange(originalBytes.Length, 1, 4096);
        outputA.Position = 0;
        PdfPageInfo info;
        using (var readerA = PdfDocument.Open(outputA,
            new PdfOpenOptions { MaxInputBytes = 4096, LeaveOpen = true }, token))
        {
            Assert.Equal(1, readerA.PageCount);
            info = readerA.GetPageInfo(0, token);
        }

        // This scenario regenerates only supported origin-zero whole-point geometry.
        Assert.Equal(0, info.PageIndex);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), info.MediaBox);
        var width = info.MediaBox.Right - info.MediaBox.Left;
        var height = info.MediaBox.Top - info.MediaBox.Bottom;
        Assert.Equal(Math.Truncate(width), width);
        Assert.Equal(Math.Truncate(height), height);
        using (var builderB = PdfDocumentBuilder.Create())
        {
            builderB.AddPage(new PdfPageSize(width, height));
            var reportB = builderB.Save(outputB,
                new PdfSaveOptions { MaxOutputBytes = 4096, LeaveOpen = true }, token);
            Assert.Equal(1, reportB.PageCount);
            Assert.Equal(outputB.Length, reportB.BytesWritten);
            Assert.False(reportB.CleanupFailed);
        }

        Assert.True(outputA.CanRead);
        Assert.True(outputB.CanRead);
        Assert.Equal(originalBytes, outputA.ToArray());
        var regeneratedBytes = outputB.ToArray();
        Assert.InRange(regeneratedBytes.Length, 1, 4096);
        using var independent = OracleDocument.Open(regeneratedBytes);
        Assert.Equal(1.7, independent.Version);
        Assert.False(independent.IsEncrypted);
        Assert.Equal(1, independent.NumberOfPages);
        var box = independent.GetPage(1).MediaBox.Bounds;
        Assert.Equal(0, box.Left);
        Assert.Equal(0, box.Bottom);
        Assert.Equal(612, box.Right);
        Assert.Equal(792, box.Top);
    }
}
