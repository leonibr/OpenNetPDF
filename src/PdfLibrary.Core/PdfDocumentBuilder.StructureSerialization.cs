namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private void EmitStructureCatalog(StructureSavePlan? plan, TextFragment emit, Action<long> work, bool record = false)
    {
        if (plan is null) return;
        EmitStructureReferenceField(" /StructTreeRoot ", plan.RootObject, emit, work, record);
        if (plan.Language is { } language) { emit(" /Lang "); EmitNavigationText(language, false, emit, work); }
        if (plan.MarkInfo is { } mark)
        {
            emit(" /MarkInfo <<"); Flag(" /Marked ", mark.Marked); Flag(" /Suspects ", mark.Suspects);
            Flag(" /UserProperties ", mark.UserProperties); emit(" >>");
        }
        void Flag(string key, bool? value) { work(1); if (value is { } flag) { emit(key); emit(flag ? "true" : "false"); } }
    }

    private void EmitStructurePage(StructureSavePlan? plan, Page page, TextFragment emit, Action<long> work)
    {
        work(1); if (plan?.PageKeys is null || !plan.PageKeys.TryGetValue(page, out int key)) return;
        emit(" /StructParents "); EmitNavigationInteger(key, emit, work);
    }

    private static int StructureObjectCount(StructureSavePlan plan) => checked(2 + plan.Elements.Length + (plan.IdTreeObject == 0 ? 0 : 1)+plan.AttributeObjects.Length);

    private void PreflightStructureObjects(StructureSavePlan? plan, Action<long> work)
    {
        if (plan is null) return;
        for (int slot = 0; slot < plan.ObjectBytes.Length; slot++)
        {
            work(1); long bytes = 0; EmitStructureObject(plan, slot, Count, work); plan.ObjectBytes[slot] = bytes;
            void Count(ReadOnlySpan<char> fragment) { work(fragment.Length); bytes = checked(bytes + fragment.Length); }
        }
    }

    private void EmitStructureObjects(StructureSavePlan? plan, long[] offsets, Func<long> position, TextFragment emit, Action<long> work)
    {
        if (plan is null) return;
        for (int slot = 0; slot < plan.ObjectBytes.Length; slot++)
        {
            work(1); int number = checked(plan.RootObject + slot); offsets[number] = position();
            EmitStructureObject(plan, slot, emit, work, record: true);
            if (position() - offsets[number] != plan.ObjectBytes[slot]) throw new InvalidOperationException("Structure object inventory mismatch.");
        }
    }

    private void EmitStructureObject(StructureSavePlan plan, int slot, TextFragment emit, Action<long> work, bool record = false)
    {
        int attributeSlot=slot-(2+plan.Elements.Length+(plan.IdTreeObject==0?0:1));
        if(attributeSlot>=0)
        {
            var attribute=plan.AttributeObjects[attributeSlot];EmitStructureObjectStart(attribute.Object,emit,work,record);
            EmitStructureAttributeFragments(attribute.Body,emit,work,record);emit("\nendobj\n");return;
        }
        EmitStructureObjectStart(checked(plan.RootObject + slot), emit, work, record); emit("<<");
        if (slot == 0)
        {
            emit(" /Type /StructTreeRoot /K [");
            foreach (int root in plan.Roots) { work(1); Reference(root); } emit(" ]");
            EmitStructureReferenceField(" /ParentTree ", plan.ParentTreeObject, emit, work, record);
            emit(" /ParentTreeNextKey "); EmitNavigationInteger(plan.Pages.Length+plan.Objects.Length, emit, work);
            EmitStructureReferenceField(" /IDTree ", plan.IdTreeObject, emit, work, record);
            if (plan.Roles.Length != 0)
            {
                emit(" /RoleMap <<");
                foreach (var role in plan.Roles) { work(1); emit(" "); EmitStructureName(role.Role, emit, work); emit(" "); EmitStructureName(role.Target, emit, work); }
                emit(" >>");
            }
            EmitStructureAttributeFragments(plan.ClassMapMetadata,emit,work,record);
        }
        else if (slot <= plan.Elements.Length)
        {
            var element = plan.Elements[slot - 1]; var metadata = element.Metadata;
            emit(" /Type /StructElem /S "); EmitStructureName(metadata.Role, emit, work);
            EmitStructureReferenceField(" /P ", element.ParentObject, emit, work, record);
            EmitStructureReferenceField(" /Pg ", element.PageObject, emit, work, record);
            Text(" /T ", metadata.Title); Text(" /Lang ", metadata.Language); Text(" /Alt ", metadata.AlternateDescription);
            Text(" /ActualText ", metadata.ActualText); Text(" /E ", metadata.ExpandedText);
            if (metadata.ElementId is { } id) { emit(" /ID "); EmitStructureBytes(id, emit, work); }
            EmitStructureAttributeFragments(element.AttributeMetadata,emit,work,record);
            emit(" /K [");
            foreach (var child in element.Children)
            {
                work(1);
                if (child.ElementObject != 0) Reference(child.ElementObject);
                else if(child.ObjectTarget!=0)
                {emit(" << /Type /OBJR");EmitStructureReferenceField(" /Pg ",child.PageObject,emit,work,record);EmitStructureReferenceField(" /Obj ",child.ObjectTarget,emit,work,record);emit(" >>");}
                else
                {
                    emit(" << /Type /MCR"); EmitStructureReferenceField(" /Pg ", child.PageObject, emit, work, record);
                    EmitStructureReferenceField(" /Stm ", child.StreamObject, emit, work, record);
                    EmitStructureReferenceField(" /StmOwn ", child.StreamOwnerObject, emit, work, record);
                    emit(" /MCID "); EmitNavigationInteger(child.Mcid, emit, work); emit(" >>");
                }
            }
            emit(" ]");
        }
        else if (checked(plan.RootObject + slot) == plan.ParentTreeObject)
        {
            emit(" /Nums [");
            foreach (var page in plan.Pages)
            {
                work(1); emit(" "); EmitNavigationInteger(page.Key, emit, work); emit(" [");
                foreach (int parent in page.Parents) { work(1); if (parent == 0) emit(" null"); else Reference(parent); }
                emit(" ]");
            }
            foreach(var obj in plan.Objects){work(1);emit(" ");EmitNavigationInteger(obj.Key,emit,work);Reference(obj.ParentObject);}
            emit(" ]");
        }
        else
        {
            emit(" /Names [");
            foreach (int index in plan.IdOrder)
            { work(1); var element = plan.Elements[index]; emit(" "); EmitStructureBytes(element.Metadata.ElementId!, emit, work); Reference(element.Object); }
            emit(" ]");
        }
        emit(" >>\nendobj\n");
        void Reference(int number) { emit(" "); EmitStructureReference(number, emit, work, record); emit(" 0 R"); }
        void Text(string key, string? value) { if (value is not null) { emit(key); EmitNavigationText(value, false, emit, work); } }
    }

    private void EmitStructureBytes(byte[] bytes, TextFragment emit, Action<long> work)
    {
        if(TryEmitEncryptedBytes(bytes,emit,work))return;
        Span<char> buffer = stackalloc char[256]; emit("<");
        for (int at = 0; at < bytes.Length;)
        {
            int count = Math.Min(128, bytes.Length - at); work(count);
            int length = FormatStructureBytes(bytes.AsSpan(at, count), buffer); emit(buffer[..length]); at += count;
        }
        emit(">");
    }

    private void EmitStructureName(string name, TextFragment emit, Action<long> work)
    {
        Span<char> buffer = stackalloc char[256]; emit("/");
        for (int at = 0; at < name.Length;)
        {
            int count = Math.Min(64, name.Length - at); work(count);
            int length = FormatStructureName(name.AsSpan(at, count), buffer); emit(buffer[..length]); at += count;
        }
    }

    private static int FormatStructureBytes(ReadOnlySpan<byte> bytes, Span<char> output)
    {
        const string hex = "0123456789ABCDEF"; int at = 0;
        foreach (byte b in bytes) { output[at++] = hex[b >> 4]; output[at++] = hex[b & 15]; } return at;
    }

    private static int FormatStructureName(ReadOnlySpan<char> name, Span<char> output)
    {
        const string hex = "0123456789ABCDEF"; int at = 0;
        foreach (char b in name)
        {
            if (b > 255) throw new InvalidOperationException("A retained PDF name is not byte preserving.");
            if (b is >= '!' and <= '~' && b is not ('#' or '%' or '(' or ')' or '/' or '<' or '>' or '[' or ']' or '{' or '}')) output[at++] = b;
            else { output[at++] = '#'; output[at++] = hex[b >> 4]; output[at++] = hex[b & 15]; }
        }
        return at;
    }
}
