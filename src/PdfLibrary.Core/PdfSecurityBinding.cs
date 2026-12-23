using System.Buffers.Binary;
using System.Security.Cryptography;

namespace PdfLibrary;

// A private descriptor-consistency binding, not authentication of PDF contents.
// Inputs are the validated selected semantic values, with defaults made explicit.
internal static class PdfSecurityBinding
{
    internal const long Storage=96;
    internal static byte[] Create(ReaderBudget budget,int revision,int permissions,bool metadata,
        ReadOnlySpan<byte> owner,ReadOnlySpan<byte> user,ReadOnlySpan<byte> ownerKey,
        ReadOnlySpan<byte> userKey,ReadOnlySpan<byte> permissionBlock,
        string stream,string str,string embedded,IReadOnlyList<PdfSecurityCryptFilterInfo> filters,long origin)
    {
        const long workspace=8192;
        budget.Storage(workspace+Storage,origin);
        IncrementalHash? hash=null;byte[]? output=null;
        bool transferred=false;Exception? primary=null;
        try
        {
            PdfSecurityCrypto.Charge(budget,128,origin);
            output=new byte[32];hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            Append("PDF-AESV3-DESCRIPTOR"u8);Number(revision);Number(permissions);Number(metadata?1:0);
            Bytes(owner);Bytes(user);Bytes(ownerKey);Bytes(userKey);Bytes(permissionBlock);
            Text(stream);Text(str);Text(embedded);Number(filters.Count);
            // Admission walked the existing byte-sorted CF map. Identity and
            // null entries are omitted; all remaining selected definitions occur.
            foreach(var filter in filters)
            {budget.Work(1,origin);Text(filter.Name);Text(filter.Method);Number(filter.KeyLengthBytes);Text(filter.AuthenticationEvent);}
            budget.Check(origin);
            if(!hash.TryGetHashAndReset(output,out int written)||written!=32)
                throw PdfSecurityCrypto.Failure(budget,"CryptographicFailure",origin:origin);
            budget.Check(origin);transferred=true;return output;
        }
        catch(PlatformNotSupportedException)
        {primary=PdfSecurityCrypto.Failure(budget,"CryptoProviderUnavailable",true,origin);throw primary;}
        catch(CryptographicException)
        {primary=PdfSecurityCrypto.Failure(budget,"CryptographicFailure",origin:origin);throw primary;}
        catch(Exception error){primary=error;throw;}
        finally
        {
            Exception? cleanup=null;
            try{PdfSecurityCrypto.DisposeProvider(hash,budget,primary,ref cleanup,origin);}
            finally
            {
                if(!transferred||cleanup is not null)
                {if(output is not null)CryptographicOperations.ZeroMemory(output);budget.ReleaseStorage(Storage);}
                budget.ReleaseStorage(workspace);
            }
            if(cleanup is not null)throw cleanup;
        }

        void Append(ReadOnlySpan<byte> bytes)
        {
            for(int at=0;at<bytes.Length;at+=1024)
            {int count=Math.Min(1024,bytes.Length-at);budget.Work(count,origin);hash!.AppendData(bytes.Slice(at,count));budget.Check(origin);}
        }
        void Bytes(ReadOnlySpan<byte> bytes){Number(bytes.Length);Append(bytes);}
        void Number(int value)
        {budget.Work(4,origin);Span<byte> bytes=stackalloc byte[4];BinaryPrimitives.WriteInt32LittleEndian(bytes,value);Append(bytes);}
        void Text(string value)
        {
            Number(value.Length);budget.Work(256,origin);Span<byte> bytes=stackalloc byte[256];
            try
            {
                for(int at=0;at<value.Length;at+=256)
                {
                    int count=Math.Min(256,value.Length-at);budget.Work(count,origin);
                    for(int i=0;i<count;i++)bytes[i]=checked((byte)value[at+i]);
                    Append(bytes[..count]);
                }
            }
            finally{CryptographicOperations.ZeroMemory(bytes);}
        }
    }
}
