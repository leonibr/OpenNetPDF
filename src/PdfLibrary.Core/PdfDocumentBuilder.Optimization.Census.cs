namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Per physical stream, deliberately retained until output completes. A
    // selected encrypted writer can project each payload's encoded extent here
    // (IV/padding are per stream), without changing plaintext comparisons.
    private long OptimizationOutputStreamLength(int objectNumber,long plaintextEncodedBytes,bool baseline = false)
    {
        if(!baseline||saveLinearization is null||saveEncryption is null)
            return EncryptionCensusStreamLength(plaintextEncodedBytes);
        // A hypothetical baseline consumes no final cipher admissions. Its
        // length must still be representable by the selected offset profile.
        try
        {
            long length=PdfEncryptionContext.CiphertextLength(plaintextEncodedBytes);
            if(length<=uint.MaxValue)return length;
        }
        catch(OverflowException) { }
        var error=new PdfException("UnsupportedFeature",optimizationPlan?.Operation??"Save",featureId:"PDF-061");
        error.Data["PdfLibrary.LinearizationReason"]="I54-offset-profile";throw error;
    }

    private void PrepareOptimizationBaseline(Action<long> charge,PdfContentCompression compression,PdfContentCompression imageCompression,long outputLimit,
        CancellationToken token,long started,TimeSpan deadline,ref long work,string operation,
        PdfLinearizationBudget? linearizationBudget = null)
    {
        if(saveOptimization is not { } settings)return;
        var plan=new OptimizationPlan(this,settings,0,charge,operation,token,started,deadline);optimizationPlan=plan;
        SavedFont[]? fonts=null;SavedImage[]? images=null;
        bool previousCounting=saveEncryptionCounting,previousPlaintext=saveEncryptionPlaintext;
        var encryption=saveEncryption;
        bool previousProjection=encryption?.LinearizationBaselineCounting??false;
        long preparationLimit=linearizationBudget is null?outputLimit:uint.MaxValue;
        try
        {
            if(linearizationBudget is not null)
            {
                saveLinearizationBaseline=null;
                saveEncryptionCounting=true;saveEncryptionPlaintext=false;
                if(encryption is not null)encryption.LinearizationBaselineCounting=true;
            }
            // These are the same actual producers used by the final save. Their
            // work/lifetime counters are the owning operation's counters. No
            // destination, public Save reentry or independent allowance exists.
            PrepareTransparencySave(checked((int)(3L+pageCount+(documentInfo is null?0:1)+savedOrdinaryContentPages+usedFontObjectCount+usedImageObjectCount
                +savedCopiedObjects+ScaleObjectCount+PatternScopeObjectCount)),compression,preparationLimit,token,started,deadline,ref work,operation);
            PrepareSubsets(token,started,deadline,ref work,operation);PreparePageScaleSave(plan.Work,operation);
            long scratch=checked(512+32L*(usedFontCount+usedImageCount));plan.Reserve(scratch);
            fonts=new SavedFont[usedFontCount];images=new SavedImage[usedImageCount];
            int number=checked(3+pageCount+(documentInfo is null?0:1)+savedOrdinaryContentPages);
            for(var use=usedFonts;use is not null;use=use.Next)
            {plan.Work(1);if(use.Id<=0)continue;fonts[use.Id-1]=new(use,number);number=checked(number+FontObjectCount(use.Font));}
            for(var use=usedImages;use is not null;use=use.Next)
            {plan.Work(1);if(use.Id<=0)continue;images[use.Id-1]=PrepareImage(new(use,number),imageCompression,plan.Work,operation);number=checked(number+use.Image.ObjectCount);}
            foreach(var page in pages.AsSpan(0,pageCount))
            {
                plan.Work(1);if(UsePatternPageScope(page)||page.Content is not { } content)continue;
                if(compression==PdfContentCompression.Flate)
                {var encoded=EncodeContent(content,null,preparationLimit,ref work,token,started,deadline,operation);content.Bytes=encoded.Bytes;content.EncodedTrailer=encoded.Trailer;}
                else
                {
                    long length=0;EmitTransparencyContent(content,text=>length=checked(length+text.Length),ref work,operation);
                    plan.Work(length);RequireCapacity(options.MaxContentBytesPerStream,length,"MaxContentBytesPerStream",operation);
                    RequireCapacity(options.MaxLifetimeContentBytes-lifetimeContentBytes,length,"MaxLifetimeContentBytes",operation);
                    lifetimeContentBytes=checked(lifetimeContentBytes+length);content.Bytes=length;
                }
            }
            CaptureOptimizationStreams(plan,fonts,images,null,plan.BaselineStreams);
            if(linearizationBudget is not null)
                CaptureLinearizationOptimizationBaseline(linearizationBudget,plan,fonts,images,compression,
                    token,started,deadline,ref work,operation);
            plan.Release(scratch);
        }
        finally
        {
            saveEncryptionCounting=previousCounting;saveEncryptionPlaintext=previousPlaintext;
            if(encryption is not null)encryption.LinearizationBaselineCounting=previousProjection;
            if(fonts is not null)Array.Clear(fonts);if(images is not null)Array.Clear(images);
            ReleaseOptionalInventoryAnchors();ReleaseOptionalContentPlan();ReleasePortfolioPlan();ReleaseAttachmentPlan();ReleaseNavigationObjectFacts();ReleaseNavigationPlan();
            ReleaseOutputIntentStreams();ReleasePatternPageScopes();ReleaseSubsets();
            // Baseline copied reachability remains authoritative until the
            // requested removal pass; only private preparation owners retire.
        }
    }

    private void CaptureOptimizationStreams(OptimizationPlan plan,SavedFont[]? fonts,SavedImage[]? images,long[]? pageLengths,Dictionary<int,long> result)
    {
        int contentNumber=checked(3+pageCount+(documentInfo is null?0:1));
        for(int i=0;i<pageCount;i++)
        {
            plan.Work(1);var page=pages[i];if(page.Content is null||UsePatternPageScope(page))continue;
            Add(contentNumber++,pageLengths is null?page.Content.Bytes:pageLengths[i]);
        }
        foreach(var saved in fonts??[])
        {
            plan.Work(1);var font=saved.Use.Font;int first=saved.FirstObject;
            if(saved.Use.Shaped||font.Unicode is not null)
            {
                var encoding=ShapedEncodingFor(saved.Use,plan.Work);var subset=FindSubset(font,saved.Use.Shaped);
                Add(first+3,subset?.Bytes.Length??font.Length);Add(first+4,encoding.CidToGidMap.Length);Add(first+5,encoding.ToUnicode.Length);
            }
            else if(font.Metrics!.IsCff)
            {Add(first+2,font.Length);Add(first+3,checked(CffCmapStart.Length+95L*12+CmapEnd.Length));}
            else
            {Add(first+3,FindSubset(font)?.Bytes.Length??font.Length);Add(first+4,254);Add(first+5,checked(CmapStart.Length+95L*14+CmapEnd.Length));}
        }
        foreach(var saved in images??[])
        {
            plan.Work(1);var image=saved.Use.Image;
            if(image.IsPng)
            {Add(saved.Object,saved.Compressed?saved.ColorLength:image.Payload.Length);if(image.HasAlpha)Add(saved.Object+1,saved.Compressed?saved.AlphaLength:image.Alpha.Length);}
            else{Add(saved.Object,image.Length);if(image.HasGlobals)Add(saved.Object+1,image.GlobalsLength);}
        }
        for(var batch=copiedBatches;batch is not null;batch=batch.Next)
        foreach(var obj in batch.Objects)
        {plan.Work(1);if(obj.SaveReachable&&obj.ContentEditImage is null&&obj.FormFont is null&&OptimizationStream(obj) is { } bytes)Add(obj.SaveObject,bytes.Length);}
        int frameNumber=checked(3+pageCount+(documentInfo is null?0:1)+savedOrdinaryContentPages+usedFontObjectCount+usedImageObjectCount+savedCopiedObjects);
        foreach(var page in pages.AsSpan(0,pageCount))
        {plan.Work(1);if(page.HasFrame){Add(frameNumber++,CountPageFrame(page,true,plan.Work));Add(frameNumber++,CountPageFrame(page,false,plan.Work));}}
        if(patternPageScopes is { } scopes)foreach(var scope in scopes){plan.Work(1);if(scope is not null)Add(scope.Object,scope.Encoding.Bytes);}
        for(var group=transparencyGroups;group is not null;group=group.Next)
        {plan.Work(1);if(group.Used&&group.Content is { } content)Add(group.Object,content.Bytes);}
        for(var pattern=patterns;pattern is not null;pattern=pattern.Next)
        {plan.Work(1);if(pattern.Used&&pattern.Shading is null&&pattern.Content is { } content)Add(pattern.Object,content.Bytes);}
        for(var shading=patternShadings;shading is not null;shading=shading.Next)
        {plan.Work(1);if(shading.Used&&shading.Type>=4)Add(shading.Object,shading.EncodedBytes);}
        for(var function=patternFunctions;function is not null;function=function.Next)
        {plan.Work(1);if(function.Used&&function.Type is 0 or 4)Add(function.Object,function.EncodedBytes);}
        for(var color=colorSpaces;color is not null;color=color.Next)
        {plan.Work(1);if(color.Used&&color.IccStreamOwner is null&&color.IccStreamObject>0)Add(color.IccStreamObject,color.IccEncodedBytes);}
        for(var profile=iccProfiles;profile is not null;profile=profile.Next)
        {plan.Work(1);if(profile.IntentStream is { } stream)Add(stream.IccStreamObject,stream.IccEncodedBytes);}
        if(xmpObject>0)Add(xmpObject,xmpEncodedBytes);
        foreach(var attachment in savedAttachments)
        {plan.Work(1);if(attachment.Native is null)Add(attachment.PayloadObject,attachment.Length);}
        // Imported attachment/portfolio graphs have their own numbered output
        // inventory, outside copiedBatches. Both native writers emit these exact
        // payloads; multiple Filespec references must not count a stream twice.
        foreach(var node in savedNativeAttachments)
        {plan.Work(1);if(node.Object.Stream is { } stream)Add(node.Object.SaveObject,stream.LongLength);}

        void Add(int number,long bytes)
        {
            plan.Work(1);if(number<=0||bytes<0)throw new InvalidOperationException("An encoded stream has no prepared physical identity.");
            if(result.TryGetValue(number,out long previous)){if(previous!=bytes)throw new InvalidOperationException("Conflicting physical stream lengths.");return;}
            if(bytes>plan.Limits.Stream)throw plan.Limit("MaxOptimizationStreamBytes");
            plan.Object();plan.Encoded(bytes);plan.Reserve(128);result.Add(number,bytes);
        }
    }
}
