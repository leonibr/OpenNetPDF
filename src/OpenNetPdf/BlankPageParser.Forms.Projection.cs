namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private bool FormEquivalent(FormContext c,PdfFormFieldInfo a,PdfFormFieldInfo b)
    {
        c.Work(a.FullName.Length+b.FullName.Length);
        foreach(var field in new[]{a,b})
        {
            c.Work((field.AlternateName?.Length??0)+(field.MappingName?.Length??0));
            c.Work(field switch
            {
                PdfTextFieldInfo x=>(long)(x.Value?.Length??0)+(x.DefaultValue?.Length??0)+(x.RichText?.Xml.Length??0)+(x.RichText?.DefaultStyle.Length??0),
                PdfCheckBoxFieldInfo x=>(long)(x.Value?.Length??0)+(x.DefaultValue?.Length??0),
                PdfRadioFieldInfo x=>(long)(x.Value?.Length??0)+(x.DefaultValue?.Length??0),
                PdfComboBoxFieldInfo x=>(long)(x.Value?.Length??0)+(x.DefaultValue?.Length??0),_=>0L
            });
        }
        if(a.GetType()!=b.GetType()||a.Flags!=b.Flags||a.AlternateName!=b.AlternateName||a.MappingName!=b.MappingName)return false;
        return (a,b) switch
        {
            (PdfTextFieldInfo x,PdfTextFieldInfo y)=>x.Value==y.Value&&x.DefaultValue==y.DefaultValue&&x.ValueRedacted==y.ValueRedacted&&x.DefaultValueRedacted==y.DefaultValueRedacted&&x.RichTextRedacted==y.RichTextRedacted&&x.MaximumLength==y.MaximumLength&&x.RichText==y.RichText&&x.Quadding==y.Quadding&&Same(x.DefaultAppearance,y.DefaultAppearance),
            (PdfCheckBoxFieldInfo x,PdfCheckBoxFieldInfo y)=>x.Value==y.Value&&x.DefaultValue==y.DefaultValue,
            (PdfRadioFieldInfo x,PdfRadioFieldInfo y)=>x.Value==y.Value&&x.DefaultValue==y.DefaultValue,
            (PdfComboBoxFieldInfo x,PdfComboBoxFieldInfo y)=>x.Value==y.Value&&x.DefaultValue==y.DefaultValue&&x.Editable==y.Editable&&x.Quadding==y.Quadding&&Same(x.Options,y.Options)&&Same(x.DefaultAppearance,y.DefaultAppearance),
            (PdfListBoxFieldInfo x,PdfListBoxFieldInfo y)=>x.MultiSelect==y.MultiSelect&&x.TopIndex==y.TopIndex&&x.Quadding==y.Quadding&&Same(x.Options,y.Options)&&Same(x.Value,y.Value)&&Same(x.DefaultValue,y.DefaultValue)&&Same(x.SelectedIndexes,y.SelectedIndexes)&&Same(x.DefaultSelectedIndexes,y.DefaultSelectedIndexes)&&Same(x.DefaultAppearance,y.DefaultAppearance),
            (PdfPushButtonFieldInfo,PdfPushButtonFieldInfo)=>true,(PdfUnsignedSignatureFieldInfo,PdfUnsignedSignatureFieldInfo)=>true,_=>false
        };
        bool Same<T>(IReadOnlyList<T>? x,IReadOnlyList<T>? y)
        {
            if(x is null||y is null)return x is null&&y is null;if(x.Count!=y.Count)return false;
            for(int i=0;i<x.Count;i++)
            {
                c.Work();
                if(x[i] is string sx && y[i] is string sy)c.Work(sx.Length+sy.Length);
                else if(x[i] is PdfFormChoiceOption ox && y[i] is PdfFormChoiceOption oy)c.Work((long)ox.ExportValue.Length+ox.DisplayText.Length+oy.ExportValue.Length+oy.DisplayText.Length);
                if(!EqualityComparer<T>.Default.Equals(x[i],y[i]))return false;
            }
            return true;
        }
    }
    private PdfFormFieldInfo FormMerge(FormContext c,PdfFormFieldInfo a,PdfFormFieldInfo b)
    {
        c.Reserve(384L+16L*(a.Widgets.Count+b.Widgets.Count));var w=new PdfFormWidgetInfo[a.Widgets.Count+b.Widgets.Count];
        for(int i=0;i<a.Widgets.Count;i++){c.Work();w[i]=a.Widgets[i];}for(int i=0;i<b.Widgets.Count;i++){c.Work();w[a.Widgets.Count+i]=b.Widgets[i];}
        int index=a.HierarchyIndex;string n=a.FullName;string? alt=a.AlternateName,map=a.MappingName;uint f=(uint)a.Flags;
        return a switch
        {
            PdfTextFieldInfo x=>new PdfTextFieldInfo(index,n,alt,map,f,w,x.Value,x.DefaultValue,x.MaximumLength,x.RichText,Copy(x.DefaultAppearance),x.Quadding,x.ValueRedacted,x.DefaultValueRedacted,x.RichTextRedacted),
            PdfCheckBoxFieldInfo x=>new PdfCheckBoxFieldInfo(index,n,alt,map,f,w,x.Value,x.DefaultValue),
            PdfRadioFieldInfo x=>new PdfRadioFieldInfo(index,n,alt,map,f,w,x.Value,x.DefaultValue),
            PdfPushButtonFieldInfo=>new PdfPushButtonFieldInfo(index,n,alt,map,f,w),
            PdfComboBoxFieldInfo x=>new PdfComboBoxFieldInfo(index,n,alt,map,f,w,Copy(x.Options),x.Value,x.DefaultValue,Copy(x.DefaultAppearance),x.Quadding),
            PdfListBoxFieldInfo x=>new PdfListBoxFieldInfo(index,n,alt,map,f,w,Copy(x.Options),x.Value is null?null:Copy(x.Value),x.DefaultValue is null?null:Copy(x.DefaultValue),Copy(x.SelectedIndexes),Copy(x.DefaultSelectedIndexes),x.TopIndex,Copy(x.DefaultAppearance),x.Quadding),
            PdfUnsignedSignatureFieldInfo=>new PdfUnsignedSignatureFieldInfo(index,n,alt,map,f,w),_=>throw new InvalidOperationException()
        };
        T[] Copy<T>(IReadOnlyList<T> input){c.Reserve(128L+16L*input.Count);var result=new T[input.Count];for(int i=0;i<result.Length;i++){c.Work();result[i]=input[i];}return result;}
    }
}
