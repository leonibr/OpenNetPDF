namespace OpenNetPdf;

// Owns only the exact, page-rooted Stamp appearance command stream. Its source
// facts are detached by the parser and candidate before any replacement occurs.
internal sealed class RedactionAppearancePlan(RedactionBudget budget, PdfRedactionRegion[] regions,
    PdfRedactionSharedContentPolicy sharing) : IDisposable
{
    private sealed class Appearance(PdfRedactionSourceIdentity annotation,PdfRedactionSourceIdentity form)
    {
        internal readonly PdfRedactionSourceIdentity Annotation = annotation;
        internal readonly PdfRedactionSourceIdentity Form = form;
        internal readonly List<PdfRedactionOperator> Commands = [];
    }
    private sealed record Rewrite(PdfRedactionAppearanceOwner[] Owners,
        PdfRedactionSourceIdentity Form, PdfRedactionSourceIdentity Image, bool IsGroup, bool IsWidget = false,
        bool IsSquare = false);
    private sealed record StateRewrite(PdfRedactionWidgetStateAppearanceOwner[] Owners,
        PdfRedactionSourceIdentity Form,PdfRedactionSourceIdentity Image);

    private readonly List<Appearance> appearances = [];
    private readonly List<Rewrite> rewrites = [];
    private readonly List<StateRewrite> stateRewrites=[];
    private PdfRedactionImageAppearanceUseReport? report;
    private PdfRedactionImageAppearanceGroupUseReport? groupReport;
    private PdfRedactionImageWidgetAppearanceUseReport? widgetReport;
    private PdfRedactionImageWidgetGroupAppearanceUseReport? widgetGroupReport;
    private PdfRedactionImageWidgetStateAppearanceUseReport? widgetStateReport;
    private PdfRedactionImageSquareAppearanceUseReport? squareReport;

    internal void Observe(PdfRedactionOperator command)
    {
        budget.Work(1);
        if (command.AppearanceAnnotationIdentity is not { } identity) return;
        if(command.FormInvocation is not { } invocation)return;
        Appearance? found = null;
        foreach (var item in appearances) { budget.Work(1); if (item.Annotation == identity&&item.Form==invocation.Form) { found = item; break; } }
        if (found is null) { budget.Reserve(256); found = new(identity,invocation.Form); appearances.Add(found); }
        foreach(var prior in found.Commands)
        {budget.Work(1);if(prior.SourceObject==command.SourceObject&&prior.Generation==command.Generation&&prior.SourceOffset==command.SourceOffset&&prior.Operator==command.Operator)return;}
        if (found.Commands.Count >= budget.Limits.MaxProgramObjects) throw budget.Limit("MaxProgramObjects");
        budget.Reserve(192); found.Commands.Add(command);
    }

    internal void Prepare(PdfRedactionCandidate candidate)
    {
        var owners = candidate.PreflightImageAppearanceOwners();
        var widgetOwners = candidate.PreflightImageWidgetAppearanceOwners();
        var widgetStateOwners=candidate.PreflightImageWidgetStateAppearanceOwners();
        if (owners.Length == 0 && widgetOwners.Length == 0 && widgetStateOwners.Length==0)
        {
            if (appearances.Count != 0) throw budget.Unsupported("I64-image-appearance-closure");
            return;
        }
        foreach (var widgetOwner in widgetOwners)
            foreach (var appearanceOwner in owners)
            {
                budget.Work(1);
                if (widgetOwner.Image == appearanceOwner.Image || widgetOwner.Form == appearanceOwner.Form)
                    throw budget.Unsupported("I64-image-widget-closure");
            }
        foreach(var stateOwner in widgetStateOwners)
        {
            budget.Work(1);
            foreach(var prior in owners){budget.Work(1);if(stateOwner.Form==prior.Form||stateOwner.Image==prior.Image)throw budget.Unsupported("I64-image-widget-closure");}
            foreach(var prior in widgetOwners){budget.Work(1);if(stateOwner.Form==prior.Form||stateOwner.Image==prior.Image)throw budget.Unsupported("I64-image-widget-closure");}
        }

        var groups = new List<List<PdfRedactionAppearanceOwner>>();
        foreach (var owner in owners)
        {
            budget.Work(1); int groupIndex = -1;
            for (int i = 0; i < groups.Count; i++)
            { budget.Work(1); if (groups[i][0].Form == owner.Form) { groupIndex = i; break; } }
            if (groupIndex < 0) { budget.Reserve(128); groups.Add([owner]); }
            else { budget.Reserve(64); groups[groupIndex].Add(owner); }
        }

        var selectedImages = new HashSet<PdfRedactionSourceIdentity>();
        var imageOwnerCounts = new Dictionary<PdfRedactionSourceIdentity, (int Total, int Selected)>();
        foreach (var owner in owners)
        {
            budget.Work(1);
            bool selected = Touches(owner.PageIndex, owner.Rectangle);
            if (!imageOwnerCounts.TryGetValue(owner.Image, out var counts)) budget.Reserve(64);
            counts.Total = checked(counts.Total + 1);
            if (selected)
            {
                counts.Selected = checked(counts.Selected + 1);
                if (selectedImages.Add(owner.Image)) budget.Reserve(32);
            }
            imageOwnerCounts[owner.Image] = counts;
        }
        if (sharing == PdfRedactionSharedContentPolicy.RefuseShared)
            foreach (var pair in imageOwnerCounts)
            {
                budget.Work(1);
                if (pair.Value.Selected != 0 && pair.Value.Selected != pair.Value.Total)
                    throw budget.Unsupported("I64-image-appearance-shared");
            }

        foreach (var group in groups)
        {
            budget.Work(1);
            var first = group[0];
            bool? isGroup = null;
            bool? isSquare = null;
            foreach (var owner in group)
            {
                budget.Work(1);
                bool ownerIsSquare = candidate.IsSquareImageAppearance(owner.Annotation);
                if (isSquare is not null && isSquare.Value != ownerIsSquare)
                    throw budget.Unsupported("I64-image-appearance-closure");
                isSquare = ownerIsSquare;
                if (ownerIsSquare && candidate.IsImageAppearanceGroup(owner.Form))
                    throw budget.Unsupported("I64-image-appearance-closure");
                if (owner.Image != first.Image) throw budget.Unsupported("I64-image-appearance-closure");
                bool ownerIsGroup = Validate(owner);
                if (ownerIsSquare && ownerIsGroup) throw budget.Unsupported("I64-image-appearance-closure");
                if (isGroup is not null && isGroup.Value != ownerIsGroup)
                    throw budget.Unsupported("I64-image-appearance-closure");
                isGroup = ownerIsGroup;
            }
            if (candidate.IsImageAppearanceGroup(first.Form) != (isGroup == true))
                throw budget.Unsupported("I64-image-group-closure");
            int selected = 0;
            foreach (var owner in group)
            {
                budget.Work(1);
                if (Touches(owner.PageIndex, owner.Rectangle)) selected++;
            }
            if (!selectedImages.Contains(first.Image)) continue;
            if (sharing == PdfRedactionSharedContentPolicy.RefuseShared && selected != group.Count)
                throw budget.Unsupported("I64-image-appearance-shared");

            var groupArray = group.ToArray();
            budget.Reserve(checked(256L + 96L * groupArray.Length));
            rewrites.Add(new(groupArray, first.Form, first.Image, isGroup == true, false, isSquare == true));
        }
        foreach (var appearance in appearances)
        {
            budget.Work(1);
            bool known = false;
            foreach (var owner in owners) { budget.Work(1); if (owner.Annotation == appearance.Annotation) { known = true; break; } }
            if (!known) foreach (var owner in widgetOwners) { budget.Work(1); if (owner.Annotation == appearance.Annotation) { known = true; break; } }
            if(!known)foreach(var owner in widgetStateOwners){budget.Work(1);if(owner.Annotation==appearance.Annotation&&owner.Form==appearance.Form){known=true;break;}}
            if (known) continue;
            foreach (var command in appearance.Commands)
            {
                budget.Work(1);
                if (command.Image?.Identity is not { } identity) continue;
                foreach (var owner in owners)
                { budget.Work(1); if (owner.Image == identity) throw budget.Unsupported("I64-image-appearance-closure"); }
                foreach (var owner in widgetOwners)
                { budget.Work(1); if (owner.Image == identity) throw budget.Unsupported("I64-image-widget-closure"); }
                foreach(var owner in widgetStateOwners)
                {budget.Work(1);if(owner.Image==identity)throw budget.Unsupported("I64-image-widget-closure");}
            }
        }
        PrepareWidgets(candidate,widgetOwners);
        PrepareWidgetStates(candidate,widgetStateOwners);
        BuildReport();
        foreach (var rewrite in rewrites)
        {
            budget.Work(1);
            if(rewrite.IsWidget&&rewrite.IsGroup)continue;
            candidate.ReplaceImageAppearance(rewrite.Form, rewrite.Image);
            candidate.Retire([rewrite.Form, rewrite.Image]);
        }
        foreach(var rewrite in stateRewrites)
        {budget.Work(1);candidate.ReplaceImageWidgetStateAppearance(rewrite.Form,rewrite.Image);candidate.Retire([rewrite.Form,rewrite.Image]);}
        foreach(var rewrite in rewrites)
        {if(!rewrite.IsWidget||!rewrite.IsGroup)continue;budget.Work(1);candidate.ReplaceImageWidgetGroupAppearance(rewrite.Form,rewrite.Image);candidate.Retire([rewrite.Form,rewrite.Image]);}
    }

    private void PrepareWidgetStates(PdfRedactionCandidate candidate,PdfRedactionWidgetStateAppearanceOwner[] owners)
    {
        foreach(var owner in owners)
        {
            budget.Work(1);
            if(owner.Image is { } image)
            {
                var appearanceOwner=new PdfRedactionAppearanceOwner(owner.PageIndex,owner.AnnotationIndex,owner.Annotation,owner.Rectangle,owner.Form,image);
                if(Validate(appearanceOwner)||candidate.IsImageAppearanceGroup(owner.Form))throw budget.Unsupported("I64-image-widget-closure");
            }
            else ValidateEmptyWidgetState(owner);
        }
        var groups=new List<List<PdfRedactionWidgetStateAppearanceOwner>>();
        foreach(var owner in owners)
        {
            budget.Work(1);if(owner.Image is not { } image)continue;int index=-1;
            for(int i=0;i<groups.Count;i++){budget.Work(1);if(groups[i][0].Image==image){index=i;break;}}
            if(index<0){budget.Reserve(128);groups.Add([owner]);}else{budget.Reserve(64);groups[index].Add(owner);}
        }
        foreach(var group in groups)
        {
            budget.Work(1);var image=group[0].Image!.Value;var selectedWidgets=new HashSet<PdfRedactionSourceIdentity>();var allWidgets=new HashSet<PdfRedactionSourceIdentity>();
            foreach(var owner in group)
            {
                budget.Work(1);if(allWidgets.Add(owner.Annotation))budget.Reserve(32);
                if(Touches(owner.PageIndex,owner.Rectangle)&&selectedWidgets.Add(owner.Annotation))budget.Reserve(32);
            }
            if(selectedWidgets.Count==0)continue;
            if(sharing==PdfRedactionSharedContentPolicy.RefuseShared&&selectedWidgets.Count!=allWidgets.Count)
                throw budget.Unsupported("I64-image-widget-shared");
            var emittedForms=new HashSet<PdfRedactionSourceIdentity>();
            foreach(var owner in group)
            {
                budget.Work(1);if(!emittedForms.Add(owner.Form))continue;var sameForm=new List<PdfRedactionWidgetStateAppearanceOwner>();
                foreach(var candidateOwner in group){budget.Work(1);if(candidateOwner.Form==owner.Form){budget.Reserve(64);sameForm.Add(candidateOwner);}}
                stateRewrites.Add(new(sameForm.ToArray(),owner.Form,image));
            }
        }
    }

    private void ValidateEmptyWidgetState(PdfRedactionWidgetStateAppearanceOwner owner)
    {
        Appearance? appearance=null;
        foreach(var item in appearances){budget.Work(1);if(item.Annotation==owner.Annotation&&item.Form==owner.Form){appearance=item;break;}}
        if(appearance is null)return;
        foreach(var command in appearance.Commands)
        {
            budget.Work(1);
            if(command.Operator is not ("q" or "Q" or "cm" or "w" or "J" or "j" or "M" or "d" or "ri"
                or "g" or "G" or "rg" or "RG" or "k" or "K" or "cs" or "CS" or "sc" or "SC"
                or "m" or "l" or "c" or "v" or "y" or "h" or "re" or "n"))
                throw budget.Unsupported("I64-image-widget-closure");
        }
        appearance.Commands.Clear();
    }

    private void PrepareWidgets(PdfRedactionCandidate candidate,PdfRedactionAppearanceOwner[] owners)
    {
        if(owners.Length==0)return;
        var groups=new List<List<PdfRedactionAppearanceOwner>>();
        foreach(var owner in owners)
        {
            budget.Work(1);int index=-1;
            for(int i=0;i<groups.Count;i++){budget.Work(1);if(groups[i][0].Image==owner.Image){index=i;break;}}
            if(index<0){budget.Reserve(128);groups.Add([owner]);}else{budget.Reserve(64);groups[index].Add(owner);}
        }
        foreach(var group in groups)
        {
            budget.Work(1);var image=group[0].Image;var forms=new List<PdfRedactionSourceIdentity>();int selected=0;bool? isGroup=null;
            foreach(var owner in group)
            {
                budget.Work(1);
                bool candidateIsGroup=candidate.IsImageAppearanceGroup(owner.Form);bool ownerIsGroup=Validate(owner,candidateIsGroup);
                if(owner.Image!=image||ownerIsGroup!=candidateIsGroup||isGroup is not null&&isGroup.Value!=ownerIsGroup)
                    throw budget.Unsupported(ownerIsGroup||candidateIsGroup?"I64-image-group-closure":"I64-image-widget-closure");
                isGroup=ownerIsGroup;
                foreach(var earlier in groups)
                {
                    if(ReferenceEquals(earlier,group))break;
                    foreach(var previous in earlier){budget.Work(1);if(previous.Form==owner.Form&&previous.Image!=owner.Image)throw budget.Unsupported("I64-image-widget-closure");}
                }
                if(!forms.Contains(owner.Form)){budget.Reserve(32);forms.Add(owner.Form);}
                if(Touches(owner.PageIndex,owner.Rectangle))selected++;
            }
            if(selected==0)continue;
            if(sharing==PdfRedactionSharedContentPolicy.RefuseShared&&selected!=group.Count)
                throw budget.Unsupported("I64-image-widget-shared");
            var emittedForms=new HashSet<PdfRedactionSourceIdentity>();
            foreach(var owner in group)
            {
                budget.Work(1);var form=owner.Form;if(!emittedForms.Add(form))continue;var sameForm=new List<PdfRedactionAppearanceOwner>();
                foreach(var candidateOwner in group)if(candidateOwner.Form==form){budget.Work(1);budget.Reserve(64);sameForm.Add(candidateOwner);}
                rewrites.Add(new(sameForm.ToArray(),form,image,isGroup==true,true));
            }
        }
    }

    private bool Validate(PdfRedactionAppearanceOwner owner,bool expectedGroup=false)
    {
        Appearance? appearance = null;
        foreach (var item in appearances)
        { budget.Work(1); if (item.Annotation == owner.Annotation&&item.Form==owner.Form) { appearance = item; break; } }
        if (appearance is null || appearance.Commands.Count != 4) throw budget.Unsupported(expectedGroup?"I64-image-group-closure":"I64-image-appearance-profile");
        var commands = appearance.Commands;
        if (commands[0].Operator != "q" || commands[1].Operator != "cm"
            || commands[2].Operator != "Do" || commands[3].Operator != "Q")
            throw budget.Unsupported(expectedGroup?"I64-image-group-closure":"I64-image-appearance-profile");
        var placement = commands[1].Numbers;
        var image = commands[2].Image;
        if (placement.Length != 6 || placement[0] != owner.Rectangle.Right - owner.Rectangle.Left
            || placement[1] != 0 || placement[2] != 0 || placement[3] != owner.Rectangle.Top - owner.Rectangle.Bottom
            || placement[4] != 0 || placement[5] != 0 || image?.Identity != owner.Image)
            throw budget.Unsupported(expectedGroup?"I64-image-group-closure":"I64-image-appearance-profile");
        var groupUse = commands[2].FormInvocation;
        bool isGroup = groupUse is { IsTransparencyGroup: true };
        if(expectedGroup&&!isGroup)throw budget.Unsupported("I64-image-group-closure");
        if (isGroup)
        {
            if (groupUse!.Form != owner.Form || groupUse.Parent is not null || groupUse.PatternCellIdentity is not null
                || groupUse.GroupWidth != placement[0] || groupUse.GroupHeight != placement[3])
                throw budget.Unsupported("I64-image-group-closure");
            foreach (var command in commands)
            {
                budget.Work(1);
                if (command.FormInvocation is not { IsTransparencyGroup: true } invocation
                    || invocation.Form != owner.Form || invocation.Parent is not null
                    || invocation.PatternCellIdentity is not null
                    || invocation.GroupWidth != placement[0] || invocation.GroupHeight != placement[3])
                    throw budget.Unsupported("I64-image-group-closure");
            }
        }
        else if (groupUse is { IsTransparencyGroup: false } invocation
            && (invocation.Form != owner.Form || invocation.Parent is not null || invocation.PatternCellIdentity is not null))
            throw budget.Unsupported("I64-image-appearance-closure");
        foreach (var command in commands) Array.Clear(command.Numbers);
        appearance.Commands.Clear();
        return isGroup;
    }

    private bool Touches(int page, PdfPageBox box)
    {
        foreach (var region in regions)
        {
            budget.Work(1);
            var other = region.Bounds;
            if (region.PageIndex == page && box.Left <= other.Right && other.Left <= box.Right
                && box.Bottom <= other.Top && other.Bottom <= box.Top) return true;
        }
        return false;
    }

    private void BuildReport()
    {
        if (rewrites.Count == 0) { BuildWidgetReport();BuildWidgetGroupReport();BuildWidgetStateReport();return; }
        int plainSelected = 0, plainPropagated = 0, plainCollateral = 0;
        int squareSelected = 0, squarePropagated = 0, squareCollateral = 0;
        int groupSelected = 0, groupPropagated = 0, groupCollateral = 0;
        var affectedPages = new HashSet<int>(); var collateralPages = new HashSet<int>();
        var plainAffectedPages = new HashSet<int>(); var plainCollateralPages = new HashSet<int>();
        var groupAffectedPages = new HashSet<int>(); var groupCollateralPages = new HashSet<int>();
        var units = new List<PdfRedactionImageAppearanceUseUnit>();
        var squareUnits = new List<PdfRedactionImageSquareAppearanceUseUnit>();
        var groupUnits = new List<PdfRedactionImageAppearanceGroupUseUnit>();
        for (int i = 0; i < rewrites.Count; i++)
        {
            budget.Work(1); var rewrite = rewrites[i];
            if(rewrite.IsWidget)continue;
            var owners = new PdfRedactionImageAppearanceOwner[rewrite.Owners.Length];
            var unitAffected = new HashSet<int>(); var unitCollateral = new HashSet<int>();
            int directlySelected = 0;
            for (int j = 0; j < rewrite.Owners.Length; j++)
            {
                budget.Work(1); var owner = rewrite.Owners[j]; bool direct = Touches(owner.PageIndex, owner.Rectangle);
                unitAffected.Add(owner.PageIndex); affectedPages.Add(owner.PageIndex);
                if (direct) directlySelected++;
                else { unitCollateral.Add(owner.PageIndex); collateralPages.Add(owner.PageIndex); }
                owners[j] = new(owner.Annotation.Object, owner.Annotation.Generation, owner.PageIndex,
                    direct, !direct);
            }
            if (rewrite.IsGroup)
            {
                foreach (var page in unitAffected) { budget.Work(1); if (groupAffectedPages.Add(page)) budget.Reserve(32); }
                foreach (var page in unitCollateral) { budget.Work(1); if (groupCollateralPages.Add(page)) budget.Reserve(32); }
                groupSelected = checked(groupSelected + directlySelected);
                groupPropagated = checked(groupPropagated + rewrite.Owners.Length);
                groupCollateral = checked(groupCollateral + rewrite.Owners.Length - directlySelected);
                groupUnits.Add(new(rewrite.Form.Object, rewrite.Form.Generation, rewrite.Image.Object,
                    rewrite.Image.Generation, 1, directlySelected, rewrite.Owners.Length,
                    rewrite.Owners.Length - directlySelected, 1,
                    Array.AsReadOnly(unitAffected.Order().ToArray()), Array.AsReadOnly(unitCollateral.Order().ToArray()),
                    Array.AsReadOnly(owners)));
            }
            else if (rewrite.IsSquare)
            {
                squareSelected = checked(squareSelected + directlySelected);
                squarePropagated = checked(squarePropagated + rewrite.Owners.Length);
                squareCollateral = checked(squareCollateral + rewrite.Owners.Length - directlySelected);
                squareUnits.Add(new(rewrite.Image.Object, rewrite.Image.Generation, rewrite.Form.Object,
                    rewrite.Form.Generation, directlySelected, rewrite.Owners.Length,
                    rewrite.Owners.Length - directlySelected, 1,
                    Array.AsReadOnly(unitAffected.Order().ToArray()), Array.AsReadOnly(unitCollateral.Order().ToArray()),
                    Array.AsReadOnly(owners)));
            }
            else
            {
                foreach (var page in unitAffected) { budget.Work(1); if (plainAffectedPages.Add(page)) budget.Reserve(32); }
                foreach (var page in unitCollateral) { budget.Work(1); if (plainCollateralPages.Add(page)) budget.Reserve(32); }
                plainSelected = checked(plainSelected + directlySelected);
                plainPropagated = checked(plainPropagated + rewrite.Owners.Length);
                plainCollateral = checked(plainCollateral + rewrite.Owners.Length - directlySelected);
                units.Add(new(rewrite.Image.Object, rewrite.Image.Generation, rewrite.Form.Object,
                    rewrite.Form.Generation, directlySelected, rewrite.Owners.Length, rewrite.Owners.Length - directlySelected,
                    1, Array.AsReadOnly(unitAffected.Order().ToArray()), Array.AsReadOnly(unitCollateral.Order().ToArray()),
                    Array.AsReadOnly(owners)));
            }
        }
        if (units.Count + groupUnits.Count + squareUnits.Count > budget.Limits.MaxDiagnostics || checked(affectedPages.Count + collateralPages.Count) > budget.Limits.MaxDiagnostics)
            throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(256L + 192L * (units.Count + groupUnits.Count + squareUnits.Count) + 48L * (affectedPages.Count + collateralPages.Count)));
        if (units.Count != 0)
            report = new(units.Count, units.Count, units.Count, plainSelected, plainPropagated, plainCollateral,
                Array.AsReadOnly(plainAffectedPages.Order().ToArray()), Array.AsReadOnly(plainCollateralPages.Order().ToArray()),
                Array.AsReadOnly(units.ToArray()));
        if (groupUnits.Count != 0)
            groupReport = new(groupUnits.Count, groupSelected, groupPropagated, groupCollateral,
                Array.AsReadOnly(groupAffectedPages.Order().ToArray()), Array.AsReadOnly(groupCollateralPages.Order().ToArray()),
                Array.AsReadOnly(groupUnits.ToArray()));
        if (squareUnits.Count != 0)
        {
            var affected = new HashSet<int>(); var collateral = new HashSet<int>();
            var images = new HashSet<(long Identity, int Generation)>();
            foreach (var unit in squareUnits)
            {
                budget.Work(1);
                if (images.Add((unit.ImageIdentity, unit.ImageGeneration))) budget.Reserve(32);
                foreach (var page in unit.AffectedPages) { budget.Work(1); if (affected.Add(page)) budget.Reserve(32); }
                foreach (var page in unit.CollateralPages) { budget.Work(1); if (collateral.Add(page)) budget.Reserve(32); }
            }
            squareReport = new(images.Count, squareUnits.Count, squareUnits.Count,
                squareSelected, squarePropagated, squareCollateral,
                Array.AsReadOnly(affected.Order().ToArray()), Array.AsReadOnly(collateral.Order().ToArray()),
                Array.AsReadOnly(squareUnits.ToArray()));
        }
        BuildWidgetReport();
        BuildWidgetGroupReport();
        BuildWidgetStateReport();
        if(checked(units.Count+groupUnits.Count+squareUnits.Count+(widgetReport?.Units.Count??0)+(widgetGroupReport?.Units.Count??0)+(widgetStateReport?.Units.Count??0))>budget.Limits.MaxDiagnostics)
            throw budget.Limit("MaxDiagnostics");
    }

    private void BuildWidgetReport()
    {
        var selectedRewrites=new List<Rewrite>();
        foreach(var item in rewrites){budget.Work(1);if(item.IsWidget&&!item.IsGroup){budget.Reserve(64);selectedRewrites.Add(item);}}
        if(selectedRewrites.Count==0)return;
        var groups=new List<List<Rewrite>>();
        foreach(var rewrite in selectedRewrites)
        {
            budget.Work(1);int index=-1;
            for(int i=0;i<groups.Count;i++){budget.Work(1);if(groups[i][0].Image==rewrite.Image){index=i;break;}}
            if(index<0){budget.Reserve(128);groups.Add([rewrite]);}else{budget.Reserve(64);groups[index].Add(rewrite);}
        }
        int selected=0,propagated=0,collateral=0,forms=0,empty=0;
        var affected=new HashSet<int>();var collateralPages=new HashSet<int>();var units=new List<PdfRedactionImageWidgetAppearanceUseUnit>();
        foreach(var group in groups)
        {
            budget.Work(1);var unitOwners=new List<PdfRedactionImageAppearanceOwner>();var unitAffected=new HashSet<int>();var unitCollateral=new HashSet<int>();
            int unitSelected=0,unitPropagated=0,unitCollateralCount=0;
            foreach(var rewrite in group)
            {
                forms=checked(forms+1);empty=checked(empty+1);
                foreach(var owner in rewrite.Owners)
                {
                    budget.Work(1);bool direct=Touches(owner.PageIndex,owner.Rectangle);unitPropagated++;
                    unitAffected.Add(owner.PageIndex);affected.Add(owner.PageIndex);
                    if(direct)unitSelected++;else{unitCollateralCount++;unitCollateral.Add(owner.PageIndex);collateralPages.Add(owner.PageIndex);}
                    budget.Reserve(64);unitOwners.Add(new(owner.Annotation.Object,owner.Annotation.Generation,owner.PageIndex,direct,!direct));
                }
            }
            unitOwners.Sort((left,right)=>left.PageIndex!=right.PageIndex?left.PageIndex.CompareTo(right.PageIndex):left.AnnotationIdentity.CompareTo(right.AnnotationIdentity));
            selected=checked(selected+unitSelected);propagated=checked(propagated+unitPropagated);collateral=checked(collateral+unitCollateralCount);
            if(checked(units.Count+unitOwners.Count+unitAffected.Count+unitCollateral.Count)>budget.Limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");
            budget.Reserve(checked(256L+128L*unitOwners.Count+32L*(unitAffected.Count+unitCollateral.Count)));
            units.Add(new(group[0].Image.Object,group[0].Image.Generation,unitSelected,unitPropagated,unitCollateralCount,
                group.Count,group.Count,Array.AsReadOnly(unitAffected.Order().ToArray()),Array.AsReadOnly(unitCollateral.Order().ToArray()),
                Array.AsReadOnly(unitOwners.ToArray())));
        }
        widgetReport=new(units.Count,selected,propagated,collateral,forms,empty,Array.AsReadOnly(affected.Order().ToArray()),
            Array.AsReadOnly(collateralPages.Order().ToArray()),Array.AsReadOnly(units.ToArray()));
    }

    private void BuildWidgetGroupReport()
    {
        var units=new List<PdfRedactionImageWidgetGroupAppearanceUseUnit>();
        int selected=0,propagated=0,collateral=0;var images=new HashSet<PdfRedactionSourceIdentity>();var affected=new HashSet<int>();var collateralPages=new HashSet<int>();
        foreach(var rewrite in rewrites)
        {
            budget.Work(1);if(!rewrite.IsWidget||!rewrite.IsGroup)continue;
            if(images.Add(rewrite.Image))budget.Reserve(32);
            var owners=new List<PdfRedactionImageAppearanceOwner>();var unitAffected=new HashSet<int>();var unitCollateral=new HashSet<int>();int directCount=0;
            foreach(var owner in rewrite.Owners)
            {
                budget.Work(1);bool direct=Touches(owner.PageIndex,owner.Rectangle);unitAffected.Add(owner.PageIndex);affected.Add(owner.PageIndex);
                if(direct)directCount++;else{unitCollateral.Add(owner.PageIndex);collateralPages.Add(owner.PageIndex);}
                budget.Reserve(64);owners.Add(new(owner.Annotation.Object,owner.Annotation.Generation,owner.PageIndex,direct,!direct));
            }
            selected=checked(selected+directCount);propagated=checked(propagated+rewrite.Owners.Length);collateral=checked(collateral+rewrite.Owners.Length-directCount);
            if(checked(units.Count+owners.Count+unitAffected.Count+unitCollateral.Count)>budget.Limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");
            budget.Reserve(checked(256L+128L*owners.Count+32L*(unitAffected.Count+unitCollateral.Count)));
            units.Add(new(rewrite.Form.Object,rewrite.Form.Generation,rewrite.Image.Object,rewrite.Image.Generation,1,directCount,
                rewrite.Owners.Length,rewrite.Owners.Length-directCount,Array.AsReadOnly(unitAffected.Order().ToArray()),
                Array.AsReadOnly(unitCollateral.Order().ToArray()),Array.AsReadOnly(owners.ToArray())));
        }
        if(units.Count==0)return;
        if(checked(units.Count+affected.Count+collateralPages.Count)>budget.Limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(256L+192L*units.Count+32L*(affected.Count+collateralPages.Count)));
        widgetGroupReport=new(images.Count,units.Count,selected,propagated,collateral,Array.AsReadOnly(affected.Order().ToArray()),
            Array.AsReadOnly(collateralPages.Order().ToArray()),Array.AsReadOnly(units.ToArray()));
    }

    private void BuildWidgetStateReport()
    {
        if(stateRewrites.Count==0)return;
        var groups=new List<List<StateRewrite>>();
        foreach(var rewrite in stateRewrites)
        {
            budget.Work(1);int index=-1;for(int i=0;i<groups.Count;i++){budget.Work(1);if(groups[i][0].Image==rewrite.Image){index=i;break;}}
            if(index<0){budget.Reserve(128);groups.Add([rewrite]);}else{budget.Reserve(64);groups[index].Add(rewrite);}
        }
        int totalSelected=0,totalPropagated=0,totalCollateral=0,totalForms=0;var allAffected=new HashSet<int>();var allCollateral=new HashSet<int>();
        var units=new List<PdfRedactionImageWidgetStateAppearanceUseUnit>();
        foreach(var group in groups)
        {
            budget.Work(1);var forms=new List<PdfRedactionImageWidgetStateAppearanceForm>();var owners=new Dictionary<PdfRedactionSourceIdentity,PdfRedactionImageAppearanceOwner>();
            var affected=new HashSet<int>();var collateralPages=new HashSet<int>();var selectedWidgets=new HashSet<PdfRedactionSourceIdentity>();var collateralWidgets=new HashSet<PdfRedactionSourceIdentity>();
            foreach(var rewrite in group)
            {
                budget.Work(1);budget.Reserve(48);forms.Add(new(rewrite.Form.Object,rewrite.Form.Generation));
                foreach(var owner in rewrite.Owners)
                {
                    budget.Work(1);bool selected=Touches(owner.PageIndex,owner.Rectangle);
                    if(affected.Add(owner.PageIndex))budget.Reserve(32);if(allAffected.Add(owner.PageIndex))budget.Reserve(32);
                    if(selected){if(selectedWidgets.Add(owner.Annotation))budget.Reserve(32);}
                    else{if(collateralWidgets.Add(owner.Annotation))budget.Reserve(32);if(collateralPages.Add(owner.PageIndex))budget.Reserve(32);if(allCollateral.Add(owner.PageIndex))budget.Reserve(32);}
                    if(!owners.ContainsKey(owner.Annotation))budget.Reserve(96);
                    owners[owner.Annotation]=new(owner.Annotation.Object,owner.Annotation.Generation,owner.PageIndex,selected,!selected);
                }
            }
            int selectedCount=selectedWidgets.Count,propagatedCount=owners.Count,collateralCount=collateralWidgets.Count;
            totalSelected=checked(totalSelected+selectedCount);totalPropagated=checked(totalPropagated+propagatedCount);totalCollateral=checked(totalCollateral+collateralCount);
            totalForms=checked(totalForms+forms.Count);
            if(checked(units.Count+owners.Count+forms.Count+affected.Count+collateralPages.Count)>budget.Limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");
            budget.Reserve(checked(256L+128L*owners.Count+48L*(forms.Count+affected.Count+collateralPages.Count)));
            units.Add(new(group[0].Image.Object,group[0].Image.Generation,selectedCount,propagatedCount,collateralCount,forms.Count,
                Array.AsReadOnly(forms.OrderBy(form=>form.FormIdentity).ToArray()),Array.AsReadOnly(affected.Order().ToArray()),
                Array.AsReadOnly(collateralPages.Order().ToArray()),Array.AsReadOnly(owners.Values.OrderBy(owner=>owner.PageIndex).ThenBy(owner=>owner.AnnotationIdentity).ToArray())));
        }
        if(checked(units.Count+allAffected.Count+allCollateral.Count)>budget.Limits.MaxDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(256L+192L*units.Count+32L*(allAffected.Count+allCollateral.Count)));
        widgetStateReport=new(units.Count,totalSelected,totalPropagated,totalCollateral,totalForms,Array.AsReadOnly(allAffected.Order().ToArray()),
            Array.AsReadOnly(allCollateral.Order().ToArray()),Array.AsReadOnly(units.ToArray()));
    }

    internal PdfRedactionImageAppearanceUseReport? Report => report;
    internal PdfRedactionImageAppearanceGroupUseReport? GroupReport => groupReport;
    internal PdfRedactionImageWidgetAppearanceUseReport? WidgetReport => widgetReport;
    internal PdfRedactionImageWidgetGroupAppearanceUseReport? WidgetGroupReport=>widgetGroupReport;
    internal PdfRedactionImageWidgetStateAppearanceUseReport? WidgetStateReport=>widgetStateReport;
    internal PdfRedactionImageSquareAppearanceUseReport? SquareReport=>squareReport;
    public void Dispose()
    {
        foreach (var appearance in appearances)
        {
            foreach (var command in appearance.Commands) Array.Clear(command.Numbers);
            appearance.Commands.Clear();
        }
        appearances.Clear(); rewrites.Clear();stateRewrites.Clear(); report = null; groupReport = null; widgetReport=null;widgetGroupReport=null;widgetStateReport=null;squareReport=null;
    }
}
