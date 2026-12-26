using System.Security.Cryptography;

namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // Keep compression encoding; remove only the selected byte-security stage.
    // Original framing stays outside the window. Plaintext never becomes source syntax.
    private async ValueTask<byte[]> CopyAuthorizedImportStream(Dictionary dictionary, long start, long length,
        bool asynchronous, Action<long> reserve, Action<long> charge, Action<long>? payload = null,
        PdfImportPlaintext? plaintext = null, Action<long>? plaintextReserve = null)
    {
        if (asynchronous) budget.Storage(512, start);
        PdfSecurityStreamWindow? window = null;
        byte[]? bytes = null;
        try
        {
            window = asynchronous
                ? await OpenSecurityStreamAsync(start, length, SecurityStreamDecrypts(dictionary)).ConfigureAwait(false)
                : OpenSecurityStream(start, length, SecurityStreamDecrypts(dictionary));
            var size = window?.Length ?? length;
            if (size < 0 || size > System.Array.MaxLength) throw budget.Limit("MaxInputBytes", start);
            payload?.Invoke(size); reserve(checked((64L + size + 7) & ~7L)); charge(size);
            bytes = new byte[(int)size]; plaintext?.Own(bytes, plaintextReserve??reserve);
            bool useBuffer = asynchronous && window is null && budget.OperationName == "ImportPagesAsync";
            for (var at = 0; at < bytes.Length; at++)
            {
                if (useBuffer)
                {
                    int copied = asyncLexer!.CopyMeteredBufferedBytes(start + at, bytes.AsSpan(at));
                    if (copied > 0)
                    {
                        at += copied - 1;
                        continue;
                    }
                }
                budget.Work(1, start + at);
                var value = asynchronous ? await asyncLexer!.AtAsync(start + at).ConfigureAwait(false) : lexer.At(start + at);
                if (value < 0) throw budget.Malformed(start + at);
                bytes[at] = (byte)value;
            }
            CloseSecurityStream(window, asynchronous); window = null;
            var result = bytes; bytes = null; return result;
        }
        finally
        {
            if (bytes is not null && budget.Security is not null) CryptographicOperations.ZeroMemory(bytes);
            try { CloseSecurityStream(window, asynchronous); }
            finally { if (asynchronous) budget.ReleaseStorage(512); }
        }
    }

    private sealed partial class ImportCopier
    {
        private PdfImportPlaintext? plaintext;
        private bool plaintextTransferred;
        internal void StartPlaintext() => plaintext = PdfImportPlaintext.Create(owner.budget.Security is not null || owner.redactionOperation is not null, retain);
        internal void OwnCopiedPlaintext(byte[] bytes) => plaintext?.Own(bytes, retain);
        private void ClearPlaintext()
        {
            if (!plaintextTransferred)
            {
                plaintext?.Clear();
                foreach (var work in pending)
                    if (work.Target is { DecodedValidation: { } bytes }) owner.RetireSecurityPayload(bytes);
            }
            plaintext = null;
        }
    }
}
