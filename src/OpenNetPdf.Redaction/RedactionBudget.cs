using System.Diagnostics;

namespace OpenNetPdf;

internal sealed class RedactionBudget(PdfRedactionLimits limits, TimeSpan deadline, bool asynchronous,
    CancellationToken token) : IPdfTextRedactionOperation, IPdfImageRedactionOperation
{
    private readonly long started = Stopwatch.GetTimestamp();
    private long work, storage, decoded, edges;
    private long textUnits,glyphs,fontBytes,imagePixels,imageSamples,imageBytes,paintUnits;
    private int images;
    internal PdfRedactionRegion[] ImageSampleRegions = [];
    internal PdfRedactionRegion[] ImageStencilRegions = [];
    internal PdfRedactionRegion[] ImageCropRegions = [];
    public int ImageRequestCount { get; internal set; }
    public int ImageRemovalRequestCount { get; internal set; }
    public long RemainingImageEncodedBytes=>Limits.MaxImageEncodedBytes-imageBytes;
    public bool ImageSampleReplacementTouches(int page,double a,double b,double c,double d,double e,double f)
        =>Touches(ImageSampleRegions,page,a,b,c,d,e,f);
    public bool ImageStencilErasureTouches(int page,double a,double b,double c,double d,double e,double f)
        =>Touches(ImageStencilRegions,page,a,b,c,d,e,f);
    public bool ImageCropTouches(int page,double a,double b,double c,double d,double e,double f)
        =>Touches(ImageCropRegions,page,a,b,c,d,e,f);
    private bool Touches(PdfRedactionRegion[] regions,int page,double a,double b,double c,double d,double e,double f)
    {
        bool requested=false;
        foreach(var region in regions)
        {Work(1);if(region.PageIndex==page)requested=true;}
        if(!requested)return false;
        var aa=Scalar(a);var bb=Scalar(b);var cc=Scalar(c);var dd=Scalar(d);var ee=Scalar(e);var ff=Scalar(f);
        var determinant=Add(Multiply(aa,dd),Negate(Multiply(bb,cc)));
        if(determinant.Low<=0&&determinant.High>=0)throw Unsupported("I64-image-geometry");
        var x=Add(Add(Multiply(aa,new(0,1)),Multiply(cc,new(0,1))),ee);
        var y=Add(Add(Multiply(bb,new(0,1)),Multiply(dd,new(0,1))),ff);
        foreach(var region in regions)
        {
            Work(1);var box=region.Bounds;
            if(region.PageIndex==page&&x.Low<=box.Right&&box.Left<=x.High&&y.Low<=box.Top&&box.Bottom<=y.High)return true;
        }
        return false;
    }
    public void ImageSampleReplacementBytes(long count)
    {if(count<0||count>Limits.MaxDecodedBytes-decoded)throw Limit("MaxDecodedBytes");Work(count);decoded+=count;}
    public long RemainingFontBytes=>Limits.MaxFontBytes-fontBytes;
    private long storageMaximum = limits.MaxAccountedStorageBytes;
    private Action<long>? sourceWork;
    internal readonly PdfRedactionLimits Limits = limits;
    public string Operation => asynchronous ? "RedactAsync" : "Redact";
    public CancellationToken Token => token;
    public TimeSpan Deadline => deadline;
    public int MaximumPages => Limits.MaxPages;
    public int MaximumObjects => Limits.MaxProgramObjects;
    public int MaximumDepth => Limits.MaxDepth;
    public long MaximumDecodedBytes => Limits.MaxDecodedBytes;
    public long MaximumRewrittenBytes => Limits.MaxRewrittenBytes;
    public long MaximumOutputBytes => Limits.MaxOutputBytes;
    public long MaximumInvocations => Limits.MaxProgramInvocations;
    public long StorageAvailable => storageMaximum - storage;
    public void ConstrainStorage(long maximum)
    { storageMaximum=Math.Min(storageMaximum,maximum); if(storage>storageMaximum)throw Limit("MaxAccountedStorageBytes"); }
    public void SetSourceWork(Action<long>? callback) => sourceWork=callback;
    public void Check()
    {
        token.ThrowIfCancellationRequested();
        if (Stopwatch.GetElapsedTime(started) >= deadline) throw Limit("Deadline");
        sourceWork?.Invoke(0);
    }
    public void Work(long amount)
    {
        if (amount < 0) throw new InvalidOperationException("Invalid redaction work.");
        Check();
        if (amount > Limits.MaxWork - work) throw Limit("MaxWork");
        sourceWork?.Invoke(amount);
        work += amount;
        for (long left = amount; left > 0; left -= Math.Min(1024, left)) Check();
    }
    public void Reserve(long amount)
    {
        Work(1);
        if (amount < 0 || amount > storageMaximum - storage) throw Limit("MaxAccountedStorageBytes");
        storage += amount;
    }
    public void Release(long amount)
    {
        if (amount < 0 || amount > storage) throw new InvalidOperationException("Invalid redaction storage release.");
        storage -= amount;
    }
    public void Decoded(long amount)
    {
        if (amount < 0 || amount > Limits.MaxDecodedBytes - decoded) throw Limit("MaxDecodedBytes");
        Work(amount); decoded += amount;
    }
    public void Edge(long amount)
    {
        if (amount < 0 || amount > Limits.MaxGraphEdges - edges) throw Limit("MaxGraphEdges");
        Work(amount); edges += amount;
    }
    public void TextCodeUnits(long count)
    { if(count<0||count>Limits.MaxTextCodeUnits-textUnits)throw Limit("MaxTextCodeUnits");Work(count);textUnits+=count; }
    public void Glyph()
    { if(glyphs==Limits.MaxGlyphs)throw Limit("MaxGlyphs");Work(1);glyphs++; }
    internal void PaintUnit()
    {if(paintUnits==Limits.MaxPaintUnits)throw Limit("MaxPaintUnits");Work(1);paintUnits++;}
    public void FontBytes(long count)
    { if(count<0||count>Limits.MaxFontBytes-fontBytes)throw Limit("MaxFontBytes");Work(count);fontBytes+=count; }
    public void AdmitImage(int width,int height,int components,int precision,long encodedBytes)
    {
        AdmitImageGrid(width,height,components,precision);ImageEncodedBytes(encodedBytes);
    }
    public void AdmitImageGrid(int width,int height,int components,int precision)
    {
        if(images==Limits.MaxImages)throw Limit("MaxImages");
        if(width<=0||height<=0||width>Limits.MaxImageDimension||height>Limits.MaxImageDimension)throw Limit("MaxImageDimension");
        long pixels=checked((long)width*height);
        if(pixels>Limits.MaxImagePixels-imagePixels)throw Limit("MaxImagePixels");
        if(components<=0||pixels>(Limits.MaxImageSamples-imageSamples)/components)throw Limit("MaxImageSamples");
        long samples=pixels*components;
        if(precision<=0||(long)width*components>(long.MaxValue-7)/precision)throw Limit("MaxImageRowBytes");
        long row=((long)width*components*precision+7)/8;
        if(row>Limits.MaxImageRowBytes)throw Limit("MaxImageRowBytes");
        Work(1);images++;imagePixels+=pixels;imageSamples+=samples;
    }
    public void ImageEncodedBytes(long count)
    {if(count<0||count>Limits.MaxImageEncodedBytes-imageBytes)throw Limit("MaxImageEncodedBytes");Work(1);imageBytes+=count;}
    public PdfException Limit(string name) => new("ResourceLimitExceeded", Operation, name, "PDF-080");
    public PdfException Unsupported(string reason)
    {
        var error = new PdfException("UnsupportedFeature", Operation, featureId: "PDF-053");
        error.Data["PdfLibrary.RedactionReason"] = reason; return error;
    }
    internal byte[] Bytes(int count)
    {
        Work(checked(2L * count)); Reserve(checked(64L + count)); return new byte[count];
    }
    internal void Clear(byte[]? bytes)
    {
        if (bytes is null) return;
        System.Security.Cryptography.CryptographicOperations.ZeroMemory(bytes); Release(64L + bytes.Length);
    }
    private readonly record struct Range(double Low,double High);
    private Range Scalar(double value)
    {if(!double.IsFinite(value))throw Unsupported("I64-image-geometry");return new(value,value);}
    private Range Rounded(double low,double high)
    {low=Math.BitDecrement(low);high=Math.BitIncrement(high);if(!double.IsFinite(low)||!double.IsFinite(high))throw Unsupported("I64-image-geometry");return new(low,high);}
    private Range Add(Range a,Range b)=>Rounded(a.Low+b.Low,a.High+b.High);
    private static Range Negate(Range value)=>new(-value.High,-value.Low);
    private Range Multiply(Range a,Range b)
    {
        double aa=a.Low*b.Low,ab=a.Low*b.High,ba=a.High*b.Low,bb=a.High*b.High;
        return Rounded(Math.Min(Math.Min(aa,ab),Math.Min(ba,bb)),Math.Max(Math.Max(aa,ab),Math.Max(ba,bb)));
    }
}
