using System.Runtime.CompilerServices;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct AuthoredPatternBrush(PatternDefinition? Pattern, AuthoredMatrix Space);
    private struct AuthoredPatternState
    {
        internal AuthoredMatrix Matrix;
        internal AuthoredPatternBrush Fill, Stroke;
    }
    private struct AuthoredPatternFrame
    {
        internal object? Node;
        internal CommandChunk? Chunk;
        internal int Next, Phase, Child, GraphicsBase, GraphicsDepth, TransparencyDepth;
        internal bool Pending, Uncolored;
        internal AuthoredPatternState Initial, Current;
        internal PageScale Outer;
    }

    private void AdmitAuthoredPatternTraversal(Action<long> charge, string operation)
        => TraverseAuthoredPatterns(null, null, charge, operation);

    // Call before command publication. The candidate is replayed after this surface's
    // current commands without mutating chunks, resources or graphics state.
    private void AdmitAuthoredPatternAppend(DrawingSurface surface, VectorCommand command,
        Action<long> charge, string operation)
    {
        if (options.DeferDirectShadingGeometryValidation && surface is Page
            && patternShadingCount != 0 && patternCount == 0 && copiedBatches is null
            && command.Transparency?.Mask is null
            && command.Operator is VectorOperator.Move or VectorOperator.Line or VectorOperator.Curve
                or VectorOperator.Close or VectorOperator.Fill or VectorOperator.Stroke
                or VectorOperator.End or VectorOperator.SaveState or VectorOperator.RestoreState
                or VectorOperator.Transform or VectorOperator.FillGray or VectorOperator.StrokeGray
                or VectorOperator.FillRgb or VectorOperator.StrokeRgb or VectorOperator.Text
                or VectorOperator.Image or VectorOperator.Transparency)
        {
            // Basic operations do not add shading, group, or mask invocations. Their
            // local limits are checked by callers, and save checks composed geometry.
            return;
        }
        TraverseAuthoredPatterns(surface, command, charge, operation);
    }

    private void TraverseAuthoredPatterns(DrawingSurface? pendingSurface, VectorCommand? pendingCommand,
        Action<long> charge, string operation, Action<Page, long, long>? pageInvocations = null,
        long stagedDefinitionCount = 0, IReadOnlyList<DrawingSurface>? stagedRoots = null)
    {
        if (patternCount == 0 && patternShadingCount == 0 && patternFunctionCount == 0
            && stagedDefinitionCount == 0 && (stagedRoots is null || stagedRoots.Count == 0)) return;
        charge(1);
        var definitionCapacity = checked((long)patternCount + patternShadingCount + patternFunctionCount
            + transparencyGroupCount + softMaskCount + stagedDefinitionCount);
        if (definitionCapacity > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", operation);
        var frameCapacity = (int)Math.Min(Array.MaxLength, Math.Min((long)options.MaxPatternDepth + 1, definitionCapacity + 2));
        var stateCapacity = (int)Math.Min(Array.MaxLength, Math.Min((long)options.MaxGraphicsStateDepth + 1, (long)options.MaxContentCommandsPerPage + 1));
        var storage = checked(512L + ImportArrayStorage(frameCapacity, Unsafe.SizeOf<AuthoredPatternFrame>())
            + ImportArrayStorage(stateCapacity, Unsafe.SizeOf<AuthoredPatternState>())
            + ImportArrayStorage((int)definitionCapacity, IntPtr.Size));
        RequireCapacity(options.MaxAccountedStorageBytes - liveStorage, storage, "MaxAccountedStorageBytes", operation);
        liveStorage += storage;
        AuthoredPatternFrame[]? frames = null;
        AuthoredPatternState[]? graphics = null;
        object?[]? visited = null;
        var depth = 0; var graphicsCount = 0; var visitedCount = 0;
        long commands = 0, invocations = 0, transparencyInvocations = 0;
        var definitions = true;
        try
        {
            // Pay allocation zeroing and reference cleanup before allocation; cleanup
            // must finish even when cancellation prevents further operation work.
            charge(checked(storage * 2));
            frames = new AuthoredPatternFrame[frameCapacity];
            graphics = new AuthoredPatternState[stateCapacity];
            visited = new object?[(int)definitionCapacity];
            // Definitions include unused completed handles. Sharing is visited once
            // here; actual page replay below deliberately retains each invocation.
            for (var p = patterns; p is not null; p = p.Next)
            { charge(1); if (p.Handle is not null) Root(p, PageScale.Identity); }
            for (var s = patternShadings; s is not null; s = s.Next) { charge(1); Root(s, PageScale.Identity); }
            for (var f = patternFunctions; f is not null; f = f.Next) { charge(1); Root(f, PageScale.Identity); }
            for (var g = transparencyGroups; g is not null; g = g.Next)
            { charge(1); if (g.Handle is not null) Root(g, PageScale.Identity); }
            for (var m = softMasks; m is not null; m = m.Next) { charge(1); Root(m, PageScale.Identity); }
            if (stagedRoots is not null)
                foreach (var staged in stagedRoots) { charge(1); Root(staged, PageScale.Identity); }
            definitions = false;
            for (var index = 0; index < pageCount; index++)
            {
                charge(1); var page = pages[index]; Root(page, page.Scale);
                pageInvocations?.Invoke(page, invocations, transparencyInvocations);
                var wrappers = (page.HasScale ? 3L : 0) + (page.Stamps is null ? 0
                    : 2L + StampCommands * (long)page.StampCount + page.ShapedStampCommands)
                    + (UsePatternPageScope(page) ? (page.Stamps is null ? 1L : -1L) : 0);
                RequireCapacity(options.MaxContentCommandsPerPage,
                    checked(commands + wrappers + (page.Copied?.ContentCommands ?? 0)), "MaxContentCommandsPerPage", operation);
            }
            // An unfinished recording is not a page/resource yet. Nevertheless its
            // proposed command receives the same local admission before publication.
            if (pendingSurface is not null and not Page) Root(pendingSurface, PageScale.Identity);
            if (stagedRoots is not null)
                foreach (var staged in stagedRoots) { charge(1); Root(staged, PageScale.Identity); }
            charge(1);
        }
        catch (OverflowException) { throw new ArgumentOutOfRangeException("placement", "Composed pattern coordinates exceed the supported envelope."); }
        finally
        {
            // Drop all graph references before refunding the corresponding capacities.
            if (frames is not null)
                for (var i = 0; i < frames.Length; i++) frames[i] = default;
            if (graphics is not null)
                for (var i = 0; i < graphics.Length; i++) graphics[i] = default;
            if (visited is not null)
                for (var i = 0; i < visitedCount; i++) visited[i] = null;
            frames = null; graphics = null; visited = null; liveStorage -= storage;
        }

        void Root(object node, PageScale outer)
        {
            commands = invocations = transparencyInvocations = 0;
            if (node is Page invocationPage)
            {
                var baseline = FormFlattenPageInvocations(invocationPage, charge);
                invocations = baseline.Patterns; transparencyInvocations = baseline.Transparency;
                RequireCapacity(options.MaxPatternInvocations, invocations, "MaxPatternInvocations", operation);
                RequireCapacity(options.MaxTransparencyInvocations, transparencyInvocations, "MaxTransparencyInvocations", operation);
            }
            var state = new AuthoredPatternState { Matrix = AuthoredMatrix.Identity };
            if (node is PatternDefinition rootPattern)
                state.Matrix = new AuthoredMatrix(rootPattern.Matrix[0], rootPattern.Matrix[1],
                    rootPattern.Matrix[2], rootPattern.Matrix[3], rootPattern.Matrix[4], rootPattern.Matrix[5]);
            Push(node, state, state, outer, 0, 0, false, false);
            while (depth != 0)
            {
                charge(32); var at = depth - 1; var frame = frames![at];
                if (frame.Node is FunctionDefinition function)
                {
                    if (frame.Child < function.Children.Length)
                    {
                        charge(1); var child = function.Children[frame.Child++]; frames[at] = frame;
                        Push(child, frame.Current, frame.Initial, frame.Outer, frame.GraphicsDepth,
                            frame.TransparencyDepth, false, frame.Uncolored); continue;
                    }
                    Pop(); continue;
                }
                if (frame.Node is MaskDefinition mask)
                {
                    if (frame.Phase++ == 0)
                    {
                        frames[at] = frame;
                        Push(mask.Group, frame.Current, frame.Current, frame.Outer, frame.GraphicsDepth,
                            frame.TransparencyDepth, false, frame.Uncolored); continue;
                    }
                    Pop(); continue;
                }
                if (frame.Node is ShadingDefinition shading)
                {
                    if (frame.Phase++ == 0 && shading.Function is { } shadingFunction)
                    {
                        frames[at] = frame;
                        Push(shadingFunction, frame.Current, frame.Initial, frame.Outer, frame.GraphicsDepth,
                            frame.TransparencyDepth, false, frame.Uncolored); continue;
                    }
                    Pop(); continue;
                }
                if (frame.Node is PatternDefinition pattern && frame.Phase < 2)
                {
                    var phase = frame.Phase++; frames[at] = frame;
                    if (phase == 0 && pattern.Override?.Mask is { } overrideMask)
                    {
                        Push(overrideMask, frame.Current, frame.Current, frame.Outer, frame.GraphicsDepth,
                            frame.TransparencyDepth, false, frame.Uncolored); continue;
                    }
                    if (phase == 1 && pattern.Shading is { } patternShading)
                    {
                        Push(patternShading, frame.Current, frame.Initial, frame.Outer, frame.GraphicsDepth,
                            frame.TransparencyDepth, true, frame.Uncolored); continue;
                    }
                    continue;
                }
                VectorCommand command;
                if (frame.Chunk is { } chunk)
                {
                    if (frame.Next == chunk.Count)
                    { frame.Chunk = chunk.Next; frame.Next = 0; frames[at] = frame; continue; }
                    command = chunk.Commands[frame.Next++]; frames[at] = frame;
                }
                else if (!frame.Pending && ReferenceEquals(frame.Node, pendingSurface) && pendingCommand is { } candidate)
                { command = candidate; frame.Pending = true; frames[at] = frame; }
                else { Pop(); continue; }

                charge(1);
                if (frame.Uncolored && (command.Operator is VectorOperator.FillGray or VectorOperator.StrokeGray
                    or VectorOperator.FillRgb or VectorOperator.StrokeRgb or VectorOperator.FillCmyk or VectorOperator.StrokeCmyk
                    or VectorOperator.FillColor or VectorOperator.StrokeColor or VectorOperator.FillPattern
                    or VectorOperator.StrokePattern or VectorOperator.Shading or VectorOperator.Image or VectorOperator.RenderingIntent
                    || command.Transparency?.OverprintOnly == true))
                    throw new InvalidOperationException("An uncolored cell requires transitive color-free content.");
                AddCommands(command.Operator switch
                {
                    VectorOperator.Group or VectorOperator.Image => 4,
                    VectorOperator.ImageState => 3,
                    VectorOperator.Text => command.Text?.Shaped is { } paint ? 12L + 2L * paint.Glyphs.Length : 7,
                    VectorOperator.Paragraph => ParagraphNativeCommands(command.Paragraph!),
                    VectorOperator.FillPattern or VectorOperator.StrokePattern or VectorOperator.FillColor or VectorOperator.StrokeColor or VectorOperator.Clip => 2,
                    _ => 1
                });
                switch (command.Operator)
                {
                    case VectorOperator.SaveState:
                        RequireCapacity(options.MaxGraphicsStateDepth, frame.GraphicsDepth + 1L,
                            "MaxGraphicsStateDepth", operation);
                        if (graphicsCount == graphics!.Length) throw ContentLimit("MaxGraphicsStateDepth", operation);
                        graphics[graphicsCount++] = frame.Current; frame.GraphicsDepth++;
                        break;
                    case VectorOperator.RestoreState:
                        if (graphicsCount == frame.GraphicsBase) throw new InvalidOperationException("There is no saved graphics state in this scope.");
                        frame.Current = graphics![--graphicsCount]; graphics[graphicsCount] = default;
                        frame.GraphicsDepth--; break;
                    case VectorOperator.Transform:
                        frame.Current.Matrix = new AuthoredMatrix(command.X, command.Y, command.X2,
                            command.Y2, command.X3, command.Y3).Then(frame.Current.Matrix);
                        MatrixEnvelope(frame.Current.Matrix); break;
                    case VectorOperator.FillGray: case VectorOperator.FillRgb: case VectorOperator.FillCmyk: case VectorOperator.FillColor:
                        frame.Current.Fill = default; break;
                    case VectorOperator.StrokeGray: case VectorOperator.StrokeRgb: case VectorOperator.StrokeCmyk: case VectorOperator.StrokeColor:
                        frame.Current.Stroke = default; break;
                    case VectorOperator.FillPattern: case VectorOperator.StrokePattern:
                        var brush = new AuthoredPatternBrush(command.Pattern, frame.Initial.Matrix);
                        if (command.Operator == VectorOperator.FillPattern) frame.Current.Fill = brush;
                        else frame.Current.Stroke = brush;
                        frames[at] = frame;
                        // Resource selection is also a definition edge even if unused
                        // by painting; it is not a logical paint invocation.
                        if (definitions) Pattern(command.Pattern!, brush.Space, frame, false);
                        continue;
                    case VectorOperator.Transparency:
                        frames[at] = frame;
                        if (command.Transparency?.Mask is { } selectedMask)
                            Push(selectedMask, frame.Current, frame.Current, frame.Outer,
                                frame.GraphicsDepth, frame.TransparencyDepth, false, frame.Uncolored);
                        continue;
                    case VectorOperator.Group:
                        var groupState = frame.Current;
                        groupState.Matrix = new AuthoredMatrix(command.X, command.Y, command.X2,
                            command.Y2, command.X3, command.Y3).Then(frame.Current.Matrix);
                        frames[at] = frame;
                        Push(command.Group!, groupState, groupState, frame.Outer, frame.GraphicsDepth,
                            frame.TransparencyDepth, false, frame.Uncolored); continue;
                    case VectorOperator.Shading:
                        frames[at] = frame;
                        Push(command.Shading!, frame.Current, frame.Initial, frame.Outer,
                            frame.GraphicsDepth, frame.TransparencyDepth, true, frame.Uncolored); continue;
                    case VectorOperator.Move: case VectorOperator.Line:
                        Point(frame.Current.Matrix, frame.Outer, command.X, command.Y); break;
                    case VectorOperator.Curve:
                        Point(frame.Current.Matrix, frame.Outer, command.X, command.Y);
                        Point(frame.Current.Matrix, frame.Outer, command.X2, command.Y2);
                        Point(frame.Current.Matrix, frame.Outer, command.X3, command.Y3); break;
                    case VectorOperator.Image: case VectorOperator.ImageState:
                        Box(frame.Current.Matrix, frame.Outer, command.X, command.Y,
                            checked(command.X + command.X2), checked(command.Y + command.Y2)); break;
                    case VectorOperator.Text:
                        Point(frame.Current.Matrix, frame.Outer, command.X, command.Y);
                        if (command.Text?.Shaped is { } shaped)
                        {
                            decimal advance = 0;
                            foreach (var glyph in shaped.Glyphs)
                            {
                                charge(1);
                                Point(frame.Current.Matrix, frame.Outer,
                                    command.X + (advance + glyph.XOffset) * command.Text.Size / shaped.UnitsPerEm,
                                    command.Y + glyph.YOffset * command.Text.Size / shaped.UnitsPerEm);
                                advance = checked(advance + glyph.XAdvance);
                            }
                        }
                        break;
                    case VectorOperator.Paragraph:
                        foreach (var glyph in command.Paragraph!.Glyphs)
                        { charge(1); Point(frame.Current.Matrix, frame.Outer, glyph.X, glyph.Y); }
                        break;
                }
                frames[at] = frame;
                var paintedBrush = command.Operator == VectorOperator.Stroke ? frame.Current.Stroke
                    : command.Operator is VectorOperator.Fill or VectorOperator.Text or VectorOperator.Paragraph ? frame.Current.Fill : default;
                // Controls-only replacements have no painted glyphs and invoke no brush.
                if (command.Operator == VectorOperator.Paragraph && command.Paragraph!.Glyphs.Length == 0) paintedBrush = default;
                if (command.Operator == VectorOperator.Text && command.Text!.Codes.Length == 0) paintedBrush = default;
                if (paintedBrush.Pattern is { } paintedPattern) Pattern(paintedPattern, paintedBrush.Space, frame, true);
            }
        }

        void Pattern(PatternDefinition pattern, AuthoredMatrix space, AuthoredPatternFrame parent, bool paint)
        {
            charge(16);
            var matrix = new AuthoredMatrix(pattern.Matrix[0], pattern.Matrix[1], pattern.Matrix[2],
                pattern.Matrix[3], pattern.Matrix[4], pattern.Matrix[5]).Then(space);
            MatrixEnvelope(matrix); InverseEnvelope(matrix);
            var initial = parent.Initial; initial.Matrix = matrix;
            if (pattern.PaintType == PdfTilingPaintType.Uncolored) initial.Fill = initial.Stroke = default;
            Push(pattern, initial, initial, parent.Outer, parent.GraphicsDepth,
                parent.TransparencyDepth, paint, pattern.PaintType == PdfTilingPaintType.Uncolored);
        }

        void Push(object node, AuthoredPatternState state, AuthoredPatternState initial, PageScale outer,
            int graphicsDepth, int transparencyDepth, bool paint, bool uncolored)
        {
            charge(1);
            var resourceDepth = depth == 0 ? (node is Page ? 0 : 1)
                : depth - (frames![0].Node is Page ? 0 : -1);
            if (node is Page scopePage && UsePatternPageScope(scopePage)
                || depth != 0 && frames![0].Node is Page rootPage && UsePatternPageScope(rootPage)) resourceDepth++;
            RequireCapacity(options.MaxPatternDepth, resourceDepth, "MaxPatternDepth", operation);
            for (var i = 0; i < depth; i++)
            { charge(1); if (ReferenceEquals(frames![i].Node, node)) throw new InvalidOperationException("A resource dependency cycle is not supported."); }
            MatrixEnvelope(state.Matrix);
            if (node is PatternDefinition p)
            {
                uncolored |= p.PaintType == PdfTilingPaintType.Uncolored;
                if (p.Shading is null) Bounds(p.Bounds, state.Matrix, outer);
                graphicsDepth++;
                if (paint) PaintInvocation();
            }
            else if (node is GroupRecording g)
            {
                if (uncolored && !g.ColorFree) throw new ArgumentException("An uncolored cell requires color-free groups and masks.");
                Box(state.Matrix, outer, g.Left, g.Bottom, g.Right, g.Top);
                graphicsDepth++; transparencyDepth++;
                RequireCapacity(options.MaxTransparencyDepth, transparencyDepth, "MaxTransparencyDepth", operation);
                transparencyInvocations = checked(transparencyInvocations + 1);
                RequireCapacity(options.MaxTransparencyInvocations, transparencyInvocations, "MaxTransparencyInvocations", operation);
            }
            else if (node is ShadingDefinition s)
            {
                Bounds(s.Bounds, state.Matrix, outer);
                if (s.Type == 1)
                {
                    var matrix = new AuthoredMatrix(s.Matrix[0], s.Matrix[1], s.Matrix[2], s.Matrix[3], s.Matrix[4], s.Matrix[5]).Then(state.Matrix);
                    MatrixEnvelope(matrix);
                    Box(matrix, outer, s.Domain[0], s.Domain[2], s.Domain[1], s.Domain[3]);
                }
                else if (s.Type == 2)
                { Point(state.Matrix, outer, s.Coordinates[0], s.Coordinates[1]); Point(state.Matrix, outer, s.Coordinates[2], s.Coordinates[3]); }
                else if (s.Type == 3)
                {
                    for (var i = 0; i < 6; i += 3)
                    { charge(1); var x = s.Coordinates[i]; var y = s.Coordinates[i + 1]; var r = s.Coordinates[i + 2]; Box(state.Matrix, outer, x - r, y - r, x + r, y + r); }
                }
                else Box(state.Matrix, outer, s.Decode[0], s.Decode[2], s.Decode[1], s.Decode[3]);
                if (paint) PaintInvocation();
            }
            else if (node is Page page) graphicsDepth += (int)PageOriginalWrapperDepth(page);
            RequireCapacity(options.MaxGraphicsStateDepth, graphicsDepth, "MaxGraphicsStateDepth", operation);
            if (definitions && node is not Page)
            {
                for (var i = 0; i < visitedCount; i++)
                { charge(1); if (ReferenceEquals(visited![i], node)) return; }
                if (visitedCount == visited!.Length) throw ContentLimit("MaxAccountedStorageBytes", operation);
                visited[visitedCount++] = node;
            }
            if (depth == frames!.Length) throw ContentLimit("MaxPatternDepth", operation);
            frames[depth++] = new AuthoredPatternFrame
            {
                Node = node, Chunk = (node as DrawingSurface)?.Content?.First,
                Initial = initial, Current = state, Outer = outer, GraphicsBase = graphicsCount,
                GraphicsDepth = graphicsDepth, TransparencyDepth = transparencyDepth,
                Uncolored = uncolored
            };
        }

        void Pop()
        {
            var at = --depth; var baseline = frames![at].GraphicsBase;
            while (graphicsCount > baseline) { charge(1); graphics![--graphicsCount] = default; }
            frames[at] = default;
        }
        void AddCommands(long amount)
        {
            charge(1); commands = checked(commands + amount);
            RequireCapacity(options.MaxContentCommandsPerPage, commands, "MaxContentCommandsPerPage", operation);
        }
        void PaintInvocation()
        {
            charge(1); invocations = checked(invocations + 1);
            RequireCapacity(options.MaxPatternInvocations, invocations, "MaxPatternInvocations", operation);
        }
        void Bounds(decimal[] bounds, AuthoredMatrix matrix, PageScale outer)
        { Box(matrix, outer, bounds[0], bounds[1], bounds[2], bounds[3]); }
        void Box(AuthoredMatrix matrix, PageScale outer, decimal left, decimal bottom, decimal right, decimal top)
        { Point(matrix, outer, left, bottom); Point(matrix, outer, left, top); Point(matrix, outer, right, bottom); Point(matrix, outer, right, top); }
        void Point(AuthoredMatrix matrix, PageScale outer, decimal x, decimal y)
        {
            charge(16);
            var px = checked(matrix.A * x + matrix.C * y + matrix.E);
            var py = checked(matrix.B * x + matrix.D * y + matrix.F);
            Coordinate(px); Coordinate(py);
            // Page geometry wrappers use their admitted binary64 coefficients. They
            // remain separate from the decimal lexical resource matrices.
            var pageX = outer.X * (double)px + outer.TranslateX;
            var pageY = outer.Y * (double)py + outer.TranslateY;
            if (!double.IsFinite(pageX) || !double.IsFinite(pageY) || pageX < -1_000_000 || pageX > 1_000_000
                || pageY < -1_000_000 || pageY > 1_000_000) BadCoordinates();
        }
        void MatrixEnvelope(AuthoredMatrix matrix)
        {
            charge(6); Coordinate(matrix.A); Coordinate(matrix.B); Coordinate(matrix.C);
            Coordinate(matrix.D); Coordinate(matrix.E); Coordinate(matrix.F);
        }
        void InverseEnvelope(AuthoredMatrix matrix)
        {
            charge(16); var determinant = checked(matrix.A * matrix.D - matrix.B * matrix.C);
            if (determinant == 0) BadCoordinates();
            Coordinate(matrix.D / determinant); Coordinate(-matrix.B / determinant);
            Coordinate(-matrix.C / determinant); Coordinate(matrix.A / determinant);
            Coordinate((matrix.C * matrix.F - matrix.D * matrix.E) / determinant);
            Coordinate((matrix.B * matrix.E - matrix.A * matrix.F) / determinant);
        }
        static void Coordinate(decimal value)
        { if (value < -1_000_000m || value > 1_000_000m) BadCoordinates(); }
        static void BadCoordinates() => throw new ArgumentOutOfRangeException("placement",
            "Composed pattern coordinates exceed the supported envelope.");
    }
}
