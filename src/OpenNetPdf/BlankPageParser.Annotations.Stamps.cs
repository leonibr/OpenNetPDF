namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private async ValueTask<PdfStampAnnotationInfo> ReadSourceStampAnnotation(SourceNavigationContext c,Dictionary d,
        PdfAnnotationCommonInfo common,int? popup,int? reply,string? rc,string? ds,double? opacity)
    {
        c.Reserve(1024);
        try
        {
            RequireEdition(3,c.Origin);
            Coordinate(common.Rectangle.Left);Coordinate(common.Rectangle.Bottom);Coordinate(common.Rectangle.Right);Coordinate(common.Rectangle.Top);
            foreach(var entry in d.Items)
            {Node();if(!SourceStampAnnotationKey(entry.Key)&&await c.Resolve(entry.Value).ConfigureAwait(false) is not Null)throw AnnotationUnsupported(c.Origin);}
            string? name=await OptionalName("Name").ConfigureAwait(false),author=await String("T").ConfigureAwait(false),
                subject=await String("Subj").ConfigureAwait(false),created=await String("CreationDate").ConfigureAwait(false),
                replyType=await OptionalName("RT").ConfigureAwait(false),intent=await OptionalName("IT").ConfigureAwait(false);
            if(subject is not null||created is not null||replyType is not null||reply is not null)RequireEdition(5,c.Origin);
            if(intent is not null)RequireEdition(6,c.Origin);
            PdfAnnotationColor? color=null;
            if(await Get("C").ConfigureAwait(false) is { } value)
            {
                if(value is not Array a||a.Items.Count is not(0 or 1 or 3 or 4))throw AnnotationMalformed(c.Origin);
                c.Reserve(checked(256L+8L*a.Items.Count),true);var owned=new double[a.Items.Count];
                for(int i=0;i<owned.Length;i++)
                {owned[i]=ReadNumber(await c.Resolve(a.Items[i]).ConfigureAwait(false));if(owned[i] is <0 or >1)throw AnnotationMalformed(c.Origin);}
                color=new(owned,true);
            }
            c.Reserve(512,true);return new(common,author,subject,created,rc,ds,opacity,color,name,popup,reply,replyType,intent);
        }
        catch(PdfException error)when(error.FeatureId=="PDF-022"&&error.Code is "MalformedInput" or "UnsupportedFeature")
        {
            var translated=new PdfException(error.Code,budget.OperationName,featureId:"PDF-043",sourceOffset:error.SourceOffset??c.Origin);
            if(error.Data.Contains("PdfLibrary.CleanupFailed"))translated.Data["PdfLibrary.CleanupFailed"]=true;throw translated;
        }
        void Node(){budget.Work(1,c.Origin);if(++c.AnnotationNodes>c.Limits.Annotations.MaxAnnotationNodes)throw budget.Limit("MaxAnnotationNodes",c.Origin);}
        void Coordinate(double n){Node();if(!double.IsFinite(n))throw AnnotationMalformed(c.Origin);if(n is < -1_000_000 or >1_000_000)throw AnnotationUnsupported(c.Origin);}
        async ValueTask<Value?> Get(string key){Node();return await SourceNavigationOptional(c,d,key).ConfigureAwait(false);}
        double ReadNumber(Value value)
        {Node();if(value is not Number n)throw AnnotationMalformed(c.Origin);double result=n.Integer is { } i?i:n.Real;if(!double.IsFinite(result))throw AnnotationMalformed(c.Origin);return result;}
        string Decode(Value value,bool name=false)
        {
            Node();byte[] bytes=value switch{Text t when !name=>t.Bytes,Name n when name=>n.Bytes,_=>throw AnnotationMalformed(c.Origin)};
            bool unicode=!name&&bytes.Length>=2&&bytes[0]==0xfe&&bytes[1]==0xff;long units=0;
            for(int cursor=unicode?2:0;cursor<bytes.Length;)
            {int scalar=SourceNavigationScalar(c,bytes,ref cursor,unicode);units=checked(units+(scalar>0xffff?2:1));}
            long text=checked(3L*units);budget.Work(text,c.Origin);
            if(text>c.Limits.Annotations.MaxAnnotationTextBytes-c.AnnotationTextBytes)throw budget.Limit("MaxAnnotationTextBytes",c.Origin);
            c.AnnotationTextBytes+=text;return SourceNavigationText(c,value,name);
        }
        async ValueTask<string?> OptionalName(string key){var value=await Get(key).ConfigureAwait(false);return value is null?null:Decode(value,true);}
        async ValueTask<string?> String(string key){var value=await Get(key).ConfigureAwait(false);return value is null?null:Decode(value);}
    }
    private bool SourceStampAnnotationKey(byte[] key)=>Matches(key,"Type")||Matches(key,"Subtype")||Matches(key,"Rect")||Matches(key,"Contents")
        ||Matches(key,"P")||Matches(key,"NM")||Matches(key,"M")||Matches(key,"F")||Matches(key,"C")||Matches(key,"Border")||Matches(key,"BS")||Matches(key,"OC")||Matches(key,"AP")||Matches(key,"AS")||Matches(key,"StructParent")
        ||Matches(key,"T")||Matches(key,"Subj")||Matches(key,"CreationDate")||Matches(key,"RC")||Matches(key,"DS")||Matches(key,"CA")||Matches(key,"Popup")||Matches(key,"IRT")||Matches(key,"RT")||Matches(key,"IT")||Matches(key,"Name")
        ||sanitizationActionsSelected&&(Matches(key,"AA")||Matches(key,"A"));
}
