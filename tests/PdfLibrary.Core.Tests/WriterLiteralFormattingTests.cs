using System.Text;
using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class WriterLiteralFormattingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SavePreservesIndependentlyWorkedAsciiFragments(bool maximum)
    {
        // Fixed independently worked syntax: object starts 9,58,115; page lengths88/92;
        // xref starts203/207; total346/350. No expected offset is read from production.
        string[] expected = [
            "%PDF-1.7\n",
            "1 0 obj\n<< /Type /Catalog /Pages 2 0 R",
            " >>\nendobj\n",
            "2 0 obj\n<< /Type /Pages /Kids [3 0 R] /Count 1 >>\nendobj\n",
            maximum
                ? "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 14400 14400] /Resources << >> >>\nendobj\n"
                : "3 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Resources << >> >>\nendobj\n",
            "xref\n0 4\n", "0000000000 65535 f \n", "0000000009 00000 n \n",
            "0000000058 00000 n \n", "0000000115 00000 n \n",
            maximum
                ? "trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n207\n%%EOF\n"
                : "trailer\n<< /Size 4 /Root 1 0 R >>\nstartxref\n203\n%%EOF\n"
        ];
        using var builder = PdfDocumentBuilder.Create();
        builder.AddPage(maximum ? new PdfPageSize(14400, 14400) : new PdfPageSize(612, 792));
        using var output = new FragmentDestination();
        var report = builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(expected, output.Fragments);
        Assert.Equal(Encoding.ASCII.GetBytes(string.Concat(expected)), output.ToArray());
        Assert.Equal(maximum ? 350 : 346, report.BytesWritten);
    }

    private sealed class FragmentDestination : MemoryStream
    {
        public List<string> Fragments { get; } = [];
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            Fragments.Add(Encoding.ASCII.GetString(buffer));
            base.Write(buffer);
        }
    }
}
