namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private PdfOptimizationReport? StageOptimization(SavedFont[]? fonts,SavedImage[]? images,int objectSlots,Action<long> charge,string operation,
        CancellationToken token,long started,TimeSpan deadline,long[]? pageLengths=null)
    {
        if(saveOptimization is not { } settings)return null;
        var plan=optimizationPlan??new OptimizationPlan(this,settings,0,charge,operation,token,started,deadline);optimizationPlan=plan;
        plan.RebindParentCharge(charge);
        plan.AllocateAliases(objectSlots);
        CaptureOptimizationStreams(plan,fonts,images,pageLengths,plan.FinalStreams);
        if(saveLossyImages is { } lossy){StageLossyImages(plan,images??[],lossy);StageLossyCopiedImages(plan,lossy);}
        if(settings.Recompress)StageOptimizationRecompression(plan);
        RefreshOptimizationRecompressedClosure(plan);
        if(settings.Deduplicate){StageOptimizationCopied(plan);StageOptimizationFonts(plan,fonts??[]);StageOptimizationImages(plan,images??[]);}
        ApplyOptimizationCopiedAliases();
        RefreshLossyCopiedEntryLengths(plan);
        var report=plan.Freeze();
        if(saveLossyImages is { } bounds)
        {
            plan.Reserve(checked(256L+16L*plan.LossyEntries.Count));plan.Work(plan.LossyEntries.Count);
            saveLossyReport=new(bounds.Width,bounds.Height,plan.LossyChanged,report.BaselineEncodedStreamBytes!.Value,
                report.OutputEncodedStreamBytes!.Value,plan.LossyEntries.ToArray());
        }
        return saveLosslessRequested?report:null;
    }

    private void StageOptimizationFonts(OptimizationPlan plan,SavedFont[] fonts)
    {
        // Canonical resource-local numbers preserve internal references while
        // removing only the unrelated output base from the equality witness.
        for(int i=0;i<fonts.Length;i++)
        {
            plan.Object(FontObjectCount(fonts[i].Use.Font));
            if((FindSubset(fonts[i].Use.Font,fonts[i].Use.Shaped)?.Bytes.Length??fonts[i].Use.Font.Length)>plan.Limits.Stream)
                throw plan.Limit("MaxOptimizationStreamBytes");
            using var current=Capture(fonts[i]);
            for(int j=0;j<i;j++)
            {
                plan.Edge();if(plan.FontAliases.Contains(fonts[j].Use))continue;
                if(FontObjectCount(fonts[i].Use.Font)!=FontObjectCount(fonts[j].Use.Font))continue;
                using var previous=Capture(fonts[j]);
                if(!plan.Bytes(current.Bytes,previous.Bytes))continue;
                int count=FontObjectCount(fonts[i].Use.Font);
                plan.Alias(fonts[i].FirstObject,fonts[j].FirstObject,count);
                plan.Reserve(128);plan.FontAliases.Add(fonts[i].Use);
                fonts[i]=fonts[i] with{FirstObject=fonts[j].FirstObject};break;
            }
        }
        OptimizationBytes Capture(SavedFont saved)
        {
            plan.Reserve(1024);
            plan.Capturing=true;
            try
            {
                long length=0;
                EmitFontObjects(new(saved.Use,1),null,()=>length,CountText,CountBytes,plan.Work,plan.Operation);
                if(length>Array.MaxLength)throw plan.Limit("MaxOptimizationAccountedStorageBytes");
                var result=new OptimizationBytes(plan,(int)length);
                try
                {
                    int at=0;long position=0;
                    EmitFontObjects(new(saved.Use,1),null,()=>position,Text,Raw,plan.Work,plan.Operation);
                    if(at!=result.Bytes.Length)throw new InvalidOperationException("Optimization font serialization changed.");
                    return result;
                    void Text(ReadOnlySpan<char> value)
                    {
                        for(int offset=0;offset<value.Length;offset+=1024)
                        {
                            int n=Math.Min(1024,value.Length-offset);plan.Work(n);
                            if(n>result.Bytes.Length-at)throw new InvalidOperationException("Optimization font serialization grew.");
                            for(int k=0;k<n;k++)
                            {char ch=value[offset+k];if(ch>255)throw new InvalidOperationException("A font serializer emitted a non-byte character.");result.Bytes[at++]=(byte)ch;}
                            position+=n;
                        }
                    }
                    void Raw(ReadOnlySpan<byte> value)
                    {
                        for(int offset=0;offset<value.Length;offset+=1024)
                        {
                            int n=Math.Min(1024,value.Length-offset);plan.Work(n);
                            if(n>result.Bytes.Length-at)throw new InvalidOperationException("Optimization font serialization grew.");
                            value.Slice(offset,n).CopyTo(result.Bytes.AsSpan(at,n));at+=n;position+=n;
                        }
                    }
                }
                catch{result.Dispose();throw;}
                void CountText(ReadOnlySpan<char> value){plan.Work(value.Length);length=checked(length+value.Length);}
                void CountBytes(ReadOnlySpan<byte> value){plan.Work(value.Length);length=checked(length+value.Length);}
            }
            finally{plan.Capturing=false;plan.Release(1024);}
        }
    }

    private void StageOptimizationImages(OptimizationPlan plan,SavedImage[] images)
    {
        const long scratch=8192;plan.Reserve(scratch);char[]? first=null,second=null;
        try
        {
            plan.Work(4096);first=new char[1024];second=new char[1024];
            for(int i=0;i<images.Length;i++)
            {
                var image=images[i].Use.Image;plan.Object(image.ObjectCount);
                if(Identity(image)){plan.Notice(PdfOptimizationReason.IdentityPreserved);continue;}
                for(int j=0;j<i;j++)
                {
                    plan.Edge();if(plan.ImageAliases.Contains(images[j].Use))continue;
                    var other=images[j].Use.Image;if(Identity(other))continue;
                    if(LossyReplacement(image) is not null||LossyReplacement(other) is not null)
                    {
                        if(image.ObjectCount!=other.ObjectCount||!SameLossyFinalImages(plan,images[i],images[j]))continue;
                        plan.Alias(images[i].Object,images[j].Object,image.ObjectCount);
                        plan.Reserve(128);plan.ImageAliases.Add(images[i].Use);
                        images[i]=images[i] with{Object=images[j].Object};break;
                    }
                    if(image.Kind!=other.Kind||image.ObjectCount!=other.ObjectCount||image.IsPng!=other.IsPng)continue;
                    var a=images[i] with{Object=1};var b=images[j] with{Object=1};
                    if(!Header(a,b,false))continue;
                    if(image.IsPng&&image.HasAlpha&&!Header(a,b,true))continue;
                    if(!plan.Bytes(image.Payload.Span[..image.Length],other.Payload.Span[..other.Length]))continue;
                    if(image.IsPng&&image.HasAlpha&&!plan.Bytes(image.Alpha.Span,other.Alpha.Span))continue;
                    if(image.HasGlobals&&(!plan.Bytes(image.Globals.Span[..image.GlobalsLength],other.Globals.Span[..other.GlobalsLength])
                        ||!Globals(a,b)))continue;
                    plan.Alias(images[i].Object,images[j].Object,image.ObjectCount);
                    plan.Reserve(128);plan.ImageAliases.Add(images[i].Use);
                    images[i]=images[i] with{Object=images[j].Object};break;
                }
            }
            bool Header(SavedImage a,SavedImage b,bool alpha)
            {
                plan.Work(2048);
                int an=a.Use.Image.IsPng?FormatPngObject(a,alpha,first!):FormatImageObject(a,first!);
                int bn=b.Use.Image.IsPng?FormatPngObject(b,alpha,second!):FormatImageObject(b,second!);
                if(an!=bn)return false;
                return plan.Bytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(first.AsSpan(0,an)),
                    System.Runtime.InteropServices.MemoryMarshal.AsBytes(second.AsSpan(0,bn)));
            }
            bool Globals(SavedImage a,SavedImage b)
            {
                plan.Work(256);int an=FormatImageGlobalsObject(a,first!),bn=FormatImageGlobalsObject(b,second!);
                return an==bn&&plan.Bytes(System.Runtime.InteropServices.MemoryMarshal.AsBytes(first.AsSpan(0,an)),
                    System.Runtime.InteropServices.MemoryMarshal.AsBytes(second.AsSpan(0,bn)));
            }
        }
        finally{if(first is not null)Array.Clear(first);if(second is not null)Array.Clear(second);first=second=null;plan.Release(scratch);}
        bool Identity(PdfImage image)
        {
            plan.Work(1);if(image.OptionalContentIdentity is not null||plan.IdentityImages.Contains(image))return true;
            for(var item=authoredStructure?.FirstObject;item is not null;item=item.Next)
            {plan.Work(1);if(ReferenceEquals(item.Target,image))return true;}
            return false;
        }
    }

    private sealed class OptimizationBytes:IDisposable
    {
        private readonly OptimizationPlan plan;
        internal byte[] Bytes;
        private readonly long storage;
        internal OptimizationBytes(OptimizationPlan plan,int count)
        {
            this.plan=plan;storage=checked(128L+count);plan.Reserve(storage);
            try{plan.Work(2L*count);Bytes=new byte[count];}
            catch{plan.Release(storage);throw;}
        }
        public void Dispose(){if(Bytes is { } bytes){Bytes=null!;Array.Clear(bytes);plan.Release(storage);}}
    }
}
