using Xunit;

namespace OpenNetPdf.Tests.Core;

public sealed class PdfLengthTests
{
    [Fact]
    public void NamedConversionsReturnPdfPoints()
    {
        Assert.Equal(36m, PdfLength.FromInches(0.5m));
        Assert.Equal(28.346457m, PdfLength.FromCentimeters(1m));
        Assert.Equal(2.834646m, PdfLength.FromMillimeters(1m));
        Assert.Equal(2834.645669m, PdfLength.FromMeters(1m));
        Assert.Equal(72m, PdfLength.FromCssPixels(96m));
        Assert.Equal(18m, PdfLength.FromPicas(1.5m));
    }

    [Fact]
    public void NamedPageSizesMatchPortraitDimensions()
    {
        Assert.Equal(new PdfPageSize(612, 792), PdfPageSize.Letter);
        Assert.Equal(new PdfPageSize(595, 842), PdfPageSize.A4);
    }

    [Fact]
    public void CustomPageSizesRoundDirectlyToWholePoints()
    {
        Assert.Equal(PdfPageSize.A4, PdfLength.ToPageSize(210m, 297m, PdfLengthUnit.Millimeters));
        Assert.Equal(new PdfPageSize(101, 200), PdfLength.ToPageSize(100.5000001m, 200.4999999m, PdfLengthUnit.Points));
    }

    [Fact]
    public void ConstantsDescribeTheSamePhysicalInch()
    {
        Assert.Equal(72m, PdfLength.PointsPerInch);
        Assert.Equal(96m, PdfLength.CssPixelsPerInch);
        Assert.Equal(12m, PdfLength.PointsPerPica);
        Assert.Equal(0.75m, PdfLength.PointsPerCssPixel);
        Assert.Equal(100m, PdfLength.CentimetersPerMeter);
        Assert.Equal(2.54m, PdfLength.CentimetersPerInch);
        Assert.Equal(25.4m, PdfLength.MillimetersPerInch);
        Assert.Equal(PdfLength.PointsPerInch, PdfLength.FromCentimeters(PdfLength.CentimetersPerInch));
        Assert.Equal(PdfLength.PointsPerInch, PdfLength.FromMillimeters(PdfLength.MillimetersPerInch));
        Assert.Equal(PdfLength.PointsPerInch, PdfLength.FromCssPixels(PdfLength.CssPixelsPerInch));
    }

    [Fact]
    public void NamedPaperSizesMatchTheirPhysicalDimensions()
    {
        var sizes = new (PdfPageSize Size, decimal Width, decimal Height)[]
        {
            (PdfPageSize.A0, 841, 1189), (PdfPageSize.A1, 594, 841),
            (PdfPageSize.A2, 420, 594), (PdfPageSize.A3, 297, 420),
            (PdfPageSize.A4, 210, 297), (PdfPageSize.A5, 148, 210), (PdfPageSize.A6, 105, 148)
        };
        foreach (var (size, width, height) in sizes)
            Assert.Equal(size, PdfLength.ToPageSize(width, height, PdfLengthUnit.Millimeters));
        Assert.Equal(PdfPageSize.Letter, PdfLength.ToPageSize(8.5m, 11, PdfLengthUnit.Inches));
        Assert.Equal(PdfPageSize.Legal, PdfLength.ToPageSize(8.5m, 14, PdfLengthUnit.Inches));
        Assert.Equal(PdfPageSize.Tabloid, PdfLength.ToPageSize(11, 17, PdfLengthUnit.Inches));
        Assert.Equal(PdfPageSize.Ledger, PdfLength.ToPageSize(17, 11, PdfLengthUnit.Inches));
    }

    [Fact]
    public void OffsetsAndMidpointsPreserveSignedValuesAndRoundToEven()
    {
        Assert.Equal(-36m, PdfLength.FromInches(-0.5m));
        Assert.Equal(0m, PdfLength.FromMeters(0));
        Assert.Equal(1.123456m, PdfLength.ToPoints(1.1234565m, PdfLengthUnit.Points));
        Assert.Equal(1.123458m, PdfLength.ToPoints(1.1234575m, PdfLengthUnit.Points));
        Assert.Equal(new PdfPageSize(100, 202), PdfLength.ToPageSize(100.5m, 201.5m, PdfLengthUnit.Points));
    }

    [Fact]
    public void InvalidUnitAndOverflowAreReported()
    {
        var unknown = (PdfLengthUnit)999;
        Assert.Throws<ArgumentOutOfRangeException>("unit", () => PdfLength.ToPoints(1, unknown));
        Assert.Throws<ArgumentOutOfRangeException>("unit", () => PdfLength.ToPageSize(1, 2, unknown));
        Assert.Throws<OverflowException>(() => PdfLength.FromInches(decimal.MaxValue));
    }
}
