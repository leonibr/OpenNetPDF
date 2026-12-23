namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed class OptionalContentBinding(string id, bool group, string key)
    {
        internal string Id = id;
        internal readonly bool Group = group;
        internal readonly string Key = key;
        internal int Object;
    }
    private readonly record struct OptionalRebind(OptionalContentBinding Binding, string Id);
    private int optionalBindingSerial;

    internal void AppendOptionalContent(object identity, string? membershipId, bool end, CancellationToken token)
    {
        if (!end) ArgumentNullException.ThrowIfNull(membershipId);
        using var operation = PatternOperation.Begin(this, end ? "EndOptionalContent" : "BeginOptionalContent", token, AuthorizationAccess.General);
        var surface = ResolveDrawingSurface(identity);
        OptionalContentBinding? binding = null;
        bool newBinding = false;
        VectorCommand command = default;
        try
        {
            if (end)
            {
                RequireStructureOptionalEnd(surface, operation);
                if (surface.OptionalContentDepth == 0) throw new InvalidOperationException("No optional-content marker is open.");
            }
            else
            {
                var found = FindOptionalIdentity(optionalContent, membershipId!, operation.Charge);
                if (found.Id is null) throw new ArgumentException("Unknown optional-content identity.", nameof(membershipId));
                RequireCapacity(options.MaxOptionalContentDepth, (long)surface.OptionalContentDepth + 1, "MaxOptionalContentDepth", operation.Name);
                long markers = VisitOptionalCommands(null, operation.Charge);
                RequireCapacity(options.MaxOptionalContentNodes, optionalContentNodes + markers + 1, "MaxOptionalContentNodes", operation.Name);
                for (var existing = surface.Content?.First; existing is not null && binding is null; existing = existing.Next)
                for (int i = 0; i < existing.Count; i++)
                {
                    operation.Charge(1); var current = existing.Commands[i].OptionalContent;
                    if (current is not null && OptionalIdEqual(current.Id, found.Id, operation.Charge)) { binding = current; break; }
                }
                if (binding is null)
                {
                    if (optionalBindingSerial == int.MaxValue) throw ContentLimit("MaxOptionalContentNodes", operation.Name);
                    operation.Reserve(512);
                    string key = PatternScopeKey(surface, "Properties", "AMOC", optionalBindingSerial + 1, operation.Charge);
                    binding = new(found.Id, found.Group, key);
                    newBinding = true;
                }
            }
            RequireCapacity(options.MaxContentCommandsPerPage, DrawingCommandCount(surface) + 1, "MaxContentCommandsPerPage", operation.Name);
            operation.Reserve((surface.Content is null ? 512 : 0) + (surface.Content?.Last is null || surface.Content.Last.Count == 32 ? 8192 : 0));
            var content = surface.Content ?? new PageContent();
            var chunk = content.Last is null || content.Last.Count == 32 ? new CommandChunk() : content.Last;
            command = new(end ? VectorOperator.OptionalEnd : VectorOperator.OptionalBegin, 0, 0, default, 0, 0, 0, 0,
                ResourceKey: binding?.Key, OptionalContent: binding);
            command = PreparePatternCommand(surface, command, operation.Charge, operation.Name);
            AdmitAuthoredPatternAppend(surface, command, operation.Charge, operation.Name);
            using var revisions=StageStructureContentRevision(surface,operation.Charge,operation.Check,operation.Name);
            operation.Check(); operation.Commit();
            if (chunk != content.Last)
            { if (content.Last is null) content.First = chunk; else content.Last.Next = chunk; content.Last = chunk; }
            chunk.Commands[chunk.Count++] = command; content.Count++;
            if (surface.Content is null && surface is Page) contentPageCount++;
            surface.Content = content; CommitPatternCellData(surface, command);
            revisions?.Apply();
            surface.UsesOptionalContent = true;
            surface.OptionalContentDepth += end ? -1 : 1;
            if (newBinding) optionalBindingSerial++;
        }
        finally { binding = null; command = default; }
    }

    private static bool OptionalIdEqual(string left, string right, Action<long> charge)
    {
        charge(1); if (left.Length != right.Length) return false;
        for (int i = 0; i < left.Length; i++) { charge(1); if (left[i] != right[i]) return false; }
        return true;
    }

    private static (string? Id, bool Group) FindOptionalIdentity(PdfOptionalContent? graph, string id, Action<long> charge)
    {
        if (graph is null) return default;
        foreach (var group in graph.Groups) { charge(1); if (OptionalIdEqual(group.Id, id, charge)) return (group.Id, true); }
        foreach (var membership in graph.Memberships) { charge(1); if (OptionalIdEqual(membership.Id, id, charge)) return (membership.Id, false); }
        return default;
    }

    private long VisitOptionalCommands(Action<OptionalContentBinding>? visit, Action<long> charge)
    {
        long count = 0;
        for (int i = 0; i < pageCount; i++) Visit(pages[i]);
        for (var group = transparencyGroups; group is not null; group = group.Next) { charge(1); Visit(group); }
        for (var pattern = patterns; pattern is not null; pattern = pattern.Next) { charge(1); Visit(pattern); }
        count += VisitOptionalObjectBindings(visit, charge);
        return count;
        void Visit(DrawingSurface surface)
        {
            charge(1);
            for (var chunk = surface.Content?.First; chunk is not null; chunk = chunk.Next)
            for (int i = 0; i < chunk.Count; i++)
            {
                charge(1);
                if (chunk.Commands[i].OptionalContent is { } binding) { count++; visit?.Invoke(binding); }
            }
        }
    }

    private OptionalRebind[] StageOptionalRebindings(PdfOptionalContent candidate, PatternOperation operation, out long storage)
    {
        long count = VisitOptionalCommands(null, operation.Charge);
        if (count > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", operation.Name);
        storage = ImportArrayStorage((int)count, 16); operation.Reserve(storage);
        var result = new OptionalRebind[(int)count]; int at = 0;
        try
        {
            VisitOptionalCommands(binding =>
            {
                var found = FindOptionalIdentity(candidate, binding.Id, operation.Charge);
                if (found.Id is null || found.Group != binding.Group)
                    throw new InvalidOperationException("The graph removes a retained optional-content reference.");
                result[at++] = new(binding, found.Id);
            }, operation.Charge);
            return result;
        }
        catch { Array.Clear(result); throw; }
    }

    private void RequireOptionalContentBalance(Action<long> charge)
    {
        for (int i = 0; i < pageCount; i++) { charge(1); Require(pages[i]); }
        for (var group = transparencyGroups; group is not null; group = group.Next) { charge(1); Require(group); }
        for (var pattern = patterns; pattern is not null; pattern = pattern.Next) { charge(1); Require(pattern); }
        static void Require(DrawingSurface surface)
        { if (surface.OptionalContentDepth != 0) throw new InvalidOperationException("Optional-content markers must be balanced before saving."); }
    }

    private void RequireNoInertOptionalContentActivation(Action<long> charge)
    {
        for (int i = 0; i < pageCount; i++)
        {
            charge(1);
            if (pages[i].Copied?.HasInertOptionalContent == true)
                throw new InvalidOperationException("The graph would activate retained formerly inert optional content.");
            foreach (var slot in pages[i].AnnotationOrder)
            { charge(1); if (slot.Annotation?.InertOptionalContent == true) throw new InvalidOperationException("The graph would activate retained formerly inert annotation content."); }
        }
        RequireNoInertOptionalNavigation(navigationLinks, charge);
    }

    private static void RequireNoInertOptionalNavigation(NavigationPageLinks? links, Action<long> charge, Page[]? pendingPages = null)
    {
        for (var page = links; page is not null; page = page.Next)
        {
            charge(1);
            if (page.Page.Index < 0)
            {
                bool pending = false;
                if (pendingPages is not null)
                    foreach (var candidate in pendingPages)
                    { charge(1); if (ReferenceEquals(candidate, page.Page)) { pending = true; break; } }
                if (!pending) continue;
            }
            foreach (var link in page.Links)
            {
                charge(1);
                if (link.HasInertOptionalContent)
                    throw new InvalidOperationException("The graph would activate a retained formerly inert link appearance or membership.");
                if (link.Native is null || link.OptionalContent is not null) continue;
                foreach (var entry in CopiedDereference(link.Native, charge).Entries)
                {
                    charge(1);
                    if (CopiedKey(entry.Name, "OC", charge) && CopiedDereference(entry.Value, charge).Kind != CopiedPdfKind.Null)
                        throw new InvalidOperationException("The graph would activate a retained formerly inert link membership.");
                }
            }
        }
    }
}
