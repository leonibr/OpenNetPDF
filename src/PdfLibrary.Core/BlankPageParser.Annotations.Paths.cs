namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    // Common annotation/AP/RC/DS/CA/topology admission and StructParent remain
    // with the shared owner. This method only acquires the selected ordered-path facts.
    private async ValueTask<PdfAnnotationInfo> ReadSourcePathAnnotation(SourceNavigationContext c,Dictionary d,
        PdfAnnotationCommonInfo common,int? popup,int? reply,string? rc,string? ds,double? opacity,bool polygon)
    {
        c.Reserve(1536);
        try
        {
            RequireEdition(5,c.Origin);var rectangle=common.Rectangle;
            Coordinate(rectangle.Left);Coordinate(rectangle.Bottom);Coordinate(rectangle.Right);Coordinate(rectangle.Top);
            foreach(var entry in d.Items)
            {Node();if(!SourcePathAnnotationKey(entry.Key)&&await c.Resolve(entry.Value).ConfigureAwait(false) is not Null)throw AnnotationUnsupported(c.Origin);}
            await Reject("Measure","I45-path-measure").ConfigureAwait(false);
            await Reject("ExData","I45-path-exdata").ConfigureAwait(false);
            var interior=await Color("IC").ConfigureAwait(false);if(interior is not null)RequireEdition(4,c.Origin);
            if(await Get(d,"Vertices").ConfigureAwait(false) is not Array vertices||vertices.Items.Count%2!=0)throw AnnotationMalformed(c.Origin);
            int coordinateCount=vertices.Items.Count;
            if(coordinateCount/2>c.Limits.Annotations.MaxAnnotationPoints-c.AnnotationPoints)throw budget.Limit("MaxAnnotationPoints",c.Origin);
            c.Reserve(checked(64L+8L*coordinateCount));var raw=new double[coordinateCount];
            for(int i=0;i<raw.Length;i++)raw[i]=ReadNumber(await c.Resolve(vertices.Items[i]).ConfigureAwait(false));
            var captured=AnnotationPathGeometry.CaptureNative(raw,polygon,n=>c.Reserve(n,true),n=>budget.Work(n,c.Origin),Points,()=>AnnotationMalformed(c.Origin),()=>AnnotationUnsupported(c.Origin));
            string? startEnding=null,endEnding=null;
            if(await Get(d,"LE").ConfigureAwait(false) is { } le)
            {
                if(le is not Array{Items.Count:2} names)throw AnnotationMalformed(c.Origin);
                startEnding=DecodeName(await c.Resolve(names.Items[0]).ConfigureAwait(false));endEnding=DecodeName(await c.Resolve(names.Items[1]).ConfigureAwait(false));
                if(!polygon&&(startEnding=="Slash"||endEnding=="Slash"))RequireEdition(6,c.Origin);
                if(!polygon&&(AnnotationLineEndingNames.Parse(startEnding) is null||AnnotationLineEndingNames.Parse(endEnding) is null)&&!UsableNormal())throw Boundary("I45-path-ending-fallback");
            }
            bool hasEffect=false;string? effectStyle=null;double? effectIntensity=null;
            if(await Get(d,"BE").ConfigureAwait(false) is { } be)
            {
                RequireEdition(5,c.Origin);if(be is not Dictionary effect)throw AnnotationMalformed(c.Origin);hasEffect=true;
                foreach(var entry in effect.Items)
                {Node();if(!Matches(entry.Key,"S")&&!Matches(entry.Key,"I")&&await c.Resolve(entry.Value).ConfigureAwait(false) is not Null)throw Boundary("I45-path-border-effect");}
                if(await Get(effect,"S").ConfigureAwait(false) is { } style)
                {effectStyle=DecodeName(style);if(effectStyle!="S")throw Boundary("I45-path-border-effect");}
                if(await Get(effect,"I").ConfigureAwait(false) is { } intensity)
                {effectIntensity=ReadNumber(intensity);if(effectIntensity is <0 or >2)throw AnnotationMalformed(c.Origin);}
            }
            var color=await Color("C").ConfigureAwait(false);
            string? author=await String("T").ConfigureAwait(false),subject=await String("Subj").ConfigureAwait(false),
                created=await String("CreationDate").ConfigureAwait(false),replyType=await OptionalName("RT").ConfigureAwait(false),intent=await OptionalName("IT").ConfigureAwait(false);
            if(subject is not null||created is not null||replyType is not null||reply is not null)RequireEdition(5,c.Origin);
            if(intent is not null)
            {
                if(intent=="PolygonCloud"&&polygon)RequireEdition(6,c.Origin);
                else if(intent==(polygon?"PolygonDimension":"PolyLineDimension"))RequireEdition(7,c.Origin);
                else RequireEdition(6,c.Origin);
            }
            c.Reserve(640,true);
            return polygon?new PdfPolygonAnnotationInfo(common,captured,author,subject,created,rc,ds,opacity,color,interior,startEnding,endEnding,hasEffect,effectStyle,effectIntensity,popup,reply,replyType,intent)
                :new PdfPolyLineAnnotationInfo(common,captured,author,subject,created,rc,ds,opacity,color,interior,startEnding,endEnding,hasEffect,effectStyle,effectIntensity,popup,reply,replyType,intent);
        }
        catch(PdfException error)when(error.FeatureId=="PDF-022"&&error.Code is "MalformedInput" or "UnsupportedFeature")
        {
            var translated=new PdfException(error.Code,budget.OperationName,featureId:"PDF-043",sourceOffset:error.SourceOffset??c.Origin);
            if(error.Data.Contains("PdfLibrary.CleanupFailed"))translated.Data["PdfLibrary.CleanupFailed"]=true;throw translated;
        }

        void Node(){budget.Work(1,c.Origin);if(++c.AnnotationNodes>c.Limits.Annotations.MaxAnnotationNodes)throw budget.Limit("MaxAnnotationNodes",c.Origin);}
        void Points(long n){Node();c.AnnotationPoints=checked(c.AnnotationPoints+n);if(c.AnnotationPoints>c.Limits.Annotations.MaxAnnotationPoints)throw budget.Limit("MaxAnnotationPoints",c.Origin);}
        async ValueTask<Value?> Get(Dictionary dictionary,string key)
        {Node();return await SourceNavigationOptional(c,dictionary,key).ConfigureAwait(false);}
        void Coordinate(double value)
        {Node();if(!double.IsFinite(value))throw AnnotationMalformed(c.Origin);if(value is < -1_000_000 or >1_000_000)throw AnnotationUnsupported(c.Origin);}
        double ReadNumber(Value value)
        {Node();if(value is not Number n)throw AnnotationMalformed(c.Origin);double result=n.Integer is { } integer?integer:n.Real;if(!double.IsFinite(result))throw AnnotationMalformed(c.Origin);return result;}
        string DecodeText(Value value,bool name=false)
        {
            Node();byte[] bytes=value switch{Text t when !name=>t.Bytes,Name n when name=>n.Bytes,_=>throw AnnotationMalformed(c.Origin)};
            bool unicode=!name&&bytes.Length>=2&&bytes[0]==0xfe&&bytes[1]==0xff;long units=0;
            for(int cursor=unicode?2:0;cursor<bytes.Length;)
            {int scalar=SourceNavigationScalar(c,bytes,ref cursor,unicode);units=checked(units+(scalar>0xffff?2:1));}
            long charge=checked(3L*units);budget.Work(charge,c.Origin);
            if(charge>c.Limits.Annotations.MaxAnnotationTextBytes-c.AnnotationTextBytes)throw budget.Limit("MaxAnnotationTextBytes",c.Origin);
            c.AnnotationTextBytes+=charge;return SourceNavigationText(c,value,name);
        }
        string DecodeName(Value value)=>value is Name?DecodeText(value,true):throw AnnotationMalformed(c.Origin);
        async ValueTask<string?> String(string key)
        {var value=await Get(d,key).ConfigureAwait(false);return value is null?null:DecodeText(value);}
        async ValueTask<string?> OptionalName(string key)
        {var value=await Get(d,key).ConfigureAwait(false);return value is null?null:DecodeName(value);}
        async ValueTask<PdfAnnotationColor?> Color(string key)
        {
            var value=await Get(d,key).ConfigureAwait(false);if(value is null)return null;
            if(value is not Array a||a.Items.Count is not(0 or 1 or 3 or 4))throw AnnotationMalformed(c.Origin);
            c.Reserve(checked(256L+8L*a.Items.Count),true);var owned=new double[a.Items.Count];
            for(int i=0;i<owned.Length;i++){owned[i]=ReadNumber(await c.Resolve(a.Items[i]).ConfigureAwait(false));if(owned[i] is <0 or >1)throw AnnotationMalformed(c.Origin);}
            return new(owned,true);
        }
        async ValueTask Reject(string key,string label)
        {if(await Get(d,key).ConfigureAwait(false) is not { } value)return;if(value is not Dictionary)throw AnnotationMalformed(c.Origin);throw Boundary(label);}
        bool UsableNormal()
        {
            Node();var appearance=common.Appearance;if(!appearance.HasNormal)return false;if(!appearance.NormalIsStateDictionary)return true;
            if(appearance.AppearanceState is not { } selected)return false;
            foreach(string name in appearance.NormalStates){budget.Work(checked(1L+name.Length+selected.Length),c.Origin);if(name==selected)return true;}return false;
        }
        PdfException Boundary(string label)
        {var error=AnnotationUnsupported(c.Origin);error.Data["PdfLibrary.UnsupportedBoundary"]=label;return error;}
    }

    private bool SourcePathAnnotationKey(byte[] key)=>Matches(key,"Type")||Matches(key,"Subtype")||Matches(key,"Rect")||Matches(key,"Contents")
        ||Matches(key,"P")||Matches(key,"NM")||Matches(key,"M")||Matches(key,"F")||Matches(key,"C")||Matches(key,"Border")||Matches(key,"BS")||Matches(key,"OC")||Matches(key,"AP")||Matches(key,"AS")||Matches(key,"StructParent")
        ||Matches(key,"T")||Matches(key,"Subj")||Matches(key,"CreationDate")||Matches(key,"RC")||Matches(key,"DS")||Matches(key,"CA")||Matches(key,"Popup")||Matches(key,"IRT")||Matches(key,"RT")||Matches(key,"IT")
        ||Matches(key,"IC")||Matches(key,"Vertices")||Matches(key,"LE")||Matches(key,"BE")||Matches(key,"Measure")||Matches(key,"ExData")
        ||sanitizationActionsSelected&&(Matches(key,"AA")||Matches(key,"A"));
}
