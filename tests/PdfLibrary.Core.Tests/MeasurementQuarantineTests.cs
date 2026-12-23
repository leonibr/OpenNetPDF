using Xunit;

namespace PdfLibrary.Core.Tests;

public sealed class MeasurementQuarantineTests
{
    [Fact]
    public async Task QuarantinedFixtureStartupCreatesNoExperimentDirectory()
    {
        var ascii = new AsciiSummaryFixture();
        var flate = new FlateSummaryFixture();
        var text = new TextSummaryFixture();
        var objects = new ObjectSummaryFixture();
        var revisions = new RevisionSummaryFixture();
        var xref = new XrefSummaryFixture();
        var fixtures = new (IAsyncLifetime Lifetime, string Directory)[]
        {
            (ascii, ascii.DirectoryPath),
            (flate, flate.DirectoryPath),
            (text, text.DirectoryPath),
            (objects, objects.DirectoryPath),
            (revisions, revisions.DirectoryPath),
            (xref, xref.DirectoryPath)
        };

        foreach (var (fixture, directory) in fixtures)
        {
            Assert.False(Directory.Exists(directory));
            try
            {
                await fixture.InitializeAsync();
                Assert.False(Directory.Exists(directory));
            }
            finally
            {
                await fixture.DisposeAsync();
            }
            Assert.False(Directory.Exists(directory));
        }
    }
}
