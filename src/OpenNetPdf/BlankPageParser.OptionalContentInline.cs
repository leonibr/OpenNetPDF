namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private int inlineSourcePage = -1;
    private Value? inlineSourceContents;
    private InlineSourceContext? inlineSourceContexts;
    private InlineSourceSlot? inlineSourceSlots;
    private InlineSourceUse? inlineSourceUses;
    private InlineObjectSlot? inlineObjectSlots;
    private void ClearInlineSourceState()
    {
        inlineSourcePage = -1; inlineSourceContents = null; inlineSourceContexts = null;
        inlineSourceSlots = null; inlineSourceUses = null; inlineObjectSlots = null;
        importCopier?.ForgetInlineSourceUses();
    }
    private sealed record InlineObjectSlot(Reference Owner, string Slot, Dictionary Dictionary, InlineObjectSlot? Next);
    private Value? CanonicalizeOptionalObjectSlot(Reference owner, string slot, Value? value)
    {
        if (sourceOptionalContent is not { Active: true } context || value is not Dictionary dictionary) return value;
        for (var existing = inlineObjectSlots; existing is not null; existing = existing.Next)
        {
            budget.Work(1);
            if (existing.Owner == owner && string.Equals(existing.Slot, slot, StringComparison.Ordinal)) return existing.Dictionary;
        }
        context.Node(); context.Reserve(128); budget.Work(1);
        inlineObjectSlots = new(owner, slot, dictionary, inlineObjectSlots); return dictionary;
    }

    private sealed class InlineSourceContext(TextProgram state, Value program, bool form, InlineSourceContext? next)
    {
        internal readonly TextProgram State = state;
        internal Value Program = program;
        internal bool Form = form;
        internal bool Pattern;
        internal int Ordinal;
        internal InlineSourceFrame? Frames;
        internal readonly InlineSourceContext? Next = next;
    }
    private sealed record InlineSourceFrame(Value Program, bool Form, bool Pattern, int Ordinal, InlineSourceFrame? Previous);
    private sealed record InlineSourceSlot(Value Program, bool Form, bool Pattern, int Ordinal, Dictionary Dictionary, InlineSourceSlot? Next);
    private sealed record InlineSourceUse(int PageIndex, InlineSourceSlot Slot, Dictionary? Resources, InlineSourceUse? Next);

    private void BeginInlineSourcePage(int pageIndex, Value? contents)
    {
        inlineSourcePage = pageIndex; inlineSourceContents = contents;
        inlineSourceContexts = null;
    }
    private InlineSourceContext? InlineSourceProgram(TextProgram state, Value? root = null, bool formRoot = false)
    {
        if (sourceOptionalContent is not { Active: true } context) return null;
        for (var item = inlineSourceContexts; item is not null; item = item.Next)
        { budget.Work(1); if (ReferenceEquals(item.State, state)) return item; }
        Value? program = formRoot ? root : inlineSourceContents ?? root;
        if (program is null or Null) return null;
        context.Reserve(128); var created = new InlineSourceContext(state, program, formRoot, inlineSourceContexts);
        if (formRoot && program is Reference reference)
            for (var pattern = sourcePatternDefinitions; pattern is not null; pattern = pattern.Next)
            {
                budget.Work(1);
                if (pattern.Stream == reference && pattern.Kind == 1 && pattern.Type == 1) { created.Pattern = true; break; }
            }
        inlineSourceContexts = created; return created;
    }
    private void InlineSourceOperator(TextProgram state, Value?[] operands, int count, string name, Dictionary? resources)
    {
        var program = InlineSourceProgram(state);
        if (program is null) return;
        budget.Work(1);
        if (program.Ordinal == int.MaxValue) throw budget.Limit("MaxContentOperatorsPerPage");
        int ordinal = program.Ordinal++;
        if (name is not ("BDC" or "DP") || count != 2 || operands[0] is not Name tag
            || !Matches(tag.Bytes, "OC") || operands[1] is not Dictionary dictionary) return;
        InlineSourceSlot? selected = null;
        for (var slot = inlineSourceSlots; slot is not null; slot = slot.Next)
        {
            budget.Work(1);
            if (slot.Ordinal == ordinal && slot.Form == program.Form && OptionalSameIdentity(slot.Program, program.Program))
            { selected = slot; break; }
        }
        if (selected is null)
        {
            var context = sourceOptionalContent!;
            context.Node(); context.Reserve(128);
            selected = new(program.Program, program.Form, program.Pattern, ordinal, dictionary, inlineSourceSlots);
            inlineSourceSlots = selected;
        }
        // This precedes membership admission, so repeated parsing of one Form
        // literal supplies precisely the same native direct identity.
        operands[1] = selected.Dictionary;
        if (importCopier is null || importSelection is null) return;
        bool copied = false;
        foreach (int page in importSelection) { budget.Work(1); if (page == inlineSourcePage) copied = true; }
        if (!copied) return;
        for (var use = inlineSourceUses; use is not null; use = use.Next)
        {
            budget.Work(1);
            if (use.PageIndex == inlineSourcePage && ReferenceEquals(use.Slot, selected) && ReferenceEquals(use.Resources, resources)) return;
        }
        var ownerContext = sourceOptionalContent!; ownerContext.Node(); ownerContext.Reserve(96);
        inlineSourceUses = new(inlineSourcePage, selected, resources, inlineSourceUses);
    }
    private void InlineSourceEnterForm(TextProgram state, Reference reference, bool pattern)
    {
        var program = InlineSourceProgram(state);
        if (program is null) return;
        sourceOptionalContent!.Reserve(96); budget.Work(1);
        program.Frames = new(program.Program, program.Form, program.Pattern, program.Ordinal, program.Frames);
        program.Program = reference; program.Form = true; program.Pattern = pattern; program.Ordinal = 0;
    }
    private void InlineSourceExitForm(TextProgram state)
    {
        var program = InlineSourceProgram(state);
        if (program?.Frames is not { } frame) return;
        budget.Work(1); program.Program = frame.Program; program.Form = frame.Form; program.Pattern = frame.Pattern;
        program.Ordinal = frame.Ordinal; program.Frames = frame.Previous;
    }

    private sealed partial class ImportCopier
    {
        private CopiedOptionalInlineBinding[] optionalInlineBindings = [];
        private long optionalInlineBindingStorage;
        private long optionalInlineSnapshotNativeNodes, optionalInlineSnapshotNativeTextBytes;
        private InlineSourceUse? capturedInlineHead;
        internal void ForgetInlineSourceUses() => capturedInlineHead = null;
        private void ClearOptionalInlineBindings()
        {
            optionalInlineBindings = []; capturedInlineHead = null; optionalInlineBindingStorage = 0;
            optionalInlineSnapshotNativeNodes = optionalInlineSnapshotNativeTextBytes = 0;
        }

        private void CaptureOptionalInlineBindings()
        {
            if (owner.sourceOptionalContent is not { Active: true } context || ReferenceEquals(capturedInlineHead, owner.inlineSourceUses)) return;
            int adding = 0;
            for (var use = owner.inlineSourceUses; use is not null && !ReferenceEquals(use, capturedInlineHead); use = use.Next)
            {
                charge(1);
                foreach (var member in context.Members)
                { charge(1); if (ReferenceEquals(member.Identity, use.Slot.Dictionary)) { adding++; break; } }
            }
            if (adding == 0) { capturedInlineHead = owner.inlineSourceUses; return; }
            int length = checked(optionalInlineBindings.Length + adding);
            retain(Storage(length, IntPtr.Size)); charge(length);
            optionalInlineBindingStorage += Storage(length, IntPtr.Size);
            var next = new CopiedOptionalInlineBinding[length];
            for (int i = 0; i < optionalInlineBindings.Length; i++) { charge(1); next[i] = optionalInlineBindings[i]; }
            int at = optionalInlineBindings.Length;
            for (var use = owner.inlineSourceUses; use is not null && !ReferenceEquals(use, capturedInlineHead); use = use.Next)
            {
                charge(1); int memberIndex = -1;
                for (int i = 0; i < context.Members.Count; i++)
                { charge(1); if (ReferenceEquals(context.Members[i].Identity, use.Slot.Dictionary)) { memberIndex = i; break; } }
                if (memberIndex < 0) continue;
                var memberValue = optionalMembers[memberIndex];
                long beforeNodes = optionalNativeNodes, beforeText = optionalNativeTextBytes;
                var kind = use.Slot.Form ? CopiedPdfStreamKind.Form : CopiedPdfStreamKind.ContentRoot;
                if (use.Slot.Pattern) kind = CopiedPdfStreamKind.None;
                if (use.Slot.Form && use.Slot.Program is Reference programReference)
                {
                    // Tiling bodies are admitted by the same private text/Form
                    // driver, while their pending stream role may still be None.
                    for (var fact = patternPayloadFacts; fact is not null; fact = fact.Next)
                    { charge(1); if (fact.Reference == programReference) { kind = CopiedPdfStreamKind.None; break; } }
                    for (int n = 0; n < count; n++)
                    {
                        charge(1);
                        if (pending[n].Source == programReference && pending[n].Target.StreamKind == CopiedPdfStreamKind.TilingPattern)
                        { kind = CopiedPdfStreamKind.None; break; }
                    }
                }
                var programValue = Clone(use.Slot.Program, 0, kind);
                var resourceValue = Clone(use.Resources, 0, CopiedPdfStreamKind.None);
                optionalInlineSnapshotNativeNodes = checked(optionalInlineSnapshotNativeNodes + optionalNativeNodes - beforeNodes);
                optionalInlineSnapshotNativeTextBytes = checked(optionalInlineSnapshotNativeTextBytes + optionalNativeTextBytes - beforeText);
                retain(128); next[at++] = new(use.PageIndex, programValue, resourceValue, use.Slot.Ordinal, memberValue);
                optionalInlineBindingStorage = checked(optionalInlineBindingStorage + 128
                    + InlineSnapshotStorage(programValue) + InlineSnapshotStorage(resourceValue));
            }
            var previous = optionalInlineBindings;
            optionalInlineBindings = next; capturedInlineHead = owner.inlineSourceUses;
            if (previous.Length != 0)
            { long bytes = Storage(previous.Length, IntPtr.Size); previous = null!; releaseRetention(bytes); optionalInlineBindingStorage -= bytes; }
        }


        private sealed class InlineSnapshotFrame(CopiedPdfValue value, InlineSnapshotFrame? next)
        { internal CopiedPdfValue? Value = value; internal readonly InlineSnapshotFrame? Next = next; }
        private long InlineSnapshotStorage(CopiedPdfValue value)
        {
            InlineSnapshotFrame? pending = null; long total = 0, held = 0;
            try
            {
                Push(value);
                while (pending is not null)
                {
                    charge(1); var frame = pending; pending = frame.Next;
                    var current = frame.Value!; frame.Value = null; owner.budget.ReleaseStorage(64); held -= 64;
                    total = checked(total + 128);
                    if (current.Kind is CopiedPdfKind.Name or CopiedPdfKind.String
                        || current.Kind == CopiedPdfKind.Number && current.Bytes.Length != 0)
                        total = checked(total + Storage(current.Bytes.Length));
                    if (current.Kind == CopiedPdfKind.Array)
                    {
                        total = checked(total + Storage(current.Items.Length, 8));
                        foreach (var child in current.Items) { charge(1); Push(child); }
                    }
                    if (current.Kind == CopiedPdfKind.Dictionary)
                    {
                        total = checked(total + Storage(current.Entries.Length, 16));
                        foreach (var entry in current.Entries)
                        { charge(1); total = checked(total + Storage(entry.Name.Length)); Push(entry.Value); }
                    }
                }
                return total;
            }
            finally
            {
                while (pending is not null) { pending.Value = null; pending = pending.Next; }
                if (held != 0) owner.budget.ReleaseStorage(held);
            }
            void Push(CopiedPdfValue child)
            { owner.budget.Storage(64); held += 64; pending = new(child, pending); }
        }
    }
}
