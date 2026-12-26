using System.Globalization;
using System.Text;

namespace OpenNetPdf.Samples.Web;

internal static partial class SignatureEmbeddedEvidenceSample
{
    // A bounded original fixture suffix writer, not a production PDF backend.
    // Every reference is an original producer fact or this writer's allocation.
    private sealed class AppendWriter : IDisposable
    {
        private readonly byte[] backing = new byte[65536];
        private readonly MemoryStream output;
        private readonly SignatureIntegritySample.ProducerFacts facts;
        private readonly CancellationToken token;
        private readonly SortedDictionary<int, long> objects = [];
        private int next;
        private long previous;
        internal readonly List<long> RevisionLengths = [];
        internal AppendWriter(byte[] prefix, SignatureIntegritySample.ProducerFacts facts, CancellationToken token)
        {
            this.facts = facts; this.token = token; next = facts.NextObject; previous = facts.XrefOffset;
            output = new(backing, writable: true); output.SetLength(0); Raw(prefix); RevisionLengths.Add(output.Length);
        }
        internal int Allocate() { token.ThrowIfCancellationRequested(); if (next >= 64) throw new InvalidOperationException("The fixed append object cap was exceeded."); return next++; }
        internal void Text(string value)
        {
            token.ThrowIfCancellationRequested();
            if (value.Length > backing.Length - output.Position) throw new InvalidOperationException("The fixed evidence input cap was exceeded.");
            byte[] bytes = Encoding.ASCII.GetBytes(value);
            try { Raw(bytes); } finally { Array.Clear(bytes); }
        }
        private static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);
        private void Raw(ReadOnlySpan<byte> bytes)
        {
            token.ThrowIfCancellationRequested();
            if (bytes.Length > backing.Length - output.Position) throw new InvalidOperationException("The fixed evidence input cap was exceeded.");
            output.Write(bytes);
        }
        private void Begin(int number)
        {
            if (objects.Count >= 32 || !objects.TryAdd(number, output.Position)) throw new InvalidOperationException("The fixed revision redefined an object twice.");
            Text(Number(number) + " " + Number(facts.Generation) + " obj\n");
        }
        internal void Object(int number, string body) { Begin(number); Text(body + "\nendobj\n"); }
        internal void Stream(int number, ReadOnlySpan<byte> bytes, string entries = "")
        {
            Begin(number); Text("<< /Length " + Number(bytes.Length) + entries + " >>\nstream\n"); Raw(bytes); Text("\nendstream\nendobj\n");
        }
        internal void Catalog(int? dss, string extension)
        { Object(facts.RootObject, "<< " + facts.CatalogEntries + extension + (dss is { } value ? " /DSS " + Number(value) + " 0 R" : "") + " >>"); }
        internal void Revision()
        {
            long xref = output.Position; Text("xref\n");
            foreach (var item in objects) Text(Number(item.Key) + " 1\n" + item.Value.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n");
            Text("trailer\n<< /Size " + Number(next) + " /Root " + Number(facts.RootObject) + " 0 R /Info " + Number(facts.InfoObject)
                + " 0 R /Prev " + Number(previous) + " >>\nstartxref\n" + Number(xref) + "\n%%EOF\n");
            previous = xref; objects.Clear(); RevisionLengths.Add(output.Length);
        }
        internal byte[] Finish() { token.ThrowIfCancellationRequested(); return output.ToArray(); }
        public void Dispose() { try { output.Dispose(); } finally { Array.Clear(backing); objects.Clear(); } }
    }
}
