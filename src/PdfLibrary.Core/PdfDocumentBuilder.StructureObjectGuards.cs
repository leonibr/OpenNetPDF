namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private bool StructureGroupContains(GroupRecording group,object target,Action<long> work,string operation)
    {
        int capacity=checked(transparencyGroupCount+1);long storage=ImportArrayStorage(capacity,IntPtr.Size);
        RequireCapacity(options.MaxAccountedStorageBytes-liveStorage,storage,"MaxAccountedStorageBytes",operation);work(2L*capacity);liveStorage+=storage;
        GroupRecording[]? pending=null;
        try
        {
            pending=new GroupRecording[capacity];pending[0]=group;int count=1;
            for(int at=0;at<count;at++)
            {
                work(1);var current=pending[at];if(ReferenceEquals(current,target))return true;
                for(var chunk=current.Content?.First;chunk is not null;chunk=chunk.Next)
                for(int i=0;i<chunk.Count;i++)
                {
                    work(1);var command=chunk.Commands[i];
                    if(command.Operator==VectorOperator.Image&&ReferenceEquals(command.Image?.Image,target))return true;
                    if(command.Group is { } child)Add(child);
                    if(command.Transparency?.Mask is { } mask)Add(mask.Group);
                }
            }
            return false;
            void Add(GroupRecording child)
            {for(int i=0;i<count;i++){work(1);if(ReferenceEquals(pending[i],child))return;}if(count==capacity)throw ContentLimit("MaxTransparencyGroups",operation);pending[count++]=child;}
        }
        finally{if(pending is not null)Array.Clear(pending);pending=null;liveStorage-=storage;}
    }

    private void RequireStructureObjectPlacement(DrawingSurface surface,object target,Action<long> work,string operation)
    {
        RequireStructureStreamAppend(surface,target,work,operation);
        for(var binding=authoredStructure?.FirstObject;binding is not null;binding=binding.Next)
        {
            work(1);bool uses=ReferenceEquals(binding.Target,target)||target is GroupRecording group&&StructureGroupContains(group,binding.Target,work,operation);
            if(!uses)continue;
            if(surface is not Page page)throw StructureBoundary(operation,"I46-object-rendering-domain");
            bool admitted=false;
            for(var item=binding.Owner.FirstChild;item is not null;item=item.Next)
            {work(1);if(item is AuthoredStructureObjectItem obj&&ReferenceEquals(obj.Binding,binding)&&ReferenceEquals(obj.Page,page))admitted=true;}
            if(!admitted)throw StructureBoundary(operation,"I46-object-rendering-domain");
            for(var scope=authoredStructure!.FirstPage;scope is not null;scope=scope.Next)
            {work(1);if(ReferenceEquals(scope.Page,page)&&scope.Active is not null)throw StructureBoundary(operation,"I46-object-overlap");}
        }
    }
    private void RequireStructureNonordinaryGroup(GroupRecording group,Action<long> work,string operation)
    {
        RequireNoRetiredStructureGroup(group,work,operation);
        for(var scope=authoredStructure?.FirstPage;scope is not null;scope=scope.Next)
        {work(1);if(scope.Stream is GroupRecording stream && StructureGroupContains(group,stream,work,operation))throw StructureBoundary(operation,"I46-stream-rendering-domain");}
        for(var binding=authoredStructure?.FirstObject;binding is not null;binding=binding.Next)
        {work(1);if(StructureGroupContains(group,binding.Target,work,operation))throw StructureBoundary(operation,"I46-object-rendering-domain");}
    }

    private void RequireNoRetiredStructureGroup(GroupRecording group,Action<long> work,string operation)
    {
        for(var retired=transparencyGroups;retired is not null;retired=retired.Next)
        {work(1);if(retired.RetiredStructure&&StructureGroupContains(group,retired,work,operation))throw new InvalidOperationException("A retired structural recording cannot be placed again.");}
    }

    private void RequireStructureNavigationRetention(NavigationPageLinks? candidate,Action<long> work,string operation)
    {
        for(var binding=authoredStructure?.FirstObject;binding is not null;binding=binding.Next)
        {
            work(1);if(binding.Kind!=PdfStructureObjectKind.Annotation||binding.Target is CopiedPdfObject)continue;
            bool kept=false;
            for(var page=candidate;page is not null;page=page.Next)
            foreach(var link in page.Links){work(1);if(ReferenceEquals(link.StructureIdentity??link,binding.Target))kept=true;}
            if(!kept)throw StructureBoundary(operation,"I46-structure-page-removal");
        }
    }

    private void RequireNoWholeObjectOverlap(object target,PatternOperation operation)
    {
        for(var scope=authoredStructure?.FirstPage;scope is not null;scope=scope.Next)
        {operation.Charge(1);if(ReferenceEquals(scope.Stream,target)||scope.Stream is GroupRecording stream&&target is GroupRecording group&&StructureGroupContains(group,stream,operation.Charge,operation.Name))throw StructureBoundary(operation.Name,"I46-object-overlap");}
        for(var binding=authoredStructure?.FirstObject;binding is not null;binding=binding.Next)
        {
            operation.Charge(1);if(ReferenceEquals(binding.Target,target))continue;
            if(binding.Target is GroupRecording outer&&StructureGroupContains(outer,target,operation.Charge,operation.Name)
                ||target is GroupRecording group&&StructureGroupContains(group,binding.Target,operation.Charge,operation.Name))
                throw StructureBoundary(operation.Name,"I46-object-overlap");
        }
    }
}
