namespace OpenNetPdf;

internal static partial class SvgXmlImport
{
    private sealed class ResourcePreparation(SvgImportBudget budget,PdfDocumentBuilder builder,bool asynchronous)
    {
        internal readonly Dictionary<string,Node> Ids=new(StringComparer.Ordinal);
        internal int Elements;
        private readonly SvgResourceLoader loader=new(budget,asynchronous);
        private readonly Dictionary<string,SvgDocument> documents=new(StringComparer.Ordinal);
        private readonly Dictionary<Node,string> aliases=new();
        private readonly Dictionary<string,SvgNativeImageSource> images=new(StringComparer.Ordinal);
        private readonly HashSet<SvgDocument> active=new();
        private readonly HashSet<SvgDocument> prepared=new();
        private int serial;
        private int idCount;
        private long imagePixels,imageBytes;
        internal int ResourceCount=>loader.ResourceCount;
        internal long ResourceBytes=>loader.ResourceBytes;
        internal long ImagePixels=>imagePixels;
        internal long ImageBytes=>imageBytes;
        internal async ValueTask Prepare(SvgDocument document)
        {
            budget.Reserve(2048);if(active.Count>=budget.Options.MaxReferenceDepth)throw budget.Limit("MaxReferenceDepth");
            if(prepared.Contains(document))return;if(!active.Add(document))throw budget.Malformed("SvgResourceCycle");
            Node? current=null;
            try
            {
                if(document.Ids.Count>budget.Options.MaxResources-idCount)throw budget.Limit("MaxResources");idCount+=document.Ids.Count;
                Alias(document.Root);foreach(var pair in document.Ids){budget.Work(1);Alias(pair.Value);}
                Elements=checked(Elements+document.Elements);
                budget.Reserve(256L+16L*budget.Options.MaxNodes);var nodes=new List<Node>(budget.Options.MaxNodes);var stack=new Stack<Node>(budget.Options.MaxNodes);stack.Push(document.Root);
                while(stack.Count>0)
                {
                    var node=stack.Pop();budget.Work(1);nodes.Add(node);
                    for(int i=node.Children.Count-1;i>=0;i--){budget.Work(1);stack.Push(node.Children[i]);}
                }
                foreach(var node in nodes)
                {
                    current=node;
                    budget.Work(1);document.Css.ValidateNode(node.Css);
                    if(node.Element=="style")await Stylesheet(node.StyleText,document.Identity,document.Css).ConfigureAwait(false);
                    foreach(var pair in node.Attributes)
                    {
                        budget.Work(1);
                        if(pair.Key is "fill" or "stroke" or "clip-path" or "mask" or "marker-start" or "marker-mid" or "marker-end")
                        {
                            string rewritten=await Rewrite(pair.Value,document.Identity,document).ConfigureAwait(false);
                            if(!ReferenceEquals(rewritten,pair.Value)){if(node.PreparedPaint is null){budget.Reserve(2048);node.PreparedPaint=new(7,StringComparer.Ordinal);}node.PreparedPaint.Add(pair.Key,rewritten);}
                        }
                    }
                    if(!node.Attributes.TryGetValue("href",out var reference))continue;
                    if(node.Element=="image")await Image(node,reference).ConfigureAwait(false);
                    else node.PreparedHref=await Resolve(reference,document.Identity,document).ConfigureAwait(false);
                }
                await document.Css.PrepareResources((value,origin)=>Rewrite(value,origin,document)).ConfigureAwait(false);
                prepared.Add(document);
            }
            catch(Exception error)
            {
                try
                {
                    if(!error.Data.Contains("PdfLibrary.SvgResource")&&document.Identity is not null)error.Data["PdfLibrary.SvgResource"]=document.Identity;
                    if(current is not null&&!error.Data.Contains("PdfLibrary.SvgLine")){error.Data["PdfLibrary.SvgLine"]=current.Line;error.Data["PdfLibrary.SvgColumn"]=current.Column;error.Data["PdfLibrary.SvgElement"]=current.Element;}
                }
                catch(Exception){}
                throw;
            }
            finally{active.Remove(document);}
        }
        private string Alias(Node node)
        {
            budget.Work(1);if(aliases.TryGetValue(node,out var existing))return existing;
            budget.Reserve(1024);string id="svg-resource-"+(++serial).ToString(System.Globalization.CultureInfo.InvariantCulture);
            aliases.Add(node,id);Ids.Add(id,node);return id;
        }
        private async ValueTask<SvgDocument> Document(SvgResourceBytes resource)
        {
            if(documents.TryGetValue(resource.Identity,out var cached))
            {if(active.Contains(cached))throw budget.Malformed("SvgResourceCycle");return cached;}
            loader.Enter(resource.Identity);
            try
            {
                // Each nested reader has the same explicitly funded bounded envelope.
                long envelope=checked(65536L+16L*resource.Bytes.Length+8L*budget.Options.MaxXmlCharacters);budget.Reserve(envelope);
                SvgDocument document;
                try{document=ReadDocument(resource.Bytes,resource.Bytes.Length,budget,resource.Identity);}
                catch(PdfException error){error.Data["PdfLibrary.SvgResource"]=resource.Identity;throw;}
                finally{budget.Release(envelope);}
                budget.Reserve(512L+2L*resource.Identity.Length);documents.Add(resource.Identity,document);
                await Prepare(document).ConfigureAwait(false);return document;
            }
            finally{loader.Exit(resource.Identity);}
        }
        private async ValueTask<string> Resolve(string reference,string? origin,SvgDocument source)
        {
            budget.Work(reference.Length+1L);
            if(reference.Length==0)throw budget.Malformed("SvgMissingReference");
            if(origin==source.Identity&&source.References.TryGetValue(reference,out var known))return known;
            SvgDocument target=source;int hash=reference.IndexOf('#');string fragment=hash<0?"":reference[(hash+1)..];
            if(hash!=0||origin!=source.Identity)
            {
                string request=hash<=0?reference:reference[..hash];
                var resource=await loader.Load(request,origin,PdfSvgResourceKind.Svg).ConfigureAwait(false);
                target=await Document(resource).ConfigureAwait(false);
            }
            string result;
            if(fragment.Length==0&&hash<0)result="#"+Alias(target.Root);
            else
            {
                for(int i=0;i<fragment.Length;i++){budget.Work(1);if(fragment[i]!='%')continue;if(i+2>=fragment.Length||!Uri.IsHexDigit(fragment[i+1])||!Uri.IsHexDigit(fragment[i+2]))throw budget.Malformed("SvgReferenceSyntax");i+=2;}
                budget.Reserve(64L+4L*fragment.Length);fragment=Uri.UnescapeDataString(fragment);
                result=target.Ids.TryGetValue(fragment,out var node)?"#"+Alias(node):"#svg-missing-"+(++serial).ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            if(origin==source.Identity){budget.Reserve(256L+2L*(reference.Length+result.Length));source.References[reference]=result;}
            return result;
        }
        private async ValueTask<string> Rewrite(string value,string? origin,SvgDocument document)
        {
            var url=SvgCssCascade.ResourceUrl(value,budget);if(url is null)return value;
            string reference=await Resolve(url.Value.Reference,origin,document).ConfigureAwait(false);
            budget.Reserve(128L+2L*(reference.Length+url.Value.Tail.Length));return "url("+reference+")"+url.Value.Tail;
        }
        private async ValueTask Stylesheet(string text,string? origin,SvgCssCascade cascade)
        {
            var parts=SvgCssCascade.Imports(text,budget);
            foreach(string reference in parts.References)
            {
                budget.Work(1);var resource=await loader.Load(reference,origin,PdfSvgResourceKind.Stylesheet).ConfigureAwait(false);loader.Enter(resource.Identity);
                try{await Stylesheet(SvgCssEncoding.Decode(resource,budget),resource.Identity,cascade).ConfigureAwait(false);}
                finally{loader.Exit(resource.Identity);}
            }
            cascade.AddStylesheet(parts.Remainder,origin);
        }
        private async ValueTask Image(Node node,string reference)
        {
            int hash=reference.IndexOf('#');
            if(hash==0)
            {
                string fragment=reference[1..];
                for(int i=0;i<fragment.Length;i++){budget.Work(1);if(fragment[i]!='%')continue;if(i+2>=fragment.Length||!Uri.IsHexDigit(fragment[i+1])||!Uri.IsHexDigit(fragment[i+2]))throw budget.Malformed("SvgReferenceSyntax");i+=2;}
                budget.Reserve(64L+4L*fragment.Length);fragment=Uri.UnescapeDataString(fragment);
                if(!node.Document.Ids.TryGetValue(fragment,out var target))throw budget.Malformed("SvgMissingReference");node.ImageSvg=target;return;
            }
            string request=hash<0?reference:reference[..hash];var resource=await loader.Load(request,node.Document.Identity,PdfSvgResourceKind.Image).ConfigureAwait(false);
            if(resource.MediaType=="image/svg+xml")
            {
                var document=await Document(resource).ConfigureAwait(false);
                if(hash>=0)
                {
                    string fragment=reference[(hash+1)..];
                    for(int i=0;i<fragment.Length;i++){budget.Work(1);if(fragment[i]!='%')continue;if(i+2>=fragment.Length||!Uri.IsHexDigit(fragment[i+1])||!Uri.IsHexDigit(fragment[i+2]))throw budget.Malformed("SvgReferenceSyntax");i+=2;}
                    budget.Reserve(64L+4L*fragment.Length);fragment=Uri.UnescapeDataString(fragment);
                    if(!document.Ids.TryGetValue(fragment,out var target))throw budget.Malformed("SvgMissingReference");node.ImageSvg=target;
                }
                else node.ImageSvg=document.Root;return;
            }
            if(hash>=0)throw budget.Unsupported("SvgRasterFragment");
            if(!images.TryGetValue(resource.Identity,out var image))
            {
                if(imagePixels>=budget.Options.MaxImagePixels)throw budget.Limit("MaxImagePixels");if(imageBytes>=budget.Options.MaxImageDecodedBytes)throw budget.Limit("MaxImageDecodedBytes");
                image=builder.SvgPrepareImage(resource.Bytes,resource.MediaType,budget.Options.MaxImagePixels-imagePixels,budget.Options.MaxImageDecodedBytes-imageBytes,budget.Work,budget.Reserve,budget.Release,budget.Check,budget.Token);
                long pixels=checked((long)image.Image.PixelWidth*image.Image.PixelHeight);
                long decoded=checked(pixels*(image.Image.Components+(image.Image.HasAlpha?1:0)));
                if(pixels>budget.Options.MaxImagePixels-imagePixels)throw budget.Limit("MaxImagePixels");
                if(decoded>budget.Options.MaxImageDecodedBytes-imageBytes)throw budget.Limit("MaxImageDecodedBytes");
                imagePixels+=pixels;imageBytes+=decoded;budget.Reserve(512);images.Add(resource.Identity,image);
            }
            node.Image=image;
        }
    }
    private static Dictionary<string,string> Resolved(Node node,SvgImportBudget budget)
    {
        var attributes=node.Document.Css.Resolve(node.Css);
        if(node.PreparedHref is { } href)attributes["href"]=href;
        if(node.PreparedPaint is not null)foreach(var pair in node.PreparedPaint)
        {budget.Work(1);if(attributes.TryGetValue(pair.Key,out var winner)&&ReferenceEquals(winner,node.Attributes[pair.Key]))attributes[pair.Key]=pair.Value;}
        return attributes;
    }
}
