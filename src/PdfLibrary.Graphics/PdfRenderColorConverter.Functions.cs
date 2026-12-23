namespace PdfLibrary;

internal sealed partial class PdfRenderColorConverter
{
    private PdfRenderFunctionProgram?[] functionParents=[];
    private long functionParentStorage;
    private PdfCalculatorExecution? calculator;
    private void FunctionParentCapacity(int count,PdfRenderSource source)
    {
        if(count<=functionParents.Length)return;
        int capacity=(int)Math.Min(Math.Min(Array.MaxLength,budget.MaxResourceDepth),Math.Max(count,Math.Max(4L,2L*functionParents.Length)));
        if(capacity<count)throw budget.Limit("MaxResourceDepth");
        long storage=128L+IntPtr.Size*(long)capacity;budget.Reserve(storage);
        try
        {
            budget.Work((long)capacity+functionParents.Length);var next=new PdfRenderFunctionProgram?[capacity];
            functionParents.CopyTo(next,0);Array.Clear(functionParents);budget.Release(functionParentStorage);
            functionParents=next;functionParentStorage=storage;
        }
        catch{budget.Release(storage);throw;}
    }
    private void ReleaseFunctionScratch()
    {
        Array.Clear(functionParents);functionParents=[];
        calculator?.Dispose();calculator=null;
        if(functionParentStorage!=0){budget.Release(functionParentStorage);functionParentStorage=0;}
    }
    private double FunctionFinite(double value,PdfRenderSource source)=>double.IsFinite(value)?value:
        throw budget.Unsupported("FunctionTransformArithmetic",source);

    internal void EvaluateFunction(PdfRenderFunctionProgram program,ReadOnlySpan<double> input,Span<double> output,PdfRenderSource source)
    {
        Span<double> values=stackalloc double[16];int parents=0,depth=1;
        if(input.Length!=program.Inputs||output.Length<program.Outputs)throw budget.Unsupported("I47-function-arity",source);
        budget.Work(input.Length);input.CopyTo(values);
        try
        {
            while(true)
            {
                budget.ResourceInvocation(depth);budget.FunctionEvaluation();
                for(int i=0;i<program.Inputs;i++){budget.Work(2);values[i]=Math.Clamp(FunctionFinite(values[i],source),program.Domain.Span[2*i],program.Domain.Span[2*i+1]);}
                if(program.Type!=3)break;
                int child=0;
                while(child<program.Bounds.Length&&values[0]>=program.Bounds.Span[child]){budget.Work(1);child++;}
                budget.Work(12);
                double low=child==0?program.Domain.Span[0]:program.Bounds.Span[child-1],high=child==program.Children.Length-1?program.Domain.Span[1]:program.Bounds.Span[child];
                double factor=FunctionFinite(FunctionFinite(values[0]-low,source)/FunctionFinite(high-low,source),source);
                values[0]=FunctionFinite(program.Encode.Span[2*child]*(1-factor)+program.Encode.Span[2*child+1]*factor,source);
                FunctionParentCapacity(parents+1,source);budget.Work(2);functionParents[parents++]=program;
                program=program.Children[child];depth++;
            }
            if(program.Type==2)
            {
                budget.Work(1);double power=FunctionFinite(Math.Pow(values[0],program.Exponent),source);
                for(int i=0;i<program.Outputs;i++)
                {
                    budget.Work(6);double first=program.C0.IsEmpty?0:program.C0.Span[i],last=program.C1.IsEmpty?1:program.C1.Span[i];
                    output[i]=FunctionFinite(first+power*(last-first),source);
                }
            }
            else if(program.Type==0)EvaluateSampled(program,values[..program.Inputs],output,source);
            else if(program.Type==4)(calculator??=PdfCalculatorExecution.Create(budget)).Evaluate(program.Calculator
                ??throw budget.Unsupported("I48-calculator-program",program.Source),values[..program.Inputs],output[..program.Outputs],program.Source);
            else throw budget.Unsupported("I47-function-type",source);
            ClipRange(program,output);
            for(int i=parents-1;i>=0;i--){budget.Work(1);ClipRange(functionParents[i]!,output);}
        }
        finally{Array.Clear(functionParents,0,parents);}
        void ClipRange(PdfRenderFunctionProgram function,Span<double> result)
        {
            if(function.Range.IsEmpty)return;
            for(int i=0;i<function.Outputs;i++){budget.Work(1);result[i]=Math.Clamp(FunctionFinite(result[i],source),function.Range.Span[2*i],function.Range.Span[2*i+1]);}
        }
    }

    private void EvaluateSampled(PdfRenderFunctionProgram function,ReadOnlySpan<double> input,Span<double> output,PdfRenderSource source)
    {
        Span<int> indices=stackalloc int[64];Span<double> weights=stackalloc double[64];
        Span<int> counts=stackalloc int[16];Span<long> strides=stackalloc long[16];
        int dimensions=function.Inputs;long corners=1,stride=1;
        for(int axis=0;axis<dimensions;axis++)
        {
            budget.Work(128);int size=function.Size.Span[axis];strides[axis]=stride;stride=checked(stride*size);
            int at=axis*4;
            if(size==1){counts[axis]=1;indices[at]=0;weights[at]=1;continue;}
            double d0=function.Domain.Span[2*axis],d1=function.Domain.Span[2*axis+1];
            double e0=function.Encode.IsEmpty?0:function.Encode.Span[2*axis],e1=function.Encode.IsEmpty?size-1:function.Encode.Span[2*axis+1];
            double factor=FunctionFinite(FunctionFinite(input[axis]-d0,source)/FunctionFinite(d1-d0,source),source);
            double encoded=Math.Clamp(FunctionFinite(e0*(1-factor)+e1*factor,source),0,size-1);
            int k=(int)Math.Floor(encoded);double t=encoded-k;if(k==size-1){k=size-2;t=1;}
            if(function.Order==3&&size>=4)
            {
                counts[axis]=4;double t2=t*t,t3=t2*t;
                weights[at]=-.5*t+t2-.5*t3;weights[at+1]=1-2.5*t2+1.5*t3;
                weights[at+2]=.5*t+2*t2-1.5*t3;weights[at+3]=-.5*t2+.5*t3;
                for(int j=0;j<4;j++)indices[at+j]=Math.Clamp(k+j-1,0,size-1);
            }
            else{counts[axis]=2;indices[at]=k;indices[at+1]=k+1;weights[at]=1-t;weights[at+1]=t;}
            corners=checked(corners*counts[axis]);
        }
        // Prepay the complete tensor traversal, including packed sample bits,
        // before its first iteration. No axis or tiny weight is discarded.
        long cost=checked(corners*(dimensions*16L+function.Outputs*(function.Bits*12L+32L)));
        budget.Work(cost+function.Outputs);output[..function.Outputs].Clear();
        for(long corner=0;corner<corners;corner++)
        {
            long digits=corner,sample=0;double weight=1;
            for(int axis=0;axis<dimensions;axis++)
            {int digit=(int)(digits%counts[axis]);digits/=counts[axis];sample+=indices[axis*4+digit]*strides[axis];weight*=weights[axis*4+digit];}
            for(int channel=0;channel<function.Outputs;channel++)
            {
                long bit=checked((sample*function.Outputs+channel)*function.Bits);ulong raw=0;
                for(int i=0;i<function.Bits;i++){long position=bit+i;raw=(raw<<1)|(uint)((function.Samples.Span[(int)(position>>3)]>>(7-(int)(position&7)))&1);}
                double value=raw/(double)(function.Bits==32?uint.MaxValue:(1UL<<function.Bits)-1);
                output[channel]=FunctionFinite(output[channel]+weight*value,source);
                budget.Check();
            }
            // The aggregate charge is above; retain deadline/token checkpoints
            // during potentially large but already-paid tensor traversals.
            budget.Check();
        }
        for(int i=0;i<function.Outputs;i++)
        {
            budget.Work(16);double low=function.Decode.IsEmpty?function.Range.Span[2*i]:function.Decode.Span[2*i];
            double high=function.Decode.IsEmpty?function.Range.Span[2*i+1]:function.Decode.Span[2*i+1];
            output[i]=FunctionFinite(low+output[i]*(high-low),source);
        }
    }
}
