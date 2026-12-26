namespace OpenNetPdf;

internal sealed partial class Jbig2Decoder
{
    private int inspectionWidth,inspectionHeight;

    // Structural acquisition for an invisible image. Reuse the exact embedded
    // segment headers/reference graph; never instantiate or decode a bitmap.
    // Entropy/sample validation remains with DecodeSegments on visible use.
    private void InspectSegments()
    {
        for(int ordinal=0;ordinal<count;ordinal++)
        {
            budget.Work(1);var segment=segments[order[ordinal]]!;int depth=1;
            for(int i=0;i<segment.ReferenceIds.Length;i++)
            {
                budget.Work(1);int position=Find(segment.ReferenceIds[i],ordinal);
                if(position<0)throw budget.Malformed(segment.Origin);
                var referred=segments[position]!;
                if(!referred.Retained||(referred.Page!=0&&referred.Page!=segment.Page))throw budget.Malformed(segment.Origin);
                if(referred.DeferredNonRetain&&segment.Type!=62)throw budget.Malformed(segment.Origin);
                bool previous=false;
                for(int j=0;j<i;j++)
                {
                    budget.Work(1);if(segment.References[j]!=position)continue;
                    if(RetainBit(segment,j+1)!=RetainBit(segment,i+1))throw budget.Malformed(segment.Origin);previous=true;
                }
                segment.References[i]=position;depth=Math.Max(depth,referred.Depth+1);
                if(!previous&&segment.Type!=62&&IsIntermediate(referred.Type)&&++referred.RegionReferences>1)throw budget.Malformed(segment.Origin);
            }
            if(depth>budget.Limits.MaxImageCodecDepth)throw budget.Limit("MaxImageCodecDepth",segment.Origin);
            segment.Depth=depth;ValidateReferences(segment);
            if(segment.Page==1&&!pageSeen&&segment.Type!=48)throw budget.Malformed(segment.Origin);
            var reader=new DataReader(segment.Data,budget,segment.DataOrigin);
            if(segment.Type==48)
            {
                if(pageSeen||reader.Remaining!=19)throw budget.Malformed(reader.At);
                uint width=reader.U32(),height=reader.U32();reader.U32();reader.U32();
                pageFlags=reader.Byte();int striping=reader.U16();
                if(height==uint.MaxValue)throw budget.Unsupported(reader.At);
                if((pageFlags&128)!=0||width==0||height==0)throw budget.Malformed(reader.At);
                if(width>budget.Limits.MaxImageDimension||height>budget.Limits.MaxImageDimension)throw budget.Limit("MaxImageDimension",reader.At);
                long area=checked((long)width*height);
                if(area>budget.Limits.MaxImagePixels)throw budget.Limit("MaxImagePixels",reader.At);
                if(area>budget.Limits.MaxImageDecodedBytes)throw budget.Limit("MaxImageDecodedBytes",reader.At);
                if(width>budget.Limits.MaxImageRowBytes)throw budget.Limit("MaxImageRowBytes",reader.At);
                if(area>Array.MaxLength)throw budget.Limit("MaxImageCodecScratchBytes",reader.At);
                inspectionWidth=(int)width;inspectionHeight=(int)height;
                striped=(striping&32768)!=0;maximumStripeSize=striping&32767;pageSeen=true;
            }
            else if(segment.Type==50)EndStripe(reader);
            else if(segment.Type==52)Profiles(reader);
            else if(segment.Type==62)throw budget.Unsupported(segment.Origin);
            else if(IsRegion(segment.Type))
            {
                uint width=reader.U32(),height=reader.U32();reader.U32();reader.U32();int flags=reader.Byte();
                if((flags&248)!=0||(flags&7)>4)throw budget.Malformed(reader.At);
                if(width>budget.Limits.MaxImageDimension||height>budget.Limits.MaxImageDimension)throw budget.Limit("MaxImageDimension",reader.At);
                if((long)width*height>budget.Limits.MaxImagePixels)throw budget.Limit("MaxImagePixels",reader.At);
                if(IsIntermediate(segment.Type)&&(pageFlags&32)==0)throw budget.Malformed(reader.At);
                bool refinement=segment.Type is 40 or 42 or 43;
                if(!refinement&&(pageFlags&64)==0&&(flags&7)!=((pageFlags>>3)&3))throw budget.Malformed(reader.At);
                if(refinement&&(pageFlags&2)==0)throw budget.Malformed(reader.At);
            }
            segment.Retained=RetainBit(segment,0);
            for(int i=0;i<segment.References.Length;i++)
            {budget.Work(1);segments[segment.References[i]]!.Retained=RetainBit(segment,i+1);}
        }
    }
}
