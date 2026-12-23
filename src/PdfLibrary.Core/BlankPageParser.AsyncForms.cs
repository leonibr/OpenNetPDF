namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private bool AsyncFormMetadataKey(byte[] key)
        => Matches(key, "Type") || Matches(key, "Subtype") || Matches(key, "FormType")
            || Matches(key,"StructParent") || Matches(key,"StructParents") || Matches(key, "BBox") || Matches(key, "Matrix") || Matches(key, "Resources") || Matches(key, "Group") || Matches(key, "OC") || Matches(key, "PatternType") || Matches(key, "PaintType") || Matches(key, "TilingType") || Matches(key, "XStep") || Matches(key, "YStep");

    private async ValueTask<Reference> FindAsyncTextXObject(Name name, Dictionary? resources, long origin)
    {
        budget.Storage(512, origin);
        Dictionary? objects = null;
        try
        {
            if (resources is null || !TryGet(resources, "XObject", out var value)) throw budget.Malformed(origin);
            objects = RequireDictionary(await ResolveAsyncResourceValue(value).ConfigureAwait(false));
            budget.Work(1, origin);
            if (!objects.Items.TryGetValue(name.Bytes, out var selected) || selected is not Reference reference
                || !TryAsyncEntry(reference.Object, out var entry) || !entry.InUse || entry.Generation != reference.Generation)
                throw budget.Malformed(origin);
            var candidate = await ReadImportObjectAsync(reference).ConfigureAwait(false);
            if (!candidate.Stream || candidate.Value is not Dictionary header || TryGet(header, "PatternType", out _)) throw budget.Malformed(origin);
            return reference;
        }
        finally { objects = null; name = null!; resources = null; budget.ReleaseStorage(512); }
    }

    private async ValueTask<TextFormDefinition> ReadAsyncFormDefinition(Dictionary header, long origin, bool commonValidated = false, Reference? identity = null)
    {
        await AdmitSourceStructureObjectParent(header,identity,true).ConfigureAwait(false);
        await AdmitSourceStructureStreamParent(header,identity,true).ConfigureAwait(false);
        budget.Storage(512, origin);
        Array? box = null, values = null; Dictionary? resources = null;
        var previousResource = currentTransparencyResource;
        try
        {
            _ = EnterTransparencyResourceOrigin(origin, true);
            if (TryGet(header, "PatternType", out _))
            {
                var pattern = await ReadPatternTilingHeaderAsync(header, origin).ConfigureAwait(false);
                _ = await ReadAsyncTextResources(pattern.Resources).ConfigureAwait(false);
                if (importCopier is not null) await importCopier.AdmitFontsAsync(pattern.Resources).ConfigureAwait(false);
                var bounds = (Array)await ResolveAsyncResourceValue(Required(header, "BBox")).ConfigureAwait(false);
                var pLeft = await ScalarAsync(bounds.Items[0]).ConfigureAwait(false); var pBottom = await ScalarAsync(bounds.Items[1]).ConfigureAwait(false);
                var pRight = await ScalarAsync(bounds.Items[2]).ConfigureAwait(false); var pTop = await ScalarAsync(bounds.Items[3]).ConfigureAwait(false);
                budget.Storage(256, origin); return new(pattern.Matrix, pattern.Resources, pLeft, pBottom, pRight, pTop, false, true, pattern.Uncolored);
            }
            if (!commonValidated && ReadAsyncXObjectKind(header, origin)) throw UnsupportedAsyncText(origin);
            if (TryGet(header, "FormType", out var formType))
            {
                if (formType is not Number { Integer: { } value }) throw budget.Malformed(origin);
                if (value != 1) throw UnsupportedAsyncText(origin);
            }
            if (!TryGet(header, "BBox", out var boxValue)
                || await ResolveAsyncResourceValue(boxValue).ConfigureAwait(false) is not Array { Items.Count: 4 } resolvedBox)
                throw budget.Malformed(origin);
            box = resolvedBox;
            var left = await ScalarAsync(box.Items[0]).ConfigureAwait(false);
            var bottom = await ScalarAsync(box.Items[1]).ConfigureAwait(false);
            var right = await ScalarAsync(box.Items[2]).ConfigureAwait(false);
            var top = await ScalarAsync(box.Items[3]).ConfigureAwait(false);
            if (right < left || top < bottom) throw budget.Malformed(origin);
            var matrix = TextMatrix.Identity;
            if (TryGet(header, "Matrix", out var matrixValue))
            {
                if (await ResolveAsyncResourceValue(matrixValue).ConfigureAwait(false) is not Array { Items.Count: 6 } resolvedMatrix)
                    throw budget.Malformed(origin);
                values = resolvedMatrix;
                var a = await ScalarAsync(values.Items[0]).ConfigureAwait(false);
                var b = await ScalarAsync(values.Items[1]).ConfigureAwait(false);
                var c = await ScalarAsync(values.Items[2]).ConfigureAwait(false);
                var d = await ScalarAsync(values.Items[3]).ConfigureAwait(false);
                var e = await ScalarAsync(values.Items[4]).ConfigureAwait(false);
                var f = await ScalarAsync(values.Items[5]).ConfigureAwait(false);
                matrix = new(a, b, c, d, e, f);
            }
            if (TryGet(header, "Resources", out var resourceValue))
            {
                // Explicit null is a wrong known type, never an omitted scope.
                resources = RequireDictionary(await ResolveAsyncResourceValue(resourceValue).ConfigureAwait(false));
                _ = await ReadAsyncTextResources(resourceValue).ConfigureAwait(false);
            }
            if (importCopier is not null) await importCopier.AdmitFontsAsync(resources).ConfigureAwait(false);
            var transparency = TryGet(header, "Group", out var group) && await ReadTransparencyGroupAsync(group, origin, IsParentlessMaskGroup(identity, origin)).ConfigureAwait(false);
            if (transparency) AdmitTransparencyDefinition(identity ?? currentTransparencyResource?.Identity ?? throw budget.Malformed(origin), 1, origin);
            budget.Storage(256, origin);
            string? membership = TryGet(header, "OC", out var optional)
                && await ResolveOptionalValueAsync(optional, origin).ConfigureAwait(false) is not Null
                ? await ReadSourceOptionalMembershipAsync(optional, origin).ConfigureAwait(false) : null;
            try { return new(matrix, resources, left, bottom, right, top, transparency, OptionalMembership: membership,GroupDefinition:transparency?group:null); }
            catch { budget.ReleaseStorage(256); throw; }
        }
        finally { box = values = null; resources = null; header = null!; currentTransparencyResource = previousResource; previousResource = null; budget.ReleaseStorage(512); }

        async ValueTask<double> ScalarAsync(Value value)
        {
            budget.Storage(512, origin);
            try
            {
                budget.Work(1, origin);
                if (await ResolveAsyncResourceValue(value).ConfigureAwait(false) is not Number number || !double.IsFinite(number.Real))
                    throw budget.Malformed(origin);
                return number.Real;
            }
            finally { value = null!; budget.ReleaseStorage(512); }
        }
    }

    private sealed class AsyncTextFormFrame
    {
        internal Reference? Identity;
        internal PdfRedactionImageFormInvocation? ParentRedactionFormInvocation;
        internal AsyncObjectTokens? Parent;
        internal Dictionary? Resources;
        internal TextGraphics Graphics;
        internal TextMatrix Matrix, LineMatrix;
        internal int ParentBaseDepth;
        internal int ParentCompatibilityDepth;
        internal bool ParentPath, ParentClip, MaskSource, ParentInside, TransparencyGroup, ParentUncolored, ParentUncoloredMask;
        internal bool ParentOptionalVisible;
        internal void Clear()
        { Identity = null; Parent = null; ParentRedactionFormInvocation = null; Resources = null; Graphics = default; Matrix = LineMatrix = default; }
    }

    private long AsyncFormCapacityStorage(int capacity)
        => checked(((64L + 512L * capacity + 7) & ~7L) + ((64L + 64L * capacity + 7) & ~7L));

    private void GrowAsyncFormFrames(ref AsyncTextFormFrame?[] frames, ref Reference?[] identities, int count, long origin)
    {
        if (count < frames.Length) return;
        var capacity = (int)Math.Min(Math.Min((long)extractionLimits.MaxFormDepth, System.Array.MaxLength), Math.Max(1L, 2L * frames.Length));
        if (capacity <= count) throw budget.Limit("MaxAccountedStorageBytes", origin);
        var held = AsyncFormCapacityStorage(capacity); budget.Storage(held, origin);
        AsyncTextFormFrame?[]? next = null; Reference?[]? nextIdentities = null;
        try
        {
            next = new AsyncTextFormFrame?[capacity]; nextIdentities = new Reference?[capacity];
            for (var i = 0; i < count; i++) { budget.Work(2, origin); next[i] = frames[i]; nextIdentities[i] = identities[i]; }
            var previous = frames.Length;
            System.Array.Clear(frames); System.Array.Clear(identities);
            frames = next; identities = nextIdentities; next = null; nextIdentities = null;
            if (previous != 0) budget.ReleaseStorage(AsyncFormCapacityStorage(previous));
        }
        catch
        {
            if (next is not null) System.Array.Clear(next); if (nextIdentities is not null) System.Array.Clear(nextIdentities);
            next = null; nextIdentities = null; budget.ReleaseStorage(held); throw;
        }
    }

    private bool SameAsyncFormMetadata(Dictionary first, Dictionary second, long origin)
        => SameAsyncFormField(first, second, "Type", origin) && SameAsyncFormField(first, second, "Subtype", origin)
            && SameAsyncFormField(first, second, "FormType", origin) && SameAsyncFormField(first, second, "BBox", origin)
            && SameAsyncFormField(first, second, "Matrix", origin) && SameAsyncFormField(first, second, "Resources", origin) && SameAsyncFormField(first, second, "Group", origin)
            && SameAsyncFormField(first, second, "PatternType", origin) && SameAsyncFormField(first, second, "PaintType", origin)
            && SameAsyncFormField(first, second, "TilingType", origin) && SameAsyncFormField(first, second, "XStep", origin)
            && SameAsyncFormField(first, second, "YStep", origin);

    private bool SameAsyncFormField(Dictionary first, Dictionary second, string name, long origin)
    {
        budget.Storage(512, origin); byte[]? key = null; Value? left = null, right = null;
        try
        {
            key = new byte[name.Length];
            for (var i = 0; i < key.Length; i++) { budget.Work(1, origin); key[i] = (byte)name[i]; }
            var foundLeft = first.Items.TryGetValue(key, out left); var foundRight = second.Items.TryGetValue(key, out right);
            return foundLeft == foundRight && (!foundLeft || SameAsyncFormValue(left!, right!, origin, 0));
        }
        finally { key = null; left = right = null; budget.ReleaseStorage(512); }
    }

    private bool SameAsyncFormValue(Value left, Value right, long origin, int depth)
    {
        budget.Storage(512, origin); long traversal = 0;
        try
        {
            budget.Work(1, origin);
            if (depth > budget.Limits.MaxDirectNesting || left.GetType() != right.GetType()) return false;
            if (left is Null) return true;
            if (left is Number or Reference or Boolean) return left.Equals(right);
            if (left is Name name) return Bytes(name.Bytes, ((Name)right).Bytes);
            if (left is Text text) return Bytes(text.Bytes, ((Text)right).Bytes);
            if (left is Array array)
            {
                var other = (Array)right;
                if (array.Items.Count != other.Items.Count) return false;
                for (var i = 0; i < array.Items.Count; i++)
                    if (!SameAsyncFormValue(array.Items[i], other.Items[i], origin, depth + 1)) return false;
                return true;
            }
            if (left is Dictionary dictionary)
            {
                var other = (Dictionary)right;
                if (dictionary.Items.Count != other.Items.Count) return false;
                // Explicit bounded SortedDictionary traversal inventory before
                // constructing its SortedSet stack; no uncharged enumerator.
                long levels = 0, nodes = (long)dictionary.Items.Count + 1;
                while (nodes > 1) { budget.Work(1, origin); nodes = (nodes + 1) / 2; levels++; }
                var held = checked(128L + ((64L + 16L * levels + 7) & ~7L));
                budget.Storage(held, origin); traversal = held;
                foreach (var pair in dictionary.Items)
                {
                    budget.Work(1, origin);
                    if (!other.Items.TryGetValue(pair.Key, out var value) || !SameAsyncFormValue(pair.Value, value, origin, depth + 1)) return false;
                }
                return true;
            }
            return false;
        }
        finally { left = right = null!; if (traversal != 0) budget.ReleaseStorage(traversal); budget.ReleaseStorage(512); }

        bool Bytes(byte[] first, byte[] second)
        {
            if (first.Length != second.Length) return false;
            for (var i = 0; i < first.Length; i++) { budget.Work(1, origin); if (first[i] != second[i]) return false; }
            return true;
        }
    }
}
