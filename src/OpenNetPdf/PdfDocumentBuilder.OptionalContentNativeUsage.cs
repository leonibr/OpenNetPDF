namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private CopiedPdfValue[] nativeOptionalPropertyDictionaries = [];
    private readonly record struct OptionalUsageItem(CopiedPdfValue Value, CopiedPdfValue Resources, CopiedPdfObject? Object = null, bool Resource = false);

    private bool[] CollectNativeOptionalUsage(PatternOperation operation, List<CopiedPdfValue> properties, CancellationToken token)
    {
        operation.Reserve(ImportArrayStorage(nativeOptionalDefinitions.Length, 1) + 256);
        var used = new bool[nativeOptionalDefinitions.Length];
        var pending = new List<OptionalUsageItem>();
        var seen = new List<OptionalUsageItem>();
        ContentInventoryContext? context = null;
        try
        {
            for (int i = 0; i < pageCount; i++)
            {
                operation.Charge(1); var page = pages[i];
                if (page.Copied is not { } copied) continue;
                context = new(this, operation, page, token);
                ReadProgram(null, copied.Resources, copied.Contents);
                Add(new(copied.Resources, copied.Resources, Resource: true));
                Add(new(copied.Contents, copied.Resources));
                for (var links = navigationLinks; links is not null; links = links.Next)
                {
                    context.Work(); if (!ReferenceEquals(links.Page, page)) continue;
                    foreach (var link in links.Links)
                    { context.Work(); if (link.Native is { } native) { MarkHeader(native); Add(new(native, copied.Resources)); } }
                }
                if(formLifecycle is not null)foreach(var part in formLifecycle.Parts)foreach(var widget in part.Widgets)
                {context.Work();if(!ReferenceEquals(widget.Page,page))continue;MarkHeader(widget.Native.Value);context.Storage(128);Add(new(new CopiedPdfValue(CopiedPdfKind.Reference,target:widget.Native),copied.Resources));}
                int next = 0;
                while (next < pending.Count)
                {
                    context.Work(); var item = pending[next++];
                    if (item.Value.Kind == CopiedPdfKind.Reference)
                    {
                        var target = item.Value.Target ?? throw new InvalidOperationException();
                        bool known = false;
                        foreach (var prior in seen)
                        {
                            context.Work();
                            if (ReferenceEquals(prior.Object, target) && ReferenceEquals(prior.Resources, item.Resources)
                                && prior.Resource == item.Resource) { known = true; break; }
                        }
                        if (known) continue;
                        var expanded = new OptionalUsageItem(target.Value, item.Resources, target, item.Resource);
                        context.Grow(seen, seen.Count + 1); seen.Add(expanded); Add(expanded); continue;
                    }
                    var scope = item.Resources;
                    if (item.Resource)
                    {
                        scope = CopiedDereference(item.Value, context.Work);
                        if (Field(scope, "Properties") is { } raw)
                        {
                            var dictionary = CopiedDereference(raw, context.Work);
                            if (dictionary.Kind == CopiedPdfKind.Dictionary)
                            {
                                bool known = false;
                                foreach (var prior in properties) { context.Work(); if (ReferenceEquals(prior, dictionary)) { known = true; break; } }
                                if (!known) { context.Grow(properties, properties.Count + 1); properties.Add(dictionary); }
                            }
                        }
                    }
                    bool program = item.Object is { Stream: not null, StreamKind: CopiedPdfStreamKind.Content or CopiedPdfStreamKind.Form
                        or CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.TilingPattern };
                    if (program && Field(item.Value, "Resources") is { } own)
                    { scope = CopiedDereference(own, context.Work); Add(new(own, scope, Resource: true)); }
                    if (item.Object is { StreamKind: CopiedPdfStreamKind.Form or CopiedPdfStreamKind.Appearance or CopiedPdfStreamKind.Image })
                        MarkHeader(item.Value);
                    if (program && item.Object!.StreamKind != CopiedPdfStreamKind.Content) ReadProgram(item.Object, scope);
                    if (item.Value.Kind == CopiedPdfKind.Dictionary)
                        foreach (var entry in item.Value.Entries) { context.Work(); Add(new(entry.Value, scope)); }
                    else if (item.Value.Kind == CopiedPdfKind.Array)
                        foreach (var child in item.Value.Items) { context.Work(); Add(new(child, scope)); }
                }
                pending.Clear(); pending.Capacity = 0; seen.Clear(); seen.Capacity = 0;
                context.Dispose(); context = null;
            }
            return used;
        }
        finally { context?.Dispose(); context = null; pending.Clear(); pending.Capacity = 0; seen.Clear(); seen.Capacity = 0; }

        void Add(OptionalUsageItem item)
        {
            if (item.Value.Kind is not (CopiedPdfKind.Reference or CopiedPdfKind.Dictionary or CopiedPdfKind.Array)) return;
            context!.Work();
            RequireCapacity(options.MaxOptionalContentNodes, pending.Count + (long)seen.Count + 1,
                "MaxOptionalContentNodes", operation.Name);
            context.Grow(pending, pending.Count + 1); pending.Add(item);
        }
        CopiedPdfValue? Field(CopiedPdfValue value, string name)
        {
            value = CopiedDereference(value, operation.Charge);
            foreach (var entry in value.Entries)
            { operation.Charge(1); if (CopiedKey(entry.Name, name, operation.Charge)) return entry.Value; }
            return null;
        }
        void MarkHeader(CopiedPdfValue value)
        { if (Field(value, "OC") is { } membership) Mark(membership); }
        void Mark(CopiedPdfValue membership)
        {
            if (CopiedDereference(membership, operation.Charge).Kind == CopiedPdfKind.Null) return;
            for (int i = 0; i < nativeOptionalDefinitions.Length; i++)
            {
                operation.Charge(1); var raw = nativeOptionalDefinitions[i].Value;
                if (ReferenceEquals(raw, membership) || raw.Kind == CopiedPdfKind.Reference && membership.Kind == CopiedPdfKind.Reference
                    && ReferenceEquals(raw.Target, membership.Target)) { used[i] = true; return; }
            }
            throw new PdfException("UnsupportedFeature", operation.Name, featureId: "PDF-023");
        }
        void ReadProgram(CopiedPdfObject? source, CopiedPdfValue resources, CopiedPdfValue? contents = null)
        {
            context!.Storage(256);
            var view = new CopiedPdfObject(-1, CopiedPdfStreamKind.Content) { Value = source?.Value!, Stream = source?.Stream };
            byte[]? bytes = null;
            try
            {
                bytes = source is null ? ReadContentInventoryProgram(context, contents!) : DecodeContentInventoryStream(context, view);
                ScanOptionalInlineDictionaries(bytes, context.Work, context.Storage, operation.Check,
                    int.MaxValue, int.MaxValue, options.MaxContentCommandsPerPage,
                    static (_, _, _) => { }, operation.Name, (_, start, end) =>
                {
                    var list = Field(resources, "Properties") ?? throw new InvalidOperationException();
                    var dictionary = CopiedDereference(list, context.Work); CopiedPdfValue? membership = null;
                    foreach (var entry in dictionary.Entries)
                    {
                        context.Work(); if (NameMatches(entry.Name, start, end)) { membership = entry.Value; break; }
                    }
                    if (membership is null) throw new InvalidOperationException("An admitted optional-content property is missing.");
                    var type = Field(membership, "Type");
                    if (type is not null && CopiedDereference(type, context.Work) is { Kind: CopiedPdfKind.Name } name
                        && (CopiedKey(name.Bytes, "OCG", context.Work) || CopiedKey(name.Bytes, "OCMD", context.Work))) Mark(membership);
                });

                bool NameMatches(byte[] name, int start, int end)
                {
                    int at = start + 1, index = 0;
                    while (at < end)
                    {
                        context.Work(); int value = bytes![at++];
                        if (value == '#') { value = (Hex(bytes[at++]) << 4) | Hex(bytes[at++]); }
                        if (index >= name.Length || name[index++] != value) return false;
                    }
                    return index == name.Length;
                }
                static int Hex(byte value) => value is >= (byte)'0' and <= (byte)'9' ? value - '0'
                    : value is >= (byte)'A' and <= (byte)'F' ? value - 'A' + 10 : value - 'a' + 10;
            }
            finally
            {
                long held = bytes is null ? 0 : ImportArrayStorage(bytes.Length, 1);
                bytes = null; view.Value = null!; view.Stream = null;
                context.Storage(-held - 256);
            }
        }
    }

    private bool OmitRemovedOptionalProperty(CopiedPdfValue dictionary, CopiedPdfValue value, Action<long> charge)
    {
        bool properties = false;
        foreach (var item in nativeOptionalPropertyDictionaries)
        { charge(1); if (ReferenceEquals(item, dictionary)) { properties = true; break; } }
        if (!properties) return false;
        foreach (var item in nativeOptionalDefinitions)
        {
            charge(1); if (item.Id.Length != 0) continue;
            if (ReferenceEquals(item.Value, value) || item.Value.Kind == CopiedPdfKind.Reference && value.Kind == CopiedPdfKind.Reference
                && ReferenceEquals(item.Value.Target, value.Target)) return true;
        }
        return false;
    }

    private sealed class NativeOptionalSetPlan
    {
        internal NativeOptionalDefinition[] Definitions = [];
        internal NativeOptionalConfiguration[] Configurations = [];
        internal NativeOptionalApplication[] Applications = [];
        internal CopiedPdfValue[] Properties = [];
        internal CopiedPdfValue[] Catalogs = [];
        internal long Storage;
        internal void Clear() { Definitions = []; Configurations = []; Applications = []; Properties = []; Catalogs = []; }
    }

    private NativeOptionalSetPlan StageNativeOptionalSet(PdfOptionalContent candidate, PatternOperation operation, CancellationToken token)
    {
        if (nativeOptionalDefinitions.Length == 0 && nativeOptionalCatalogs.Length == 0)
        { operation.Reserve(256); return new(); }
        operation.Reserve(320); var properties = new List<CopiedPdfValue>();
        NativeOptionalSetPlan? plan = null; bool[]? used = null;
        try
        {
            used = CollectNativeOptionalUsage(operation, properties, token);
            bool removeCatalog = candidate.Groups.Count == 0 && candidate.Memberships.Count == 0 && candidate.Configurations.Count == 0;
            int configurationCount = removeCatalog ? 0 : nativeOptionalConfigurations.Length;
            int applicationCount = removeCatalog ? 0 : nativeOptionalApplications.Length;
            int catalogCount = removeCatalog ? 0 : nativeOptionalCatalogs.Length;
            long storage = checked(ImportArrayStorage(nativeOptionalDefinitions.Length, IntPtr.Size) + 128L * nativeOptionalDefinitions.Length
                + ImportArrayStorage(configurationCount, IntPtr.Size) + 128L * configurationCount
                + ImportArrayStorage(applicationCount, IntPtr.Size) + 128L * applicationCount
                + ImportArrayStorage(catalogCount, IntPtr.Size)
                + ImportArrayStorage(properties.Count, IntPtr.Size));
            operation.Reserve(storage);
            plan = new NativeOptionalSetPlan { Storage = storage,
                Definitions = new NativeOptionalDefinition[nativeOptionalDefinitions.Length],
                Configurations = new NativeOptionalConfiguration[configurationCount],
                Applications = new NativeOptionalApplication[applicationCount],
                Catalogs = new CopiedPdfValue[catalogCount],
                Properties = new CopiedPdfValue[properties.Count] };
            for (int i = 0; i < plan.Definitions.Length; i++)
            {
                operation.Charge(1); var old = nativeOptionalDefinitions[i];
                var found = FindOptionalIdentity(candidate, old.Id, operation.Charge);
                if (used[i] && (found.Id is null || found.Group != old.Group))
                    throw new InvalidOperationException("The graph removes a retained native optional-content binding.");
                plan.Definitions[i] = new(found.Id is not null && found.Group == old.Group ? found.Id : "", old.Group, old.Value) { PreserveRaw = false };
            }
            for (int i = 0; i < plan.Configurations.Length; i++)
            { operation.Charge(1); var old = nativeOptionalConfigurations[i]; plan.Configurations[i] = new(ConfigId(old.Id), old.Value) { ReplacedFields = 2047 }; }
            for (int i = 0; i < plan.Applications.Length; i++)
            { operation.Charge(1); var old = nativeOptionalApplications[i]; plan.Applications[i] = new(ConfigId(old.ConfigurationId), old.Index, old.Value) { PreserveRaw = false }; }
            for (int i = 0; i < properties.Count; i++) { operation.Charge(1); plan.Properties[i] = properties[i]; }
            for (int i = 0; i < catalogCount; i++) { operation.Charge(1); plan.Catalogs[i] = nativeOptionalCatalogs[i]; }
            return plan;
        }
        catch { plan?.Clear(); throw; }
        finally { plan = null; used = null; properties.Clear(); properties.Capacity = 0; }

        string ConfigId(string id)
        {
            if (OptionalIdEqual(candidate.DefaultConfiguration.Id, id, operation.Charge)) return candidate.DefaultConfiguration.Id;
            foreach (var config in candidate.Configurations)
            { operation.Charge(1); if (OptionalIdEqual(config.Id, id, operation.Charge)) return config.Id; }
            return "";
        }
    }
}
