using System.Diagnostics;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    public PdfFormDataImportResult ImportFormData(Stream source,PdfFormDataFormat format,PdfFormDataImportOptions? options=null,
        CancellationToken cancellationToken=default)
    {
        var pending=ImportFormDataCore(source,format,options,cancellationToken,false);
        if(!pending.IsCompleted)throw new InvalidOperationException("Synchronous form data import suspended.");
        return pending.GetAwaiter().GetResult();
    }

    public Task<PdfFormDataImportResult> ImportFormDataAsync(Stream source,PdfFormDataFormat format,PdfFormDataImportOptions? options=null,
        CancellationToken cancellationToken=default)=>ImportFormDataCore(source,format,options,cancellationToken,true).AsTask();

    private async ValueTask<PdfFormDataImportResult> ImportFormDataCore(Stream source,PdfFormDataFormat format,
        PdfFormDataImportOptions? inputOptions,CancellationToken token,bool asynchronous)
    {
        long started=Stopwatch.GetTimestamp();string name=asynchronous?nameof(ImportFormDataAsync):nameof(ImportFormData);
        using var operation=PatternOperation.Begin(this,name,token, AuthorizationAccess.Fill);
        Exception? primary=null;bool acquired=false,leave=true;
        try
        {
            ArgumentNullException.ThrowIfNull(source);
            if(!Enum.IsDefined(format))throw new ArgumentOutOfRangeException(nameof(format));
            var limits=FormImportSettings.Capture(inputOptions);inputOptions=null;leave=limits.LeaveOpen;
            if(!source.CanRead)throw new ArgumentException("The source must be readable.",nameof(source));acquired=true;
            var envelope=FormImportEnvelope.Create(limits,operation,token,started);envelope.Work(32);
            envelope.Reserve(512);var codecOptions=limits.CodecOptions();
            var budget=new FormDataImportBudget(codecOptions,name,token,envelope.Work,envelope.Reserve,envelope.Check);
            // Every caller collection/font/style is detached and admitted before
            // invoking source Read/ReadAsync or any codec callback.
            var appearances=SnapshotFormImportAppearances(limits.Appearances,budget);limits=limits with{Appearances=null};
            if(FormSnapshotForOperation() is null)throw new InvalidOperationException("Form data requires an existing target form.");
            envelope.Check();
            var transport=format==PdfFormDataFormat.Fdf
                ?await FdfFormDataReader.Read(source,budget,asynchronous).ConfigureAwait(false)
                :await XfdfFormDataReader.Read(source,budget,asynchronous).ConfigureAwait(false);
            var mapped=FormDataImportPlan.Create(transport,FormSnapshotForOperation(),format,limits.Missing,budget,
                field=>FormImportTargetDefaultStyle(field,budget));
            using var staging=PatternOperation.Borrow(this,name,envelope.Work,envelope.Reserve,envelope.Release,envelope.Check);
            var candidate=StageFormFill(staging,mapped.Updates,appearances,token);
            budget.Reserve(256);var result=new PdfFormDataImportResult(mapped.Applied,mapped.Unchanged,transport.BytesRead);
            // Cleanup is a fallible part of preparation. Attempt it once, and
            // finish it before either operation is committed or values change.
            if(!leave)
            {
                acquired=false;
                if(asynchronous)await source.DisposeAsync().ConfigureAwait(false);else source.Dispose();
            }
            source=null!;transport=null!;mapped=null!;appearances=null;
            envelope.Check();CommitFormFill(staging,candidate,operation);
            return result;
        }
        catch(Exception error){primary=error;throw;}
        finally
        {
            if(acquired&&!leave)
            {
                acquired=false;
                try{if(asynchronous)await source.DisposeAsync().ConfigureAwait(false);else source.Dispose();}
                catch(Exception)when(primary is not null){MarkAsyncCleanupFailure(primary);}
            }
            source=null!;
        }
    }

    // DS is target-owned, local field metadata, independent of public RV. In
    // particular a rich flag/DS-only native field can have RichText==null.
    private string FormImportTargetDefaultStyle(PdfTextFieldInfo field,FormDataImportBudget budget)
    {
        string? result=null;bool found=false;
        if(formLifecycle is { } lifecycle)
            foreach(var part in lifecycle.Parts){budget.Node();Scan(part.Batch,part.Snapshot);}
        else if(NativeFormBatch is {FormSnapshot:not null} batch)Scan(batch,batch.FormSnapshot);
        if(!found)throw NativeFailure();return result??"";

        void Scan(CopiedPdfBatch batch,PdfForm snapshot)
        {
            foreach(var node in snapshot.Hierarchy)
            {
                budget.Node();if(!node.IsTerminal||!budget.Equal(node.FullName,field.FullName))continue;
                if((uint)node.Index>=(uint)batch.FormHierarchyObjects.Length)throw NativeFailure();
                var dictionary=Resolve(batch.FormHierarchyObjects[node.Index].Value);if(dictionary.Kind!=CopiedPdfKind.Dictionary)throw NativeFailure();
                CopiedPdfValue? raw=null;
                foreach(var entry in dictionary.Entries)
                {budget.Node();budget.Work(entry.Name.Length);if(entry.Name.AsSpan().SequenceEqual("DS"u8)){raw=Resolve(entry.Value);break;}}
                string style=raw is null||raw.Kind==CopiedPdfKind.Null?"":Decode(raw);
                if(found&&!budget.Equal(result??"",style))throw NativeFailure();result=style;found=true;
            }
        }
        CopiedPdfValue Resolve(CopiedPdfValue value)
        {
            int depth=0;
            while(value.Kind==CopiedPdfKind.Reference)
            {
                budget.Node();if(++depth>Math.Min(options.MaxFormDepth,budget.MaxDepth))throw budget.Limit("MaxDepth");
                if(value.Target is not {Stream:null} target)throw NativeFailure();value=target.Value;
            }
            return value;
        }
        string Decode(CopiedPdfValue value)
        {
            if(value.Kind!=CopiedPdfKind.String)throw NativeFailure();byte[] bytes=value.Bytes;
            bool unicode=bytes.Length>=2&&bytes[0]==254&&bytes[1]==255;
            var characters=budget.Array<char>(bytes.Length,sizeof(char));int used=0;long utf8=0;
            for(int at=unicode?2:0;at<bytes.Length;)
            {
                budget.Work();int scalar;
                if(!unicode)
                {
                    if(!PdfDocEncodingData.TryDecode(bytes[at++],out char decoded))throw NativeFailure();scalar=decoded;characters[used++]=decoded;
                }
                else
                {
                    if(at>bytes.Length-2)throw NativeFailure();int first=(bytes[at]<<8)|bytes[at+1];at+=2;
                    if(first is >=0xdc00 and <=0xdfff)throw NativeFailure();characters[used++]=(char)first;scalar=first;
                    if(first is >=0xd800 and <=0xdbff)
                    {
                        budget.Work();if(at>bytes.Length-2)throw NativeFailure();int second=(bytes[at]<<8)|bytes[at+1];at+=2;
                        if(second is <0xdc00 or >0xdfff)throw NativeFailure();characters[used++]=(char)second;scalar=65536+((first-0xd800)<<10)+second-0xdc00;
                    }
                }
                utf8+=scalar<128?1:scalar<2048?2:scalar<65536?3:4;
            }
            budget.Text(utf8);budget.Reserve(64L+2L*used);budget.Work(used);return new string(characters,0,used);
        }
        PdfException NativeFailure()=>new("UnsupportedFeature",budget.Operation,featureId:"PDF-041");
    }
}
