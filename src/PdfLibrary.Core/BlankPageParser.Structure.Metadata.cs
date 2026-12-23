namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private byte[] StructureBytes(StructureContext c,byte[] source)
    {
        c.Text(source.Length);var copy=c.Array<byte>(source.Length,1);
        for(int i=0;i<copy.Length;i++){c.Work();copy[i]=source[i];}return copy;
    }
    private string StructureName(StructureContext c,Name name)
    {
        if(name.Bytes.Length>System.Array.MaxLength/sizeof(char))throw budget.Limit("MaxAccountedStorageBytes",c.Origin);
        long utf8=0;foreach(byte b in name.Bytes){c.Work();utf8+=b<128?1:2;}c.Text(utf8);
        c.Reserve(64L+2L*name.Bytes.Length);
        return string.Create(name.Bytes.Length,(name.Bytes,c),static(span,state)=>
        {for(int i=0;i<span.Length;i++){state.c.Work();span[i]=(char)state.Bytes[i];}});
    }
    private async ValueTask<string?> StructureOptionalText(StructureContext c,Dictionary dictionary,string key)
    {
        var raw=await c.Get(dictionary,key).ConfigureAwait(false);if(raw is null)return null;
        if(raw is not Text text)throw StructureMalformed(c.Origin);return StructureText(c,text.Bytes);
    }
    private string StructureText(StructureContext c,byte[] bytes)
    {
        bool unicode=bytes.Length>=2&&bytes[0]==254&&bytes[1]==255;long utf8=0;int units=0;
        for(int at=unicode?2:0;at<bytes.Length;)
        {int scalar=Scalar(ref at);units+=scalar>65535?2:1;utf8+=scalar<128?1:scalar<2048?2:scalar<65536?3:4;}
        c.Text(utf8);if(units>System.Array.MaxLength/sizeof(char))throw budget.Limit("MaxAccountedStorageBytes",c.Origin);
        var chars=c.Array<char>(units,sizeof(char));int write=0;
        for(int at=unicode?2:0;at<bytes.Length;)
        {
            int scalar=Scalar(ref at);if(scalar<=65535)chars[write++]=(char)scalar;
            else{scalar-=65536;chars[write++]=(char)(0xd800+(scalar>>10));chars[write++]=(char)(0xdc00+(scalar&1023));}
        }
        c.Reserve(64L+2L*units);c.Work(units);return new string(chars);
        int Scalar(ref int at)
        {
            c.Work();if(!unicode)
            {if(!PdfDocEncodingData.TryDecode(bytes[at++],out char ch))throw StructureUnsupported(c.Origin);return ch;}
            if(at>bytes.Length-2)throw StructureMalformed(c.Origin);int first=(bytes[at]<<8)|bytes[at+1];at+=2;
            if(first is >=0xdc00 and <=0xdfff)throw StructureMalformed(c.Origin);
            if(first is <0xd800 or >0xdbff)return first;
            if(at>bytes.Length-2)throw StructureMalformed(c.Origin);int second=(bytes[at]<<8)|bytes[at+1];at+=2;
            if(second is <0xdc00 or >0xdfff)throw StructureMalformed(c.Origin);return 65536+((first-0xd800)<<10)+second-0xdc00;
        }
    }
    private int StructureCompare(StructureContext c,byte[] left,byte[] right)
    {
        for(int i=0;i<Math.Min(left.Length,right.Length);i++){c.Work();int comparison=left[i].CompareTo(right[i]);if(comparison!=0)return comparison;}
        c.Work();return left.Length.CompareTo(right.Length);
    }

    private async ValueTask StructureRoles(SourceStructureData data)
    {
        var c=data.Context;c.Reserve(128);data.RoleIndex=new(new StructureByteComparer(this,c));
        var raw=await c.Get(data.Root,"RoleMap").ConfigureAwait(false);if(raw is null)return;
        if(raw is not Dictionary dictionary)throw StructureMalformed(c.Origin);
        foreach(var pair in dictionary.Items)
        {
            c.Node();if(await c.Resolve(pair.Value).ConfigureAwait(false) is not Name mapped)throw StructureMalformed(c.Origin);
            byte[] role=StructureBytes(c,pair.Key),target=StructureBytes(c,mapped.Bytes);
            c.Reserve(128);data.RoleIndex.Add(role,target);
            c.Add(data.NativeRoles,(role,target));c.Reserve(96);
            c.Add(data.Roles,new PdfStructureRoleMapping(StructureName(c,new Name(role)),StructureName(c,new Name(target))));
        }
    }
    private string? StructureResolveRole(SourceStructureData data,Name stored,int elementIndex)
    {
        var c=data.Context;c.Reserve(64);var visited=new List<byte[]>();byte[] current=stored.Bytes;bool original=true;
        while(true)
        {
            c.Depth(visited.Count+1);c.Node();string role=StructureName(c,new Name(current));bool standard=StructureStandardRole(role);
            // Only the original standard name can be redefined in 1.5+. Once
            // a mapped target is recognized, that target terminates resolution.
            if(standard&&(!original||VersionInfo?.EffectiveVersion is {Major:1,Minor:<5}))return role;
            foreach(var prior in visited)if(StructureCompare(c,prior,current)==0)return StructureUnsupportedRole(data,elementIndex);
            c.Add(visited,current);data.RoleIndex.TryGetValue(current,out byte[]? next);
            if(next is not null){current=next;original=false;continue;}
            if(standard)return role;
            return StructureUnsupportedRole(data,elementIndex);
        }
    }
    private string? StructureUnsupportedRole(SourceStructureData data,int elementIndex)
    {
        if(StructureInspectionDiagnostics is { } diagnostics)
        {
            data.HasUnresolvedRole=true;
            diagnostics.AddContent(data.Context,new PdfStructureInspectionFinding(
                PdfStructureInspectionFindingCode.UnsupportedStructureRole,ExpectedElementIndex:elementIndex),
                -1,elementIndex,elementIndex);
            return null;
        }
        var error=StructureUnsupported(data.Context.Origin);
        error.StructureInspectionFinding=new PdfStructureInspectionFinding(
            PdfStructureInspectionFindingCode.UnsupportedStructureRole,ExpectedElementIndex:elementIndex);
        throw error;
    }
    private static bool StructureStandardRole(string role)=>role is "Document" or "Part" or "Art" or "Sect" or "Div" or "BlockQuote" or "Caption" or "TOC" or "TOCI" or "Index" or "NonStruct" or "Private"
        or "P" or "H" or "H1" or "H2" or "H3" or "H4" or "H5" or "H6" or "L" or "LI" or "Lbl" or "LBody" or "Table" or "TR" or "TH" or "TD" or "THead" or "TBody" or "TFoot"
        or "Span" or "Quote" or "Note" or "Reference" or "BibEntry" or "Code" or "Link" or "Annot" or "Ruby" or "RB" or "RT" or "RP" or "Warichu" or "WT" or "WP" or "Figure" or "Formula" or "Form";
}
