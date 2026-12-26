using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    public void AddShapedTextStamp(int pageIndex, PdfShapedTextRun run, PdfTextStampOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        const string operation = "AddShapedTextStamp";
        ArgumentNullException.ThrowIfNull(run);
        var layer = options?.Layer ?? PdfStampLayer.Overlay;
        var x = options?.X ?? 0; var y = options?.Y ?? 0; var size = options?.FontSize ?? 12;
        var rotation = options?.Rotation ?? 0; var red = options?.Red ?? 0; var green = options?.Green ?? 0; var blue = options?.Blue ?? 0;
        if (layer is not PdfStampLayer.Overlay and not PdfStampLayer.Underlay) throw new ArgumentOutOfRangeException(nameof(options));
        ShapedScalar(x, nameof(options.X)); ShapedScalar(y, nameof(options.Y)); ShapedScalar(size, nameof(options.FontSize), true);
        if (rotation < -360 || rotation > 360 || decimal.Round(rotation, 6) != rotation) throw new ArgumentOutOfRangeException(nameof(options.Rotation));
        Channel(red); Channel(green); Channel(blue);
        EnterOperation(access: AuthorizationAccess.General); var started = Stopwatch.GetTimestamp(); long work = 0, reserved = 0;
        try
        {
            ThrowIfDisposed(); Check(); run.EnsureAlive();
            if (!ReferenceEquals(run.Owner, this)) throw new ArgumentException("Result belongs to a different builder.", nameof(run));
            var page = PageAt(pageIndex); var text = run.LogicalText; if (text.Length == 0) return;
            ValidateLayerBoundary(page, operation);
            AdmitStampPatternScope(page, Charge, operation);
            RequireCapacity(this.options.MaxLifetimeTextCodeUnits - lifetimeTextUnits, text.Length, "MaxLifetimeTextCodeUnits", operation);
            RequireCapacity(this.options.MaxStampsPerPage, page.StampCount + 1L, "MaxStampsPerPage", operation);
            var extraCommands = 3L + 2L * run.GlyphSpan.Length;
            RequireCapacity(this.options.MaxContentCommandsPerPage, PageCommandCount(page) + StampCommands + extraCommands + FirstStampFrameCommands(page), "MaxContentCommandsPerPage", operation);
            RequireCapacity(this.options.MaxGraphicsStateDepth, 2L + Math.Max(page.Content?.MaximumDepth ?? 0, page.Copied?.MaximumGraphicsStateDepth ?? 0) + (page.HasScale ? 1 : 0), "MaxGraphicsStateDepth", operation);
            rotation = (rotation % 360 + 360) % 360;
            Charge(128);
            var (cosine, sine) = rotation switch
            {
                0 => (1m, 0m), 90 => (0m, 1m), 180 => (-1m, 0m), 270 => (0m, -1m),
                _ => (decimal.Round((decimal)Math.Cos((double)rotation * Math.PI / 180), 6, MidpointRounding.ToEven),
                    decimal.Round((decimal)Math.Sin((double)rotation * Math.PI / 180), 6, MidpointRounding.ToEven))
            };
            var font = run.Font; var metrics = font.Metrics!;
            decimal penX = 0, penY = 0;
            foreach (var glyph in run.GlyphSpan)
            {
                Charge(1); var gx = (penX + glyph.XOffset) * size / run.UnitsPerEm; var gy = (penY + glyph.YOffset) * size / run.UnitsPerEm;
                Corner(gx + metrics.XMin * size / 1000, gy + metrics.YMin * size / 1000);
                Corner(gx + metrics.XMax * size / 1000, gy + metrics.YMax * size / 1000);
                Corner(gx + metrics.XMin * size / 1000, gy + metrics.YMax * size / 1000);
                Corner(gx + metrics.XMax * size / 1000, gy + metrics.YMin * size / 1000);
                penX += glyph.XAdvance; penY += glyph.YAdvance;
            }
            FontUse? use = null; PageFont? member = null;
            for (var item = usedFonts; item is not null; item = item.Next) { Charge(1); if (item.Shaped && ReferenceEquals(item.Font, font)) { use = item; break; } }
            for (var item = page.Fonts; item is not null; item = item.Next) { Charge(1); if (item.Use.Shaped && ReferenceEquals(item.Use.Font, font)) { member = item; break; } }
            var newGlobal = use is null; var newPage = member is null;
            RequireCapacity(this.options.MaxFonts, usedFontCount + copiedFontCount + (newGlobal ? 1L : 0), "MaxFonts", operation);
            RequireCapacity(this.options.MaxIndirectObjects, 2L + pageCount + (documentInfo is null ? 0 : 1) + contentPageCount + usedFontObjectCount + (newGlobal ? 6 : 0)
                + usedImageObjectCount + copiedObjectCount + ScaleObjectCount + (page.HasFrame ? 0 : 2) + AddedStampScopeObjects(page), "MaxIndirectObjects", operation);
            if (page.StampTransparency is null) RequireCapacity(this.options.MaxTransparencyStates, (long)transparencyStateCount + copiedTransparencyStates + 1, "MaxTransparencyStates", operation);
            var glyphs = run.GlyphSpan;
            Reserve(StampStorage + 512 + ArrayStorage(text.Length + 1, 2) + ArrayStorage(glyphs.Length, Unsafe.SizeOf<PdfShapedGlyph>()) + ArrayStorage(glyphs.Length, 2)
                + (newGlobal ? 256 : 0) + (newPage ? 512 : 0) + (page.StampTransparency is null ? 512 : 0) + 8192);
            var snapshot = new PdfShapedGlyph[glyphs.Length]; var gids = new ushort[glyphs.Length];
            for (var i = 0; i < glyphs.Length; i++) { Charge(1); snapshot[i] = glyphs[i]; gids[i] = glyphs[i].GlyphId; }
            Charge(text.Length); var logical = new string(text.AsSpan());
            var nextUse = use ?? new FontUse(font, usedFontCount + 1) { Shaped = true };
            var key = member?.ResourceKey ?? (newPage && page.Copied is not null ? UniqueStampFontKey(page, Charge) : null);
            var nextMember = member ?? new PageFont(nextUse, key);
            var reset = page.StampTransparency ?? new TransparencyState { Id = transparencyStateCount + 1, Stroke = 1, Fill = 1,
                Blend = PdfBlendMode.Normal, Shape = false, TextKnockout = true, StampReset = true,
                ResourceKey = page.Copied is not null ? UniqueTransparencyResourceKey(page, "ExtGState", "TrStamp", transparencyStateCount + 1, Charge) : "TrStamp" + (transparencyStateCount + 1).ToString(CultureInfo.InvariantCulture) };
            var stamp = new TextStamp(nextMember, reset, gids, layer, x, y, size, cosine, sine, red, green, blue)
            { ShapedRun = new TextRun(nextUse, gids, size, key) { Shaped = new(logical, snapshot, run.UnitsPerEm) } };
            long bytes = 0;
            foreach (var fragment in ShapedStampFragments(stamp, Charge, admission: true)) { Charge(fragment.Length); bytes = checked(bytes + fragment.Length); }
            for (var side = 0; side < 2; side++)
                RequireCapacity(this.options.MaxContentBytesPerStream, CountPageFrame(page, side == 0, Charge) + FirstStampFrameBytes(page, side == 0)
                    + (((layer == PdfStampLayer.Underlay) == (side == 0)) ? bytes : 0), "MaxContentBytesPerStream", operation);
            var lifetimeBytes = bytes + FirstStampFrameBytes(page, true) + FirstStampFrameBytes(page, false);
            RequireCapacity(this.options.MaxLifetimeContentBytes - lifetimeContentBytes, lifetimeBytes, "MaxLifetimeContentBytes", operation);
            Check(); Charge(1);
            if (page.StampTransparency is null) { reset.Next = transparencyStates; transparencyStates = reset; transparencyStateCount++; page.StampTransparency = reset; }
            if (newGlobal) { if (lastUsedFont is null) usedFonts = nextUse; else lastUsedFont.Next = nextUse; lastUsedFont = nextUse; usedFontCount++; usedFontObjectCount += 6; }
            if (newPage) { nextMember.Next = page.Fonts; page.Fonts = nextMember; }
            if (page.Stamps is null) { page.Stamps = stamp; stampedPageCount++; if (page.HasScale) scaledStampedPageCount++; } else page.LastStamp!.Next = stamp;
            page.LastStamp = stamp; page.StampCount++; page.ShapedStampCommands += extraCommands; page.UsesTransparency = true;
            InvalidateStructureAuthoringClaim();
            lifetimeTextUnits += text.Length; lifetimeContentBytes += lifetimeBytes; reserved = 8192;

            void Corner(decimal a, decimal b)
            {
                Charge(1); var px = cosine * a - sine * b + x; var py = sine * a + cosine * b + y;
                if (px < -1_000_000 || px > 1_000_000 || py < -1_000_000 || py > 1_000_000) throw ContentLimit("ShapingCoordinateLimit", operation);
            }
        }
        finally { liveStorage -= reserved; ExitOperation(); }
        void Check() => CheckBoundary(cancellationToken, started, this.options.Deadline, operation);
        void Charge(long amount) { while (amount > 0) { Check(); var step = Math.Min(1024, amount); ChargeContentWork(step, ref work, operation); amount -= step; } }
        void Reserve(long amount) { Check(); RequireCapacity(this.options.MaxAccountedStorageBytes - liveStorage, amount, "MaxAccountedStorageBytes", operation); liveStorage += amount; reserved += amount; }
        static void Channel(decimal c) { if (c < 0 || c > 1 || decimal.Round(c, 6) != c) throw new ArgumentOutOfRangeException(nameof(options)); }
    }

    private IEnumerable<string> ShapedStampFragments(TextStamp stamp, Action<long> charge, bool admission = false)
    {
        string N(decimal value) { charge(64); return decimal.Round(value, 6, MidpointRounding.ToEven).ToString("0.######", CultureInfo.InvariantCulture); }
        yield return "q\n/" + stamp.Transparency.ResourceKey + " gs\n" + N(stamp.Red) + " " + N(stamp.Green) + " " + N(stamp.Blue) + " rg\n";
        yield return N(stamp.Cosine) + " " + N(stamp.Sine) + " " + N(-stamp.Sine) + " " + N(stamp.Cosine) + " " + N(stamp.X) + " " + N(stamp.Y) + " cm\n";
        foreach (var fragment in ShapedCommandFragments(new(VectorOperator.Text, 0, 0, default, 0, 0, 0, 0, stamp.ShapedRun!), charge, admission)) yield return fragment;
        yield return "Q\n";
    }
}
