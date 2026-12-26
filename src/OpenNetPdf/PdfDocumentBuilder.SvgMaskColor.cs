using System.Buffers.Binary;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Original numeric Y-extraction space. It describes no measured device.
    private (byte[] Bytes,double MaximumCoefficientError,double MaximumTransferParameterError)
        SvgMaskIccBytes(bool linearRgb,Action<long> work,Action<long> reserve,bool gray=false)
    {
        const string description="Original SVG mask Y conversion";
        const string copyright="Original repository numeric data";
        int tagCount=gray?4:10;
        int curveBytes=linearRgb?40:12;
        int backwardBytes=32+36+48+3*curveBytes;
        int length=132+12*tagCount+Aligned(28+description.Length*2)+Aligned(28+copyright.Length*2)
            +20+(gray?curveBytes:3*20+3*curveBytes+backwardBytes);
        // One owned payload plus conservative writer/stack workspace allowance.
        reserve(checked(1024L+length));work(length);
        byte[] bytes=new byte[length];
        int cursor=132+12*tagCount,entry=132;
        double whiteX=Q(.9642),whiteZ=Q(.8249),redY=Q(.2125),greenY=Q(.7154);
        double blueY=1-redY-greenY; // Keep the encoded neutral-white Y exactly1.
        double coefficientError=Math.Max(Math.Abs(whiteX-.9642),Math.Abs(whiteZ-.8249));
        if(!gray)coefficientError=Math.Max(coefficientError,Math.Max(Math.Abs(redY-.2125),Math.Max(Math.Abs(greenY-.7154),Math.Abs(blueY-.0721))));
        double transferError=0;
        double gamma=Q(2.4),a=Q(1/1.055),b=Q(.055/1.055),c=Q(1/12.92),d=Q(.04045);
        I32(0,length);bytes[8]=4;bytes[9]=0x20;
        Signature(12,"scnr");Signature(16,gray?"GRAY":"RGB ");Signature(20,"XYZ ");
        U16(24,2026);U16(26,10);U16(28,19);Signature(36,"acsp");
        I32(64,1);Fixed(68,whiteX);Fixed(72,1);Fixed(76,whiteZ);I32(128,tagCount);
        Localized("desc",description);Localized("cprt",copyright);
        Xyz("wtpt",whiteX,1,whiteZ);
        if(gray){Curve(Tag("kTRC",curveBytes),false);return(bytes,coefficientError,transferError);}
        Xyz("rXYZ",whiteX,redY,0);
        Xyz("gXYZ",0,greenY,0);Xyz("bXYZ",0,blueY,whiteZ);
        Curve(Tag("rTRC",curveBytes),false);Curve(Tag("gTRC",curveBytes),false);Curve(Tag("bTRC",curveBytes),false);
        int backward=Tag("B2A0",backwardBytes);
        Signature(backward,"mBA ");bytes[backward+8]=3;bytes[backward+9]=3;
        I32(backward+12,32);I32(backward+16,68);I32(backward+20,116);
        // B curves → inverse matrix → M encoding curves. No CLUT/A pair.
        for(int i=0;i<3;i++)Identity(backward+32+12*i);
        double scale=65535d/32768;
        Fixed(backward+68,scale/whiteX);Fixed(backward+72,0);Fixed(backward+76,0);
        Fixed(backward+80,-scale*redY/(whiteX*greenY));Fixed(backward+84,scale/greenY);
        Fixed(backward+88,-scale*blueY/(whiteZ*greenY));
        Fixed(backward+92,0);Fixed(backward+96,0);Fixed(backward+100,scale/whiteZ);
        Fixed(backward+104,0);Fixed(backward+108,0);Fixed(backward+112,0);
        for(int i=0;i<3;i++)Curve(backward+116+i*curveBytes,true);
        return (bytes,coefficientError,transferError);

        static int Aligned(int value)=>(value+3)&~3;
        static double Q(double value)=>Math.Round(value*65536,MidpointRounding.AwayFromZero)/65536;
        void I32(int at,int value)=>BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(at,4),value);
        void U16(int at,int value)=>BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(at,2),checked((ushort)value));
        void Fixed(int at,double value)
        {double encoded=Q(value);coefficientError=Math.Max(coefficientError,Math.Abs(encoded-value));I32(at,checked((int)(encoded*65536)));}
        void Parameter(int at,double value)
        {double encoded=Q(value);transferError=Math.Max(transferError,Math.Abs(encoded-value));I32(at,checked((int)(encoded*65536)));}
        void Signature(int at,string value)
        {for(int i=0;i<4;i++)bytes[at+i]=(byte)value[i];}
        int Tag(string name,int size)
        {
            work(size+16);int at=cursor;Signature(entry,name);I32(entry+4,at);I32(entry+8,size);
            entry+=12;cursor+=Aligned(size);return at;
        }
        void Localized(string name,string value)
        {
            int at=Tag(name,28+2*value.Length);Signature(at,"mluc");I32(at+8,1);I32(at+12,12);
            bytes[at+16]=(byte)'e';bytes[at+17]=(byte)'n';bytes[at+18]=(byte)'U';bytes[at+19]=(byte)'S';
            I32(at+20,2*value.Length);I32(at+24,28);
            for(int i=0;i<value.Length;i++)U16(at+28+2*i,value[i]);
        }
        void Xyz(string name,double x,double y,double z)
        {int at=Tag(name,20);Signature(at,"XYZ ");Fixed(at+8,x);Fixed(at+12,y);Fixed(at+16,z);}
        void Identity(int at){Signature(at,"curv");I32(at+8,0);}
        void Curve(int at,bool inverse)
        {
            if(!linearRgb){Identity(at);return;}
            Signature(at,"para");U16(at+8,4);
            if(!inverse)
            {Parameter(at+12,2.4);Parameter(at+16,1/1.055);Parameter(at+20,.055/1.055);Parameter(at+24,1/12.92);Parameter(at+28,.04045);}
            else
            {
                // Inverse of the actual quantized source curve, then represented
                // in ICC fixed16.16. Boundary/parameter quantization is reported.
                Parameter(at+12,1/gamma);Parameter(at+16,Math.Pow(1/a,gamma));Parameter(at+20,0);
                Parameter(at+24,1/c);Parameter(at+28,c*d);Parameter(at+32,-b/a);
            }
            // Unwritten e/f (and inverse f) are the initialized zero values.
        }
    }
}
