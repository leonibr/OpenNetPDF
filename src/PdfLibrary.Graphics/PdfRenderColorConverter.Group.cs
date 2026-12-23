using System.Numerics;

namespace PdfLibrary;

internal sealed partial class PdfRenderColorConverter
{
    // Owned numeric snapshots only: no borrowed source descriptor is cached.
    private const long GroupCacheStorage = 16384;
    private GroupInverseEntry?[] groupInverses = [];
    private GroupInverseEntry? lastGroupInverse;
    private int groupInverseSlot;
    private readonly record struct GroupMatrixKey(long A,long B,long C,long D,long E,long F,long G,long H,long I);
    private sealed record GroupInverseEntry(GroupMatrixKey Key,double[] Values);

    internal bool ConvertBetween(PdfRenderColorSpace space, ReadOnlySpan<double> values,
        PdfRenderColorSpace? target, PdfRenderingIntent intent, PdfRenderSource source, Span<double> output)
    {
        Active(); budget.Work(8);
        int required = target?.Components ?? 3;
        if (space.Components is <1 or >16 || values.Length != space.Components || output.Length < required || (uint)intent > 3
            || required is not (1 or 3 or 4)) throw budget.Unsupported("GroupColorComponentProfile", source);
        if(target is not null && target.Kind is not (PdfRenderColorSpaceKind.DeviceGray or PdfRenderColorSpaceKind.DeviceRgb
            or PdfRenderColorSpaceKind.DeviceCmyk or PdfRenderColorSpaceKind.CalGray or PdfRenderColorSpaceKind.CalRgb or PdfRenderColorSpaceKind.IccBased))
            throw budget.Unsupported("GroupColorSpaceProfile",source);
        if (target is not null && (ReferenceEquals(space,target) || space.Identity != 0 && space.Identity == target.Identity
            || space.Kind == target.Kind && space.Kind is PdfRenderColorSpaceKind.DeviceGray or PdfRenderColorSpaceKind.DeviceRgb or PdfRenderColorSpaceKind.DeviceCmyk)) {
            if (space.Components != target.Components) throw budget.Unsupported("GroupColorComponentProfile", source);
            if(space.Kind==PdfRenderColorSpaceKind.DeviceGray)Report(PdfRenderColorNotice.DeviceGrayAssumption,source);
            if(space.Kind==PdfRenderColorSpaceKind.DeviceRgb)Report(PdfRenderColorNotice.DeviceRgbAssumption,source);
            NormalizeGroupValues(space,values,output,source); return true;
        }
        // Preserve exact encoded device colors when no connection-space edge
        // is needed, including half-byte values at final quantization ties.
        if(space.Kind==PdfRenderColorSpaceKind.DeviceRgb && (target is null || target.Kind==PdfRenderColorSpaceKind.DeviceGray)) {
            double r=Clamp(values[0],0,1,source),g=Clamp(values[1],0,1,source),b=Clamp(values[2],0,1,source);
            Report(PdfRenderColorNotice.DeviceRgbAssumption,source);
            if(target is null){output[0]=r;output[1]=g;output[2]=b;}
            else output[0]=Clamp(GAdd(GAdd(GMul(.30,r,source),GMul(.59,g,source),source),GMul(.11,b,source),source),0,1,source);
            return true;
        }
        if(space.Kind==PdfRenderColorSpaceKind.DeviceGray && (target is null || target.Kind==PdfRenderColorSpaceKind.DeviceRgb)) {
            double gray=Clamp(values[0],0,1,source);Report(PdfRenderColorNotice.DeviceGrayAssumption,source);
            output[0]=output[1]=output[2]=gray;return true;
        }
        Span<double> xyz = stackalloc double[3];
        if (!GroupSourceXyz(space,values,intent,source,xyz)) return false;
        if (target is null || target.Kind is PdfRenderColorSpaceKind.DeviceRgb or PdfRenderColorSpaceKind.DeviceGray) {
            var rgb = EncodeD65Xyz(xyz,source);
            if (target?.Kind == PdfRenderColorSpaceKind.DeviceGray)
                output[0] = Clamp(Add(Add(Mul(.30,rgb.R,source),Mul(.59,rgb.G,source),source),Mul(.11,rgb.B,source),source),0,1,source);
            else { output[0]=rgb.R; output[1]=rgb.G; output[2]=rgb.B; }
            return true;
        }
        if (target.Kind == PdfRenderColorSpaceKind.IccBased) {
            IccDestination(target.IccProgram ?? throw budget.Unsupported("IccGroupDestinationRequired",source),xyz,intent,source,output[..required]);
            return true;
        }
        if (target.Kind == PdfRenderColorSpaceKind.DeviceCmyk) throw budget.Unsupported("I47-cmyk-profile-required",source);
        if (target.Kind is not (PdfRenderColorSpaceKind.CalGray or PdfRenderColorSpaceKind.CalRgb))
            throw budget.Unsupported("GroupColorSpaceProfile",source);
        UndoCalibratedMapping(target,xyz,intent,source);
        if (target.Kind == PdfRenderColorSpaceKind.CalGray) {
            output[0]=GPow(Clamp(GDiv(xyz[1],target.WhitePoint.Span[1],source),0,1,source),GDiv(1,target.Gamma.Span[0],source),source);
        }
        else {
            ReadOnlySpan<double> matrixInverse=GroupInverse(target.Matrix.Span,source);
            for (int row=0;row<3;row++) {
                double powered=GroupDot(matrixInverse.Slice(row*3,3),xyz,source);
                output[row]=GPow(Clamp(powered,0,1,source),GDiv(1,target.Gamma.Span[row],source),source);
            }
        }
        return true;
    }

    private bool GroupSourceXyz(PdfRenderColorSpace space,scoped ReadOnlySpan<double> values,
        PdfRenderingIntent intent,PdfRenderSource source,Span<double> xyz)
    {
        ReadOnlySpan<double> current=values;
        Span<double> expanded=stackalloc double[16],tints=stackalloc double[16];int depth=0;
        while (space.Kind is PdfRenderColorSpaceKind.Indexed or PdfRenderColorSpaceKind.Separation or PdfRenderColorSpaceKind.DeviceN) {
            budget.Work(1); if (++depth>budget.MaxResourceDepth) throw budget.Limit("MaxResourceDepth");
            var basis=space.Base ?? throw budget.Unsupported("I47-indexed-base-profile",source);
            if (basis.Components is <1 or >16) throw budget.Unsupported("GroupColorComponentProfile",source);
            if (space.Kind==PdfRenderColorSpaceKind.Indexed) { double index=current[0]; ExpandIndexed(space,index,expanded,source); }
            else {
                if (space.AllColorant) {
                    double gray=1-Clamp(current[0],0,1,source);Report(PdfRenderColorNotice.AllColorantsScreenGray,source);
                    GroupRgbXyz(gray,gray,gray,xyz,source);return true;
                }
                if (space.NoneColorants==(1u<<space.Components)-1) return false;
                for(int i=0;i<space.Components;i++)tints[i]=Clamp(current[i],0,1,source);
                EvaluateFunction(space.Tint ?? throw budget.Unsupported("I47-tint-converter-required",source),tints[..space.Components],expanded,source);
                Report(PdfRenderColorNotice.AlternateSpotColor,source);
            }
            space=basis;current=expanded[..space.Components];
        }
        switch(space.Kind) {
            case PdfRenderColorSpaceKind.DeviceGray:
                double gray=Clamp(current[0],0,1,source);Report(PdfRenderColorNotice.DeviceGrayAssumption,source);
                GroupRgbXyz(gray,gray,gray,xyz,source);return true;
            case PdfRenderColorSpaceKind.DeviceRgb:
                Report(PdfRenderColorNotice.DeviceRgbAssumption,source);
                GroupRgbXyz(current[0],current[1],current[2],xyz,source);return true;
            case PdfRenderColorSpaceKind.DeviceCmyk: throw budget.Unsupported("I47-cmyk-profile-required",source);
            case PdfRenderColorSpaceKind.CalGray:
            case PdfRenderColorSpaceKind.CalRgb:
            case PdfRenderColorSpaceKind.Lab: CalibratedXyz(space,current,intent,source,xyz);return true;
            case PdfRenderColorSpaceKind.IccBased:
                Span<double> normalized=stackalloc double[4];NormalizeGroupValues(space,current,normalized,source);
                var program=space.IccProgram ?? throw budget.Unsupported("I47-icc-converter-required",source);
                IccForwardXyz(program,normalized[..space.Components],intent,source,xyz);IccToD65(xyz,program,intent,source);return true;
            default: throw budget.Unsupported("GroupColorSpaceProfile",source);
        }
    }

    private void NormalizeGroupValues(PdfRenderColorSpace space,ReadOnlySpan<double> values,Span<double> output,PdfRenderSource source)
    {
        if(space.Components is <1 or >4 || space.Domains.Length!=2*space.Components || output.Length<space.Components)
            throw budget.Unsupported("GroupColorComponentProfile",source);
        for(int i=0;i<space.Components;i++) {
            double low=space.Domains.Span[2*i],high=space.Domains.Span[2*i+1];
            output[i]=GDiv(GSub(Clamp(values[i],low,high,source),low,source),GSub(high,low,source),source);
        }
    }
    private void GroupRgbXyz(double r,double g,double b,Span<double> xyz,PdfRenderSource source)
    {
        Span<double> linear=stackalloc double[3];linear[0]=r;linear[1]=g;linear[2]=b;
        for(int i=0;i<3;i++) {
            double value=Clamp(linear[i],0,1,source);
            linear[i]=value<=.04045?GDiv(value,12.92,source):GPow(GDiv(GAdd(value,.055,source),1.055,source),2.4,source);
        }
        // Mathematical sRGB/D65 primaries: W3C CSS Color4 conversion constants.
        ReadOnlySpan<double> matrix=[506752d/1228815,87881d/245763,12673d/70218,
            87098d/409605,175762d/245763,12673d/175545,7918d/409605,87881d/737289,1001167d/1053270];
        for(int row=0;row<3;row++)xyz[row]=GroupDot(matrix.Slice(row*3,3),linear,source);
    }
    private void UndoCalibratedMapping(PdfRenderColorSpace target,Span<double> xyz,PdfRenderingIntent intent,PdfRenderSource source)
    {
        if(target.WhitePoint.Length!=3||target.BlackPoint.Length!=3||target.Gamma.Length!=target.Components)
            throw budget.Unsupported("I47-calibrated-parameter-profile",source);
        if(intent==PdfRenderingIntent.AbsoluteColorimetric)return;
        if(intent is PdfRenderingIntent.Perceptual or PdfRenderingIntent.Saturation)
            Report(PdfRenderColorNotice.CalibratedIntentRelativeMapping,source);
        Span<double> d50=stackalloc double[3],d65=stackalloc double[3];
        White(d50,.3457,.3585,source);White(d65,.3127,.3290,source);
        Adapt(xyz,d65,d50,source);Adapt(xyz,d50,target.WhitePoint.Span,source);
        for(int i=0;i<3;i++) {
            double white=target.WhitePoint.Span[i],black=target.BlackPoint.Span[i];
            if(white==black||white==0)throw budget.Unsupported("CalibratedMappingDegenerate",source);
            xyz[i]=GAdd(black,GDiv(GMul(xyz[i],GSub(white,black,source),source),white,source),source);
        }
    }

    internal double Luminosity(PdfRenderColorSpace space,ReadOnlySpan<double> normalizedValues,PdfRenderSource source)
    {
        Active();budget.Work(4);
        if(normalizedValues.Length!=space.Components)throw budget.Unsupported("GroupColorComponentProfile",source);
        Span<double> values=stackalloc double[4];
        if(space.Components is not(1 or 3 or 4))throw budget.Unsupported("GroupColorComponentProfile",source);
        for(int i=0;i<space.Components;i++)values[i]=Clamp(normalizedValues[i],0,1,source);
        double luminosity;
        switch(space.Kind) {
            case PdfRenderColorSpaceKind.DeviceGray:luminosity=values[0];break;
            case PdfRenderColorSpaceKind.DeviceRgb:luminosity=GAdd(GAdd(GMul(.30,values[0],source),GMul(.59,values[1],source),source),GMul(.11,values[2],source),source);break;
            case PdfRenderColorSpaceKind.DeviceCmyk:
                luminosity=GMul(GSub(1,values[3],source),GAdd(GAdd(GMul(.30,GSub(1,values[0],source),source),GMul(.59,GSub(1,values[1],source),source),source),GMul(.11,GSub(1,values[2],source),source),source),source);break;
            case PdfRenderColorSpaceKind.CalGray:luminosity=GMul(GPow(values[0],space.Gamma.Span[0],source),space.WhitePoint.Span[1],source);break;
            case PdfRenderColorSpaceKind.CalRgb:
                luminosity=0;for(int i=0;i<3;i++)luminosity=GAdd(luminosity,GMul(GPow(values[i],space.Gamma.Span[i],source),space.Matrix.Span[3*i+1],source),source);break;
            case PdfRenderColorSpaceKind.IccBased:
                Span<double> xyz=stackalloc double[3];IccForwardXyz(space.IccProgram??throw budget.Unsupported("I47-icc-converter-required",source),values[..space.Components],PdfRenderingIntent.RelativeColorimetric,source,xyz);luminosity=xyz[1];break;
            default:throw budget.Unsupported("GroupColorSpaceProfile",source);
        }
        return Clamp(luminosity,0,1,source);
    }
    internal double MaskTransfer(PdfRenderFunctionProgram? program,double input,PdfRenderSource source)
    {
        Active();input=Clamp(input,0,1,source);if(program is null)return input;
        if(program.Inputs!=1||program.Outputs!=1)throw budget.Unsupported("RenderSoftMaskTransferProfile",source);
        Span<double> argument=stackalloc double[1],result=stackalloc double[16];argument[0]=input;
        EvaluateFunction(program,argument,result,source);return Clamp(result[0],0,1,source);
    }

    private ReadOnlySpan<double> GroupInverse(ReadOnlySpan<double> columns,PdfRenderSource source)
    {
        if(columns.Length!=9)throw budget.Unsupported("GroupColorComponentProfile",source);
        budget.Work(18);
        var key=new GroupMatrixKey(BitConverter.DoubleToInt64Bits(columns[0]),BitConverter.DoubleToInt64Bits(columns[1]),BitConverter.DoubleToInt64Bits(columns[2]),
            BitConverter.DoubleToInt64Bits(columns[3]),BitConverter.DoubleToInt64Bits(columns[4]),BitConverter.DoubleToInt64Bits(columns[5]),
            BitConverter.DoubleToInt64Bits(columns[6]),BitConverter.DoubleToInt64Bits(columns[7]),BitConverter.DoubleToInt64Bits(columns[8]));
        if(lastGroupInverse is { } recent&&recent.Key==key)return recent.Values;
        foreach(var entry in groupInverses) {budget.Work(10);if(entry is not null&&entry.Key==key){lastGroupInverse=entry;return entry.Values;}}
        if(groupInverses.Length==0) {
            budget.Reserve(GroupCacheStorage);
            try{groupInverses=new GroupInverseEntry?[64];}catch{budget.Release(GroupCacheStorage);throw;}
        }
        var values=ExactGroupInverse(columns,source);
        try {
            var entry=new GroupInverseEntry(key,values);budget.Work(10);
            if(groupInverses[groupInverseSlot] is { } old)Array.Clear(old.Values);
            groupInverses[groupInverseSlot]=entry;lastGroupInverse=entry;groupInverseSlot=(groupInverseSlot+1)%groupInverses.Length;
            return entry.Values;
        }
        catch{Array.Clear(values);throw;}
    }
    private double[] ExactGroupInverse(ReadOnlySpan<double> columns,PdfRenderSource source)
    {
        // Nine finite doubles scaled by2^1074 need at most2098bits each;
        // cofactors/determinant and exact-rounding division stay below10kbits.
        // Conservative temporary arithmetic allowance, not measured peak memory.
        const long scratch=131072;budget.Reserve(scratch);
        try {
            budget.Work(32);var a=new BigInteger[9];var cofactor=new BigInteger[9];
            for(int row=0;row<3;row++)for(int col=0;col<3;col++) {
                budget.Work(256);double value=columns[col*3+row];GFinite(value,source);
                ulong bits=(ulong)BitConverter.DoubleToInt64Bits(value);int exponent=(int)((bits>>52)&2047);
                ulong fraction=bits&0x000fffffffffffffUL;
                BigInteger integer=exponent==0?new BigInteger(fraction):new BigInteger(fraction|0x0010000000000000UL)<<(exponent-1);
                a[row*3+col]=(bits>>63)==0?integer:-integer;
            }
            for(int row=0;row<3;row++)for(int col=0;col<3;col++) {
                budget.Work(16384);int r1=(row+1)%3,r2=(row+2)%3,c1=(col+1)%3,c2=(col+2)%3;
                cofactor[row*3+col]=a[r1*3+c1]*a[r2*3+c2]-a[r1*3+c2]*a[r2*3+c1];
            }
            budget.Work(32768);BigInteger determinant=a[0]*cofactor[0]+a[1]*cofactor[1]+a[2]*cofactor[2];
            if(determinant.IsZero)throw budget.Unsupported("GroupColorMappingNotInvertible",source);
            var values=new double[9];
            try {
                for(int row=0;row<3;row++)for(int col=0;col<3;col++)values[row*3+col]=GroupRational(cofactor[col*3+row],determinant,source);
                return values;
            }
            catch{Array.Clear(values);throw;}
        }
        finally{budget.Release(scratch);}
    }
    private double GroupRational(BigInteger numerator,BigInteger denominator,PdfRenderSource source)
    {
        if(numerator.IsZero)return 0;
        budget.Work(32768);int sign=numerator.Sign*denominator.Sign; numerator=BigInteger.Abs(numerator);denominator=BigInteger.Abs(denominator);
        int exponent=checked((int)(numerator.GetBitLength()-denominator.GetBitLength()));
        bool below=exponent>=0?numerator<(denominator<<exponent):(numerator<<-exponent)<denominator;
        if(below)exponent--;exponent+=1074;
        if(exponent>1023)throw budget.Unsupported("GroupColorMappingNotRepresentable",source);
        int shift=exponent>=-1022?1074+52-exponent:2148;
        BigInteger quotient=BigInteger.DivRem(numerator<<shift,denominator,out BigInteger remainder);
        int comparison=(remainder<<1).CompareTo(denominator);
        if(comparison>0||comparison==0&&!quotient.IsEven)quotient++;
        double result=Math.ScaleB((double)quotient,exponent>=-1022?exponent-52:-1074);
        if(result==0||!double.IsFinite(result))throw budget.Unsupported("GroupColorMappingNotRepresentable",source);
        return sign<0?-result:result;
    }
    private void ReleaseGroupColorScratch()
    {
        if(groupInverses.Length==0)return;
        foreach(var entry in groupInverses)if(entry is not null)Array.Clear(entry.Values);
        Array.Clear(groupInverses);groupInverses=[];lastGroupInverse=null;budget.Release(GroupCacheStorage);
    }
    private double GroupDot(ReadOnlySpan<double> row,ReadOnlySpan<double> value,PdfRenderSource source)=>GAdd(GAdd(GMul(row[0],value[0],source),GMul(row[1],value[1],source),source),GMul(row[2],value[2],source),source);
    private double GAdd(double a,double b,PdfRenderSource source){budget.Work(1);return GFinite(a+b,source);}
    private double GSub(double a,double b,PdfRenderSource source){budget.Work(1);return GFinite(a-b,source);}
    private double GMul(double a,double b,PdfRenderSource source){budget.Work(1);return GFinite(a*b,source);}
    private double GDiv(double a,double b,PdfRenderSource source){budget.Work(1);return GFinite(a/b,source);}
    private double GPow(double a,double b,PdfRenderSource source){budget.Work(1);return GFinite(Math.Pow(a,b),source);}
    private double GFinite(double value,PdfRenderSource source)=>double.IsFinite(value)?value:throw budget.Unsupported("GroupColorMappingNotRepresentable",source);
}
