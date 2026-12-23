namespace PdfLibrary;

internal sealed partial class CcittDecoder
{
    // Only the inline driver opts in. NeedInput never commits a partial row or
    // changes its reference line; retries retain actual work already consumed.
    internal sealed class InlineNeedInput:Exception{}
    private bool inlineInput;
    private InlineNeedInput? inlineDemand;
    internal void SupplyInlinePrefix(ReadOnlyMemory<byte> prefix)
    {
        EnsureUsable();if(prefix.Length<data.Length)throw new InvalidOperationException();
        // Includes bounded separator lookahead. The driver enforces encoded
        // quota during rows and on each selected canonical codec extent.
        if(inlineDemand is null){budget.Reserve(256);reserved+=256;budget.Work(1);inlineDemand=new InlineNeedInput();}
        inlineInput=true;data=prefix;
    }
    internal int InlinePrefixEnds(int[] ends)
    {
        EnsureUsable();if(!inlineInput||rowNumber!=Height)throw new InvalidOperationException();
        long saved=bitPosition;int count=0;
        try
        {
            if(parameters.EncodedByteAlign)Align(false);
            if(!parameters.EndOfBlock)Candidate();
            if(parameters.K<0)
            {
                bool first=TryExactEol();
                if(first&&TryExactEol())Candidate();
            }
            else
            {
                int markers=0;
                while(markers<7&&TryEol())
                {
                    if(parameters.K>0&&ReadBit()!=1)break;
                    markers++;
                    if(parameters.EndOfBlock?markers is 6 or 7:markers is 1 or 6 or 7)Candidate();
                }
            }
            budget.Check();return count;
        }
        catch(InlineNeedInput){bitPosition=saved;throw;}
        catch{failed=true;throw;}
        finally{bitPosition=saved;}

        void Candidate()
        {
            long at=bitPosition;bool zero=true;
            while((bitPosition&7)!=0)if(ReadBit()!=0)zero=false;
            if(zero)
            {
                if(count>=ends.Length)throw new InvalidOperationException();
                ends[count++]=checked((int)(bitPosition/8));
            }
            bitPosition=at;
        }
    }
}
