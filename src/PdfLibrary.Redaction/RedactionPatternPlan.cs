namespace PdfLibrary;

internal sealed class RedactionPatternPlan(RedactionBudget budget, PdfRedactionRegion[] regions,
    PdfRedactionSharedContentPolicy sharing) : IDisposable
{
    private readonly record struct Key(long Object, int Generation, long Offset);
    private sealed class PatternCell(PdfRedactionSourceIdentity identity)
    {
        internal readonly PdfRedactionSourceIdentity Identity = identity;
        internal readonly List<PdfRedactionOperator> Commands = [];
        internal readonly List<PdfRedactionOperator> GroupCommands = [];
        internal readonly HashSet<Key> Seen = [];
        internal readonly HashSet<Key> GroupSeen = [];
        internal PdfRedactionImage? Image;
        internal PdfRedactionSourceIdentity? GroupIdentity;
        internal PdfRedactionSourceIdentity? GroupImageIdentity;
        internal int PaintCommands;
        internal bool Selected;
    }
    private sealed record PatternUse(PdfRedactionSourceIdentity Pattern, int Page, PdfRedactionSourceIdentity Program,
        PdfPageBox Bounds, bool Direct);
    private sealed record PendingRectangle(PdfRedactionSourceIdentity Pattern, int Page,
        PdfRedactionSourceIdentity Program, PdfPageBox Bounds);

    private readonly List<PatternCell> cells = [];
    private readonly List<PatternUse> uses = [];
    private readonly HashSet<PdfRedactionSourceIdentity> patternIdentities = [];
    private readonly HashSet<PdfRedactionSourceIdentity> directImages = [];
    private readonly HashSet<Key> pageCommands = [];
    private readonly List<byte[]> failedBodies = [];
    private PendingRectangle? pending;
    private PdfRedactionImagePatternUseReport? report;
    private bool prepared, disposed;

    internal void Observe(PdfRedactionOperator command)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        budget.Work(1);
        if (command.PatternCellIdentity is { } cellIdentity)
        {
            AddPatternIdentity(cellIdentity);
            var cell = FindCell(cellIdentity) ?? NewCell(cellIdentity);
            if (command.SourceObject != cellIdentity.Object || command.Generation != cellIdentity.Generation)
            {
                if (command.FormInvocation is not { IsTransparencyGroup: true, PatternCellIdentity: { } ownerCell } invocation
                    || ownerCell != cellIdentity || invocation.Parent is not null
                    || command.SourceObject != invocation.Form.Object || command.Generation != invocation.Form.Generation)
                    throw budget.Unsupported("I64-image-pattern-closure");
                if (cell.GroupIdentity is { } priorGroup && priorGroup != invocation.Form)
                    throw budget.Unsupported("I64-image-pattern-closure");
                cell.GroupIdentity = invocation.Form;
                var groupKey = new Key(command.SourceObject, command.Generation, command.SourceOffset);
                if (cell.GroupSeen.Add(groupKey))
                { budget.Reserve(192); budget.Edge(1); Add(cell.GroupCommands, command); }
                if (command.Image is { } groupImage)
                {
                    if (groupImage.Identity is not { } imageIdentity || groupImage.InlineBody.Length != 0
                        || cell.GroupImageIdentity is { } priorImage && priorImage != imageIdentity)
                        throw budget.Unsupported("I64-image-pattern-closure");
                    cell.GroupImageIdentity = imageIdentity;
                    cell.Image = groupImage;
                }
                return;
            }
            var key = new Key(command.SourceObject, command.Generation, command.SourceOffset);
            if (cell.Seen.Add(key))
            {
                budget.Reserve(192); budget.Edge(1); Add(cell.Commands, command);
            }
            else if (command.Image is { } image)
            {
                int index = cell.Commands.FindIndex(item => item.SourceOffset == command.SourceOffset);
                if (index < 0) throw budget.Unsupported("I64-image-pattern-closure");
                cell.Commands[index] = cell.Commands[index] with { Image = image };
            }
            if (command.Image is { } fact)
            {
                if (fact.Identity is not { } imageIdentity || fact.InlineBody.Length != 0
                    || cell.Image is not null && cell.Image.Identity != imageIdentity)
                    throw budget.Unsupported("I64-image-pattern-closure");
                cell.Image = fact;
            }
            return;
        }

        if (command.Image?.Identity is { } directImage)
        { budget.Reserve(64); directImages.Add(directImage); }
        if (command.PatternStrokeUseIdentity is not null)
            throw budget.Unsupported("I64-image-pattern-closure");
        if (command.PatternUseIdentity is not { } patternIdentity) return;
        AddPatternIdentity(patternIdentity);
        if (command.FormInvocation is not null || command.PageIndex < 0)
            throw budget.Unsupported("I64-image-pattern-closure");

        var program = new PdfRedactionSourceIdentity(command.SourceObject, command.Generation);
        if (command.Operator == "re")
        {
            if (pending is not null || command.PatternPathWasPending)
                throw budget.Unsupported("I64-image-pattern-closure");
            var values = command.Numbers;
            if (values.Length != 4 || !Identity(command.Matrix)
                || !(values[2] > 0) || !(values[3] > 0)
                || !double.IsFinite(values[0]) || !double.IsFinite(values[1])
                || !double.IsFinite(values[2]) || !double.IsFinite(values[3]))
                throw budget.Unsupported("I64-image-pattern-closure");
            var bounds = new PdfPageBox(values[0], values[1], values[0] + values[2], values[1] + values[3]);
            if (!double.IsFinite(bounds.Right) || !double.IsFinite(bounds.Top))
                throw budget.Unsupported("I64-image-pattern-closure");
            pending = new(patternIdentity, command.PageIndex, program, bounds);
            return;
        }
        if (command.Operator != "f" || pending is not { } rectangle
            || rectangle.Pattern != patternIdentity || rectangle.Page != command.PageIndex
            || rectangle.Program != program || !Identity(command.Matrix))
            throw budget.Unsupported("I64-image-pattern-closure");
        bool direct = false;
        foreach (var region in regions)
        { budget.Work(1); if (region.PageIndex == command.PageIndex && Touch(rectangle.Bounds, region.Bounds)) direct = true; }
        budget.Reserve(160); uses.Add(new(patternIdentity, command.PageIndex, program, rectangle.Bounds, direct));
        var useKey = new Key(command.SourceObject, command.Generation, command.SourceOffset);
        if (!pageCommands.Add(useKey)) throw budget.Unsupported("I64-image-pattern-closure");
        if (uses.Count > budget.Limits.MaxProgramInvocations) throw budget.Limit("MaxProgramInvocations");
        pending = null;
    }

    internal void Prepare(PdfRedactionCandidate candidate)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        if (prepared) throw new InvalidOperationException("Pattern removal was already prepared.");
        if (pending is not null) throw budget.Unsupported("I64-image-pattern-closure");
        var identities = patternIdentities.ToArray();
        budget.Reserve(checked(64L + identities.Length * 16L)); budget.Work(identities.Length);
        candidate.ValidatePatternCoverage(identities);
        var groupChains = new List<(PdfRedactionSourceIdentity Pattern, PdfRedactionSourceIdentity Group, PdfRedactionSourceIdentity Image)>();
        foreach (var identity in patternIdentities)
        {
            budget.Work(1);
            if (FindCell(identity) is not { } cell) throw budget.Unsupported("I64-image-pattern-closure");
            bool used = false;
            foreach (var use in uses) { budget.Work(1); if (use.Pattern == identity) used = true; }
            if (!used) throw budget.Unsupported("I64-image-pattern-closure");
            if (cell.GroupIdentity is { } group)
            {
                ValidateGroupCell(cell);
                groupChains.Add((cell.Identity, group, cell.GroupImageIdentity!.Value));
            }
            else ValidateCell(cell);
        }
        if (groupChains.Count != 0) candidate.ValidatePatternGroupCoverage(groupChains.ToArray());

        var groupOwners = new HashSet<PdfRedactionSourceIdentity>();
        var groupImages = new HashSet<PdfRedactionSourceIdentity>();
        foreach (var cell in cells)
        {
            budget.Work(1);
            if (cell.GroupIdentity is not { } group || cell.GroupImageIdentity is not { } image) continue;
            if (!groupOwners.Add(group) || !groupImages.Add(image)) throw budget.Unsupported("I64-image-pattern-closure");
        }

        foreach (var cell in cells)
        {
            budget.Work(1);
            bool selected = false;
            foreach (var use in uses)
            { budget.Work(1); if (use.Pattern == cell.Identity && use.Direct) selected = true; }
            cell.Selected = selected;
            if (!selected) continue;
            var imageIdentity = cell.Image!.Identity!.Value;
            if (directImages.Contains(imageIdentity)) throw budget.Unsupported("I64-image-pattern-closure");
            foreach (var other in cells)
            {
                budget.Work(1);
                if (!ReferenceEquals(other, cell) && other.Image?.Identity == imageIdentity)
                    throw budget.Unsupported("I64-image-pattern-closure");
            }
            long useCount = 0;
            foreach (var use in uses) { budget.Work(1); if (use.Pattern == cell.Identity) useCount++; }
            if (useCount == 0) throw budget.Unsupported("I64-image-pattern-closure");
            if (sharing == PdfRedactionSharedContentPolicy.RefuseShared && useCount > 1)
                throw budget.Unsupported("I64-image-pattern-shared");
            if (cell.GroupIdentity is not null)
            {
                candidate.ReplacePatternGroup(cell.Identity, cell.GroupIdentity.Value, imageIdentity, []);
                continue;
            }
            var body = EmptyCellBody(cell);
            failedBodies.Add(body);
            candidate.ReplacePattern(cell.Identity, imageIdentity, body);
            failedBodies.RemoveAt(failedBodies.Count - 1);
        }
        prepared = true;
    }

    internal PdfRedactionImagePatternUseReport? Report(int usedDiagnostics = 0)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        int count = 0, rewrittenPatterns = 0; long affected = 0, collateral = 0;
        var affectedPages = new HashSet<int>(); var collateralPages = new HashSet<int>();
        foreach (var cell in cells)
        {
            budget.Work(1); if (!cell.Selected || cell.GroupIdentity is not null) continue;
            if (cell.GroupIdentity is not null) continue;
            count++; rewrittenPatterns++;
            foreach (var use in uses)
            {
                budget.Work(1); if (use.Pattern != cell.Identity) continue;
                affected++;
                budget.Reserve(64); affectedPages.Add(use.Page);
                if (!use.Direct) { collateral++; budget.Reserve(64); collateralPages.Add(use.Page); }
            }
        }
        if (count == 0) return null;
        if (count > budget.Limits.MaxDiagnostics - usedDiagnostics) throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(320L + 256L * count + 16L * (affectedPages.Count + collateralPages.Count)));
        budget.Work(checked(count + affectedPages.Count + collateralPages.Count));
        var units = new PdfRedactionImagePatternUseUnit[count]; int at = 0;
        foreach (var cell in cells)
        {
            budget.Work(1); if (!cell.Selected || cell.GroupIdentity is not null) continue;
            long affectedUses = 0, collateralUses = 0;
            var unitAffectedPages = new HashSet<int>(); var unitCollateralPages = new HashSet<int>();
            foreach (var use in uses)
            {
                budget.Work(1); if (use.Pattern != cell.Identity) continue;
                affectedUses++; budget.Reserve(64); unitAffectedPages.Add(use.Page);
                if (!use.Direct) { collateralUses++; budget.Reserve(64); unitCollateralPages.Add(use.Page); }
            }
            var image = cell.Image!; var identity = image.Identity!.Value;
            units[at++] = new(identity.Object, identity.Generation, cell.Identity.Object, cell.Identity.Generation, 1,
                affectedUses, collateralUses, Array.AsReadOnly(unitAffectedPages.Order().ToArray()),
                Array.AsReadOnly(unitCollateralPages.Order().ToArray()), "ImageRemovalRegion", "Whole physical pattern cell image; all actual uses");
        }
        return new(count, rewrittenPatterns, affected, collateral,
            Array.AsReadOnly(affectedPages.Order().ToArray()), Array.AsReadOnly(collateralPages.Order().ToArray()),
            Array.AsReadOnly(units));
    }

    internal PdfRedactionImagePatternGroupUseReport? GroupReport(int usedDiagnostics = 0)
    {
        ObjectDisposedException.ThrowIf(disposed, this);
        int count = 0; long affected = 0, collateral = 0;
        var affectedPages = new HashSet<int>(); var collateralPages = new HashSet<int>();
        foreach (var cell in cells)
        {
            budget.Work(1); if (!cell.Selected || cell.GroupIdentity is null) continue;
            count++;
            foreach (var use in uses)
            {
                budget.Work(1); if (use.Pattern != cell.Identity) continue;
                affected++; budget.Reserve(32); affectedPages.Add(use.Page);
                if (!use.Direct) { collateral++; budget.Reserve(32); collateralPages.Add(use.Page); }
            }
        }
        if (count == 0) return null;
        if (count > budget.Limits.MaxDiagnostics - usedDiagnostics) throw budget.Limit("MaxDiagnostics");
        budget.Reserve(checked(256L + 192L * count + 16L * (affectedPages.Count + collateralPages.Count)));
        var rows = new PdfRedactionImagePatternGroupUseUnit[count]; int at = 0;
        foreach (var cell in cells)
        {
            budget.Work(1); if (!cell.Selected || cell.GroupIdentity is not { } group || cell.GroupImageIdentity is not { } image) continue;
            long unitAffected = 0, unitCollateral = 0;
            var unitAffectedPages = new HashSet<int>(); var unitCollateralPages = new HashSet<int>();
            foreach (var use in uses)
            {
                budget.Work(1); if (use.Pattern != cell.Identity) continue;
                unitAffected++; budget.Reserve(32); unitAffectedPages.Add(use.Page);
                if (!use.Direct) { unitCollateral++; budget.Reserve(32); unitCollateralPages.Add(use.Page); }
            }
            rows[at++] = new(cell.Identity.Object, cell.Identity.Generation, group.Object, group.Generation,
                image.Object, image.Generation, 1, unitAffected, unitCollateral,
                Array.AsReadOnly(unitAffectedPages.Order().ToArray()), Array.AsReadOnly(unitCollateralPages.Order().ToArray()));
        }
        return new(count, affected, collateral, Array.AsReadOnly(affectedPages.Order().ToArray()),
            Array.AsReadOnly(collateralPages.Order().ToArray()), Array.AsReadOnly(rows));
    }

    private void ValidateGroupCell(PatternCell cell)
    {
        if (cell.GroupImageIdentity is null || cell.Image is not { } image
            || image.Identity != cell.GroupImageIdentity || image.Width <= 0 || image.Height <= 0
            || image.Components != 3 || image.Precision != 8 || image.Interpolate || image.DecodeWasIgnored
            || image.Stencil || image.InlineColorKey is not null || image.HasSoftMask || image.SoftMask is not null
            || image.HardMaskIdentity is not null || image.HardMask is not null || image.HasIntrinsicAlpha
            || image.IntrinsicAlphaSamples is not null || image.DecodePairs is not { Length: 6 } decode)
            throw budget.Unsupported("I64-image-profile");
        for (int i = 0; i < 3; i++)
        { budget.Work(1); if (decode[2 * i] != 0 || decode[2 * i + 1] != 1) throw budget.Unsupported("I64-image-profile"); }
        cell.Commands.Sort(static (left, right) => left.SourceOffset.CompareTo(right.SourceOffset));
        if (cell.Commands.Count != 4 || cell.Commands[0].Operator != "q" || cell.Commands[0].Numbers.Length != 0
            || cell.Commands[1].Operator != "cm" || cell.Commands[1].Numbers.Length != 6
            || cell.Commands[2].Operator != "Do" || cell.Commands[2].Image is not null
            || cell.Commands[2].FormInvocation is not { IsTransparencyGroup: true, PatternCellIdentity: { } cellOwner } patternGroup
            || patternGroup.Form != cell.GroupIdentity || cellOwner != cell.Identity || patternGroup.Parent is not null
            || cell.Commands[3].Operator != "Q" || cell.Commands[3].Numbers.Length != 0)
            throw budget.Unsupported("I64-image-pattern-closure");
        var matrix = cell.Commands[1].Numbers;
        double determinant = matrix[0] * matrix[3] - matrix[1] * matrix[2];
        if (!double.IsFinite(determinant) || determinant == 0)
            throw budget.Unsupported("I64-image-geometry");
        Span<(double X, double Y)> corners = stackalloc (double, double)[4]
            { (matrix[4], matrix[5]), (matrix[0] + matrix[4], matrix[1] + matrix[5]),
              (matrix[2] + matrix[4], matrix[3] + matrix[5]),
              (matrix[0] + matrix[2] + matrix[4], matrix[1] + matrix[3] + matrix[5]) };
        Span<(double X, double Y)> expected = stackalloc (double, double)[4] { (0, 0), (1, 0), (0, 1), (1, 1) };
        foreach (var corner in corners)
        {
            bool found = false;
            foreach (var target in expected) { budget.Work(1); if (corner == target) { found = true; break; } }
            if (!found) throw budget.Unsupported("I64-image-geometry");
        }

        cell.GroupCommands.Sort(static (left, right) => left.SourceOffset.CompareTo(right.SourceOffset));
        if (cell.GroupCommands.Count != 4 || cell.GroupCommands[0].Operator != "q"
            || cell.GroupCommands[0].Numbers.Length != 0 || cell.GroupCommands[1].Operator != "cm"
            || cell.GroupCommands[1].Numbers.Length != 6 || cell.GroupCommands[2].Operator != "Do"
            || cell.GroupCommands[2].Image?.Identity != cell.GroupImageIdentity
            || cell.GroupCommands[3].Operator != "Q" || cell.GroupCommands[3].Numbers.Length != 0)
            throw budget.Unsupported("I64-image-group-closure");
        foreach (var command in cell.GroupCommands)
        {
            budget.Work(1);
            if (command.FormInvocation is not { IsTransparencyGroup: true, PatternCellIdentity: { } owner } groupUse
                || groupUse.Form != cell.GroupIdentity || owner != cell.Identity || groupUse.Parent is not null
                || groupUse.GroupWidth != 1 || groupUse.GroupHeight != 1)
                throw budget.Unsupported("I64-image-group-closure");
        }
        var groupMatrix = cell.GroupCommands[1].Numbers;
        double groupDeterminant = groupMatrix[0] * groupMatrix[3] - groupMatrix[1] * groupMatrix[2];
        if (!double.IsFinite(groupDeterminant) || groupDeterminant == 0)
            throw budget.Unsupported("I64-image-geometry");
        Span<(double X, double Y)> imageCorners = stackalloc (double, double)[4]
            { (groupMatrix[4], groupMatrix[5]), (groupMatrix[0] + groupMatrix[4], groupMatrix[1] + groupMatrix[5]),
              (groupMatrix[2] + groupMatrix[4], groupMatrix[3] + groupMatrix[5]),
              (groupMatrix[0] + groupMatrix[2] + groupMatrix[4], groupMatrix[1] + groupMatrix[3] + groupMatrix[5]) };
        foreach (var corner in imageCorners)
        {
            bool found = false;
            foreach (var target in expected) { budget.Work(1); if (corner == target) { found = true; break; } }
            if (!found) throw budget.Unsupported("I64-image-geometry");
        }
    }

    private void ValidateCell(PatternCell cell)
    {
        if (cell.Image is not { } image || image.Identity is null || image.Width <= 0 || image.Height <= 0
            || image.Components != 3 || image.Precision != 8 || image.Interpolate || image.DecodeWasIgnored
            || image.Stencil || image.InlineColorKey is not null || image.HasSoftMask || image.SoftMask is not null
            || image.HardMaskIdentity is not null || image.HardMask is not null || image.HasIntrinsicAlpha
            || image.IntrinsicAlphaSamples is not null || image.DecodePairs is not { Length: 6 } decode)
            throw budget.Unsupported("I64-image-profile");
        for (int i = 0; i < 3; i++)
        { budget.Work(1); if (decode[2 * i] != 0 || decode[2 * i + 1] != 1) throw budget.Unsupported("I64-image-profile"); }
        cell.Commands.Sort(static (left, right) => left.SourceOffset.CompareTo(right.SourceOffset));
        if (cell.Commands.Count is not (3 or 4) || cell.Commands[0].Operator != "q"
            || cell.Commands[^1].Operator != "Q" || !Identity(cell.Commands[0].Matrix)
            || !Identity(cell.Commands[^1].Matrix))
            throw budget.Unsupported("I64-image-pattern-closure");
        int at = 1;
        if (cell.Commands.Count == 4)
        {
            var matrix = cell.Commands[at++];
            if (matrix.Operator != "cm" || matrix.Numbers.Length != 6
                || matrix.Numbers[0] != 1 || matrix.Numbers[1] != 0 || matrix.Numbers[2] != 0
                || matrix.Numbers[3] != 1 || matrix.Numbers[4] != 0 || matrix.Numbers[5] != 0)
                throw budget.Unsupported("I64-image-pattern-closure");
        }
        var paint = cell.Commands[at];
        if (paint.Operator != "Do" || paint.Image?.Identity != image.Identity
            || paint.Image.Width != image.Width || paint.Image.Height != image.Height || !Identity(paint.Matrix))
            throw budget.Unsupported("I64-image-pattern-closure");
        cell.PaintCommands = 1;
    }

    private byte[] EmptyCellBody(PatternCell cell)
    {
        ReadOnlySpan<byte> source = cell.Commands.Count == 4
            ? "q\n1 0 0 1 0 0 cm\nQ\n"u8 : "q\nQ\n"u8;
        var body = budget.Bytes(source.Length); source.CopyTo(body); return body;
    }

    private PatternCell? FindCell(PdfRedactionSourceIdentity identity)
    { foreach (var cell in cells) { budget.Work(1); if (cell.Identity == identity) return cell; } return null; }
    private PatternCell NewCell(PdfRedactionSourceIdentity identity)
    { budget.Reserve(192); var cell = new PatternCell(identity); Add(cells, cell); return cell; }
    private void AddPatternIdentity(PdfRedactionSourceIdentity identity)
    { if (patternIdentities.Add(identity)) budget.Reserve(48); }
    private void Add<T>(List<T> list, T value)
    {
        if (list.Count == list.Capacity)
        { int capacity = checked(Math.Max(4, list.Capacity * 2)); budget.Reserve(checked(64L + 16L * capacity)); budget.Work(capacity); list.Capacity = capacity; }
        budget.Work(1); list.Add(value);
    }
    private static bool Identity(PdfRenderMatrix matrix)
        => matrix.A == 1 && matrix.B == 0 && matrix.C == 0 && matrix.D == 1 && matrix.E == 0 && matrix.F == 0;
    private static bool Touch(PdfPageBox left, PdfPageBox right)
        => left.Left <= right.Right && right.Left <= left.Right && left.Bottom <= right.Top && right.Bottom <= left.Top;

    public void Dispose()
    {
        if (disposed) return; disposed = true;
        foreach (var cell in cells) { foreach (var command in cell.Commands) Array.Clear(command.Numbers); cell.Commands.Clear(); cell.Seen.Clear(); }
        foreach (var cell in cells) { foreach (var command in cell.GroupCommands) Array.Clear(command.Numbers); cell.GroupCommands.Clear(); cell.GroupSeen.Clear(); }
        foreach (var body in failedBodies) budget.Clear(body);
        cells.Clear(); uses.Clear(); patternIdentities.Clear(); directImages.Clear(); pageCommands.Clear(); failedBodies.Clear(); pending = null;
    }
}
