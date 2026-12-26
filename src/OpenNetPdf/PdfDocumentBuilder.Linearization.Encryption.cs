using System.Security.Cryptography;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Borrows the one enclosing Save context; neither capture nor layout owns
    // credentials, keys or a second descriptor.
    private sealed record LinearizationProtection(PdfEncryptionContext Context, int DescriptorOriginal,
        bool Counting, bool ProjectionOnly);

    private void BindLinearizationProtection(LinearizationCapture capture, bool counting, bool projectionOnly = false)
    {
        if (saveEncryption is not { } context) return;
        if (saveEncryptionObject <= 0 || projectionOnly && !counting)
            throw new InvalidOperationException("Linearized protection requires a numbered save context.");
        capture.OwnMetadata(96);
        capture.Protection = new(context, saveEncryptionObject, counting, projectionOnly);
    }

    private static string LinearizationEncryptionTrailer(LinearizationCapture capture)
    {
        if (capture.Protection is not { } protection) return "";
        var budget = capture.Budget;
        Span<char> buffer = stackalloc char[128]; budget.Work(256);
        try
        {
            int length = Append(buffer, 0, " /Encrypt ");
            length = AppendNumber(buffer, length, capture.Require(protection.DescriptorOriginal).Number, "D10");
            length = Append(buffer, length, " 0 R");
            length += FormatEncryptionProtocolBytes(buffer[length..], " /ID [", protection.Context.Identifier);
            length += FormatEncryptionProtocolBytes(buffer[length..], " ", protection.Context.Identifier);
            length = Append(buffer, length, "]"); budget.Work(length);
            return new string(buffer[..length]);
        }
        finally { buffer.Clear(); }
    }

    private sealed class LinearizationProtectedHints(PdfLinearizationBudget budget, byte[] bytes,
        long length, long storage) : IDisposable
    {
        internal readonly ReadOnlyMemory<byte> Payload = bytes;
        internal readonly long Length = length;
        private long held = storage;
        public void Dispose()
        {
            if (held == 0) return;
            CryptographicOperations.ZeroMemory(bytes); budget.Release(held); held = 0;
        }
    }

    private static LinearizationProtectedHints? ProtectLinearizationHints(LinearizationCapture capture, byte[] plaintext)
    {
        if (capture.Protection is not { } protection) return null;
        var budget = capture.Budget; var context = protection.Context;
        budget.Check();
        long length;
        if (protection.ProjectionOnly)
        {
            try { length = PdfEncryptionContext.CiphertextLength(plaintext.LongLength); }
            catch (OverflowException) { throw budget.Unsupported("I54-offset-profile"); }
        }
        else length = context.MeasureValue(plaintext.LongLength, true);
        _ = budget.UInt32(length);
        if (!protection.Counting && length > Array.MaxLength) throw budget.Limit("MaxLinearizationAccountedStorageBytes");
        long storage = checked(128 + (protection.Counting ? 0 : length));
        budget.Reserve(storage, wipe: true);
        byte[]? bytes = null; PdfEncryptionCipher? cipher = null; Exception? primary = null;
        try
        {
            if (protection.Counting) return new(budget, [], length, storage);
            budget.Work(length); bytes = new byte[(int)length]; int written = 0;
            cipher = PdfEncryptionCipher.Create(context, plaintext.LongLength, stream: true);
            Copy(cipher.InitializationVector.Span);
            for (int at = 0; at < plaintext.Length;)
            {
                int count = Math.Min(1024, plaintext.Length - at); budget.Work(count);
                Copy(cipher.Append(plaintext.AsSpan(at, count)).Span); at += count;
            }
            Copy(cipher.Finish().Span);
            if (written != length) throw new InvalidOperationException("Protected hints differ from their frozen extent.");
            cipher.Dispose(); cipher = null;
            var result = new LinearizationProtectedHints(budget, bytes, length, storage); bytes = null;
            return result;

            void Copy(ReadOnlySpan<byte> payload)
            {
                if (payload.Length > bytes!.Length - written) throw new InvalidOperationException("Protected hints exceeded their frozen extent.");
                budget.Work(payload.Length); payload.CopyTo(bytes.AsSpan(written)); written += payload.Length;
            }
        }
        catch (Exception error)
        {
            primary = error;
            if (bytes is not null) CryptographicOperations.ZeroMemory(bytes);
            budget.Release(storage); throw;
        }
        finally { cipher?.Dispose(primary); }
    }
}
