using System.Diagnostics;
using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private const int StampCommands = 14;
    private const long StampStorage = 768;
    private int stampedPageCount, scaledStampedPageCount;

    private sealed class TextStamp(PageFont? font, TransparencyState transparency, ushort[] codes, PdfStampLayer layer,
        decimal x, decimal y, decimal size, decimal cosine, decimal sine, decimal red, decimal green, decimal blue)
    {
        internal readonly PageFont? Font = font;
        internal readonly TransparencyState Transparency = transparency;
        internal readonly ushort[] Codes = codes;
        internal readonly PdfStampLayer Layer = layer;
        internal readonly decimal X = x, Y = y, Size = size, Cosine = cosine, Sine = sine,
            Red = red, Green = green, Blue = blue;
        internal TextStamp? Next;
        internal TextRun? ShapedRun;
        internal ParagraphPaint? Paragraph;
        internal PdfDocumentBuilder? ParagraphOwner;
        internal FormFlattenStampPaint? FlattenPaint;
        internal string? EditShow, EditedText;
        internal long EditStorage;
    }

    private long PageOriginalWrapperDepth(Page page) => (page.HasScale ? 1L : 0) + (UsePatternPageScope(page) || page.Stamps is not null ? 1L : 0);
    private long PageCommandCount(Page page) => (long)(page.Content?.Count ?? 0) + (page.Content?.NativeExtraCommands ?? 0) + (page.Content?.ExecutedGroupCommands ?? 0)
        + (page.Copied?.ContentCommands ?? 0) + (page.HasScale ? 3L : 0)
        + (page.Stamps is null ? 0 : 2L + StampCommands * (long)page.StampCount + page.ShapedStampCommands)
        + (UsePatternPageScope(page) ? (page.Stamps is null ? 1L : -1L) : 0);

    private long FirstStampFrameCommands(Page page)
        => page.Stamps is not null ? 0 : patternCount != 0 || copiedPatternCount != 0 ? (page.HasFrame ? 0 : 1) : 2;

    private long FirstStampFrameBytes(Page page, bool prefix)
        => page.Stamps is not null ? 0 : patternCount != 0 || copiedPatternCount != 0
            ? (page.HasFrame || !prefix ? 0 : ("/" + PatternScopeResourceName + " Do\n").Length) : 2;

    private long AddedStampScopeObjects(Page page)
        => PatternScopeObjectCount + (patternCount != 0 || copiedPatternCount != 0 ? (page.HasFrame ? 0 : 1) : 0);

    private void AdmitStampPatternScope(Page page, Action<long> charge, string operation)
    {
        RequireStructureStreamLocation(page, true, patternCount != 0 || copiedPatternCount != 0, charge, operation);
        if (patternCount == 0 && copiedPatternCount == 0) return;
        RequireCapacity(options.MaxPatternDepth, (long)(page.Copied?.PatternDepth ?? 0) + 1, "MaxPatternDepth", operation);
        PatternScopeBounds(page.Geometry?.MediaBox ?? new PdfPageBox(0, 0, page.Width, page.Height), page.Scale, charge, operation);
    }

    /// <summary>Adds opaque text in page user coordinates, before or after the entire ordinary content block.</summary>
    public void AddTextStamp(int pageIndex, PdfFont font, string text, PdfTextStampOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        const string operation = "AddTextStamp";
        EnterOperation(access: AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0, reserved = 0;
        try
        {
            ThrowIfDisposed(); Charge(1);
            var page = PageAt(pageIndex);
            ArgumentNullException.ThrowIfNull(font); ArgumentNullException.ThrowIfNull(text);
            if (!ReferenceEquals(font.Owner, this)) throw new ArgumentException("Font belongs to a different builder.", nameof(font));
            // Snapshot caller options before any text processing.
            var layer = options?.Layer ?? PdfStampLayer.Overlay;
            var x = options?.X ?? 0; var y = options?.Y ?? 0; var size = options?.FontSize ?? 12;
            var rotation = options?.Rotation ?? 0;
            var red = options?.Red ?? 0; var green = options?.Green ?? 0; var blue = options?.Blue ?? 0;
            if (layer is not PdfStampLayer.Overlay and not PdfStampLayer.Underlay) throw new ArgumentOutOfRangeException(nameof(options.Layer));
            ScalarArgument(x, nameof(options.X)); ScalarArgument(y, nameof(options.Y)); ScalarArgument(size, nameof(options.FontSize));
            if (size <= 0) throw new ArgumentOutOfRangeException(nameof(options.FontSize));
            Channel(red, nameof(options.Red)); Channel(green, nameof(options.Green)); Channel(blue, nameof(options.Blue));
            if (rotation < -360 || rotation > 360 || decimal.Round(rotation, 6) != rotation)
                throw new ArgumentOutOfRangeException(nameof(options.Rotation));
            var metrics = font.Metrics ?? throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-012");
            if (text.Length > this.options.MaxTextCodeUnitsPerRun) throw ContentLimit("MaxTextCodeUnitsPerRun", operation);
            if (text.Length > this.options.MaxLifetimeTextCodeUnits - lifetimeTextUnits) throw ContentLimit("MaxLifetimeTextCodeUnits", operation);
            if (text.Length == 0) return;
            RequireCapacity(this.options.MaxStampsPerPage, (long)page.StampCount + 1, "MaxStampsPerPage", operation);
            ValidateLayerBoundary(page, operation);
            AdmitStampPatternScope(page, Charge, operation);
            var commands = PageCommandCount(page) + StampCommands + FirstStampFrameCommands(page);
            RequireCapacity(this.options.MaxContentCommandsPerPage, commands, "MaxContentCommandsPerPage", operation);
            var depth = Math.Max(1L, 1L + Math.Max(page.Content?.MaximumDepth ?? 0, page.Copied?.MaximumGraphicsStateDepth ?? 0))
                + (page.HasScale ? 1 : 0);
            RequireCapacity(this.options.MaxGraphicsStateDepth, depth, "MaxGraphicsStateDepth", operation);
            Charge(128);
            rotation = (rotation % 360 + 360) % 360;
            var (cosine, sine) = rotation switch
            {
                0 => (1m, 0m), 90 => (0m, 1m), 180 => (-1m, 0m), 270 => (0m, -1m),
                _ => (decimal.Round((decimal)Math.Cos((double)rotation * Math.PI / 180), 6, MidpointRounding.ToEven),
                    decimal.Round((decimal)Math.Sin((double)rotation * Math.PI / 180), 6, MidpointRounding.ToEven))
            };
            decimal advance = 0;
            for (var i = 0; i < text.Length; i++)
            {
                Charge(64); lifetimeTextUnits++; var code = text[i];
                if (code is < ' ' or > '~' || metrics.Glyphs[code - 32] == 0)
                    throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-012");
                advance = checked(advance + SerializedMetric(metrics.Widths[code - 32]) * size / 1000m);
            }
            Charge(256);
            // Conservative owned-font bounds include the last glyph's possible overhang.
            var left = Math.Min(0m, metrics.XMin * size / 1000m);
            var right = advance + Math.Max(0m, metrics.XMax * size / 1000m);
            var bottom = Math.Min(metrics.Descent, metrics.YMin) * size / 1000m;
            var top = Math.Max(metrics.Ascent, metrics.YMax) * size / 1000m;
            Corner(left, bottom); Corner(left, top); Corner(right, bottom); Corner(right, top);

            FontUse? use = null; PageFont? membership = null;
            for (var entry = usedFonts; entry is not null; entry = entry.Next)
            { Charge(1); if (!entry.Shaped && ReferenceEquals(entry.Font, font)) { use = entry; break; } }
            for (var entry = page.Fonts; entry is not null; entry = entry.Next)
            { Charge(1); if (!entry.Use.Shaped && ReferenceEquals(entry.Use.Font, font)) { membership = entry; break; } }
            var newGlobal = use is null; var newPage = membership is null;
            RequireCapacity(this.options.MaxFonts, usedFontCount + (newGlobal ? 1L : 0) + copiedFontCount, "MaxFonts", operation);
            RequireCapacity(this.options.MaxIndirectObjects, 2L + pageCount + (documentInfo is null ? 0 : 1)
                + contentPageCount + (usedFontObjectCount + (newGlobal ? FontObjectCount(font) : 0)) + usedImageObjectCount + copiedObjectCount
                + ScaleObjectCount + (page.HasFrame ? 0 : 2) + AddedStampScopeObjects(page), "MaxIndirectObjects", operation);
            if (page.StampTransparency is null) RequireCapacity(this.options.MaxTransparencyStates, (long)transparencyStateCount + copiedTransparencyStates + 1, "MaxTransparencyStates", operation);
            Reserve((page.StampTransparency is null ? 512 : 0) + StampStorage + ArrayStorage(text.Length, 2) + (newGlobal ? 256 : 0) + (newPage ? 256 : 0) + 8192);
            Charge(text.Length);
            var codes = new ushort[text.Length];
            for (var i = 0; i < text.Length; i++) { Charge(1); codes[i] = text[i]; }
            var nextUse = use ?? new FontUse(font, usedFontCount + 1);
            var key = newPage && page.Copied is not null ? UniqueStampFontKey(page, Charge) : null;
            var nextMembership = membership ?? new PageFont(nextUse, key);
            var reset = page.StampTransparency ?? new TransparencyState { Id = transparencyStateCount + 1, Stroke = 1, Fill = 1,
                Blend = PdfBlendMode.Normal, Shape = false, TextKnockout = true, StampReset = true,
                ResourceKey = page.Copied is not null ? UniqueTransparencyResourceKey(page, "ExtGState", "TrStamp", transparencyStateCount + 1, Charge) : "TrStamp" + (transparencyStateCount + 1).ToString(CultureInfo.InvariantCulture) };
            var stamp = new TextStamp(nextMembership, reset, codes, layer, x, y, size, cosine, sine, red, green, blue);
            long bytes = 0;
            EmitStamp(stamp, fragment => { Charge(fragment.Length); bytes = checked(bytes + fragment.Length); }, Charge);
            for (var side = 0; side < 2; side++)
            {
                var prefix = side == 0;
                var frameBytes = CountPageFrame(page, prefix, Charge) + FirstStampFrameBytes(page, prefix)
                    + ((layer == PdfStampLayer.Underlay) == prefix ? bytes : 0);
                RequireCapacity(this.options.MaxContentBytesPerStream, frameBytes, "MaxContentBytesPerStream", operation);
            }
            var retainedBytes = bytes + FirstStampFrameBytes(page, true) + FirstStampFrameBytes(page, false);
            RequireCapacity(this.options.MaxLifetimeContentBytes - lifetimeContentBytes, retainedBytes, "MaxLifetimeContentBytes", operation);
            lifetimeContentBytes += retainedBytes;
            Charge(1); // All throwing admission precedes publication.
            if (page.StampTransparency is null)
            { reset.Next = transparencyStates; transparencyStates = reset; transparencyStateCount++; page.StampTransparency = reset; }
            page.UsesTransparency = true;
            if (newGlobal)
            {
                if (lastUsedFont is null) usedFonts = nextUse; else lastUsedFont.Next = nextUse;
                lastUsedFont = nextUse; usedFontCount++; usedFontObjectCount += FontObjectCount(font);
            }
            if (newPage) { nextMembership.Next = page.Fonts; page.Fonts = nextMembership; }
            if (page.Stamps is null) { page.Stamps = stamp; stampedPageCount++; if (page.HasScale) scaledStampedPageCount++; }
            else page.LastStamp!.Next = stamp;
            page.LastStamp = stamp; page.StampCount++;
            InvalidateStructureAuthoringClaim();
            reserved = 8192;

            void Corner(decimal a, decimal b)
            {
                Charge(16); var px = checked(cosine * a - sine * b + x); var py = checked(sine * a + cosine * b + y);
                if (px < -1000000m || px > 1000000m || py < -1000000m || py > 1000000m)
                    throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-021");
            }
        }
        finally { liveStorage -= reserved; ExitOperation(); }
        void Charge(long amount) => EditBoundary(operation, cancellationToken, started, ref work, amount);
        void Reserve(long amount)
        {
            RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage, amount, "MaxAccountedStorageBytes", operation);
            liveStorage += amount; reserved += amount;
        }
        static void ScalarArgument(decimal value, string name)
        { if (value < -1000000m || value > 1000000m || decimal.Round(value, 6) != value) throw new ArgumentOutOfRangeException(name); }
        static void Channel(decimal value, string name)
        { if (value < 0 || value > 1 || decimal.Round(value, 6) != value) throw new ArgumentOutOfRangeException(name); }
    }

    private static void ValidateLayerBoundary(Page page, string operation)
    {
        if (page.OptionalContentDepth != 0) throw new InvalidOperationException("Optional-content markers cannot cross a stamp boundary.");
        if (page.Content is { } content && (content.Depth != 0 || content.HasPath))
            throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-021");
        // Imported blocks already passed the typed whole-program boundary validator.
    }

    private static string UniqueStampFontKey(Page page, Action<long> charge)
    {
        var fonts = CopiedFontEntries(page.Copied!.Resources, charge);
        for (var serial = 0; ; serial++)
        {
            charge(64); var key = "AMStamp" + serial.ToString(CultureInfo.InvariantCulture); var found = false;
            foreach (var entry in fonts)
            { charge(1); if (CopiedKey(entry.Name, key, charge)) { found = true; break; } }
            for (var entry = page.Fonts; !found && entry is not null; entry = entry.Next)
            { charge(32); if (entry.ResourceKey == key) found = true; }
            if (!found) return key;
        }
    }

    private static CopiedPdfEntry[] CopiedFontEntries(CopiedPdfValue resources, Action<long> charge)
    {
        resources = CopiedDereference(resources, charge);
        foreach (var entry in resources.Entries)
        { charge(1); if (CopiedKey(entry.Name, "Font", charge)) return CopiedDereference(entry.Value, charge).Entries; }
        return [];
    }

    private static int FormatStampStart(TextStamp stamp, Span<char> buffer, Action<long> charge)
    {
        charge(768);
        var n = Append(buffer, 0, "q\n/");
        n = Append(buffer, n, stamp.Transparency.ResourceKey!); n = Append(buffer, n, " gs\n");
        n += Scalar(stamp.Red, buffer[n..]); n = Append(buffer, n, " ");
        n += Scalar(stamp.Green, buffer[n..]); n = Append(buffer, n, " ");
        n += Scalar(stamp.Blue, buffer[n..]); n = Append(buffer, n, " rg\nBT\n/");
        if (stamp.Font!.ResourceKey is { } key) n = Append(buffer, n, key);
        else { n = Append(buffer, n, "F"); n = AppendNumber(buffer, n, stamp.Font!.Use.Id); }
        n = Append(buffer, n, " "); n += Scalar(stamp.Size, buffer[n..]);
        n = Append(buffer, n, " Tf\n0 Tr\n0 Tc\n0 Tw\n100 Tz\n0 Ts\n");
        n += Scalar(stamp.Cosine, buffer[n..]); n = Append(buffer, n, " ");
        n += Scalar(stamp.Sine, buffer[n..]); n = Append(buffer, n, " ");
        n += Scalar(-stamp.Sine, buffer[n..]); n = Append(buffer, n, " ");
        n += Scalar(stamp.Cosine, buffer[n..]); n = Append(buffer, n, " ");
        n += Scalar(stamp.X, buffer[n..]); n = Append(buffer, n, " ");
        n += Scalar(stamp.Y, buffer[n..]);
        return Append(buffer, n, " Tm\n<");
    }

    private static void EmitStamp(TextStamp stamp, TextFragment emit, Action<long> charge)
    {
        if (stamp.FlattenPaint is { } flattened)
        { EmitFormFlattenStamp(flattened, emit, charge); return; }
        if (stamp.Paragraph is not null)
        {
            var owner = stamp.ParagraphOwner!;
            foreach (var fragment in owner.ParagraphStampFragments(stamp, charge, !owner.shapedEncodingPrepared))
            { charge(fragment.Length); emit(fragment); }
            return;
        }
        if (stamp.ShapedRun is not null)
        {
            var owner = stamp.Font!.Use.Font.Owner;
            foreach (var fragment in owner.ShapedStampFragments(stamp, charge, !owner.shapedEncodingPrepared)) { charge(fragment.Length); emit(fragment); }
            return;
        }
        Span<char> buffer = stackalloc char[768];
        var length = FormatStampStart(stamp, buffer, charge);
        if (stamp.EditShow is { } edited)
        {
            // FormatStampStart ends immediately after the original '<'. A
            // compensated show owns its entire string/array and operator.
            emit(buffer[..(length - 1)]);
            for (int at = 0; at < edited.Length; at += 1024)
            { int count = Math.Min(1024, edited.Length - at); charge(count); emit(edited.AsSpan(at, count)); }
            emit("ET\nQ\n");
            return;
        }
        emit(buffer[..length]); length = 0;
        foreach (var code in stamp.Codes)
        {
            charge(4);
            if (length == buffer.Length) { emit(buffer); length = 0; }
            code.TryFormat(buffer[length..], out var count, stamp.Font!.Use.Font.Metrics!.IsCff ? "X2" : "X4", CultureInfo.InvariantCulture); length += count;
        }
        if (length != 0) emit(buffer[..length]);
        emit("> Tj\nET\nQ\n");
    }
}
