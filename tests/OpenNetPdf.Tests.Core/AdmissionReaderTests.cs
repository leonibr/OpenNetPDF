using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class AdmissionReaderTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("MaxIndirectObjects", 4, true)]
    [InlineData("MaxIndirectObjects", 3, false)]
    [InlineData("MaxReferenceTraversalDepth", 3, true)]
    [InlineData("MaxReferenceTraversalDepth", 2, false)]
    [InlineData("MaxAccountedStorageBytes", 1048576, true)]
    [InlineData("MaxAccountedStorageBytes", 4095, false)]
    public void LiteralAdmissionBoundaryIsInclusive(string limit, long value, bool succeeds)
    {
        var options = limit switch
        {
            "MaxIndirectObjects" => new PdfOpenOptions { MaxIndirectObjects = checked((int)value) },
            "MaxReferenceTraversalDepth" => new PdfOpenOptions { MaxReferenceTraversalDepth = checked((int)value) },
            "MaxAccountedStorageBytes" => new PdfOpenOptions { MaxAccountedStorageBytes = value },
            _ => throw new ArgumentException("Unknown test boundary", nameof(limit))
        };
        using var source = FreshSource();
        if (succeeds)
        {
            using var document = PdfDocument.Open(source, options, TestContext.Current.CancellationToken);
            AssertLetter(document);
        }
        else
        {
            var error = Assert.Throws<PdfException>(() => PdfDocument.Open(source, options, TestContext.Current.CancellationToken));
            AssertLimit(error, limit, "Open", source.Length);
        }
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void ObservedWorkBoundaryIsInclusive(bool lifetime, bool succeeds)
    {
        var limit = lifetime ? "MaxLifetimeWork" : "MaxWorkPerOperation";
        var ceiling = lifetime ? new PdfOpenOptions().MaxLifetimeWork : new PdfOpenOptions().MaxWorkPerOperation;
        var trials = 0;
        (int Completed, PdfException? Error) Trial(long value)
        {
            Assert.InRange(++trials, 1, 32);
            return Observe(value, lifetime, limit);
        }
        Assert.NotNull(Trial(1).Error);
        Assert.Null(Trial(ceiling).Error);
        long low = 1, high = ceiling;
        while (high - low > 1)
        {
            var middle = checked(low + (high - low) / 2);
            if (Trial(middle).Error is null) high = middle;
            else low = middle;
        }
        Assert.InRange(high, 2, ceiling);
        var calibrationTrials = trials;
        var finalBudget = succeeds ? high : high - 1;
        var final = Trial(finalBudget);
        if (succeeds)
        {
            Assert.Null(final.Error);
            Assert.Equal(lifetime ? 3 : 2, final.Completed);
        }
        else
        {
            Assert.NotNull(final.Error);
            Assert.Equal(lifetime ? 2 : 0, final.Completed);
        }
        output.WriteLine($"{limit}: observed N={high}; calibration trials={calibrationTrials}; final budget={finalBudget}; completed public calls={final.Completed}; failure={final.Error?.Code}/{final.Error?.Operation}/{final.Error?.LimitName}");
    }

    private static (int Completed, PdfException? Error) Observe(long value, bool lifetime, string limit)
    {
        var options = lifetime ? new PdfOpenOptions { MaxLifetimeWork = value } : new PdfOpenOptions { MaxWorkPerOperation = value };
        using var source = FreshSource();
        var completed = 0;
        PdfDocument? document = null;
        try
        {
            document = PdfDocument.Open(source, options, TestContext.Current.CancellationToken);
            completed++;
            Assert.Equal(1, document.PageCount);
            for (var i = 0; i < (lifetime ? 2 : 1); i++)
            {
                Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
                completed++;
            }
            return (completed, null);
        }
        catch (PdfException error)
        {
            AssertLimit(error, limit, completed == 0 ? "Open" : "GetPageInfo", source.Length);
            return (completed, error);
        }
        finally { document?.Dispose(); }
    }

    private static MemoryStream FreshSource() => new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "blank-letter.pdf")));
    private static void AssertLetter(PdfDocument document)
    {
        Assert.Equal(1, document.PageCount);
        Assert.Equal(new PdfPageBox(0, 0, 612, 792), document.GetPageInfo(0, TestContext.Current.CancellationToken).MediaBox);
    }
    private static void AssertLimit(PdfException error, string limit, string operation, long length)
    {
        Assert.Equal("ResourceLimitExceeded", error.Code);
        Assert.Equal("PDF-080", error.FeatureId);
        Assert.Equal(operation, error.Operation);
        Assert.Equal(limit, error.LimitName);
        if (error.SourceOffset is long offset) Assert.InRange(offset, 0, length - 1);
    }
}
