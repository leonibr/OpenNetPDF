namespace PdfLibrary;

internal sealed class SvgExportFontBindings : IDisposable
{
    private readonly SvgExportBudget budget;
    private long storage;
    internal PdfRenderFontProgramBinding[] Values {get;private set;}=[];
    private SvgExportFontBindings(SvgExportBudget budget){this.budget=budget;}
    internal static SvgExportFontBindings Snapshot(IReadOnlyList<PdfRenderFontBinding> input,SvgExportBudget budget)
    {
        budget.Reserve(128);var result=new SvgExportFontBindings(budget){storage=128};
        try
        {
            int count=input.Count;if(count<0||count>Array.MaxLength)throw budget.Limit("MaxAccountedStorageBytes");
            long array=64L+32L*count;budget.Reserve(array);result.storage+=array;budget.Work(2L*count);
            result.Values=new PdfRenderFontProgramBinding[count];
            for(int i=0;i<count;i++)
            {
                budget.Work(1);var binding=input[i];
                if(binding is null||binding.SourceFont is null||binding.Program.IsEmpty)throw new ArgumentException("A source font and explicit program are required.","options");
                int length=binding.Program.Length;budget.FontProgram(length);long bytes=64L+length;
                budget.Reserve(bytes);result.storage+=bytes;budget.Work(2L*length);
                var copy=new byte[length];result.Values[i]=new(binding.SourceFont,copy);
                for(int at=0;at<length;at+=1024)
                {int n=Math.Min(1024,length-at);budget.Work(n);binding.Program.Span.Slice(at,n).CopyTo(copy.AsSpan(at,n));}
            }
            return result;
        }
        catch{result.Dispose();throw;}
    }
    public void Dispose()
    {
        foreach(var binding in Values)
            if(System.Runtime.InteropServices.MemoryMarshal.TryGetArray(binding.Program,out ArraySegment<byte> bytes)&&bytes.Array is { } owned)
                Array.Clear(owned,bytes.Offset,bytes.Count);
        Array.Clear(Values);Values=[];if(storage!=0){budget.Release(storage);storage=0;}
    }
}
