namespace PdfLibrary;

internal static partial class SvgXmlImport
{
    private static void PaintImage(Node node,LayoutFrame frame,ResourceContext context,List<SvgNativeCommand> output,ResourceLayout? resource)
    {
        var b=context.Budget;var a=frame.Attributes!;
        if(!a.ContainsKey("href"))throw b.Malformed("SvgMissingReference");
        if(!a.ContainsKey("width")||!a.ContainsKey("height"))throw b.Malformed("SvgImageSize");
        double x=GetLength(a,"x",Axis.X,frame.Viewport,frame.Style,b,context.Builder,context.Bindings),y=GetLength(a,"y",Axis.Y,frame.Viewport,frame.Style,b,context.Builder,context.Bindings);
        double width=GetLength(a,"width",Axis.X,frame.Viewport,frame.Style,b,context.Builder,context.Bindings),height=GetLength(a,"height",Axis.Y,frame.Viewport,frame.Style,b,context.Builder,context.Bindings);
        if(width<0||height<0)throw b.Malformed("SvgImageSize");if(width==0||height==0||frame.Suppressed||!frame.Style.Visible&&resource?.ForBounds!=true)return;
        if(resource is {ForBounds:true,StrokeBounds:false})
        {
            b.Add(output,new(SvgNativeVerb.Move,b.Number(x),b.Number(y)));b.Add(output,new(SvgNativeVerb.Line,b.Number(x+width),b.Number(y)));
            b.Add(output,new(SvgNativeVerb.Line,b.Number(x+width),b.Number(y+height)));b.Add(output,new(SvgNativeVerb.Line,b.Number(x),b.Number(y+height)));
            b.Add(output,new(SvgNativeVerb.Close));b.Add(output,new(SvgNativeVerb.Fill));return;
        }
        if(resource is {Silhouette:true,ForBounds:false})throw b.Unsupported("SvgClipImage");
        b.Add(output,new(SvgNativeVerb.Save));
        b.Add(output,new(SvgNativeVerb.Transform,1,0,0,1,b.Number(x),b.Number(y)));
        if(frame.Style.Overflow is "hidden" or "scroll")RectangleClip(output,width,height,b);
        ApplyRectClip(frame.Style.Clip,new(width,height),frame.Style,output,b,context.Builder,context.Bindings);
        if(node.Image is { } image)
        {
            var aspect=Aspect(a,b);var linear=frame.Linear;
            ViewBoxMatrix(output,width,height,new(0,0,image.Image.PixelWidth,image.Image.PixelHeight),aspect,b,ref linear);
            // PDF image samples run from the top row; the image unit square has
            // y up while SVG's local viewport has y down.
            b.Reserve(64);var sampling=image with{Interpolate=frame.Style.ImageRendering=="optimizeQuality"};
            b.Add(output,new(SvgNativeVerb.Image,0,b.Number(image.Image.PixelHeight),b.Number(image.Image.PixelWidth),b.Number(-image.Image.PixelHeight),Image:sampling));
        }
        else if(node.ImageSvg is { } target)
        {
            context.Enter(target);
            try
            {
                b.Reserve(256L+128L*(target.Attributes.Count+4));var overrides=new Dictionary<string,string>(target.Attributes,StringComparer.Ordinal);
                overrides.Remove("x");overrides.Remove("y");overrides.Remove("width");overrides.Remove("height");overrides["clip"]="auto";overrides["overflow"]="visible";
                string imageAspect=a.TryGetValue("preserveAspectRatio",out var chosen)?chosen:"xMidYMid meet";
                string trimmed=imageAspect.TrimStart();bool defer=trimmed.StartsWith("defer",StringComparison.Ordinal)&&(trimmed.Length==5||char.IsWhiteSpace(trimmed[5]));
                overrides["preserveAspectRatio"]=imageAspect;
                if(defer&&target.Attributes.TryGetValue("preserveAspectRatio",out var referencedAspect))overrides["preserveAspectRatio"]=referencedAspect;
                var layout=new ResourceLayout(new(width,height),new(new(true),new(false)),SvgPaintTransform.Identity,false,
                    resource?.Silhouette==true,resource?.ForBounds==true,ScaleBound:Math.Max(1,frame.Linear.Bound),Attributes:overrides,StrokeBounds:resource?.StrokeBounds==true,InitialFormMatrix:frame.FormMatrix.Concat(new SvgNativeCommand(SvgNativeVerb.Transform,1,0,0,1,b.Number(x),b.Number(y))));
                var drawing=Layout(target,context.Ids,0,b,context.Builder,context.Bindings,target.Document.Css,context,layout);
                foreach(var command in drawing.Commands){b.Work(1);b.Add(output,command);}
            }
            finally{context.Exit(target);}
        }
        else throw b.Malformed("SvgImageResource");
        b.Add(output,new(SvgNativeVerb.Restore));
    }
}
