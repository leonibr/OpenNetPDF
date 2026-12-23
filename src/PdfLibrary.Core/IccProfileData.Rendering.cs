namespace PdfLibrary;

internal static partial class IccProfileData
{
    internal static PdfRenderIccProgram ReadRenderProgram(ReadOnlyMemory<byte> bytes,IccProfileBudget budget,
        Action<long> reserve,Action<System.Array> retain,PdfRenderSource source)
    {
        budget.Reserve(1024);
        try
        {
            using var reader=new Reader(bytes,budget);reader.ReadEnvelope();var facts=reader.ReadRoles();
            return reader.RenderProgram(facts,reserve,retain,source);
        }
        finally{budget.Release(1024);}
    }
    private sealed partial class Reader
    {
        private bool renderModelInverse;
        internal PdfRenderIccProgram RenderProgram(IccProfileFacts facts,Action<long> reserve,
            Action<System.Array> retain,PdfRenderSource source)
        {
            reserve(1024);budget.Work(1);
            var white=Numbers(3);var wtpt=Required("wtpt");
            for(int i=0;i<3;i++)white[i]=Fixed(wtpt,8+4*i);
            double[] adaptation=[];
            if(Find("chad") is { } chad){adaptation=Numbers(9);for(int i=0;i<9;i++)adaptation[i]=Fixed(chad,8+4*i);}
            var forward=Transforms(3);
            for(int i=0;i<3;i++)if(Find(i==0?"A2B0":i==1?"A2B1":"A2B2") is { } tag)forward[i]=Transform(tag,false);
            var reverse=Transforms(3);
            for(int i=0;i<3;i++)if(Find(i==0?"B2A0":i==1?"B2A1":"B2A2") is { } tag)reverse[i]=Transform(tag,true);
            PdfRenderIccCurve[] model=[];double[] matrix=[];
            if(facts.MatrixTrc)
            {
                model=Curves(components);
                if(components==1)model[0]=RenderCurve(Required("kTRC"));
                else
                {
                    model[0]=RenderCurve(Required("rTRC"));model[1]=RenderCurve(Required("gTRC"));model[2]=RenderCurve(Required("bTRC"));
                    matrix=Numbers(9);
                    for(int column=0;column<3;column++)
                    {var tag=Required(column==0?"rXYZ":column==1?"gXYZ":"bXYZ");for(int row=0;row<3;row++)matrix[column*3+row]=Fixed(tag,8+4*row);}
                }
            }
            return new(facts,pcs==Sig("Lab "),profileClass,white,adaptation,model,matrix,forward,source)
                {Reverse=reverse,ModelInverse=renderModelInverse};

            double[] Numbers(int count){reserve(128L+8L*count);budget.Work(count);var result=new double[count];retain(result);return result;}
            PdfRenderIccCurve[] Curves(int count){reserve(128L+IntPtr.Size*(long)count);budget.Work(count);var result=new PdfRenderIccCurve[count];retain(result);return result;}
            PdfRenderIccTransform?[] Transforms(int count){reserve(128L+IntPtr.Size*(long)count);budget.Work(count);var result=new PdfRenderIccTransform?[count];retain(result);return result;}
            double Fixed(Tag tag,int at)=>I32(At(tag,at,4))/65536d;
            PdfRenderIccCurve RenderCurve(Tag tag)
            {
                reserve(256);budget.Work(1);var type=Word(tag,0);
                if(type==Sig("curv"))
                {
                    int count=checked((int)Word(tag,8));
                    if(count==0)return new(PdfRenderIccCurveKind.Identity,0,default,default,0,2);
                    if(count==1){var gamma=Numbers(1);gamma[0]=Half(tag,12)/256d;return new(PdfRenderIccCurveKind.Gamma,0,gamma,default,0,2);}
                    return new(PdfRenderIccCurveKind.Sampled,0,default,data.Slice(At(tag,12,2L*count),2*count),count,2);
                }
                int function=Half(tag,8),parameters=function switch{0=>1,1=>3,2=>4,3=>5,4=>7,_=>throw budget.Unsupported(tag.Offset)};
                var values=Numbers(parameters);for(int i=0;i<parameters;i++)values[i]=Fixed(tag,12+4*i);
                return new(PdfRenderIccCurveKind.Parametric,function,values,default,0,2);
            }
            PdfRenderIccCurve[] CurveSetView(Tag tag,int relative,int count)
            {
                if(relative==0)return [];
                var result=Curves(count);int at=relative;
                for(int i=0;i<count;i++)
                {
                    budget.Work(1);uint type=Word(tag,at);int size=type==Sig("curv")?checked(12+2*(int)Word(tag,at+8)):
                        12+4*(Half(tag,at+8) switch{0=>1,1=>3,2=>4,3=>5,4=>7,_=>throw budget.Unsupported(tag.Offset+at)});
                    result[i]=RenderCurve(new(0,At(tag,at,size),size));at=checked(at+(size+3)/4*4);
                }
                return result;
            }
            PdfRenderIccTransform Transform(Tag tag,bool reverse)
            {
                reserve(512);budget.Work(1);uint type=Word(tag,0);int inputs=Byte(At(tag,8,1)),outputs=Byte(At(tag,9,1));
                if(type==Sig("mft1")||type==Sig("mft2"))
                {
                    int precision=type==Sig("mft1")?1:2,grid=Byte(At(tag,10,1));
                    int inputEntries=precision==1?256:Half(tag,48),outputEntries=precision==1?256:Half(tag,50);
                    var input=Curves(inputs);var output=Curves(outputs);int at=precision==1?48:52;
                    for(int i=0;i<inputs;i++){budget.Work(1);reserve(256);input[i]=new(PdfRenderIccCurveKind.Sampled,0,default,data.Slice(At(tag,at,(long)inputEntries*precision),inputEntries*precision),inputEntries,precision);at+=inputEntries*precision;}
                    reserve(256L+4L*inputs);var grids=new int[inputs];retain(grids);long count=outputs;
                    for(int i=0;i<inputs;i++){budget.Work(1);grids[i]=grid;count=checked(count*grid);}
                    int clutLength=checked((int)(count*precision));var clut=new PdfRenderIccClut(grids,inputs,outputs,precision,data.Slice(At(tag,at,clutLength),clutLength));at+=clutLength;
                    for(int i=0;i<outputs;i++){budget.Work(1);reserve(256);output[i]=new(PdfRenderIccCurveKind.Sampled,0,default,data.Slice(At(tag,at,(long)outputEntries*precision),outputEntries*precision),outputEntries,precision);at+=outputEntries*precision;}
                    var legacyMatrix=Numbers(9);for(int i=0;i<9;i++)legacyMatrix[i]=Fixed(tag,12+4*i);
                    return new(true,precision==1,reverse,inputs,outputs,input,[],output,legacyMatrix,clut);
                }
                reverse=type==Sig("mBA ");
                int b=checked((int)Word(tag,12)),m=checked((int)Word(tag,20)),a=checked((int)Word(tag,28));
                var first=CurveSetView(tag,reverse?b:a,inputs);var last=CurveSetView(tag,reverse?a:b,outputs);
                var middle=CurveSetView(tag,m,reverse?inputs:outputs);double[] transformMatrix=[];int mat=checked((int)Word(tag,16));
                if(mat!=0){transformMatrix=Numbers(12);for(int i=0;i<12;i++)transformMatrix[i]=Fixed(tag,mat+4*i);}
                int offset=checked((int)Word(tag,24));PdfRenderIccClut? multiClut=null;
                if(offset!=0)
                {
                    reserve(256L+4L*inputs);var grids=new int[inputs];retain(grids);long count=outputs;
                    for(int i=0;i<inputs;i++){budget.Work(1);grids[i]=Byte(At(tag,offset+i,1));count=checked(count*grids[i]);}
                    int precision=Byte(At(tag,offset+16,1)),length=checked((int)(count*precision));
                    multiClut=new(grids,inputs,outputs,precision,data.Slice(At(tag,offset+20,length),length));
                }
                return new(false,false,reverse,inputs,outputs,first,middle,last,transformMatrix,multiClut);
            }
        }
    }
}
