namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private PdfOptionalContent? savedOptionalContent;
    private string[]? optionalOutputKeys;
    private int[]? optionalOutputNumbers;
    private long[]? optionalOutputBytes;
    private int[]? optionalOutputSlots;
    private int optionalOutputCount;
    private OptionalOutputFrame[]? optionalOutputFrames;
    private long optionalOutputStorage, optionalOutputFrameStorage;
    private int optionalOutputRoot, optionalOutputDepth = -1;
    private bool optionalOutputPrepared;
    private SaveStringValue optionalOutputString;

    private enum OptionalOutputKind
    {
        Object, Catalog, Group, Membership, Configuration, Usage, Application,
        Creator, Language, Export, View, Print, Zoom, User, PageElement,
        Groups, Configurations, Applications, References, Names, Texts, Radio,
        Order, OrderNode, Expression, Categories, Text, Name, Literal, Reference, Real,
        NativeValue, NativeName
    }

    private struct OptionalOutputFrame
    {
        internal OptionalOutputKind Kind;
        internal object? Data;
        internal CopiedPdfValue? Native;
        internal int Stage, Index, Offset, ExtraIndex, SourceIndex;
        internal long Number;
        internal double Real;
    }

    private int NumberOptionalContentInventory(int nextObject, Action<long> charge, string operation)
    {
        ReleaseOptionalContentPlan();
        var graph = optionalContent;
        if (graph is null || !nativeOptionalCatalogActive && graph.Groups.Count == 0 && graph.Memberships.Count == 0 && graph.Configurations.Count == 0)
            return nextObject;
        charge(1);
        long names = checked((long)graph.Groups.Count + graph.Memberships.Count);
        if (names >= Array.MaxLength) throw ContentLimit("MaxIndirectObjects", operation);
        try
        {
            int count = (int)names;
            ReserveOptionalOutput(checked(ImportArrayStorage(count, IntPtr.Size)
                + ImportArrayStorage(count, sizeof(int)) + ImportArrayStorage(count + 1, sizeof(long))
                + ImportArrayStorage(count + 1, sizeof(int))), operation);
            charge(checked(4L * count + 2));
            optionalOutputKeys = new string[count]; optionalOutputNumbers = new int[count];
            optionalOutputBytes = new long[count + 1];
            optionalOutputSlots = new int[count + 1]; optionalOutputCount = 1;
            savedOptionalContent = graph; optionalOutputRoot = nextObject;
            long next = checked((long)nextObject + 1);
            PrepareOptionalNativeOutput(charge, operation);
            for (int i = 0; i < count; i++)
            {
                charge(1);
                optionalOutputKeys[i] = i < graph.Groups.Count ? graph.Groups[i].Id : graph.Memberships[i - graph.Groups.Count].Id;
                var native = FindNativeOptionalDefinition(optionalOutputKeys[i], charge);
                if (native is { Kind: CopiedPdfKind.Reference, Target: { } target })
                {
                    if (target.SaveObject <= 0) throw new InvalidOperationException("A retained optional-content object was not numbered.");
                    optionalOutputNumbers[i] = target.SaveObject;
                }
                else
                {
                    RequireCapacity(options.MaxIndirectObjects, next, "MaxIndirectObjects", operation);
                    if (next >= int.MaxValue) throw ContentLimit("MaxIndirectObjects", operation);
                    optionalOutputNumbers[i] = (int)next++;
                    optionalOutputSlots[optionalOutputCount++] = i + 1;
                }
            }
            // Sort only borrowed ID references and their numbers; never compare records.
            for (int i = count / 2 - 1; i >= 0; i--) SiftOptionalOutput(i, count, charge);
            for (int end = count - 1; end > 0; end--) { SwapOptionalOutput(0, end, charge); SiftOptionalOutput(0, end, charge); }
            RequireCapacity(options.MaxIndirectObjects, next - 1, "MaxIndirectObjects", operation);
            if (next > int.MaxValue) throw ContentLimit("MaxIndirectObjects", operation);
            return (int)next;
        }
        catch { ReleaseOptionalContentPlan(); throw; }
    }

    private void SwapOptionalOutput(int left, int right, Action<long> charge)
    {
        charge(1);
        (optionalOutputKeys![left], optionalOutputKeys[right]) = (optionalOutputKeys[right], optionalOutputKeys[left]);
        (optionalOutputNumbers![left], optionalOutputNumbers[right]) = (optionalOutputNumbers[right], optionalOutputNumbers[left]);
    }

    private void SiftOptionalOutput(int root, int length, Action<long> charge)
    {
        while ((long)root * 2 + 1 < length)
        {
            charge(1); int child = root * 2 + 1;
            if (child + 1 < length && CompareOptionalOutputIds(optionalOutputKeys![child], optionalOutputKeys[child + 1], charge) < 0) child++;
            if (CompareOptionalOutputIds(optionalOutputKeys![root], optionalOutputKeys[child], charge) >= 0) return;
            SwapOptionalOutput(root, child, charge); root = child;
        }
    }

    private static int CompareOptionalOutputIds(string left, string right, Action<long> charge)
    { charge(checked(1L + left.Length + right.Length)); return string.CompareOrdinal(left, right); }

    private int OptionalContentObject(string id, Action<long> charge)
    {
        var keys = optionalOutputKeys ?? throw new InvalidOperationException("Optional-content inventory was not numbered.");
        int low = 0, high = keys.Length - 1;
        while (low <= high)
        {
            charge(1); int middle = low + (high - low) / 2;
            int comparison = CompareOptionalOutputIds(id, keys[middle], charge);
            if (comparison == 0) return optionalOutputNumbers![middle];
            if (comparison < 0) high = middle - 1; else low = middle + 1;
        }
        throw new InvalidOperationException("An admitted optional-content reference is missing.");
    }

    private void ReserveOptionalOutput(long bytes, string operation)
    {
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, bytes, "MaxAccountedStorageBytes", operation);
        liveStorage += bytes; optionalOutputStorage += bytes;
    }

    private void PushOptionalOutput(OptionalOutputFrame value, Action<long> charge, string operation)
    {
        EnsureOptionalOutputCapacity(optionalOutputDepth + 2, charge, operation);
        optionalOutputFrames![++optionalOutputDepth] = value;
    }

    private void EnsureOptionalOutputCapacity(int required, Action<long> charge, string operation)
    {
        if (required > (optionalOutputFrames?.Length ?? 0))
        {
            if (optionalOutputPrepared) throw new InvalidOperationException("Frozen optional-content frames are insufficient.");
            long ceiling = Math.Min(Array.MaxLength, (long)options.MaxOptionalContentDepth + 16);
            int capacity = (int)Math.Min(ceiling, Math.Max(required, 2L * (optionalOutputFrames?.Length ?? 8)));
            if (capacity < required) throw ContentLimit("MaxOptionalContentDepth", operation);
            long bytes = ImportArrayStorage(capacity, System.Runtime.CompilerServices.Unsafe.SizeOf<OptionalOutputFrame>());
            charge(2L * capacity); ReserveOptionalOutput(bytes, operation);
            var replacement = new OptionalOutputFrame[capacity];
            var previous = optionalOutputFrames;
            if (previous is not null) Array.Copy(previous, replacement, optionalOutputDepth + 1);
            long released = optionalOutputFrameStorage;
            optionalOutputFrames = replacement; replacement = null!;
            previous = null;
            optionalOutputFrameStorage = bytes;
            liveStorage -= released; optionalOutputStorage -= released;
        }
    }

    private void ClearOptionalOutputFrames()
    {
        optionalOutputString = default;
        while (optionalOutputDepth >= 0) optionalOutputFrames![optionalOutputDepth--] = default;
        ClearOptionalNativeOutput();
    }

    private void StartOptionalOutput(int slot, Action<long> charge, string operation)
    {
        ClearOptionalOutputFrames();
        PushOptionalOutput(new() { Kind = OptionalOutputKind.Object, Index = slot }, charge, operation);
    }

    private void PreflightOptionalContentObjects(Action<long> charge, string operation)
    {
        if (savedOptionalContent is null || optionalOutputPrepared) return;
        ReservePatternWriter(operation);
        bool previousDryRun = saveLinearizationDryRun; saveLinearizationDryRun = true;
        try
        {
            Span<char> buffer = stackalloc char[384];
            for (int i = 0; i < optionalOutputCount; i++)
            {
                charge(1); StartOptionalOutput(i, charge, operation); long bytes = 0;
                for (int n = NextOptionalOutput(buffer, charge, operation); n != 0; n = NextOptionalOutput(buffer, charge, operation))
                { if (n < 0) bytes = checked(bytes + CountSaveString(TakeSaveString(ref optionalOutputString), charge));
                  else { charge(n); bytes = checked(bytes + n); } }
                optionalOutputBytes![i] = bytes;
            }
            PreflightNativeOptionalBodies(charge, operation);
            optionalOutputPrepared = true;
        }
        finally { saveLinearizationDryRun = previousDryRun; ClearOptionalOutputFrames(); liveStorage -= PatternWriterScratch; }
    }

    private void EmitOptionalContentObjects(long[] offsets, Func<long> position, TextFragment emit, Action<long> charge)
    {
        if (savedOptionalContent is null) return;
        if (!optionalOutputPrepared) throw new InvalidOperationException("Optional-content output was not prepared.");
        ReservePatternWriter("Save");
        try
        {
            Span<char> buffer = stackalloc char[384];
            for (int i = 0; i < optionalOutputCount; i++)
            {
                int number = checked(optionalOutputRoot + i); offsets[number] = position();
                StartOptionalOutput(i, charge, "Save");
                for (int n = NextOptionalOutput(buffer, charge, "Save"); n != 0; n = NextOptionalOutput(buffer, charge, "Save"))
                { EmitSaveFragment(n, buffer, TakeSaveString(ref optionalOutputString), emit, charge); }
                if (position() - offsets[number] != optionalOutputBytes![i]) throw new InvalidOperationException("Optional-content output inventory mismatch.");
            }
        }
        finally { ClearOptionalOutputFrames(); liveStorage -= PatternWriterScratch; }
    }

    private async ValueTask WriteOptionalContentObjectsAsync(BlankAsyncWriter writer, long[] offsets)
    {
        bool reserved = false; Action<long>? charge = null;
        try
        {
            if (savedOptionalContent is null) return;
            if (!optionalOutputPrepared) throw new InvalidOperationException("Optional-content output was not prepared.");
            ReservePatternWriter("SaveAsync"); reserved = true; charge = writer.ChargeGeometry;
            for (int i = 0; i < optionalOutputCount; i++)
            {
                int number = checked(optionalOutputRoot + i); offsets[number] = writer.BytesWritten;
                StartOptionalOutput(i, charge, "SaveAsync");
                for (int n = NextOptionalOutput(writer.Characters!, charge, "SaveAsync"); n != 0;
                    n = NextOptionalOutput(writer.Characters!, charge, "SaveAsync"))
                {
                    await WriteSaveFragmentAsync(n, TakeSaveString(ref optionalOutputString), writer).ConfigureAwait(false);
                }
                if (writer.BytesWritten - offsets[number] != optionalOutputBytes![i]) throw new InvalidOperationException("Optional-content output inventory mismatch.");
            }
        }
        finally
        {
            ClearOptionalOutputFrames(); charge = null; offsets = null!; writer = null!;
            if (reserved) liveStorage -= PatternWriterScratch;
        }
    }

    private void EmitOptionalContentCatalog(TextFragment emit, Action<long> charge)
    {
        if (optionalOutputRoot == 0) return;
        Span<char> buffer = stackalloc char[64];
        int n = AppendLinearizationObjectReference(buffer, Append(buffer, 0, " /OCProperties "), optionalOutputRoot);
        charge(n); emit(buffer[..n]);
    }

    private async ValueTask WriteOptionalContentCatalogAsync(BlankAsyncWriter writer)
    {
        try
        {
            if (optionalOutputRoot == 0) return;
            int n = AppendLinearizationObjectReference(writer.Characters!, Append(writer.Characters!, 0, " /OCProperties "), optionalOutputRoot);
            writer.ChargeGeometry(n);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, n))).ConfigureAwait(false);
        }
        finally { writer = null!; }
    }

    private static OptionalOutputFrame OptionalValue(OptionalOutputKind kind, object? data = null)
        => new() { Kind = kind, Data = data };
    private static OptionalOutputFrame OptionalLiteral(string text) => OptionalValue(OptionalOutputKind.Literal, text);
    private static OptionalOutputFrame OptionalReal(double value) => new() { Kind = OptionalOutputKind.Real, Real = value };

    private int NextOptionalOutput(Span<char> buffer, Action<long> charge, string operation)
    {
        optionalOutputString = default;
        const string hex = "0123456789ABCDEF";
        while (optionalOutputDepth >= 0)
        {
            charge(4);
            // Reserve the next child before taking an interior reference. A grow
            // must not refund an array still held by the current frame reference.
            if (!optionalOutputPrepared) EnsureOptionalOutputCapacity(optionalOutputDepth + 4, charge, operation);
            ref var frame = ref optionalOutputFrames![optionalOutputDepth];
            switch (frame.Kind)
            {
                case OptionalOutputKind.Object:
                    if (frame.Stage++ == 0) return Append(buffer, AppendLinearizationObjectNumber(buffer, 0, optionalOutputRoot + frame.Index), " 0 obj\n");
                    if (frame.Stage == 2)
                    {
                        var child = OptionalModelOutput(optionalOutputSlots![frame.Index], charge);
                        PushOptionalOutput(child, charge, operation); continue;
                    }
                    frame = default; optionalOutputDepth--; return Append(buffer, 0, "\nendobj\n");
                case OptionalOutputKind.Text:
                    optionalOutputString = new(Text: (string)frame.Data!);
                    frame = default; optionalOutputDepth--; return -1;
                case OptionalOutputKind.NativeValue:
                    if (optionalNativeDepth < 0)
                    {
                        optionalNativeFrames![0] = new() { Value = (CopiedPdfValue)frame.Data! };
                        optionalNativeDepth = 0;
                    }
                    int rawCount = NextCopiedFragment(optionalNativeFrames!, ref optionalNativeDepth, 0, buffer, charge, out optionalOutputString);
                    if (optionalNativeDepth < 0) { frame = default; optionalOutputDepth--; }
                    if (rawCount != 0) return rawCount;
                    continue;
                case OptionalOutputKind.NativeName:
                    if (frame.Stage++ == 0) return Append(buffer, 0, "/");
                    var rawName = (byte[])frame.Data!;
                    int nameLength = 0;
                    WriteCopiedBytes(rawName, ref frame.Offset, buffer, ref nameLength, true, charge);
                    if (frame.Offset == rawName.Length) { frame = default; optionalOutputDepth--; }
                    if (nameLength != 0) return nameLength;
                    continue;
                case OptionalOutputKind.Name:
                    if (frame.Stage++ == 0) return Append(buffer, 0, "/");
                    var name = (string)frame.Data!;
                    if (frame.Offset < name.Length)
                    {
                        int n = 0;
                        while (frame.Offset < name.Length && n <= buffer.Length - 3)
                        {
                            charge(1); char value = name[frame.Offset++];
                            if (value == 0 || value > 255) throw new InvalidOperationException("A native PDF name was not admitted.");
                            if (value is >= '!' and <= '~' && value is not ('#' or '%' or '(' or ')' or '/' or '<' or '>' or '[' or ']' or '{' or '}'))
                                buffer[n++] = value;
                            else { buffer[n++] = '#'; buffer[n++] = hex[value >> 4]; buffer[n++] = hex[value & 15]; }
                        }
                        return n;
                    }
                    frame = default; optionalOutputDepth--; continue;
                case OptionalOutputKind.Literal:
                    var literal = (string)frame.Data!; frame = default; optionalOutputDepth--;
                    return Append(buffer, 0, literal);
                case OptionalOutputKind.Reference:
                    long number = frame.Number; frame = default; optionalOutputDepth--;
                    return AppendLinearizationObjectReference(buffer, 0, checked((int)number));
                case OptionalOutputKind.Real:
                    double real = frame.Real; frame = default; optionalOutputDepth--;
                    return NavigationNumberData.Format(real, buffer, charge);
                case OptionalOutputKind.Expression:
                    var expression = (PdfOptionalContentExpression)frame.Data!;
                    if (expression is PdfOptionalContentGroupExpression leaf)
                    { frame = new() { Kind = OptionalOutputKind.Reference, Number = OptionalContentObject(leaf.GroupId, charge) }; continue; }
                    if (frame.Stage++ == 0) return Append(buffer, 0, expression is PdfOptionalContentNot ? "[/Not"
                        : expression is PdfOptionalContentAnd ? "[/And" : expression is PdfOptionalContentOr ? "[/Or"
                        : throw new InvalidOperationException("An optional-content expression was not admitted."));
                    PdfOptionalContentExpression? operand = expression switch
                    {
                        PdfOptionalContentNot negation => frame.Index++ == 0 ? negation.Operand : null,
                        PdfOptionalContentAnd conjunction => frame.Index < conjunction.Operands.Count ? conjunction.Operands[frame.Index++] : null,
                        PdfOptionalContentOr disjunction => frame.Index < disjunction.Operands.Count ? disjunction.Operands[frame.Index++] : null,
                        _ => throw new InvalidOperationException("An optional-content expression was not admitted.")
                    };
                    if (operand is not null)
                    { PushOptionalOutput(OptionalValue(OptionalOutputKind.Expression, operand), charge, operation); return Append(buffer, 0, " "); }
                    frame = default; optionalOutputDepth--; return Append(buffer, 0, " ]");
                case OptionalOutputKind.OrderNode:
                    if (frame.Data is PdfOptionalContentOrderGroup group)
                    { frame = new() { Kind = OptionalOutputKind.Reference, Number = OptionalContentObject(group.GroupId, charge) }; continue; }
                    var folder = frame.Data as PdfOptionalContentOrderFolder
                        ?? throw new InvalidOperationException("An optional-content folder was not admitted.");
                    if (frame.Stage == 0) { frame.Stage = 1; return Append(buffer, 0, "["); }
                    if (frame.Stage == 1)
                    {
                        frame.Stage = 2;
                        if (folder.Label is { } label)
                        { PushOptionalOutput(OptionalValue(OptionalOutputKind.Text, label), charge, operation); return Append(buffer, 0, " "); }
                    }
                    if (frame.Index < folder.Children.Count)
                    {
                        var child = folder.Children[frame.Index++];
                        PushOptionalOutput(OptionalValue(OptionalOutputKind.OrderNode, child), charge, operation); return Append(buffer, 0, " ");
                    }
                    frame = default; optionalOutputDepth--; return Append(buffer, 0, " ]");
                default:
                    if (IsOptionalOutputList(frame.Kind))
                    {
                        if (frame.Stage++ == 0) return Append(buffer, 0, "[");
                        if (OptionalOutputItem(ref frame, charge, out var item))
                        { PushOptionalOutput(item, charge, operation); return Append(buffer, 0, " "); }
                        frame = default; optionalOutputDepth--; return Append(buffer, 0, " ]");
                    }
                    if (frame.Stage++ == 0) return Append(buffer, 0, "<<");
                    while (frame.Index < OptionalOutputFieldCount(frame.Kind))
                    {
                        charge(1);
                        int field = frame.Index++;
                        string key; OptionalOutputFrame child;
                        if (TryPreservedOptionalConfigurationField(frame, field, charge, out key, out child))
                        {
                            if (child.Data is null) continue;
                            PushOptionalOutput(child, charge, operation);
                            return Append(buffer, 0, key);
                        }
                        if (!OptionalOutputField(frame, field, out key, out child)) continue;
                        BindOptionalNativeChild(frame, key, ref child, charge);
                        PushOptionalOutput(child, charge, operation);
                        return Append(buffer, 0, key);
                    }
                    if (NextOptionalNativeExtra(ref frame, charge, out var extra))
                    {
                        PushOptionalOutput(OptionalValue(OptionalOutputKind.NativeValue, extra.Value), charge, operation);
                        PushOptionalOutput(OptionalLiteral(" "), charge, operation);
                        PushOptionalOutput(OptionalValue(OptionalOutputKind.NativeName, extra.Name), charge, operation);
                        return Append(buffer, 0, " ");
                    }
                    frame = default; optionalOutputDepth--; return Append(buffer, 0, " >>");
            }
        }
        return 0;
    }

    private static bool IsOptionalOutputList(OptionalOutputKind kind) => kind is OptionalOutputKind.Groups
        or OptionalOutputKind.Configurations or OptionalOutputKind.Applications or OptionalOutputKind.References
        or OptionalOutputKind.Names or OptionalOutputKind.Texts or OptionalOutputKind.Radio or OptionalOutputKind.Order
        or OptionalOutputKind.Categories;

    private bool OptionalOutputItem(ref OptionalOutputFrame frame, Action<long> charge, out OptionalOutputFrame item)
    {
        item = default; int at = frame.Index;
        switch (frame.Kind)
        {
            case OptionalOutputKind.Groups:
                if (at >= savedOptionalContent!.Groups.Count) return false;
                item = new() { Kind = OptionalOutputKind.Reference, Number = OptionalContentObject(savedOptionalContent.Groups[at].Id, charge) }; break;
            case OptionalOutputKind.Configurations:
                var configurations = (IReadOnlyList<PdfOptionalContentConfiguration>)frame.Data!;
                if (at >= configurations.Count) return false;
                item = OptionalValue(OptionalOutputKind.Configuration, configurations[at]); break;
            case OptionalOutputKind.Applications:
                var applications = (IReadOnlyList<PdfOptionalContentUsageApplication>)frame.Data!;
                if (at >= applications.Count) return false;
                item = OptionalValue(OptionalOutputKind.Application, applications[at]); break;
            case OptionalOutputKind.Radio:
                var radio = (IReadOnlyList<IReadOnlyList<string>>)frame.Data!;
                if (at >= radio.Count) return false;
                item = OptionalValue(OptionalOutputKind.References, radio[at]); break;
            case OptionalOutputKind.Order:
                var order = (IReadOnlyList<PdfOptionalContentOrderNode>)frame.Data!;
                if (at >= order.Count) return false;
                item = OptionalValue(OptionalOutputKind.OrderNode, order[at]); break;
            case OptionalOutputKind.Categories:
                var application = (PdfOptionalContentUsageApplication)frame.Data!;
                if (at >= (long)application.Categories.Count + application.UnknownSourceCategories.Count) return false;
                item = at < application.Categories.Count ? OptionalLiteral(application.Categories[at] switch
                {
                    PdfOptionalContentUsageCategory.View => "/View", PdfOptionalContentUsageCategory.Print => "/Print",
                    PdfOptionalContentUsageCategory.Export => "/Export", PdfOptionalContentUsageCategory.Zoom => "/Zoom",
                    PdfOptionalContentUsageCategory.User => "/User", PdfOptionalContentUsageCategory.Language => "/Language",
                    _ => throw new InvalidOperationException("A usage category was not admitted.")
                }) : OptionalValue(OptionalOutputKind.Name, application.UnknownSourceCategories[at - application.Categories.Count]); break;
            default:
                var strings = (IReadOnlyList<string>)frame.Data!;
                if (at >= strings.Count) return false;
                item = frame.Kind == OptionalOutputKind.References
                    ? new() { Kind = OptionalOutputKind.Reference, Number = OptionalContentObject(strings[at], charge) }
                    : OptionalValue(frame.Kind == OptionalOutputKind.Texts ? OptionalOutputKind.Text : OptionalOutputKind.Name, strings[at]); break;
        }
        BindOptionalNativeListItem(frame, at, ref item, charge);
        frame.Index++; return true;
    }

    private static int OptionalOutputFieldCount(OptionalOutputKind kind) => kind switch
    {
        OptionalOutputKind.Catalog => 3, OptionalOutputKind.Group => 4, OptionalOutputKind.Membership => 4,
        OptionalOutputKind.Configuration => 11, OptionalOutputKind.Usage => 8,
        OptionalOutputKind.Application => 3, OptionalOutputKind.Creator or OptionalOutputKind.Language
            or OptionalOutputKind.Print or OptionalOutputKind.Zoom or OptionalOutputKind.User => 2,
        OptionalOutputKind.Export or OptionalOutputKind.View or OptionalOutputKind.PageElement => 1,
        _ => throw new InvalidOperationException("An optional-content dictionary kind was not planned.")
    };

    private static bool OptionalOutputField(OptionalOutputFrame frame, int field, out string key, out OptionalOutputFrame child)
    {
        key = ""; child = default;
        switch (frame.Kind)
        {
            case OptionalOutputKind.Catalog:
                var graph = (PdfOptionalContent)frame.Data!;
                if (field == 0) { key = " /OCGs "; child = OptionalValue(OptionalOutputKind.Groups); }
                else if (field == 1) { key = " /D "; child = OptionalValue(OptionalOutputKind.Configuration, graph.DefaultConfiguration); }
                else { key = " /Configs "; child = OptionalValue(OptionalOutputKind.Configurations, graph.Configurations); }
                return true;
            case OptionalOutputKind.Group:
                var group = (PdfOptionalContentGroup)frame.Data!;
                if (field == 0) { key = " /Type "; child = OptionalLiteral("/OCG"); }
                else if (field == 1) { key = " /Name "; child = OptionalValue(OptionalOutputKind.Text, group.Name); }
                else if (field == 2) { key = " /Intent "; child = OptionalValue(OptionalOutputKind.Names, group.Intents); }
                else { if (group.Usage is null) return false; key = " /Usage "; child = OptionalValue(OptionalOutputKind.Usage, group.Usage); }
                return true;
            case OptionalOutputKind.Membership:
                var membership = (PdfOptionalContentMembership)frame.Data!;
                if (field == 0) { key = " /Type "; child = OptionalLiteral("/OCMD"); }
                else if (field == 1) { key = " /OCGs "; child = OptionalValue(OptionalOutputKind.References, membership.GroupIds); }
                else if (field == 2)
                {
                    key = " /P "; child = OptionalLiteral(membership.Policy switch
                    {
                        PdfOptionalContentPolicy.AnyOn => "/AnyOn", PdfOptionalContentPolicy.AllOn => "/AllOn",
                        PdfOptionalContentPolicy.AnyOff => "/AnyOff", PdfOptionalContentPolicy.AllOff => "/AllOff",
                        _ => throw new InvalidOperationException("A visibility policy was not admitted.")
                    });
                }
                else { if (membership.Expression is null) return false; key = " /VE "; child = OptionalValue(OptionalOutputKind.Expression, membership.Expression); }
                return true;
            case OptionalOutputKind.Configuration:
                var configuration = (PdfOptionalContentConfiguration)frame.Data!;
                switch (field)
                {
                    case 0: if (configuration.Name is null) return false; key = " /Name "; child = OptionalValue(OptionalOutputKind.Text, configuration.Name); break;
                    case 1: if (configuration.Creator is null) return false; key = " /Creator "; child = OptionalValue(OptionalOutputKind.Text, configuration.Creator); break;
                    case 2: key = " /BaseState "; child = OptionalLiteral(configuration.BaseState switch { PdfOptionalContentBaseState.On => "/ON", PdfOptionalContentBaseState.Off => "/OFF", PdfOptionalContentBaseState.Unchanged => "/Unchanged", _ => throw new InvalidOperationException("A base state was not admitted.") }); break;
                    case 3: key = " /ON "; child = OptionalValue(OptionalOutputKind.References, configuration.OnGroupIds); break;
                    case 4: key = " /OFF "; child = OptionalValue(OptionalOutputKind.References, configuration.OffGroupIds); break;
                    case 5: key = " /Intent "; child = OptionalValue(OptionalOutputKind.Names, configuration.Intents); break;
                    case 6: key = " /AS "; child = OptionalValue(OptionalOutputKind.Applications, configuration.UsageApplications); break;
                    case 7: key = " /Order "; child = OptionalValue(OptionalOutputKind.Order, configuration.Order); break;
                    case 8: key = " /RBGroups "; child = OptionalValue(OptionalOutputKind.Radio, configuration.RadioButtonGroups); break;
                    case 9: key = " /Locked "; child = OptionalValue(OptionalOutputKind.References, configuration.LockedGroupIds); break;
                    case 10: key = " /ListMode "; child = OptionalLiteral(configuration.ListMode == PdfOptionalContentListMode.AllPages ? "/AllPages" : "/VisiblePages"); break;
                    default: return false;
                }
                return true;
            case OptionalOutputKind.Application:
                var application = (PdfOptionalContentUsageApplication)frame.Data!;
                if (field == 0)
                {
                    key = " /Event "; child = OptionalLiteral(application.Event switch
                    {
                        PdfOptionalContentEvent.View => "/View", PdfOptionalContentEvent.Print => "/Print",
                        PdfOptionalContentEvent.Export => "/Export",
                        _ => throw new InvalidOperationException("A usage event was not admitted.")
                    });
                }
                else if (field == 1) { key = " /OCGs "; child = OptionalValue(OptionalOutputKind.References, application.GroupIds); }
                else { key = " /Category "; child = OptionalValue(OptionalOutputKind.Categories, application); }
                return true;
            default:
                return OptionalUsageOutputField(frame, field, out key, out child);
        }
    }

    private static bool OptionalUsageOutputField(OptionalOutputFrame frame, int field, out string key, out OptionalOutputFrame child)
    {
        var usage = (PdfOptionalContentUsage)frame.Data!; key = ""; child = default;
        switch (frame.Kind)
        {
            case OptionalOutputKind.Usage:
                OptionalOutputKind kind;
                switch (field)
                {
                    case 0: if (usage.Creator is null) return false; key = " /CreatorInfo "; kind = OptionalOutputKind.Creator; break;
                    case 1: if (usage.Language is null) return false; key = " /Language "; kind = OptionalOutputKind.Language; break;
                    case 2: if (usage.ExportState is null) return false; key = " /Export "; kind = OptionalOutputKind.Export; break;
                    case 3: if (usage.ViewState is null) return false; key = " /View "; kind = OptionalOutputKind.View; break;
                    case 4: if (usage.PrintState is null && usage.PrintSubtype is null) return false; key = " /Print "; kind = OptionalOutputKind.Print; break;
                    case 5: if (usage.MinimumZoom is null && usage.MaximumZoom is null) return false; key = " /Zoom "; kind = OptionalOutputKind.Zoom; break;
                    case 6: if (usage.UserType is null) return false; key = " /User "; kind = OptionalOutputKind.User; break;
                    default: if (usage.PageElementSubtype is null) return false; key = " /PageElement "; kind = OptionalOutputKind.PageElement; break;
                }
                child = OptionalValue(kind, usage); return true;
            case OptionalOutputKind.Creator:
                key = field == 0 ? " /Creator " : " /Subtype ";
                child = OptionalValue(field == 0 ? OptionalOutputKind.Text : OptionalOutputKind.Name, field == 0 ? usage.Creator : usage.CreatorSubtype); return true;
            case OptionalOutputKind.Language:
                key = field == 0 ? " /Lang " : " /Preferred ";
                child = field == 0 ? OptionalValue(OptionalOutputKind.Text, usage.Language) : OptionalLiteral(usage.PreferredLanguage ? "/ON" : "/OFF"); return true;
            case OptionalOutputKind.Export: key = " /ExportState "; child = OptionalLiteral(usage.ExportState == true ? "/ON" : "/OFF"); return true;
            case OptionalOutputKind.View: key = " /ViewState "; child = OptionalLiteral(usage.ViewState == true ? "/ON" : "/OFF"); return true;
            case OptionalOutputKind.Print:
                if (field == 0) { if (usage.PrintState is null) return false; key = " /PrintState "; child = OptionalLiteral(usage.PrintState == true ? "/ON" : "/OFF"); }
                else { if (usage.PrintSubtype is null) return false; key = " /Subtype "; child = OptionalValue(OptionalOutputKind.Name, usage.PrintSubtype); }
                return true;
            case OptionalOutputKind.Zoom:
                double? number = field == 0 ? usage.MinimumZoom : usage.MaximumZoom;
                if (number is null) return false;
                key = field == 0 ? " /min " : " /max "; child = OptionalReal(number.Value); return true;
            case OptionalOutputKind.User:
                key = field == 0 ? " /Type " : " /Name ";
                child = field == 0 ? OptionalLiteral(usage.UserType switch { PdfOptionalContentUserType.Individual => "/Ind", PdfOptionalContentUserType.Title => "/Ttl", PdfOptionalContentUserType.Organization => "/Org", _ => throw new InvalidOperationException("A user type was not admitted.") })
                    : OptionalValue(OptionalOutputKind.Texts, usage.UserNames); return true;
            case OptionalOutputKind.PageElement: key = " /Subtype "; child = OptionalValue(OptionalOutputKind.Name, usage.PageElementSubtype); return true;
            default: throw new InvalidOperationException("An optional-content usage kind was not planned.");
        }
    }

    private void ReleaseOptionalContentPlan()
    {
        ClearOptionalObjectBindings(static _ => { });
        ClearOptionalOutputFrames(); savedOptionalContent = null;
        optionalOutputFrames = null; optionalOutputKeys = null; optionalOutputNumbers = null; optionalOutputBytes = null;
        optionalOutputSlots = null; optionalOutputCount = 0; optionalNativeFrames = null;
        optionalOutputRoot = 0; optionalOutputPrepared = false; optionalOutputFrameStorage = 0;
        long released = optionalOutputStorage; optionalOutputStorage = 0; liveStorage -= released;
    }
}
