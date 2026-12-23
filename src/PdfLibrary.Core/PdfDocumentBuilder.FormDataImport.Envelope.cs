using System.Diagnostics;

namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private readonly record struct FormImportSettings(bool LeaveOpen,PdfFormDataMissingValueBehavior Missing,
        PdfFormAppearanceOptions? Appearances,int Fields,int Depth,int Values,long Text,int Nodes,int Objects,int Token,
        long Work,long Storage,TimeSpan Deadline,long Input)
    {
        internal static FormImportSettings Capture(PdfFormDataImportOptions? source)
        {
            var settings=new FormImportSettings(source?.LeaveOpen??true,source?.MissingValueBehavior??PdfFormDataMissingValueBehavior.Preserve,
                source?.Appearances,source?.MaxFields??4096,source?.MaxDepth??64,source?.MaxValues??65536,source?.MaxTextBytes??4194304,
                source?.MaxNodes??262144,source?.MaxIndirectObjects??16384,source?.MaxTokenBytes??65536,source?.MaxWork??10000000,
                source?.MaxAccountedStorageBytes??16777216,source?.Deadline??TimeSpan.FromSeconds(30),source?.MaxInputBytes??8388608);
            if(settings.Fields<=0||settings.Depth<=0||settings.Values<=0||settings.Text<=0||settings.Nodes<=0||settings.Objects<=0||settings.Token<=0
                ||settings.Work<=0||settings.Storage<=0||settings.Deadline<=TimeSpan.Zero||settings.Input<=0||!Enum.IsDefined(settings.Missing))
                throw new ArgumentOutOfRangeException("options");
            if(settings.Appearances?.FieldNames is not null)throw new ArgumentException("Imported records select appearance targets.","options");
            return settings;
        }
        internal PdfFormDataImportOptions CodecOptions()=>new(){LeaveOpen=LeaveOpen,MissingValueBehavior=Missing,MaxFields=Fields,MaxDepth=Depth,
            MaxValues=Values,MaxTextBytes=Text,MaxNodes=Nodes,MaxIndirectObjects=Objects,MaxTokenBytes=Token,MaxWork=Work,
            MaxAccountedStorageBytes=Storage,Deadline=Deadline,MaxInputBytes=Input};
    }

    // The codec and the borrowed I43 planner both debit this same envelope.
    // It includes the owning operation header and all simultaneous parser,
    // option, result, AP, shaping/font/CID and staged graph storage.
    private sealed class FormImportEnvelope(FormImportSettings limits,PatternOperation owner,CancellationToken token,long started)
    {
        private long work=1,storage=1024;
        internal static FormImportEnvelope Create(FormImportSettings limits,PatternOperation owner,CancellationToken token,long started)
        {
            if(limits.Storage<1024)throw new PdfException("ResourceLimitExceeded",owner.Name,limitName:"MaxAccountedStorageBytes",featureId:"PDF-080");
            owner.Reserve(512);return new(limits,owner,token,started);
        }
        internal void Check()
        {
            token.ThrowIfCancellationRequested();if(Stopwatch.GetElapsedTime(started)>=limits.Deadline)throw Limit("Deadline");owner.Check();
        }
        internal void Work(long amount)
        {
            if(amount<0)throw new InvalidOperationException("Negative form import work.");
            do{Check();long part=Math.Min(1024,amount);if(part>limits.Work-work)throw Limit("MaxWork");owner.Charge(part);work+=part;amount-=part;}while(amount!=0);
        }
        internal void Reserve(long amount)
        {Check();if(amount<0||amount>limits.Storage-storage)throw Limit("MaxAccountedStorageBytes");owner.Reserve(amount);storage+=amount;}
        internal void Release(long amount)
        {if(amount<0||amount>storage-512)throw new InvalidOperationException("Form import storage accounting mismatch.");owner.Release(amount);storage-=amount;}
        internal PdfException Limit(string name)=>new("ResourceLimitExceeded",owner.Name,limitName:name,featureId:"PDF-080");
    }
}
