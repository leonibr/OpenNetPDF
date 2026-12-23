namespace PdfLibrary;

// Guard-owned, structurally admitted native bit records, not PDF dictionaries.
// Decode endpoints and original record order remain intact for native sampling.
internal sealed record PdfRenderMeshProgram(int Type,int BitsPerCoordinate,int BitsPerComponent,
    int BitsPerFlag,int VerticesPerRow,int Channels,int Records,
    ReadOnlyMemory<double> Decode,ReadOnlyMemory<byte> Payload,PdfRenderSource Source);
