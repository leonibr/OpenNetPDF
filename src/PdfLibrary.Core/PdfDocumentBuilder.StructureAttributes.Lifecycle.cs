namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private static long NextStructureAttributeRevision(long? stored, Action<long> work, Func<string, Exception> unsupported,
        PdfStructureAttributeAttachmentsInfo? attributes=null,PdfStructureAttributeClassAttachmentsInfo? classes=null)
    {
        work(1); long current = stored ?? 0;
        if (current < 0) throw new InvalidOperationException("Invalid retained structure revision.");
        if (current == long.MaxValue) throw unsupported("I46-structure-attribute-revision");
        long next=current+1;
        if(attributes is not null)foreach(var entry in attributes.Entries){work(1);if(entry.EffectiveRevision!=current&&entry.EffectiveRevision==next)throw unsupported("I46-structure-attribute-revision");}
        if(classes is not null)foreach(var entry in classes.Entries){work(1);if(entry.EffectiveRevision!=current&&entry.EffectiveRevision==next)throw unsupported("I46-structure-attribute-revision");}
        return next;
    }

    private static bool SameStructureAttributeClass(PdfStructureAttributeClassInfo left, PdfStructureAttributeClassInfo right,
        Action<long> reserve, Action<long> work)
    {
        if (left.IsArray != right.IsArray || left.AttributeObjects.Count != right.AttributeObjects.Count) return false;
        if (!StructureAttributeResolution.Same(left.ClassName, right.ClassName, work)) return false;
        for (int i = 0; i < left.AttributeObjects.Count; i++) {
            work(1); var first = left.AttributeObjects[i]; var second = right.AttributeObjects[i];
            if (first.Owner != second.Owner) return false;
            for (int slot = 0; slot < StructureAttributeResolution.PropertyCount; slot++) {
                work(1); var key = (PdfStructureAttributeProperty)slot;
                if (StructureAttributeResolution.Owner(key) != first.Owner) continue;
                reserve(128);
                if (!StructureAttributeResolution.Same(StructureAttributeResolution.Stored(first, key), StructureAttributeResolution.Stored(second, key), work)) return false;
            }
        }
        // This proves full stored definition equality, not role/inheritance or
        // destination semantic compatibility. The caller validates those too.
        return true;
    }

    // Run once per occurrence layer, against SOURCE-current header bindings,
    // before revision increments. Root numbers here are semantic element indices.
    private static bool[] CollectStructureAttributeHeaderClosure(int[] rootByElement, IReadOnlyList<int?>[] headers,
        bool[] current, int[] selectedRoots, Action<long> reserve, Action<long> work, Action<int> chargeNodes,
        Func<string, Exception> limit)
    {
        int count = rootByElement.Length;
        if (headers.Length != count || current.Length != count) throw new InvalidOperationException("Mismatched header dependency ownership.");
        T[] Array<T>(int length, int size) {
            if (length < 0 || length > System.Array.MaxLength) throw limit("MaxAccountedStorageBytes");
            chargeNodes(length); reserve(checked(96L + (long)length * size)); work(length); return new T[length];
        }
        var needed = Array<bool>(count, sizeof(bool)); var first = Array<int>(count, sizeof(int));
        var next = Array<int>(count, sizeof(int)); var pending = Array<int>(count, sizeof(int)); int queued = 0;
        for (int i = 0; i < count; i++) { work(1); first[i] = -1; next[i] = -1; }
        for (int i = count - 1; i >= 0; i--) {
            work(1); int root = rootByElement[i];
            if ((uint)root >= (uint)count || rootByElement[root] != root) throw new InvalidOperationException("Invalid retained header root.");
            next[i] = first[root]; first[root] = i;
        }
        foreach (int root in selectedRoots) { work(1); AddRoot(root); }
        for (int at = 0; at < queued; at++) {
            work(1); int element = pending[at]; if (!current[element]) continue;
            foreach (int? target in headers[element]) {
                chargeNodes(1); work(1);
                if (target is not { } index || (uint)index >= (uint)count) throw new InvalidOperationException("A current header dependency is unbound.");
                AddRoot(rootByElement[index]);
            }
        }
        return needed;
        void AddRoot(int root) {
            work(1);
            if ((uint)root >= (uint)count || rootByElement[root] != root) throw new InvalidOperationException("Invalid retained header root.");
            if (needed[root]) return; needed[root] = true;
            for (int item = first[root]; item >= 0; item = next[item]) {
                work(1); if (queued == pending.Length) throw new InvalidOperationException("Duplicate header closure ownership."); pending[queued++] = item;
            }
        }
    }
}
