namespace PdfLibrary;

/// <summary>A whole removed image invocation; bounds may conservatively overselect.</summary>
public sealed record PdfRedactionImageUnit(int PageIndex, long ProgramIdentity, int Generation, long SourceOffset,
    long? ImageIdentity, int Width, int Height, PdfPageBox Envelope, bool Collateral);

/// <summary>Detached whole-image-unit facts, not sample replacement or global secret absence.</summary>
public sealed record PdfRedactionImageRemovalReport(int RequestedRegions, long InspectedUnits, long RemovedUnits,
    long RetiredImageResources, IReadOnlyList<PdfRedactionImageUnit> Units);

internal sealed class RedactionImagePlan : IDisposable
{
    private readonly RedactionBudget budget;
    private readonly PdfRedactionRegion[] imageRegions, sampleRegions, stencilRegions, cropRegions, pathRegions;
    private readonly PdfRedactionSharedContentPolicy sharing;
    private readonly record struct Key(long Object, int Generation, long Offset);
    private readonly record struct Crop(int Left, int Top, int Right, int Bottom)
    { internal int Width => Right - Left; internal int Height => Bottom - Top; }
    private sealed class Unit
    {
        internal readonly PdfRedactionOperator Command;
        internal readonly PdfPageBox Envelope;
        internal readonly bool Direct;
        internal bool Selected;
        internal readonly bool SampleDirect;
        internal bool SampleSelected;
        internal readonly bool StencilDirect;
        internal bool StencilSelected;
        internal readonly bool CropDirect;
        internal bool CropSelected;
        internal Unit(PdfRedactionOperator command,PdfPageBox envelope,bool direct,bool sampleDirect,bool stencilDirect,bool cropDirect)
        {Command=command;Envelope=envelope;Direct=direct;Selected=direct;SampleDirect=sampleDirect;StencilDirect=stencilDirect;CropDirect=cropDirect;}
    }
    private readonly List<Unit> units = [];
    private readonly HashSet<Key> removed = [];
    private readonly HashSet<PdfRedactionSourceIdentity> removedImages = [];
    private readonly HashSet<PdfRedactionSourceIdentity> replacedImages = [];
    private readonly HashSet<PdfRedactionSourceIdentity> stencilReplacedImages = [];
    private readonly Dictionary<PdfRedactionSourceIdentity,bool[]> selectedSamples=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,long> selectedCellCounts=[];
    private readonly Dictionary<Key,bool[]> selectedInlineSamples=[];
    private readonly Dictionary<Key,long> selectedInlineCellCounts=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,bool[]> selectedStencilCells=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,long> selectedStencilCellCounts=[];
    private readonly Dictionary<Key,bool[]> selectedInlineStencilCells=[];
    private readonly Dictionary<Key,long> selectedInlineStencilCellCounts=[];
    private readonly Dictionary<Key,byte[]> inlineReplacementBodies=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,Crop> selectedResourceCrops=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,(PdfRedactionImageSoftMask Mask,long SelectedCells,long RewrittenCells)> softMaskEdits=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,(int Width,int Height,long OpaqueSamples)> intrinsicAlphaEdits=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,(PdfRedactionImageHardMask Mask,long SelectedCells,long OpaqueSamples,int Width,int Height)> hardMaskEdits=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,PdfRedactionSourceIdentity> softMaskRemovals=[];
    private readonly Dictionary<PdfRedactionSourceIdentity,PdfRedactionSourceIdentity> hardMaskRemovals=[];
    private readonly Dictionary<Key,Crop> selectedInlineCrops=[];
    private readonly HashSet<Key> replacedInline=[];
    private readonly HashSet<Key> stencilReplacedInline=[];
    private readonly HashSet<byte[]> sampleOwners=new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<double[]> decodeOwners=new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<byte[],byte[]> sampleCopies=new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<double[],double[]> decodeCopies=new(ReferenceEqualityComparer.Instance);
    private PdfRedactionSourceIdentity[] programs = [], resources = [];
    private bool prepared, disposed;

    internal RedactionImagePlan(RedactionBudget budget, PdfRedactionRegion[] imageRegions, PdfRedactionRegion[] sampleRegions,
        PdfRedactionRegion[] stencilRegions,PdfRedactionRegion[] cropRegions,PdfRedactionRegion[] pathRegions, PdfRedactionSharedContentPolicy sharing)
    {
        this.budget = budget; this.imageRegions = imageRegions; this.sampleRegions=sampleRegions;this.stencilRegions=stencilRegions;this.cropRegions=cropRegions;this.pathRegions = pathRegions; this.sharing = sharing;
        budget.Reserve(512);
    }
    internal void Observe(PdfRedactionOperator command)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (command.Image is not { }) return;
        var observedImage=command.Image;
        var ownedSamples=OwnSamples(observedImage.Samples);
        var ownedIntrinsicAlpha=OwnSamples(observedImage.IntrinsicAlphaSamples);
        var ownedDecode=OwnDecode(observedImage.DecodePairs);
        PdfRedactionImageHardMask? ownedHardMask=null;
        if(observedImage.HardMask is { } sourceHardMask)
            ownedHardMask=sourceHardMask with {Samples=OwnSamples(sourceHardMask.Samples)!,DecodePairs=OwnDecode(sourceHardMask.DecodePairs)!};
        PdfRedactionImageSoftMask? ownedMask=null;
        if(observedImage.SoftMask is { } sourceMask)
            ownedMask=sourceMask with {Samples=OwnSamples(sourceMask.Samples)!,DecodePairs=OwnDecode(sourceMask.DecodePairs)!};
        command=command with {Image=observedImage with {Samples=ownedSamples,IntrinsicAlphaSamples=ownedIntrinsicAlpha,DecodePairs=ownedDecode,SoftMask=ownedMask,HardMask=ownedHardMask}};
        budget.PaintUnit();
        budget.Work(256);
        var envelope = Envelope(command.Matrix);
        bool direct = false;
        foreach (var region in imageRegions)
        { budget.Work(1); if (region.PageIndex == command.PageIndex && Touch(envelope, region.Bounds)) direct = true; }
        bool sampleDirect = false;
        foreach(var region in sampleRegions)
        {budget.Work(1);if(region.PageIndex==command.PageIndex&&Touch(envelope,region.Bounds))sampleDirect=true;}
        bool stencilDirect = false;
        foreach(var region in stencilRegions)
        {budget.Work(1);if(region.PageIndex==command.PageIndex&&Touch(envelope,region.Bounds))stencilDirect=true;}
        bool cropDirect = false;
        foreach(var region in cropRegions)
        {budget.Work(1);if(region.PageIndex==command.PageIndex&&Touch(envelope,region.Bounds))cropDirect=true;}
        if (units.Count == units.Capacity)
        {
            int capacity = checked(Math.Max(4, units.Capacity * 2));
            budget.Reserve(checked(64L + 8L * capacity)); budget.Work(capacity); units.Capacity = capacity;
        }
        budget.Reserve(192); units.Add(new(command, envelope, direct,sampleDirect,stencilDirect,cropDirect));

        byte[]? OwnSamples(byte[]? source)
        {
            if(source is null)return null;
            if(sampleCopies.TryGetValue(source,out var existing))return existing;
            budget.Reserve(checked(64L+source.Length));budget.Work(source.Length);
            var copy=source.ToArray();sampleCopies.Add(source,copy);sampleOwners.Add(copy);return copy;
        }
        double[]? OwnDecode(double[]? source)
        {
            if(source is null)return null;
            if(decodeCopies.TryGetValue(source,out var existing))return existing;
            budget.Reserve(checked(64L+8L*source.Length));budget.Work(source.Length);
            var copy=source.ToArray();decodeCopies.Add(source,copy);decodeOwners.Add(copy);return copy;
        }
    }
    internal void Prepare(PdfRedactionCandidate candidate)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (prepared) throw new InvalidOperationException("Image removal was already prepared.");
        budget.Reserve(256);
        foreach (var unit in units)
        {
            budget.Work(1);
            var imageIdentity = unit.Command.Image!.Identity;
            if (!unit.Direct) continue;
            budget.Reserve(256); removed.Add(Identity(unit.Command));
            if (imageIdentity is { } image) removedImages.Add(image);
        }
        var softMaskParents=new HashSet<PdfRedactionSourceIdentity>();
        foreach(var identity in removedImages)
        {
            budget.Work(1);var image=units.Find(unit=>unit.Command.Image!.Identity==identity)?.Command.Image;
            if(image?.HasSoftMask==true){budget.Reserve(64);softMaskParents.Add(identity);}
        }
        (PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)[] softMaskPreflightPairs=[];
        if(softMaskParents.Count!=0)
        {
            budget.Reserve(checked(64L+16L*softMaskParents.Count));var parents=softMaskParents.ToArray();budget.Work(parents.Length);
            softMaskPreflightPairs=candidate.PreflightImageSoftMaskRemovalOwnership(parents);
            budget.Reserve(checked(128L+128L*softMaskPreflightPairs.Length));budget.Work(softMaskPreflightPairs.Length);
            foreach(var pair in softMaskPreflightPairs)softMaskRemovals.Add(pair.Parent,pair.Mask);
            Array.Clear(parents);
        }
        var sampleBodies=new Dictionary<PdfRedactionSourceIdentity,byte[]>();
        var stencilBodies=new Dictionary<PdfRedactionSourceIdentity,byte[]>();
        foreach(var unit in units)
        {
            budget.Work(1);if(!unit.SampleDirect)continue;
            var image=unit.Command.Image!;
            if(image.Samples is not { } samples)throw budget.Unsupported("I64-image-profile");
            bool[] cells;
            if(image.Identity is { } identity)
            {
                if(!sampleBodies.ContainsKey(identity)){budget.Reserve(192);sampleBodies.Add(identity,samples);}
                if(!selectedSamples.TryGetValue(identity,out var existingCells))
                {
                    long count=checked((long)image.Width*image.Height);
                    if(count>Array.MaxLength)throw budget.Limit("MaxImagePixels");
                    budget.Reserve(checked(64L+count));budget.Work(count);cells=new bool[(int)count];selectedSamples.Add(identity,cells);
                }
                else cells=existingCells;
            }
            else
            {
                var key=Identity(unit.Command);
                if(!selectedInlineSamples.TryGetValue(key,out var existingCells))
                {
                    long count=checked((long)image.Width*image.Height);
                    if(count>Array.MaxLength)throw budget.Limit("MaxImagePixels");
                    budget.Reserve(checked(64L+count));budget.Work(count);cells=new bool[(int)count];selectedInlineSamples.Add(key,cells);
                }
                else cells=existingCells;
            }
            foreach(var region in sampleRegions)
            {budget.Work(1);if(region.PageIndex==unit.Command.PageIndex)SelectCells(unit.Command.Matrix,region.Bounds,image.Width,image.Height,image.Interpolate,cells);}
        }
        foreach(var pair in selectedSamples)
        {
            budget.Work(1);long count=0;foreach(bool selected in pair.Value){budget.Work(1);if(selected)count++;}
            if(count==0)continue;budget.Reserve(96);selectedCellCounts.Add(pair.Key,count);
        }
        foreach(var pair in selectedInlineSamples)
        {
            budget.Work(1);long count=0;foreach(bool selected in pair.Value){budget.Work(1);if(selected)count++;}
            if(count==0)continue;budget.Reserve(96);selectedInlineCellCounts.Add(pair.Key,count);
        }
        foreach(var unit in units)
        {
            budget.Work(1);if(!unit.StencilDirect)continue;
            var image=unit.Command.Image!;
            if(!image.Stencil||image.Samples is not { } samples)throw budget.Unsupported("I64-image-mask");
            bool[] cells;
            if(image.Identity is { } identity)
            {
                if(!stencilBodies.ContainsKey(identity)){budget.Reserve(192);stencilBodies.Add(identity,samples);}
                if(!selectedStencilCells.TryGetValue(identity,out var existingCells))
                {
                    long count=checked((long)image.Width*image.Height);
                    if(count>Array.MaxLength)throw budget.Limit("MaxImagePixels");
                    budget.Reserve(checked(64L+count));budget.Work(count);cells=new bool[(int)count];selectedStencilCells.Add(identity,cells);
                }
                else cells=existingCells;
            }
            else
            {
                var key=Identity(unit.Command);
                if(!selectedInlineStencilCells.TryGetValue(key,out var existingCells))
                {
                    long count=checked((long)image.Width*image.Height);
                    if(count>Array.MaxLength)throw budget.Limit("MaxImagePixels");
                    budget.Reserve(checked(64L+count));budget.Work(count);cells=new bool[(int)count];selectedInlineStencilCells.Add(key,cells);
                }
                else cells=existingCells;
            }
            foreach(var region in stencilRegions)
            {budget.Work(1);if(region.PageIndex==unit.Command.PageIndex)SelectCells(unit.Command.Matrix,region.Bounds,image.Width,image.Height,image.Interpolate,cells);}
        }
        foreach(var pair in selectedStencilCells)
        {
            budget.Work(1);long count=0;foreach(bool selected in pair.Value){budget.Work(1);if(selected)count++;}
            if(count==0)continue;budget.Reserve(96);selectedStencilCellCounts.Add(pair.Key,count);
        }
        foreach(var pair in selectedInlineStencilCells)
        {
            budget.Work(1);long count=0;foreach(bool selected in pair.Value){budget.Work(1);if(selected)count++;}
            if(count==0)continue;budget.Reserve(96);selectedInlineStencilCellCounts.Add(pair.Key,count);
        }
        PrepareCrops();
        var retiredPrograms = new HashSet<PdfRedactionSourceIdentity>();
        foreach (var unit in units)
        {
            budget.Work(1);
            unit.Selected = removed.Contains(Identity(unit.Command))
                || unit.Command.Image!.Identity is { } image && removedImages.Contains(image);
            unit.SampleSelected=(unit.Command.Image.Identity is { } sampleIdentity&&selectedCellCounts.ContainsKey(sampleIdentity)
                &&!removedImages.Contains(sampleIdentity)||unit.Command.Image.Identity is null
                &&selectedInlineCellCounts.ContainsKey(Identity(unit.Command)))&&!unit.Selected;
            unit.StencilSelected=(unit.Command.Image.Identity is { } stencilIdentity&&selectedStencilCellCounts.ContainsKey(stencilIdentity)
                &&!removedImages.Contains(stencilIdentity)||unit.Command.Image.Identity is null
                &&selectedInlineStencilCellCounts.ContainsKey(Identity(unit.Command)))&&!unit.Selected;
            unit.CropSelected=unit.Command.Image.Identity is { } cropIdentity
                ? selectedResourceCrops.ContainsKey(cropIdentity)&&!removedImages.Contains(cropIdentity)&&!unit.Selected
                : selectedInlineCrops.ContainsKey(Identity(unit.Command))&&!unit.Selected;
            if (unit.Selected)
            {
                if (sharing == PdfRedactionSharedContentPolicy.RefuseShared)
                {
                    int uses = 0;
                    foreach (var other in units)
                    {
                        budget.Work(1);
                        if (SameImage(unit.Command, other.Command) && ++uses > 1) throw SharedImageFailure(unit.Command);
                    }
                }
                budget.Reserve(256); removed.Add(Identity(unit.Command));
                retiredPrograms.Add(new(unit.Command.SourceObject, unit.Command.Generation));
            }
            else
            {
                if(unit.SampleSelected&&sharing==PdfRedactionSharedContentPolicy.RefuseShared)
                {int uses=0;foreach(var other in units){budget.Work(1);if(SameImage(unit.Command,other.Command)&&++uses>1)throw SharedImageFailure(unit.Command);}}
                if(unit.StencilSelected&&sharing==PdfRedactionSharedContentPolicy.RefuseShared)
                {int uses=0;foreach(var other in units){budget.Work(1);if(SameImage(unit.Command,other.Command)&&++uses>1)throw SharedImageFailure(unit.Command);}}
                if(unit.CropSelected&&sharing==PdfRedactionSharedContentPolicy.RefuseShared)
                {int uses=0;foreach(var other in units){budget.Work(1);if(SameImage(unit.Command,other.Command)&&++uses>1)throw SharedImageFailure(unit.Command);}}
                // Path-only regions never silently paint over image content.
                foreach (var region in pathRegions)
                {
                    budget.Work(1);
                    if (region.PageIndex == unit.Command.PageIndex && Touch(unit.Envelope, region.Bounds))
                        throw budget.Unsupported("I63-image-required");
                }
            }
        }
        var hardMaskPairs=new List<(PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)>();
        foreach(var identity in removedImages)
        {
            budget.Work(1);
            var image=units.Find(unit=>unit.Command.Image!.Identity==identity)?.Command.Image;
            if(image?.HardMaskIdentity is not { } mask)continue;
            budget.Reserve(96);hardMaskPairs.Add((identity,mask));hardMaskRemovals.Add(identity,mask);
        }
        if(hardMaskPairs.Count!=0)candidate.PreflightImageHardMaskRemovalOwnership(hardMaskPairs.ToArray());
        var pruneIdentities=new HashSet<PdfRedactionSourceIdentity>(removedImages);
        foreach(var pair in hardMaskPairs){budget.Work(1);pruneIdentities.Add(pair.Mask);}
        foreach(var pair in softMaskPreflightPairs){budget.Work(1);pruneIdentities.Add(pair.Mask);}
        budget.Reserve(checked(128L + 16L * (retiredPrograms.Count + pruneIdentities.Count)));
        budget.Work(retiredPrograms.Count + pruneIdentities.Count);
        resources = pruneIdentities.Count == 0 ? [] : candidate.PruneImages(pruneIdentities.ToArray());
        var resourceEdits=new HashSet<PdfRedactionSourceIdentity>();
        foreach(var identity in sampleBodies.Keys){budget.Work(1);if(selectedCellCounts.ContainsKey(identity))resourceEdits.Add(identity);}
        foreach(var identity in stencilBodies.Keys){budget.Work(1);if(selectedStencilCellCounts.ContainsKey(identity))resourceEdits.Add(identity);}
        foreach(var identity in selectedResourceCrops.Keys){budget.Work(1);resourceEdits.Add(identity);}
        var hardMaskEditPairs=new List<(PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)>();
        foreach(var identity in resourceEdits)
        {
            budget.Work(1);if(removedImages.Contains(identity))continue;
            var image=units.Find(unit=>unit.Command.Image!.Identity==identity)?.Command.Image;
            if(image?.HardMaskIdentity is not { } mask)continue;
            if(image.HardMask is null)throw budget.Unsupported("I64-image-mask");
            budget.Reserve(64);hardMaskEditPairs.Add((identity,mask));
        }
        if(hardMaskEditPairs.Count!=0)candidate.PreflightImageHardMaskOwnership(hardMaskEditPairs.ToArray());
        var softOwnership=new List<(PdfRedactionSourceIdentity Parent,PdfRedactionSourceIdentity Mask)>();
        foreach(var identity in resourceEdits)
        {
            budget.Work(1);if(removedImages.Contains(identity))continue;
            var image=units.Find(unit=>unit.Command.Image!.Identity==identity)?.Command.Image;
            if(image?.SoftMask is not { } mask)continue;
            budget.Reserve(64);softOwnership.Add((identity,mask.Identity));
        }
        if(softOwnership.Count!=0)candidate.PreflightImageSoftMaskOwnership(softOwnership.ToArray());
        foreach(var identity in resourceEdits)
        {
            budget.Work(1);if(removedImages.Contains(identity))continue;
            var image=units.Find(unit=>unit.Command.Image!.Identity==identity)?.Command.Image;
            if(image?.Samples is not { } sourceSamples)throw budget.Unsupported("I64-image-closure");
            if(sampleBodies.ContainsKey(identity)&&selectedCellCounts.ContainsKey(identity))
            {
                var cells=selectedSamples[identity];int bytesPerComponent=image.Precision<=8?1:2;
                for(int cell=0;cell<cells.Length;cell++){budget.Work(1);if(cells[cell])Blacken(sourceSamples,cell,image.Components,image.Precision,bytesPerComponent,image.BlackHighMask);}
                replacedImages.Add(identity);
            }
            if(image.HasIntrinsicAlpha)
            {
                var intrinsicAlpha=image.IntrinsicAlphaSamples??throw budget.Unsupported("I64-image-closure");
                if(image.Components is not(1 or 3)||image.Precision!=8||intrinsicAlpha.LongLength!=checked((long)image.Width*image.Height))
                    throw budget.Unsupported("I64-image-profile");
                long opaqueSamples=0;
                if(sampleBodies.ContainsKey(identity)&&selectedCellCounts.TryGetValue(identity,out var intrinsicSelectedCount))
                {
                    var cells=selectedSamples[identity];
                    for(int cell=0;cell<cells.Length;cell++)
                    {budget.Work(1);if(cells[cell]){intrinsicAlpha[cell]=byte.MaxValue;opaqueSamples++;}}
                    if(opaqueSamples!=intrinsicSelectedCount)throw budget.Unsupported("I64-image-mask");
                }
                budget.Reserve(128);intrinsicAlphaEdits.Add(identity,(image.Width,image.Height,opaqueSamples));
            }
            else if(image.IntrinsicAlphaSamples is not null)throw budget.Unsupported("I64-image-closure");
            if(stencilBodies.ContainsKey(identity)&&selectedStencilCellCounts.ContainsKey(identity))
            {
                if(!image.Stencil)throw budget.Unsupported("I64-image-closure");
                var cells=selectedStencilCells[identity];
                for(int cell=0;cell<cells.Length;cell++){budget.Work(1);if(cells[cell])EraseStencil(sourceSamples,cell,image);}
                stencilReplacedImages.Add(identity);
            }
            var hardMask=image.HardMask;
            long selectedHardMaskCells=0;
            if(image.HardMaskIdentity is not null)
            {
                if(hardMask is null||hardMask.Identity!=image.HardMaskIdentity||image.Components is not(1 or 3 or 4)||image.Precision!=8
                    ||image.DecodeWasIgnored||image.HasSoftMask||image.SoftMask is not null||image.HasIntrinsicAlpha
                    ||image.Stencil||image.Interpolate||hardMask.Interpolate||hardMask.Width!=image.Width||hardMask.Height!=image.Height
                    ||hardMask.Samples.LongLength!=checked((long)image.Width*image.Height)
                    ||hardMask.DecodePairs.Length!=2||!(hardMask.DecodePairs[0]==0&&hardMask.DecodePairs[1]==1
                        ||hardMask.DecodePairs[0]==1&&hardMask.DecodePairs[1]==0))
                    throw budget.Unsupported("I64-image-profile");
                if(image.DecodePairs is not { } parentDecode||parentDecode.Length!=2*image.Components)
                    throw budget.Unsupported("I64-image-profile");
                for(int component=0;component<image.Components;component++)
                {budget.Work(1);if(parentDecode[2*component]!=0||parentDecode[2*component+1]!=1)throw budget.Unsupported("I64-image-profile");}
                if(selectedCellCounts.TryGetValue(identity,out var hardMaskSelectedCount))
                {
                    var cells=selectedSamples[identity];int opaque=hardMask.DecodePairs[0]==0?1:0;
                    for(int cell=0;cell<cells.Length;cell++)
                    {budget.Work(1);if(cells[cell]){hardMask.Samples[cell]=(byte)opaque;selectedHardMaskCells++;}}
                    if(selectedHardMaskCells!=hardMaskSelectedCount)throw budget.Unsupported("I64-image-mask");
                }
            }
            else if(image.HardMask is not null)throw budget.Unsupported("I64-image-mask");
            int newWidth=image.Width,newHeight=image.Height;byte[] outputSamples=sourceSamples;
            if(selectedResourceCrops.TryGetValue(identity,out var crop))
            {
                outputSamples=CropSamples(image,sourceSamples,crop);newWidth=crop.Width;newHeight=crop.Height;
            }
            byte[]? outputIntrinsicAlphaSamples=null;
            if(image.HasIntrinsicAlpha&&selectedResourceCrops.TryGetValue(identity,out crop))
            {
                try
                {
                    var alpha=units.Find(unit=>unit.Command.Image!.Identity==identity)?.Command.Image?.IntrinsicAlphaSamples
                        ??throw budget.Unsupported("I64-image-closure");
                    outputIntrinsicAlphaSamples=CropSamples(image with { Components=1,Precision=8 },alpha,crop);
                }
                catch
                {
                    if(!ReferenceEquals(outputSamples,sourceSamples))System.Security.Cryptography.CryptographicOperations.ZeroMemory(outputSamples);
                    throw;
                }
            }
            var soft=image.SoftMask;
            byte[]? outputMaskSamples=null;int maskWidth=0,maskHeight=0;long selectedMaskCells=0,rewrittenMaskCells=0;
            if(soft is not null)
            {
                if(selectedCellCounts.TryGetValue(identity,out var selectedCount))
                {
                    var cells=selectedSamples[identity];int opaque=soft.DecodePairs[0]==0?255:0;
                    for(int cell=0;cell<cells.Length;cell++){budget.Work(1);if(cells[cell]){soft.Samples[cell]=(byte)opaque;selectedMaskCells++;}}
                    if(selectedMaskCells!=selectedCount)throw budget.Unsupported("I64-image-mask");
                }
                var maskImage=new PdfRedactionImage(soft.Identity,soft.Width,soft.Height,1,8,[],[],soft.Samples,soft.Interpolate,DecodePairs:soft.DecodePairs);
                outputMaskSamples=selectedResourceCrops.TryGetValue(identity,out var maskCrop)?CropSamples(maskImage,soft.Samples,maskCrop):soft.Samples;
                maskWidth=selectedResourceCrops.TryGetValue(identity,out maskCrop)?maskCrop.Width:soft.Width;
                maskHeight=selectedResourceCrops.TryGetValue(identity,out maskCrop)?maskCrop.Height:soft.Height;
                rewrittenMaskCells=checked((long)maskWidth*maskHeight);
                budget.Reserve(checked(64L+rewrittenMaskCells));budget.Work(rewrittenMaskCells);
            }
            byte[]? outputHardMaskSamples=null;
            byte[]? croppedHardMaskPlane=null;
            try
            {
                if(hardMask is not null)
                {
                    var maskImage=new PdfRedactionImage(hardMask.Identity,hardMask.Width,hardMask.Height,1,8,[],[],hardMask.Samples,false,DecodePairs:hardMask.DecodePairs);
                    byte[] maskPlane=hardMask.Samples;
                    if(selectedResourceCrops.TryGetValue(identity,out var hardCrop))
                    {croppedHardMaskPlane=CropSamples(maskImage,hardMask.Samples,hardCrop);maskPlane=croppedHardMaskPlane;}
                    int outputMaskWidth=selectedResourceCrops.TryGetValue(identity,out hardCrop)?hardCrop.Width:hardMask.Width;
                    int outputMaskHeight=selectedResourceCrops.TryGetValue(identity,out hardCrop)?hardCrop.Height:hardMask.Height;
                    int rowBytes=checked((int)(((long)outputMaskWidth+7)/8));long packedLength=checked((long)rowBytes*outputMaskHeight);
                    if(packedLength>Array.MaxLength)throw budget.Limit("MaxRewrittenBytes");
                    budget.Reserve(checked(64L+packedLength));budget.Work(checked((long)outputMaskWidth*outputMaskHeight+packedLength));
                    outputHardMaskSamples=new byte[(int)packedLength];
                    for(int row=0;row<outputMaskHeight;row++)for(int column=0;column<outputMaskWidth;column++)
                    {
                        budget.Work(1);byte sample=maskPlane[row*outputMaskWidth+column];
                        if(sample>1)throw budget.Unsupported("I64-image-profile");
                        outputHardMaskSamples[row*rowBytes+column/8]|=(byte)(sample<<(7-column%8));
                    }
                }
            }
            catch
            {
                if(croppedHardMaskPlane is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(croppedHardMaskPlane);
                if(outputHardMaskSamples is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(outputHardMaskSamples);
                if(!ReferenceEquals(outputSamples,sourceSamples))System.Security.Cryptography.CryptographicOperations.ZeroMemory(outputSamples);
                throw;
            }
            finally{if(croppedHardMaskPlane is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(croppedHardMaskPlane);}
            bool transferred=false;
            try
            {
                if(hardMask is not null)
                {
                    candidate.ReplaceImageWithHardMaskSamples(identity,newWidth,newHeight,image.Components,hardMask.Identity,outputSamples,
                        outputHardMaskSamples!,hardMask.DecodePairs);
                    budget.Reserve(160);hardMaskEdits.Add(identity,(hardMask,selectedHardMaskCells,
                        selectedHardMaskCells,newWidth,newHeight));
                }
                else if(intrinsicAlphaEdits.ContainsKey(identity))
                {
                    var alpha=units.Find(unit=>unit.Command.Image!.Identity==identity)?.Command.Image?.IntrinsicAlphaSamples
                        ??throw budget.Unsupported("I64-image-closure");
                    candidate.ReplaceImageWithIntrinsicAlphaSamples(identity,newWidth,newHeight,image.Components,image.Precision,
                        outputSamples,image.DecodeWasIgnored,outputIntrinsicAlphaSamples??alpha);
                }
                else if(soft is null)candidate.ReplaceImageSamples(identity,newWidth,newHeight,image.Components,image.Precision,outputSamples,image.DecodeWasIgnored);
                else candidate.ReplaceImageAndSoftMaskSamples(identity,newWidth,newHeight,image.Components,image.Precision,outputSamples,image.DecodeWasIgnored,
                    soft.Identity,maskWidth,maskHeight,outputMaskSamples!);
                transferred=true;
                if(soft is not null)
                {budget.Reserve(128);softMaskEdits.Add(identity,(soft,selectedMaskCells,rewrittenMaskCells));}
            }
            finally
            {
                if(!transferred&&!ReferenceEquals(outputSamples,sourceSamples))System.Security.Cryptography.CryptographicOperations.ZeroMemory(outputSamples);
                if(!transferred&&!ReferenceEquals(outputMaskSamples,soft?.Samples)&&outputMaskSamples is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(outputMaskSamples);
                if(!transferred&&outputHardMaskSamples is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(outputHardMaskSamples);
                if(!transferred&&outputIntrinsicAlphaSamples is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(outputIntrinsicAlphaSamples);
            }
        }
        var inlineEdits=new HashSet<Key>();
        foreach(var key in selectedInlineCellCounts.Keys){budget.Work(1);inlineEdits.Add(key);}
        foreach(var key in selectedInlineStencilCellCounts.Keys){budget.Work(1);inlineEdits.Add(key);}
        foreach(var key in selectedInlineCrops.Keys){budget.Work(1);inlineEdits.Add(key);}
        foreach(var key in inlineEdits)
        {
            budget.Work(1);var unit=units.Find(value=>Identity(value.Command)==key);
            var image=unit?.Command.Image;var samples=image?.Samples;
            if(unit is null||image is null||samples is null)throw budget.Unsupported("I64-image-closure");
            if(selectedInlineCellCounts.ContainsKey(key))
            {
                var cells=selectedInlineSamples[key];int bytesPerComponent=image.Precision<=8?1:2;
                for(int cell=0;cell<cells.Length;cell++){budget.Work(1);if(cells[cell])Blacken(samples,cell,image.Components,image.Precision,bytesPerComponent,image.BlackHighMask);}
                replacedInline.Add(key);
            }
            if(selectedInlineStencilCellCounts.ContainsKey(key))
            {
                if(!image.Stencil)throw budget.Unsupported("I64-image-closure");
                var cells=selectedInlineStencilCells[key];
                for(int cell=0;cell<cells.Length;cell++){budget.Work(1);if(cells[cell])EraseStencil(samples,cell,image);}
                stencilReplacedInline.Add(key);
            }
            int newWidth=image.Width,newHeight=image.Height;byte[] outputSamples=samples;
            if(selectedInlineCrops.TryGetValue(key,out var crop))
            {outputSamples=CropSamples(image,samples,crop);newWidth=crop.Width;newHeight=crop.Height;}
            try
            {
                var body=InlineBody(image with { Width=newWidth,Height=newHeight },outputSamples);
                inlineReplacementBodies.Add(key,body);
            }
            finally{if(!ReferenceEquals(outputSamples,samples))System.Security.Cryptography.CryptographicOperations.ZeroMemory(outputSamples);}
            if(image.Precision<8)System.Security.Cryptography.CryptographicOperations.ZeroMemory(samples);
            retiredPrograms.Add(new(unit.Command.SourceObject,unit.Command.Generation));
        }
        budget.Reserve(checked(64L+16L*retiredPrograms.Count));budget.Work(retiredPrograms.Count);programs=retiredPrograms.ToArray();
        sampleBodies.Clear();
        retiredPrograms.Clear(); prepared = true;
    }
    private void PrepareCrops()
    {
        foreach(var unit in units)
        {
            budget.Work(1);
            if(!unit.CropDirect||unit.Selected||unit.Command.Image!.Identity is { } retired&&removedImages.Contains(retired))continue;
            var image=unit.Command.Image!;
            if(image.Interpolate)throw budget.Unsupported("I64-image-interpolate");
            if(image.HardMaskIdentity is not null)
            {
                var hard=image.HardMask;
                if(hard is null||hard.Identity!=image.HardMaskIdentity||image.Components is not(1 or 3 or 4)||image.Precision!=8
                    ||image.DecodeWasIgnored||image.HasSoftMask||image.SoftMask is not null||image.HasIntrinsicAlpha
                    ||image.Stencil||hard.Interpolate||hard.Width!=image.Width||hard.Height!=image.Height
                    ||hard.Samples.LongLength!=checked((long)image.Width*image.Height)||hard.DecodePairs.Length!=2
                    ||!(hard.DecodePairs[0]==0&&hard.DecodePairs[1]==1||hard.DecodePairs[0]==1&&hard.DecodePairs[1]==0))
                    throw budget.Unsupported("I64-image-profile");
                if(image.DecodePairs is not { } parentDecode||parentDecode.Length!=2*image.Components)
                    throw budget.Unsupported("I64-image-profile");
                for(int component=0;component<image.Components;component++)
                {budget.Work(1);if(parentDecode[2*component]!=0||parentDecode[2*component+1]!=1)throw budget.Unsupported("I64-image-profile");}
            }
            else if(image.HardMask is not null)throw budget.Unsupported("I64-image-mask");
            if(image.DecodeWasIgnored&&!(image.HasIntrinsicAlpha&&(image.Components is 1 or 3)&&image.Precision==8
                &&image.IntrinsicAlphaSamples is not null))throw budget.Unsupported("I64-image-profile");
            if(image.Samples is null)throw budget.Unsupported("I64-image-profile");
            Crop? resolved=null;
            foreach(var region in cropRegions)
            {
                budget.Work(1);
                if(region.PageIndex!=unit.Command.PageIndex||!Touch(unit.Envelope,region.Bounds))continue;
                var crop=FindLargestCrop(unit.Command.Matrix,region.Bounds,image.Width,image.Height);
                if(resolved is { } previous&&previous!=crop)throw budget.Unsupported("I64-image-crop-conflict");
                resolved=crop;
            }
            if(resolved is not { } selected)continue;
            if(image.Identity is { } identity)
            {
                if(selectedResourceCrops.TryGetValue(identity,out var previous)&&previous!=selected)
                    throw budget.Unsupported("I64-image-crop-conflict");
                if(!selectedResourceCrops.ContainsKey(identity)){budget.Reserve(128);selectedResourceCrops.Add(identity,selected);}
            }
            else
            {
                var key=Identity(unit.Command);
                if(selectedInlineCrops.TryGetValue(key,out var previous)&&previous!=selected)
                    throw budget.Unsupported("I64-image-crop-conflict");
                if(!selectedInlineCrops.ContainsKey(key)){budget.Reserve(128);selectedInlineCrops.Add(key,selected);}
            }
        }
    }

    private Crop FindLargestCrop(PdfRenderMatrix matrix,PdfPageBox bounds,int width,int height)
    {
        long scratchBytes=checked(64L+4L*width+4L*((long)width+1));
        budget.Reserve(scratchBytes);
        int[]? heights=null;int[]? stack=null;
        try
        {
            heights=new int[width];stack=new int[checked(width+1)];
            Crop best=default;long bestArea=0;
            for(int row=0;row<height;row++)
            {
                for(int column=0;column<width;column++)
                {
                    budget.Work(1);
                    heights[column]=CellInside(matrix,bounds,column,row,width,height)?checked(heights[column]+1):0;
                }
                int count=0;
                for(int at=0;at<=width;at++)
                {
                    int current=at==width?0:heights[at];
                    while(count>0&&heights[stack[count-1]]>current)
                    {
                        budget.Work(1);int index=stack[--count];int rectangleHeight=heights[index];
                        int left=count==0?0:stack[count-1]+1;int right=at;
                        if(rectangleHeight==0||right<=left)continue;
                        int top=row+1-rectangleHeight,bottom=row+1;
                        long area=checked((long)(right-left)*rectangleHeight);
                        if(area<bestArea||area==bestArea&&Compare(top,left,bottom,right,best)>=0)continue;
                        var candidate=new Crop(left,top,right,bottom);
                        if(!RectangleInside(matrix,bounds,candidate,width,height))continue;
                        if(area>bestArea||bestArea==0||Compare(top,left,bottom,right,best)<0)
                        {best=candidate;bestArea=area;}
                    }
                    if(at<width)
                    {
                        budget.Work(1);
                        if(count==0||heights[stack[count-1]]<current)stack[count++]=at;
                    }
                }
            }
            if(bestArea==0)throw budget.Unsupported("I64-image-crop-empty");
            return best;
        }
        finally{if(heights is not null)Array.Clear(heights);if(stack is not null)Array.Clear(stack);budget.Release(scratchBytes);}

        static int Compare(int top,int left,int bottom,int right,Crop other)
        {
            int value=top.CompareTo(other.Top);if(value!=0)return value;
            value=left.CompareTo(other.Left);if(value!=0)return value;
            value=bottom.CompareTo(other.Bottom);return value!=0?value:right.CompareTo(other.Right);
        }
    }

    private bool CellInside(PdfRenderMatrix matrix,PdfPageBox bounds,int column,int row,int width,int height)
    {
        var x0=Ratio(column,width);var x1=Ratio(column+1,width);
        var yTop=Add(Scalar(1),Negate(Ratio(row,height)));
        var yBottom=Add(Scalar(1),Negate(Ratio(row+1,height)));
        return Inside(Transform(matrix,x0,yTop),bounds)&&Inside(Transform(matrix,x1,yTop),bounds)
            &&Inside(Transform(matrix,x0,yBottom),bounds)&&Inside(Transform(matrix,x1,yBottom),bounds);
    }
    private bool RectangleInside(PdfRenderMatrix matrix,PdfPageBox bounds,Crop crop,int width,int height)
    {
        var x0=Ratio(crop.Left,width);var x1=Ratio(crop.Right,width);
        var yTop=Add(Scalar(1),Negate(Ratio(crop.Top,height)));
        var yBottom=Add(Scalar(1),Negate(Ratio(crop.Bottom,height)));
        return Inside(Transform(matrix,x0,yTop),bounds)&&Inside(Transform(matrix,x1,yTop),bounds)
            &&Inside(Transform(matrix,x0,yBottom),bounds)&&Inside(Transform(matrix,x1,yBottom),bounds);
    }
    private Range Ratio(int numerator,int denominator)
    {
        double value=(double)numerator/denominator;
        if(!double.IsFinite(value))throw budget.Unsupported("I64-image-geometry");
        return Rounded(value,value);
    }
    private Point Transform(PdfRenderMatrix matrix,Range x,Range y)
    {
        var a=Scalar(matrix.A);var b=Scalar(matrix.B);var c=Scalar(matrix.C);var d=Scalar(matrix.D);
        var e=Scalar(matrix.E);var f=Scalar(matrix.F);
        return new(Add(Add(Multiply(a,x),Multiply(c,y)),e),Add(Add(Multiply(b,x),Multiply(d,y)),f));
    }
    private readonly record struct Point(Range X,Range Y);
    private static bool Inside(Point point,PdfPageBox bounds)
        =>point.X.Low>=bounds.Left&&point.X.High<=bounds.Right&&point.Y.Low>=bounds.Bottom&&point.Y.High<=bounds.Top;

    internal bool IsRemoved(PdfRedactionOperator command)
    { budget.Work(1); return command.Image is not null && removed.Contains(Identity(command)); }
    internal IReadOnlyList<PdfRedactionSourceIdentity> RetiredPrograms => programs;
    internal IReadOnlyList<PdfRedactionSourceIdentity> RetiredResources => resources;
    internal bool TryGetRemovedSoftMask(PdfRedactionSourceIdentity parent,out PdfRedactionSourceIdentity mask)
        =>softMaskRemovals.TryGetValue(parent,out mask);
    internal bool TryGetRemovedHardMask(PdfRedactionSourceIdentity parent,out PdfRedactionSourceIdentity mask)
        =>hardMaskRemovals.TryGetValue(parent,out mask);
    internal bool HasCropRequests => cropRegions.Length != 0;
    internal PdfRedactionImageRemovalReport Report(int usedDiagnostics=0)
    {
        int count = 0;
        foreach (var unit in units) { budget.Work(1); if (unit.Selected) count++; }
        if (count > budget.Limits.MaxDiagnostics-usedDiagnostics) throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(192L + 192L * count)); budget.Work(count);
        var facts = new PdfRedactionImageUnit[count]; int at = 0;
        foreach (var unit in units)
        {
            budget.Work(1); if (!unit.Selected) continue;
            var command = unit.Command; var image = command.Image!;
            facts[at++] = new(command.PageIndex, command.SourceObject, command.Generation, command.SourceOffset,
                image.Identity?.Object, image.Width, image.Height, unit.Envelope, !unit.Direct);
        }
        return new(imageRegions.Length, units.Count, count, removedImages.Count, Array.AsReadOnly(facts));
    }
    internal PdfRedactionImageCropReport CropReport(int usedDiagnostics=0)
    {
        int resourceCount=0,inlineCount=0,collateralUses=0,unitCount=0;
        long discarded=0;var pages=new HashSet<int>();
        foreach(var pair in selectedResourceCrops)
        {
            budget.Work(1);if(removedImages.Contains(pair.Key))continue;
            resourceCount++;
            var image=units.Find(unit=>unit.Command.Image!.Identity==pair.Key)?.Command.Image;
            if(image is null)throw budget.Unsupported("I64-image-closure");
            discarded=checked(discarded+(long)image.Width*image.Height-(long)pair.Value.Width*pair.Value.Height);
        }
        foreach(var pair in selectedInlineCrops)
        {
            budget.Work(1);inlineCount++;
            var image=units.Find(unit=>unit.Command.Image!.Identity is null&&Identity(unit.Command)==pair.Key)?.Command.Image;
            if(image is null)throw budget.Unsupported("I64-image-closure");
            discarded=checked(discarded+(long)image.Width*image.Height-(long)pair.Value.Width*pair.Value.Height);
        }
        foreach(var unit in units)
        {
            budget.Work(1);if(!unit.CropSelected)continue;unitCount++;
            if(!unit.CropDirect){collateralUses++;budget.Reserve(64);pages.Add(unit.Command.PageIndex);}
        }
        if(unitCount>budget.Limits.MaxDiagnostics-usedDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(256L+160L*unitCount+16L*pages.Count));budget.Work(unitCount+pages.Count);
        var facts=new PdfRedactionImageCropUnit[unitCount];int at=0;
        foreach(var unit in units)
        {
            budget.Work(1);if(!unit.CropSelected)continue;
            var image=unit.Command.Image!;
            Crop crop=image.Identity is { } identity?selectedResourceCrops[identity]:selectedInlineCrops[Identity(unit.Command)];
            facts[at++]=new(unit.Command.PageIndex,image.Identity?.Object,unit.Command.Generation,image.Width,image.Height,crop.Width,crop.Height,
                crop.Left,crop.Top,crop.Right,crop.Bottom,!unit.CropDirect);
        }
        return new(cropRegions.Length,resourceCount,inlineCount,discarded,collateralUses,
            Array.AsReadOnly(pages.Order().ToArray()),Array.AsReadOnly(facts));
    }
    internal PdfRedactionImageSoftMaskReport? SoftMaskReport(int usedDiagnostics=0)
    {
        if(softMaskEdits.Count==0)return null;
        if(softMaskEdits.Count>budget.Limits.MaxDiagnostics-usedDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(128L+192L*softMaskEdits.Count));budget.Work(softMaskEdits.Count);
        var facts=new PdfRedactionImageSoftMaskUnit[softMaskEdits.Count];int at=0;long rewritten=0;
        foreach(var pair in softMaskEdits)
        {
            budget.Work(1);var image=units.Find(unit=>unit.Command.Image!.Identity==pair.Key)?.Command.Image;
            if(image is null||image.SoftMask is not{ } mask)throw budget.Unsupported("I64-image-closure");
            int page=-1;
            foreach(var unit in units){budget.Work(1);if(unit.Command.Image!.Identity==pair.Key){page=unit.Command.PageIndex;break;}}
            if(page<0)throw budget.Unsupported("I64-image-closure");
            rewritten=checked(rewritten+pair.Value.RewrittenCells);
            facts[at++]=new(page,pair.Key.Object,pair.Key.Generation,mask.Identity.Object,mask.Identity.Generation,
                mask.Width,mask.Height,
                selectedResourceCrops.TryGetValue(pair.Key,out var crop)?crop.Width:mask.Width,
                selectedResourceCrops.TryGetValue(pair.Key,out crop)?crop.Height:mask.Height,
                pair.Value.SelectedCells,pair.Value.RewrittenCells);
        }
        return new(softMaskEdits.Count,rewritten,Array.AsReadOnly(facts));
    }
    internal PdfRedactionImageHardMaskReport? HardMaskReport(int usedDiagnostics=0)
    {
        if(hardMaskRemovals.Count==0)return null;
        if(hardMaskRemovals.Count>budget.Limits.MaxDiagnostics-usedDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(128L+192L*hardMaskRemovals.Count));budget.Work(hardMaskRemovals.Count);
        var facts=new PdfRedactionImageHardMaskUnit[hardMaskRemovals.Count];int at=0;var pages=new HashSet<int>();long uses=0;
        foreach(var pair in hardMaskRemovals)
        {
            budget.Work(1);var affectedPages=new HashSet<int>();long affectedUses=0;
            foreach(var unit in units)
            {
                budget.Work(1);
                if(unit.Command.Image!.Identity!=pair.Key)continue;
                affectedPages.Add(unit.Command.PageIndex);affectedUses=checked(affectedUses+1);
            }
            foreach(var page in affectedPages){budget.Work(1);pages.Add(page);}
            uses=checked(uses+affectedUses);
            facts[at++]=new(pair.Key.Object,pair.Key.Generation,pair.Value.Object,pair.Value.Generation,
                affectedPages.Count,affectedUses);
        }
        return new(hardMaskRemovals.Count,pages.Count,uses,Array.AsReadOnly(facts));
    }
    internal PdfRedactionImageHardMaskRewriteReport? HardMaskRewriteReport(int usedDiagnostics=0)
    {
        if(hardMaskEdits.Count==0)return null;
        if(hardMaskEdits.Count>budget.Limits.MaxDiagnostics-usedDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(128L+192L*hardMaskEdits.Count));budget.Work(hardMaskEdits.Count);
        var facts=new PdfRedactionImageHardMaskRewriteUnit[hardMaskEdits.Count];var pages=new HashSet<int>();int at=0;long uses=0,selected=0,opaque=0;
        foreach(var pair in hardMaskEdits)
        {
            budget.Work(1);var image=units.Find(unit=>unit.Command.Image!.Identity==pair.Key)?.Command.Image;
            if(image is null)throw budget.Unsupported("I64-image-closure");
            foreach(var unit in units)
            {
                budget.Work(1);
                if(unit.Command.Image!.Identity!=pair.Key||!(unit.SampleSelected||unit.CropSelected))continue;
                uses++;budget.Reserve(32);pages.Add(unit.Command.PageIndex);
            }
            facts[at++]=new(pair.Key.Object,pair.Key.Generation,pair.Value.Mask.Identity.Object,pair.Value.Mask.Identity.Generation,
                image.Components,image.Width,image.Height,pair.Value.Width,pair.Value.Height,pair.Value.SelectedCells,pair.Value.OpaqueSamples);
            selected=checked(selected+pair.Value.SelectedCells);opaque=checked(opaque+pair.Value.OpaqueSamples);
        }
        budget.Reserve(checked(64L+16L*pages.Count));budget.Work(pages.Count);
        return new(hardMaskEdits.Count,hardMaskEdits.Count,selected,opaque,pages.Count,uses,Array.AsReadOnly(facts));
    }
    internal PdfRedactionImageSoftMaskRemovalReport? SoftMaskRemovalReport(int usedDiagnostics=0)
    {
        if(softMaskRemovals.Count==0)return null;
        if(softMaskRemovals.Count>budget.Limits.MaxDiagnostics-usedDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(128L+192L*softMaskRemovals.Count));budget.Work(softMaskRemovals.Count);
        var facts=new PdfRedactionImageSoftMaskRemovalUnit[softMaskRemovals.Count];int at=0;var pages=new HashSet<int>();long uses=0;
        foreach(var pair in softMaskRemovals)
        {
            budget.Work(1);var affectedPages=new HashSet<int>();long affectedUses=0;
            foreach(var unit in units)
            {
                budget.Work(1);if(unit.Command.Image!.Identity!=pair.Key)continue;
                budget.Reserve(32);affectedPages.Add(unit.Command.PageIndex);affectedUses=checked(affectedUses+1);
            }
            foreach(var page in affectedPages){budget.Work(1);budget.Reserve(32);pages.Add(page);}
            uses=checked(uses+affectedUses);
            facts[at++]=new(pair.Key.Object,pair.Key.Generation,pair.Value.Object,pair.Value.Generation,
                affectedPages.Count,affectedUses);
        }
        if(facts.Length>budget.Limits.MaxDiagnostics-usedDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(128L+16L*pages.Count));budget.Work(softMaskRemovals.Count+pages.Count);
        return new(softMaskRemovals.Count,pages.Count,uses,Array.AsReadOnly(facts));
    }
    internal byte[]? InlineReplacement(PdfRedactionOperator command)
        =>command.Image?.Identity is null&&inlineReplacementBodies.TryGetValue(Identity(command),out var body)?body:null;
    internal bool DirectlyAffectsFormInvocation(PdfRedactionOperator command)
    {
        if (command.FormInvocation is not { } invocation) return false;
        foreach (var unit in units)
        {
            budget.Work(1);
            if (unit.Command.FormInvocation != invocation || Identity(unit.Command) != Identity(command)) continue;
            if (unit.Direct || unit.SampleDirect && unit.SampleSelected || unit.StencilDirect && unit.StencilSelected
                || unit.CropDirect && unit.CropSelected) return true;
        }
        return false;
    }
    internal bool AffectsFormResource(PdfRedactionOperator command)
    {
        if (command.FormInvocation is null) return false;
        foreach (var unit in units)
        {
            budget.Work(1);
            if (unit.Command.FormInvocation != command.FormInvocation || Identity(unit.Command) != Identity(command)) continue;
            if (unit.Selected || unit.SampleSelected || unit.StencilSelected || unit.CropSelected) return true;
        }
        return false;
    }
    internal PdfRedactionImageCropTransform? CropTransform(PdfRedactionOperator command)
    {
        if(command.Image is not { } image)return null;
        Crop crop;
        if(image.Identity is { } identity)
        {if(!selectedResourceCrops.TryGetValue(identity,out crop)||removedImages.Contains(identity))return null;}
        else if(!selectedInlineCrops.TryGetValue(Identity(command),out crop))return null;
        double width=image.Width,height=image.Height;
        return new((crop.Right-crop.Left)/width,0,0,(crop.Bottom-crop.Top)/height,
            crop.Left/width,(image.Height-crop.Bottom)/height);
    }
    internal PdfRedactionImageSampleReplacementReport SampleReport()
    {
        long selected=0,collateral=0;int uses=0;var pages=new HashSet<int>();var seen=new HashSet<PdfRedactionSourceIdentity>();var seenInline=new HashSet<Key>();
        foreach(var unit in units)
        {
            budget.Work(1);var image=unit.Command.Image!;
            if(!unit.SampleSelected)continue;
            if(image.Identity is { } identity&&replacedImages.Contains(identity))
            {
                uses++;
                if(seen.Add(identity))
                {
                    long cells=selectedCellCounts[identity];selected=checked(selected+cells);
                    bool hasCollateral=false;foreach(var other in units){budget.Work(1);if(other.SampleSelected&&other.Command.Image!.Identity==identity&&!other.SampleDirect){hasCollateral=true;pages.Add(other.Command.PageIndex);}}
                    if(hasCollateral)collateral=checked(collateral+cells);
                }
            }
            else if(image.Identity is null&&replacedInline.Contains(Identity(unit.Command)))
            {
                uses++;var key=Identity(unit.Command);
                if(seenInline.Add(key))
                {
                    long cells=selectedInlineCellCounts[key];selected=checked(selected+cells);
                    bool hasCollateral=false;foreach(var other in units){budget.Work(1);if(other.SampleSelected&&other.Command.Image!.Identity is null&&Identity(other.Command)==key&&!other.SampleDirect){hasCollateral=true;pages.Add(other.Command.PageIndex);}}
                    if(hasCollateral)collateral=checked(collateral+cells);
                }
            }
        }
        budget.Reserve(checked(128L+16L*pages.Count));budget.Work(uses+pages.Count);seen.Clear();seenInline.Clear();
        return new(sampleRegions.Length,replacedImages.Count,replacedInline.Count,selected,collateral,uses,Array.AsReadOnly(pages.Order().ToArray()));
    }
    internal PdfRedactionImageIntrinsicAlphaReport? IntrinsicAlphaReport(int usedDiagnostics=0)
    {
        if(intrinsicAlphaEdits.Count==0)return null;
        if(intrinsicAlphaEdits.Count>budget.Limits.MaxDiagnostics-usedDiagnostics)throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(128L+192L*intrinsicAlphaEdits.Count));budget.Work(intrinsicAlphaEdits.Count);
        var facts=new PdfRedactionImageIntrinsicAlphaUnit[intrinsicAlphaEdits.Count];var pages=new HashSet<int>();int at=0;long opaque=0,uses=0;
        foreach(var pair in intrinsicAlphaEdits)
        {
            budget.Work(1);var image=units.Find(unit=>unit.Command.Image!.Identity==pair.Key)?.Command.Image;
            if(image is null)throw budget.Unsupported("I64-image-closure");
            long selected=pair.Value.OpaqueSamples;opaque=checked(opaque+selected);int materializedMasks=1;
            foreach(var unit in units)
            {budget.Work(1);if(!(unit.SampleSelected||unit.CropSelected)||unit.Command.Image!.Identity!=pair.Key)continue;uses++;pages.Add(unit.Command.PageIndex);}
            facts[at++]=new(pair.Key.Object,pair.Key.Generation,pair.Value.Width,pair.Value.Height,materializedMasks,selected);
        }
        budget.Reserve(checked(64L+16L*pages.Count));budget.Work(pages.Count);
        return new(intrinsicAlphaEdits.Count,intrinsicAlphaEdits.Count,opaque,pages.Count,uses,Array.AsReadOnly(facts));
    }
    internal PdfRedactionImageStencilErasureReport StencilReport()
    {
        long erased=0,collateral=0;int collateralUses=0;var pages=new HashSet<int>();
        var seen=new HashSet<PdfRedactionSourceIdentity>();var seenInline=new HashSet<Key>();
        foreach(var unit in units)
        {
            budget.Work(1);var image=unit.Command.Image!;
            if(!unit.StencilSelected)continue;
            if(image.Identity is { } identity&&stencilReplacedImages.Contains(identity))
            {
                if(!unit.StencilDirect){collateralUses++;pages.Add(unit.Command.PageIndex);}
                if(seen.Add(identity))
                {
                    long cells=selectedStencilCellCounts[identity];erased=checked(erased+cells);
                    bool hasCollateral=false;foreach(var other in units){budget.Work(1);if(other.StencilSelected&&other.Command.Image!.Identity==identity&&!other.StencilDirect)hasCollateral=true;}
                    if(hasCollateral)collateral=checked(collateral+cells);
                }
            }
            else if(image.Identity is null&&stencilReplacedInline.Contains(Identity(unit.Command)))
            {
                if(!unit.StencilDirect){collateralUses++;pages.Add(unit.Command.PageIndex);}
                var key=Identity(unit.Command);
                if(seenInline.Add(key))
                {
                    long cells=selectedInlineStencilCellCounts[key];erased=checked(erased+cells);
                    bool hasCollateral=false;foreach(var other in units){budget.Work(1);if(other.StencilSelected&&other.Command.Image!.Identity is null&&Identity(other.Command)==key&&!other.StencilDirect)hasCollateral=true;}
                    if(hasCollateral)collateral=checked(collateral+cells);
                }
            }
        }
        budget.Reserve(checked(128L+16L*pages.Count));budget.Work(collateralUses+pages.Count);seen.Clear();seenInline.Clear();
        return new(stencilRegions.Length,stencilReplacedImages.Count,stencilReplacedInline.Count,erased,collateral,collateralUses,Array.AsReadOnly(pages.Order().ToArray()));
    }
    private static Key Identity(PdfRedactionOperator command) => new(command.SourceObject, command.Generation, command.SourceOffset);
    private static bool SameImage(PdfRedactionOperator a, PdfRedactionOperator b)
        => a.Image!.Identity is { } image ? b.Image!.Identity == image : b.Image!.Identity is null && Identity(a) == Identity(b);
    private PdfException SharedImageFailure(PdfRedactionOperator command)
        => budget.Unsupported(command.FormInvocation is null ? "I63-shared-content"
            : command.FormInvocation.IsTransparencyGroup ? "I64-image-group-shared" : "I64-image-form-shared");
    private static bool Touch(PdfPageBox a, PdfPageBox b)
        => a.Left <= b.Right && b.Left <= a.Right && a.Bottom <= b.Top && b.Bottom <= a.Top;

    private readonly record struct Range(double Low, double High);
    private PdfPageBox Envelope(PdfRenderMatrix matrix)
    {
        var a = Scalar(matrix.A); var b = Scalar(matrix.B); var c = Scalar(matrix.C); var d = Scalar(matrix.D);
        var e = Scalar(matrix.E); var f = Scalar(matrix.F);
        var determinant = Add(Multiply(a, d), Negate(Multiply(b, c)));
        if (determinant.Low <= 0 && determinant.High >= 0) throw budget.Unsupported("I64-image-geometry");
        // Each complete transformed unit-square axis is a linear interval;
        // its exact extrema are contained by these outward-rounded sums.
        var x = Add(Add(Multiply(a, new(0, 1)), Multiply(c, new(0, 1))), e);
        var y = Add(Add(Multiply(b, new(0, 1)), Multiply(d, new(0, 1))), f);
        budget.Reserve(64);
        try { return new(x.Low, y.Low, x.High, y.High); }
        catch { budget.Release(64); throw; }
    }
    private Range Scalar(double value)
    { if (!double.IsFinite(value)) throw budget.Unsupported("I64-image-geometry"); return new(value, value); }
    private Range Rounded(double low, double high)
    {
        low = Math.BitDecrement(low); high = Math.BitIncrement(high);
        if (!double.IsFinite(low) || !double.IsFinite(high)) throw budget.Unsupported("I64-image-geometry");
        return new(low, high);
    }
    private Range Add(Range a, Range b) => Rounded(a.Low + b.Low, a.High + b.High);
    private static Range Negate(Range value) => new(-value.High, -value.Low);
    private Range Multiply(Range a, Range b)
    {
        double aa = a.Low * b.Low, ab = a.Low * b.High, ba = a.High * b.Low, bb = a.High * b.High;
        return Rounded(Math.Min(Math.Min(aa, ab), Math.Min(ba, bb)), Math.Max(Math.Max(aa, ab), Math.Max(ba, bb)));
    }
    private Range Divide(Range numerator,Range denominator)
    {
        if(denominator.Low<=0&&denominator.High>=0)throw budget.Unsupported("I64-image-geometry");
        var reciprocal=Rounded(1d/denominator.High,1d/denominator.Low);
        return Multiply(numerator,reciprocal);
    }
    private void SelectCells(PdfRenderMatrix matrix,PdfPageBox bounds,int width,int height,bool interpolate,bool[] selected)
    {
        var a=Scalar(matrix.A);var b=Scalar(matrix.B);var c=Scalar(matrix.C);var d=Scalar(matrix.D);
        var e=Scalar(matrix.E);var f=Scalar(matrix.F);
        var determinant=Add(Multiply(a,d),Negate(Multiply(b,c)));
        if(determinant.Low<=0&&determinant.High>=0)throw budget.Unsupported("I64-image-geometry");
        var x=new Range(bounds.Left,bounds.Right);var y=new Range(bounds.Bottom,bounds.Top);
        var dx=Add(x,Negate(e));var dy=Add(y,Negate(f));
        var u=Divide(Add(Multiply(d,dx),Negate(Multiply(c,dy))),determinant);
        var v=Divide(Add(Negate(Multiply(b,dx)),Multiply(a,dy)),determinant);
        double uLow=Math.Max(0,u.Low),uHigh=Math.Min(1,u.High),vLow=Math.Max(0,v.Low),vHigh=Math.Min(1,v.High);
        if(uLow>uHigh||vLow>vHigh)return;
        var top=Add(Scalar(1),Negate(new(vLow,vHigh)));
        int left=CellStart(uLow,width),right=CellEnd(uHigh,width);
        int firstRow=CellStart(top.Low,height),lastRow=CellEnd(top.High,height);
        if(interpolate){left=Math.Max(0,left-1);right=Math.Min(width-1,right+1);firstRow=Math.Max(0,firstRow-1);lastRow=Math.Min(height-1,lastRow+1);}
        if(left>right||firstRow>lastRow)return;
        for(int row=firstRow;row<=lastRow;row++)
            for(int column=left;column<=right;column++)
            {budget.Work(1);selected[checked(row*width+column)]=true;}
    }
    private static int CellStart(double low,int extent)
        =>Math.Clamp(checked((int)Math.Floor(low*extent)-1),0,extent-1);
    private static int CellEnd(double high,int extent)
        =>Math.Clamp(checked((int)Math.Floor(high*extent)),0,extent-1);
    private void Blacken(byte[] samples,int cell,int components,int precision,int bytesPerComponent,int blackHighMask)
    {
        int offset=checked(cell*components*bytesPerComponent);int length=checked(components*bytesPerComponent);
        budget.Work(length);Array.Clear(samples,offset,length);
        for(int component=0;component<components;component++)
        {
            budget.Work(1);bool encodedHigh=((blackHighMask>>component)&1)!=0;
            if(encodedHigh)
            {
                if(bytesPerComponent==1)samples[offset+component]=(byte)((1<<precision)-1);
                else samples.AsSpan(checked(offset+component*bytesPerComponent),bytesPerComponent).Fill(byte.MaxValue);
            }
        }
    }
    private void EraseStencil(byte[] samples,int cell,PdfRedactionImage image)
    {
        var decode=image.DecodePairs;
        if(!image.Stencil||image.Components!=1||image.Precision!=1||decode is null||decode.Length!=2
            ||!((decode[0]==0&&decode[1]==1)||(decode[0]==1&&decode[1]==0))||cell<0||cell>=samples.Length)
            throw budget.Unsupported("I64-image-mask");
        budget.Work(1);samples[cell]=(byte)(decode[0]==0?1:0);
    }
    private byte[] CropSamples(PdfRedactionImage image,byte[] samples,Crop crop)
    {
        if(crop.Left<0||crop.Top<0||crop.Right>image.Width||crop.Bottom>image.Height||crop.Width<=0||crop.Height<=0)
            throw budget.Unsupported("I64-image-crop");
        int bytesPerComponent=image.Precision<=8?1:2;
        long sourceLength=checked((long)image.Width*image.Height*image.Components*bytesPerComponent);
        long length=checked((long)crop.Width*crop.Height*image.Components*bytesPerComponent);
        if(samples.LongLength!=sourceLength||length>Array.MaxLength)
            throw budget.Limit("MaxRewrittenBytes");
        long reservation=checked(64L+length);budget.Reserve(reservation);
        byte[]? result=null;
        try
        {
            result=new byte[(int)length];budget.Work(length);
            int pixelBytes=checked(image.Components*bytesPerComponent);
            int copyBytes=checked(crop.Width*pixelBytes);int sourceStride=checked(image.Width*pixelBytes);
            for(int row=0;row<crop.Height;row++)
            {
                budget.Work(copyBytes);
                int sourceAt=checked((crop.Top+row)*sourceStride+crop.Left*pixelBytes);
                int targetAt=checked(row*copyBytes);
                samples.AsSpan(sourceAt,copyBytes).CopyTo(result.AsSpan(targetAt,copyBytes));
            }
            return result;
        }
        catch
        {
            if(result is not null)System.Security.Cryptography.CryptographicOperations.ZeroMemory(result);
            budget.Release(reservation);throw;
        }
    }
    private byte[] InlineBody(PdfRedactionImage image,byte[] samples)
    {
        byte[] payload=PackImageSamples(image,samples);
        try
        {
        string color=image.Stencil?"":image.Components switch{1=>" /CS /G",3=>" /CS /RGB",4=>" /CS /CMYK",_=>throw budget.Unsupported("I64-image-color")};
        string stencil=image.Stencil?" /IM true":"";
        string mask=ColorKeyArray(image);
        string decode=DecodeArray(image);
        string header=System.FormattableString.Invariant($"BI /W {image.Width} /H {image.Height} /BPC {image.Precision}{color}{stencil}")
            +mask+decode
            +" /F /AHx"+(image.Interpolate?" /I true":"")+" ID\n";
        // Hex framing prevents a retained sample sequence from being mistaken
        // for the inline-image EI terminator by a later PDF reader.
        long length=checked((long)header.Length+2L*payload.Length+5);
        if(length>budget.Limits.MaxRewrittenBytes)throw budget.Limit("MaxRewrittenBytes");
        if(length>Array.MaxLength)throw budget.Limit("MaxRewrittenBytes");
        budget.Reserve(checked(64L+length));budget.Work(checked(2L*length));var body=new byte[(int)length];
        int headerLength=System.Text.Encoding.ASCII.GetBytes(header.AsSpan(),body.AsSpan());
        const string hex="0123456789ABCDEF";int tail=headerLength;
        foreach(byte sample in payload){body[tail++]=(byte)hex[sample>>4];body[tail++]=(byte)hex[sample&15];}
        body[tail++]=(byte)'>';
        body[tail++]=(byte)'\n';body[tail++]=(byte)'E';body[tail++]=(byte)'I';body[tail]=(byte)'\n';
        return body;
        }
        finally{if(!ReferenceEquals(payload,samples))System.Security.Cryptography.CryptographicOperations.ZeroMemory(payload);}

        byte[] PackImageSamples(PdfRedactionImage source,byte[] expanded)
        {
            if(source.Precision>=8)return expanded;
            int rowSamples=checked(source.Width*source.Components);long expandedLength=checked((long)rowSamples*source.Height);
            int rowBytes=checked((rowSamples*source.Precision+7)/8);long packedLength=checked((long)rowBytes*source.Height);
            if(expandedLength!=expanded.LongLength||packedLength>Array.MaxLength||packedLength>budget.Limits.MaxRewrittenBytes)
                throw budget.Limit("MaxRewrittenBytes");
            budget.Reserve(checked(64L+packedLength));budget.Work(checked(expandedLength+packedLength));
            var packed=new byte[(int)packedLength];int maximum=(1<<source.Precision)-1,perByte=8/source.Precision,at=0;
            try
            {
                for(int y=0;y<source.Height;y++)
                    for(int sample=0;sample<rowSamples;sample++,at++)
                    {
                        byte value=expanded[at];if(value>maximum)throw budget.Unsupported("I64-image-profile");
                        packed[checked(y*rowBytes+sample/perByte)]|=(byte)(value<<(8-source.Precision-(sample%perByte)*source.Precision));
                    }
                return packed;
            }
            catch{System.Security.Cryptography.CryptographicOperations.ZeroMemory(packed);throw;}
        }

        string DecodeArray(PdfRedactionImage source)
        {
            var pairs=source.DecodePairs;
            if(pairs is null||pairs.Length!=2*source.Components)throw budget.Unsupported("I64-image-profile");
            bool defaults=true;
            for(int i=0;i<source.Components;i++)
            {budget.Work(1);if(pairs[2*i]!=0||pairs[2*i+1]!=1)defaults=false;}
            if(defaults)return "";
            budget.Reserve(128);budget.Work(pairs.Length);
            var text=new System.Text.StringBuilder(32);text.Append(" /D [");
            for(int i=0;i<pairs.Length;i++)
            {
                if(i!=0)text.Append(' ');
                PdfDocumentBuilder.EmitRedactionNumber(pairs[i],part=>text.Append(part),budget.Work);
            }
            text.Append(']');return text.ToString();
        }

        string ColorKeyArray(PdfRedactionImage source)
        {
            var values=source.InlineColorKey;
            if(values is null)return "";
            if(source.Stencil||values.Length!=2*source.Components)throw budget.Unsupported("I64-image-mask");
            budget.Reserve(checked(128L+8L*values.Length));budget.Work(values.Length);
            var text=new System.Text.StringBuilder(32);text.Append(" /Mask [");
            for(int i=0;i<values.Length;i++){if(i!=0)text.Append(' ');text.Append(values[i].ToString(System.Globalization.CultureInfo.InvariantCulture));}
            text.Append(']');return text.ToString();
        }

    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        // Payload/name cleanup is prepaid by the acquisition owner. Shared
        // command retirement may also clear them; neither path refunds twice.
        foreach (var unit in units)
        { Array.Clear(unit.Command.Image!.ResourceName); Array.Clear(unit.Command.Image.InlineBody);if(unit.Command.Image.InlineColorKey is { } key)Array.Clear(key); }
        foreach(var samples in sampleOwners)System.Security.Cryptography.CryptographicOperations.ZeroMemory(samples);
        sampleOwners.Clear();sampleCopies.Clear();
        foreach(var decode in decodeOwners)Array.Clear(decode);
        decodeOwners.Clear();decodeCopies.Clear();
        foreach(var body in inlineReplacementBodies.Values)System.Security.Cryptography.CryptographicOperations.ZeroMemory(body);
        inlineReplacementBodies.Clear();replacedInline.Clear();
        foreach(var cells in selectedSamples.Values)Array.Clear(cells);
        selectedSamples.Clear();selectedCellCounts.Clear();
        foreach(var cells in selectedInlineSamples.Values)Array.Clear(cells);
        selectedInlineSamples.Clear();selectedInlineCellCounts.Clear();
        foreach(var cells in selectedStencilCells.Values)Array.Clear(cells);
        selectedStencilCells.Clear();selectedStencilCellCounts.Clear();
        foreach(var cells in selectedInlineStencilCells.Values)Array.Clear(cells);
        selectedInlineStencilCells.Clear();selectedInlineStencilCellCounts.Clear();
        selectedResourceCrops.Clear();selectedInlineCrops.Clear();
        softMaskEdits.Clear();
        intrinsicAlphaEdits.Clear();
        hardMaskRemovals.Clear();
        units.Clear(); removed.Clear(); removedImages.Clear(); replacedImages.Clear();stencilReplacedImages.Clear();stencilReplacedInline.Clear();softMaskRemovals.Clear();programs = resources = [];
        budget.Release(512);
    }
}
