using System.Security.Cryptography;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private static void PreflightLinearizationScratch(PdfLinearizationSpool spool, PdfLinearizationBudget budget)
    {
        if (!spool.UsedExternalScratch) return;
        budget.Reserve(1088, wipe: true); byte[]? bytes = null;
        try
        {
            bytes = new byte[1024]; spool.Position = 0;
            int count = (int)Math.Min(1024, spool.Length), read = spool.Read(bytes.AsSpan(0, count));
            if (read != count) throw new IOException("Scratch ended before its frozen extent.");
            spool.Position = 0;
        }
        finally { if (bytes is not null) CryptographicOperations.ZeroMemory(bytes); budget.Release(1088); }
    }

    private static async ValueTask PreflightLinearizationScratchAsync(PdfLinearizationSpool spool, PdfLinearizationBudget budget)
    {
        if (!spool.UsedExternalScratch) return;
        budget.Reserve(1088, wipe: true); byte[]? bytes = null;
        try
        {
            bytes = new byte[1024]; spool.Position = 0;
            int count = (int)Math.Min(1024, spool.Length);
            int read = await spool.ReadAsync(bytes.AsMemory(0, count), budget.Token).ConfigureAwait(false);
            if (read != count) throw new IOException("Scratch ended before its frozen extent.");
            spool.Position = 0;
        }
        finally { if (bytes is not null) CryptographicOperations.ZeroMemory(bytes); budget.Release(1088); }
    }
}
