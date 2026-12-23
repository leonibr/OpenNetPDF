namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private async ValueTask<Dictionary?> FormDefaultResources(FormContext c,Dictionary form)
    {
        if(!TryGet(form,"DR",out var raw)||raw is Null)return null;
        var resources=await FormNonstreamDictionary(c,raw).ConfigureAwait(false);
        foreach(var category in resources.Items)
        {
            c.Node();if(!Matches(category.Key,"Font"))
            {if(await c.Resolve(category.Value).ConfigureAwait(false) is not Null)throw FormUnsupported(c.Origin);continue;}
            var fonts=await FormNonstreamDictionary(c,category.Value).ConfigureAwait(false);
            foreach(var entry in fonts.Items)
            {
                c.Node();_ = await FormText(c,new Name(entry.Key),true).ConfigureAwait(false);
                var font=await FormNonstreamDictionary(c,entry.Value).ConfigureAwait(false);
                if(FormStandardFont(c,font))continue;
                // Full font admission stays exactly the existing content/font
                // contract. This role does not create a permissive cache hit.
                if(c.Asynchronous)
                {
                    var dispatcher=CreateAsyncReplayDispatcher();Exception? primary=null;
                    try{_=await ReadAsyncSimpleTextFont(font,dispatcher).ConfigureAwait(false);}
                    catch(Exception e){primary=e;throw;}
                    finally{try{await dispatcher.CloseAsync(primary).ConfigureAwait(false);}catch(Exception) when(primary is not null){MarkAsyncDecoderCleanupFailed(primary);}}
                }
                else _=ReadSimpleTextFont(font);
                if(importCopier is not null)
                {
                    c.Reserve(512);var one=new SortedDictionary<byte[],Value>(fonts.Items.Comparer){{entry.Key,entry.Value}};
                    var full=new SortedDictionary<byte[],Value>(resources.Items.Comparer){{"Font"u8.ToArray(),new Dictionary(one)}};
                    if(c.Asynchronous)await importCopier.AdmitFontsAsync(new Dictionary(full)).ConfigureAwait(false);else importCopier.AdmitFonts(new Dictionary(full));
                }
            }
        }
        return resources;
    }
    private async ValueTask<Dictionary> FormNonstreamDictionary(FormContext c,Value raw)
    {
        c.Node();
        if(raw is Reference reference)
        {
            var header=c.Asynchronous?await ReadImportObjectAsync(reference).ConfigureAwait(false):ReadImportObject(reference);
            if(header.Stream)throw FormMalformed(c.Origin);raw=header.Value;
        }
        return raw as Dictionary??throw FormMalformed(c.Origin);
    }
    private bool FormStandardFont(FormContext c,Dictionary font)
    {
        c.Node(font.Items.Count);
        foreach(string key in new[]{"Type","Subtype"})
            if(!TryGet(font,key,out var value)||value is not Name)throw FormMalformed(c.Origin);
        if(!TryGet(font,"Type",out var type)||type is not Name tn||!Matches(tn.Bytes,"Font"))throw FormMalformed(c.Origin);
        if(!TryGet(font,"Subtype",out var sub)||sub is not Name sn)throw FormMalformed(c.Origin);
        if(!Matches(sn.Bytes,"Type1"))return false;
        if(!TryGet(font,"BaseFont",out var baseFont)||baseFont is not Name name)throw FormMalformed(c.Origin);
        string[] faces=["Courier","Courier-Bold","Courier-Oblique","Courier-BoldOblique","Helvetica","Helvetica-Bold","Helvetica-Oblique","Helvetica-BoldOblique","Times-Roman","Times-Bold","Times-Italic","Times-BoldItalic","Symbol","ZapfDingbats"];
        bool standard=false,symbol=false;
        foreach(string face in faces){c.Work(face.Length+name.Bytes.Length);if(Matches(name.Bytes,face)){standard=true;symbol=face is "Symbol" or "ZapfDingbats";break;}}
        if(!standard)return false;
        foreach(var pair in font.Items)
        {c.Work();if(!Matches(pair.Key,"Type")&&!Matches(pair.Key,"Subtype")&&!Matches(pair.Key,"BaseFont")&&!Matches(pair.Key,"Encoding"))return false;}
        if(TryGet(font,"Encoding",out var encoding))
        {
            if(symbol || encoding is not Name en || !(Matches(en.Bytes,"WinAnsiEncoding")||Matches(en.Bytes,"MacRomanEncoding")||Matches(en.Bytes,"StandardEncoding")))return false;
        }
        foreach(var pair in font.Items){c.Work();if(pair.Value is Name value)c.Text(value.Bytes.Length);}
        return true;
    }
    private async ValueTask FormContentFonts(FormContext c,Dictionary? resources)
    {
        if(resources is null||!TryGet(resources,"Font",out var raw)||raw is Null)return;
        var fonts=await FormNonstreamDictionary(c,raw).ConfigureAwait(false);
        foreach(var entry in fonts.Items)
        {
            c.Node();var font=await FormNonstreamDictionary(c,entry.Value).ConfigureAwait(false);
            if(c.Asynchronous)
            {
                var dispatcher=CreateAsyncReplayDispatcher();Exception? primary=null;
                try{_=await ReadAsyncSimpleTextFont(font,dispatcher).ConfigureAwait(false);}
                catch(Exception e){primary=e;throw;}
                finally{try{await dispatcher.CloseAsync(primary).ConfigureAwait(false);}catch(Exception) when(primary is not null){MarkAsyncDecoderCleanupFailed(primary);}}
            }
            else _=ReadSimpleTextFont(font);
        }
    }
}
