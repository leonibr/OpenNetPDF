using System.Buffers.Binary;

namespace OpenNetPdf;

// Owned input is parsed before decoding. IDAT segments share one finite supplier and inflater.
internal sealed class PngStructure
{
    internal int Width, Height, Components;
    internal byte[] Color = [], Alpha = [];
    internal bool HasAlpha;
    private readonly record struct Segment(int Offset, int Length);

    internal static PngStructure Read(byte[] input, int length, PdfPngOptions options,
        Action<long> charge, Action<long> reserve, Action<long> release, Action<long> decoded, string operation, bool asynchronous,
        int? rowByteCeiling = null)
    {
        PdfException Malformed(long at) => new("MalformedInput", operation, featureId: "PDF-014", sourceOffset: at);
        PdfException Unsupported(long at) => new("UnsupportedFeature", operation, featureId: "PDF-014", sourceOffset: at);
        PdfException Limit(string name, long at = 0) => new("ResourceLimitExceeded", operation, name, "PDF-080", at);
        long Storage(int n, int size = 1) => checked((64L + (long)n * size + 7) & ~7L);
        byte[] Allocate(int n) { reserve(Storage(n)); charge(n); return new byte[n]; }
        if (length < 8) throw Malformed(0);
        ReadOnlySpan<byte> signature = [137,80,78,71,13,10,26,10];
        charge(8); if (!input.AsSpan(0,8).SequenceEqual(signature)) throw Malformed(0);
        var slots = Math.Min(options.MaxChunks, Math.Max(1, length / 12));
        reserve(Storage(slots, 8)); charge(slots); var segments = new Segment[slots]; var count = 0;
        byte[]? palette = null, transparency = null;
        reserve(256); var result = new PngStructure();
        var type = -1; var stride = 0; var idat = false; var endedIdat = false; var ended = false;
        var trns = false; var plte = false; var gamma = false; var chroma = false; var srgb = false; var sbit = false;
        var position = 8; var chunks = 0;
        try
        {
            while (position < length)
            {
                charge(1); var origin = position;
                if (++chunks > options.MaxChunks) throw Limit("MaxChunks", origin);
                if (length - position < 12) throw Malformed(position);
                var size = BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(position,4));
                if (size > int.MaxValue || size > length - position - 12L) throw Malformed(position);
                var n = (int)size; var payload = position + 8; var end = payload + n;
                for (var j = position + 4; j < payload; j++)
                { charge(1); if (input[j] is not (>=65 and <=90) and not (>=97 and <=122)) throw Malformed(j); }
                if ((input[position+6] & 32) != 0) throw Malformed(position+6);
                uint crc = uint.MaxValue;
                for (var j = position+4; j < end; j++)
                { charge(9); crc ^= input[j]; for (var bit=0; bit<8; bit++) crc = (crc>>1) ^ ((crc&1)!=0 ? 0xedb88320u : 0); }
                if (~crc != BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(end,4))) throw Malformed(end);
                var name = BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(position+4,4));
                if (type < 0 && name != 0x49484452) throw Malformed(origin);
                if (idat && name != 0x49444154) endedIdat = true;
                switch (name)
                {
                    case 0x49484452: // IHDR
                        if (type >= 0 || n != 13) throw Malformed(origin);
                        var w = BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(payload,4));
                        var h = BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(payload+4,4));
                        if (w is 0 or > int.MaxValue || h is 0 or > int.MaxValue) throw Malformed(payload);
                        if (w > options.MaxDimension || h > options.MaxDimension) throw Limit("MaxDimension", payload);
                        if (w > options.MaxPixels / h) throw Limit("MaxPixels", payload);
                        result.Width=(int)w; result.Height=(int)h; type=input[payload+9];
                        var depth=input[payload+8];
                        var legal = type switch { 0 => depth is 1 or 2 or 4 or 8 or 16, 2 or 4 or 6 => depth is 8 or 16, 3 => depth is 1 or 2 or 4 or 8, _ => false };
                        if (!legal || input[payload+10]!=0 || input[payload+11]!=0 || input[payload+12]>1) throw Malformed(payload+8);
                        if (depth!=8 || input[payload+12]!=0) throw Unsupported(payload+8);
                        stride = type switch { 0 or 3=>1, 2=>3, 4=>2, _=>4 }; result.Components=type is 0 or 4 ? 1 : 3;
                        result.HasAlpha=type is 4 or 6; break;
                    case 0x504c5445: // PLTE
                        if (plte || trns || idat || type is 0 or 4 || n==0 || n>768 || n%3!=0) throw Malformed(origin);
                        palette=Allocate(n); input.AsSpan(payload,n).CopyTo(palette); charge(n); plte=true; break;
                    case 0x74524e53: // tRNS
                        if (trns || idat || type is 4 or 6 || (type==3 && !plte)) throw Malformed(origin);
                        if (type==0 && n!=2 || type==2 && n!=6 || type==3 && n>palette!.Length/3) throw Malformed(origin);
                        if (type is 0 or 2) for(var j=0;j<n;j+=2) { charge(1); if(input[payload+j]!=0) throw Malformed(payload+j); }
                        transparency=Allocate(n); input.AsSpan(payload,n).CopyTo(transparency); charge(n); trns=true; result.HasAlpha=true; break;
                    case 0x49444154: // IDAT
                        if (endedIdat || type==3 && !plte) throw Malformed(origin);
                        if (count==segments.Length) throw Limit("MaxChunks",origin);
                        segments[count++]=new(payload,n); idat=true; break;
                    case 0x49454e44: // IEND
                        if (!idat || n!=0) throw Malformed(origin);
                        ended=true; break;
                    case 0x73524742: // sRGB
                        if(srgb || plte || idat || n!=1 || input[payload]>3) throw Malformed(origin); srgb=true; break;
                    case 0x67414d41: // gAMA
                        if(gamma || plte || idat || n!=4) throw Malformed(origin); gamma=true;
                        var g=BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(payload,4));
                        if(g==0) throw Malformed(payload); if(g!=45455) throw Unsupported(payload); break;
                    case 0x6348524d: // cHRM
                        if(chroma || plte || idat || n!=32) throw Malformed(origin); chroma=true;
                        ReadOnlySpan<uint> expected=[31270,32900,64000,33000,30000,60000,15000,6000];
                        for(var j=0;j<8;j++) { charge(1); var v=BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(payload+4*j,4)); if(v>100000) throw Malformed(payload+4*j); }
                        for(var j=0;j<4;j++) if((ulong)BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(payload+8*j,4))+BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(payload+8*j+4,4))>100000) throw Malformed(payload+8*j);
                        for(var j=0;j<8;j++) if(BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(payload+4*j,4))!=expected[j]) throw Unsupported(payload+4*j); break;
                    case 0x73424954: // sBIT
                        if(sbit || plte || idat || n!=(type==3?3:stride)) throw Malformed(origin); sbit=true;
                        for(var j=0;j<n;j++) { charge(1); if(input[payload+j] is 0 or >8) throw Malformed(payload+j); }
                        for(var j=0;j<n;j++) if(input[payload+j]!=8) throw Unsupported(payload+j); break;
                    case 0x6163544c:
                        if(idat || n!=8 || BinaryPrimitives.ReadUInt32BigEndian(input.AsSpan(payload,4))==0) throw Malformed(origin);
                        throw Unsupported(origin);
                    // acTL is refused immediately; a later standalone APNG frame has no admitted control.
                    case 0x6663544c: case 0x66644154: throw Malformed(origin);
                    case 0x624b4744:
                        if(idat || n!=(type==3?1:type is 0 or 4?2:6) || type==3 && !plte) throw Malformed(origin);
                        if(type==3 && input[payload]>=palette!.Length/3) throw Malformed(payload);
                        if(type!=3) for(var j=0;j<n;j+=2) {charge(1);if(input[payload+j]!=0) throw Malformed(payload+j);}
                        throw Unsupported(origin);
                    case 0x68495354: if(idat || !plte || n!=palette!.Length/3*2) throw Malformed(origin); throw Unsupported(origin);
                    case 0x70485973: if(idat || n!=9 || input[payload+8]>1) throw Malformed(origin); throw Unsupported(origin);
                    case 0x74494d45:
                        if(n!=7 || input[payload+2] is <1 or >12 || input[payload+3] is <1 or >31 || input[payload+4]>23 || input[payload+5]>59 || input[payload+6]>60) throw Malformed(origin);
                        throw Unsupported(origin);
                    case 0x69434350:
                        if(plte || idat) throw Malformed(origin);
                        var profileEnd=Keyword(payload,n); if(profileEnd+2>=end || input[profileEnd+1]!=0) throw Malformed(origin);
                        throw Unsupported(origin);
                    case 0x74455874: Keyword(payload,n); throw Unsupported(origin);
                    case 0x7a545874:
                        var textEnd=Keyword(payload,n);if(textEnd+2>=end || input[textEnd+1]!=0) throw Malformed(origin);throw Unsupported(origin);
                    case 0x69545874:
                        var intlEnd=Keyword(payload,n);if(intlEnd+3>=end || input[intlEnd+1]>1 || input[intlEnd+2]!=0) throw Malformed(origin);
                        var cursor=intlEnd+3;for(var fields=0;fields<2;fields++){while(cursor<end && input[cursor]!=0){charge(1);cursor++;}if(cursor==end)throw Malformed(origin);cursor++;}throw Unsupported(origin);
                    case 0x73504c54:
                        if(idat) throw Malformed(origin);var paletteEnd=Keyword(payload,n);if(paletteEnd+1>=end)throw Malformed(origin);
                        var sampleDepth=input[paletteEnd+1];if(sampleDepth is not 8 and not 16 || (end-paletteEnd-2)%(sampleDepth==8?6:10)!=0 || end==paletteEnd+2)throw Malformed(origin);throw Unsupported(origin);
                    case 0x65584966: if(n<8)throw Malformed(origin);throw Unsupported(origin);
                    default: if((input[position+4]&32)==0) throw Unsupported(origin); break;
                }
                position=end+4;
                if(ended) { if(position!=length) throw Unsupported(position); break; }
            }
            if(!ended) throw Malformed(position);
            var rowLong=checked((long)result.Width*stride); var pixels=checked((long)result.Width*result.Height);
            if(rowByteCeiling is { } maximumRow
                && (rowLong>maximumRow || (long)result.Width*(result.Components+(result.HasAlpha?1:0))>maximumRow))
                throw Limit("MaxImageRowBytes");
            if(1+rowLong>options.MaxInflatedBytes/result.Height) throw Limit("MaxInflatedBytes");
            if(pixels>options.MaxDecodedBytes/(result.Components+(result.HasAlpha?1:0))) throw Limit("MaxDecodedBytes");
            var inflated=checked(result.Height*(1+rowLong)); var colorLength=checked(pixels*result.Components); var alphaLength=result.HasAlpha?pixels:0;
            if(inflated>options.MaxInflatedBytes) throw Limit("MaxInflatedBytes");
            if(colorLength+alphaLength>options.MaxDecodedBytes) throw Limit("MaxDecodedBytes");
            if(rowLong>Array.MaxLength || colorLength>Array.MaxLength || alphaLength>Array.MaxLength) throw Limit("MaxDecodedBytes");
            var rowSize=(int)rowLong; var previous=Allocate(rowSize); var row=Allocate(rowSize); var probe=Allocate(1);
            result.Color=Allocate((int)colorLength); if(result.HasAlpha) result.Alpha=Allocate((int)alphaLength);
            var codecStorage=(asynchronous?65_536:61_440)+512L;
            reserve(codecStorage); // admitted decoder, finite supplier and local codec owner
            try
            {
                using var supplier=new IdatStream(input,segments,count,charge,Malformed);
                if(supplier.Peek(0)<0 || supplier.Peek(1)<0) throw Malformed(supplier.Offset);
                var header=(supplier.Peek(0)<<8)|supplier.Peek(1);
                if((header&0xf00)!=0x800 || (header>>12)>7 || header%31!=0) throw Malformed(supplier.Offset);
                if((header&32)!=0) throw Unsupported(supplier.Offset);
                PortableZlibDecoderStream? codec=new PortableZlibDecoderStream(supplier,leaveOpen:true,checkpoint:()=>charge(0));
                Exception? primary=null;
                try
                {
                    for(var y=0;y<result.Height;y++)
                    {
                        ReadExactly(probe,1); var filter=probe[0]; if(filter>4) throw Malformed(supplier.Offset);
                        ReadExactly(row,rowSize);
                        for(var x=0;x<rowSize;x++)
                        {
                            charge(1); var left=x>=stride?row[x-stride]:0; var up=previous[x]; var ul=x>=stride?previous[x-stride]:0;
                            var prediction=filter switch {0=>0,1=>left,2=>up,3=>(left+up)/2,_=>Paeth(left,up,ul)};
                            row[x]=unchecked((byte)(row[x]+prediction));
                        }
                        for(var x=0;x<result.Width;x++)
                        {
                            charge(1); var src=x*stride; var pixel=y*result.Width+x; var target=pixel*result.Components;
                            byte a=255;
                            if(type==3)
                            {
                                var index=row[src]; if(index>=palette!.Length/3) throw Malformed(supplier.Offset);
                                for(var c=0;c<3;c++) { charge(1); decoded(1); result.Color[target+c]=palette[index*3+c]; }
                                if(trns && index<transparency!.Length) a=transparency[index];
                            }
                            else
                            {
                                for(var c=0;c<result.Components;c++) { charge(1); decoded(1); result.Color[target+c]=row[src+c]; }
                                if(type is 4 or 6) a=row[src+stride-1];
                                else if(trns)
                                {
                                    var matches=true; for(var c=0;c<result.Components;c++) { charge(1); matches &= row[src+c]==transparency![c*2+1]; }
                                    if(matches) a=0;
                                }
                            }
                            if(result.HasAlpha) { decoded(1); result.Alpha[pixel]=a; }
                        }
                        (row,previous)=(previous,row);
                    }
                    charge(1); if(codec.Read(probe,0,1)!=0) throw Malformed(supplier.Offset);
                    if(supplier.Remaining!=0) throw Unsupported(supplier.Offset);
                }
                catch(InvalidDataException) { primary=Malformed(supplier.Offset);throw primary; }
                catch(Exception error) {primary=error;throw;}
                finally
                {
                    supplier.Invalidate();
                    var disposing=codec!;codec=null;
                    try {disposing.Dispose();}
                    catch(Exception) when(primary is not null) {try {primary.Data["PdfLibrary.CleanupFailed"]=true;}catch(Exception){}}
                }
                void ReadExactly(byte[] bytes,int size)
                {
                    for(var at=0;at<size;)
                    {
                        charge(1); var n=codec!.Read(bytes,at,Math.Min(1024,size-at));
                        if(n==0) throw Malformed(supplier.Offset); decoded(n); charge(n); at+=n;
                    }
                }
            }
            finally { release(codecStorage+Storage(rowSize)*2+Storage(1)); }
            return result;
        }
        finally
        {
            release(Storage(slots,8)+256);
            if(palette is not null) release(Storage(palette.Length));
            if(transparency is not null) release(Storage(transparency.Length));
        }
        int Keyword(int start,int quantity)
        {
            var at=start;var stop=start+quantity;
            while(at<stop && input[at]!=0) {charge(1);var b=input[at];if(b<32 || b is >=127 and <=160 || at==start && b==32 || at>start && b==32 && input[at-1]==32)throw Malformed(at);at++;}
            if(at==stop || at==start || at-start>79 || input[at-1]==32)throw Malformed(start);return at;
        }
    }

    private static int Paeth(int a,int b,int c)
    { var p=a+b-c; var pa=Math.Abs(p-a); var pb=Math.Abs(p-b); var pc=Math.Abs(p-c); return pa<=pb && pa<=pc?a:pb<=pc?b:c; }

    private sealed class IdatStream(byte[] input, Segment[] segments, int count, Action<long> charge, Func<long,PdfException> malformed) : Stream
    {
        private int segment, within;
        private bool invalid;
        internal void Invalidate() { invalid=true;input=[];segments=[]; }
        internal long Offset => segment<count?segments[segment].Offset+within:segments[count-1].Offset+segments[count-1].Length;
        internal long Remaining { get { long n=0; for(var i=segment;i<count;i++){charge(1); n+=segments[i].Length-(i==segment?within:0);} return n; } }
        internal int Peek(int skip) { for(var i=segment;i<count;i++) { charge(1); var start=i==segment?within:0; if(skip<segments[i].Length-start) return input[segments[i].Offset+start+skip]; skip-=segments[i].Length-start; } return -1; }
        public override int Read(Span<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(invalid,this);
            if(buffer.Length==0) return 0;
            while(segment<count && within==segments[segment].Length) {charge(1);segment++;within=0;}
            if(segment==count) throw malformed(Offset);
            charge(1); buffer[0]=input[segments[segment].Offset+within++]; return 1;
        }
        public override int Read(byte[] buffer,int offset,int count)=>Read(buffer.AsSpan(offset,count));
        public override bool CanRead=>true; public override bool CanSeek=>false; public override bool CanWrite=>false;
        public override long Length=>throw new NotSupportedException(); public override long Position {get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override void Flush()=>throw new NotSupportedException(); public override long Seek(long o,SeekOrigin s)=>throw new NotSupportedException();
        public override void SetLength(long n)=>throw new NotSupportedException(); public override void Write(byte[] b,int o,int n)=>throw new NotSupportedException();
    }
}
