namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // Replay the already admitted mask through the same content interpreter at
    // the first visible use. The source dispatcher is suspended by the caller;
    // canvas callbacks therefore never perform source I/O.
    private ValueTask MaterializeRenderingMask(RenderingDeferredMask pending,long origin,bool asynchronous)
        =>ExecuteRenderingIndependentForm(pending.Value.MaskGroup??throw budget.Malformed(origin),pending.Resources,pending,null,new(Offset:origin),asynchronous);

    private ValueTask ExecuteRenderingAppearance(Reference identity,Dictionary? resources,PdfAnnotationInfo annotation,PdfRenderSource source,bool asynchronous)
        =>ExecuteRenderingIndependentForm(identity,resources,null,annotation,source,asynchronous);

    private async ValueTask ExecuteRenderingIndependentForm(Reference identity,Dictionary? resources,RenderingDeferredMask? pending,
        PdfAnnotationInfo? annotation,PdfRenderSource source,bool asynchronous)
    {
        long origin=source.Offset??0;bool appearance=annotation is not null;
        budget.Storage(2048,origin);
        var oldProgram=textProgram;var oldResources=textResources;var oldRoot=rootTextResources;
        var oldResource=currentTransparencyResource;var oldExtract=extractCurrentPage;var oldMask=maskTextDepth;
        var oldCursor=objectCursor;var oldDecoder=liveTextDecoder;long oldEnd=asynchronous?0:lexer.End,oldPosition=asynchronous?0:lexer.Position;
        var oldState=renderingState;var oldPoint=renderingCurrentPoint;var oldStart=renderingSubpathStart;
        var oldInitial=renderingInitialMatrix;var oldTransparency=renderingInitialTransparency;var oldForms=renderingForms;
        var oldInitialLine=renderingInitialLine;var oldText=renderingTextInvocation;
        bool oldImagePending=renderingImagePending;var oldImageMatrix=renderingImageMatrix;
        var oldImageTransparency=renderingImageTransparency;var oldImageSource=renderingImageSource;var oldImageResources=sourceImageColorResources;
        var oldMaskRoot=renderingLayerMaskRoot;var oldMaskMatrix=renderingLayerMaskMatrix;
        var oldAppearanceRoot=renderingAppearanceRoot;var oldAppearanceMatrix=renderingAppearanceMatrix;
        var oldStructureOwner=structureAppearanceAdmissionOwner;
        var oldGeometryObserver=annotationGeometryObserver;
        bool oldCurrent=renderingCurrent;
        bool oldColors=renderingInitialColors;int oldGraphics=renderingGraphics.Count,oldValidation=renderingValidationDepth;
        int oldNonordinary=structureNonordinaryResourceDepth;
        ContentLease? lease=null;Exception? primary=null;bool entered=false;
        try
        {
            DebitLiveTextDecoders();currentTransparencyResource=null;objectCursor=null;
            sourceImageColorResources=null;
            renderingForms=null;if(appearance)renderingCurrent=true;
            if(pending is not null)renderingState=pending.Graphics;
            renderingCurrentPoint=renderingSubpathStart=default;
            renderingInitialColors=false;renderingValidationDepth=0;
            textResources=rootTextResources=resources;extractCurrentPage=false;maskTextDepth=appearance?0:1;
            if(appearance)
            {
                budget.Storage(128,origin);
                structureAppearanceAdmissionOwner=source.ObjectNumber is { } number&&source.Generation is { } generation?new Reference(number,generation):null;
                annotationGeometryObserver=n=>budget.Work(n,origin);
                structureNonordinaryResourceDepth=0;
            }
            else structureNonordinaryResourceDepth++;
            TextFormDefinition definition;
            if(asynchronous)
            {
                var native=await ReadImportObjectAsync(identity).ConfigureAwait(false);
                if(!native.Stream||native.Value is not Dictionary dictionary)throw budget.Malformed(origin);
                definition=await ReadAsyncFormDefinition(dictionary,native.Start,identity:identity).ConfigureAwait(false);
            }
            else
            {
                lease=new ContentLease(this,identity,form:true);if(lease.IsImage)throw budget.Malformed(origin);lease.ContinueForm();
                definition=lease.Form??throw budget.Malformed(origin);
            }
            if(!appearance&&!definition.Transparency)throw budget.Malformed(origin);
            if(textFormInvocations>=extractionLimits.MaxFormInvocations)throw budget.Limit("MaxFormInvocations",origin);textFormInvocations++;
            int active=0;for(var frame=oldForms;frame is not null;frame=frame.Parent)
            {budget.Work(1,origin);if(++active>=extractionLimits.MaxFormDepth)throw budget.Limit("MaxFormDepth",origin);}
            if(!asynchronous&&definition.Transparency){if(transparencyInvocations>=budget.Limits.MaxTransparencyInvocations)throw budget.Limit("MaxTransparencyInvocations",origin);transparencyInvocations++;}
            int capacity=Math.Max(17,budget.Limits.MaxCompatibilityOperands);
            budget.Storage(8192L+96L*capacity,origin);
            textResources=rootTextResources=definition.Resources??resources;
            SourceTransparency invocation;TextGraphics text;TextMatrix outer;
            if(appearance)
            {
                invocation=SourceTransparency.Initial;text=default;outer=RenderingAppearancePlacement(definition,annotation!,source);
                RenderingColorStorage(256);
                var gray=await RenderingNamedColor(new Name("DeviceGray"u8.ToArray()),textResources,origin,asynchronous).ConfigureAwait(false);
                var black=RenderingSelection(gray,null,0,source);
                renderingInitialLine=new(1,0,0,10,ReadOnlyMemory<double>.Empty,0);
                renderingState=new(renderingInitialLine,gray,gray,FillSelection:black,StrokeSelection:black);
                renderingSink!.Save(source);
                renderingSink.LineStyle(renderingInitialLine,source);
                var view=RenderingAppearanceFixedView(annotation!);renderingSink.Matrix(new(view.A,view.B,view.C,view.D,view.E,view.F),source);
                var r=annotation!.Rectangle;
                renderingSink.Path(new(PdfRenderPathVerb.Move,new(r.Left,r.Bottom)),source);
                renderingSink.Path(new(PdfRenderPathVerb.Line,new(r.Right,r.Bottom)),source);
                renderingSink.Path(new(PdfRenderPathVerb.Line,new(r.Right,r.Top)),source);
                renderingSink.Path(new(PdfRenderPathVerb.Line,new(r.Left,r.Top)),source);
                renderingSink.Path(new(PdfRenderPathVerb.Close,new(r.Left,r.Bottom)),source);
                renderingSink.Clip(false,source);renderingSink.Paint(false,false,false,false,source);
            }
            else{invocation=pending!.Value;text=pending.Text;outer=invocation.MaskCtm;}
            var matrix=definition.Matrix.Then(outer);
            if(appearance){renderingAppearanceRoot=identity;renderingAppearanceMatrix=matrix;}
            else{renderingLayerMaskRoot=identity;renderingLayerMaskMatrix=matrix;}
            textProgram=new(capacity){Compatibility=new CompatibilityTracking(budget),CTM=matrix,
                Selected=text.Selected,Font=text.Font,Size=text.Size,CharacterSpacing=text.CharacterSpacing,WordSpacing=text.WordSpacing,
                HorizontalScale=appearance?1:text.HorizontalScale,Rise=text.Rise,Leading=text.Leading,RenderingMode=text.RenderingMode,
                Transparency=definition.Transparency?invocation.EnterGroup():invocation,OptionalObjectVisible=ExtractOptionalMembership(definition.OptionalMembership,origin)};
            await RenderingEnterForm(definition,identity,invocation,outer,!appearance,origin,asynchronous).ConfigureAwait(false);entered=true;
            if(asynchronous)await ReadAsyncTextProgram(identity,textResources,rootTextResources,formRoot:true).ConfigureAwait(false);
            else
            {
                var cursor=new TextFormCursor(this,lease!);
                objectCursor=new ForwardObjectCursor(budget,lexer,lease!.Start,0,cursor,untilDecodedEnd:true);
                liveTextDecoder=new(cursor,lease.Start,oldDecoder);
                ReadRawTextContent(identity,formRoot:true);FinishTextProgram();
            }
            RenderingExitForm();entered=false;
            if(appearance)renderingSink!.Restore(source);
            if(renderingGraphics.Count!=oldGraphics)throw budget.Malformed(origin);
            lease?.Close(null,seal:true);lease=null;
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            try{lease?.Close(primary,seal:false);}
            finally
            {
                // On failure the outer sink owner disposes any incomplete
                // group; cleanup must not emit more commands or mask a primary.
                _=entered;
                ClearSourceMarkerState(textProgram);textProgram=oldProgram;textResources=oldResources;rootTextResources=oldRoot;
                currentTransparencyResource=oldResource;extractCurrentPage=oldExtract;maskTextDepth=oldMask;
                objectCursor=oldCursor;liveTextDecoder=oldDecoder;if(!asynchronous){lexer.End=oldEnd;lexer.Position=oldPosition;}
                renderingState=oldState;renderingCurrentPoint=oldPoint;renderingSubpathStart=oldStart;
                renderingInitialMatrix=oldInitial;renderingInitialTransparency=oldTransparency;renderingForms=oldForms;renderingInitialColors=oldColors;
                renderingInitialLine=oldInitialLine;renderingTextInvocation=oldText;renderingValidationDepth=oldValidation;
                renderingImagePending=oldImagePending;renderingImageMatrix=oldImageMatrix;
                renderingImageTransparency=oldImageTransparency;renderingImageSource=oldImageSource;sourceImageColorResources=oldImageResources;
                renderingLayerMaskRoot=oldMaskRoot;renderingLayerMaskMatrix=oldMaskMatrix;
                renderingAppearanceRoot=oldAppearanceRoot;renderingAppearanceMatrix=oldAppearanceMatrix;
                structureAppearanceAdmissionOwner=oldStructureOwner;annotationGeometryObserver=oldGeometryObserver;renderingCurrent=oldCurrent;
                if(renderingGraphics.Count>oldGraphics)renderingGraphics.RemoveRange(oldGraphics,renderingGraphics.Count-oldGraphics);
                structureNonordinaryResourceDepth=oldNonordinary;budget.ReleaseStorage(2048);RefreshLiveTextAllowances();
            }
        }
    }
}
