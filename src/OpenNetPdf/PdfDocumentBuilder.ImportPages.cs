using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private long pageInventoryStorage;
    private CopiedPdfBatch? copiedBatches, lastCopiedBatch;
    private int copiedObjectCount, copiedFontCount, copiedImageCount;
    private ImportOperationBudget? importOperation;

    /// <summary>Atomically appends independently owned copies of selected supported pages.</summary>
    /// <remarks>Geometry, ordered vector/text streams and admitted embedded TrueType font
    /// resources, selected Type1/OpenType CFF resources and admitted JPEG/PNG image families are preserved. Selection order
    /// and duplicate indexes are preserved; copied streams keep their encoding. Each call
    /// shares fixed work, decoded-byte, pixel, live-storage, scratch and deadline ceilings
    /// across the two owners in addition to their configured limits.</remarks>
    public void ImportPages(PdfDocument source, IReadOnlyList<int> pageIndexes,
        PdfImportOptions? options = null, CancellationToken cancellationToken = default)
        => ImportPagesEntry(source, pageIndexes, options, cancellationToken, asynchronous: false).GetAwaiter().GetResult();

    /// <summary>Asynchronously appends independently owned copies of selected supported pages.</summary>
    /// <remarks>Awaits source reads and decoder cleanup while both owners remain guarded.
    /// Selection, resource admission, shared operation ceilings and atomic publication
    /// match ImportPages.</remarks>
    public Task ImportPagesAsync(PdfDocument source, IReadOnlyList<int> pageIndexes,
        PdfImportOptions? options = null, CancellationToken cancellationToken = default)
        => ImportPagesEntry(source, pageIndexes, options, cancellationToken, asynchronous: true).AsTask();

    private ValueTask ImportPagesEntry(PdfDocument source, IReadOnlyList<int> pageIndexes,
        PdfImportOptions? options, CancellationToken cancellationToken, bool asynchronous)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(pageIndexes);
        var limits = CopyImportOptions(options ?? new());
        var count = pageIndexes.Count;
        if (count < 0) throw new ArgumentOutOfRangeException(nameof(pageIndexes));
        source.EnterImport();
        return ImportPagesCoreAsync(source, pageIndexes, limits, count, cancellationToken, asynchronous);
    }

    // The synchronous branch never reaches an await; both paths use the same staged commit.
    private async ValueTask ImportPagesCoreAsync(PdfDocument source, IReadOnlyList<int> pageIndexes,
        PdfImportOptions limits, int count, CancellationToken cancellationToken, bool asynchronous, NavigationImportRequest? navigationRequest = null)
    {
        var operation = navigationRequest is null ? asynchronous ? "ImportPagesAsync" : "ImportPages"
            : asynchronous ? "ImportPagesWithNavigationAsync" : "ImportPagesWithNavigation";
        var destinationHeld = false;
        var published = false;
        long reserved = 0;
        int[]? selection = null;
        Page[]? staged = null;
        Page[]? candidate = null;
        CopiedPdfBatch? batch = null;
        NavigationImportPlan? pendingNavigation = null;
        FormLifecycle? pendingForm=null;
        StructureImportPlan? pendingStructure = null;
        (Page Page, AnnotationSlot[] Slots)[] pendingAnnotations = [];
        OptionalImportPlan? pendingOptional = null;
        OutputIntentDefinition? pendingOutputIntents = null, pendingOutputIntentTail = null;
        long outputIntentStorage = 0;
        (long Object, int Generation)[]? identities = null;
        CopiedPdfValue[]? resources = null, contents = null;
        int[]? graphicsDepths = null, contentCommands = null, patternDepths = null;
        var stagedImages = 0;
        long copiedRetention = 0, copiedPayload = 0;
        var started = Stopwatch.GetTimestamp();
        long work = 0;
        var deadline = limits.Deadline < this.options.Deadline ? limits.Deadline : this.options.Deadline;
        if (source.ImportDeadline < deadline) deadline = source.ImportDeadline;
        if (deadline > TimeSpan.FromSeconds(30)) deadline = TimeSpan.FromSeconds(30);
        ImportOperationBudget? aggregate = null;
        try
        {
            EnterOperation(operation, AuthorizationAccess.ImportPages); destinationHeld = true;
            Check();
            ThrowIfDisposed();
            source.PreflightImportEntry(cancellationToken, started, deadline, operation, liveStorage, PreflightOwnerStorage);
            aggregate = new(operation, cancellationToken, started, deadline, PreflightOwnerStorage);
            source.AttachImportBudget(aggregate, liveStorage, MirrorWork);
            importOperation = aggregate;
            if (limits.OutputIntents == PdfOutputIntentImportMode.PreserveCompatible && outputIntents is not null)
            {
                Reserve(256);
                limits.OutputIntentComparison = incoming =>
                {
                    Check();
                    if (!SameOutputIntentList(incoming, Observe))
                        throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-016");
                };
            }
            Reserve(512 + 256); // Shared context, callbacks and immutable destination codec ceilings.
            Charge(32); source.SetImportImageLimits(ImageCodecLimits.From(this.options));
            Charge(13); source.SetImportColorLimits(ColorResourceLimits.From(this.options));
            Reserve(128); Charge(6); source.SetImportOptionalContentLimits(OptionalContentResourceLimits.From(this.options));
            Reserve(512); Charge(18);
            navigationOperationLimits = source.EffectiveImportNavigationLimits(NavigationResourceLimits.From(this.options));
            source.SetImportNavigationLimits(navigationOperationLimits);
            source.SetFormImportLimits(FormResourceLimits.From(this.options));
            source.SetImportStructureLimits(StructureResourceLimits.From(this.options));
            Reserve(256);Charge(64);limits.FormResourcePrefix="FI"+checked(formImportSerial+1).ToString(System.Globalization.CultureInfo.InvariantCulture)+"_";
            if(limits.FormFieldNamePrefix.Length>this.options.MaxFormTextBytes)throw ImportLimit("MaxFormTextBytes");
            for(int i=0;i<limits.FormFieldNamePrefix.Length;i++)
            {
                Charge(1);char ch=limits.FormFieldNamePrefix[i];
                if(ch=='.'||char.IsControl(ch)||char.IsLowSurrogate(ch))throw new ArgumentException("A single form partial-name prefix is required.","options");
                if(char.IsHighSurrogate(ch)){Charge(1);if(++i>=limits.FormFieldNamePrefix.Length||!char.IsLowSurrogate(limits.FormFieldNamePrefix[i]))throw new ArgumentException("Invalid Unicode form prefix.","options");}
            }
            source.CheckImportSource(cancellationToken, deadline, operation);
            Check(); Charge(1);
            if (asynchronous) Reserve(2048); // Live transaction continuation and callbacks.
            if (navigationRequest is not null) ValidateNavigationPrefix(navigationRequest.Options.DestinationNamePrefix, Observe, operation);
            if (count > limits.MaxPagesPerImport) throw ImportLimit("MaxPagesPerImport");
            if (count > Array.MaxLength) throw ImportLimit("MaxPagesPerImport");
            Reserve(256); // Copied option values and bounded callback/transaction headers.
            Reserve(ImportArrayStorage(count, 4));
            Charge(count);
            selection = new int[count];
            for (var i = 0; i < count; i++) { Check(); Charge(1); selection[i] = pageIndexes[i]; }
            if (count == 0)
            {
                Check();
                if (navigationRequest is not null) { Reserve(256); navigationRequest.Report = new([], [], []); }
                return;
            }
            var pendingAuthorization = StageImportAuthorization(source.ImportAuthorizationInfo, Reserve);
            var authorizationChanged = !ReferenceEquals(pendingAuthorization, retainedAuthorization);
            var nextCount = (long)pageCount + count;
            if (nextCount > this.options.MaxPages || nextCount > Array.MaxLength)
                throw ImportLimit("MaxPages");
            var objectCount = checked(2L + nextCount + (documentInfo is null ? 0 : 1)
                + contentPageCount + usedFontObjectCount + usedImageObjectCount + copiedObjectCount + ScaleObjectCount);
            if (objectCount > this.options.MaxIndirectObjects) throw ImportLimit("MaxIndirectObjects");
            var stagedStorage = ImportArrayStorage(count, 8);
            Reserve(stagedStorage); Charge(count); staged = new Page[count];
            Reserve(ImportArrayStorage(count, 8) * 2); Charge(count * 2L);
            resources = new CopiedPdfValue[count]; contents = new CopiedPdfValue[count];
            Reserve(ImportArrayStorage(count, 4)); Charge(count); graphicsDepths = new int[count];
            Reserve(ImportArrayStorage(count, 4)); Charge(count); patternDepths = new int[count];
            Reserve(ImportArrayStorage(count, 4)); Charge(count); contentCommands = new int[count];
            var identityCount = 0;
            long identityStorage = 0;
            batch = asynchronous
                ? await source.ProjectPageImportAsync(selection, limits, deadline, cancellationToken, Stage,
                    AdmitIdentity, Check, Observe, Retain, ReleaseRetention, Reserve, Release, Payload,
                    DecodedImage, ImageAdded, PageDepth, TransparencyBounds).ConfigureAwait(false)
                : source.ProjectPageImport(selection, limits, deadline, cancellationToken, Stage,
                    AdmitIdentity, Check, Observe, Retain, ReleaseRetention, Reserve, Release, Payload,
                    DecodedImage, ImageAdded, PageDepth, TransparencyBounds);
            var optionalLimits = source.EffectiveImportOptionalContentLimits(OptionalContentResourceLimits.From(this.options));
            NormalizeImportedInlineOptionalContent(batch, limits, optionalLimits, optionalContentNodes, optionalContentTextBytes,
                selection, staged, resources, contents,
                Observe, Retain, ReleaseRetention, Payload, Reserve, Release, Check, cancellationToken, operation);
            var structureOccurrences=batch.Structure is { } structureObjects?CloneStructureObjectOccurrences(batch,structureObjects,selection,resources,contents,limits.MaxClosureObjects,Retain,Observe,operation):null;
            if(limits.Structure==PdfStructureImportMode.ProjectSelectedPages&&batch.Structure is { } projectionSource)
                PruneImportedStructureProjectionResources(batch,projectionSource,selection,resources,contents,structureOccurrences,Retain,Reserve,Release,Observe,operation);
            RequireCapacity(this.options.MaxImages,(long)images.Length+copiedImageCount+batch.BaseImageCount,"MaxImages",operation);
            ValidateCopiedGraph(batch, limits, Observe, Reserve, Release);
            Reserve(128);
            pendingOptional = StageOptionalContentImport(batch,
                source.EffectiveImportOptionalContentLimits(OptionalContentResourceLimits.From(this.options)),
                Reserve, Release, Observe, Check, operation);
            (pendingOutputIntents, pendingOutputIntentTail, outputIntentStorage) = StageOutputIntents(batch, Reserve, ReleaseRetention, Observe, operation);
            if (batch.Navigation is not null || navigationRequest is not null)
            {
                Reserve(512);
                var navigation = batch.Navigation ?? new PdfNavigation([], [], [], [], []);
                pendingNavigation = StageNavigationImport(navigation, selection, staged, navigationRequest?.Options, Observe, Reserve, Release, operation);
                BindImportedNavigationLinks(pendingNavigation, batch, Observe);
                BindStructureNavigationOccurrences(pendingNavigation,staged,selection,structureOccurrences,Retain,Observe,operation);
                if (pendingOptional is not null) BindImportedOptionalNavigation(pendingNavigation, pendingOptional, batch, optionalLimits, Reserve, Observe, operation);
                if (HasActiveAuthoredOptionalContent || pendingOptional is not null)
                    RequireNoInertOptionalNavigation(pendingNavigation.Links, Observe, staged);
                navigation = null!;
                ReleaseImportedNavigationProjection(batch, ReleaseRetention, Observe);
                Release(512);
            }
            AdmitCopiedTransparency(batch, staged!, count, Observe, Reserve, Release, operation);
            AdmitCopiedPatterns(batch, resources!, Observe, Reserve, Release, operation);
            AdmitCopiedColors(batch, resources!, Observe, Reserve, Release, operation);
            var nextObjects = checked(copiedObjectCount + batch.Objects.Length);
            RequireCapacity(this.options.MaxIndirectObjects,
                checked(objectCount + batch.Objects.Length + OptionalImportAdditionalObjects(pendingOptional, Observe)),
                "MaxIndirectObjects", operation);
            if (batch.Objects.Length > this.options.MaxIndirectObjects - objectCount)
                throw ImportLimit("MaxIndirectObjects");
            if (batch.Fonts.Length > this.options.MaxFonts - fonts.Length - copiedFontCount)
                throw ImportLimit("MaxFonts");
            foreach (var font in batch.Fonts)
            {
                Check();
                var admission = ValidateImportedFont(font.Font, limits, cancellationToken, started,
                    deadline, ref work, Observe, operation, font.LegacyExplicitProfile);
                if (font.MaximumShownCode >= 0) admission.ValidateCode(font.MaximumShownCode, operation);
            }
            foreach (var obj in batch.Objects)
            {
                Check(); Charge(1);
                if (obj.DecodedValidation is not null)
                {
                    var validationLength = obj.DecodedValidation.Length;
                    if (source.ImportAuthorizationInfo.IsEncrypted)
                        System.Security.Cryptography.CryptographicOperations.ZeroMemory(obj.DecodedValidation);
                    obj.DecodedValidation = null;
                    if (validationLength != 0) ReleaseRetention(ImportArrayStorage(validationLength, 1));
                }
                if (obj.Stream is { } bytes && bytes.LongLength > this.options.MaxContentBytesPerStream)
                    throw ImportLimit("MaxContentBytesPerStream");
            }
            MakeCopiedFontNamesUnique(batch, Observe, Retain, Payload);
            for (var i = 0; i < count; i++)
            {
                Check(); Retain(128); Charge(1);
                var colorMask = 0; bool inertOptionalContent = false;
                foreach (var fact in batch.ImportColorDevices) { Charge(1); if (fact.Page == selection[i]) { colorMask = fact.Mask; inertOptionalContent = fact.InertOptionalContent; break; } }
                var copied = new CopiedPdfPage(batch, resources[i], contents[i], graphicsDepths[i], contentCommands[i], patternDepths[i], colorMask, inertOptionalContent);
                staged[i].Copied = copied;
                if(batch.Structure is { } useSource)
                {
                    int occurrence=0;for(int j=0;j<i;j++){Observe(1);if(selection[j]==selection[i])occurrence++;}
                    copied.StructureResourceUses=CaptureImportedStructureResourceUses(useSource,batch,selection[i],occurrence,structureOccurrences,Retain,Observe,operation);
                }
                if ((HasActiveAuthoredOptionalContent || pendingOptional is not null) && inertOptionalContent)
                    throw new InvalidOperationException("Import would activate retained formerly inert optional content.");
            }
            var colorFactsLength = batch.ImportColorDevices.Length; batch.ImportColorDevices = [];
            if (batch.Patterns != 0) RequireStructurePatternAddition(Observe, operation);
            if (colorFactsLength != 0) ReleaseRetention(ImportArrayStorage(colorFactsLength, 16));
            ReleaseOptionalImportProjection(batch, ReleaseRetention);
            Check();
            var nextStorage = ImportArrayStorage((int)nextCount, 8);
            Reserve(nextStorage); Charge(nextCount);
            candidate = new Page[(int)nextCount];
            for (var i = 0; i < pageCount; i++) { Check(); Charge(1); candidate[i] = pages[i]; }
            for (var i = 0; i < count; i++)
            {
                Check(); Charge(1);
                candidate[pageCount + i] = staged[i] ?? throw new InvalidOperationException("Missing imported page projection.");
            }
            Check();
            if(batch.FormRoot is not null)
            {
                int previousCount=formLifecycle?.Parts.Length??0;Retain(256L+8L*(previousCount+1));var parts=new OwnedFormPart[previousCount+1];
                for(int i=0;i<previousCount;i++){Charge(1);parts[i]=formLifecycle!.Parts[i];}
                parts[^1]=BindFormPart(batch,candidate,pageCount,Retain,Observe,pendingOptional?.Definitions);
                pendingForm=StageFormLifecycle(parts,candidate,Retain,Observe,operation);
            }
            pendingAnnotations = BindImportedAnnotations(batch,candidate,pageCount,pendingNavigation?.Links??navigationLinks,Retain,Observe,operation,HasActiveAuthoredOptionalContent||pendingOptional is not null,pendingOptional?.Definitions);
            if(batch.Structure is { } structureSource)
            {
                pendingStructure=StageStructureImport(structureSource,selection,staged,StructureResourceLimits.From(this.options),pageCount,Reserve,Observe,Check,operation,
                    (item,occurrence)=>ResolveImportedStructureObject(item,occurrence,structureSource,selection,staged,pendingAnnotations,Reserve,Observe,operation),
                    (item,occurrence)=>ResolveImportedStructureStream(item,occurrence,structureSource,selection,staged,pendingAnnotations,Reserve,Observe,operation),limits.Structure);
                RequireImportedStructureObjectOwnership(staged,pendingAnnotations,pendingStructure,Reserve,Observe,operation);
                batch.Structure=null;ReleaseRetention(structureSource.Storage);
            }
            using (var annotationOperation = PatternOperation.Borrow(this, operation, Observe, Reserve, Release, Check))
            {
                var annotationCandidate = new AnnotationCandidate(this, annotationOperation);
                MeasureAnnotationCandidate(annotationCandidate, candidatePages: candidate, imported: pendingAnnotations, token: cancellationToken);
            }
            var retained = checked((PageStorage + 768) * count + nextStorage + copiedRetention + outputIntentStorage
                + (pendingNavigation?.Storage ?? 0) + (pendingOptional?.Storage ?? 0) + (pendingStructure?.Storage ?? 0)
                + (authorizationChanged ? 256 : 0));
            var nextGeometryCount = checked(geometryPageCount + count);
            var previousInventory = pageInventoryStorage;
            var nextFonts = checked(copiedFontCount + batch.Fonts.Length);
            var nextImages = checked(copiedImageCount + batch.BaseImageCount);
            for (var i = pageCount; i < nextCount; i++) { Check(); Charge(1); candidate[i].Index = i; }
            if(pendingForm is not null){long previousFormStorage=formLifecycleStorage;PublishFormLifecycle(pendingForm);aggregate.ChangeStorage(-previousFormStorage);pendingForm=null;formImportSerial++;}
            pages = candidate; candidate = null;
            pageCount = (int)nextCount;
            if (pendingStructure is not null) { pendingStructure.Apply(); pendingStructure = null; }
            else InvalidateStructureAuthoringClaim();
            foreach(var binding in pendingAnnotations){binding.Page.AnnotationOrder=binding.Slots;if(binding.Slots.Length!=0)annotationOwnerActive=true;}
            pageInventoryStorage = nextStorage;
            geometryPageCount = nextGeometryCount;
            if (lastCopiedBatch is null) copiedBatches = batch;
            else lastCopiedBatch.Next = batch;
            lastCopiedBatch = batch;
            copiedObjectCount = nextObjects; copiedFontCount = nextFonts; copiedImageCount = nextImages;
            copiedPatternCount += batch.Patterns; copiedShadingCount += batch.Shadings; copiedFunctionCount += batch.Functions; copiedPatternDataBytes += batch.PatternDataBytes;
            copiedColorSpaceCount += batch.ColorSpaces; copiedIccProfileCount += batch.IccProfiles; copiedColorDataBytes += batch.ColorDataBytes; copiedColorDeviceMask |= batch.ColorDeviceMask;
            copiedTransparencyStates += batch.TransparencyStates; copiedTransparencyGroups += batch.TransparencyGroups; copiedSoftMasks += batch.SoftMasks;
            if (pendingOptional is { } optionalPlan)
            {
                long previous = optionalContentStorage + optionalContentIdentityStorage + nativeOptionalStorage;
                optionalContent = optionalPlan.Graph; optionalContentStorage = optionalPlan.GraphStorage;
                optionalContentIdentity = optionalPlan.Graph.IdentityToken; optionalContentIdentityStorage = 0;
                nativeOptionalCatalogActive = true;
                optionalInlineNodes = checked(optionalInlineNodes + batch.OptionalInlineNodes);
                optionalInlineTextBytes = checked(optionalInlineTextBytes + batch.OptionalInlineTextBytes);
                optionalNativeNodes = checked(optionalNativeNodes + batch.OptionalNativeNodes);
                optionalNativeTextBytes = checked(optionalNativeTextBytes + batch.OptionalNativeTextBytes);
                optionalContentNodes = optionalPlan.Nodes; optionalContentTextBytes = optionalPlan.TextBytes;
                nativeOptionalDefinitions = optionalPlan.Definitions; nativeOptionalConfigurations = optionalPlan.Configurations;
                nativeOptionalCatalogs = optionalPlan.Catalogs; nativeOptionalApplications = optionalPlan.Applications;
                nativeOptionalStorage = optionalPlan.NativeStorage; optionalImportSerial = optionalPlan.Serial;
                optionalPlan.Clear(); pendingOptional = null;
                liveStorage -= previous; aggregate.ChangeStorage(-previous);
            }
            if (pendingOutputIntents is not null)
            {
                outputIntents = pendingOutputIntents; lastOutputIntent = pendingOutputIntentTail;
                outputIntentCount = batch.OutputIntents.Length;
                outputIntentTextBytes = batch.OutputIntentTextBytes; outputIntentDecodedTextBytes = batch.OutputIntentDecodedTextBytes;
                pendingOutputIntents = pendingOutputIntentTail = null;
            }
            if (pendingNavigation is { } navigationPlan)
            {
                navigationNames = navigationPlan.Names; navigationBookmarks = navigationPlan.Bookmarks; navigationLabels = navigationPlan.Labels; navigationLinks = navigationPlan.Links;
                navigationNodes = navigationPlan.Nodes; navigationText = navigationPlan.TextBytes;
                navigationNameStorage = navigationPlan.NameStorage; navigationNameNodes = navigationPlan.NameNodes; navigationNameText = navigationPlan.NameText;
                navigationBookmarkStorage = navigationPlan.BookmarkStorage; navigationBookmarkNodes = navigationPlan.BookmarkNodes; navigationBookmarkText = navigationPlan.BookmarkText;
                navigationLabelStorage = navigationPlan.LabelStorage; navigationLabelNodes = navigationPlan.LabelNodes; navigationLabelText = navigationPlan.LabelText;
                if (navigationRequest is not null) navigationRequest.Report = navigationPlan.Report;
                liveStorage -= navigationPlan.ReplacedStorage; aggregate.ChangeStorage(-navigationPlan.ReplacedStorage);
                pendingNavigation = null;
            }
            reserved -= retained;
            if (authorizationChanged)
            {
                if (retainedAuthorization is not null) { liveStorage -= 256; aggregate.ChangeStorage(-256); }
                retainedAuthorization = pendingAuthorization;
            }
            published = true;
            liveStorage -= previousInventory;
            aggregate.ChangeStorage(-previousInventory);

            void Stage(int sourceIndex, PdfPageGeometry geometry, CopiedPdfValue resourceValue, CopiedPdfValue contentValue)
            {
                for (var slot = 0; slot < count; slot++)
                {
                    Check(); Charge(1);
                    if (selection![slot] != sourceIndex) continue;
                    Reserve(PageStorage + 768); Charge(25);
                    staged![slot] = new Page(1, 1) { Geometry = new PdfPageGeometry(
                        Copy(geometry.MediaBox)!, Copy(geometry.ExplicitCropBox), geometry.Rotation,
                        Copy(geometry.ExplicitBleedBox), Copy(geometry.ExplicitTrimBox), Copy(geometry.ExplicitArtBox)) { ImportedTransparencyGroup = geometry.ImportedTransparencyGroup } };
                    resources![slot] = resourceValue; contents![slot] = contentValue;
                }
                static PdfPageBox? Copy(PdfPageBox? box)
                    => box is null ? null : new(box.Left, box.Bottom, box.Right, box.Top);
            }

            void AdmitIdentity(long number, int generation, int depth)
            {
                Check();
                if (depth > limits.MaxReferenceDepth) throw ImportLimit("MaxReferenceDepth");
                for (var i = 0; i < identityCount; i++)
                {
                    Check(); Charge(1);
                    if (identities![i] == (number, generation)) return;
                }
                if (identityCount >= limits.MaxClosureObjects) throw ImportLimit("MaxClosureObjects");
                if (identities is null || identityCount == identities.Length)
                {
                    var capacity = (int)Math.Min(Math.Min(limits.MaxClosureObjects, Array.MaxLength),
                        Math.Max(4L, 2L * identityCount));
                    var storage = ImportArrayStorage(capacity, 16);
                    Reserve(storage); Charge(capacity);
                    var grown = new (long, int)[capacity];
                    for (var i = 0; i < identityCount; i++) { Check(); Charge(1); grown[i] = identities![i]; }
                    identities = grown;
                    Release(identityStorage);
                    identityStorage = storage;
                }
                Charge(1); identities[identityCount++] = (number, generation);
            }
        }
        catch (PdfException error) when (error.Operation != operation)
        {
            var mapped = new PdfException(error.Code, operation, error.LimitName, error.FeatureId, error.SourceOffset);
            try
            { if (error.Data.Contains("PdfLibrary.CleanupFailed")) mapped.Data["PdfLibrary.CleanupFailed"] = true;
              if (error.Data["PdfLibrary.UnsupportedBoundary"] is string boundary) mapped.Data["PdfLibrary.UnsupportedBoundary"] = boundary;
              if (error.Data["PdfLibrary.Permission"] is string permission) mapped.Data["PdfLibrary.Permission"] = permission;
              if (error.Data["PdfLibrary.SecurityReason"] is string reason) mapped.Data["PdfLibrary.SecurityReason"] = reason; }
            catch (Exception) { /* Optional diagnostics preserve the primary failure. */ }
            throw mapped;
        }
        finally
        {
            limits.OutputIntentComparison = null;
            pendingOptional?.Clear(); pendingOptional = null;
            pendingStructure?.Clear(); pendingStructure = null;
            pendingNavigation?.Clear(); pendingNavigation = null; navigationRequest = null;
            while (pendingOutputIntents is { } intent)
            { pendingOutputIntents = intent.Next; DropOutputIntentCandidate(intent); }
            pendingOutputIntentTail = null;
            if (!published) batch?.Plaintext?.Clear();
            batch = null; candidate = null; staged = null; selection = null; identities = null; resources = contents = null; graphicsDepths = contentCommands = patternDepths = null;
            if (destinationHeld)
            {
                liveStorage -= reserved; aggregate?.ChangeStorage(-reserved);
                importOperation = null;
                navigationOperationLimits = null;
            }
            source.DetachImportBudget(); aggregate = null;
            if (destinationHeld) ExitOperation();
            source.ExitImport();
        }

        void Check()
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Stopwatch.GetElapsedTime(started) >= deadline) throw ImportLimit("Deadline");
        }
        void Charge(long amount)
        {
            Check();
            PreflightOwnerWork(amount);
            aggregate!.PreflightWork(amount);
            CommitOwnerWork(amount);
            aggregate.CommitWork(amount);
        }
        void PreflightOwnerWork(long amount)
        {
            if (amount > this.options.MaxWorkPerOperation - work) throw ImportLimit("MaxWorkPerOperation");
            if (amount > this.options.MaxLifetimeWork - lifetimeWork) throw ImportLimit("MaxLifetimeWork");
        }
        void CommitOwnerWork(long amount)
        {
            work = checked(work + amount); lifetimeWork = checked(lifetimeWork + amount);
        }
        void MirrorWork(long amount, bool commit)
        { if (commit) CommitOwnerWork(amount); else { Check(); PreflightOwnerWork(amount); } }
        void Observe(long amount) { Check(); Charge(amount); }
        void Reserve(long amount)
        {
            Check();
            PreflightOwnerStorage(amount);
            aggregate!.PreflightStorage(amount);
            aggregate.ChangeStorage(amount);
            liveStorage = checked(liveStorage + amount); reserved = checked(reserved + amount);
        }
        void PreflightOwnerStorage(long amount)
        {
            if (amount > this.options.MaxAccountedStorageBytes - liveStorage)
                throw ImportLimit("MaxAccountedStorageBytes");
        }
        void Release(long amount) { liveStorage -= amount; reserved -= amount; aggregate!.ChangeStorage(-amount); }
        void Retain(long amount) { Reserve(amount); copiedRetention = checked(copiedRetention + amount); }
        void ReleaseRetention(long amount) { Release(amount); copiedRetention -= amount; }
        void Payload(long amount)
        {
            Check();
            if (amount > limits.MaxCopiedBytes - copiedPayload) throw ImportLimit("MaxCopiedBytes");
            copiedPayload += amount;
        }
        void ImageAdded()
        {
            Check();
            if (stagedImages >= this.options.MaxImages - images.Length - copiedImageCount)
                throw ImportLimit("MaxImages");
            stagedImages++;
        }
        void DecodedImage(long amount)
        {
            var remaining = this.options.MaxLifetimeImageDecodedBytes - lifetimeImageDecodedBytes;
            lifetimeImageDecodedBytes += Math.Min(amount, remaining); Check();
            if (amount > remaining) throw ImportLimit("MaxLifetimeImageDecodedBytes");
        }
        void TransparencyBounds(int depth, int invocations)
        {
            Check(); Charge(1);
            if (depth > this.options.MaxTransparencyDepth) throw ImportLimit("MaxTransparencyDepth");
            if (invocations > this.options.MaxTransparencyInvocations) throw ImportLimit("MaxTransparencyInvocations");
        }
        void PageDepth(int sourceIndex, int maximum, int commands, int patternDepth, PdfCompatibilityReport? compatibility)
        {
            Check();
            if (maximum > this.options.MaxGraphicsStateDepth) throw ImportLimit("MaxGraphicsStateDepth");
            if (commands > this.options.MaxContentCommandsPerPage) throw ImportLimit("MaxContentCommandsPerPage");
            for (var slot = 0; slot < count; slot++)
            { Check(); Charge(1); if (selection![slot] == sourceIndex)
                {
                    graphicsDepths![slot] = maximum; contentCommands![slot] = commands; patternDepths![slot] = patternDepth;
                    if (compatibility is not null)
                    {
                        Retain(320L + 16L * compatibility.SourceOffsets.Count); Charge(compatibility.SourceOffsets.Count + 1L);
                        var owned = new PdfCompatibilityReport(compatibility.IgnoredOperatorCount, compatibility.MaximumDepth,
                            compatibility.SourceOffsets, compatibility.LocationsTruncated);
                        staged![slot].Geometry = staged[slot].Geometry! with { CompatibilityReport = owned };
                    }
                } }
        }
    }

    private static long ImportArrayStorage(int capacity, int elementSize)
        => checked((64L + (long)capacity * elementSize + 7) & ~7L);

    private static PdfException ImportLimit(string name)
        => new("ResourceLimitExceeded", "ImportPages", name, "PDF-080");

    private static PdfImportOptions CopyImportOptions(PdfImportOptions options)
    {
        if (options.OutputIntents is < PdfOutputIntentImportMode.PreserveCompatible or > PdfOutputIntentImportMode.Ignore)
            throw new ArgumentOutOfRangeException(nameof(options.OutputIntents));
        if(!Enum.IsDefined(options.Structure))throw new ArgumentOutOfRangeException(nameof(options.Structure));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxPagesPerImport);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxCopiedBytes);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxClosureObjects);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaxReferenceDepth);
        if (options.Deadline <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(options.Deadline));
        ArgumentNullException.ThrowIfNull(options.FormFieldNamePrefix);
        return new() { MaxPagesPerImport = options.MaxPagesPerImport, MaxCopiedBytes = options.MaxCopiedBytes,
            MaxClosureObjects = options.MaxClosureObjects, MaxReferenceDepth = options.MaxReferenceDepth,
            Deadline = options.Deadline, OutputIntents = options.OutputIntents, Structure=options.Structure, FormFieldNamePrefix=options.FormFieldNamePrefix };
    }
}
