using System.Text;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private static async ValueTask WriteLinearizationAnchor(LinearizationCapture capture, int number,
        byte[] scratch, bool asynchronous)
    {
        var owner = capture.Owner; var budget = capture.Budget;
        var security = owner.saveEncryption;
        long payloadLength = security is null ? 0 : security.MeasureValue(0, true);
        int length = FormatLinearizationAnchorHeader(scratch, number, payloadLength);
        await Write(length).ConfigureAwait(false);
        if (security is not null)
        {
            if (owner.saveEncryptionCounting)
            {
                budget.Work(scratch.Length); Array.Clear(scratch);
                await Write(checked((int)payloadLength)).ConfigureAwait(false);
            }
            else
            {
                PdfEncryptionCipher? cipher = null; Exception? primary = null;
                try
                {
                    cipher = PdfEncryptionCipher.Create(security, 0, true);
                    await CipherBytes(cipher.InitializationVector).ConfigureAwait(false);
                    await CipherBytes(cipher.Finish()).ConfigureAwait(false);
                }
                catch (Exception error) { primary = error; throw; }
                finally { cipher?.Dispose(primary); }
            }
        }
        const string end = "\nendstream\nendobj\n";
        budget.Work(end.Length);
        length = Encoding.ASCII.GetBytes(end, scratch);
        await Write(length).ConfigureAwait(false);

        async ValueTask Write(int count)
        {
            if (asynchronous) await capture.Spool.WriteAsync(scratch.AsMemory(0, count), budget.Token).ConfigureAwait(false);
            else capture.Spool.Write(scratch.AsSpan(0, count));
        }
        async ValueTask CipherBytes(ReadOnlyMemory<byte> bytes)
        {
            if (asynchronous) await capture.Spool.WriteAsync(bytes, budget.Token).ConfigureAwait(false);
            else capture.Spool.Write(bytes.Span);
        }
    }

    private static int FormatLinearizationAnchorHeader(Span<byte> output, int id, long payloadLength)
    {
        Span<char> text = stackalloc char[128];
        int length = AppendNumber(text, 0, id, "D10");
        length = Append(text, length, " 0 obj\n<< /Length ");
        length = AppendNumber(text, length, payloadLength);
        length = Append(text, length, " >>\nstream\n");
        return Encoding.ASCII.GetBytes(text[..length], output);
    }
}
