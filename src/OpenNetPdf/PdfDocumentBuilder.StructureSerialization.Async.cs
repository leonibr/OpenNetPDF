namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private async ValueTask WriteStructureCatalogAsync(StructureSavePlan? plan, BlankAsyncWriter writer)
    {
        if (plan is null) return;
        await WriteStructureReferenceFieldAsync(" /StructTreeRoot ", plan.RootObject, writer).ConfigureAwait(false);
        if (plan.Language is { } language) { await WriteAsyncLiteral(writer, " /Lang ").ConfigureAwait(false); await WriteNavigationTextAsync(language, false, writer).ConfigureAwait(false); }
        if (plan.MarkInfo is { } mark)
        {
            await WriteAsyncLiteral(writer, " /MarkInfo <<").ConfigureAwait(false);
            await Flag(" /Marked ", mark.Marked).ConfigureAwait(false); await Flag(" /Suspects ", mark.Suspects).ConfigureAwait(false);
            await Flag(" /UserProperties ", mark.UserProperties).ConfigureAwait(false); await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
        }
        async ValueTask Flag(string key, bool? value)
        {
            writer.ChargeGeometry(1); if (value is not { } flag) return;
            await WriteAsyncLiteral(writer, key).ConfigureAwait(false); await WriteAsyncLiteral(writer, flag ? "true" : "false").ConfigureAwait(false);
        }
    }

    private async ValueTask WriteStructurePageAsync(StructureSavePlan? plan, Page page, BlankAsyncWriter writer)
    {
        writer.ChargeGeometry(1); if (plan?.PageKeys is null || !plan.PageKeys.TryGetValue(page, out int key)) return;
        await WriteAsyncLiteral(writer, " /StructParents ").ConfigureAwait(false); await WriteNavigationIntegerAsync(key, writer).ConfigureAwait(false);
    }

    private async ValueTask WriteStructureObjectsAsync(StructureSavePlan? plan, long[] offsets, BlankAsyncWriter writer)
    {
        if (plan is null) return;
        for (int slot = 0; slot < plan.ObjectBytes.Length; slot++)
        {
            writer.ChargeGeometry(1); int number = checked(plan.RootObject + slot); offsets[number] = writer.BytesWritten;
            await WriteStructureObjectAsync(plan, slot, offsets, writer).ConfigureAwait(false);
            if (writer.BytesWritten - offsets[number] != plan.ObjectBytes[slot]) throw new InvalidOperationException("Structure object inventory mismatch.");
        }
    }

    private async ValueTask WriteStructureObjectAsync(StructureSavePlan plan, int slot, long[] offsets, BlankAsyncWriter writer)
    {
        int attributeSlot=slot-(2+plan.Elements.Length+(plan.IdTreeObject==0?0:1));
        if(attributeSlot>=0)
        {
            var attribute=plan.AttributeObjects[attributeSlot];await WriteLinearizationObjectStartAsync(writer,offsets,attribute.Object).ConfigureAwait(false);
            await WriteStructureAttributeFragmentsAsync(attribute.Body,writer).ConfigureAwait(false);
            await WriteAsyncLiteral(writer,"\nendobj\n").ConfigureAwait(false);return;
        }
        await WriteLinearizationObjectStartAsync(writer, offsets, checked(plan.RootObject + slot)).ConfigureAwait(false);
        await WriteAsyncLiteral(writer, "<<").ConfigureAwait(false);
        if (slot == 0)
        {
            await WriteAsyncLiteral(writer, " /Type /StructTreeRoot /K [").ConfigureAwait(false);
            foreach (int root in plan.Roots) { writer.ChargeGeometry(1); await Reference(root).ConfigureAwait(false); }
            await WriteAsyncLiteral(writer, " ]").ConfigureAwait(false);
            await WriteStructureReferenceFieldAsync(" /ParentTree ", plan.ParentTreeObject, writer).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /ParentTreeNextKey ").ConfigureAwait(false); await WriteNavigationIntegerAsync(plan.Pages.Length+plan.Objects.Length, writer).ConfigureAwait(false);
            await WriteStructureReferenceFieldAsync(" /IDTree ", plan.IdTreeObject, writer).ConfigureAwait(false);
            if (plan.Roles.Length != 0)
            {
                await WriteAsyncLiteral(writer, " /RoleMap <<").ConfigureAwait(false);
                foreach (var role in plan.Roles)
                {
                    writer.ChargeGeometry(1); await WriteAsyncLiteral(writer, " ").ConfigureAwait(false); await WriteStructureNameAsync(role.Role, writer).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, " ").ConfigureAwait(false); await WriteStructureNameAsync(role.Target, writer).ConfigureAwait(false);
                }
                await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
            }
            await WriteStructureAttributeFragmentsAsync(plan.ClassMapMetadata,writer).ConfigureAwait(false);
        }
        else if (slot <= plan.Elements.Length)
        {
            var element = plan.Elements[slot - 1]; var metadata = element.Metadata;
            await WriteAsyncLiteral(writer, " /Type /StructElem /S ").ConfigureAwait(false); await WriteStructureNameAsync(metadata.Role, writer).ConfigureAwait(false);
            await WriteStructureReferenceFieldAsync(" /P ", element.ParentObject, writer).ConfigureAwait(false);
            await WriteStructureReferenceFieldAsync(" /Pg ", element.PageObject, writer).ConfigureAwait(false);
            await Text(" /T ", metadata.Title).ConfigureAwait(false); await Text(" /Lang ", metadata.Language).ConfigureAwait(false);
            await Text(" /Alt ", metadata.AlternateDescription).ConfigureAwait(false); await Text(" /ActualText ", metadata.ActualText).ConfigureAwait(false);
            await Text(" /E ", metadata.ExpandedText).ConfigureAwait(false);
            if (metadata.ElementId is { } id) { await WriteAsyncLiteral(writer, " /ID ").ConfigureAwait(false); await WriteStructureBytesAsync(id, writer).ConfigureAwait(false); }
            await WriteStructureAttributeFragmentsAsync(element.AttributeMetadata,writer).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " /K [").ConfigureAwait(false);
            foreach (var child in element.Children)
            {
                writer.ChargeGeometry(1);
                if (child.ElementObject != 0) await Reference(child.ElementObject).ConfigureAwait(false);
                else if(child.ObjectTarget!=0)
                {
                    await WriteAsyncLiteral(writer," << /Type /OBJR").ConfigureAwait(false);
                    await WriteStructureReferenceFieldAsync(" /Pg ",child.PageObject,writer).ConfigureAwait(false);
                    await WriteStructureReferenceFieldAsync(" /Obj ",child.ObjectTarget,writer).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer," >>").ConfigureAwait(false);
                }
                else
                {
                    await WriteAsyncLiteral(writer, " << /Type /MCR").ConfigureAwait(false);
                    await WriteStructureReferenceFieldAsync(" /Pg ", child.PageObject, writer).ConfigureAwait(false);
                    await WriteStructureReferenceFieldAsync(" /Stm ", child.StreamObject, writer).ConfigureAwait(false);
                    await WriteStructureReferenceFieldAsync(" /StmOwn ", child.StreamOwnerObject, writer).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, " /MCID ").ConfigureAwait(false); await WriteNavigationIntegerAsync(child.Mcid, writer).ConfigureAwait(false);
                    await WriteAsyncLiteral(writer, " >>").ConfigureAwait(false);
                }
            }
            await WriteAsyncLiteral(writer, " ]").ConfigureAwait(false);
        }
        else if (checked(plan.RootObject + slot) == plan.ParentTreeObject)
        {
            await WriteAsyncLiteral(writer, " /Nums [").ConfigureAwait(false);
            foreach (var page in plan.Pages)
            {
                writer.ChargeGeometry(1); await WriteAsyncLiteral(writer, " ").ConfigureAwait(false); await WriteNavigationIntegerAsync(page.Key, writer).ConfigureAwait(false);
                await WriteAsyncLiteral(writer, " [").ConfigureAwait(false);
                foreach (int parent in page.Parents)
                {
                    writer.ChargeGeometry(1); if (parent == 0) await WriteAsyncLiteral(writer, " null").ConfigureAwait(false);
                    else await Reference(parent).ConfigureAwait(false);
                }
                await WriteAsyncLiteral(writer, " ]").ConfigureAwait(false);
            }
            foreach(var obj in plan.Objects)
            {writer.ChargeGeometry(1);await WriteAsyncLiteral(writer," ").ConfigureAwait(false);await WriteNavigationIntegerAsync(obj.Key,writer).ConfigureAwait(false);await Reference(obj.ParentObject).ConfigureAwait(false);}
            await WriteAsyncLiteral(writer, " ]").ConfigureAwait(false);
        }
        else
        {
            await WriteAsyncLiteral(writer, " /Names [").ConfigureAwait(false);
            foreach (int index in plan.IdOrder)
            {
                writer.ChargeGeometry(1); var element = plan.Elements[index]; await WriteAsyncLiteral(writer, " ").ConfigureAwait(false);
                await WriteStructureBytesAsync(element.Metadata.ElementId!, writer).ConfigureAwait(false); await Reference(element.Object).ConfigureAwait(false);
            }
            await WriteAsyncLiteral(writer, " ]").ConfigureAwait(false);
        }
        await WriteAsyncLiteral(writer, " >>\nendobj\n").ConfigureAwait(false);
        async ValueTask Reference(int number)
        {
            await WriteAsyncLiteral(writer, " ").ConfigureAwait(false); await WriteLinearizationReferenceAsync(writer, number).ConfigureAwait(false);
            await WriteAsyncLiteral(writer, " 0 R").ConfigureAwait(false);
        }
        async ValueTask Text(string key, string? value)
        {
            if (value is null) return;
            await WriteAsyncLiteral(writer, key).ConfigureAwait(false); await WriteNavigationTextAsync(value, false, writer).ConfigureAwait(false);
        }
    }

    private async ValueTask WriteStructureBytesAsync(byte[] bytes, BlankAsyncWriter writer)
    {
        if(await TryWriteEncryptedBytesAsync(bytes,writer).ConfigureAwait(false))return;
        await WriteAsyncLiteral(writer, "<").ConfigureAwait(false);
        for (int at = 0; at < bytes.Length;)
        {
            int count = Math.Min(128, bytes.Length - at); writer.ChargeGeometry(count);
            int length = FormatStructureBytes(bytes.AsSpan(at, count), writer.Characters!);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false); at += count;
        }
        await WriteAsyncLiteral(writer, ">").ConfigureAwait(false);
    }

    private async ValueTask WriteStructureNameAsync(string name, BlankAsyncWriter writer)
    {
        await WriteAsyncLiteral(writer, "/").ConfigureAwait(false);
        for (int at = 0; at < name.Length;)
        {
            int count = Math.Min(64, name.Length - at); writer.ChargeGeometry(count);
            int length = FormatStructureName(name.AsSpan(at, count), writer.Characters!);
            await WritePreparedAsync(writer, PrepareAsyncWrite(writer, writer.Characters.AsSpan(0, length))).ConfigureAwait(false); at += count;
        }
    }
}
