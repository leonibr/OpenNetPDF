using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using OpenNetPdf;
using Xunit;
using OracleDocument = UglyToad.PdfPig.PdfDocument;

namespace OpenNetPdf.Tests.Core;

public sealed class ClassicOutputStructureTests
{
    [Theory]
    [InlineData(612, 792)]
    [InlineData(1, 1)]
    [InlineData(14400, 14400)]
    public void ClassicOffsetsReferencesAndReportDescribeActualOutput(int width, int height)
    {
        var previousCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar-SA");
            using var builder = PdfDocumentBuilder.Create();
            builder.AddPage(new PdfPageSize(width, height));
            using var output = new MemoryStream();
            var report = builder.Save(output, cancellationToken: TestContext.Current.CancellationToken);
            var bytes = output.ToArray();
            Assert.Equal(bytes.LongLength, report.BytesWritten);
            Assert.Equal(1, report.PageCount);
            Assert.All(bytes, value => Assert.InRange(value, (byte)0, (byte)127));
            var text = Encoding.ASCII.GetString(bytes);
            Assert.Matches(@"\A%PDF-1\.7(?:\r\n|\r|\n)", text);

            var tail = Regex.Match(text, @"startxref\s+(?<offset>[0-9]+)\s+%%EOF\s*\z");
            Assert.True(tail.Success, "The complete file ends with startxref and EOF.");
            var xrefOffset = int.Parse(tail.Groups["offset"].Value, CultureInfo.InvariantCulture);
            Assert.InRange(xrefOffset, 0, bytes.Length - 4);
            Assert.Equal("xref", text.Substring(xrefOffset, 4));

            var trailer = Regex.Match(text[xrefOffset..], @"trailer\s*<<(?<dictionary>.*?)>>\s*startxref", RegexOptions.Singleline);
            Assert.True(trailer.Success);
            var dictionary = trailer.Groups["dictionary"].Value;
            var root = Regex.Match(dictionary, @"/Root\s+(?<id>[0-9]+)\s+(?<generation>[0-9]+)\s+R\b");
            var size = Regex.Match(dictionary, @"/Size\s+(?<count>[0-9]+)\b");
            Assert.True(root.Success);
            Assert.True(size.Success);

            var table = text.Substring(xrefOffset, trailer.Index);
            var subsection = Regex.Match(table, @"\Axref\s+(?<first>[0-9]+)\s+(?<count>[0-9]+)\s+");
            Assert.True(subsection.Success);
            Assert.Equal("0", subsection.Groups["first"].Value);
            var entryCount = int.Parse(subsection.Groups["count"].Value, CultureInfo.InvariantCulture);
            Assert.Equal(entryCount, int.Parse(size.Groups["count"].Value, CultureInfo.InvariantCulture));
            var records = Regex.Matches(table[subsection.Length..], @"(?<offset>[0-9]{10}) (?<generation>[0-9]{5}) (?<state>[nf])(?: \n| \r|\r\n)");
            Assert.Equal(entryCount, records.Count);
            Assert.Equal(entryCount * 20, table.Length - subsection.Length);
            Assert.All(records.Cast<Match>(), record => Assert.Equal(20, record.Length));
            Assert.Equal("f", records[0].Groups["state"].Value);
            Assert.Equal("65535", records[0].Groups["generation"].Value);
            Assert.Equal("0000000000", records[0].Groups["offset"].Value);

            var objects = Regex.Matches(text[..xrefOffset], @"(?<id>[0-9]+)\s+(?<generation>[0-9]+)\s+obj\s+(?<body>.*?)\s+endobj", RegexOptions.Singleline);
            Assert.Equal(3, objects.Count);
            Assert.Equal(3, records.Cast<Match>().Count(record => record.Groups["state"].Value == "n"));
            foreach (Match item in objects)
            {
                var id = int.Parse(item.Groups["id"].Value, CultureInfo.InvariantCulture);
                Assert.InRange(id, 1, entryCount - 1);
                var record = records[id];
                Assert.Equal("n", record.Groups["state"].Value);
                Assert.Equal(item.Index, int.Parse(record.Groups["offset"].Value, CultureInfo.InvariantCulture));
                Assert.Equal(int.Parse(item.Groups["generation"].Value, CultureInfo.InvariantCulture),
                    int.Parse(record.Groups["generation"].Value, CultureInfo.InvariantCulture));
            }

            var catalog = objects.Cast<Match>().Single(item =>
                item.Groups["id"].Value == root.Groups["id"].Value &&
                item.Groups["generation"].Value == root.Groups["generation"].Value);
            Assert.Matches(@"/Type\s*/Catalog\b", catalog.Groups["body"].Value);
            var pagesReference = Regex.Match(catalog.Groups["body"].Value, @"/Pages\s+(?<id>[0-9]+)\s+(?<generation>[0-9]+)\s+R\b");
            Assert.True(pagesReference.Success);
            var pages = objects.Cast<Match>().Single(item =>
                item.Groups["id"].Value == pagesReference.Groups["id"].Value &&
                item.Groups["generation"].Value == pagesReference.Groups["generation"].Value);
            Assert.Matches(@"/Type\s*/Pages\b", pages.Groups["body"].Value);
            Assert.Matches(@"/Count\s+1\b", pages.Groups["body"].Value);
            var kid = Regex.Match(pages.Groups["body"].Value, @"/Kids\s*\[\s*(?<id>[0-9]+)\s+(?<generation>[0-9]+)\s+R\s*\]");
            Assert.True(kid.Success);
            var page = objects.Cast<Match>().Single(item =>
                item.Groups["id"].Value == kid.Groups["id"].Value &&
                item.Groups["generation"].Value == kid.Groups["generation"].Value);
            Assert.Matches(@"/Type\s*/Page\b", page.Groups["body"].Value);
            var parent = Regex.Match(page.Groups["body"].Value, @"/Parent\s+(?<id>[0-9]+)\s+(?<generation>[0-9]+)\s+R\b");
            Assert.True(parent.Success);
            Assert.Equal(pagesReference.Groups["id"].Value, parent.Groups["id"].Value);
            Assert.Equal(pagesReference.Groups["generation"].Value, parent.Groups["generation"].Value);
            Assert.Matches(@"/Resources\s*<<\s*>>", page.Groups["body"].Value);
            Assert.DoesNotContain("/Contents", page.Groups["body"].Value);
            var mediaBox = Regex.Match(page.Groups["body"].Value,
                @"/MediaBox\s*\[\s*0\s+0\s+(?<width>[0-9]+)\s+(?<height>[0-9]+)\s*\]");
            Assert.True(mediaBox.Success);
            Assert.Equal(width, int.Parse(mediaBox.Groups["width"].Value, CultureInfo.InvariantCulture));
            Assert.Equal(height, int.Parse(mediaBox.Groups["height"].Value, CultureInfo.InvariantCulture));

            using var document = OracleDocument.Open(bytes);
            Assert.Equal(1, document.NumberOfPages);
            var box = document.GetPage(1).MediaBox.Bounds;
            Assert.Equal(0d, box.Left);
            Assert.Equal(0d, box.Bottom);
            Assert.Equal((double)width, box.Right);
            Assert.Equal((double)height, box.Top);
        }
        finally { CultureInfo.CurrentCulture = previousCulture; }
    }
}
