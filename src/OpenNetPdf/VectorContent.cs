using System.Diagnostics;
using System.Globalization;

namespace OpenNetPdf;

internal enum VectorOperator { Move, Line, Close, Fill, Curve, Stroke, SaveState, RestoreState, Transform, Clip, End, Text, Image, Transparency, FillGray, StrokeGray, FillRgb, StrokeRgb, Group, Paragraph, FillPattern, StrokePattern, Shading, FillCmyk, StrokeCmyk, FillColor, StrokeColor, RenderingIntent, OptionalBegin, OptionalEnd, ImageState, StructureBegin, StructureEnd, ArtifactBegin, ArtifactEnd, SvgWidth, SvgCap, SvgJoin, SvgMiter, SvgDash }

public sealed partial class PdfDocumentBuilder
{
    private const long ContentScratch = 16_384;
    private long lifetimeContentBytes;
    private int contentPageCount;
    private readonly record struct VectorCommand(VectorOperator Operator, decimal X, decimal Y, PdfFillRule Rule,
        decimal X2, decimal Y2, decimal X3, decimal Y3, TextRun? Text = null, ImageUse? Image = null,
        TransparencyState? Transparency = null, GroupRecording? Group = null, string? ResourceKey = null, ParagraphPaint? Paragraph = null, PatternDefinition? Pattern = null, ShadingDefinition? Shading = null, string? PatternColorKey = null, long PatternCellBytes = 0, ColorSpaceDefinition? ColorSpace = null, decimal[]? ColorComponents = null, OptionalContentBinding? OptionalContent = null, string? StructureRole = null, int StructureMcid = 0, int ArtifactType = -1, int ArtifactSubtype = -1, bool ArtifactHasBounds = false, PdfArtifactAttachment ArtifactAttached = PdfArtifactAttachment.None);
    private sealed class CommandChunk
    {
        internal readonly VectorCommand[] Commands = new VectorCommand[32];
        internal int Count;
        internal CommandChunk? Next;
    }
    private sealed class PageContent
    {
        internal CommandChunk? First;
        internal CommandChunk? Last;
        internal int Count;
        internal long NativeExtraCommands, ExecutedGroupCommands, TransparencyInvocations;
        internal int TransparencyDepth;
        internal bool HasPath;
        internal int ArtifactDepth;
        internal int Depth;
        internal int MaximumDepth;
        internal long Bytes;
        internal uint EncodedTrailer;
    }

    internal void AppendContent(object identity, VectorOperator kind, decimal x, decimal y,
        PdfFillRule rule, CancellationToken token, decimal x2 = 0, decimal y2 = 0, decimal x3 = 0, decimal y3 = 0,
        ReadOnlySpan<decimal> dash = default)
    {
        var operation = kind switch { VectorOperator.Move => "MoveTo", VectorOperator.Line => "LineTo", VectorOperator.Close => "ClosePath", VectorOperator.Curve => "CurveTo", VectorOperator.Stroke => "Stroke", VectorOperator.SaveState => "SaveGraphicsState", VectorOperator.RestoreState => "RestoreGraphicsState", VectorOperator.Transform => "Transform", VectorOperator.Clip => "Clip", VectorOperator.End => "EndPath",
            VectorOperator.SvgWidth => "SetLineWidth", VectorOperator.SvgCap => "SetLineCap",
            VectorOperator.SvgJoin => "SetLineJoin", VectorOperator.SvgDash => "SetLineDash", _ => "Fill" };
        EnterOperation(operation, AuthorizationAccess.General);
        var started = Stopwatch.GetTimestamp();
        long work = 0;
        try
        {
            ThrowIfDisposed();
            var surface = ResolveDrawingSurface(identity);
            Check(); Charge(1);
            if (kind is VectorOperator.Move or VectorOperator.Line) { Validate(x, "x"); Validate(y, "y"); }
            if (kind == VectorOperator.Curve) { Validate(x, "x1"); Validate(y, "y1"); Validate(x2, "x2"); Validate(y2, "y2"); Validate(x3, "x3"); Validate(y3, "y3"); }
            if (kind == VectorOperator.Transform) { Validate(x, "a"); Validate(y, "b"); Validate(x2, "c"); Validate(y2, "d"); Validate(x3, "e"); Validate(y3, "f"); }
            if (kind == VectorOperator.SvgWidth) { Validate(x, "width"); if (x < 0) throw new ArgumentOutOfRangeException("width"); }
            if (kind is VectorOperator.SvgCap or VectorOperator.SvgJoin && x is not (0 or 1 or 2))
                throw new ArgumentOutOfRangeException(kind == VectorOperator.SvgCap ? "cap" : "join");
            if (kind == VectorOperator.SvgDash)
            {
                Validate(x, "phase");
                if (x < 0) throw new ArgumentOutOfRangeException("phase");
                if (dash.Length > 8) throw new ArgumentOutOfRangeException(nameof(dash));
                bool positive = dash.IsEmpty;
                foreach (decimal length in dash)
                {
                    Validate(length, nameof(dash));
                    if (length < 0) throw new ArgumentOutOfRangeException(nameof(dash));
                    positive |= length > 0;
                }
                if (!positive) throw new ArgumentException("The dash pattern cannot be all zero.", nameof(dash));
            }
            if (kind is VectorOperator.Fill or VectorOperator.Clip && rule is not PdfFillRule.Nonzero and not PdfFillRule.EvenOdd)
                throw new ArgumentOutOfRangeException(nameof(rule));
            var content = surface.Content;
            if (kind is VectorOperator.Line or VectorOperator.Close or VectorOperator.Curve && content?.HasPath != true)
                throw new InvalidOperationException("A current point is required.");
            if (kind is VectorOperator.SaveState or VectorOperator.RestoreState or VectorOperator.Transform && content?.HasPath == true)
                throw new InvalidOperationException("Graphics-state operations require a terminated path.");
            if (kind == VectorOperator.RestoreState && (content?.Depth ?? 0) == 0)
                throw new InvalidOperationException("There is no saved graphics state.");
            if (kind == VectorOperator.SaveState && (content?.Depth ?? 0) + (surface is Page page ? PageOriginalWrapperDepth(page) : 0) >= options.MaxGraphicsStateDepth)
                throw ContentLimit("MaxGraphicsStateDepth", operation);
            if (DrawingCommandCount(surface) + 1 > options.MaxContentCommandsPerPage) throw ContentLimit("MaxContentCommandsPerPage", operation);
            var needsChunk = content?.Last is null || content.Last.Count == 32;
            var objectCount = 2L + pageCount + (documentInfo is null ? 0 : 1) + contentPageCount
                + (content is null ? 1 : 0) + usedFontObjectCount + usedImageObjectCount + copiedObjectCount + ScaleObjectCount;
            if (objectCount > options.MaxIndirectObjects) throw ContentLimit("MaxIndirectObjects", operation);
            var reservation = (content is null ? 512 : 0) + (needsChunk ? 8192 : 0)
                + (dash.IsEmpty ? 0 : 32 + 16L * dash.Length);
            if (reservation > options.MaxAccountedStorageBytes - liveStorage) throw ContentLimit("MaxAccountedStorageBytes", operation);
            var candidate = new VectorCommand(kind, x, y, rule, x2, y2, x3, y3,
                ColorComponents: dash.IsEmpty ? null : dash.ToArray());
            candidate = PreparePatternCommand(surface, candidate, Charge, operation);
            AdmitAuthoredPatternAppend(surface, candidate, Charge, operation);
            using var revisions=StageStructureContentRevision(surface,Charge,Check,operation);
            Check(); Charge(1); // Admit the typed command transfer before allocation/commit.
            liveStorage += reservation;
            try
            {
                var next = content ?? new PageContent();
                var chunk = needsChunk ? new CommandChunk() : next.Last!;
                chunk.Commands[chunk.Count] = candidate;
                chunk.Count++;
                if (needsChunk)
                {
                    if (next.Last is null) next.First = chunk; else next.Last.Next = chunk;
                    next.Last = chunk;
                }
                next.Count++;
                if (kind == VectorOperator.Clip) next.NativeExtraCommands++;
                if (kind is VectorOperator.Move or VectorOperator.Line or VectorOperator.Close or VectorOperator.Curve) next.HasPath = true;
                else if (kind is VectorOperator.Fill or VectorOperator.Stroke or VectorOperator.Clip or VectorOperator.End) next.HasPath = false;
                if (kind == VectorOperator.SaveState) { next.Depth++; next.MaximumDepth = Math.Max(next.MaximumDepth, next.Depth); }
                else if (kind == VectorOperator.RestoreState) next.Depth--;
                if (content is null && surface is Page) contentPageCount++;
                surface.Content = next; CommitPatternCellData(surface, candidate);
                revisions?.Apply();
            }
            catch { liveStorage -= reservation; throw; }
        }
        finally { ExitOperation(); }

        void Check() => CheckBoundary(token, started, options.Deadline, operation);
        void Charge(long amount)
        {
            if (amount > options.MaxWorkPerOperation - work) throw ContentLimit("MaxWorkPerOperation", operation);
            if (amount > options.MaxLifetimeWork - lifetimeWork) throw ContentLimit("MaxLifetimeWork", operation);
            work += amount; lifetimeWork += amount;
        }
        void Validate(decimal value, string name)
        {
            Check(); Charge(1);
            if (value < -1_000_000m || value > 1_000_000m || decimal.Round(value, 6) != value)
                throw new ArgumentOutOfRangeException(name);
        }
    }

    private static PdfException ContentLimit(string limit, string operation)
        => new("ResourceLimitExceeded", operation, limit, "PDF-080");

    private static int FormatCommand(VectorCommand command, Span<char> target)
    {
        if(command.Operator>=VectorOperator.SvgWidth)return FormatSvgStyle(command,target);
        if (command.Operator == VectorOperator.StructureEnd) return Append(target, 0, "EMC\n");
        if (command.Operator == VectorOperator.StructureBegin)
        { int n = Append(target, 0, "/"); n = Append(target, n, command.StructureRole!); n = Append(target, n, " <</MCID "); n = AppendNumber(target, n, command.StructureMcid); return Append(target, n, ">> BDC\n"); }
        if (command.Operator == VectorOperator.ArtifactBegin)
        {
            if (command.ArtifactType < 0 && !command.ArtifactHasBounds
                && command.ArtifactAttached == PdfArtifactAttachment.None) return Append(target, 0, "/Artifact BMC\n");
            var markerLength = Append(target, 0, "/Artifact <</Type /");
            if (command.ArtifactType >= 0)
                markerLength = AppendArtifactName(target, markerLength, command.ArtifactType, subtype: false);
            if (command.ArtifactSubtype >= 0)
            {
                markerLength = Append(target, markerLength, " /Subtype /");
                markerLength = AppendArtifactName(target, markerLength, command.ArtifactSubtype, subtype: true);
            }
            if (command.ArtifactHasBounds)
            {
                markerLength = Append(target, markerLength, " /BBox [");
                markerLength += Scalar(command.X, target[markerLength..]); target[markerLength++] = ' ';
                markerLength += Scalar(command.Y, target[markerLength..]); target[markerLength++] = ' ';
                markerLength += Scalar(command.X2, target[markerLength..]); target[markerLength++] = ' ';
                markerLength += Scalar(command.Y2, target[markerLength..]);
                markerLength = Append(target, markerLength, "]");
            }
            if (command.ArtifactAttached != PdfArtifactAttachment.None)
            {
                markerLength = Append(target, markerLength, " /Attached [");
                markerLength = AppendArtifactAttachments(target, markerLength, command.ArtifactAttached);
                markerLength = Append(target, markerLength, "]");
            }
            return Append(target, markerLength, ">> BDC\n");
        }
        if (command.Operator == VectorOperator.ArtifactEnd) return Append(target, 0, "EMC\n");
        if (command.Operator == VectorOperator.ImageState) return FormatImageCommand(command, target);
        if (command.Operator >= VectorOperator.Transparency) return FormatTransparencyCommand(command, target);
        var length = 0;
        if (command.Operator is VectorOperator.Move or VectorOperator.Line or VectorOperator.Curve or VectorOperator.Transform)
        {
            length = Scalar(command.X, target);
            target[length++] = ' ';
            length += Scalar(command.Y, target[length..]);
            target[length++] = ' ';
            if (command.Operator is VectorOperator.Curve or VectorOperator.Transform)
            {
                length += Scalar(command.X2, target[length..]); target[length++] = ' ';
                length += Scalar(command.Y2, target[length..]); target[length++] = ' ';
                length += Scalar(command.X3, target[length..]); target[length++] = ' ';
                length += Scalar(command.Y3, target[length..]); target[length++] = ' ';
            }
        }
        return Append(target, length, command.Operator switch
        {
            VectorOperator.Move => "m\n", VectorOperator.Line => "l\n", VectorOperator.Close => "h\n",
            VectorOperator.Curve => "c\n", VectorOperator.Stroke => "S\n",
            VectorOperator.SaveState => "q\n", VectorOperator.RestoreState => "Q\n", VectorOperator.Transform => "cm\n",
            VectorOperator.Clip => command.Rule == PdfFillRule.Nonzero ? "W n\n" : "W* n\n", VectorOperator.End => "n\n",
            _ => command.Rule == PdfFillRule.Nonzero ? "f\n" : "f*\n"
        });
    }

    private static int AppendArtifactName(Span<char> target, int offset, int value, bool subtype)
        => Append(target, offset, (subtype, value) switch
        {
            (false, (int)PdfArtifactType.Pagination) => "Pagination",
            (false, (int)PdfArtifactType.Layout) => "Layout",
            (false, (int)PdfArtifactType.Page) => "Page",
            (false, (int)PdfArtifactType.Background) => "Background",
            (true, (int)PdfArtifactSubtype.Header) => "Header",
            (true, (int)PdfArtifactSubtype.Footer) => "Footer",
            (true, (int)PdfArtifactSubtype.Watermark) => "Watermark",
            _ => throw new InvalidOperationException("Artifact metadata contains an invalid enum value.")
        });

    private static int AppendArtifactAttachments(Span<char> target, int offset, PdfArtifactAttachment attached)
    {
        bool any = false;
        if ((attached & PdfArtifactAttachment.Top) != 0) offset = AppendArtifactAttachment(target, offset, "Top", ref any);
        if ((attached & PdfArtifactAttachment.Bottom) != 0) offset = AppendArtifactAttachment(target, offset, "Bottom", ref any);
        if ((attached & PdfArtifactAttachment.Left) != 0) offset = AppendArtifactAttachment(target, offset, "Left", ref any);
        if ((attached & PdfArtifactAttachment.Right) != 0) offset = AppendArtifactAttachment(target, offset, "Right", ref any);
        return offset;
    }

    private static int AppendArtifactAttachment(Span<char> target, int offset, string name, ref bool any)
    {
        if (any) target[offset++] = ' ';
        offset = Append(target, offset, "/");
        any = true;
        return Append(target, offset, name);
    }

    private static int Scalar(decimal value, Span<char> target)
    {
        if (value.Scale == 0 && value is >= int.MinValue and <= int.MaxValue &&
            ((int)value).TryFormat(target, out int digits, provider: CultureInfo.InvariantCulture))
            return digits;

        if (!value.TryFormat(target[..32], out var written, "0.######", CultureInfo.InvariantCulture))
            throw new InvalidOperationException("Scalar formatting capacity exceeded.");
        return written;
    }

    private int CommandLength(VectorCommand command, ref long work, string operation = "Save")
    {
        if(command.Operator>=VectorOperator.SvgWidth)
        {Span<char> svg=stackalloc char[256];int n=FormatSvgStyle(command,svg);ChargeContentWork(n+32,ref work,operation);return n;}
        if (command.Operator is VectorOperator.StructureBegin or VectorOperator.StructureEnd or VectorOperator.ArtifactBegin or VectorOperator.ArtifactEnd)
        { Span<char> marker = stackalloc char[192]; int n = FormatCommand(command, marker); ChargeContentWork(n + 32, ref work, operation); return n; }
        if (command.Operator == VectorOperator.ImageState)
        { Span<char> state = stackalloc char[256]; var count = FormatImageCommand(command, state); ChargeContentWork(count + 32, ref work, operation); return count; }
        if (command.Operator >= VectorOperator.Transparency)
        {
            Span<char> buffer = stackalloc char[512];
            var transparencyLength = FormatTransparencyCommand(command, buffer);
            ChargeContentWork(transparencyLength + 32, ref work, operation);
            return transparencyLength;
        }
        ChargeContentWork(1, ref work, operation);
        if (command.Operator is VectorOperator.Close or VectorOperator.Stroke or VectorOperator.SaveState or VectorOperator.RestoreState or VectorOperator.End) return 2;
        ChargeContentWork(1, ref work, operation);
        if (command.Operator == VectorOperator.Fill) return command.Rule == PdfFillRule.Nonzero ? 2 : 3;
        ChargeContentWork(1, ref work, operation);
        if (command.Operator == VectorOperator.Clip) return command.Rule == PdfFillRule.Nonzero ? 4 : 5;
        var length = ScalarLength(command.X, ref work, operation) + ScalarLength(command.Y, ref work, operation) + 4;
        ChargeContentWork(1, ref work, operation);
        if (command.Operator is VectorOperator.Curve or VectorOperator.Transform)
            length += ScalarLength(command.X2, ref work, operation) + ScalarLength(command.Y2, ref work, operation) + ScalarLength(command.X3, ref work, operation) + ScalarLength(command.Y3, ref work, operation) + 4;
        ChargeContentWork(1, ref work, operation);
        if (command.Operator == VectorOperator.Transform) length++;
        return length;
    }

    private int ScalarLength(decimal value, ref long work, string operation = "Save")
    {
        ChargeContentWork(1, ref work, operation); // Scalar entry/sign.
        var negative = value < 0;
        ChargeContentWork(1, ref work, operation);
        var magnitude = decimal.Abs(value);
        ChargeContentWork(1, ref work, operation); // Whole-part conversion.
        var integral = decimal.Truncate(magnitude);
        var digits = 1;
        while (true)
        {
            ChargeContentWork(1, ref work, operation);
            if (integral < 10) break;
            ChargeContentWork(1, ref work, operation);
            integral = decimal.Truncate(integral / 10); digits++;
        }
        var places = 0;
        while (true)
        {
            ChargeContentWork(1, ref work, operation);
            if (places >= 6) break;
            ChargeContentWork(1, ref work, operation);
            if (decimal.Round(magnitude, places) == magnitude) break;
            places++;
        }
        ChargeContentWork(1, ref work, operation);
        return (negative ? 1 : 0) + digits + (places == 0 ? 0 : 1 + places);
    }

    private void ChargeContentWork(long amount, ref long work, string operation)
    {
        redactionParent?.Work(amount);
        if (amount > options.MaxWorkPerOperation - work) throw ContentLimit("MaxWorkPerOperation", operation);
        if (amount > options.MaxLifetimeWork - lifetimeWork) throw ContentLimit("MaxLifetimeWork", operation);
        work = checked(work + amount);
        lifetimeWork = checked(lifetimeWork + amount);
    }
}
