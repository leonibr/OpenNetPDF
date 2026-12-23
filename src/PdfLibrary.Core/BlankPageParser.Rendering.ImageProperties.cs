namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private sealed class RenderingImageData(BlankPageParser owner):IDisposable
    {
        internal PdfRedactionSourceIdentity Identity;
        internal int Width,Height,Components,Precision,RowBytes;
        internal bool Stencil,Interpolate,IntrinsicAlpha,DecodeWasIgnored;
        internal PdfRenderColorSpace? ColorSpace;
        internal PdfRenderingIntent? Intent;
        internal byte[] Samples=[];
        internal double[] Decode=[],Matte=[];
        internal int[] ColorKey=[];
        internal RenderingImageData? Mask;
        internal PdfRenderImagePlane? Plane;
        internal long Storage;
        internal void Reserve(long amount)
        {owner.budget.Storage(amount);Storage=checked(Storage+amount);}
        public void Dispose()
        {
            try{Mask?.Dispose();}
            finally
            {
                Mask=null;System.Array.Clear(Samples);Samples=[];
                System.Array.Clear(Decode);Decode=[];System.Array.Clear(Matte);Matte=[];
                System.Array.Clear(ColorKey);ColorKey=[];Plane=null;
                if(Storage!=0){var held=Storage;Storage=0;owner.budget.ReleaseStorage(held);}
            }
        }
    }

    private async ValueTask ReadRenderingImageProperties(RenderingImageData data,Dictionary dictionary,
        Reference identity,long origin,bool asynchronous,int role,int parentComponents,PdfRenderColorSpace? parentColor,
        IImageRowDecoder? jpx=null,bool inline=false)
    {
        // role0 is ordinary/stencil paint, role1 an explicit mask, role2 a soft
        // mask. Children cannot carry another mask: Table145/explicit-mask rules.
        budget.Work(16,origin);
        foreach(var field in dictionary.Items)
        {
            budget.Work(1,origin);
            if(Matches(field.Key,"Type")||Matches(field.Key,"Subtype")||Matches(field.Key,"Width")||Matches(field.Key,"Height")
                ||Matches(field.Key,"ColorSpace")||Matches(field.Key,"BitsPerComponent")||Matches(field.Key,"Length")
                ||Matches(field.Key,"Filter")||Matches(field.Key,"DecodeParms")||Matches(field.Key,"Decode")
                ||Matches(field.Key,"ImageMask")||Matches(field.Key,"Interpolate")||Matches(field.Key,"Intent")
                ||Matches(field.Key,"Mask")||Matches(field.Key,"SMask")||Matches(field.Key,"SMaskInData")
                ||Matches(field.Key,"Matte")||Matches(field.Key,"OC")||Matches(field.Key,"StructParent"))continue;
            throw Unsupported("I47-image-profile");
        }
        if(await Get("Type").ConfigureAwait(false) is { } type&&(type is not Name typeName||!Matches(typeName.Bytes,"XObject")))throw budget.Malformed(origin);
        if(await Get("Subtype").ConfigureAwait(false) is not Name subtype||!Matches(subtype.Bytes,"Image"))throw budget.Malformed(origin);
        if(!inline)
        {
            await AdmitSourceStructureObjectParent(dictionary,identity,asynchronous).ConfigureAwait(false);
            if(asynchronous)await ReadOptionalObjectMembershipAsync(dictionary,origin).ConfigureAwait(false);else ReadOptionalObjectMembership(dictionary,origin);
        }
        long width=await Integer("Width").ConfigureAwait(false),height=await Integer("Height").ConfigureAwait(false);
        if(width<=0||height<=0)throw budget.Malformed(origin);
        if(width>budget.Limits.MaxImageDimension||height>budget.Limits.MaxImageDimension)throw budget.Limit("MaxImageDimension",origin);
        if(width>budget.Limits.MaxImagePixels/height)throw budget.Limit("MaxImagePixels",origin);
        long encodedLength=await Integer("Length").ConfigureAwait(false);
        if(encodedLength<0)throw budget.Malformed(origin);
        if(encodedLength>ImageCodecEncodedLimit)throw budget.Limit("MaxImageEncodedBytes",origin);
        if(encodedLength>budget.Limits.MaxContentBytesPerStream)throw budget.Limit("MaxContentBytesPerStream",origin);
        data.Width=(int)width;data.Height=(int)height;
        data.Stencil=await Flag("ImageMask").ConfigureAwait(false);data.Interpolate=await Flag("Interpolate").ConfigureAwait(false);
        if(role==1&&!data.Stencil||role==2&&data.Stencil)throw budget.Malformed(origin);
        var colorRaw=await Get("ColorSpace").ConfigureAwait(false);
        if(data.Stencil)
        {
            if(colorRaw is not null)throw budget.Malformed(origin);
            data.Components=1;
        }
        else
        {
            if(colorRaw is null)
            {
                if(jpx is null||jpx.Components is not (1 or 3))throw budget.Malformed(origin);
                colorRaw=new Name(jpx.Components==1?"DeviceGray"u8.ToArray():"DeviceRGB"u8.ToArray());
            }
            var resources=sourceImageColorResources??textResources;
            if(colorRaw is Name named&&!Matches(named.Bytes,"DeviceGray")&&!Matches(named.Bytes,"DeviceRGB")&&!Matches(named.Bytes,"DeviceCMYK"))
                colorRaw=asynchronous?await FindPatternNamedResourceAsync(named,resources,"ColorSpace",origin).ConfigureAwait(false):FindPatternNamedResource(named,resources,"ColorSpace",origin);
            var color=asynchronous?await ReadSourceColorSpaceAsync(colorRaw,origin).ConfigureAwait(false):ReadSourceColorSpace(colorRaw,origin);
            data.ColorSpace=await AcquireRenderingColor(colorRaw,resources,role==0,origin,asynchronous).ConfigureAwait(false);
            // A group's identical native-space edge and an alpha-only mask do
            // not consume a display conversion. The actual canvas conversion
            // refuses a missing profile only when that edge is painted.
            data.Components=color.Components;
            if(role==2&&color.Kind!=SourceColorSpaceKind.Gray)throw budget.Malformed(origin);
        }
        if(jpx is not null)data.Precision=jpx.Precision;
        else
        {
            var bits=await Get("BitsPerComponent").ConfigureAwait(false);
            if(bits is null&&data.Stencil)data.Precision=1;
            else if(bits is Number{Integer:1 or 2 or 4 or 8 or 16} precision)data.Precision=(int)precision.Integer!.Value;
            else throw budget.Malformed(origin);
        }
        if(data.ColorSpace?.Kind==PdfRenderColorSpaceKind.Indexed&&data.Precision==16)throw budget.Malformed(origin);
        if(data.Stencil&&data.Precision!=1)throw budget.Malformed(origin);
        long row=(long)data.Width*data.Components*(data.Precision<=8?1:2);
        if(row>budget.Limits.MaxImageRowBytes||row>System.Array.MaxLength)throw budget.Limit("MaxImageRowBytes",origin);
        if(row>GeneralSampledDecodedLimit/data.Height||row*data.Height>System.Array.MaxLength)throw budget.Limit("MaxImageDecodedBytes",origin);
        data.RowBytes=(int)row;
        data.Reserve(96L+16L*data.Components);budget.Work(4L*data.Components,origin);data.Decode=new double[2*data.Components];
        for(int i=0;i<data.Components;i++)
        {
            data.Decode[2*i]=data.ColorSpace?.Kind==PdfRenderColorSpaceKind.Lab?data.ColorSpace.Domains.Span[2*i]:0;
            data.Decode[2*i+1]=data.ColorSpace?.Kind==PdfRenderColorSpaceKind.Indexed?(1<<data.Precision)-1:
                data.ColorSpace?.Kind==PdfRenderColorSpaceKind.Lab?data.ColorSpace.Domains.Span[2*i+1]:1;
        }
        // Table89: JPX nonstencil Decode is ignored. Its unsigned native codec
        // samples use the default domain, including when the source stores a
        // nonidentity Decode array. Do not resolve or apply that ignored value.
        if((jpx is null||data.Stencil)&&await Get("Decode").ConfigureAwait(false) is { } decode)
        {
            if(decode is not Array array||array.Items.Count!=data.Decode.Length)throw budget.Malformed(origin);
            for(int i=0;i<data.Decode.Length;i++){budget.Work(1,origin);data.Decode[i]=Real(await Resolve(array.Items[i]).ConfigureAwait(false));}
        }
        if(data.Stencil&&!((data.Decode[0]==0&&data.Decode[1]==1)||(data.Decode[0]==1&&data.Decode[1]==0)))throw budget.Malformed(origin);
        if(await Get("SMaskInData").ConfigureAwait(false) is { } alpha)
        {
            if(alpha is not Number{Integer:>=0 and <=2} count)throw budget.Malformed(origin);
            if(count.Integer!=0)
            {
                if(jpx is null||count.Integer==2)throw Unsupported("I47-image-codec");
                if(!jpx.HasAlpha||await PresentResource("SMask").ConfigureAwait(false))
                    throw new PdfException("MalformedInput",budget.OperationName,featureId:"PDF-015",sourceOffset:origin);
                if(role==2)throw Unsupported("I48-nested-image-soft-mask");
                data.IntrinsicAlpha=true;
            }
        }
        if(await Get("Intent").ConfigureAwait(false) is { } intent)
        {if(intent is not Name)throw budget.Malformed(origin);RequireEdition(1,origin);data.Intent = ReadSourceRenderingIntent(intent,origin);}
        if(await Get("Matte").ConfigureAwait(false) is { } matte)
        {
            if(role!=2)throw Unsupported("I47-image-matte-profile");
            var matteColor=parentColor?.Kind==PdfRenderColorSpaceKind.Indexed?parentColor.Base:parentColor;
            int matteComponents=matteColor?.Components??parentComponents;
            if(matte is not Array array||array.Items.Count!=matteComponents)throw budget.Malformed(origin);
            data.Reserve(96L+8L*matteComponents);budget.Work(2L*matteComponents,origin);data.Matte=new double[matteComponents];
            for(int i=0;i<data.Matte.Length;i++)
            {budget.Work(1,origin);double value=Real(await Resolve(array.Items[i]).ConfigureAwait(false));double low=matteColor?.Domains.Span[2*i]??0,high=matteColor?.Domains.Span[2*i+1]??1;if(value<low||value>high)throw budget.Malformed(origin);data.Matte[i]=value;}
        }
        if((role!=0||data.Stencil)&&(await PresentResource("Mask").ConfigureAwait(false)||await PresentResource("SMask").ConfigureAwait(false)))throw budget.Malformed(origin);

        PdfException Unsupported(string reason)=>this.Unsupported(reason,identity,origin);
        ValueTask<Value> Resolve(Value value)=>asynchronous?ResolveAsyncResourceValue(value):ValueTask.FromResult(ResolveTextValue(value));
        async ValueTask<Value?> Get(string key)
        {if(!TryGet(dictionary,key,out var raw))return null;var value=await Resolve(raw).ConfigureAwait(false);return value is Null?null:value;}
        async ValueTask<long> Integer(string key)
        {if(await Get(key).ConfigureAwait(false) is not Number{Integer:{ } number})throw budget.Malformed(origin);return number;}
        async ValueTask<bool> Flag(string key)
        {var value=await Get(key).ConfigureAwait(false);return value is null?false:value is Boolean boolean?boolean.IsTrue:throw budget.Malformed(origin);}
        async ValueTask<bool> PresentResource(string key)
        {
            if(!TryGet(dictionary,key,out var raw))return false;
            if(raw is Reference reference)
            {var target=asynchronous?await ReadImportObjectAsync(reference).ConfigureAwait(false):ReadImportObject(reference);return target.Stream||target.Value is not Null;}
            return await Resolve(raw).ConfigureAwait(false) is not Null;
        }
        double Real(Value value)=>value is Number number&&double.IsFinite(number.Real)?number.Real:throw budget.Malformed(origin);
    }
}
