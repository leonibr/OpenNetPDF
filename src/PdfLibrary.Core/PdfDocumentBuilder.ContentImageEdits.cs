using System.Globalization;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class NativeImageOptionalBinding(CopiedPdfValue reference, CopiedPdfValue source)
    { internal readonly CopiedPdfValue Reference = reference; internal readonly CopiedPdfValue Source = source; }

    /// <summary>Replaces one selected image invocation without changing its placement.</summary>
    public PdfContentEditReport ReplaceImage(PdfContentElement element, PdfImage image, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(ReplaceImage), cancellationToken, AuthorizationAccess.General);
        var key = RequireContentSelection(element, PdfContentElementKind.Image, operation);
        ArgumentNullException.ThrowIfNull(image);
        if (!ReferenceEquals(image.Owner, this)) throw new ArgumentException("Image belongs to another builder.", nameof(image));
        _ = image.Payload;
        return EditSelectedImage(operation, key, element, image, cancellationToken);
    }

    /// <summary>Removes one selected image invocation while retaining the surrounding state.</summary>
    public PdfContentEditReport RemoveImage(PdfContentElement element, CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(RemoveImage), cancellationToken, AuthorizationAccess.General);
        var key = RequireContentSelection(element, PdfContentElementKind.Image, operation);
        return EditSelectedImage(operation, key, element, null, cancellationToken);
    }

    private sealed class ImageEditReplacement
    {
        internal PdfImage[]? Registrations;
        internal ImageUse Use = null!;
        internal ImageUse? NewUse;
        internal PageImage Membership = null!;
        internal PageImage? NewMembership, PreviousMembership;
        internal CopiedPdfObject? LiftedBinding;
        internal long Storage, ReplacedStorage;
        internal int AdditionalImageObjects;
    }

    private PdfContentEditReport EditSelectedImage(PatternOperation operation, ContentSelectionKey key,
        PdfContentElement element, PdfImage? replacement, CancellationToken token)
    {
        using var context = new ContentInventoryContext(this, operation, key.Page, token);
        if (element.InvocationPath.Count != key.RootScopeDepth + 1)
            return EditNestedContent(operation, key, element, null, replacement, null, token);
        long generation = checked(key.Page.EditGeneration + 1);
        operation.Reserve(256); var report = new PdfContentEditReport(key.Page.Index, 1);
        bool authored = key.AuthoredChunk is not null;
        RootImageInvocation? invocation = null;
        VectorCommand previous = default;
        PageImage? previousMembership = null;
        object? binding;
        if (authored)
        {
            previous = key.AuthoredChunk!.Commands[key.AuthoredIndex];
            if (previous.Operator != VectorOperator.Image || previous.Image is null) throw new InvalidOperationException("The selected image changed.");
            binding = previous.Image.Image.OptionalContentIdentity;
            for (var entry = key.Page.Images; entry is not null; entry = entry.Next)
            { context.Work(); if (ReferenceEquals(entry.Use, previous.Image)) { previousMembership = entry; break; } }
            if (previousMembership is null) throw context.Malformed();
        }
        else
        {
            if (key.Page.Copied is not { } copied || !ReferenceEquals(key.Program, copied.Contents)) throw context.Unsupported();
            int initial = 0;
            if (!UsePatternPageScope(key.Page))
            {
                if (key.Page.HasScale) { context.Command(); context.Command(); initial = 2; }
                initial = ReadStampContentInventory(context, key.Page, initial, PdfStampLayer.Underlay);
                if (key.Page.Stamps is not null) { context.Command(); initial++; }
            }
            invocation = ReadRootImageInvocation(context, copied, key.Ordinal, initial);
            previousMembership = invocation.Overlay;
            if (previousMembership is { NativeOccurrences: <= 0 }) throw context.Malformed();
            binding = previousMembership is null ? invocation.Binding : previousMembership.Use.Image.OptionalContentIdentity;
            if (binding is CopiedPdfValue raw && CopiedDereference(raw, context.Work).Kind == CopiedPdfKind.Null) binding = null;
        }
        var plan = replacement is null ? null : StageImageEditReplacement(context, replacement, binding);
        VectorCommand candidate = default;
        CopiedTextEdit native = default;
        int nativeObjects = 0, nativeAfter = 0;
        long retained = plan?.Storage ?? 0, replaced = plan?.ReplacedStorage ?? 0;
        if (authored)
        {
            candidate = replacement is null
                ? previous with { Operator = VectorOperator.ImageState, Image = null, ResourceKey = null }
                : previous with { Image = plan!.Use, ResourceKey = plan.Membership.ResourceKey };
            Span<char> fragment = stackalloc char[256];
            int fragmentLength = FormatImageCommand(candidate, fragment);
            RequireCapacity(options.MaxContentEditReplacementBytes, fragmentLength, "MaxContentEditReplacementBytes", operation.Name);
            long bytes = CountTextEditAuthoredBytes(context, null, null, key.AuthoredChunk, key.AuthoredIndex, candidate);
            if (UsePatternPageScope(key.Page) && key.Page.Copied is { } original)
                bytes = checked(bytes + ReadContentInventoryProgram(context, original.Contents).Length);
            RequireCapacity(options.MaxContentBytesPerStream, bytes, "MaxContentBytesPerStream", operation.Name);
            RequireImageEditObjectCapacity(operation, plan?.AdditionalImageObjects ?? 0);
        }
        else
        {
            string show;
            if (plan is null) show = "\n";
            else
            {
                var resource = plan.Membership.ResourceKey ?? throw new InvalidOperationException("Copied image edits require a fixed resource name.");
                RequireCapacity(options.MaxContentEditReplacementBytes, resource.Length + 5L, "MaxContentEditReplacementBytes", operation.Name);
                context.Storage(128L + 2L * (resource.Length + 5)); context.Work(resource.Length + 5L);
                show = "/" + resource + " Do\n";
                nativeAfter = checked(plan.Membership.NativeOccurrences + (ReferenceEquals(plan.Membership, previousMembership) ? 0 : 1));
            }
            RequireCapacity(options.MaxContentEditReplacementBytes, show.Length, "MaxContentEditReplacementBytes", operation.Name);
            nativeObjects = 1 + (plan?.LiftedBinding is null ? 0 : 1);
            RequireImageEditObjectCapacity(operation, nativeObjects + (plan?.AdditionalImageObjects ?? 0));
            native = StageImageProgram(context, key.Page.Copied!, invocation!, show, plan?.LiftedBinding);
            retained = checked(retained + native.Storage); replaced = checked(replaced + native.ReplacedStorage);
        }
        operation.Charge(16);
        invocation = null;
        context.Dispose();
        var plaintext=authored?null:StagePlaintextRetirement(operation.Reserve,operation.Release,operation.Charge,
            changedPage:key.Page,candidateCopied:native.Page);
        operation.CommitRetained(retained+(plaintext?.Storage??0));
        if (plan is not null)
        {
            if (plan.Registrations is not null) images = plan.Registrations;
            if (plan.NewUse is { } use)
            {
                if (lastUsedImage is null) usedImages = use; else lastUsedImage.Next = use;
                lastUsedImage = use; usedImageCount++; usedImageObjectCount += use.Image.ObjectCount;
            }
            else if (plan.Use.Id <= 0)
            { plan.Use.Id = ++usedImageCount; usedImageObjectCount += plan.Use.Image.ObjectCount; }
            if (plan.NewMembership is { } membership)
            {
                if (plan.PreviousMembership is null) key.Page.Images = membership; else plan.PreviousMembership.Next = membership;
            }
        }
        if (previousMembership is not null) previousMembership.PreserveUnused = true;
        if (authored)
        {
            key.AuthoredChunk!.Commands[key.AuthoredIndex] = candidate;
            if (replacement is null) key.Page.Content!.NativeExtraCommands--;
            key.Page.Content!.Bytes = 0; key.Page.Content.EncodedTrailer = 0;
        }
        else
        {
            if (previousMembership is not null) previousMembership.NativeOccurrences--;
            if (plan is not null) plan.Membership.NativeOccurrences = nativeAfter;
            key.Page.Copied!.Batch.Objects = native.Objects;
            key.Page.Copied = native.Page; copiedObjectCount += nativeObjects;
        }
        key.Page.EditGeneration = generation;
        transparencyPageDeclared = true;
        liveStorage -= replaced;
        plaintext?.Apply();
        return report;
    }

    private ImageEditReplacement StageImageEditReplacement(ContentInventoryContext context, PdfImage image, object? originalBinding)
    {
        context.Storage(512); var plan = new ImageEditReplacement();
        if (image.OptionalContentIdentity is { } explicitBinding && !SameImageEditBinding(originalBinding, explicitBinding, context.Work))
            throw new ArgumentException("The replacement has a different optional-content binding.", nameof(image));
        PdfImage effective = image;
        if (image.OptionalContentIdentity is null && originalBinding is not null)
        {
            foreach (var existing in images)
            {
                context.Work();
                if (ReferenceEquals(existing.ContentEditSource, image) && existing.OptionalContentIdentity is { } existingBinding
                    && SameImageEditBinding(originalBinding, existingBinding, context.Work))
                { effective = existing; break; }
            }
        }
        if (image.OptionalContentIdentity is null && originalBinding is not null && ReferenceEquals(effective, image))
        {
            RequireCapacity(options.MaxImages, images.Length + (long)copiedImageCount + 1, "MaxImages", context.Operation.Name);
            object binding = originalBinding;
            long bindingStorage = 0;
            if (originalBinding is CopiedPdfValue raw)
            {
                context.Storage(128); plan.Storage += 128; bindingStorage = 128;
                CopiedPdfValue reference = raw;
                if (raw.Kind != CopiedPdfKind.Reference)
                {
                    var value = CopyImageBindingValue(context, raw, out long storage);
                    context.Storage(256); plan.Storage = checked(plan.Storage + storage + 256);
                    bindingStorage += 128;
                    plan.LiftedBinding = new(-1, CopiedPdfStreamKind.None)
                    { Value = value, ContentEditStorage = storage, ContentEditOwnsNumericStorage = true };
                    reference = new(CopiedPdfKind.Reference, target: plan.LiftedBinding);
                }
                binding = new NativeImageOptionalBinding(reference, raw);
            }
            if (binding is OptionalContentBinding)
                RequireCapacity(options.MaxOptionalContentNodes, optionalContentNodes + VisitOptionalCommands(null, context.Work) + 1,
                    "MaxOptionalContentNodes", context.Operation.Name);
            if (images.Length >= Array.MaxLength) throw ContentLimit("MaxImages", context.Operation.Name);
            long slots = ArrayStorage(images.Length + 1, IntPtr.Size);
            context.Storage(ImageStorage + slots); context.Work(images.Length + 1L);
            effective = new(image, image.ColorSpaceIdentity)
            { OptionalContentIdentity = binding, ContentEditSource = image, ContentEditBindingStorage = bindingStorage };
            plan.Registrations = new PdfImage[images.Length + 1];
            for (int i = 0; i < images.Length; i++) { context.Work(); plan.Registrations[i] = images[i]; }
            plan.Registrations[^1] = effective;
            plan.Storage = checked(plan.Storage + ImageStorage + slots);
            plan.ReplacedStorage = images.Length == 0 ? 0 : ArrayStorage(images.Length, IntPtr.Size);
        }
        ImageUse? selected = null;
        for (var use = usedImages; use is not null; use = use.Next)
        { context.Work(); if (ReferenceEquals(use.Image, effective)) { selected = use; break; } }
        if (selected is null)
        {
            context.Storage(256); context.Work(); selected = new(effective, usedImageCount + 1);
            plan.NewUse = selected; plan.Storage += 256;
        }
        plan.Use = selected;
        if (plan.NewUse is not null || selected.Id <= 0) plan.AdditionalImageObjects = effective.ObjectCount;
        PageImage? last = null;
        for (var member = context.Page.Images; member is not null; member = member.Next)
        { context.Work(); last = member; if (ReferenceEquals(member.Use, selected)) plan.Membership = member; }
        if (plan.Membership is null)
        {
            context.Storage(512); context.Work();
            string? key = context.Page.Copied is null ? null : NewImageEditResourceKey(context);
            plan.Membership = plan.NewMembership = new(selected, key); plan.PreviousMembership = last; plan.Storage += 512;
        }
        return plan;
    }

    private bool SameImageEditBinding(object? original, object replacement, Action<long> charge)
    {
        charge(1); if (ReferenceEquals(original, replacement)) return true;
        if (original is OptionalContentBinding a && replacement is OptionalContentBinding b)
            return a.Group == b.Group && OptionalIdEqual(a.Id, b.Id, charge);
        if (replacement is NativeImageOptionalBinding native)
        {
            if (original is NativeImageOptionalBinding existing && ReferenceEquals(existing.Reference.Target, native.Reference.Target)
                || original is CopiedPdfValue raw && (ReferenceEquals(raw, native.Source)
                    || raw.Kind == CopiedPdfKind.Reference && ReferenceEquals(raw.Target, native.Reference.Target))) return true;
        }
        // A lifted direct dictionary keeps its original source identity. Resolve
        // that identity through the current retained map, including after Set.
        if (original is NativeImageOptionalBinding originalNative) original = originalNative.Source;
        if (replacement is NativeImageOptionalBinding replacementNative) replacement = replacementNative.Source;
        if (original is CopiedPdfValue originalValue && replacement is OptionalContentBinding replacementBinding)
            return MatchesModel(originalValue, replacementBinding);
        if (original is OptionalContentBinding originalBinding && replacement is CopiedPdfValue replacementValue)
            return MatchesModel(replacementValue, originalBinding);
        if (original is CopiedPdfValue left && replacement is CopiedPdfValue right) return SameNative(left, right);
        return false;

        bool MatchesModel(CopiedPdfValue value, OptionalContentBinding binding)
        {
            foreach (var definition in nativeOptionalDefinitions)
            {
                charge(1);
                if (definition.Id.Length != 0 && definition.Group == binding.Group && SameNative(value, definition.Value)
                    && OptionalIdEqual(definition.Id, binding.Id, charge)) return true;
            }
            return false;
        }
        static bool SameNative(CopiedPdfValue left, CopiedPdfValue right)
            => ReferenceEquals(left, right) || left.Kind == CopiedPdfKind.Reference && right.Kind == CopiedPdfKind.Reference
                && ReferenceEquals(left.Target, right.Target);
    }

    private string NewImageEditResourceKey(ContentInventoryContext context)
    {
        for (int serial = 1; ; serial = checked(serial + 1))
        {
            context.Work(128); string key = "AMEditImage" + serial.ToString(CultureInfo.InvariantCulture); bool collision = false;
            foreach (var original in CopiedResourceEntries(context.Page.Copied!.Resources, "XObject", context.Work))
            { context.Work(); if (CopiedKey(original.Name, key, context.Work)) { collision = true; break; } }
            for (var entry = context.Page.Images; !collision && entry is not null; entry = entry.Next)
            { context.Work(); if (entry.ResourceKey is { } name && OptionalIdEqual(name, key, context.Work)) collision = true; }
            if (!collision) return key;
        }
    }

    private void RequireImageEditObjectCapacity(PatternOperation operation, int additional)
        => RequireCapacity(options.MaxIndirectObjects, checked(2L + pageCount + (documentInfo is null ? 0 : 1)
            + contentPageCount + usedFontObjectCount + usedImageObjectCount + copiedObjectCount + ScaleObjectCount + additional),
            "MaxIndirectObjects", operation.Name);

    private PageImage? ContentImageOverlay(ContentInventoryContext context, CopiedPdfValue resources, byte[] name)
    {
        if (context.Page.Copied is not { } copied || !ReferenceEquals(resources, copied.Resources)) return null;
        for (var entry = context.Page.Images; entry is not null; entry = entry.Next)
        { context.Work(); if (entry.NativeOccurrences > 0 && entry.ResourceKey is { } key && CopiedKey(name, key, context.Work)) return entry; }
        return null;
    }

    private CopiedTextEdit StageImageProgram(ContentInventoryContext context, CopiedPdfPage copied,
        RootImageInvocation invocation, string show, CopiedPdfObject? lifted)
    {
        long length = checked(invocation.Start + (long)show.Length + invocation.Program.Length - invocation.End);
        RequireCapacity(options.MaxContentBytesPerStream, length, "MaxContentBytesPerStream", context.Operation.Name);
        if (length > Array.MaxLength) throw ContentLimit("MaxContentBytesPerStream", context.Operation.Name);
        if (UsePatternPageScope(context.Page))
            RequireCapacity(options.MaxContentBytesPerStream, checked(length + CountTextEditAuthoredBytes(context, null, null)),
                "MaxContentBytesPerStream", context.Operation.Name);
        int adding = lifted is null ? 1 : 2;
        if (copied.Batch.Objects.Length > Array.MaxLength - adding) throw ContentLimit("MaxIndirectObjects", context.Operation.Name);
        int count = copied.Batch.Objects.Length + adding;
        long direct = checked(384L + ImportArrayStorage(1, 16) + ImportArrayStorage(6, 1));
        long storage = checked(ImportArrayStorage(count, IntPtr.Size) + 128 + direct + ImportArrayStorage((int)length, 1));
        context.Storage(storage); context.Work(checked(length + count + 64));
        var bytes = new byte[(int)length];
        context.Operation.OwnPlaintext(bytes);
        Copy(invocation.Program.AsSpan(0, invocation.Start), bytes);
        for (int i = 0; i < show.Length; i++) { context.Work(); bytes[invocation.Start + i] = checked((byte)show[i]); }
        Copy(invocation.Program.AsSpan(invocation.End), bytes.AsSpan(invocation.Start + show.Length));
        var content = new CopiedPdfObject(copied.Batch.Objects.Length, CopiedPdfStreamKind.Content)
        {
            Value = new(CopiedPdfKind.Dictionary, entries: [new("Length"u8.ToArray(), new(CopiedPdfKind.Number, length, length))]),
            Stream = bytes, ContentEditStorage = direct
        };
        var objects = new CopiedPdfObject[count];
        for (int i = 0; i < copied.Batch.Objects.Length; i++) { context.Work(); objects[i] = copied.Batch.Objects[i]; }
        objects[copied.Batch.Objects.Length] = content;
        if (lifted is not null) { lifted.Index = count - 1; objects[^1] = lifted; }
        var page = copied with { Contents = new(CopiedPdfKind.Reference, target: content),
            ContentCommands = copied.ContentCommands - (show == "\n" ? 1 : 0) };
        return new(objects, page, storage, ImportArrayStorage(copied.Batch.Objects.Length, IntPtr.Size));

        void Copy(ReadOnlySpan<byte> source, Span<byte> destination)
        { for (int at = 0; at < source.Length; at += 1024) { int n = Math.Min(1024, source.Length - at); context.Work(n); source.Slice(at, n).CopyTo(destination[at..]); } }
    }
}
