namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    // Called only after the shared annotation owner has admitted common fields,
    // all appearance states/resources, markup RC/DS/CA and semantic backlinks.
    // StructParent is recognized here but belongs to the I46 owner, not this reader.
    private async ValueTask<PdfLineAnnotationInfo> ReadSourceLineAnnotation(SourceNavigationContext c,Dictionary d,
        PdfAnnotationCommonInfo common,int? popup,int? reply,string? rc,string? ds,double? opacity)
    {
        c.Reserve(1536); // Async acquisition state and bounded local adapters.
        try
        {
            RequireEdition(3,c.Origin);
            Range(common.Rectangle.Left);Range(common.Rectangle.Bottom);Range(common.Rectangle.Right);Range(common.Rectangle.Top);
            foreach(var entry in d.Items)
            {
                Node();budget.Work(checked(48L*entry.Key.Length+1),c.Origin);
                if(!SourceLineAnnotationKey(entry.Key)&&await c.Resolve(entry.Value).ConfigureAwait(false) is not Null)
                    throw AnnotationUnsupported(c.Origin);
            }
            await Reject("Measure",7,"I45-line-measure").ConfigureAwait(false);
            await Reject("ExData",7,"I45-line-exdata").ConfigureAwait(false);
            await Reject("BE",5,"I45-line-border-effect").ConfigureAwait(false);

            var raw=await Numbers("L",4,true).ConfigureAwait(false);
            var endpoints=AnnotationLineGeometry.CaptureNative(raw!,n=>c.Reserve(n,true),n=>budget.Work(n,c.Origin),
                Points,()=>AnnotationMalformed(c.Origin),()=>AnnotationUnsupported(c.Origin));
            string? startEnding=null,endEnding=null;
            if(await Get("LE").ConfigureAwait(false) is { } endings)
            {
                RequireEdition(4,c.Origin);
                if(endings is not Array{Items.Count:2} a)throw AnnotationMalformed(c.Origin);
                startEnding=DecodeName(await c.Resolve(a.Items[0]).ConfigureAwait(false));
                endEnding=DecodeName(await c.Resolve(a.Items[1]).ConfigureAwait(false));
                EndingEdition(startEnding);EndingEdition(endEnding);
                if((AnnotationLineEndingNames.Parse(startEnding) is null||AnnotationLineEndingNames.Parse(endEnding) is null)&&!UsableNormal())
                    throw Boundary("I45-line-ending-fallback");
            }
            var interior=await Color("IC").ConfigureAwait(false);
            if(interior is not null)RequireEdition(4,c.Origin);
            double? leader=await OptionalNumber("LL",6,false).ConfigureAwait(false);
            double? extension=await OptionalNumber("LLE",6,true).ConfigureAwait(false);
            if(extension is not null&&leader is null)throw AnnotationMalformed(c.Origin);
            double? offset=await OptionalNumber("LLO",7,true).ConfigureAwait(false);
            bool? caption=null;
            if(await Get("Cap").ConfigureAwait(false) is { } captionValue)
            {RequireEdition(6,c.Origin);if(captionValue is not Boolean b)throw AnnotationMalformed(c.Origin);caption=b.IsTrue;}
            string? position=await OptionalName("CP").ConfigureAwait(false);
            if(position is not null)
            {RequireEdition(7,c.Origin);if(position is not("Inline" or "Top"))throw AnnotationUnsupported(c.Origin);}
            var captionRaw=await Numbers("CO",2,false).ConfigureAwait(false);PdfAnnotationPoint? captionOffset=null;
            if(captionRaw is not null)
            // CO is a relative offset: retain full finite values, not the
            // separate +/-1M authored absolute-coordinate envelope.
            {RequireEdition(7,c.Origin);Points(1);c.Reserve(64,true);captionOffset=new(captionRaw[0],captionRaw[1]);}
            string? intent=await OptionalName("IT").ConfigureAwait(false);
            if(intent is not null)
            {RequireEdition(6,c.Origin);if(intent is not("LineArrow" or "LineDimension"))throw AnnotationUnsupported(c.Origin);}
            var differences=await Numbers("RD",4,false,true).ConfigureAwait(false);
            if(differences is not null)
            {
                // RD is a selected private Line extension, not Table175 inner
                // rectangle geometry. Retain raw values only with real artwork;
                // the resize owner must refuse every nonidentity transform.
                Points(4);
                foreach(double n in differences){Node();if(n<0)throw Boundary("I45-line-rectangle-differences");}
                if(!UsableNormal())throw Boundary("I45-line-rectangle-differences");
            }
            var color=await Color("C").ConfigureAwait(false);
            string? author=await String("T").ConfigureAwait(false),subject=await String("Subj").ConfigureAwait(false),
                created=await String("CreationDate").ConfigureAwait(false),replyType=await OptionalName("RT").ConfigureAwait(false);
            if(subject is not null||created is not null||replyType is not null||reply is not null)RequireEdition(5,c.Origin);
            c.Reserve(640,true);
            return new(common,endpoints.Start,endpoints.End,author,subject,created,rc,ds,opacity,color,interior,startEnding,endEnding,
                leader,extension,offset,caption,position,captionOffset,differences,popup,reply,replyType,intent);
        }
        catch(PdfException error)when(error.FeatureId=="PDF-022"&&error.Code is "MalformedInput" or "UnsupportedFeature")
        {
            var translated=new PdfException(error.Code,budget.OperationName,featureId:"PDF-043",sourceOffset:error.SourceOffset??c.Origin);
            if(error.Data.Contains("PdfLibrary.CleanupFailed"))translated.Data["PdfLibrary.CleanupFailed"]=true;
            throw translated;
        }

        void Node()
        {budget.Work(1,c.Origin);if(++c.AnnotationNodes>c.Limits.Annotations.MaxAnnotationNodes)throw budget.Limit("MaxAnnotationNodes",c.Origin);}
        void Points(long count)
        {Node();c.AnnotationPoints=checked(c.AnnotationPoints+count);if(c.AnnotationPoints>c.Limits.Annotations.MaxAnnotationPoints)throw budget.Limit("MaxAnnotationPoints",c.Origin);}
        async ValueTask<Value?> Get(string key)
        {Node();return await SourceNavigationOptional(c,d,key).ConfigureAwait(false);}
        double ReadNumber(Value value)
        {
            Node();if(value is not Number n)throw AnnotationMalformed(c.Origin);
            double result=n.Integer is { } integer?integer:n.Real;
            if(!double.IsFinite(result))throw AnnotationMalformed(c.Origin);return result;
        }
        void Range(double n){Node();if(!double.IsFinite(n))throw AnnotationMalformed(c.Origin);if(n is < -1_000_000 or >1_000_000)throw AnnotationUnsupported(c.Origin);}
        async ValueTask<double[]?> Numbers(string key,int count,bool required,bool retained=false)
        {
            var value=await Get(key).ConfigureAwait(false);
            if(value is null){if(required)throw AnnotationMalformed(c.Origin);return null;}
            if(value is not Array a||a.Items.Count!=count)throw AnnotationMalformed(c.Origin);
            c.Reserve(checked(96L+8L*count),retained);var result=new double[count];
            for(int i=0;i<count;i++)result[i]=ReadNumber(await c.Resolve(a.Items[i]).ConfigureAwait(false));
            return result;
        }
        async ValueTask<double?> OptionalNumber(string key,int minor,bool nonnegative)
        {
            var value=await Get(key).ConfigureAwait(false);if(value is null)return null;RequireEdition(minor,c.Origin);
            // These are stored lengths, not authored absolute page coordinates.
            // Retain the full finite binary64 domain under their actual signs.
            double number=ReadNumber(value);if(nonnegative&&number<0)throw AnnotationMalformed(c.Origin);return number;
        }
        string DecodeText(Value value,bool name=false)
        {
            Node();byte[] bytes=value switch{Text t when !name=>t.Bytes,Name n when name=>n.Bytes,_=>throw AnnotationMalformed(c.Origin)};
            bool unicode=!name&&bytes.Length>=2&&bytes[0]==0xfe&&bytes[1]==0xff;long units=0;
            for(int cursor=unicode?2:0;cursor<bytes.Length;)
            {int scalar=SourceNavigationScalar(c,bytes,ref cursor,unicode);units=checked(units+(scalar>0xffff?2:1));}
            long charged=checked(3L*units);budget.Work(charged,c.Origin);
            if(charged>c.Limits.Annotations.MaxAnnotationTextBytes-c.AnnotationTextBytes)throw budget.Limit("MaxAnnotationTextBytes",c.Origin);
            c.AnnotationTextBytes+=charged;
            return SourceNavigationText(c,value,name);
        }
        string DecodeName(Value value)=>value is Name?DecodeText(value,true):throw AnnotationMalformed(c.Origin);
        async ValueTask<string?> String(string key)
        {var value=await Get(key).ConfigureAwait(false);return value is null?null:DecodeText(value);}
        async ValueTask<string?> OptionalName(string key)
        {var value=await Get(key).ConfigureAwait(false);return value is null?null:DecodeName(value);}
        async ValueTask<PdfAnnotationColor?> Color(string key)
        {
            var value=await Get(key).ConfigureAwait(false);if(value is null)return null;
            if(value is not Array a||a.Items.Count is not(0 or 1 or 3 or 4))throw AnnotationMalformed(c.Origin);
            c.Reserve(checked(256L+8L*a.Items.Count),true);var owned=new double[a.Items.Count];
            for(int i=0;i<owned.Length;i++)
            {owned[i]=ReadNumber(await c.Resolve(a.Items[i]).ConfigureAwait(false));if(owned[i] is <0 or >1)throw AnnotationMalformed(c.Origin);}
            return new(owned,true);
        }
        void EndingEdition(string name)
        {
            Node();if(name is "Butt" or "ROpenArrow" or "RClosedArrow")RequireEdition(5,c.Origin);
            else if(name=="Slash")RequireEdition(6,c.Origin);
        }
        bool UsableNormal()
        {
            Node();var appearance=common.Appearance;if(!appearance.HasNormal)return false;
            if(!appearance.NormalIsStateDictionary)return true;if(appearance.AppearanceState is not { } selected)return false;
            foreach(string state in appearance.NormalStates)
            {budget.Work(checked(1L+state.Length+selected.Length),c.Origin);if(state==selected)return true;}
            return false;
        }
        async ValueTask Reject(string key,int minor,string boundary)
        {
            if(await Get(key).ConfigureAwait(false) is not { } value)return;
            if(value is not Dictionary)throw AnnotationMalformed(c.Origin);RequireEdition(minor,c.Origin);throw Boundary(boundary);
        }
        PdfException Boundary(string label)
        {var error=AnnotationUnsupported(c.Origin);error.Data["PdfLibrary.UnsupportedBoundary"]=label;return error;}
    }

    private bool SourceLineAnnotationKey(byte[] key)=>
        Matches(key,"Type")||Matches(key,"Subtype")||Matches(key,"Rect")||Matches(key,"Contents")||Matches(key,"P")||Matches(key,"NM")||Matches(key,"M")||Matches(key,"F")
        ||Matches(key,"C")||Matches(key,"Border")||Matches(key,"BS")||Matches(key,"OC")||Matches(key,"AP")||Matches(key,"AS")||Matches(key,"StructParent")
        ||Matches(key,"T")||Matches(key,"Subj")||Matches(key,"CreationDate")||Matches(key,"RC")||Matches(key,"DS")||Matches(key,"CA")||Matches(key,"Popup")||Matches(key,"IRT")||Matches(key,"RT")||Matches(key,"IT")
        ||Matches(key,"L")||Matches(key,"LE")||Matches(key,"IC")||Matches(key,"LL")||Matches(key,"LLE")||Matches(key,"LLO")||Matches(key,"Cap")||Matches(key,"CP")||Matches(key,"CO")||Matches(key,"RD")
        ||Matches(key,"Measure")||Matches(key,"ExData")||Matches(key,"BE")
        ||sanitizationActionsSelected&&(Matches(key,"AA")||Matches(key,"A"));
}
