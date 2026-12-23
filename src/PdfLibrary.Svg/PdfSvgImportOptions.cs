namespace PdfLibrary;

public sealed class PdfSvgImportOptions
{
    public bool LeaveOpen {get;init;}=true;
    public decimal? ViewportWidth {get;init;}
    public decimal? ViewportHeight {get;init;}
    public IPdfSvgResourceResolver? ResourceResolver {get;init;}
    public ReadOnlyMemory<PdfSvgFontBinding> FontBindings {get;init;}
    public int MaxInputBytes {get;init;}=4194304;
    public long MaxResourceBytes {get;init;}=16777216;
    public int MaxResourceBytesPerItem {get;init;}=4194304;
    public int MaxXmlCharacters {get;init;}=4194304;
    public int MaxNodes {get;init;}=50000;
    public int MaxDepth {get;init;}=64;
    public int MaxAttributesPerElement {get;init;}=64;
    public int MaxTokenCharacters {get;init;}=4096;
    public int MaxCssBytes {get;init;}=1048576;
    public int MaxCssRules {get;init;}=4096;
    public int MaxSelectorSteps {get;init;}=32;
    public int MaxResources {get;init;}=256;
    public int MaxReferenceDepth {get;init;}=32;
    public int MaxExpandedInstances {get;init;}=100000;
    public int MaxPathSegments {get;init;}=250000;
    public int MaxGradientStops {get;init;}=4096;
    public int MaxTextCodeUnits {get;init;}=262144;
    public int MaxGlyphs {get;init;}=262144;
    public long MaxImagePixels {get;init;}=16777216;
    public long MaxImageDecodedBytes {get;init;}=67108864;
    public int MaxCommands {get;init;}=1000000;
    public long MaxAccountedStorageBytes {get;init;}=134217728;
    public long MaxWork {get;init;}=100000000;
    public TimeSpan Deadline {get;init;}=TimeSpan.FromSeconds(30);

    internal void Validate()
    {
        if(MaxInputBytes is <=0 or >16777216||MaxXmlCharacters is <=0 or >16777216||MaxNodes<=0||MaxDepth is <=0 or >64
            ||MaxAttributesPerElement is <=0 or >256||MaxTokenCharacters is <=0 or >1048576||MaxCommands<=0
            ||MaxPathSegments<=0||MaxResourceBytes<=0||MaxResourceBytesPerItem<=0||MaxCssBytes<=0||MaxCssRules<=0
            ||MaxSelectorSteps<=0||MaxResources<=0||MaxReferenceDepth is <=0 or >64||MaxExpandedInstances<=0||MaxGradientStops<=0
            ||MaxTextCodeUnits<=0||MaxGlyphs<=0||MaxImagePixels<=0||MaxImageDecodedBytes<=0||MaxAccountedStorageBytes<=0
            ||MaxWork<=0||Deadline<=TimeSpan.Zero||Deadline>TimeSpan.FromSeconds(30)
            ||ViewportWidth.HasValue!=ViewportHeight.HasValue||ViewportWidth is <0 or >1000000||ViewportHeight is <0 or >1000000)
            throw new ArgumentOutOfRangeException("options");
    }
}

public sealed record PdfSvgFontBinding(string Family,int Weight,bool Italic,PdfFont Font);
public enum PdfSvgResourceKind { Svg,Image,Stylesheet }
public sealed record PdfSvgResourceRequest(string Reference,string? ReferringResource,PdfSvgResourceKind Kind,long MaxBytes);
public sealed record PdfSvgResource(string Identity,string MediaType,ReadOnlyMemory<byte> Bytes);
public interface IPdfSvgResourceResolver
{
    PdfSvgResource Resolve(PdfSvgResourceRequest request,CancellationToken cancellationToken);
    ValueTask<PdfSvgResource> ResolveAsync(PdfSvgResourceRequest request,CancellationToken cancellationToken);
}

public sealed record PdfSvgImportNotice(string Code,long Count);

public sealed class PdfSvgImportReport
{
    public int SourceElements {get;}
    public int NativeCommands {get;}
    public bool CoordinateRounding {get;}
    /// <summary>Largest observed error per stored scalar, before later matrix multiplication.</summary>
    public double MaximumCoordinateRounding {get;}
    public int ExpandedInstances {get;}
    public bool EmptyViewport {get;}
    /// <summary>PDF point envelope of actual native curves and conservative stroke extents after clipping.</summary>
    public PdfPageBox? PaintBounds {get;}
    public double MaximumMaskCoefficientError {get;}
    public double MaximumMaskTransferParameterError {get;}
    public int ResolvedResources {get;}
    public long ResourceBytes {get;}
    public long DecodedImagePixels {get;}
    public long DecodedImageBytes {get;}
    /// <summary>Coalesced notices from a closed set of profile/resource decisions; at most eight entries, never source bodies.</summary>
    public ReadOnlyMemory<PdfSvgImportNotice> Notices {get;}
    public string Profile => "I50-01–06 native geometry, viewports, units, local/external instancing, CSS/imports, gradients, tiling patterns, markers, vector clipping/masks, explicit-font horizontal shaped text and bounded explicit PNG/JPEG/SVG resources. Text and image codecs retain their delivered Core admission profiles; no implicit host resource access or universal SVG conformance is claimed.";
    internal PdfSvgImportReport(int elements,int commands,double rounding,int expanded,bool empty,PdfPageBox? bounds,double maskCoefficientError=0,double maskTransferError=0,int resources=0,long resourceBytes=0,long imagePixels=0,long imageBytes=0,int fontBindings=0,int metadata=0)
    {SourceElements=elements;NativeCommands=commands;CoordinateRounding=rounding>0;MaximumCoordinateRounding=rounding;
        ExpandedInstances=expanded;EmptyViewport=empty;PaintBounds=bounds;MaximumMaskCoefficientError=maskCoefficientError;MaximumMaskTransferParameterError=maskTransferError;
        ResolvedResources=resources;ResourceBytes=resourceBytes;DecodedImagePixels=imagePixels;DecodedImageBytes=imageBytes;
        int count=1+(fontBindings>0?1:0)+(metadata>0?1:0)+(rounding>0?1:0)+(resources>0?1:0)+(imagePixels>0?1:0)+(maskCoefficientError>0||maskTransferError>0?1:0);
        var notices=new PdfSvgImportNotice[count];int at=0;notices[at++]=new("SelectedStaticSvgProfile",1);
        if(fontBindings>0)notices[at++]=new("ExplicitFontBindings",fontBindings);
        if(metadata>0)notices[at++]=new("NonPaintingMetadata",metadata);
        if(rounding>0)notices[at++]=new("CoordinateRounding",1);
        if(resources>0)notices[at++]=new("ResourceSnapshots",resources);
        if(imagePixels>0)notices[at++]=new("NativeImageCodecProfile",1);
        if(maskCoefficientError>0||maskTransferError>0)notices[at++]=new("MaskProfileQuantization",1);
        Notices=notices;}
}
