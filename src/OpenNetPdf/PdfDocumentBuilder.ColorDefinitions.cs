namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private enum ColorSpaceKind { Gray, Rgb, Cmyk, CalGray, CalRgb, Lab, IccBased, Indexed, Separation, DeviceN }
    private sealed class ColorSpaceDefinition
    {
        internal required int Id, Components;
        internal required ColorSpaceKind Kind;
        internal int Depth = 1;
        internal decimal[] WhitePoint = [], BlackPoint = [], Gamma = [], Matrix = [], Range = [];
        internal byte[] Lookup = [];
        internal byte[][] Colorants = [];
        internal FunctionDefinition? Tint;
        internal DeviceNAttributesDefinition? Attributes;
        internal int HighestIndex;
        internal IccProfileDefinition? Profile;
        internal ColorSpaceDefinition? Alternate, Next;
        internal ColorSpaceDefinition? IccStreamOwner;
        internal PdfColorSpace? Handle;
        internal int Object;
        internal int IccStreamObject;
        internal bool Used;
        internal long ObjectBytes;
        internal long IccEncodedBytes, IccObjectBytes;
        internal uint IccEncodedTrailer;
    }
    private sealed class IccProfileDefinition
    {
        internal required int Id, Components;
        internal required byte[] Bytes;
        internal required int Length;
        internal bool SourceCapability, DestinationCapability, Printer;
        internal IccProfileDefinition? Next;
        internal PdfIccProfile? Handle;
        internal bool Used;
        internal int Object;
        internal ColorSpaceDefinition? IntentStream;
        internal bool OutputIntentUsed;
    }
    private ColorSpaceDefinition? colorSpaces;
    private IccProfileDefinition? iccProfiles;
    private int colorSpaceCount, iccProfileCount;
    private int nonDeviceColorSpaceCount, colorDeviceMask, copiedColorDeviceMask;
    private long colorDataBytes;
    private int copiedColorSpaceCount, copiedIccProfileCount;
    private long copiedColorDataBytes;

    internal int ColorSpaceComponentCount(object identity)
    { ThrowIfDisposed(); return ((ColorSpaceDefinition)identity).Components; }
    internal int IccProfileComponentCount(object identity)
    { ThrowIfDisposed(); return ((IccProfileDefinition)identity).Components; }

    public PdfColorSpace GetDeviceColorSpace(PdfDeviceColorSpace space, CancellationToken cancellationToken = default)
    {
        using var op = PatternOperation.Begin(this, nameof(GetDeviceColorSpace), cancellationToken, AuthorizationAccess.General);
        if (space is < PdfDeviceColorSpace.Gray or > PdfDeviceColorSpace.Cmyk) throw new ArgumentOutOfRangeException(nameof(space));
        var kind = (ColorSpaceKind)space;
        for (var current = colorSpaces; current is not null; current = current.Next)
        { op.Charge(1); if (current.Kind == kind) return current.Handle!; }
        var components = space == PdfDeviceColorSpace.Gray ? 1 : space == PdfDeviceColorSpace.Rgb ? 3 : 4;
        var bit = 1 << (int)space;
        AdmitColorDefinition(components, op, bit);
        op.Reserve(512); op.Charge(2);
        ColorSpaceDefinition? definition = new() { Id = colorSpaceCount + 1, Components = components, Kind = kind };
        PdfColorSpace? handle = new(this, definition); definition.Handle = handle;
        try
        { op.Commit(); definition.Next = colorSpaces; colorSpaces = definition; colorSpaceCount++; colorDeviceMask |= bit; return handle; }
        catch { definition.Handle = null; definition = null; handle = null; throw; }
    }

    private void AdmitColorDefinition(int components, PatternOperation op, int deviceMask = 0)
    {
        var devices = System.Numerics.BitOperations.PopCount((uint)(colorDeviceMask | copiedColorDeviceMask | deviceMask));
        RequireCapacity(options.MaxColorSpaces, nonDeviceColorSpaceCount + (long)copiedColorSpaceCount + devices + (deviceMask == 0 ? 1 : 0), "MaxColorSpaces", op.Name);
        RequireCapacity(options.MaxColorComponents, components, "MaxColorComponents", op.Name);
    }

    private int AdmitAuthoredDeviceColor(int components, string operation)
    {
        var bit = components == 1 ? 1 : components == 3 ? 2 : 4;
        RequireCapacity(options.MaxColorComponents, components, "MaxColorComponents", operation);
        var devices = System.Numerics.BitOperations.PopCount((uint)(colorDeviceMask | copiedColorDeviceMask | bit));
        RequireCapacity(options.MaxColorSpaces, nonDeviceColorSpaceCount + (long)copiedColorSpaceCount + devices, "MaxColorSpaces", operation);
        return bit;
    }

    private ColorSpaceDefinition RequireColorSpace(PdfColorSpace space)
    {
        ArgumentNullException.ThrowIfNull(space);
        if (!ReferenceEquals(space.Owner, this) || space.Identity is not ColorSpaceDefinition definition)
            throw new ArgumentException("Color space belongs to a different builder.", nameof(space));
        return definition;
    }

    private void ReleaseColorResources()
    {
        for (var item = colorSpaces; item is not null;)
        {
            var next = item.Next; item.Next = item.Alternate = item.IccStreamOwner = null;
            item.WhitePoint = item.BlackPoint = item.Gamma = item.Matrix = item.Range = [];
            item.Lookup = [];
            item.Colorants = []; item.Tint = null;
            if (item.Attributes is { } attributes) DropDeviceNAttributes(attributes);
            item.Attributes = null;
            item.Profile = null; item.Handle = null; item = next;
        }
        for (var item = iccProfiles; item is not null;)
        { var next = item.Next; item.Next = null; item.Bytes = []; item.Handle = null; item = next; }
        colorSpaces = null; iccProfiles = null;
        colorSpaceCount = nonDeviceColorSpaceCount = iccProfileCount = copiedColorSpaceCount = copiedIccProfileCount = 0;
        colorDeviceMask = copiedColorDeviceMask = 0; colorDataBytes = copiedColorDataBytes = 0;
    }
}
