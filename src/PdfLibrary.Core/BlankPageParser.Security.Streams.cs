using System.Security.Cryptography;

namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private void RetireSecurityPayload(byte[]? owned)
    {
        if (budget.Security is not null && owned is not null)
            CryptographicOperations.ZeroMemory(owned);
    }
    private ValueTask<Dictionary> ValidateSecurityStreamFilters(Dictionary dictionary, bool asynchronous,bool embeddedFile=false)
        =>PrepareSecurityStreamHeader(dictionary,asynchronous,embeddedFile);

    private PdfSecurityStreamWindow? OpenSecurityStream(long start, long length,bool? decrypt=null)
    {
        if (securitySyntaxOnly || securityBootstrap || budget.Security is not { } context) return null;
        if(!(decrypt??context.DefaultStreamDecrypts))return null;
        if (length > int.MaxValue || length < 0) throw budget.Limit("MaxDecryptedBytesPerOperation", start);
        var storage = checked(64L + length);
        budget.Storage(storage, start);
        byte[]? cipher = null;
        PdfSecurityBytes? plain = null;
        var windowStorage = false;
        try
        {
            PdfSecurityCrypto.Charge(budget, length, start);
            cipher = new byte[(int)length];
            for (var i = 0; i < cipher.Length; i++)
            {
                var value = lexer.At(start + i);
                if (value < 0) throw PdfSecurityCrypto.Malformed(budget, start);
                cipher[i] = (byte)value;
            }
            plain = context.Decrypt(cipher, start);
            budget.Storage(64, start); windowStorage = true;
            var window = new PdfSecurityStreamWindow(start, plain, lexer.SecurityWindow, budget);
            lexer.SecurityWindow = window; budget.SecurityWindow = window; plain = null;
            windowStorage = false;
            return window;
        }
        finally
        {
            plain?.Dispose();
            if (windowStorage) budget.ReleaseStorage(64);
            if (cipher is not null) CryptographicOperations.ZeroMemory(cipher);
            budget.ReleaseStorage(storage);
        }
    }

    private async ValueTask<PdfSecurityStreamWindow?> OpenSecurityStreamAsync(long start, long length,bool? decrypt=null)
    {
        if (securitySyntaxOnly || securityBootstrap || budget.Security is not { } context) return null;
        if(!(decrypt??context.DefaultStreamDecrypts))return null;
        if (length > int.MaxValue || length < 0) throw budget.Limit("MaxDecryptedBytesPerOperation", start);
        var storage = checked(576L + length);
        budget.Storage(storage, start);
        byte[]? cipher = null;
        PdfSecurityBytes? plain = null;
        var windowStorage = false;
        try
        {
            PdfSecurityCrypto.Charge(budget, length, start);
            cipher = new byte[(int)length];
            for (var i = 0; i < cipher.Length; i++)
            {
                var value = await asyncLexer!.AtAsync(start + i).ConfigureAwait(false);
                if (value < 0) throw PdfSecurityCrypto.Malformed(budget, start);
                cipher[i] = (byte)value;
            }
            plain = context.Decrypt(cipher, start);
            budget.Storage(64, start); windowStorage = true;
            var window = new PdfSecurityStreamWindow(start, plain, asyncLexer!.SecurityWindow, budget);
            asyncLexer.SecurityWindow = window; budget.SecurityWindow = window; plain = null;
            windowStorage = false;
            return window;
        }
        finally
        {
            plain?.Dispose();
            if (windowStorage) budget.ReleaseStorage(64);
            if (cipher is not null) CryptographicOperations.ZeroMemory(cipher);
            budget.ReleaseStorage(storage);
        }
    }

    private void CloseSecurityStream(PdfSecurityStreamWindow? window, bool asynchronous)
    {
        if (window is null) return;
        if (asynchronous) asyncLexer!.SecurityWindow = window.Previous;
        else lexer.SecurityWindow = window.Previous;
        budget.SecurityWindow = window.Previous;
        window.Dispose();
    }
}
