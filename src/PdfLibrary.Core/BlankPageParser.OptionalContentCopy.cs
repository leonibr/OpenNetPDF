namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed partial class ImportCopier
    {
        private PdfOptionalContent? optionalProjection;
        private long optionalProjectionStorage;
        private CopiedPdfValue[] optionalGroups = [], optionalMembers = [], optionalConfigurations = [];
        private CopiedPdfValue? optionalCatalog, optionalDefault;
        private Dictionary? copyingOptionalDirect;
        private long optionalNativeNodes, optionalNativeTextBytes;

        private void OptionalNativeCopyCost(long nodes, long textBytes = 0)
        {
            if (owner.sourceOptionalContent is not { Active: true } context) return;
            if (nodes > context.Limits.MaxOptionalContentNodes - context.Nodes - optionalNativeNodes)
                throw owner.budget.Limit("MaxOptionalContentNodes", context.Origin);
            if (textBytes > context.Limits.MaxOptionalContentTextBytes - context.TextBytes - optionalNativeTextBytes)
                throw owner.budget.Limit("MaxOptionalContentTextBytes", context.Origin);
            optionalNativeNodes = checked(optionalNativeNodes + nodes);
            optionalNativeTextBytes = checked(optionalNativeTextBytes + textBytes);
        }

        internal void CaptureOptionalContent()
        {
            if (owner.sourceOptionalContent is not { Active: true } context) return;
            if (optionalGroups.Length != context.Groups.Count)
            {
                optionalGroups = CaptureArray(context.Groups.Count);
                for (int i = 0; i < optionalGroups.Length; i++)
                { charge(1); optionalGroups[i] = Clone(context.Groups[i].Identity, 0, CopiedPdfStreamKind.OptionalMetadata); }
            }
            if (optionalMembers.Length != context.Members.Count)
            {
                var previous = optionalMembers; var next = CaptureArray(context.Members.Count);
                for (int i = 0; i < previous.Length; i++) { charge(1); next[i] = previous[i]; }
                for (int i = previous.Length; i < next.Length; i++)
                { charge(1); next[i] = Clone(context.Members[i].Identity, 0, CopiedPdfStreamKind.OptionalMetadata); }
                optionalMembers = next; next = null!;
                long bytes = previous.Length == 0 ? 0 : Storage(previous.Length, IntPtr.Size); previous = null!;
                if (bytes != 0) releaseRetention(bytes);
            }
            CaptureOptionalInlineBindings();
            if (optionalCatalog is not null) return;
            var catalog = context.NativeCatalog ?? throw owner.OptionalMalformed(context.Origin);
            optionalCatalog = Clone(catalog, 0, CopiedPdfStreamKind.OptionalMetadata);
            if (!owner.TryGet(catalog, "D", out var defaultValue)) throw owner.OptionalMalformed(context.Origin);
            optionalDefault = Clone(defaultValue, 0, CopiedPdfStreamKind.OptionalMetadata);
            // The source parser has already admitted every configuration; keep
            // its original representation as independently owned metadata too.
            optionalConfigurations = CaptureArray(context.Configurations.Count);
            if (owner.TryGet(catalog, "Configs", out var configValue))
            {
                var copied = Clone(configValue, 0, CopiedPdfStreamKind.OptionalMetadata);
                // The original array can itself be indirect. Bind its entries
                // after the ordinary pending-object loop has resolved it.
                optionalConfigurationRoot = copied;
            }

            CopiedPdfValue[] CaptureArray(int count)
            { retain(Storage(count, IntPtr.Size)); charge(count); return new CopiedPdfValue[count]; }
        }

        private CopiedPdfValue? optionalConfigurationRoot;

        private void AttachOptionalContent(CopiedPdfBatch batch)
        {
            if (optionalCatalog is null || owner.sourceOptionalContent is not { Active: true } context) return;
            optionalProjection = owner.SnapshotSourceOptionalContent(context.Origin);
            optionalProjectionStorage = owner.SourceOptionalContentSnapshotStorage;
            retain(optionalProjectionStorage);
            if (optionalConfigurationRoot is { } root)
            {
                for (int depth = 0; root.Kind == CopiedPdfKind.Reference; depth++)
                {
                    charge(1);
                    if (depth >= limits.MaxReferenceDepth) throw owner.budget.Limit("MaxReferenceDepth");
                    root = root.Target?.Value ?? throw owner.OptionalMalformed(context.Origin);
                }
                if (root.Kind != CopiedPdfKind.Array || root.Items.Length != optionalConfigurations.Length)
                    throw owner.OptionalMalformed(context.Origin);
                for (int i = 0; i < optionalConfigurations.Length; i++) { charge(1); optionalConfigurations[i] = root.Items[i]; }
            }
            batch.OptionalInlineMaxDirectNesting = owner.budget.Limits.MaxDirectNesting;
            OptionalNativeCopyCost(0);
            batch.OptionalInlineSourceNodes = checked(context.Nodes + optionalNativeNodes);
            batch.OptionalInlineSourceTextBytes = checked(context.TextBytes + optionalNativeTextBytes);
            batch.OptionalNativeNodes = optionalNativeNodes; batch.OptionalNativeTextBytes = optionalNativeTextBytes;
            batch.OptionalContent = owner.DetachSourceOptionalContentSnapshot(); batch.OptionalContentStorage = optionalProjectionStorage;
            batch.OptionalGroups = optionalGroups; batch.OptionalMemberships = optionalMembers;
            batch.OptionalConfigurations = optionalConfigurations;
            batch.OptionalCatalog = optionalCatalog; batch.OptionalDefault = optionalDefault;
            batch.OptionalInlineBindings = optionalInlineBindings; optionalInlineBindings = [];
            batch.OptionalInlineBindingStorage = optionalInlineBindingStorage; optionalInlineBindingStorage = 0;
            batch.OptionalInlineSnapshotNativeNodes = optionalInlineSnapshotNativeNodes; optionalInlineSnapshotNativeNodes = 0;
            batch.OptionalInlineSnapshotNativeTextBytes = optionalInlineSnapshotNativeTextBytes; optionalInlineSnapshotNativeTextBytes = 0;
            optionalProjection = null; optionalProjectionStorage = 0;
            optionalGroups = optionalMembers = optionalConfigurations = [];
            optionalCatalog = optionalDefault = optionalConfigurationRoot = null;
        }

        private bool TryCloneOptionalDirect(Dictionary dictionary, int depth, out CopiedPdfValue result)
        {
            result = null!;
            if (ReferenceEquals(copyingOptionalDirect, dictionary)) return false;
            bool member = false;
            if (owner.sourceOptionalContent is { Active: true, Members: not null } context)
                foreach (var definition in context.Members)
                { charge(1); if (ReferenceEquals(definition.Identity, dictionary)) { member = true; break; } }
            // Existing direct definitions still have to resolve after Detach
            // dropped the parser's catalog cache.
            for (int i = 0; i < count; i++)
            {
                charge(1); if (!ReferenceEquals(pending[i].OptionalDirect, dictionary)) continue;
                retain(128); result = new(CopiedPdfKind.Reference, target: pending[i].Target); return true;
            }
            if (!member) return false;
            if (count == pending.Length)
            {
                int capacity = (int)Math.Min(Math.Min(limits.MaxClosureObjects, System.Array.MaxLength), Math.Max(4L, 2L * count));
                if (capacity <= count) throw owner.budget.Limit("MaxClosureObjects");
                long bytes = Storage(capacity, 48); owner.budget.ImportWorkspace(bytes, workspace); charge(capacity);
                var grown = new Work[capacity];
                for (int i = 0; i < count; i++) { charge(1); grown[i] = pending[i]; }
                long previous = pending.Length == 0 ? 0 : Storage(pending.Length, 48);
                pending = grown;
                if (previous != 0) { releaseWorkspace(previous); owner.budget.ReleaseStorage(previous); }
            }
            retain(256); var target = new CopiedPdfObject(count, CopiedPdfStreamKind.None) { OptionalMetadata = true };
            pending[count++] = new(null!, target, depth, dictionary);
            result = new(CopiedPdfKind.Reference, target: target); return true;
        }

        private CopiedPdfValue CloneOptionalDirectBody(Dictionary dictionary)
        {
            copyingOptionalDirect = dictionary;
            try { return Clone(dictionary, 0, CopiedPdfStreamKind.OptionalMetadata); }
            finally { copyingOptionalDirect = null; }
        }

        private void ClearOptionalContentCopy()
        {
            ClearOptionalInlineBindings();
            optionalProjection = null; optionalProjectionStorage = 0; copyingOptionalDirect = null;
            optionalNativeNodes = optionalNativeTextBytes = 0;
            optionalGroups = optionalMembers = optionalConfigurations = [];
            optionalCatalog = optionalDefault = optionalConfigurationRoot = null;
        }
    }
}
