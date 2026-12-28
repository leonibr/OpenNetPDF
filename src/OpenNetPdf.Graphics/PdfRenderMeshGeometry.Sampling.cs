namespace OpenNetPdf;

internal sealed partial class PdfRenderMeshGeometry
{
    private const int TileSize=32;

    private void BuildBins(int width,int height)
    {
        tileColumns=(int)(((long)width+TileSize-1)/TileSize);
        tileRows=(int)(((long)height+TileSize-1)/TileSize);
        long count=(long)tileColumns*tileRows;
        if(count>Array.MaxLength)throw budget.Limit("MaxAccountedStorageBytes");
        long storage=checked(64+4*count);budget.Reserve(storage);
        try {budget.Work(2*count);heads=new int[(int)count];headStorage=storage;}
        catch {budget.Release(storage);throw;}
        // Zero means no link, so array initialization is sufficient and the
        // actual link indices are stored one-based.
        for(int i=0;i<triangles!.Count;i++)
        {
            budget.Work(12);var triangle=triangles[i];
            double left=Math.Min(triangle.A.Point.X,Math.Min(triangle.B.Point.X,triangle.C.Point.X));
            double right=Math.Max(triangle.A.Point.X,Math.Max(triangle.B.Point.X,triangle.C.Point.X));
            double bottom=Math.Min(triangle.A.Point.Y,Math.Min(triangle.B.Point.Y,triangle.C.Point.Y));
            double top=Math.Max(triangle.A.Point.Y,Math.Max(triangle.B.Point.Y,triangle.C.Point.Y));
            if(right<0||top<0||left>width||bottom>height)continue;
            int x0=(int)Math.Clamp(Math.Floor(left/TileSize),0,tileColumns-1);
            int x1=(int)Math.Clamp(Math.Floor(right/TileSize),0,tileColumns-1);
            int y0=(int)Math.Clamp(Math.Floor(bottom/TileSize),0,tileRows-1);
            int y1=(int)Math.Clamp(Math.Floor(top/TileSize),0,tileRows-1);
            for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++)
            {
                budget.Work(1);int tile=y*tileColumns+x;
                links!.Add(new(i,heads[tile]));heads[tile]=links.Count;
            }
        }
    }

    internal partial bool Sample(double x,double y,Span<double> output)
    {
        ObjectDisposedException.ThrowIf(disposed,this);budget.Check();
        if(output.Length<channels)throw new ArgumentException("A full native mesh channel vector is required.",nameof(output));
        if(!double.IsFinite(x)||!double.IsFinite(y))throw Invalid();
        if(x<0||y<0||x/TileSize>=tileColumns||y/TileSize>=tileRows)return false;
        int tile=(int)(y/TileSize)*tileColumns+(int)(x/TileSize);
        int winner=-1,priority=-1;double bestU=0,bestV=0,bestA=0,bestB=0,bestC=0;
        var sample=new Point(x,y);
        for(int link=heads[tile];link!=0;)
        {
            budget.Work(1);var entry=links![link-1];link=entry.Next;
            var candidate=triangles![entry.Triangle];
            if(candidate.Priority<priority)continue;
            if(!Contains(candidate,sample,out double a,out double b,out double c))continue;
            double u=0,v=0;
            if(candidate.Patch>=0)
            {
                budget.Work(12);
                u=Finite(a*candidate.A.U+b*candidate.B.U+c*candidate.C.U);
                v=Finite(a*candidate.A.V+b*candidate.B.V+c*candidate.C.V);
                // Multiple inverse candidates of a folded patch are ordered
                // by the native v, then u rule, not by emitted triangle order.
                if(candidate.Priority==priority&&(v<bestV||v==bestV&&u<=bestU))continue;
            }
            else if(candidate.Priority==priority)continue;
            winner=entry.Triangle;priority=candidate.Priority;bestU=u;bestV=v;
            bestA=a;bestB=b;bestC=c;
        }
        if(winner<0)return false;
        var selected=triangles![winner];
        if(selected.Patch>=0)
        {
            var patch=patches![selected.Patch];
            for(int k=0;k<channels;k++)
            {
                budget.Work(16);
                double first=colors![patch.Colors+k];
                if(first==colors[patch.Colors+channels+k]&&first==colors[patch.Colors+2*channels+k]
                    &&first==colors[patch.Colors+3*channels+k]){output[k]=first;continue;}
                double bottom=Finite(colors![patch.Colors+k]*(1-bestU)+colors[patch.Colors+3*channels+k]*bestU);
                double top=Finite(colors[patch.Colors+channels+k]*(1-bestU)+colors[patch.Colors+2*channels+k]*bestU);
                output[k]=Finite(bottom*(1-bestV)+top*bestV);
            }
        }
        else for(int k=0;k<channels;k++)
        {
            budget.Work(8);
            double first=colors![selected.A.Color+k];
            if(first==colors[selected.B.Color+k]&&first==colors[selected.C.Color+k]){output[k]=first;continue;}
            output[k]=Finite(bestA*colors![selected.A.Color+k]+bestB*colors[selected.B.Color+k]+bestC*colors[selected.C.Color+k]);
        }
        return true;
    }

    private bool Contains(Triangle triangle,Point point,out double a,out double b,out double c)
    {
        budget.Work(1);var first=triangle.A.Point;var second=triangle.B.Point;var third=triangle.C.Point;
        double area=Orient(first,second,third);bool reverse=area<0;
        if(reverse)(second,third)=(third,second);
        a=b=c=0;if(area==0)return false;
        double x=Orient(second,third,point),y=Orient(third,first,point),z=Orient(first,second,point);
        if(!Inside(x,second,third)||!Inside(y,third,first)||!Inside(z,first,second))return false;
        double sum=Finite(Finite(x+y)+z);if(sum<=0)return false;
        budget.Work(4);a=Finite(x/sum);b=Finite(y/sum);c=Finite(z/sum);
        if(reverse)(b,c)=(c,b);
        return true;
    }
    private static bool Inside(double value,Point a,Point b)
        =>value>0||value==0&&(b.Y>a.Y||b.Y==a.Y&&b.X<a.X);

    private double Orient(Point a,Point b,Point p)
    {
        // Evaluate each undirected edge from one canonical endpoint. Adjacent
        // reversed edges therefore get exactly opposite binary64 edge values,
        // including signed zero, and use complementary half-open ownership.
        bool reverse=a.X>b.X||a.X==b.X&&a.Y>b.Y;
        if(reverse)(a,b)=(b,a);
        budget.Work(8);
        double left=Finite(Finite(b.X-a.X)*Finite(p.Y-a.Y));
        double right=Finite(Finite(b.Y-a.Y)*Finite(p.X-a.X));
        double value=Finite(left-right);
        if(value==0&&(b.X==a.X&&p.X==a.X||b.Y==a.Y&&p.Y==a.Y))return 0;
        // A deliberately generous binary64 forward-error filter. Uncertain
        // signs, including cancellation to zero, use exact dyadic arithmetic;
        // a tiny legal folded triangle is never repaired into another shape.
        double error=Up(Finite(Finite(Math.Abs(left)+Math.Abs(right))*1e-14)+16*double.Epsilon);
        if(Math.Abs(value)<=error)value=ExactOrient(a,b,p);
        return reverse?-value:value;
    }
}
