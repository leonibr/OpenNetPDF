using System.Globalization;
using System.Text;

namespace OpenNetPdf;

internal static partial class SvgXmlImport
{
    private sealed class TextFrame(Node node,TextFrame? parent,Style style,Dictionary<string,string> attributes)
    {
        internal readonly Node Node=node;internal readonly TextFrame? Parent=parent;
        internal readonly Style Style=style;internal readonly Dictionary<string,string> Attributes=attributes;
        internal double[] X=[],Y=[],Dx=[],Dy=[],Rotate=[];
        internal int Index,First,End,Child;internal bool Entered,Suppressed;
        internal TextFrame? Path;
        internal SvgTextPathMeasure? PathMeasure;
        internal double PathCalibration=1,PathStartOffset,PathCursor,PathNormal;
        internal bool PathStarted;
        internal TextFrame? DecorationOwner;
        internal TextDecorationSpec[] Decorations=[];
        internal PdfFont[]? FontCandidates;
    }
    private readonly record struct TextDecorationSpec(double Top,double Bottom,bool After);
    private sealed record TextDecorationDrawing(List<SvgNativeCommand> Geometry,bool After);
    private sealed record TextScalar(int Scalar,int Start,int Length,TextFrame Frame,double? X,double? Y,
        double Dx,double Dy,double Rotation,bool HasDx,bool HasDy,bool HasRotation,bool Generated=false,Node? Literal=null);
    private sealed class TextCluster(TextScalar scalar)
    {
        internal TextScalar Scalar=scalar;
        internal readonly List<SvgTextShapedGlyph> Glyphs=new();
        internal int Start=scalar.Start,End=scalar.Start+scalar.Length;
        internal double Origin,Advance,GlyphAdvance,FollowingSpace,Dx,Scale=1,X,Y,Angle;
        internal bool Present=true;
        internal SvgRect CellBounds=SvgRect.None;
        internal SvgRect DecorationBounds=SvgRect.None;
        internal double DecorationAdvance,PathStart,PathEnd,PathNormal;
        internal readonly List<TextDecorationDrawing> DecorationPaths=new();
        internal SvgNativeTextGlyph[] Placed=[];
    }
    private static void TextAdd<T>(List<T> list,T value,int elementBytes,SvgImportBudget b)
    {
        b.Work(1);if(list.Count==list.Capacity)
        {
            int next=checked(Math.Max(4,list.Capacity*2));b.Reserve(64L+(long)elementBytes*next);b.Work(list.Count);list.Capacity=next;
        }
        list.Add(value);
    }
    private static double[] TextNumbers(Dictionary<string,string> attrs,string name,Axis axis,Viewport viewport,Style style,
        ResourceContext context,bool angle=false)
    {
        if(!attrs.TryGetValue(name,out var text))return[];var b=context.Budget;b.Work(text.Length+8L);b.Reserve(256L+64L*text.Length);
        bool token=false,comma=false;foreach(char ch in text)
        {b.Work(1);if(char.IsWhiteSpace(ch))continue;if(ch==','){if(!token||comma)throw b.Malformed("SvgTextPositionList");comma=true;}else{token=true;comma=false;}}
        if(!token||comma)throw b.Malformed("SvgTextPositionList");
        string[] parts=text.Replace(',',' ').Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);var output=new double[parts.Length];
        for(int i=0;i<parts.Length;i++)
        {
            b.Work(parts[i].Length+16L);
            if(angle)
            {if(!double.TryParse(parts[i],NumberStyles.Float,CultureInfo.InvariantCulture,out output[i])||!double.IsFinite(output[i]))throw b.Malformed("SvgTextRotate");if(Math.Abs(output[i])>1000000)throw b.Unsupported("SvgCoordinateRange");}
            else output[i]=ResolveLength(parts[i],axis,viewport,style,b,context.Builder,context.Bindings);
        }
        return output;
    }
    private static (string Text,List<TextScalar> Scalars,List<TextFrame> Frames) CollectText(Node root,LayoutFrame layout,ResourceContext context)
    {
        var b=context.Budget;var frames=new List<TextFrame>();var scalars=new List<TextScalar>();b.Reserve(256);var text=new StringBuilder();
        var first=Frame(root,null,layout.Style,layout.Attributes!);var stack=new Stack<TextFrame>();b.Reserve(128L+8L*(b.Options.MaxDepth+1));stack.Push(first);
        TextFrame? pending=null;Node? pendingLiteral=null;bool addressed=false;
        while(stack.Count>0)
        {
            b.Work(16);var current=stack.Peek();
            if(!current.Entered)
            {
                current.Entered=true;current.First=scalars.Count;
                if(current.Style.Bidi!="normal")Append(current.Style.Bidi=="embed"?current.Style.Direction=="rtl"?0x202b:0x202a:current.Style.Direction=="rtl"?0x202e:0x202d,current,true);
            }
            if(current.Child<current.Node.Children.Count)
            {
                var child=current.Node.Children[current.Child++];
                if(child.Element=="#text")
                {
                    for(int i=0;i<child.Text.Length;i++)
                    {
                        b.Work(1);int scalar=char.ConvertToUtf32(child.Text,i);if(scalar>0xffff)i++;
                        if(current.Style.Space=="default"&&scalar is 10 or 13)continue;
                        if(scalar is 9 or 10 or 13)scalar=32;
                        if(current.Style.Space=="default"&&scalar==32){if(addressed&&pending is null){pending=current;pendingLiteral=child;}continue;}
                        if(pending is not null){Append(32,pending,false,pendingLiteral);pending=null;pendingLiteral=null;}
                        Append(scalar,current,false,child);
                    }
                    continue;
                }
                if(child.Element is not("tspan" or "textPath"))throw b.Unsupported("SvgTextChild");
                var a=InitialValues(Resolved(child,b),b);var font=FontStyle(a,current.Style,layout.Viewport,b,context.Builder,context.Bindings);
                var style=ReadStyle(NormalizeLengths(a,layout.Viewport,font,b,context.Builder,context.Bindings,true),font,b);
                if(a.ContainsKey("transform"))throw b.Unsupported("SvgTextSpanTransform");
                var next=Frame(child,current,style,a);if(stack.Count==b.Options.MaxDepth)throw b.Limit("MaxDepth");stack.Push(next);continue;
            }
            if(current.Style.Bidi!="normal")Append(0x202c,current,true);
            current.End=scalars.Count;stack.Pop();
        }
        foreach(var frame in frames){b.Work(1);frame.First=int.MaxValue;frame.End=0;}
        for(int i=0;i<scalars.Count;i++)for(var frame=scalars[i].Frame;frame is not null;frame=frame.Parent)
        {b.Work(1);frame.First=Math.Min(frame.First,i);frame.End=Math.Max(frame.End,i+1);}
        b.Reserve(64L+2L*text.Length);b.Work(text.Length);return(text.ToString(),scalars,frames);

        TextFrame Frame(Node node,TextFrame? parent,Style style,Dictionary<string,string> a)
        {
            b.Expand();b.Reserve(768);PaintDependencies(a,b);var frame=new TextFrame(node,parent,style,a){Suppressed=(parent?.Suppressed??layout.Suppressed)||!style.Display,Path=parent?.Path};
            frame.DecorationOwner=parent is null||a.ContainsKey("text-decoration")?style.Decoration=="none"?null:frame:parent.DecorationOwner;
            ValidateTextStyle(style,layout.Viewport,context);
            frame.X=TextNumbers(a,"x",Axis.X,layout.Viewport,style,context);frame.Y=TextNumbers(a,"y",Axis.Y,layout.Viewport,style,context);
            frame.Dx=TextNumbers(a,"dx",Axis.X,layout.Viewport,style,context);frame.Dy=TextNumbers(a,"dy",Axis.Y,layout.Viewport,style,context);
            frame.Rotate=TextNumbers(a,"rotate",Axis.X,layout.Viewport,style,context,true);
            if(a.TryGetValue("textLength",out var length)&&ResolveLength(length,Axis.X,layout.Viewport,style,b,context.Builder,context.Bindings)<0)throw b.Malformed("SvgTextLength");
            if(a.TryGetValue("lengthAdjust",out var adjust)&&adjust is not("spacing" or "spacingAndGlyphs"))throw b.Malformed("SvgTextLengthAdjust");
            if(node.Element=="textPath")
            {
                if(frame.Path is not null)throw b.Malformed("SvgNestedTextPath");frame.Path=frame;
                if(a.TryGetValue("method",out var method)&&method!="align")throw b.Unsupported("SvgTextPathMethod");
                if(a.TryGetValue("spacing",out var spacing)&&spacing is not("auto" or "exact"))throw b.Malformed("SvgTextPathSpacing");
            }
            TextAdd(frames,frame,8,b);return frame;
        }
        void Append(int scalar,TextFrame owner,bool generated=false,Node? literal=null)
        {
            int length=scalar>0xffff?2:1;b.Work(16);int required=checked(text.Length+length);
            if(required>b.Options.MaxTextCodeUnits)throw b.Limit("MaxTextCodeUnits");
            if(required>text.Capacity){int next=Math.Max(required,checked(Math.Max(16,text.Capacity*2)));b.Reserve(128L+2L*next);b.Work(text.Length);text.EnsureCapacity(next);}
            double? x=null,y=null,dx=null,dy=null,rotate=null;
            if(!generated)for(var frame=owner;frame is not null;frame=frame.Parent)
            {
                b.Work(8);int i=frame.Index;
                if(x is null&&i<frame.X.Length)x=frame.X[i];if(y is null&&i<frame.Y.Length)y=frame.Y[i];
                if(dx is null&&i<frame.Dx.Length)dx=frame.Dx[i];if(dy is null&&i<frame.Dy.Length)dy=frame.Dy[i];
                if(rotate is null&&frame.Rotate.Length>0)rotate=frame.Rotate[Math.Min(i,frame.Rotate.Length-1)];frame.Index++;
            }
            b.Reserve(192);var value=new TextScalar(scalar,text.Length,length,owner,x,y,dx??0,dy??0,rotate??0,dx.HasValue,dy.HasValue,rotate.HasValue,generated,literal);
            TextAdd(scalars,value,8,b);
            addressed|=!generated;
            if(scalar<=0xffff)text.Append((char)scalar);else{text.Append(char.ConvertFromUtf32(scalar));}
        }
    }
}
