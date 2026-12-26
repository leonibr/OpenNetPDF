namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Preparation owns no public registration. Successful private planes are
    // retained by the SVG importer budget; the temporary Core operation rolls
    // back its accounting without clearing those still-live private planes.
    internal SvgNativeImageSource SvgPrepareImage(byte[] bytes, string mediaType, long maxPixels,
        long maxDecodedBytes, Action<long> work, Action<long> reserve, Action<long> release,
        Action check, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(bytes); ArgumentNullException.ThrowIfNull(mediaType);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxPixels);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDecodedBytes);
        ArgumentNullException.ThrowIfNull(work); ArgumentNullException.ThrowIfNull(reserve);
        ArgumentNullException.ThrowIfNull(release); ArgumentNullException.ThrowIfNull(check);
        using var operation = PatternOperation.Begin(this, "ImportSvgImage", token, AuthorizationAccess.General);
        long optionalStorage = 0; bool delivered = false;
        byte[]? encoded = null; PngStructure? planes = null; PdfImage? image = null;
        try
        {
            Work(32); RequireCapacity(options.MaxImageEncodedBytes, bytes.Length, "MaxImageEncodedBytes", operation.Name);
            if (mediaType is not ("image/png" or "image/jpeg"))
                throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-014");
            Reserve(4096); Reserve(ArrayStorage(bytes.Length)); Work(2L * bytes.Length);
            encoded = new byte[bytes.Length];
            for (int at = 0; at < bytes.Length; at += 1024)
            { int count = Math.Min(1024, bytes.Length - at); Work(count); bytes.AsSpan(at, count).CopyTo(encoded.AsSpan(at, count)); }
            long pixels = Math.Min(options.MaxImagePixels, maxPixels);
            long decoded = Math.Min(options.MaxImageDecodedBytes, maxDecodedBytes);
            if (mediaType == "image/png")
            {
                // The existing PNG grammar and pinned managed inflater profile
                // stay authoritative. CPU reads here use only the owned snapshot.
                var png = new PdfPngOptions { MaxInputBytes = options.MaxImageEncodedBytes,
                    MaxDimension = options.MaxImageDimension, MaxPixels = pixels,
                    MaxDecodedBytes = decoded, MaxInflatedBytes = 83886080 };
                planes = PngStructure.Read(encoded, encoded.Length, png, Work, Reserve, Release,
                    Produced, operation.Name, asynchronous: false, rowByteCeiling: options.MaxImageRowBytes);
                RequireCapacity(options.MaxImageRowBytes,
                    (long)planes.Width * (planes.Components + (planes.HasAlpha ? 1 : 0)), "MaxImageRowBytes", operation.Name);
                Reserve(ImageStorage + 64); Work(planes.Color.Length + (long)planes.Alpha.Length + 1);
                image = new PdfImage(this, planes.Width, planes.Height, planes.Components,
                    planes.Color, planes.HasAlpha ? planes.Alpha : null);
                planes.Color = []; planes.Alpha = [];
                int length = encoded.Length; Array.Clear(encoded); encoded = null; Release(ArrayStorage(length));
            }
            else
            {
                Reserve(256);
                var requested = new PdfJpegOptions { MaxInputBytes = options.MaxImageEncodedBytes,
                    MaxDimension = options.MaxImageDimension, MaxPixels = pixels, MaxMarkers = options.MaxImageMarkers };
                var header = ReadOwnedJpeg(encoded, requested, Work, Check, CodecStorage, operation.Name, decoded);
                RequireCapacity(options.MaxImageRowBytes, (long)header.Width * header.Components, "MaxImageRowBytes", operation.Name);
                Reserve(ImageStorage + 64); Work(1);
                image = new PdfImage(this, encoded, encoded.Length, header); encoded = null;
                Release(256);
            }
            long retained = ImageStorage + 64 + ArrayStorage(image.Length)
                + (image.HasAlpha ? ArrayStorage(image.Alpha.Length) : 0);
            Check(); Work(1); var result = new SvgNativeImageSource(image);
            // Decoder scratch and preparation owners are gone. Core's remaining
            // reservation is temporary; the SVG budget owns the returned result.
            Release(optionalStorage - retained); delivered = true; return result;
        }
        finally
        {
            if (encoded is not null) { Array.Clear(encoded); encoded = null; }
            if (planes is not null) { Array.Clear(planes.Color); Array.Clear(planes.Alpha); planes.Color = []; planes.Alpha = []; }
            if (!delivered) image?.Release(); image = null; planes = null;
            if (!delivered && optionalStorage != 0) { release(optionalStorage); optionalStorage = 0; }
        }
        void Check() { check(); operation.Check(); }
        void Work(long amount) { work(amount); operation.Charge(amount); }
        void Reserve(long amount)
        {
            reserve(amount);
            try { operation.Reserve(amount); }
            catch { release(amount); throw; }
            optionalStorage = checked(optionalStorage + amount);
        }
        void Release(long amount) { operation.Release(amount); release(amount); optionalStorage -= amount; }
        void CodecStorage(long delta) { if (delta >= 0) Reserve(delta); else Release(-delta); }
        void Produced(long amount)
        {
            long remaining = options.MaxLifetimeImageDecodedBytes - lifetimeImageDecodedBytes;
            lifetimeImageDecodedBytes += Math.Min(amount, remaining); Check();
            if (amount > remaining) throw new PdfException("ResourceLimitExceeded", operation.Name,
                "MaxLifetimeImageDecodedBytes", "PDF-080");
        }
    }

    private sealed class SvgImageStage(PdfDocumentBuilder owner, PatternOperation operation,
        Action<long> work, Action<long> reserve) : IDisposable
    {
        // ImportSvgNativeResult reserves this temporary stage owner's256 bytes
        // before construction. Publish refunds them; failed outer ops roll back.
        private sealed record Entry(PdfImage Source, ColorSpaceDefinition? Profile,bool Interpolate, ImageUse Use, Entry? Next);
        private Entry? entries;
        private ImageUse? first, last;
        private PdfImage[]? registration;
        private long registrationStorage, cacheStorage;
        private bool published;
        internal int NewObjects { get; private set; }
        internal int NewImages { get; private set; }
        internal int DeviceMask {get;private set;}

        internal VectorCommand Paint(SvgNativeImageSource source, GroupRecording group,
            decimal x, decimal y, decimal width, decimal height)
        {
            work(32); ArgumentNullException.ThrowIfNull(source);
            PatternNumber(x, nameof(x)); PatternNumber(y, nameof(y));
            PatternNumber(width, nameof(width)); PatternNumber(height, nameof(height));
            // The SVG producer already flips the top-down native image once by
            // supplying negative height. Preserve that signed affine placement.
            if (width == 0 || height == 0) throw new ArgumentOutOfRangeException(nameof(width));
            PatternNumber(checked(x + width), nameof(width)); PatternNumber(checked(y + height), nameof(height));
            var original = source.Image;
            if (!ReferenceEquals(original.Owner, owner)) throw new ArgumentException("Image belongs to a different builder.", nameof(source));
            _ = original.Payload;
            if (original.Kind is not (PdfImageKind.Sampled or PdfImageKind.Jpeg) || original.Components is not (1 or 3)
                || original.Precision != 8 || original.HasGlobals || original.EmbeddedAlpha
                || original.ColorSpaceIdentity is not null || original.OptionalContentIdentity is not null || original.Decode.Length != 0)
                throw new ArgumentException("Invalid private SVG image facts.", nameof(source));
            var profile = original.Components == 3 ? group.DefaultColors?.Rgb : group.DefaultColors?.Gray;
            if(profile is null)DeviceMask|=owner.AdmitAuthoredDeviceColor(original.Components,operation.Name);
            if (profile is not null && profile.Components != original.Components)
                throw new ArgumentException("Image and group color component counts differ.", nameof(source));
            ImageUse? use = null; PdfImage? copiedSource = null;
            for (var item = entries; item is not null; item = item.Next)
            {
                work(2); if (!ReferenceEquals(item.Source, original)) continue;
                copiedSource ??= item.Use.Image;
                if (ReferenceEquals(item.Profile, profile)&&item.Interpolate==source.Interpolate) { use = item.Use; break; }
            }
            if (use is null)
            {
                RequireCapacity(owner.options.MaxImages, (long)owner.images.Length + owner.copiedImageCount + NewImages + 1,
                    "MaxImages", operation.Name);
                if ((long)owner.images.Length + NewImages + 1 > Array.MaxLength
                    || (long)owner.usedImageCount + NewImages + 1 > int.MaxValue) throw ContentLimit("MaxImages", operation.Name);
                RequireCapacity(owner.options.MaxIndirectObjects, 2L + owner.pageCount + owner.contentPageCount
                    + owner.usedFontObjectCount + owner.usedImageObjectCount + owner.copiedObjectCount + owner.ScaleObjectCount
                    + NewObjects + original.ObjectCount, "MaxIndirectObjects", operation.Name);
                reserve(ImageStorage + 256 + 128); work(8);
                PdfImage candidate;
                if (copiedSource is not null) candidate = new PdfImage(copiedSource, profile);
                else
                {
                    byte[]? color = null, alpha = null;
                    try
                    {
                        color = Copy(original.Payload);
                        if (original.HasAlpha) alpha = Copy(original.Alpha);
                        candidate = original.Kind == PdfImageKind.Jpeg
                            ? new PdfImage(owner, color, color.Length, new(original.PixelWidth, original.PixelHeight, original.Components, original.ColorTransform))
                            : new PdfImage(owner, original.PixelWidth, original.PixelHeight, original.Components, color, alpha);
                        color = alpha = null; candidate.ColorSpaceIdentity = profile;
                        candidate.Intent = original.Intent;
                    }
                    finally { if (color is not null) Array.Clear(color); if (alpha is not null) Array.Clear(alpha); }
                }
                try
                {
                    candidate.Interpolate=source.Interpolate;
                    use = new ImageUse(candidate, owner.usedImageCount + NewImages + 1);
                    Register(candidate);
                    entries = new(original, profile,source.Interpolate, use, entries); cacheStorage += 128;
                    if (last is null) first = use; else last.Next = use; last = use;
                    NewImages++; NewObjects = checked(NewObjects + candidate.ObjectCount);
                }
                catch { candidate.Release(); throw; }
            }
            bool member = false;
            for (var item = group.Images; item is not null; item = item.Next)
            { work(1); if (ReferenceEquals(item.Use, use)) { member = true; break; } }
            if (!member) { reserve(512); work(1); group.Images = new PageImage(use) { Next = group.Images }; }
            return new(VectorOperator.Image, x, y, default, width, height, 0, 0, Image: use);
        }

        private byte[] Copy(ReadOnlyMemory<byte> source)
        {
            reserve(ArrayStorage(source.Length)); work(2L * source.Length);
            byte[]? copy = new byte[source.Length];
            try
            {
                for (int at = 0; at < source.Length; at += 1024)
                { int n = Math.Min(1024, source.Length - at); work(n); source.Span.Slice(at, n).CopyTo(copy.AsSpan(at, n)); }
                var result = copy; copy = null; return result;
            }
            finally { if (copy is not null) Array.Clear(copy); }
        }
        private void Register(PdfImage image)
        {
            int count = checked(owner.images.Length + NewImages + 1);
            long storage = ArrayStorage(count, IntPtr.Size); reserve(storage); work(3L * count);
            var next = new PdfImage[count];
            (registration ?? owner.images).CopyTo(next, 0); next[^1] = image;
            var previous = registration; long old = registrationStorage;
            registration = next; registrationStorage = storage;
            if (previous is not null) { Array.Clear(previous); operation.Release(old); }
        }
        internal void Publish()
        {
            // All allocations, loops and validation precede the outer commit.
            if (registration is not null)
            {
                long prior = owner.images.Length == 0 ? 0 : ArrayStorage(owner.images.Length, IntPtr.Size);
                owner.images = registration; registration = null; registrationStorage = 0;
                owner.liveStorage -= prior;
            }
            if (first is not null)
            { if (owner.lastUsedImage is null) owner.usedImages = first; else owner.lastUsedImage.Next = first; owner.lastUsedImage = last; }
            owner.usedImageCount += NewImages; owner.usedImageObjectCount += NewObjects;
            first = last = null; entries = null;
            operation.Release(cacheStorage + 256); cacheStorage = 0; published = true;
        }
        public void Dispose()
        {
            if (!published)
            {
                for (var item = first; item is not null; item = item.Next) item.Image.Release();
                if (registration is not null) Array.Clear(registration);
            }
            first = last = null; entries = null; registration = null;
        }
    }
}
