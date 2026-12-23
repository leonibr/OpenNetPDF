namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private sealed record AuthoredOccurrence(DrawingSurface Surface, CommandChunk Chunk, int Index);

    private PdfContentEditReport EditNestedAuthoredContent(PatternOperation operation, ContentSelectionKey key,
        PdfContentElement element, string? text, PdfImage? image, PdfPathGeometry? geometry, CancellationToken token)
    {
        using var context = new ContentInventoryContext(this, operation, key.Page, token);
        var ancestors = new List<AuthoredOccurrence>();
        var groups = new List<GroupRecording>();
        context.Storage(1024);
        DrawingSurface surface = key.Page;
        int initial = ContentRootInitialOrdinal(context);
        var inheritedText = new EditTextState(null, Scale: 1, Matrix: EditTextMatrix.Identity, LineMatrix: EditTextMatrix.Identity);
        var inheritedMatrix = PathEditMatrix.Identity;
        if (key.Page.Copied is { } native)
        {
            byte[] program = ReadContentInventoryProgram(context, native.Contents);
            using var tokens = new ContentInventoryTokens(context, program);
            while (true)
            {
                var tokenValue = tokens.Next(); if (tokenValue.Text.Length == 0) break;
                if (tokens.IsValue(tokenValue)) _ = tokens.Read(tokenValue); else { context.Command(); initial++; }
            }
            if (element.Kind == PdfContentElementKind.Text)
                _ = RewriteCopiedRootText(context, native, null, "", 0, out inheritedText, stateOnly: true);
            inheritedMatrix = ReadRootPathFinalMatrix(context, native);
        }
        var pageMatrix = new PathEditMatrix(key.Page.Scale.X, 0, 0, key.Page.Scale.Y,
            key.Page.Scale.TranslateX, key.Page.Scale.TranslateY);
        inheritedMatrix = inheritedMatrix.Then(pageMatrix);
        long retained = 0, generated = 0;
        long generation = checked(key.Page.EditGeneration + 1);
        context.Storage(128); var report = new PdfContentEditReport(key.Page.Index, 1);
        ImageEditReplacement? imagePlan = null;
        try
        {
            for (int depth = 0; depth < key.RootScopeDepth; depth++) context.Enter(0);
            for (int depth = key.RootScopeDepth; depth < element.InvocationPath.Count - 1; depth++)
            {
                context.Enter(element.InvocationPath[depth]);
                var call = Find(surface, element.InvocationPath[depth], initial, inheritedMatrix, out inheritedMatrix);
                context.Grow(ancestors, ancestors.Count + 1); ancestors.Add(call);
                surface = call.Chunk.Commands[call.Index].Group!; initial = 0;
            }
            if (surface is not GroupRecording leaf || !ReferenceEquals(surface, key.Program))
                throw new InvalidOperationException("The selected authored Form changed.");
            // The completed original group remains independently owned. Only the
            // private candidate's membership and command lists can be mutated.
            context.Storage(1024);
            var staging = new Page(key.Page.Width, key.Page.Height)
            { Content = leaf.Content, Fonts = leaf.Fonts, Images = CloneImages(leaf.Images), DefaultColors = leaf.DefaultColors };
            var selection = new ContentSelectionKey { Owner = this, Page = staging, Program = key.Program, Resources = key.Resources,
                Ordinal = key.Ordinal, Copied = null, Content = leaf.Content, Geometry = null, OptionalIdentity = contentOptionalIdentity,
                CommandCount = leaf.Content?.Count ?? 0, StampCount = 0, Defaults = leaf.DefaultColors,
                AuthoredText = key.AuthoredText, AuthoredChunk = key.AuthoredChunk, AuthoredIndex = key.AuthoredIndex };
            using var leafContext = new ContentInventoryContext(this, operation, staging, token);
            PageContent candidateContent;
            if (element.Kind == PdfContentElementKind.Text)
            {
                var plan = StageAuthoredTextEdit(operation, selection, text!, token, inheritedText);
                Generated(plan.Run.EditShow!.Length);
                retained = checked(retained + plan.Storage);
                candidateContent = CloneContent(leaf.Content!, plan.Chunk, plan.Index,
                    plan.Chunk.Commands[plan.Index] with { Text = plan.Run }, 0);
            }
            else if (element.Kind == PdfContentElementKind.Image)
            {
                var previous = key.AuthoredChunk!.Commands[key.AuthoredIndex];
                if (previous.Operator != VectorOperator.Image || previous.Image is null) throw context.Malformed();
                imagePlan = image is null ? null : StageImageEditReplacement(leafContext, image, previous.Image.Image.OptionalContentIdentity);
                if (imagePlan is not null)
                {
                    retained = checked(retained + imagePlan.Storage);
                    if (imagePlan.NewMembership is { } membership)
                    {
                        if (imagePlan.PreviousMembership is null) staging.Images = membership;
                        else imagePlan.PreviousMembership.Next = membership;
                        imagePlan.NewMembership = null; imagePlan.PreviousMembership = null;
                    }
                }
                var command = imagePlan is null ? previous with { Operator = VectorOperator.ImageState, Image = null, ResourceKey = null }
                    : previous with { Image = imagePlan.Use, ResourceKey = imagePlan.Membership.ResourceKey };
                Span<char> fragment = stackalloc char[256];
                Generated(FormatImageCommand(command, fragment));
                candidateContent = CloneContent(leaf.Content!, key.AuthoredChunk, key.AuthoredIndex, command, 0);
                if (imagePlan is null) candidateContent.NativeExtraCommands--;
            }
            else
            {
                var construction = geometry is null ? null : CopyPathEditGeometry(leafContext, geometry);
                Generated(PathEditConstructionBytes(leafContext, construction)
                    + (construction is null ? 2 : CommandPaintBytes(key.AuthoredChunk!.Commands[key.AuthoredIndex])));
                var plan = StageAuthoredPathEdit(leafContext, selection, construction, inheritedMatrix);
                candidateContent = plan.Content; retained = checked(retained + plan.Storage);
            }
            staging.Content = candidateContent;
            long delta = checked(candidateContent.Count + candidateContent.NativeExtraCommands
                + candidateContent.ExecutedGroupCommands - DrawingCommandCount(leaf));
            RequireCapacity(options.MaxContentBytesPerStream, CountTextEditAuthoredBytes(leafContext, null, null),
                "MaxContentBytesPerStream", operation.Name);
            var replacement = CloneGroup(leaf, candidateContent, staging.Images);
            Span<char> ancestorFragment = stackalloc char[512];
            for (int i = ancestors.Count - 1; i >= 0; i--)
            {
                var parent = ancestors[i];
                var previous = parent.Chunk.Commands[parent.Index];
                var resourceKey = NewGroupKey(parent.Surface);
                var command = previous with { Group = replacement, ResourceKey = resourceKey };
                Generated(FormatCommand(command, ancestorFragment));
                var content = CloneContent(parent.Surface.Content!, parent.Chunk, parent.Index,
                    command, delta);
                if (parent.Surface is GroupRecording group) replacement = CloneGroup(group, content, CloneImages(group.Images));
                else candidateContent = content;
            }
            RequireCapacity(options.MaxContentCommandsPerPage, checked(DrawingCommandCount(key.Page) + delta),
                "MaxContentCommandsPerPage", operation.Name);
            RequireImageEditObjectCapacity(operation, checked(groups.Count + (imagePlan?.AdditionalImageObjects ?? 0)));
            long pageBytes = CountTextEditAuthoredBytes(context, null, null, candidateContent: candidateContent);
            if (UsePatternPageScope(key.Page) && key.Page.Copied is { } copied)
                pageBytes = checked(pageBytes + ReadContentInventoryProgram(context, copied.Contents).Length);
            RequireCapacity(options.MaxContentBytesPerStream, pageBytes, "MaxContentBytesPerStream", operation.Name);
            operation.Check();
            GroupRecording? groupHead = transparencyGroups;
            int groupCount = groups.Count;
            foreach (var group in groups) { context.Work(); group.Next = groupHead; groupHead = group; }
            ancestors.Clear(); ancestors.Capacity = 0; groups.Clear(); groups.Capacity = 0;
            operation.CommitRetained(retained);
            PublishContentImageReplacement(staging, imagePlan);
            transparencyGroups = groupHead; transparencyGroupCount += groupCount;
            key.Page.Content = candidateContent; key.Page.EditGeneration = generation;
            // Selections can still hold the old root chunks. Keep that storage
            // accounted conservatively for the remaining builder lifetime.
            liveStorage -= imagePlan?.ReplacedStorage ?? 0;
            transparencyPageDeclared = true;
            return report;
        }
        finally { ancestors.Clear(); groups.Clear(); }

        void Generated(long amount)
        {
            generated = checked(generated + amount);
            RequireCapacity(options.MaxContentEditReplacementBytes, generated, "MaxContentEditReplacementBytes", operation.Name);
        }

        PageImage? CloneImages(PageImage? source)
        {
            PageImage? first = null, last = null;
            for (var entry = source; entry is not null; entry = entry.Next)
            {
                context.Work(); context.Storage(512); retained += 512;
                var copy = new PageImage(entry.Use, entry.ResourceKey)
                { NativeOccurrences = entry.NativeOccurrences, PreserveUnused = entry.PreserveUnused };
                if (last is null) first = copy; else last.Next = copy; last = copy;
            }
            return first;
        }
        PageContent CloneContent(PageContent source, CommandChunk selected, int index, VectorCommand command, long delta)
        {
            context.Storage(512); retained += 512;
            var result = new PageContent { Count = source.Count, NativeExtraCommands = source.NativeExtraCommands,
                ExecutedGroupCommands = checked(source.ExecutedGroupCommands + delta), TransparencyInvocations = source.TransparencyInvocations,
                TransparencyDepth = source.TransparencyDepth, Depth = source.Depth, MaximumDepth = source.MaximumDepth };
            for (var chunk = source.First; chunk is not null; chunk = chunk.Next)
            {
                context.Work(); context.Storage(8192); retained += 8192;
                var next = new CommandChunk { Count = chunk.Count };
                for (int i = 0; i < chunk.Count; i++) { context.Work(); next.Commands[i] = ReferenceEquals(chunk, selected) && i == index ? command : chunk.Commands[i]; }
                if (result.Last is null) result.First = next; else result.Last.Next = next; result.Last = next;
            }
            return result;
        }
        GroupRecording CloneGroup(GroupRecording source, PageContent content, PageImage? memberships)
        {
            RequireCapacity(options.MaxContentBytesPerStream,
                CountTextEditAuthoredBytes(context, null, null, candidateContent: content), "MaxContentBytesPerStream", operation.Name);
            RequireCapacity(options.MaxTransparencyGroups, checked((long)transparencyGroupCount + copiedTransparencyGroups + groups.Count + 1),
                "MaxTransparencyGroups", operation.Name);
            context.Storage(2560); retained += 2560;
            var copy = source with { Id = checked(transparencyGroupCount + groups.Count + 1), Content = content,
                Images = memberships, Object = 0, ObjectBytes = 0, Used = false, Next = null, Handle = null };
            copy.Handle = new(this, copy); copy.ExecutedCommands = DrawingCommandCount(copy);
            copy.ColorFree = PatternColorFree(content, context.Work);
            context.Grow(groups, groups.Count + 1); groups.Add(copy); return copy;
        }
        AuthoredOccurrence Find(DrawingSurface source, int target, int start, PathEditMatrix inherited, out PathEditMatrix placement)
        {
            var matrices = new List<PathEditMatrix>(); context.Storage(128); var current = inherited;
            try
            {
                for (var chunk = source.Content?.First; chunk is not null; chunk = chunk.Next)
                for (int i = 0; i < chunk.Count; i++)
                {
                    context.Work(); var command = chunk.Commands[i];
                    if (command.Operator is VectorOperator.Move or VectorOperator.Line or VectorOperator.Curve or VectorOperator.Close)
                        context.Segment();
                    int count = ContentAuthoredOperatorCount(context, command);
                    for (int j = 0; j < count; j++) context.Command();
                    if (command.Operator == VectorOperator.SaveState) { context.Grow(matrices, matrices.Count + 1); matrices.Add(current); }
                    else if (command.Operator == VectorOperator.RestoreState)
                    { if (matrices.Count == 0) throw context.Malformed(); current = matrices[^1]; matrices.RemoveAt(matrices.Count - 1); }
                    else if (command.Operator == VectorOperator.Transform)
                        current = new PathEditMatrix((double)command.X, (double)command.Y, (double)command.X2,
                            (double)command.Y2, (double)command.X3, (double)command.Y3).Then(current);
                    if (command.Operator == VectorOperator.Group && start + 2 == target)
                    {
                        placement = new PathEditMatrix((double)command.X, (double)command.Y, (double)command.X2,
                            (double)command.Y2, (double)command.X3, (double)command.Y3).Then(current);
                        context.Storage(128); return new(source, chunk, i);
                    }
                    start = checked(start + count);
                }
                throw new InvalidOperationException("The selected authored Form invocation changed.");
            }
            finally { matrices.Clear(); }
        }
        string NewGroupKey(DrawingSurface source)
        {
            for (int serial = 1; ; serial = checked(serial + 1))
            {
                context.Work(128);
                context.Storage(256);
                string value = "AMOccurrenceGroup" + serial.ToString(System.Globalization.CultureInfo.InvariantCulture);
                bool collision = false;
                for (var chunk = source.Content?.First; !collision && chunk is not null; chunk = chunk.Next)
                for (int i = 0; i < chunk.Count; i++)
                { context.Work(); if (chunk.Commands[i].ResourceKey is { } existing && OptionalIdEqual(value, existing, context.Work)) collision = true; }
                if (source is Page { Copied: { } copied })
                    foreach (var entry in CopiedResourceEntries(copied.Resources, "XObject", context.Work))
                    { context.Work(); if (CopiedKey(entry.Name, value, context.Work)) collision = true; }
                if (!collision) return value;
            }
        }
    }

    private int ContentAuthoredOperatorCount(ContentInventoryContext context, VectorCommand command)
    {
        if (command.Paragraph is { } paragraph) return checked((int)ParagraphNativeCommands(paragraph));
        if (command.Text is { } run)
            return run.Shaped is { } shaped ? checked(12 + 2 * shaped.Glyphs.Length)
                : checked(6 + (run.EditShow is null ? 1 : ContentInventoryOperatorCount(context, run.EditShow)));
        Span<char> buffer = stackalloc char[512];
        int length = command.Operator == VectorOperator.Image ? FormatImageCommand(command, buffer) : FormatCommand(command, buffer);
        context.Storage(128 + 2L * length); context.Work(length);
        return ContentInventoryOperatorCount(context, new string(buffer[..length]));
    }
}
