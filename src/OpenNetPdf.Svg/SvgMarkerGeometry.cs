namespace OpenNetPdf;

internal static class SvgMarkerGeometry
{
    private struct Segment
    {
        internal int Subpath;
        internal double Start,End;
        internal bool Directed,HasStart,HasEnd;
    }
    private struct Vertex
    {
        internal double X,Y;
        internal int Incoming,Outgoing;
        internal Vertex(double x,double y,int incoming=-1,int outgoing=-1)
        {X=x;Y=y;Incoming=incoming;Outgoing=outgoing;}
    }

    internal static SvgMarkerPlacement[] Find(IReadOnlyList<SvgNativeCommand> geometry,SvgImportBudget budget)
    {
        budget.Check();int capacity=geometry.Count;
        if(capacity==0)return [];
        if(capacity>budget.Options.MaxCommands)throw budget.Limit("MaxCommands");
        long scratch=checked(128L+96L*capacity),resultStorage=0;
        budget.Reserve(scratch);Segment[] segments=[];Vertex[] vertices=[];bool published=false;
        try
        {
            // Includes initialization, bounded passes, tangent math and cleanup.
            budget.Work(checked(96L*capacity));
            segments=new Segment[capacity];vertices=new Vertex[capacity];
            int segmentCount=0,vertexCount=0,subpath=0,initialVertex=-1,firstSegment=-1;
            double x=0,y=0,startX=0,startY=0;
            bool current=false,afterClose=false,explicitStart=false;
            for(int i=0;i<capacity;i++)
            {
                budget.Work(1);var command=geometry[i];
                if(command.Verb==SvgNativeVerb.Move)
                {
                    subpath++;x=startX=(double)command.X;y=startY=(double)command.Y;
                    initialVertex=vertexCount;vertices[vertexCount++]=new(x,y);
                    firstSegment=-1;current=true;afterClose=false;explicitStart=true;continue;
                }
                if(command.Verb is not(SvgNativeVerb.Line or SvgNativeVerb.Cubic or SvgNativeVerb.Close))continue;
                if(!current)throw budget.Malformed("SvgMarkerPath");
                if(afterClose)
                {
                    subpath++;initialVertex=vertexCount-1;firstSegment=-1;
                    startX=x;startY=y;explicitStart=false;afterClose=false;
                    // A segment following Z shares its vertex with that Z.
                    vertices[initialVertex].Outgoing=-1;
                }
                double endX=command.Verb==SvgNativeVerb.Close?startX:
                    command.Verb==SvgNativeVerb.Cubic?(double)command.X3:(double)command.X;
                double endY=command.Verb==SvgNativeVerb.Close?startY:
                    command.Verb==SvgNativeVerb.Cubic?(double)command.Y3:(double)command.Y;
                double startDx=endX-x,startDy=endY-y,endDx=startDx,endDy=startDy;
                if(command.Verb==SvgNativeVerb.Cubic)
                {
                    startDx=(double)command.X-x;startDy=(double)command.Y-y;
                    if(Zero(startDx,startDy)){startDx=(double)command.X2-x;startDy=(double)command.Y2-y;}
                    if(Zero(startDx,startDy)){startDx=endX-x;startDy=endY-y;}
                    endDx=endX-(double)command.X2;endDy=endY-(double)command.Y2;
                    if(Zero(endDx,endDy)){endDx=endX-(double)command.X;endDy=endY-(double)command.Y;}
                    if(Zero(endDx,endDy)){endDx=endX-x;endDy=endY-y;}
                }
                bool directed=!Zero(startDx,startDy);
                var segment=new Segment{Subpath=subpath,Directed=directed,HasStart=directed,HasEnd=directed,
                    Start=directed?Math.Atan2(startDy,startDx):0,End=directed?Math.Atan2(endDy,endDx):0};
                if(firstSegment<0)firstSegment=segmentCount;
                if(vertices[vertexCount-1].Outgoing<0)vertices[vertexCount-1].Outgoing=segmentCount;
                segments[segmentCount]=segment;
                if(command.MarkerVertex||command.Verb==SvgNativeVerb.Close)
                {
                    vertices[vertexCount++]=new(endX,endY,segmentCount);
                    if(command.Verb==SvgNativeVerb.Close)
                    {
                        if(explicitStart)vertices[initialVertex].Incoming=segmentCount;
                        vertices[vertexCount-1].Outgoing=firstSegment;
                    }
                }
                segmentCount++;x=endX;y=endY;
                if(command.Verb==SvgNativeVerb.Close)afterClose=true;
            }

            // SVG F.5 zero-length direction search, in two linear passes.
            int previousSubpath=-1;bool known=false;double angle=0;
            for(int i=0;i<segmentCount;i++)
            {
                budget.Work(1);ref var segment=ref segments[i];
                if(segment.Subpath!=previousSubpath){known=false;previousSubpath=segment.Subpath;}
                if(segment.Directed){angle=segment.End;known=true;}
                else if(known){segment.Start=angle;segment.HasStart=true;}
            }
            previousSubpath=-1;known=false;angle=0;
            for(int i=segmentCount-1;i>=0;i--)
            {
                budget.Work(1);ref var segment=ref segments[i];
                if(segment.Subpath!=previousSubpath){known=false;previousSubpath=segment.Subpath;}
                if(segment.Directed){angle=segment.Start;known=true;}
                else if(known){segment.End=angle;segment.HasEnd=true;}
            }
            for(int i=0;i<segmentCount;i++)
            {
                budget.Work(1);ref var segment=ref segments[i];
                if(!segment.HasStart&&segment.HasEnd)segment.Start=segment.End;
                if(!segment.HasEnd&&segment.HasStart)segment.End=segment.Start;
            }
            if(vertexCount==0)return [];
            int count=checked(vertexCount+(vertexCount==1?1:0));
            long retained=checked(64L+40L*count);budget.Reserve(retained);resultStorage=retained;
            var result=new SvgMarkerPlacement[count];
            for(int i=0;i<vertexCount;i++)
            {
                budget.Work(8);var vertex=vertices[i];double direction;
                if(vertex.Incoming>=0&&vertex.Outgoing>=0)
                    direction=Bisect(segments[vertex.Incoming].End,segments[vertex.Outgoing].Start);
                else direction=vertex.Incoming>=0?segments[vertex.Incoming].End:
                    vertex.Outgoing>=0?segments[vertex.Outgoing].Start:0;
                var kind=i==0?SvgMarkerKind.Start:i==vertexCount-1?SvgMarkerKind.End:SvgMarkerKind.Mid;
                result[i]=new(kind,vertex.X,vertex.Y,direction);
                if(vertexCount==1)result[1]=new(SvgMarkerKind.End,vertex.X,vertex.Y,direction);
            }
            budget.Check();published=true;return result;
        }
        finally
        {
            Array.Clear(segments);Array.Clear(vertices);budget.Release(scratch);
            if(!published&&resultStorage>0)budget.Release(resultStorage);
        }
    }
    private static bool Zero(double x,double y)=>x==0&&y==0;
    private static double Bisect(double incoming,double outgoing)
    {
        double delta=outgoing-incoming;
        if(delta<=-Math.PI)delta+=2*Math.PI;
        else if(delta>Math.PI)delta-=2*Math.PI;
        // SVG1.1 leaves opposite tangents undefined; choose the positive turn.
        return incoming+delta*.5;
    }
}
