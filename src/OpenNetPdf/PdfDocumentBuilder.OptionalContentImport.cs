namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    private sealed record NativeOptionalDefinition(string Id, bool Group, CopiedPdfValue Value)
    { internal bool PreserveRaw = true; }
    private sealed record NativeOptionalConfiguration(string Id, CopiedPdfValue Value)
    { internal int ReplacedFields; }
    private sealed record NativeOptionalApplication(string ConfigurationId, int Index, CopiedPdfValue Value)
    { internal bool PreserveRaw = true; }
    private NativeOptionalDefinition[] nativeOptionalDefinitions = [];
    private NativeOptionalConfiguration[] nativeOptionalConfigurations = [];
    private CopiedPdfValue[] nativeOptionalCatalogs = [];
    private NativeOptionalApplication[] nativeOptionalApplications = [];
    private long nativeOptionalStorage;
    private int optionalImportSerial;

    private bool PreserveNativeOptionalDefinition(string id, Action<long> charge)
    {
        foreach (var item in nativeOptionalDefinitions)
        { charge(1); if (OptionalIdEqual(item.Id, id, charge)) return item.PreserveRaw; }
        return false;
    }

    private static int OptionalConfigurationFieldBit(string key) => key switch
    {
        "Name" => 1, "Creator" => 2, "BaseState" => 4, "ON" => 8, "OFF" => 16,
        "Intent" => 32, "AS" => 64, "Order" => 128, "RBGroups" => 256, "Locked" => 512, "ListMode" => 1024,
        _ => 0
    };

    private bool PreserveNativeOptionalConfigurationField(string id, string key, Action<long> charge)
    {
        foreach (var item in nativeOptionalConfigurations)
        { charge(1); if (OptionalIdEqual(item.Id, id, charge)) return (item.ReplacedFields & OptionalConfigurationFieldBit(key)) == 0; }
        return false;
    }

    private CopiedPdfValue? FindNativeOptionalApplication(PdfOptionalContentUsageApplication application, Action<long> charge)
    {
        if (optionalContent is null) return null;
        foreach (var item in nativeOptionalApplications)
        {
            charge(1); var config = optionalContent.DefaultConfiguration;
            if (!OptionalIdEqual(item.ConfigurationId, config.Id, charge))
            {
                config = null!;
                foreach (var candidate in optionalContent.Configurations)
                { charge(1); if (OptionalIdEqual(candidate.Id, item.ConfigurationId, charge)) { config = candidate; break; } }
            }
            if (config is not null && (uint)item.Index < (uint)config.UsageApplications.Count
                && ReferenceEquals(config.UsageApplications[item.Index], application)) return item.Value;
        }
        return null;
    }

    private bool PreserveNativeOptionalApplication(PdfOptionalContentUsageApplication application, Action<long> charge)
    {
        var raw = FindNativeOptionalApplication(application, charge);
        if (raw is null) return false;
        foreach (var item in nativeOptionalApplications) { charge(1); if (ReferenceEquals(item.Value, raw)) return item.PreserveRaw; }
        return false;
    }

    private CopiedPdfValue? FindNativeOptionalDefinition(string id, Action<long> charge)
    {
        foreach (var item in nativeOptionalDefinitions)
        { charge(1); if (OptionalIdEqual(item.Id, id, charge)) return item.Value; }
        return null;
    }

    private CopiedPdfValue? FindNativeOptionalConfiguration(string id, Action<long> charge)
    {
        foreach (var item in nativeOptionalConfigurations)
        { charge(1); if (OptionalIdEqual(item.Id, id, charge)) return item.Value; }
        return null;
    }

    private sealed class OptionalImportPlan
    {
        internal PdfOptionalContent Graph = null!;
        internal NativeOptionalDefinition[] Definitions = [];
        internal NativeOptionalConfiguration[] Configurations = [];
        internal CopiedPdfValue[] Catalogs = [];
        internal NativeOptionalApplication[] Applications = [];
        internal long Storage, GraphStorage, NativeStorage, Nodes, TextBytes;
        internal int Serial;
        internal void Clear() { Graph = null!; Definitions = []; Configurations = []; Catalogs = []; Applications = []; }
    }

    private long OptionalImportAdditionalObjects(OptionalImportPlan? plan, Action<long> charge)
    {
        var graph = plan?.Graph ?? optionalContent;
        if (graph is null || plan is null && !nativeOptionalCatalogActive && graph.Groups.Count == 0 && graph.Memberships.Count == 0 && graph.Configurations.Count == 0) return 0;
        long count = 1L + graph.Groups.Count + graph.Memberships.Count;
        foreach (var item in plan?.Definitions ?? nativeOptionalDefinitions)
        { charge(1); if (item.Id.Length != 0 && item.Value.Kind == CopiedPdfKind.Reference) count--; }
        return count;
    }

    private OptionalImportPlan? StageOptionalContentImport(CopiedPdfBatch batch, OptionalContentResourceLimits limits,
        Action<long> reserve, Action<long> release, Action<long> charge, Action checkpoint, string operation)
    {
        if (batch.OptionalContent is not { } source) return null;
        RequireNoInertOptionalContentActivation(charge);
        int serial = optionalImportSerial;
        string prefix;
        while (true)
        {
            checkpoint(); charge(1);
            if (serial == int.MaxValue) throw ContentLimit("MaxOptionalContentNodes", operation);
            serial++;
            reserve(192);
            prefix = "AMImport" + serial.ToString(System.Globalization.CultureInfo.InvariantCulture) + "/";
            bool collision = false;
            if (optionalContent is { } current)
            {
                foreach (var group in current.Groups) { charge(group.Id.Length + 1L); if (group.Id.StartsWith(prefix, StringComparison.Ordinal)) { collision = true; break; } }
                foreach (var member in current.Memberships) { charge(member.Id.Length + 1L); if (member.Id.StartsWith(prefix, StringComparison.Ordinal)) { collision = true; break; } }
                foreach (var config in current.Configurations) { charge(config.Id.Length + 1L); if (config.Id.StartsWith(prefix, StringComparison.Ordinal)) { collision = true; break; } }
                charge(current.DefaultConfiguration.Id.Length + 1L);
                collision |= current.DefaultConfiguration.Id.StartsWith(prefix, StringComparison.Ordinal);
            }
            if (!collision) break;
            prefix = null!; release(192);
        }
        reserve(256);
        var plan = new OptionalImportPlan { Serial = serial };
        try
        {
            var destination = HasActiveAuthoredOptionalContent ? optionalContent : null;
            long retainedNodes = checked(optionalInlineNodes + batch.OptionalInlineNodes + optionalNativeNodes + batch.OptionalNativeNodes);
            long retainedText = checked(optionalInlineTextBytes + batch.OptionalInlineTextBytes + optionalNativeTextBytes + batch.OptionalNativeTextBytes);
            var graphLimits = RemainingOptionalGraphLimits(limits, retainedNodes + VisitOptionalCommands(null, charge), retainedText, reserve, operation);
            plan.Graph = OptionalContentImportData.CopyAndMerge(destination, source, prefix, graphLimits,
                charge, Storage, checkpoint, operation, out plan.GraphStorage);
            plan.Graph.BindEvaluationGraphLimits(limits.MaxOptionalContentGroups, limits.MaxOptionalContentMemberships,
                limits.MaxOptionalContentConfigurations, limits.MaxOptionalContentNodes, limits.MaxOptionalContentDepth, limits.MaxOptionalContentTextBytes);
            var facts = PdfOptionalContent.ValidateForOwner(plan.Graph, limits, charge, Storage, checkpoint, operation);
            plan.Nodes = checked(facts.Nodes + optionalInlineNodes + batch.OptionalInlineNodes + optionalNativeNodes + batch.OptionalNativeNodes);
            plan.TextBytes = checked(facts.TextBytes + optionalInlineTextBytes + batch.OptionalInlineTextBytes + optionalNativeTextBytes + batch.OptionalNativeTextBytes);
            RequireCapacity(limits.MaxOptionalContentNodes, checked(plan.Nodes + VisitOptionalCommands(null, charge)), "MaxOptionalContentNodes", operation);
            RequireCapacity(limits.MaxOptionalContentTextBytes, plan.TextBytes, "MaxOptionalContentTextBytes", operation);
            int groupsOffset = destination?.Groups.Count ?? 0, membersOffset = destination?.Memberships.Count ?? 0;
            int definitions = checked(nativeOptionalDefinitions.Length + source.Groups.Count + source.Memberships.Count);
            int configurations = checked(nativeOptionalConfigurations.Length + 1 + source.Configurations.Count);
            int catalogs = checked(nativeOptionalCatalogs.Length + 1);
            int applications = nativeOptionalApplications.Length + source.DefaultConfiguration.UsageApplications.Count;
            foreach (var config in source.Configurations) { charge(1); applications = checked(applications + config.UsageApplications.Count); }
            plan.NativeStorage = checked(ImportArrayStorage(definitions, IntPtr.Size) + 128L * definitions
                + ImportArrayStorage(configurations, IntPtr.Size) + 128L * configurations
                + ImportArrayStorage(catalogs, IntPtr.Size) + ImportArrayStorage(applications, IntPtr.Size) + 128L * applications
                + ImportArrayStorage(nativeOptionalPropertyDictionaries.Length, IntPtr.Size));
            reserve(plan.NativeStorage);
            plan.Definitions = new NativeOptionalDefinition[definitions];
            plan.Configurations = new NativeOptionalConfiguration[configurations];
            plan.Catalogs = new CopiedPdfValue[catalogs];
            plan.Applications = new NativeOptionalApplication[applications];
            int at = 0;
            foreach (var item in nativeOptionalDefinitions)
            { charge(1); var found = FindOptionalIdentity(plan.Graph, item.Id, charge); plan.Definitions[at++] = new(item.Id.Length == 0 ? "" : found.Id ?? throw new InvalidOperationException(), item.Group, item.Value) { PreserveRaw = item.PreserveRaw }; }
            for (int i = 0; i < source.Groups.Count; i++)
            { charge(1); plan.Definitions[at++] = new(plan.Graph.Groups[groupsOffset + i].Id, true, batch.OptionalGroups[i]); }
            for (int i = 0; i < source.Memberships.Count; i++)
            { charge(1); plan.Definitions[at++] = new(plan.Graph.Memberships[membersOffset + i].Id, false, batch.OptionalMemberships[i]); }
            at = 0;
            foreach (var item in nativeOptionalConfigurations)
            {
                charge(1); int changed = item.ReplacedFields;
                if (destination is not null && OptionalIdEqual(item.Id, destination.DefaultConfiguration.Id, charge))
                    changed |= (source.Groups.Count == 0 ? 0 : 8 | 16)
                        | (source.DefaultConfiguration.UsageApplications.Count == 0 ? 0 : 64)
                        | (source.DefaultConfiguration.Order.Count == 0 ? 0 : 128)
                        | (source.DefaultConfiguration.RadioButtonGroups.Count == 0 ? 0 : 256)
                        | (source.DefaultConfiguration.LockedGroupIds.Count == 0 ? 0 : 512);
                plan.Configurations[at++] = new(ConfigurationId(item.Id), item.Value) { ReplacedFields = changed };
            }
            plan.Configurations[at++] = new(plan.Graph.DefaultConfiguration.Id, batch.OptionalDefault!)
                { ReplacedFields = destination is null ? 0 : 2047 };
            int configOffset = destination?.Configurations.Count ?? 0;
            for (int i = 0; i < source.Configurations.Count; i++)
            { charge(1); plan.Configurations[at++] = new(plan.Graph.Configurations[configOffset + i].Id, batch.OptionalConfigurations[i])
                { ReplacedFields = destination is null ? 0 : 4 | 8 | 16 }; }
            at = 0;
            foreach (var item in nativeOptionalApplications)
            { charge(1); plan.Applications[at++] = new(ConfigurationId(item.ConfigurationId), item.Index, item.Value) { PreserveRaw = item.PreserveRaw }; }
            AppendApplications(source.DefaultConfiguration, batch.OptionalDefault!, plan.Graph.DefaultConfiguration.Id,
                destination?.DefaultConfiguration.UsageApplications.Count ?? 0);
            for (int i = 0; i < source.Configurations.Count; i++)
                AppendApplications(source.Configurations[i], batch.OptionalConfigurations[i], plan.Graph.Configurations[configOffset + i].Id, 0);
            for (int i = 0; i < nativeOptionalCatalogs.Length; i++) { charge(1); plan.Catalogs[i] = nativeOptionalCatalogs[i]; }
            plan.Catalogs[^1] = batch.OptionalCatalog!;
            plan.Storage = checked(plan.GraphStorage + plan.NativeStorage);
            ValidateOptionalNativeExtraUnions(plan.Catalogs, plan.Configurations, charge, Storage, checkpoint, limits.MaxOptionalContentDepth, operation);
            checkpoint(); return plan;

            void AppendApplications(PdfOptionalContentConfiguration configuration, CopiedPdfValue raw, string id, int offset)
            {
                if (configuration.UsageApplications.Count == 0) return;
                var dictionary = CopiedDereference(raw, charge); CopiedPdfValue? apps = null;
                foreach (var entry in dictionary.Entries) { charge(1); if (CopiedKey(entry.Name, "AS", charge)) { apps = CopiedDereference(entry.Value, charge); break; } }
                if (apps is not { Kind: CopiedPdfKind.Array } || apps.Items.Length != configuration.UsageApplications.Count)
                    throw new InvalidOperationException("A native usage application projection changed.");
                for (int i = 0; i < apps.Items.Length; i++) { charge(1); plan.Applications[at++] = new(id, offset + i, apps.Items[i]); }
            }
        }
        catch { plan.Clear(); throw; }
        finally { prefix = null!; release(192); }

        void Storage(long delta) { if (delta >= 0) reserve(delta); else release(-delta); }
        string ConfigurationId(string id)
        {
            charge(1);
            if (id.Length == 0) return "";
            if (OptionalIdEqual(plan.Graph.DefaultConfiguration.Id, id, charge)) return plan.Graph.DefaultConfiguration.Id;
            foreach (var config in plan.Graph.Configurations) { charge(1); if (OptionalIdEqual(config.Id, id, charge)) return config.Id; }
            throw new InvalidOperationException("A retained configuration was lost by import.");
        }
    }

    private static void ReleaseOptionalImportProjection(CopiedPdfBatch batch, Action<long> release)
    {
        long storage = batch.OptionalContentStorage;
        batch.OptionalContent = null; batch.OptionalContentStorage = 0;
        // Array storage has its actual retained owner transferred to the batch's
        // native roots; only the detached semantic projection is temporary here.
        if (storage != 0) release(storage);
    }

    private void ValidateOptionalNativeExtraUnions(CopiedPdfValue[] catalogs, NativeOptionalConfiguration[] configurations,
        Action<long> charge, Action<long> storage, Action checkpoint, int depth, string operation)
    {
        for (int i = 0; i < catalogs.Length; i++)
        for (int j = 0; j < i; j++) { charge(1); Compare(catalogs[i], catalogs[j], OptionalOutputKind.Catalog); }
        for (int i = 0; i < configurations.Length; i++)
        for (int j = 0; j < i; j++)
        {
            charge(1);
            if (OptionalIdEqual(configurations[i].Id, configurations[j].Id, charge))
                Compare(configurations[i].Value, configurations[j].Value, OptionalOutputKind.Configuration);
        }
        void Compare(CopiedPdfValue left, CopiedPdfValue right, OptionalOutputKind kind)
        {
            left = CopiedDereference(left, charge); right = CopiedDereference(right, charge);
            foreach (var a in left.Entries)
            {
                charge(1); if (OptionalNativeKnownField(kind, a.Name, charge)) continue;
                foreach (var b in right.Entries)
                {
                    charge(1); if (a.Name.Length != b.Name.Length) continue;
                    bool same = true;
                    for (int k = 0; k < a.Name.Length; k++) { charge(1); if (a.Name[k] != b.Name[k]) { same = false; break; } }
                    if (same && !OptionalContentMetadataEquality.Same(a.Value, b.Value, charge, storage, checkpoint, depth))
                        throw new PdfException("UnsupportedFeature", operation, featureId: "PDF-023");
                }
            }
        }
    }

    private void BindImportedOptionalNavigation(NavigationImportPlan navigation, OptionalImportPlan plan,
        CopiedPdfBatch batch, OptionalContentResourceLimits limits, Action<long> reserve, Action<long> charge, string operation)
    {
        long count = 0;
        for (var page = navigation.Links; page is not null; page = page.Next)
        foreach (var link in page.Links)
        {
            charge(1); if (!ReferenceEquals(link.Batch, batch) || link.Native is null) continue;
            var dictionary = CopiedDereference(link.Native, charge);
            foreach (var entry in dictionary.Entries)
            {
                charge(1); if (!CopiedKey(entry.Name, "OC", charge)) continue;
                var raw = entry.Value;
                if (CopiedDereference(raw, charge).Kind == CopiedPdfKind.Null) break;
                NativeOptionalDefinition? found = null;
                foreach (var definition in plan.Definitions)
                {
                    charge(1);
                    if (ReferenceEquals(definition.Value, raw)
                        || raw.Kind == CopiedPdfKind.Reference && definition.Value.Kind == CopiedPdfKind.Reference
                        && ReferenceEquals(definition.Value.Target, raw.Target)) { found = definition; break; }
                }
                if (found is null) throw new InvalidOperationException("A copied annotation membership was not captured.");
                reserve(128); link.OptionalContent = new(found.Id, found.Group, "");
                page.Storage = checked(page.Storage + 128); navigation.Storage = checked(navigation.Storage + 128);
                count++; break;
            }
        }
        RequireCapacity(limits.MaxOptionalContentNodes, checked(plan.Nodes + VisitOptionalCommands(null, charge) + count),
            "MaxOptionalContentNodes", operation);
    }

    private static OptionalContentResourceLimits RemainingOptionalGraphLimits(OptionalContentResourceLimits limits,
        long retainedNodes, long retainedText, Action<long> reserve, string operation)
    {
        RequireCapacity(limits.MaxOptionalContentNodes - 1L, retainedNodes, "MaxOptionalContentNodes", operation);
        RequireCapacity(limits.MaxOptionalContentTextBytes, retainedText, "MaxOptionalContentTextBytes", operation);
        reserve(128);
        return limits with
        {
            MaxOptionalContentNodes = checked((int)(limits.MaxOptionalContentNodes - retainedNodes)),
            MaxOptionalContentTextBytes = limits.MaxOptionalContentTextBytes - retainedText
        };
    }
}
