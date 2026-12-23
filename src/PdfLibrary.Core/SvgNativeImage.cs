namespace PdfLibrary;

// A privately admitted codec result. It is not registered with the builder until
// the complete SVG candidate publishes; failed imports drop the owned planes.
internal sealed record SvgNativeImageSource(PdfImage Image,bool Interpolate=false);
