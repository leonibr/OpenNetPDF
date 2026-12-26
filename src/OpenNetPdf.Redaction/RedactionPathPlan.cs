namespace OpenNetPdf;

internal sealed class RedactionPathPlan(RedactionBudget budget, PdfRedactionRegion[] regions,
    PdfRedactionSharedContentPolicy sharing,string[] matches,PdfRedactionRegion[] imageRegions,
    PdfRedactionRegion[] sampleRegions,PdfRedactionRegion[] stencilRegions,PdfRedactionRegion[] cropRegions) : IDisposable
{
    private readonly RedactionTextPlan textPlan=new(budget,matches);
    private readonly RedactionImagePlan imagePlan=new(budget,imageRegions,sampleRegions,stencilRegions,cropRegions,regions,sharing);
    private readonly RedactionPatternPlan patternPlan=new(budget,imageRegions,sharing);
    private readonly RedactionAppearancePlan appearancePlan=new(budget,imageRegions,sharing);
    private readonly record struct Key(long Object, int Generation, long Offset);
    private readonly record struct FormInvocationKey(int Page, PdfRedactionImageFormInvocation Invocation);
    private sealed class FormProgram(PdfRedactionSourceIdentity identity)
    {
        internal readonly PdfRedactionSourceIdentity Identity = identity;
        internal readonly List<PdfRedactionOperator> Commands = [];
        internal readonly HashSet<Key> Seen = [];
        internal readonly HashSet<FormInvocationKey> Invocations = [];
        internal readonly HashSet<FormInvocationKey> DirectInvocations = [];
        internal bool Emitted;
    }
    private sealed class PageProgram(int page, RedactionPathGeometry geometry)
    {
        internal readonly int Page = page;
        internal readonly RedactionPathGeometry Geometry = geometry;
        internal readonly List<PdfRedactionOperator> Commands = [];
        internal readonly List<Key> Construction = [];
        internal long LastObject = -1, LastOffset = -1;
    }
    private sealed class Unit(PageProgram page, Key paint, Key[] construction, PdfPageBox envelope, int ordinal, bool direct)
    {
        internal readonly PageProgram Page = page;
        internal readonly Key Paint = paint;
        internal readonly Key[] Construction = construction;
        internal readonly PdfPageBox Envelope = envelope;
        internal readonly int Ordinal = ordinal;
        internal readonly bool Direct = direct;
        internal bool Selected = direct;
    }
    private readonly List<PageProgram> pages = [];
    private readonly List<FormProgram> forms = [];
    private readonly List<Unit> units = [];
    private long invocations, paints, rewrittenBytes;
    private readonly HashSet<Key> removed = [];
    private readonly HashSet<PdfRedactionSourceIdentity> retired = [];
    private readonly HashSet<PdfRedactionSourceIdentity> retiredPrograms = [];
    private readonly HashSet<PdfRedactionSourceIdentity> imageGroupForms = [];
    private readonly List<byte[]> failedBodies = [];

    internal void Observe(PdfRedactionOperator command)
    {
        budget.Work(1);
        if (command.AppearanceAnnotationIdentity is not null) { appearancePlan.Observe(command); return; }
        patternPlan.Observe(command);
        if(command.PatternCellIdentity is not null)return;
        textPlan.Observe(command);imagePlan.Observe(command);
        PageProgram? page = pages.Count == 0 ? null : pages[^1];
        if (page is null || page.Page != command.PageIndex)
        {
            budget.Reserve(512); page = new(command.PageIndex, new(budget)); Add(pages, page);
        }
        if (page.LastObject != command.SourceObject || command.SourceOffset <= page.LastOffset)
        {
            if (invocations == budget.Limits.MaxProgramInvocations) throw budget.Limit("MaxProgramInvocations");
            invocations++;
        }
        page.LastObject = command.SourceObject; page.LastOffset = command.SourceOffset;
        Add(page.Commands, command); page.Geometry.Observe(command);
        if (command.FormInvocation is { } formUse)
        {
            if (command.SourceObject != formUse.Form.Object || command.Generation != formUse.Form.Generation)
                throw budget.Unsupported("I64-image-form-closure");
            var identity = formUse.Form;
            FormProgram? form = null;
            foreach (var candidate in forms) { budget.Work(1); if (candidate.Identity == identity) { form = candidate; break; } }
            if (form is null) { budget.Reserve(256); form = new(identity); Add(forms, form); }
            var invocation = new FormInvocationKey(command.PageIndex, formUse);
            budget.Reserve(128); form.Invocations.Add(invocation);
            var formKey = new Key(command.SourceObject, command.Generation, command.SourceOffset);
            if (form.Seen.Add(formKey)) Add(form.Commands, command);
        }
        var key = new Key(command.SourceObject,command.Generation,command.SourceOffset);
        if (command.Operator is "m" or "l" or "c" or "v" or "y" or "h" or "re")
        { budget.Edge(1); Add(page.Construction,key); }
        bool paint = command.Operator is "S" or "s" or "f" or "F" or "f*" or "B" or "B*" or "b" or "b*";
        if (!paint && command.Operator != "n") return;
        if (paint)
        {
            budget.PaintUnit();paints++;
            bool stroke = command.Operator is "S" or "s" or "B" or "B*" or "b" or "b*";
            var box = regions.Length==0?null:page.Geometry.Bounds(stroke,command.Matrix);
            if (box is not null)
            {
                bool direct = false;
                foreach (var region in regions)
                { budget.Work(1); if (region.PageIndex == page.Page && Touch(box,region.Bounds)) direct = true; }
                budget.Reserve(checked(256L + 32L * page.Construction.Count)); budget.Work(page.Construction.Count);
                Add(units,new(page,key,page.Construction.ToArray(),box,checked((int)(paints-1)),direct));
            }
        }
        page.Construction.Clear(); page.Geometry.ResetPath();
    }

    internal void Prepare(PdfRedactionCandidate candidate)
    {
        PreflightImageGroups();
        patternPlan.Prepare(candidate);textPlan.Prepare(candidate);imagePlan.Prepare(candidate);appearancePlan.Prepare(candidate);
        foreach(var page in pages)foreach(var command in page.Commands)
        {
            budget.Work(1);
            if (command.FormInvocation is not { } use || !imagePlan.DirectlyAffectsFormInvocation(command)) continue;
            FormProgram? form=null;
            foreach(var formCandidate in forms){budget.Work(1);if(formCandidate.Identity==use.Form){form=formCandidate;break;}}
            if(form is null)throw budget.Unsupported("I64-image-form-closure");
            var invocation = new FormInvocationKey(command.PageIndex, use);
            if (form.DirectInvocations.Add(invocation)) budget.Reserve(128);
        }
        foreach(var page in pages)foreach(var command in page.Commands)
        {budget.Work(1);if(textPlan.IsRemoved(command)||imagePlan.IsRemoved(command))Remember(new(command.SourceObject,command.Generation,command.SourceOffset));}
        foreach(var identity in imagePlan.RetiredPrograms){budget.Work(1);budget.Reserve(256);retired.Add(identity);retiredPrograms.Add(identity);}
        foreach(var identity in imagePlan.RetiredResources){budget.Work(1);budget.Reserve(128);retired.Add(identity);}
        foreach (var unit in units) if (unit.Selected) Select(unit);
        bool changed;
        do
        {
            changed = false;
            foreach (var unit in units)
            {
                budget.Work(1); if (unit.Selected) continue;
                bool overlap = removed.Contains(unit.Paint);
                foreach (var key in unit.Construction) { budget.Work(1); overlap |= removed.Contains(key); }
                if (!overlap) continue;
                if (sharing == PdfRedactionSharedContentPolicy.RefuseShared) throw budget.Unsupported("I63-shared-content");
                unit.Selected = true; Select(unit); changed = true;
            }
        } while (changed);
        // RefuseShared also covers two independently selected occurrences of
        // one physical unit; direct selection is not permission to hide sharing.
        if (sharing == PdfRedactionSharedContentPolicy.RefuseShared)
        {
            budget.Reserve(128);var encountered=new HashSet<Key>();
            foreach(var page in pages)foreach(var command in page.Commands)
            {
                budget.Work(1);var key=new Key(command.SourceObject,command.Generation,command.SourceOffset);
                if(!removed.Contains(key))continue;
                budget.Reserve(128);
                if(!encountered.Add(key))throw budget.Unsupported(command.FormInvocation is null ? "I63-shared-content" : "I64-image-form-shared");
            }
            encountered.Clear();
        }
        budget.Reserve(checked(64L + 16L * retired.Count)); budget.Work(retired.Count);
        candidate.Retire(retired.ToArray());
        foreach (var page in pages)
        {
            bool affected = false;
            foreach (var command in page.Commands)
            { budget.Work(1); affected |= command.FormInvocation is null && retired.Contains(new(command.SourceObject,command.Generation)); }
            if (!affected) continue;
            long count = 0;
            Emit(page, text => { budget.Work(text.Length); Count(text.Length); },bytes=>{budget.Work(bytes.Length);Count(bytes.Length);});
            if (count > Array.MaxLength) throw budget.Limit("MaxRewrittenBytes");
            byte[] bytes = budget.Bytes((int)count); Add(failedBodies,bytes); int at = 0;
            Emit(page,text => { budget.Work(text.Length); foreach (char value in text)
                { if (value > 127) throw new InvalidOperationException("Non-ASCII canonical syntax."); bytes[at++] = (byte)value; } },binary=>{budget.Work(binary.Length);binary.Span.CopyTo(bytes.AsSpan(at));at+=binary.Length;});
            if (at != bytes.Length) throw new InvalidOperationException("Canonical path extent changed.");
            candidate.Replace(page.Page,bytes); failedBodies.RemoveAt(failedBodies.Count-1); rewrittenBytes += bytes.Length;
            void Count(int length){count=checked(count+length);if(count>budget.Limits.MaxRewrittenBytes-rewrittenBytes)throw budget.Limit("MaxRewrittenBytes");}
        }
        foreach (var form in forms)
        {
            bool affected = false;
            foreach (var command in form.Commands)
            {
                budget.Work(1);
                affected |= retired.Contains(new(command.SourceObject, command.Generation)) || imagePlan.CropTransform(command) is not null;
            }
            if (!affected) continue;
            long count = 0;
            Emit(form.Commands, text => { budget.Work(text.Length); Count(text.Length); }, bytes => { budget.Work(bytes.Length); Count(bytes.Length); }, skipForms: false);
            if (count > Array.MaxLength) throw budget.Limit("MaxRewrittenBytes");
            byte[] bytes = budget.Bytes((int)count); Add(failedBodies, bytes); int at = 0;
            Emit(form.Commands, text => { budget.Work(text.Length); foreach (char value in text) { if (value > 127) throw new InvalidOperationException("Non-ASCII canonical syntax."); bytes[at++] = (byte)value; } },
                binary => { budget.Work(binary.Length); binary.Span.CopyTo(bytes.AsSpan(at)); at += binary.Length; }, skipForms: false);
            if (at != bytes.Length) throw new InvalidOperationException("Canonical Form extent changed.");
            candidate.ReplaceForm(form.Identity, bytes); form.Emitted = true;
            failedBodies.RemoveAt(failedBodies.Count - 1); rewrittenBytes += bytes.Length;
            void Count(int length) { count = checked(count + length); if (count > budget.Limits.MaxRewrittenBytes - rewrittenBytes) throw budget.Limit("MaxRewrittenBytes"); }
        }
    }

    private void PreflightImageGroups()
    {
        foreach (var form in forms)
        {
            budget.Work(1);
            bool group = false;
            foreach (var invocation in form.Invocations)
            {
                budget.Work(1);
                if (!invocation.Invocation.IsTransparencyGroup) continue;
                if (invocation.Invocation.Parent is not null
                    || !double.IsFinite(invocation.Invocation.GroupWidth) || !double.IsFinite(invocation.Invocation.GroupHeight)
                    || invocation.Invocation.GroupWidth <= 0 || invocation.Invocation.GroupHeight <= 0)
                    throw budget.Unsupported("I64-image-group-closure");
                group = true;
            }
            if (!group) continue;
            budget.Reserve(128);
            imageGroupForms.Add(form.Identity);
            foreach (var command in form.Commands)
            {
                budget.Work(1);
                if (command.FormInvocation is not { IsTransparencyGroup: true } invocation
                    || invocation.Form != form.Identity || invocation.Parent is not null)
                    throw budget.Unsupported("I64-image-group-closure");
            }
            if (form.Commands.Count != 4 || form.Commands[0].Operator != "q"
                || form.Commands[0].Numbers.Length != 0 || form.Commands[1].Operator != "cm"
                || form.Commands[1].Numbers.Length != 6 || form.Commands[2].Operator != "Do"
                || form.Commands[2].Image is null || form.Commands[3].Operator != "Q"
                || form.Commands[3].Numbers.Length != 0)
                throw budget.Unsupported("I64-image-group-closure");
            var image=form.Commands[2].Image!;
            if(image.HasSoftMask)
            {
                if(image.HasIntrinsicAlpha||image.HardMaskIdentity is not null||image.HardMask is not null)
                    throw budget.Unsupported("I64-image-mask");
                if(image.Components!=3||image.Precision!=8||image.DecodeWasIgnored)
                    throw budget.Unsupported("I64-image-profile");
            }
            var groupUse = form.Commands[2].FormInvocation ?? throw budget.Unsupported("I64-image-group-closure");
            double width = groupUse.GroupWidth, height = groupUse.GroupHeight;
            var matrix = form.Commands[1].Numbers;
            double a = matrix[0], b = matrix[1], c = matrix[2], d = matrix[3], e = matrix[4], f = matrix[5];
            double determinant = a * d - b * c;
            if (!double.IsFinite(determinant) || determinant == 0
                || !MapsToCompleteBox(a, b, c, d, e, f, width, height))
                throw budget.Unsupported("I64-image-geometry");
        }

        bool MapsToCompleteBox(double a,double b,double c,double d,double e,double f,double width,double height)
        {
            Span<(double X,double Y)> corners = stackalloc (double,double)[4] { (e,f),(a+e,b+f),(c+e,d+f),(a+c+e,b+d+f) };
            Span<(double X,double Y)> expected = stackalloc (double,double)[4] { (0,0),(width,0),(0,height),(width,height) };
            for (int i=0;i<corners.Length;i++)
            {
                bool found=false;
                for (int j=0;j<expected.Length;j++)
                { budget.Work(1); if(corners[i]==expected[j]){found=true;break;} }
                if(!found)return false;
            }
            return true;
        }
    }

    internal PdfRedactionReport Report(long output, bool cleanup)
    {
        budget.Reserve(128);
        int count = 0; var collateral = new HashSet<int>();
        foreach (var unit in units)
        { budget.Work(1); if (!unit.Selected) continue; count++; if (!unit.Direct) { budget.Reserve(128); collateral.Add(unit.Page.Page); } }
        if (count > budget.Limits.MaxDiagnostics) throw budget.Limit("MaxDiagnostics");
        var patternFacts=patternPlan.Report(count);
        var patternGroupFacts=patternPlan.GroupReport(checked(count+(patternFacts?.Units.Count??0)));
        var imageFacts=imagePlan.Report(count);
        var appearanceFacts=appearancePlan.Report;
        var appearanceGroupFacts=appearancePlan.GroupReport;
        var squareAppearanceFacts=appearancePlan.SquareReport;
        var widgetAppearanceFacts=appearancePlan.WidgetReport;
        var widgetGroupAppearanceFacts=appearancePlan.WidgetGroupReport;
        var widgetStateAppearanceFacts=appearancePlan.WidgetStateReport;
        if(patternFacts is not null)
            imageFacts=imageFacts with
            { RemovedUnits=checked(imageFacts.RemovedUnits+patternFacts.RemovedImageResources),
                RetiredImageResources=checked(imageFacts.RetiredImageResources+patternFacts.RemovedImageResources) };
        if(patternGroupFacts is not null)
            imageFacts=imageFacts with
            { RemovedUnits=checked(imageFacts.RemovedUnits+patternGroupFacts.RewrittenGroups),
                RetiredImageResources=checked(imageFacts.RetiredImageResources+patternGroupFacts.RewrittenGroups) };
        if(appearanceFacts is not null)
            imageFacts=imageFacts with
            { RemovedUnits=checked(imageFacts.RemovedUnits+appearanceFacts.RemovedImageResources),
                RetiredImageResources=checked(imageFacts.RetiredImageResources+appearanceFacts.RemovedImageResources) };
        if(appearanceGroupFacts is not null)
            imageFacts=imageFacts with
            { RemovedUnits=checked(imageFacts.RemovedUnits+appearanceGroupFacts.RewrittenGroups),
                RetiredImageResources=checked(imageFacts.RetiredImageResources+appearanceGroupFacts.RewrittenGroups) };
        if(squareAppearanceFacts is not null)
            imageFacts=imageFacts with
            { RemovedUnits=checked(imageFacts.RemovedUnits+squareAppearanceFacts.RemovedImageResources),
                RetiredImageResources=checked(imageFacts.RetiredImageResources+squareAppearanceFacts.RemovedImageResources) };
        if(widgetAppearanceFacts is not null)
            imageFacts=imageFacts with
            { RemovedUnits=checked(imageFacts.RemovedUnits+widgetAppearanceFacts.RemovedImageResources),
                RetiredImageResources=checked(imageFacts.RetiredImageResources+widgetAppearanceFacts.RemovedImageResources) };
        if(widgetGroupAppearanceFacts is not null)
            imageFacts=imageFacts with
            { RemovedUnits=checked(imageFacts.RemovedUnits+widgetGroupAppearanceFacts.RemovedImageResources),
                RetiredImageResources=checked(imageFacts.RetiredImageResources+widgetGroupAppearanceFacts.RemovedImageResources) };
        if(widgetStateAppearanceFacts is not null)
            imageFacts=imageFacts with
            { RemovedUnits=checked(imageFacts.RemovedUnits+widgetStateAppearanceFacts.RemovedImageResources),
                RetiredImageResources=checked(imageFacts.RetiredImageResources+widgetStateAppearanceFacts.RemovedImageResources) };
        if(patternFacts is not null)
            foreach(var page in patternFacts.CollateralPages){budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        if(patternGroupFacts is not null)
            foreach(var page in patternGroupFacts.CollateralPages){budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        if(appearanceFacts is not null)
            foreach(var page in appearanceFacts.CollateralPages){budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        if(appearanceGroupFacts is not null)
            foreach(var page in appearanceGroupFacts.CollateralPages){budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        if(squareAppearanceFacts is not null)
            foreach(var page in squareAppearanceFacts.CollateralPages){budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        if(widgetAppearanceFacts is not null)
            foreach(var page in widgetAppearanceFacts.CollateralPages){budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        if(widgetGroupAppearanceFacts is not null)
            foreach(var page in widgetGroupAppearanceFacts.CollateralPages){budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        if(widgetStateAppearanceFacts is not null)
            foreach(var page in widgetStateAppearanceFacts.CollateralPages){budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        foreach(var image in imageFacts.Units)if(image.Collateral){budget.Work(1);budget.Reserve(128);collateral.Add(image.PageIndex);}
        var sampleFacts=imagePlan.SampleReport();
        foreach(var page in sampleFacts.CollateralPages){budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        var stencilFacts=imagePlan.StencilReport();
        foreach(var page in stencilFacts.CollateralPages){budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        var cropFacts=imagePlan.HasCropRequests?imagePlan.CropReport(checked(count+imageFacts.Units.Count+(patternFacts?.Units.Count??0)
            +(patternGroupFacts?.Units.Count??0))):null;
        if(cropFacts is not null)foreach(var page in cropFacts.CollateralPages){budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        var imageGroupFacts=ImageGroupUseReport();
        var imageGroupSoftMaskFacts=ImageGroupSoftMaskUseReport();
        var imageGroupHardMaskFacts=ImageGroupHardMaskUseReport();
        var imageGroupIntrinsicAlphaFacts=ImageGroupIntrinsicAlphaUseReport();
        int imageDiagnostics=checked(count+imageFacts.Units.Count+(patternFacts?.Units.Count??0)+(patternGroupFacts?.Units.Count??0)+(appearanceFacts?.Units.Count??0)
            +(appearanceGroupFacts?.Units.Count??0)
            +(squareAppearanceFacts?.Units.Count??0)
            +(widgetAppearanceFacts?.Units.Count??0)
            +(widgetGroupAppearanceFacts?.Units.Count??0)
            +(widgetStateAppearanceFacts?.Units.Count??0)
            +(imageGroupFacts?.Units.Count??0)+(imageGroupSoftMaskFacts?.Units.Count??0)+(imageGroupHardMaskFacts?.Units.Count??0)
            +(imageGroupIntrinsicAlphaFacts?.Units.Count??0));
        if(imageDiagnostics>budget.Limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");
        var softMaskFacts=imagePlan.SoftMaskReport(imageDiagnostics);
        if(softMaskFacts is not null)imageDiagnostics=checked(imageDiagnostics+softMaskFacts.Units.Count);
        var softMaskRemovalFacts=imagePlan.SoftMaskRemovalReport(imageDiagnostics);
        if(softMaskRemovalFacts is not null)imageDiagnostics=checked(imageDiagnostics+softMaskRemovalFacts.Units.Count);
        var hardMaskFacts=imagePlan.HardMaskReport(imageDiagnostics);
        if(hardMaskFacts is not null)imageDiagnostics=checked(imageDiagnostics+hardMaskFacts.Units.Count);
        var hardMaskRewriteFacts=imagePlan.HardMaskRewriteReport(imageDiagnostics);
        if(hardMaskRewriteFacts is not null)imageDiagnostics=checked(imageDiagnostics+hardMaskRewriteFacts.Units.Count);
        var intrinsicAlphaFacts=imagePlan.IntrinsicAlphaReport(imageDiagnostics);
        foreach(var page in pages)foreach(var command in page.Commands)
        {budget.Work(1);if(textPlan.IsCollateral(command)){budget.Reserve(128);collateral.Add(page.Page);}}
        var formUseFacts = FormUseReport();
        if(imageGroupFacts is not null)
            foreach(var page in imageGroupFacts.CollateralPages)
            {budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        if(imageGroupSoftMaskFacts is not null)
            foreach(var page in imageGroupSoftMaskFacts.CollateralPages)
            {budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        if(imageGroupHardMaskFacts is not null)
            foreach(var page in imageGroupHardMaskFacts.CollateralPages)
            {budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        if(imageGroupIntrinsicAlphaFacts is not null)
            foreach(var page in imageGroupIntrinsicAlphaFacts.CollateralPages)
            {budget.Work(1);budget.Reserve(128);collateral.Add(page);}
        if (formUseFacts is not null)
            foreach (var page in formUseFacts.CollateralPages)
            { budget.Work(1); budget.Reserve(128); collateral.Add(page); }
        budget.Reserve(checked(512L + 192L*count + 16L*collateral.Count)); budget.Work(count+collateral.Count);
        var facts = new PdfRedactionUnit[count]; int index=0;
        foreach (var unit in units)
        {
            budget.Work(1); if (!unit.Selected) continue;
            facts[index++] = new(unit.Page.Page,unit.Paint.Object,unit.Ordinal,unit.Envelope,!unit.Direct);
        }
        return new(regions.Length,paints,count,RewrittenPages(),retiredPrograms.Count,collateral.Order().ToArray(),facts,output,cleanup)
        {RequestedTextMatches=textPlan.Requests,MatchedTextOccurrences=textPlan.MatchedOccurrences,
            RemovedTextShows=textPlan.RemovedShows,RetiredFonts=textPlan.RetiredFonts,Images=imageFacts,
            ImageSamples=sampleFacts.RequestedRegions==0?null:sampleFacts,
            ImageStencils=stencilFacts.RequestedRegions==0?null:stencilFacts,
            ImageCrops=cropFacts,ImageSoftMasks=softMaskFacts,ImageSoftMaskRemovals=softMaskRemovalFacts,
            ImageHardMasks=hardMaskFacts,ImageHardMaskRewrites=hardMaskRewriteFacts,
            ImageIntrinsicAlpha=intrinsicAlphaFacts,ImageFormUses=formUseFacts,ImageGroupUses=imageGroupFacts,ImagePatternUses=patternFacts,
            ImageGroupSoftMaskUses=imageGroupSoftMaskFacts,
            ImageGroupHardMaskUses=imageGroupHardMaskFacts,
            ImageGroupIntrinsicAlphaUses=imageGroupIntrinsicAlphaFacts,
            ImagePatternGroupUses=patternGroupFacts,ImageAppearanceUses=appearanceFacts,ImageAppearanceGroupUses=appearanceGroupFacts,
            ImageSquareAppearanceUses=squareAppearanceFacts,
            ImageWidgetAppearanceUses=widgetAppearanceFacts,ImageWidgetGroupAppearanceUses=widgetGroupAppearanceFacts,
            ImageWidgetStateAppearanceUses=widgetStateAppearanceFacts};
    }
    private PdfRedactionImageFormUseReport? FormUseReport()
    {
        int resources = 0; long affected = 0, collateral = 0; var pages = new HashSet<int>();
        foreach (var form in forms)
        {
            if (!form.Emitted) continue;
            resources++; affected = checked(affected + form.Invocations.Count);
            foreach (var invocation in form.Invocations)
            {
                budget.Work(1);
                if (form.DirectInvocations.Contains(invocation)) continue;
                collateral++; budget.Reserve(128); pages.Add(invocation.Page);
            }
        }
        if (resources == 0) return null;
        budget.Reserve(checked(128L + 16L * pages.Count));
        return new(resources, affected, collateral, Array.AsReadOnly(pages.Order().ToArray()));
    }
    private PdfRedactionImageGroupUseReport? ImageGroupUseReport()
    {
        budget.Reserve(256);
        var rows=new List<PdfRedactionImageGroupUseUnit>();var affectedPages=new HashSet<int>();var collateralPages=new HashSet<int>();
        long affected=0,collateral=0;
        foreach(var form in forms)
        {
            budget.Work(1);
            if(!imageGroupForms.Contains(form.Identity)||!form.Emitted)continue;
            if(form.Commands.Count!=4||form.Commands[2].Image?.Identity is not{ } image)
                throw budget.Unsupported("I64-image-group-closure");
            var groupAffectedPages=new HashSet<int>();var groupCollateralPages=new HashSet<int>();long groupAffected=0,groupCollateral=0;
            foreach(var invocation in form.Invocations)
            {
                budget.Work(1);groupAffected++;affected++;budget.Reserve(32);groupAffectedPages.Add(invocation.Page);
                if(form.DirectInvocations.Contains(invocation))continue;
                groupCollateral++;collateral++;budget.Reserve(32);groupCollateralPages.Add(invocation.Page);
            }
            foreach(var page in groupAffectedPages){budget.Work(1);budget.Reserve(32);affectedPages.Add(page);}
            foreach(var page in groupCollateralPages){budget.Work(1);budget.Reserve(32);collateralPages.Add(page);}
            budget.Reserve(checked(192L+16L*(groupAffectedPages.Count+groupCollateralPages.Count)));
            rows.Add(new(form.Identity.Object,form.Identity.Generation,image.Object,image.Generation,1,groupAffected,groupCollateral,
                Array.AsReadOnly(groupAffectedPages.Order().ToArray()),Array.AsReadOnly(groupCollateralPages.Order().ToArray())));
        }
        if(rows.Count==0)return null;
        if(rows.Count>budget.Limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(256L+192L*rows.Count+16L*(affectedPages.Count+collateralPages.Count)));
        return new(rows.Count,affected,collateral,Array.AsReadOnly(affectedPages.Order().ToArray()),
            Array.AsReadOnly(collateralPages.Order().ToArray()),Array.AsReadOnly(rows.ToArray()));
    }
    private PdfRedactionImageGroupSoftMaskUseReport? ImageGroupSoftMaskUseReport()
    {
        budget.Reserve(256);
        var rows=new List<PdfRedactionImageGroupSoftMaskUseUnit>();
        var affectedPages=new HashSet<int>();var collateralPages=new HashSet<int>();
        var parents=new HashSet<PdfRedactionSourceIdentity>();var masks=new HashSet<PdfRedactionSourceIdentity>();
        long affected=0,collateral=0;
        foreach(var form in forms)
        {
            budget.Work(1);
            if(!imageGroupForms.Contains(form.Identity)||!form.Emitted||form.Commands.Count!=4
                ||form.Commands[2].Image?.Identity is not{ } parent
                ||!imagePlan.TryGetRemovedSoftMask(parent,out var mask))continue;
            var rowAffectedPages=new HashSet<int>();var rowCollateralPages=new HashSet<int>();long rowCollateral=0;
            foreach(var invocation in form.Invocations)
            {
                budget.Work(1);budget.Reserve(32);rowAffectedPages.Add(invocation.Page);affectedPages.Add(invocation.Page);affected++;
                if(form.DirectInvocations.Contains(invocation))continue;
                rowCollateral++;collateral++;budget.Reserve(32);rowCollateralPages.Add(invocation.Page);collateralPages.Add(invocation.Page);
            }
            budget.Reserve(checked(192L+16L*(rowAffectedPages.Count+rowCollateralPages.Count)));
            budget.Reserve(128);parents.Add(parent);masks.Add(mask);
            rows.Add(new(parent.Object,parent.Generation,mask.Object,mask.Generation,form.Identity.Object,form.Identity.Generation,1,
                form.Invocations.Count,rowCollateral,Array.AsReadOnly(rowAffectedPages.Order().ToArray()),
                Array.AsReadOnly(rowCollateralPages.Order().ToArray())));
        }
        if(rows.Count==0)return null;
        if(rows.Count>budget.Limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(256L+192L*rows.Count+16L*(affectedPages.Count+collateralPages.Count)));
        budget.Work(rows.Count+affectedPages.Count+collateralPages.Count);
        return new(parents.Count,masks.Count,rows.Count,affected,collateral,
            Array.AsReadOnly(affectedPages.Order().ToArray()),Array.AsReadOnly(collateralPages.Order().ToArray()),
            Array.AsReadOnly(rows.ToArray()));
    }
    private PdfRedactionImageGroupHardMaskUseReport? ImageGroupHardMaskUseReport()
    {
        budget.Reserve(256);
        var rows=new List<PdfRedactionImageGroupHardMaskUseUnit>();
        var affectedPages=new HashSet<int>();var collateralPages=new HashSet<int>();
        var parents=new HashSet<PdfRedactionSourceIdentity>();var masks=new HashSet<PdfRedactionSourceIdentity>();
        long affected=0,collateral=0;
        foreach(var form in forms)
        {
            budget.Work(1);
            if(!imageGroupForms.Contains(form.Identity)||!form.Emitted||form.Commands.Count!=4
                ||form.Commands[2].Image?.Identity is not{ } parent
                ||!imagePlan.TryGetRemovedHardMask(parent,out var mask))continue;
            var rowAffectedPages=new HashSet<int>();var rowCollateralPages=new HashSet<int>();long rowCollateral=0;
            foreach(var invocation in form.Invocations)
            {
                budget.Work(1);budget.Reserve(32);rowAffectedPages.Add(invocation.Page);affectedPages.Add(invocation.Page);affected++;
                if(form.DirectInvocations.Contains(invocation))continue;
                rowCollateral++;collateral++;budget.Reserve(32);rowCollateralPages.Add(invocation.Page);collateralPages.Add(invocation.Page);
            }
            budget.Reserve(checked(192L+16L*(rowAffectedPages.Count+rowCollateralPages.Count)));
            budget.Reserve(128);parents.Add(parent);masks.Add(mask);
            rows.Add(new(parent.Object,parent.Generation,mask.Object,mask.Generation,form.Identity.Object,form.Identity.Generation,1,
                form.Invocations.Count,rowCollateral,Array.AsReadOnly(rowAffectedPages.Order().ToArray()),
                Array.AsReadOnly(rowCollateralPages.Order().ToArray())));
        }
        if(rows.Count==0)return null;
        if(rows.Count>budget.Limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(256L+192L*rows.Count+16L*(affectedPages.Count+collateralPages.Count)));
        budget.Work(rows.Count+affectedPages.Count+collateralPages.Count);
        return new(parents.Count,masks.Count,rows.Count,affected,collateral,
            Array.AsReadOnly(affectedPages.Order().ToArray()),Array.AsReadOnly(collateralPages.Order().ToArray()),
            Array.AsReadOnly(rows.ToArray()));
    }
    private PdfRedactionImageGroupIntrinsicAlphaUseReport? ImageGroupIntrinsicAlphaUseReport()
    {
        budget.Reserve(256);
        var rows=new List<PdfRedactionImageGroupIntrinsicAlphaUseUnit>();
        var images=new HashSet<PdfRedactionSourceIdentity>();
        var affectedPages=new HashSet<int>();var collateralPages=new HashSet<int>();
        long affected=0,collateral=0;
        foreach(var form in forms)
        {
            budget.Work(1);
            if(!imageGroupForms.Contains(form.Identity)||!form.Emitted||form.Commands.Count!=4)continue;
            var command=form.Commands[2];var image=command.Image;
            if(image is null||!image.HasIntrinsicAlpha||image.Identity is not { } imageIdentity||!imagePlan.IsRemoved(command))continue;
            var rowAffectedPages=new HashSet<int>();var rowCollateralPages=new HashSet<int>();long rowCollateral=0;
            foreach(var invocation in form.Invocations)
            {
                budget.Work(1);budget.Reserve(32);rowAffectedPages.Add(invocation.Page);affectedPages.Add(invocation.Page);affected++;
                if(form.DirectInvocations.Contains(invocation))continue;
                rowCollateral++;collateral++;budget.Reserve(32);rowCollateralPages.Add(invocation.Page);collateralPages.Add(invocation.Page);
            }
            budget.Reserve(checked(192L+16L*(rowAffectedPages.Count+rowCollateralPages.Count)));
            budget.Reserve(128);images.Add(imageIdentity);
            rows.Add(new(imageIdentity.Object,imageIdentity.Generation,form.Identity.Object,form.Identity.Generation,1,
                form.Invocations.Count,rowCollateral,Array.AsReadOnly(rowAffectedPages.Order().ToArray()),
                Array.AsReadOnly(rowCollateralPages.Order().ToArray())));
        }
        if(rows.Count==0)return null;
        if(rows.Count>budget.Limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(256L+192L*rows.Count+16L*(affectedPages.Count+collateralPages.Count)));
        budget.Work(rows.Count+affectedPages.Count+collateralPages.Count);
        return new(images.Count,rows.Count,affected,collateral,Array.AsReadOnly(affectedPages.Order().ToArray()),
            Array.AsReadOnly(collateralPages.Order().ToArray()),Array.AsReadOnly(rows.ToArray()));
    }
    private int RewrittenPages()
    {
        int count=0;
        foreach (var page in pages)
        {
            bool affected=false;
            foreach(var c in page.Commands){budget.Work(1);affected|=retired.Contains(new(c.SourceObject,c.Generation));}
            if(affected)count++;
        }
        return count;
    }
    private void Select(Unit unit)
    {
        Remember(unit.Paint);
        foreach (var key in unit.Construction) { budget.Work(1); Remember(key); }
    }
    private void Remember(Key key)
    {
        if (removed.Contains(key)) return;
        budget.Reserve(320); budget.Edge(1); removed.Add(key); retired.Add(new(key.Object,key.Generation));retiredPrograms.Add(new(key.Object,key.Generation));
        if (retired.Count > budget.Limits.MaxProgramObjects) throw budget.Limit("MaxProgramObjects");
    }
    private void Emit(PageProgram page,PdfRedactionTextFragment output,Action<ReadOnlyMemory<byte>> binary)
        => Emit(page.Commands,output,binary,skipForms:true);
    private void Emit(IReadOnlyList<PdfRedactionOperator> commands,PdfRedactionTextFragment output,
        Action<ReadOnlyMemory<byte>> binary,bool skipForms)
    {
        foreach(var command in commands)
        {
            budget.Work(1);
            if (skipForms && command.FormInvocation is not null) continue;
            if(command.Text is not null){textPlan.Emit(command,output,binary);continue;}
            if(removed.Contains(new(command.SourceObject,command.Generation,command.SourceOffset)))continue;
            if(command.Image is not null){PdfDocumentBuilder.EmitImageRedactionOperator(command,output,binary,budget.Work,imagePlan.InlineReplacement(command),imagePlan.CropTransform(command));continue;}
            PdfDocumentBuilder.EmitRedactionOperator(command,output,budget.Work);
        }
    }
    private void Add<T>(List<T> list,T value)
    {
        if(list.Count==list.Capacity)
        {
            int capacity=checked(Math.Max(4,list.Capacity*2));
            budget.Reserve(checked(64L+capacity*(long)System.Runtime.CompilerServices.Unsafe.SizeOf<T>()));
            budget.Work(capacity);list.Capacity=capacity;
        }
        budget.Work(1);list.Add(value);
    }
    private static bool Touch(PdfPageBox a,PdfPageBox b)
        =>a.Left<=b.Right&&b.Left<=a.Right&&a.Bottom<=b.Top&&b.Bottom<=a.Top;
    public void Dispose()
    {
        textPlan.Dispose();imagePlan.Dispose();patternPlan.Dispose();appearancePlan.Dispose();
        foreach(var page in pages)
        {
            foreach(var command in page.Commands) Array.Clear(command.Numbers);
            page.Commands.Clear();page.Construction.Clear();page.Geometry.Dispose();
        }
        foreach(var body in failedBodies)budget.Clear(body);
        foreach (var form in forms) { form.Commands.Clear(); form.Seen.Clear(); form.Invocations.Clear(); form.DirectInvocations.Clear(); }
        forms.Clear();failedBodies.Clear();pages.Clear();units.Clear();removed.Clear();retired.Clear();retiredPrograms.Clear();imageGroupForms.Clear();
    }
}
