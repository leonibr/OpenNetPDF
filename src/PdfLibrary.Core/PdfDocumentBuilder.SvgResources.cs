namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    // Import-local resource registry. Nothing in these lists is visible through
    // builder state until the enclosing PatternOperation commits.
    private sealed class SvgResourceStage(PdfDocumentBuilder owner, PatternOperation operation,
        Action<long> work, Action<long> reserve,
        Func<IReadOnlyList<SvgNativeCommand>, decimal[], bool, bool, SvgCandidate> compile,
        Func<decimal[], bool, Action<Action<VectorCommand>>, SvgCandidate> vectors)
    {
        private PatternDefinition? firstPattern, lastPattern;
        private ShadingDefinition? firstShading, lastShading;
        private FunctionDefinition? firstFunction, lastFunction;
        private MaskDefinition? firstMask, lastMask;
        private Entry? entries;
        private Active? active;
        private long cacheStorage;
        internal ColorSpaceDefinition? ActiveProfile {get;private set;}
        internal ColorSpaceDefinition? ActiveGrayProfile {get;private set;}
        private ColorSpaceDefinition? srgbMask,linearMask,srgbGrayMask,linearGrayMask,firstColor,lastColor;
        private IccProfileDefinition? firstIcc,lastIcc;
        internal int ColorSpaces,IccProfiles;
        internal int DeviceMask;
        internal long ColorBytes;
        internal double MaximumMaskCoefficientError,MaximumMaskTransferParameterError;
        internal int Patterns, Shadings, Functions, Masks;
        internal long DataBytes;
        private sealed record Entry(SvgNativePaintSource Input, PatternDefinition Pattern, MaskDefinition? Mask, ColorSpaceDefinition? Profile,Entry? Next);
        private sealed record Active(object Input, Active? Parent, int Depth);

        internal (PatternDefinition Pattern, MaskDefinition? Mask) Paint(SvgNativePaintSource source)
        {
            for (var item = entries; item is not null; item = item.Next)
            { work(1); if (ReferenceEquals(item.Input, source)&&ReferenceEquals(item.Profile,ActiveProfile)) return (item.Pattern, item.Mask); }
            Enter(source);
            try
            {
                PatternDefinition pattern; MaskDefinition? mask = null;
                if (source is SvgNativeGradientSource gradient)
                {
                    pattern = Gradient(gradient, false);
                    bool alpha = gradient.RequiresAnalyticRadial;
                    foreach (var stop in gradient.Stops.Span) { work(1); alpha |= stop.Alpha != 1; }
                    if (alpha)
                    {
                        var alphaPattern = Gradient(gradient, true);
                        var bounds = Copy(gradient.Bounds); Bounds(bounds);
                        var group = vectors(bounds, true, add =>
                        {
                            add(new(VectorOperator.FillPattern, 0, 0, default, 0, 0, 0, 0, Pattern: alphaPattern));
                            Rectangle(add, bounds);
                        }).Group;
                        mask = Mask(group, PdfSoftMaskKind.Luminosity);
                    }
                }
                else if (source is SvgNativePatternSource tiling)
                {
                    var bounds = Copy(tiling.Bounds); Bounds(bounds);
                    PatternNumber(tiling.XStep, nameof(source)); PatternNumber(tiling.YStep, nameof(source));
                    if (tiling.XStep == 0 || tiling.YStep == 0) throw new ArgumentOutOfRangeException(nameof(source));
                    var matrix = Matrix(tiling.Matrix);
                    var carrier = compile(tiling.Commands, bounds, false, false).Group;
                    pattern = NewPattern(); pattern.Bounds = bounds; pattern.Matrix = matrix;
                    pattern.PaintType = PdfTilingPaintType.Colored; pattern.TilingType = PdfTilingType.ConstantSpacing;
                    pattern.XStep = tiling.XStep; pattern.YStep = tiling.YStep;
                    pattern.Content = carrier.Content; pattern.UsesTransparency = true;
                    pattern.Fonts=carrier.Fonts;
                    pattern.Images=carrier.Images;
                    if(ActiveProfile is { } tileProfile){reserve(256);pattern.DefaultColors=new(ActiveGrayProfile,tileProfile,null);}
                    pattern.DecodedBytes = carrier.Content!.Bytes;
                    RequireCapacity(owner.options.MaxPatternDataBytes - owner.patternDataBytes - owner.copiedPatternDataBytes,
                        checked(DataBytes + pattern.DecodedBytes), "MaxPatternDataBytes", operation.Name);
                    DataBytes = checked(DataBytes + pattern.DecodedBytes);
                    pattern.DependencyDepth = 1;
                }
                else throw new ArgumentOutOfRangeException(nameof(source));
                reserve(128); cacheStorage += 128; entries = new(source, pattern, mask,ActiveProfile, entries);
                return (pattern, mask);
            }
            finally { active = active!.Parent; operation.Release(96); }
        }

        internal MaskDefinition SourceMask(SvgNativeMaskSource source)
        {
            Enter(source);var prior=ActiveProfile;var priorGray=ActiveGrayProfile;
            try
            {
                if(source.SvgLuminance){ActiveProfile=MaskColor(source.LinearRgb);ActiveGrayProfile=MaskColor(source.LinearRgb,true);}
                var bounds = Copy(source.Bounds); Bounds(bounds);
                var group = compile(source.Commands, bounds, false, true).Group;
                return Mask(group, source.Luminosity ? PdfSoftMaskKind.Luminosity : PdfSoftMaskKind.Alpha);
            }
            finally {ActiveProfile=prior;ActiveGrayProfile=priorGray;active = active!.Parent; operation.Release(96); }
        }

        private ColorSpaceDefinition MaskColor(bool linear,bool gray=false)
        {
            var existing=gray?(linear?linearGrayMask:srgbGrayMask):linear?linearMask:srgbMask;if(existing is not null)return existing;
            work(32);RequireCapacity(owner.options.MaxIccProfiles,(long)owner.iccProfileCount+owner.copiedIccProfileCount+IccProfiles+1,"MaxIccProfiles",operation.Name);
            int devices=System.Numerics.BitOperations.PopCount((uint)(owner.colorDeviceMask|owner.copiedColorDeviceMask|3));
            RequireCapacity(owner.options.MaxColorSpaces,(long)owner.nonDeviceColorSpaceCount+owner.copiedColorSpaceCount+devices+ColorSpaces+1,"MaxColorSpaces",operation.Name);
            int components=gray?1:3;RequireCapacity(owner.options.MaxColorComponents,components,"MaxColorComponents",operation.Name);
            RequireCapacity(owner.options.MaxColorSpaceDepth,3,"MaxColorSpaceDepth",operation.Name);
            var encoded=owner.SvgMaskIccBytes(linear,work,reserve,gray);var bytes=encoded.Bytes;
            MaximumMaskCoefficientError=Math.Max(MaximumMaskCoefficientError,encoded.MaximumCoefficientError);
            MaximumMaskTransferParameterError=Math.Max(MaximumMaskTransferParameterError,encoded.MaximumTransferParameterError);
            RequireCapacity(owner.options.MaxColorDataBytes-owner.colorDataBytes-owner.copiedColorDataBytes,ColorBytes+bytes.Length,"MaxColorDataBytes",operation.Name);
            reserve(2048);
            var limits=new IccProfileLimits{MaxIccProfileBytes=owner.options.MaxIccProfileBytes,MaxIccTags=owner.options.MaxIccTags,
                MaxIccCurveSamples=owner.options.MaxIccCurveSamples,MaxIccTableEntries=owner.options.MaxIccTableEntries,MaxColorSpaceDepth=owner.options.MaxColorSpaceDepth};
            var budget=new IccProfileBudget(limits,work,operation.Check,n=>{if(n>=0)reserve(n);else operation.Release(-n);},operation.Name);
            var facts=IccProfileData.Validate(bytes,budget);
            if(facts.Components!=components||!facts.SourceCapability||!gray&&!facts.DestinationCapability)throw new ArgumentException("Generated SVG mask profile lacks required source/destination transforms.");
            var profile=new IccProfileDefinition{Id=owner.iccProfileCount+ ++IccProfiles,Components=components,Bytes=bytes,Length=bytes.Length,
                SourceCapability=facts.SourceCapability,DestinationCapability=facts.DestinationCapability,Printer=false};
            profile.Handle=new PdfIccProfile(owner,profile);
            var color=new ColorSpaceDefinition{Id=owner.colorSpaceCount+ ++ColorSpaces,Components=components,Kind=ColorSpaceKind.IccBased,Profile=profile,Depth=2};
            color.Handle=new PdfColorSpace(owner,color);
            if(lastIcc is null)firstIcc=profile;else lastIcc.Next=profile;lastIcc=profile;
            if(lastColor is null)firstColor=color;else lastColor.Next=color;lastColor=color;ColorBytes+=bytes.Length;
            if(gray){if(linear)linearGrayMask=color;else srgbGrayMask=color;}
            else{if(linear)linearMask=color;else srgbMask=color;}return color;
        }

        private void Enter(object source)
        {
            int depth = 1;
            for (var frame = active; frame is not null; frame = frame.Parent)
            {
                work(1); if (ReferenceEquals(frame.Input, source)) throw new ArgumentException("SVG resource cycle.", nameof(source));
                depth++;
            }
            RequireCapacity(Math.Min(64, owner.options.MaxPatternDepth), depth, "MaxPatternDepth", operation.Name);
            reserve(96); active = new(source, active, depth);
        }

        private PatternDefinition Gradient(SvgNativeGradientSource input, bool alpha)
        {
            int components = alpha ? 1 : 3;
            DeviceMask |= owner.AdmitAuthoredDeviceColor(components, operation.Name);
            var coordinates = Copy(input.Coordinates);
            if (coordinates.Length != (input.Radial ? 6 : 4)) throw new ArgumentException("SVG gradient coordinates.");
            if (input.DomainStart >= input.DomainEnd) throw new ArgumentException("SVG gradient domain.");
            PatternNumber(input.DomainStart, nameof(input)); PatternNumber(input.DomainEnd, nameof(input));
            var matrix = Matrix(alpha ? input.LocalMatrix : input.Matrix);
            var bounds = Copy(input.Bounds); Bounds(bounds);
            decimal[] domain;
            if (input.RequiresAnalyticRadial)
            {
                if (!input.Radial) throw new ArgumentException("Analytic SVG radial gradient required.");
                domain = AnalyticDomain(input.LocalMatrix, bounds);
            }
            else
            {
                reserve(96); domain = [input.DomainStart, input.DomainEnd];
                if (input.Radial && (coordinates[2] < 0 || coordinates[5] <= 0)) throw new ArgumentOutOfRangeException(nameof(input));
            }
            RequireCapacity(owner.options.MaxFunctions, (long)owner.patternFunctionCount + owner.copiedFunctionCount + Functions + 1, "MaxFunctions", operation.Name);
            RequireCapacity(owner.options.MaxShadings, (long)owner.patternShadingCount + owner.copiedShadingCount + Shadings + 1, "MaxShadings", operation.Name);
            reserve(1536);
            var bytes = owner.SvgGradientProgram(input, alpha, work, reserve);
            RequireCapacity(owner.options.MaxPatternDataBytes - owner.patternDataBytes - owner.copiedPatternDataBytes,
                checked(DataBytes + bytes.Length), "MaxPatternDataBytes", operation.Name);
            RequireCapacity(owner.options.MaxContentBytesPerStream, bytes.Length, "MaxContentBytesPerStream", operation.Name);
            DataBytes = checked(DataBytes + bytes.Length);
            reserve(64L + 32L * components); var range = new decimal[2 * components];
            for (int i = 0; i < components; i++) { work(1); range[2 * i + 1] = 1; }
            var function = new FunctionDefinition { Id = owner.patternFunctionCount + ++Functions, Type = 4,
                Domain = domain, Range = range, Payload = bytes, Depth = 1,
                Shape = new(input.RequiresAnalyticRadial ? 2 : 1, components, (double)domain[0], (double)domain[1],
                    input.RequiresAnalyticRadial ? (double)domain[2] : 0, input.RequiresAnalyticRadial ? (double)domain[3] : 0) };
            if (lastFunction is null) firstFunction = function; else lastFunction.Next = function; lastFunction = function;
            // BBox is gradient-space; the pattern matrix supplies the actual
            // current Form CTM. A user-space BBox here would clip twice.
            var shadingBounds = AnalyticDomain(input.LocalMatrix, bounds);
            reserve(128); decimal[] box = [shadingBounds[0], shadingBounds[2], shadingBounds[1], shadingBounds[3]];
            var shading = new ShadingDefinition { Id = owner.patternShadingCount + ++Shadings,
                Type = input.RequiresAnalyticRadial ? 1 : input.Radial ? 3 : 2,
                Space = alpha ? PdfPatternColorSpace.DeviceGray : PdfPatternColorSpace.DeviceRgb,
                ColorSpaceHandle=alpha?null:ActiveProfile,
                Bounds = box, Background = [], Coordinates = coordinates, Domain = domain,
                Matrix = input.RequiresAnalyticRadial ? Identity() : [], Decode = [], Function = function,
                ExtendStart = input.Spread == SvgNativeSpread.Pad, ExtendEnd = input.Spread == SvgNativeSpread.Pad, Depth = 2 };
            if (lastShading is null) firstShading = shading; else lastShading.Next = shading; lastShading = shading;
            var pattern = NewPattern(); pattern.Shading = shading; pattern.Matrix = matrix; pattern.DependencyDepth = 3;
            RequireCapacity(owner.options.MaxPatternDepth, 3, "MaxPatternDepth", operation.Name);
            return pattern;
        }

        private PatternDefinition NewPattern()
        {
            RequireCapacity(owner.options.MaxPatterns, (long)owner.patternCount + owner.copiedPatternCount + Patterns + 1, "MaxPatterns", operation.Name);
            reserve(1024); work(8);
            var pattern = new PatternDefinition { Id = owner.patternCount + ++Patterns };
            reserve(256); pattern.Handle = new PdfPattern(owner, pattern);
            if (lastPattern is null) firstPattern = pattern; else lastPattern.Next = pattern; lastPattern = pattern;
            return pattern;
        }

        private MaskDefinition Mask(GroupRecording group, PdfSoftMaskKind kind)
        {
            RequireCapacity(owner.options.MaxSoftMasks, (long)owner.softMaskCount + owner.copiedSoftMasks + Masks + 1, "MaxSoftMasks", operation.Name);
            reserve(512); work(8); var mask = new MaskDefinition { Group = group, Kind = kind };
            if (lastMask is null) firstMask = mask; else lastMask.Next = mask; lastMask = mask; Masks++;
            return mask;
        }

        private decimal[] Copy(ReadOnlyMemory<decimal> source)
        {
            reserve(ImportArrayStorage(source.Length, sizeof(decimal))); var result = new decimal[source.Length];
            for (int i = 0; i < result.Length; i++) { work(1); PatternNumber(source.Span[i], nameof(source)); result[i] = source.Span[i]; }
            return result;
        }
        private decimal[] Matrix(ReadOnlyMemory<decimal> source)
        {
            var result = Copy(source);
            if (result.Length != 6) throw new ArgumentException("SVG paint matrix.");
            var determinant = checked(result[0] * result[3] - result[1] * result[2]);
            if (determinant == 0) throw new ArgumentException("Singular SVG paint matrix.");
            return result;
        }
        private static void Bounds(decimal[] bounds)
        { if (bounds.Length != 4 || bounds[0] >= bounds[2] || bounds[1] >= bounds[3]) throw new ArgumentException("SVG paint bounds."); }
        private decimal[] Identity() { reserve(160); return [1, 0, 0, 1, 0, 0]; }
        private decimal[] AnalyticDomain(ReadOnlyMemory<decimal> source, decimal[] bounds)
        {
            var m = source.Span; if (m.Length != 6) throw new ArgumentException("SVG paint matrix.");
            decimal determinant = checked(m[0] * m[3] - m[1] * m[2]);
            if (determinant == 0) throw new ArgumentException("Singular SVG paint matrix.");
            decimal lowX = decimal.MaxValue, highX = decimal.MinValue, lowY = decimal.MaxValue, highY = decimal.MinValue;
            for (int i = 0; i < 4; i++)
            {
                work(32); decimal x = bounds[(i & 1) == 0 ? 0 : 2] - m[4], y = bounds[(i & 2) == 0 ? 1 : 3] - m[5];
                decimal gx = checked((m[3] * x - m[2] * y) / determinant), gy = checked((m[0] * y - m[1] * x) / determinant);
                lowX = Math.Min(lowX, gx); highX = Math.Max(highX, gx); lowY = Math.Min(lowY, gy); highY = Math.Max(highY, gy);
            }
            // Six-decimal outward rounding preserves the entire paint region.
            lowX = decimal.Floor(lowX * 1000000) / 1000000; highX = decimal.Ceiling(highX * 1000000) / 1000000;
            lowY = decimal.Floor(lowY * 1000000) / 1000000; highY = decimal.Ceiling(highY * 1000000) / 1000000;
            PatternNumber(lowX, nameof(source)); PatternNumber(highX, nameof(source)); PatternNumber(lowY, nameof(source)); PatternNumber(highY, nameof(source));
            reserve(128); return [lowX, highX, lowY, highY];
        }

        private static void Rectangle(Action<VectorCommand> add, decimal[] bounds)
        {
            add(new(VectorOperator.Move, bounds[0], bounds[1], default, 0, 0, 0, 0));
            add(new(VectorOperator.Line, bounds[2], bounds[1], default, 0, 0, 0, 0));
            add(new(VectorOperator.Line, bounds[2], bounds[3], default, 0, 0, 0, 0));
            add(new(VectorOperator.Line, bounds[0], bounds[3], default, 0, 0, 0, 0));
            add(new(VectorOperator.Close, 0, 0, default, 0, 0, 0, 0));
            add(new(VectorOperator.Fill, 0, 0, PdfFillRule.Nonzero, 0, 0, 0, 0));
        }

        internal void DropSourceCache()
        {
            entries = null;
            operation.Release(cacheStorage); cacheStorage = 0;
        }

        internal void Publish()
        {
            if (lastPattern is not null) { lastPattern.Next = owner.patterns; owner.patterns = firstPattern; }
            if (lastShading is not null) { lastShading.Next = owner.patternShadings; owner.patternShadings = firstShading; }
            if (lastFunction is not null) { lastFunction.Next = owner.patternFunctions; owner.patternFunctions = firstFunction; }
            if (lastMask is not null) { lastMask.Next = owner.softMasks; owner.softMasks = firstMask; }
            owner.patternCount += Patterns; owner.patternShadingCount += Shadings; owner.patternFunctionCount += Functions;
            owner.softMaskCount += Masks; owner.patternDataBytes += DataBytes;
            if(lastColor is not null){lastColor.Next=owner.colorSpaces;owner.colorSpaces=firstColor;owner.colorSpaceCount+=ColorSpaces;owner.nonDeviceColorSpaceCount+=ColorSpaces;}
            if(lastIcc is not null){lastIcc.Next=owner.iccProfiles;owner.iccProfiles=firstIcc;owner.iccProfileCount+=IccProfiles;owner.colorDataBytes+=ColorBytes;}
            entries = null; active = null;
        }
    }
}
