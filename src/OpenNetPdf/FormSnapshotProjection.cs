namespace OpenNetPdf;

internal static class FormSnapshotProjection
{
    internal static PdfFormFieldInfo Field(PdfFormFieldInfo field,int index,string n,PdfFormWidgetInfo[] w,Action<long> reserve,Action<long> charge,byte[]? appearance=null)
    {
        reserve(512);string? alt=field.AlternateName,map=field.MappingName;uint f=(uint)field.Flags;
        return field switch
        {
            PdfTextFieldInfo x=>new PdfTextFieldInfo(index,n,alt,map,f,w,x.Value,x.DefaultValue,x.MaximumLength,x.RichText,appearance is null?Copy(x.DefaultAppearance):Copy(appearance),x.Quadding,x.ValueRedacted,x.DefaultValueRedacted,x.RichTextRedacted),
            PdfCheckBoxFieldInfo x=>new PdfCheckBoxFieldInfo(index,n,alt,map,f,w,x.Value,x.DefaultValue),
            PdfRadioFieldInfo x=>new PdfRadioFieldInfo(index,n,alt,map,f,w,x.Value,x.DefaultValue),
            PdfPushButtonFieldInfo=>new PdfPushButtonFieldInfo(index,n,alt,map,f,w),
            PdfComboBoxFieldInfo x=>new PdfComboBoxFieldInfo(index,n,alt,map,f,w,Copy(x.Options),x.Value,x.DefaultValue,appearance is null?Copy(x.DefaultAppearance):Copy(appearance),x.Quadding),
            PdfListBoxFieldInfo x=>new PdfListBoxFieldInfo(index,n,alt,map,f,w,Copy(x.Options),x.Value is null?null:Copy(x.Value),x.DefaultValue is null?null:Copy(x.DefaultValue),Copy(x.SelectedIndexes),Copy(x.DefaultSelectedIndexes),x.TopIndex,appearance is null?Copy(x.DefaultAppearance):Copy(appearance),x.Quadding),
            PdfUnsignedSignatureFieldInfo=>new PdfUnsignedSignatureFieldInfo(index,n,alt,map,f,w),_=>throw new InvalidOperationException()
        };
        T[] Copy<T>(IReadOnlyList<T> input){reserve(128L+16L*input.Count);var result=new T[input.Count];for(int i=0;i<result.Length;i++){charge(1);result[i]=input[i];}return result;}
    }
    internal static PdfFormWidgetInfo Widget(PdfFormWidgetInfo source,int page,PdfPageBox? rectangle,Action<long> reserve,Action<long> charge,string? optionalContentId=null,bool replaceOptionalContent=false)
    {
        reserve(512L+16L*source.NormalAppearanceStates.Count);var states=new string[source.NormalAppearanceStates.Count];
        for(int i=0;i<states.Length;i++){charge(1);states[i]=source.NormalAppearanceStates[i];}
        var b=rectangle??source.Rectangle;
        return new(page,new(b.Left,b.Bottom,b.Right,b.Top),source.Flags,source.Rotation,source.AppearanceState,states,source.HasNormalAppearance,source.NormalAppearanceIsStateDictionary,source.Caption,source.RolloverCaption,source.DownCaption,source.OnStateName,source.ExportValue,replaceOptionalContent?optionalContentId:source.OptionalContentId);
    }
}
