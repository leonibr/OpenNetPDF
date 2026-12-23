namespace PdfLibrary;

public static class PdfRedactor
{
    public static PdfRedactionReport Redact(PdfDocument source, Stream destination, PdfRedactionOptions options,
        CancellationToken cancellationToken = default)
    {
        var pending = Execute(source,destination,options,false,cancellationToken);
        if (!pending.IsCompleted) throw new InvalidOperationException("Synchronous redaction suspended.");
        return pending.GetAwaiter().GetResult();
    }
    public static async Task<PdfRedactionReport> RedactAsync(PdfDocument source, Stream destination,
        PdfRedactionOptions options, CancellationToken cancellationToken = default)
        => await Execute(source,destination,options,true,cancellationToken).ConfigureAwait(false);

    private static async ValueTask<PdfRedactionReport> Execute(PdfDocument source, Stream destination,
        PdfRedactionOptions options, bool asynchronous, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source); ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(options); Validate(options,asynchronous);
        var budget = new RedactionBudget(options.Limits,options.Deadline,asynchronous,token);
        int count=options.Regions.Count;
        if(count==0&&options.TextMatches.Count==0&&options.ImageRemovalRegions.Count==0&&options.ImageSampleReplacementRegions.Count==0&&options.ImageStencilErasureRegions.Count==0&&options.ImageCropRegions.Count==0)
            throw new ArgumentException("At least one removal request is required.",nameof(options));
        var matches=SnapshotText();
        if((long)count+options.TextMatches.Count+options.ImageRemovalRegions.Count+options.ImageSampleReplacementRegions.Count+options.ImageStencilErasureRegions.Count+options.ImageCropRegions.Count>options.Limits.MaxRequests)throw budget.Limit("MaxRequests");
        budget.Reserve(checked(256L+112L*count));budget.Work(count);
        var regions=new PdfRedactionRegion[count];var pageIndices=new int[count];
        for(int i=0;i<count;i++)
        {
            budget.Work(1);var region=options.Regions[i];var box=region?.Bounds;
            if(region is null||box is null||region.PageIndex<0||!double.IsFinite(box.Left)||!double.IsFinite(box.Bottom)
                ||!double.IsFinite(box.Right)||!double.IsFinite(box.Top)||box.Left>=box.Right||box.Bottom>=box.Top)
                throw new ArgumentException("Regions need a nonnegative page and finite positive box.",nameof(options));
            regions[i]=new(region.PageIndex,new(box.Left,box.Bottom,box.Right,box.Top));pageIndices[i]=region.PageIndex;
        }
        if(options.Regions.Count!=count)throw new ArgumentException("Regions changed during snapshot.",nameof(options));
        var imageRegions=SnapshotImages();var sampleRegions=SnapshotSamples();var stencilRegions=SnapshotStencils();var cropRegions=SnapshotCrops();
        budget.ImageSampleRegions=sampleRegions;budget.ImageStencilRegions=stencilRegions;budget.ImageCropRegions=cropRegions;
        int pageRequestCount=checked(pageIndices.Length+imageRegions.Length+sampleRegions.Length+stencilRegions.Length+cropRegions.Length);
        budget.Reserve(64L+4L*pageRequestCount);budget.Work(pageRequestCount);
        var allPageIndices=new int[pageRequestCount];
        pageIndices.CopyTo(allPageIndices,0);for(int i=0;i<imageRegions.Length;i++)allPageIndices[pageIndices.Length+i]=imageRegions[i].PageIndex;
        for(int i=0;i<sampleRegions.Length;i++)allPageIndices[pageIndices.Length+imageRegions.Length+i]=sampleRegions[i].PageIndex;
        for(int i=0;i<stencilRegions.Length;i++)allPageIndices[pageIndices.Length+imageRegions.Length+sampleRegions.Length+i]=stencilRegions[i].PageIndex;
        for(int i=0;i<cropRegions.Length;i++)allPageIndices[pageIndices.Length+imageRegions.Length+sampleRegions.Length+stencilRegions.Length+i]=cropRegions[i].PageIndex;
        budget.Reserve(2048);
        using var plan=new RedactionPathPlan(budget,regions,options.SharedContentPolicy,matches,imageRegions,sampleRegions,stencilRegions,cropRegions);
        PdfRedactionReport? report=null;bool owned=false;
        try
        {
            await source.ExecuteRedaction(budget,allPageIndices,destination,plan.Observe,Consume,asynchronous,()=>owned=true,Cleanup).ConfigureAwait(false);
        }
        catch(Exception error)
        {
            var mapped=Remap(error,budget.Operation);
            if(ReferenceEquals(mapped,error))throw;
            throw mapped;
        }
        return report!;

        string[] SnapshotText()
        {
            int length=options.TextMatches.Count;
            if((long)length+count+options.ImageRemovalRegions.Count+options.ImageSampleReplacementRegions.Count+options.ImageStencilErasureRegions.Count+options.ImageCropRegions.Count>options.Limits.MaxRequests)throw budget.Limit("MaxRequests");
            budget.Reserve(64L+8L*length);budget.Work(length);var result=new string[length];
            for(int i=0;i<length;i++)
            {
                string value=options.TextMatches[i];
                if(string.IsNullOrEmpty(value))throw new ArgumentException("Text matches must be nonempty UTF16 strings.",nameof(options));
                budget.TextCodeUnits(value.Length);budget.Reserve(64L+2L*value.Length);budget.Work(value.Length);
                for(int at=0;at<value.Length;at++)
                {budget.Work(1);if(char.IsHighSurrogate(value[at])){if(++at>=value.Length||!char.IsLowSurrogate(value[at]))throw new ArgumentException("Invalid UTF16 text match.",nameof(options));}else if(char.IsLowSurrogate(value[at]))throw new ArgumentException("Invalid UTF16 text match.",nameof(options));}
                result[i]=value; // strings are immutable; retain only the bounded caller value, not another secret string copy.
            }
            if(options.TextMatches.Count!=length)throw new ArgumentException("Text matches changed during snapshot.",nameof(options));
            return result;
        }
        PdfRedactionRegion[] SnapshotImages()
        {
            int length=options.ImageRemovalRegions.Count;budget.Reserve(64L+112L*length);budget.Work(length);
            var result=new PdfRedactionRegion[length];
            for(int i=0;i<length;i++)
            {
                var region=options.ImageRemovalRegions[i];var box=region?.Bounds;budget.Work(1);
                if(region is null||box is null||region.PageIndex<0||!double.IsFinite(box.Left)||!double.IsFinite(box.Right)||!double.IsFinite(box.Bottom)||!double.IsFinite(box.Top)||box.Left>=box.Right||box.Bottom>=box.Top)
                    throw new ArgumentException("Invalid image region.",nameof(options));
                result[i]=new(region.PageIndex,new(box.Left,box.Bottom,box.Right,box.Top));
            }
            if(options.ImageRemovalRegions.Count!=length)throw new ArgumentException("Image regions changed during snapshot.",nameof(options));
            budget.ImageRequestCount=length;budget.ImageRemovalRequestCount=length;return result;
        }
        PdfRedactionRegion[] SnapshotSamples()
        {
            int length=options.ImageSampleReplacementRegions.Count;budget.Reserve(64L+112L*length);budget.Work(length);
            var result=new PdfRedactionRegion[length];
            for(int i=0;i<length;i++)
            {
                var region=options.ImageSampleReplacementRegions[i];var box=region?.Bounds;budget.Work(1);
                if(region is null||box is null||region.PageIndex<0||!double.IsFinite(box.Left)||!double.IsFinite(box.Right)||!double.IsFinite(box.Bottom)||!double.IsFinite(box.Top)||box.Left>=box.Right||box.Bottom>=box.Top)
                    throw new ArgumentException("Invalid image sample replacement region.",nameof(options));
                result[i]=new(region.PageIndex,new(box.Left,box.Bottom,box.Right,box.Top));
            }
            if(options.ImageSampleReplacementRegions.Count!=length)throw new ArgumentException("Image sample regions changed during snapshot.",nameof(options));
            budget.ImageRequestCount=checked(budget.ImageRequestCount+length);
            return result;
        }
        PdfRedactionRegion[] SnapshotStencils()
        {
            int length=options.ImageStencilErasureRegions.Count;budget.Reserve(64L+112L*length);budget.Work(length);
            var result=new PdfRedactionRegion[length];
            for(int i=0;i<length;i++)
            {
                var region=options.ImageStencilErasureRegions[i];var box=region?.Bounds;budget.Work(1);
                if(region is null||box is null||region.PageIndex<0||!double.IsFinite(box.Left)||!double.IsFinite(box.Right)||!double.IsFinite(box.Bottom)||!double.IsFinite(box.Top)||box.Left>=box.Right||box.Bottom>=box.Top)
                    throw new ArgumentException("Invalid image stencil erasure region.",nameof(options));
                result[i]=new(region.PageIndex,new(box.Left,box.Bottom,box.Right,box.Top));
            }
            if(options.ImageStencilErasureRegions.Count!=length)throw new ArgumentException("Image stencil regions changed during snapshot.",nameof(options));
            budget.ImageRequestCount=checked(budget.ImageRequestCount+length);
            return result;
        }
        PdfRedactionRegion[] SnapshotCrops()
        {
            int length=options.ImageCropRegions.Count;budget.Reserve(64L+112L*length);budget.Work(length);
            var result=new PdfRedactionRegion[length];
            for(int i=0;i<length;i++)
            {
                var region=options.ImageCropRegions[i];var box=region?.Bounds;budget.Work(1);
                if(region is null||box is null||region.PageIndex<0||!double.IsFinite(box.Left)||!double.IsFinite(box.Right)||!double.IsFinite(box.Bottom)||!double.IsFinite(box.Top)||box.Left>=box.Right||box.Bottom>=box.Top)
                    throw new ArgumentException("Invalid image crop region.",nameof(options));
                result[i]=new(region.PageIndex,new(box.Left,box.Bottom,box.Right,box.Top));
            }
            if(options.ImageCropRegions.Count!=length)throw new ArgumentException("Image crop regions changed during snapshot.",nameof(options));
            budget.ImageRequestCount=checked(budget.ImageRequestCount+length);return result;
        }

        async ValueTask Cleanup(Exception? primary)
        {
            plan.Dispose();
            if(owned&&!options.LeaveOpen)
            {
                try{if(asynchronous)await destination.DisposeAsync().ConfigureAwait(false);else destination.Dispose();}
                catch when(primary is not null){try{primary.Data["PdfLibrary.CleanupFailed"]=true;}catch{}}
                catch{if(report is null)throw;report.MarkCleanupFailed();}
            }
        }

        async ValueTask Consume(PdfRedactionCandidate candidate)
        {
            plan.Prepare(candidate);
            var scratch=await RedactionScratch.Create(options,budget,asynchronous,candidate).ConfigureAwait(false);
            Exception? failure=null;
            try
            {
                await candidate.WriteAsync(scratch,asynchronous).ConfigureAwait(false);
                budget.Check();long length=scratch.Length;
                // All report allocations and diagnostic limits precede caller output.
                report=plan.Report(length,false);
                await scratch.CopyCandidate(destination,asynchronous).ConfigureAwait(false);
            }
            catch(Exception error){failure=error;throw;}
            finally
            {
                try{await scratch.DisposeAsync().ConfigureAwait(false);}
                catch when(failure is not null){try{failure.Data["PdfLibrary.CleanupFailed"]=true;}catch{}}
            }
        }
    }

    private static Exception Remap(Exception error,string operation)
    {
        if(error is not PdfException pdf||pdf.Operation==operation)return error;
        var mapped=new PdfException(pdf.Code,operation,pdf.LimitName,
            pdf.Code=="ResourceLimitExceeded"?"PDF-080":pdf.FeatureId,pdf.SourceOffset,pdf.RecoveryFailureReason)
            {ShapingFailure=pdf.ShapingFailure};
        foreach(System.Collections.DictionaryEntry pair in pdf.Data)mapped.Data[pair.Key]=pair.Value;
        return mapped;
    }
    private static void Validate(PdfRedactionOptions options,bool asynchronous)
    {
        var l=options.Limits;
        if(l is null||options.Regions is null||options.TextMatches is null||options.ImageRemovalRegions is null||options.ImageSampleReplacementRegions is null||options.ImageStencilErasureRegions is null||options.ImageCropRegions is null)throw new ArgumentException("Requests and limits are required.",nameof(options));
        if(l.MaxRequests<=0||l.MaxPages<=0||l.MaxProgramObjects<=0||l.MaxProgramInvocations<=0||l.MaxGraphEdges<=0
            ||l.MaxDepth<=0||l.MaxPaintUnits<=0||l.MaxPathSegments<=0||l.MaxDecodedBytes<=0||l.MaxRewrittenBytes<=0
            ||l.MaxOutputBytes<=0||l.MaxScratchBytes<=0||l.MaxAccountedStorageBytes<=0||l.MaxWork<=0||l.MaxDiagnostics<=0
            ||l.MaxTextCodeUnits<=0||l.MaxGlyphs<=0||l.MaxFontBytes<=0||l.MaxImages<=0||l.MaxImagePixels<=0
            ||l.MaxImageSamples<=0||l.MaxImageDimension<=0||l.MaxImageRowBytes<=0||l.MaxImageEncodedBytes<=0
            ||options.Deadline<=TimeSpan.Zero||options.Deadline==Timeout.InfiniteTimeSpan)
            throw new ArgumentOutOfRangeException(nameof(options),"Positive finite redaction limits are required.");
        if(options.SharedContentPolicy is not PdfRedactionSharedContentPolicy.RemoveAllAffectedUses and not PdfRedactionSharedContentPolicy.RefuseShared)
            throw new ArgumentOutOfRangeException(nameof(options),"Unknown shared-content policy.");
        if(asynchronous?options.AsyncScratchFactory is null:options.ScratchFactory is null)
            throw new ArgumentException("A matching scratch factory is required.",nameof(options));
    }
}
