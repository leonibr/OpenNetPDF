namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed partial class ImportCopier
    {
        private PdfNavigation? navigationProjection;
        private long navigationProjectionStorage;
        private CopiedPdfNavigationLinks[] navigationLinks = [];
        private enum NavigationAppearanceRole { Map, States, Form }
        private sealed record NavigationAppearanceCopy(Reference Source, Dictionary? Resources,
            CopiedPdfObject Target, NavigationAppearanceRole Role, NavigationAppearanceCopy? Next);
        private NavigationAppearanceCopy? navigationAppearances;
        private long navigationAppearanceWorkspace;

        internal async ValueTask CaptureNavigationAsync(SourceNavigationData data, bool asynchronous)
        {
            if (navigationProjection is not null) throw new InvalidOperationException("Navigation was already captured.");
            owner.budget.Check(); owner.budget.Storage(2048);
            CopiedPdfNavigationLinks[]? links = null;
            PdfNavigation? projection = null;
            try
            {
                await CaptureAnnotations(data, asynchronous).ConfigureAwait(false);
                int selectedPages = 0;
                for (int page = 0; page < data.OriginalPageLinks.Length; page++)
                {
                    charge(1);
                    if (data.OriginalPageLinks[page].Length != 0 && Selected(page)) selectedPages++;
                }
                retain(Storage(selectedPages, 8)); charge(selectedPages);
                links = new CopiedPdfNavigationLinks[selectedPages];
                int next = 0;
                for (int page = 0; page < data.OriginalPageLinks.Length; page++)
                {
                    owner.budget.Work(1); charge(1);
                    var originals = data.OriginalPageLinks[page];
                    if (originals.Length == 0 || !Selected(page)) continue;
                    retain(Storage(originals.Length, 8)); charge(originals.Length);
                    var styles = new CopiedPdfValue[originals.Length];
                    retain(Storage(originals.Length, 1)); charge(originals.Length);
                    var inertFlags = new bool[originals.Length];
                    for (int i = 0; i < styles.Length; i++)
                    {
                        owner.budget.Work(1); charge(1);
                        var raw = asynchronous
                            ? await owner.PatternResolveAsync(originals[i]).ConfigureAwait(false)
                            : owner.PatternResolve(originals[i]);
                        if (raw is not Dictionary annotation) throw NavigationCopyMalformed();
                        styles[i] = await CloneNavigationLinkStyle(annotation,
                            data.OriginalPageResources[page], asynchronous).ConfigureAwait(false);
                        inertFlags[i] = data.OriginalPageInertOptionalContent[page][i];
                    }
                    retain(128); links[next++] = new(page, styles, inertFlags);
                }

                // Transfer the one existing immutable allocation, rather than
                // temporarily accounting a phantom second graph. All graph
                // allocations were already admitted by the source owner. A
                // failed destination admission drops this unpublished alias.
                long snapshotStorage = data.SnapshotStorage;
                projection = data.DetachNavigation();
                retain(snapshotStorage); navigationProjectionStorage = snapshotStorage;
                navigationProjection = projection; navigationLinks = links;
                projection = null; links = null;
            }
            finally
            {
                projection = null; links = null; data = null!;
                owner.budget.ReleaseStorage(2048);
            }

            bool Selected(int page)
            {
                foreach (int selected in owner.importSelection!)
                { owner.budget.Work(1); charge(1); if (selected == page) return true; }
                return false;
            }
        }

        // Only the semantic owner may recreate /P and /Dest or /A. In particular,
        // never feed the original annotation dictionary to generic Clone first:
        // its page reference would pull the catalog/page topology into the DAG.
        private async ValueTask<CopiedPdfValue> CloneNavigationLinkStyle(Dictionary annotation,
            Dictionary? inheritedResources, bool asynchronous)
        {
            int count = 0;
            foreach (var pair in annotation.Items)
            {
                charge(1);
                if (owner.redactionOperation is IPdfSanitizationOperation { RemoveDocumentMetadata: true }
                    && owner.Matches(pair.Key, "Metadata")) continue;
                if (!NavigationTopologyKey(pair.Key)) count++;
            }
            retain(checked(128 + Storage(count, 16))); charge(count);
            var entries = new CopiedPdfEntry[count]; int at = 0;
            foreach (var pair in annotation.Items)
            {
                charge(1);
                if (owner.redactionOperation is IPdfSanitizationOperation { RemoveDocumentMetadata: true }
                    && owner.Matches(pair.Key, "Metadata")) continue;
                if (NavigationTopologyKey(pair.Key)) continue;
                var value = owner.Matches(pair.Key, "AP")
                    ? await CloneNavigationAppearanceMap(pair.Value, inheritedResources, asynchronous).ConfigureAwait(false)
                    : Clone(pair.Value, 0, CopiedPdfStreamKind.None);
                entries[at++] = new(Bytes(pair.Key), value);
            }
            return new(CopiedPdfKind.Dictionary, entries: entries);
        }

        private bool NavigationTopologyKey(byte[] key)
            => owner.Matches(key, "P") || owner.Matches(key, "Dest") || owner.Matches(key, "A");

        private async ValueTask<CopiedPdfValue> CloneNavigationAppearanceMap(Value raw,
            Dictionary? inheritedResources, bool asynchronous)
        {
            Value value = raw;
            if (raw is Reference reference)
            {
                var header = asynchronous ? await owner.ReadImportObjectAsync(reference).ConfigureAwait(false) : owner.ReadImportObject(reference);
                if (header.Stream) throw NavigationCopyMalformed();
                value = header.Value;
                if (value is Dictionary) return ScopedNavigationAppearanceReference(reference, inheritedResources, NavigationAppearanceRole.Map);
            }
            if (value is Null) return Clone(raw, 0, CopiedPdfStreamKind.None);
            if (value is not Dictionary appearances) throw NavigationCopyMalformed();
            return await CloneNavigationAppearanceMapDictionary(appearances, inheritedResources, asynchronous).ConfigureAwait(false);
        }

        private async ValueTask<CopiedPdfValue> CloneNavigationAppearanceMapDictionary(Dictionary appearances,
            Dictionary? inheritedResources, bool asynchronous)
        {
            retain(checked(128 + Storage(appearances.Items.Count, 16))); charge(appearances.Items.Count);
            var entries = new CopiedPdfEntry[appearances.Items.Count]; int at = 0;
            foreach (var pair in appearances.Items)
            {
                charge(1);
                var copied = await CloneNavigationAppearanceEntry(pair.Value, inheritedResources, asynchronous).ConfigureAwait(false);
                entries[at++] = new(Bytes(pair.Key), copied);
            }
            return new(CopiedPdfKind.Dictionary, entries: entries);
        }

        private async ValueTask<CopiedPdfValue> CloneNavigationAppearanceEntry(Value raw,
            Dictionary? inheritedResources, bool asynchronous)
        {
            if (raw is Null) return Clone(raw, 0, CopiedPdfStreamKind.None);
            Dictionary? states;
            if (raw is Reference reference)
            {
                var header = asynchronous ? await owner.ReadImportObjectAsync(reference).ConfigureAwait(false) : owner.ReadImportObject(reference);
                if (header.Stream)
                {
                    if (header.Value is not Dictionary form) throw NavigationCopyMalformed();
                    return CloneNavigationAppearanceReference(reference, form, inheritedResources);
                }
                if (header.Value is Null) return Clone(raw, 0, CopiedPdfStreamKind.None);
                states = header.Value as Dictionary;
                if (states is not null) return ScopedNavigationAppearanceReference(reference, inheritedResources, NavigationAppearanceRole.States);
            }
            else states = raw as Dictionary;
            if (states is null) throw NavigationCopyMalformed();
            return await CloneNavigationAppearanceStatesDictionary(states, inheritedResources, asynchronous).ConfigureAwait(false);
        }

        private async ValueTask<CopiedPdfValue> CloneNavigationAppearanceStatesDictionary(Dictionary states,
            Dictionary? inheritedResources, bool asynchronous)
        {
            retain(checked(128 + Storage(states.Items.Count, 16))); charge(states.Items.Count);
            var entries = new CopiedPdfEntry[states.Items.Count]; int at = 0;
            foreach (var state in states.Items)
            {
                charge(1);
                if (state.Value is not Reference reference) throw NavigationCopyMalformed();
                var header = asynchronous ? await owner.ReadImportObjectAsync(reference).ConfigureAwait(false) : owner.ReadImportObject(reference);
                if (!header.Stream || header.Value is not Dictionary form) throw NavigationCopyMalformed();
                entries[at++] = new(Bytes(state.Key), CloneNavigationAppearanceReference(reference, form, inheritedResources));
            }
            return new(CopiedPdfKind.Dictionary, entries: entries);
        }

        private CopiedPdfValue CloneNavigationAppearanceReference(Reference source, Dictionary form,
            Dictionary? inheritedResources)
        {
            charge(1); owner.budget.Work(1);
            // Explicit resource scopes are already independent and can retain
            // their ordinary shared Form identity. Missing scopes need a variant
            // even for null resources, to freeze absence against destination maps.
            if (owner.TryGet(form, "Resources", out _)) return Clone(source, 0, CopiedPdfStreamKind.Appearance);
            return ScopedNavigationAppearanceReference(source, inheritedResources, NavigationAppearanceRole.Form);
        }

        private CopiedPdfValue ScopedNavigationAppearanceReference(Reference source,
            Dictionary? inheritedResources, NavigationAppearanceRole role)
        {
            for (var fact = navigationAppearances; fact is not null; fact = fact.Next)
            {
                charge(1);
                if (fact.Source == source && fact.Role == role && ReferenceEquals(fact.Resources, inheritedResources))
                { retain(128); return new(CopiedPdfKind.Reference, target: fact.Target); }
            }

            identity(source.Object, source.Generation, 0);
            if (count >= limits.MaxClosureObjects) throw owner.budget.Limit("MaxClosureObjects");
            GrowNavigationAppearancePending();
            owner.budget.ImportWorkspace(256, workspace); navigationAppearanceWorkspace = checked(navigationAppearanceWorkspace + 256);
            retain(256);
            var target = new CopiedPdfObject(count, role == NavigationAppearanceRole.Form
                ? CopiedPdfStreamKind.Appearance : CopiedPdfStreamKind.None) { SourceObject = source.Object, SourceGeneration = source.Generation };
            navigationAppearances = new(source, inheritedResources, target, role, navigationAppearances);
            pending[count++] = new(source, target, 0);
            return new(CopiedPdfKind.Reference, target: target);
        }

        private void GrowNavigationAppearancePending()
        {
            if (count != pending.Length) return;
            int capacity = (int)Math.Min(Math.Min(limits.MaxClosureObjects, System.Array.MaxLength), Math.Max(4L, 2L * count));
            if (capacity <= count) throw owner.budget.Limit("MaxClosureObjects");
            var storage = Storage(capacity, 48); owner.budget.ImportWorkspace(storage, workspace);
            charge(capacity); var next = new Work[capacity];
            for (int i = 0; i < count; i++) { charge(1); next[i] = pending[i]; }
            long previous = pending.Length == 0 ? 0 : Storage(pending.Length, 48);
            pending = next;
            if (previous != 0) { releaseWorkspace(previous); owner.budget.ReleaseStorage(previous); }
        }

        private bool IsScopedNavigationAppearance(CopiedPdfObject target)
        {
            for (var fact = navigationAppearances; fact is not null; fact = fact.Next)
            { charge(1); if (ReferenceEquals(fact.Target, target)) return true; }
            return false;
        }

        // Finish's nonstream branch calls this before generic Clone. The role
        // follows only the admitted AP/state layer; arbitrary dictionaries do
        // not acquire permission to name appearance streams.
        private async ValueTask<CopiedPdfValue?> CloneNavigationAppearanceValueAsync(Value value,
            CopiedPdfObject target, bool asynchronous)
        {
            NavigationAppearanceCopy? selected = null;
            for (var fact = navigationAppearances; fact is not null; fact = fact.Next)
            { charge(1); if (ReferenceEquals(fact.Target, target)) { selected = fact; break; } }
            if (selected is null) return null;
            if (selected.Role == NavigationAppearanceRole.Form || value is not Dictionary dictionary)
                throw NavigationCopyMalformed();
            return selected.Role == NavigationAppearanceRole.Map
                ? await CloneNavigationAppearanceMapDictionary(dictionary, selected.Resources, asynchronous).ConfigureAwait(false)
                : await CloneNavigationAppearanceStatesDictionary(dictionary, selected.Resources, asynchronous).ConfigureAwait(false);
        }

        private CopiedPdfValue CloneNavigationAppearanceDictionary(Dictionary dictionary, CopiedPdfObject target)
        {
            NavigationAppearanceCopy? selected = null;
            for (var fact = navigationAppearances; fact is not null; fact = fact.Next)
            { charge(1); if (ReferenceEquals(fact.Target, target)) { selected = fact; break; } }
            if (selected is null) return Clone(dictionary, 0, CopiedPdfStreamKind.None);
            if (selected.Role != NavigationAppearanceRole.Form) throw NavigationCopyMalformed();
            // Source had no Resources; do not mutate its cached dictionary or
            // generic identity map when materializing this owned variant.
            if (owner.TryGet(dictionary, "Resources", out _)) throw NavigationCopyMalformed();
            int length = checked(dictionary.Items.Count + 1);
            retain(checked(128 + Storage(length, 16))); charge(length);
            var entries = new CopiedPdfEntry[length]; int at = 0; bool inserted = false;
            foreach (var pair in dictionary.Items)
            {
                charge(1);
                if (!inserted && CompareNavigationResourcesKey(pair.Key) > 0) Insert();
                entries[at++] = new(Bytes(pair.Key), Clone(pair.Value, 0, CopiedPdfStreamKind.None));
            }
            if (!inserted) Insert();
            return new(CopiedPdfKind.Dictionary, entries: entries);

            void Insert()
            {
                payload(9); retain(Storage(9)); charge(9);
                var name = new byte[] { 82, 101, 115, 111, 117, 114, 99, 101, 115 };
                CopiedPdfValue value;
                if (selected.Resources is { } resources) value = Clone(resources, 0, CopiedPdfStreamKind.None);
                else { retain(128); value = new(CopiedPdfKind.Dictionary); }
                entries[at++] = new(name, value); inserted = true;
            }
        }

        private int CompareNavigationResourcesKey(byte[] key)
        {
            const string expected = "Resources";
            for (int i = 0; i < Math.Min(key.Length, expected.Length); i++)
            { charge(1); int order = key[i].CompareTo((byte)expected[i]); if (order != 0) return order; }
            return key.Length.CompareTo(expected.Length);
        }

        private PdfException NavigationCopyMalformed()
            => new("MalformedInput", owner.budget.OperationName, featureId: "PDF-022");

        private void AttachNavigation(CopiedPdfBatch batch)
        {
            batch.Navigation = navigationProjection; batch.NavigationStorage = navigationProjectionStorage;
            batch.NavigationLinks = navigationLinks;
            AttachAnnotations(batch);
            navigationProjection = null; navigationProjectionStorage = 0; navigationLinks = [];
            ClearNavigationAppearanceFacts();
        }

        private void ClearNavigation()
        {
            annotationObjects.Clear(); annotationSlots = [];
            annotationGeometry = annotationDecoded = null;
            navigationProjection = null; navigationLinks = [];
            long released = navigationProjectionStorage; navigationProjectionStorage = 0;
            if (released != 0) releaseRetention(released);
            ClearNavigationAppearanceFacts();
        }

        private void ClearNavigationAppearanceFacts()
        {
            navigationAppearances = null;
            long released = navigationAppearanceWorkspace; navigationAppearanceWorkspace = 0;
            if (released != 0) { releaseWorkspace(released); owner.budget.ReleaseStorage(released); }
        }
    }
}
