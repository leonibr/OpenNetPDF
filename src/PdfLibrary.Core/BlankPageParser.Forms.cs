namespace PdfLibrary;

internal sealed partial class BlankPageParser
{
    private bool retainFormInspection;
    private PdfForm? inspectedForm;
    private long inspectedFormStorage;
    internal void SelectFormInventory() { retainFormInspection = true; retainOptionalContentInventory = true; }
    internal PdfForm? DetachFormInventory()
    { var result=inspectedForm; inspectedForm=null; budget.ReleaseStorage(inspectedFormStorage);inspectedFormStorage=0;return result; }
    private PdfException FormMalformed(long origin) => new("MalformedInput",budget.OperationName,featureId:"PDF-041",sourceOffset:origin);
    private PdfException FormUnsupported(long origin) => new("UnsupportedFeature",budget.OperationName,featureId:"PDF-041",sourceOffset:origin);
    private static bool UniqueKeys(Dictionary dictionary, FormContext context)
    {
        int index = 0;
        foreach (var entry in dictionary.Items)
        {
            int previousIndex = 0;
            foreach (var previous in dictionary.Items)
            {
                if (previousIndex++ >= index) break;
                context.Work(entry.Key.Length + previous.Key.Length);
                if (entry.Key.AsSpan().SequenceEqual(previous.Key)) return false;
            }
            index++;
        }
        return true;
    }
    private PdfException MergedWidgetFieldUnsupported(long origin) => redactionOperation is IPdfSanitizationOperation sanitization
        ? sanitization.UnsupportedSanitization("I65-merged-widget-field-unsupported") : FormUnsupported(origin);
    private async ValueTask<bool> IsImageRemovalCheckboxField(FormContext c,Dictionary d)
    {
        if(redactionOperation is not IPdfImageRedactionOperation { ImageRemovalRequestCount:>0 })return false;
        if(await c.Get(d,"FT").ConfigureAwait(false) is not Name type||!Matches(type.Bytes,"Btn"))return false;
        uint flags=0;
        if(await c.Get(d,"Ff").ConfigureAwait(false) is { } rawFlags)
        {
            if(rawFlags is not Number {Integer:>=0 and <=uint.MaxValue} number)return false;
            flags=(uint)number.Integer!.Value;
        }
        const uint allowed=(uint)(PdfFormFieldFlags.ReadOnly|PdfFormFieldFlags.Required|PdfFormFieldFlags.NoExport);
        return (flags&~allowed)==0;
    }

    private sealed class FormContext(BlankPageParser owner,long origin,bool asynchronous) : IDisposable
    {
        internal readonly BlankPageParser Owner=owner;
        internal readonly long Origin=origin;
        internal readonly bool Asynchronous=asynchronous;
        internal readonly FormResourceLimits Limits=FormResourceLimits.From(owner.budget.Limits).Min(owner.budget.ImportFormLimits);
        internal readonly List<FormNode> Nodes=[];
        internal readonly List<FormWidget> Widgets=[];
        internal readonly System.Collections.Generic.Dictionary<Reference,int> WidgetPages=[];
        internal readonly System.Collections.Generic.Dictionary<Reference,FormWidget> WidgetIdentities=[];
        internal readonly HashSet<Reference> Seen=[];
        internal Dictionary? DefaultResources;
        internal long TextBytes,AppearanceBytes,Storage;
        internal int NodeCount,OptionCount;
        internal void Work(long n=1) => Owner.budget.Work(n,Origin);
        internal void Reserve(long n) { Owner.budget.Storage(n,Origin); Storage=checked(Storage+n); }
        internal void Release(long n) { Owner.budget.ReleaseStorage(n); Storage-=n; }
        internal void Node(int n=1) { Work(n); if(n>Limits.MaxFormNodes-NodeCount) throw Owner.budget.Limit("MaxFormNodes",Origin); NodeCount+=n; }
        internal void Options(int n) { Node(n); if(n>Limits.MaxFormOptions-OptionCount) throw Owner.budget.Limit("MaxFormOptions",Origin); OptionCount+=n; }
        internal void Text(long n) { Work(n); if(n>Limits.MaxFormTextBytes-TextBytes) throw Owner.budget.Limit("MaxFormTextBytes",Origin); TextBytes+=n; }
        internal void Appearance(long n) { Work(n); if(n>Limits.MaxFormAppearanceBytes-AppearanceBytes) throw Owner.budget.Limit("MaxFormAppearanceBytes",Origin); AppearanceBytes+=n; }
        internal ValueTask<Value> Resolve(Value v) => Asynchronous?Owner.PatternResolveAsync(v):ValueTask.FromResult(Owner.PatternResolve(v));
        internal async ValueTask<Value?> Get(Dictionary d,string key)
        { Work(); if(!Owner.TryGet(d,key,out var raw))return null; var v=await Resolve(raw).ConfigureAwait(false); return v is Null?null:v; }
        internal async ValueTask Closed(Dictionary d,params string[] keys)
        { foreach(var p in d.Items) { Node(); bool known=false; foreach(var key in keys) { Work(p.Key.Length+key.Length); if(Owner.Matches(p.Key,key)){known=true;break;} } if(!known && await Resolve(p.Value).ConfigureAwait(false) is not Null)throw Owner.FormUnsupported(Origin); } }
        internal T[] Array<T>(List<T> list)
        { Reserve(128L+16L*list.Count); Work(list.Count); return list.ToArray(); }
        internal void Add<T>(List<T> list,T value)
        { if(list.Count==list.Capacity) { int size=(int)Math.Min(System.Array.MaxLength,Math.Max(4L,2L*list.Capacity)); Reserve(64L+16L*size); list.Capacity=size; } list.Add(value); }
        public void Dispose() { Nodes.Clear(); Widgets.Clear(); WidgetPages.Clear(); WidgetIdentities.Clear(); Seen.Clear(); Owner.budget.ReleaseStorage(Storage); Storage=0; }
    }
    private sealed class FormNode(Reference reference,Dictionary dictionary,int? parent,int depth)
    {
        internal readonly Reference Reference=reference;
        internal readonly Dictionary Dictionary=dictionary;
        internal Reference? SanitizationHiddenRichValueStream;
        internal readonly int? Parent=parent;
        internal readonly int Depth=depth;
        internal int Index;
        internal string? Partial;
        internal string Full="";
        internal List<int> Children=[];
        internal List<FormWidget> Widgets=[];
        internal bool Terminal;
        internal bool RemoveMergedPrimaryAction;
        internal bool RemoveSanitizationHiddenTextField;
        internal bool RemoveSanitizationHiddenChoiceField;
        internal bool RemoveSanitizationHiddenButtonField;
        internal bool RemoveSanitizationXmpMetadata;
        internal string? PrivateValue,PrivateDefaultValue;
        internal string? PrivateRichXml,PrivateDefaultStyle;
        internal int LogicalWidgetCount,LogicalWidgetOffset;
        internal string[]? ButtonOptions;
    }
    private sealed class FormWidget(Reference reference,Dictionary dictionary,int page)
    {
        internal readonly Reference Reference=reference;
        internal readonly Dictionary Dictionary=dictionary;
        internal readonly int Page=page;
        internal bool Owned,InertOptionalContent;
        internal PdfFormWidgetInfo? Info;
    }

    private async ValueTask ValidateSourceCatalogForm(Dictionary catalog,long origin,bool asynchronous)
    {
        budget.Storage(4096,origin);
        try { await ValidateSourceCatalogFormCore(catalog,origin,asynchronous).ConfigureAwait(false); }
        catch(PdfException e) when(e.FeatureId is not ("PDF-041" or "PDF-054" or "PDF-055" or "PDF-050") && e.Code is "MalformedInput" or "UnsupportedFeature")
        {
            var translated=new PdfException(e.Code,budget.OperationName,featureId:"PDF-041",sourceOffset:e.SourceOffset??origin);
            if(e.Data.Contains("PdfLibrary.CleanupFailed"))translated.Data["PdfLibrary.CleanupFailed"]=true;
            throw translated;
        }
        finally {budget.ReleaseStorage(4096);}
    }
    private async ValueTask ValidateSourceCatalogFormCore(Dictionary catalog,long origin,bool asynchronous)
    {
        using var c=new FormContext(this,origin,asynchronous);
        if(await c.Get(catalog,"Perms").ConfigureAwait(false) is not null)throw FormUnsupported(origin);
        var raw=await c.Get(catalog,"AcroForm").ConfigureAwait(false);
        if(raw is null) { await RefuseOrphanWidgets(c,catalog).ConfigureAwait(false); return; }
        if(raw is not Dictionary form)throw FormMalformed(origin);
        if(Recovery is not null)throw FormUnsupported(origin);
        RequireEdition(2,origin);
        if (sanitizationAttachmentsSelected && (TryGet(form, "I", out _) || TryGet(form, "TI", out _)))
            throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
        await c.Closed(form,"Fields","NeedAppearances","SigFlags","CO","DR","DA","Q","XFA").ConfigureAwait(false);
        if(TryGet(form,"XFA",out var xfa) && xfa is not Null)
        {
            if(xfa is not Reference xr)throw FormUnsupported(origin);
            var header=asynchronous?await ReadImportObjectAsync(xr).ConfigureAwait(false):ReadImportObject(xr);
            if(header.Stream||header.Value is not Null)throw FormUnsupported(origin);
        }
        if(await c.Get(form,"CO").ConfigureAwait(false) is { } co)
        {if(co is not Array a)throw FormMalformed(origin);if(a.Items.Count!=0)throw FormUnsupported(origin);}
        uint sig=await FormUnsigned(c,form,"SigFlags",0).ConfigureAwait(false);
        if((sig&~3u)!=0)throw FormMalformed(origin);
        if((sig&2)!=0)throw FormUnsupported(origin);
        if(sig!=0)RequireEdition(3,origin);
        bool need=false;
        if(await c.Get(form,"NeedAppearances").ConfigureAwait(false) is { } na)
            need=na is Boolean b?b.IsTrue:throw FormMalformed(origin);
        if(await c.Get(form,"Fields").ConfigureAwait(false) is not Array roots)throw FormMalformed(origin);
        c.DefaultResources=await FormDefaultResources(c,form).ConfigureAwait(false);
        using var pagesData=new SourceNavigationData(this,origin);
        var pages=new SourceNavigationContext(this,pagesData,origin,asynchronous);
        try
        {
            await SourceNavigationPages(pages,catalog).ConfigureAwait(false);
            // Page resources remain content roles, including unused fonts. A
            // DA-only admission never promotes their font targets to that role.
            foreach(var page in pages.Pages)await FormContentFonts(c,page.Resources).ConfigureAwait(false);
            // CaptureForm projects the selected page occurrences and enforces
            // complete logical fields and representable button ordinal domains.
            // A blanket original-order restriction would bypass that I42-06 path.
            await FormPageWidgets(c,pages).ConfigureAwait(false);
            await PreflightWidgetedChoiceDaFontAcroFormDefault(c, form, roots).ConfigureAwait(false);
            await FormHierarchy(c,roots,catalog,form,pages).ConfigureAwait(false);
            bool mixedWidgetedCheckboxAssociatedFiles = false;
            if ((roots.Items.Count == 1 && c.Nodes.Count == 3 && c.Widgets.Count == 2
                    || roots.Items.Count == 2 && c.Nodes.Count == 3
                    || roots.Items.Count == 3 && c.Nodes.Count == 5)
                && c.Nodes.Exists(node => TryGet(node.Dictionary, "AF", out var af) && af is not Null)
                && c.Nodes.Exists(node => node.Parent is null && TryGet(node.Dictionary, "FT", out var ft)
                    && ft is Name type && Matches(type.Bytes, "Btn")))
            {
                mixedWidgetedCheckboxAssociatedFiles = roots.Items.Count switch
                {
                    1 => await AdmitWidgetedCheckboxBranchAssociatedFile(c, catalog, form, roots, pages).ConfigureAwait(false),
                    2 => await AdmitMixedWidgetedCheckboxAssociatedFiles(c, catalog, form, roots, pages).ConfigureAwait(false),
                    _ => await AdmitThreeWidgetedCheckboxAssociatedFileRoots(c, catalog, form, roots, pages).ConfigureAwait(false)
                };
                if (!mixedWidgetedCheckboxAssociatedFiles)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
            }
            bool widgetedChoiceAssociatedFile = false;
            bool widgetedDropdownChoiceAssociatedFile = false;
            bool widgetedEditableComboChoiceAssociatedFile = false;
            bool widgetedChoiceWidgetAssociatedFile = false;
            bool widgetedChoiceFieldAndWidgetAssociatedFiles = false;
            bool boundedWidgetedChoiceAfCandidate = sanitizationAttachmentsSelected && roots.Items.Count == 1
                && c.Nodes.Count == 1 && c.Widgets.Count == 1 && c.Nodes[0].Parent is null
                && await FormEffective(c, c.Nodes[0], form, "FT").ConfigureAwait(false) is Name dualOwnerChoiceType
                && Matches(dualOwnerChoiceType.Bytes, "Ch");
            if (boundedWidgetedChoiceAfCandidate
                && (TryGet(c.Nodes[0].Dictionary, "AF", out _) || TryGet(c.Widgets[0].Dictionary, "AF", out _)))
            {
                bool hasFieldOwner = TryGet(c.Nodes[0].Dictionary, "AF", out _);
                bool hasWidgetOwner = TryGet(c.Widgets[0].Dictionary, "AF", out _);
                bool editableCombo = TryGet(c.Nodes[0].Dictionary, "Ff", out var choiceFlags)
                    && choiceFlags is Number { Integer: >= 393216 and <= 393223 };
                bool nonEditableDropdown = TryGet(c.Nodes[0].Dictionary, "Ff", out choiceFlags)
                    && choiceFlags is Number { Integer: >= 131072 and <= 131079 };
                bool admitted = await AdmitWidgetedChoiceAssociatedFile(c, catalog, form, roots, pages,
                    nonEditableDropdown, editableCombo, widgetAssociatedFileOwner: hasWidgetOwner,
                    fieldAndWidgetAssociatedFileOwners: hasFieldOwner && hasWidgetOwner).ConfigureAwait(false);
                if (!admitted)
                    throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
                widgetedChoiceFieldAndWidgetAssociatedFiles = hasFieldOwner && hasWidgetOwner;
                widgetedChoiceWidgetAssociatedFile = !hasFieldOwner && hasWidgetOwner;
                widgetedEditableComboChoiceAssociatedFile = hasFieldOwner && !hasWidgetOwner && editableCombo;
                widgetedDropdownChoiceAssociatedFile = hasFieldOwner && !hasWidgetOwner && nonEditableDropdown;
                widgetedChoiceAssociatedFile = hasFieldOwner && !hasWidgetOwner
                    && !editableCombo && !nonEditableDropdown;
            }
            bool multipleWidgetedChoiceAssociatedFiles = false;
            bool mixedWidgetedChoiceOwnerLocations = false;
            bool widgetWidgetChoiceOwnerLocations = false;
            bool dualFieldWidgetChoiceOwnerLocations = false;
            bool threeWidgetChoiceOwnerLocations = false;
            bool threeMixedWidgetChoiceOwnerLocations = false;
            bool threeRootDualChoiceOwnerLocations = false;
            int? threeRootChoiceFieldOwnerMask = null;
            bool variableRootChoiceOwnerArrays = false;
            if (sanitizationAttachmentsSelected && (roots.Items.Count is 2 or 3)
                && c.Nodes.Count == roots.Items.Count)
            {
                bool choiceRootProfile = true;
                foreach (var rootValue in roots.Items)
                {
                    c.Work();
                    if (rootValue is not Reference rootReference)
                    { choiceRootProfile = false; break; }
                    FormNode? rootNode = null;
                    foreach (var node in c.Nodes)
                    {
                        c.Work();
                        if (node.Reference != rootReference) continue;
                        rootNode = node;
                        break;
                    }
                    if (rootNode is null || rootNode.Parent is not null
                        || !TryGet(rootNode.Dictionary, "AF", out var rootAf) || rootAf is Null)
                    { choiceRootProfile = false; break; }
                    if (await FormEffective(c, rootNode, form, "FT").ConfigureAwait(false) is not Name rootType
                        || !Matches(rootType.Bytes, "Ch"))
                    { choiceRootProfile = false; break; }
                }
                mixedWidgetedChoiceOwnerLocations = roots.Items.Count == 2
                    && roots.Items[0] is Reference mixedFirstRoot && roots.Items[1] is Reference mixedSecondRoot
                    && c.Nodes[0].Reference == mixedFirstRoot && c.Nodes[1].Reference == mixedSecondRoot
                    && c.Nodes[0].Parent is null && c.Nodes[1].Parent is null
                    && c.Nodes[0].Widgets.Count == 1 && c.Nodes[1].Widgets.Count == 1
                    && TryGet(c.Nodes[0].Dictionary, "AF", out _) && !TryGet(c.Nodes[1].Dictionary, "AF", out _)
                    && !TryGet(c.Nodes[0].Widgets[0].Dictionary, "AF", out _)
                    && TryGet(c.Nodes[1].Widgets[0].Dictionary, "AF", out _)
                    && await FormEffective(c, c.Nodes[0], form, "FT").ConfigureAwait(false) is Name firstMixedType
                    && Matches(firstMixedType.Bytes, "Ch")
                    && await FormEffective(c, c.Nodes[1], form, "FT").ConfigureAwait(false) is Name secondMixedType
                    && Matches(secondMixedType.Bytes, "Ch");
                widgetWidgetChoiceOwnerLocations = roots.Items.Count == 2
                    && roots.Items[0] is Reference widgetOwnerFirstRoot && roots.Items[1] is Reference widgetOwnerSecondRoot
                    && c.Nodes[0].Reference == widgetOwnerFirstRoot && c.Nodes[1].Reference == widgetOwnerSecondRoot
                    && c.Nodes[0].Parent is null && c.Nodes[1].Parent is null
                    && c.Nodes[0].Widgets.Count == 1 && c.Nodes[1].Widgets.Count == 1
                    && !TryGet(c.Nodes[0].Dictionary, "AF", out _) && !TryGet(c.Nodes[1].Dictionary, "AF", out _)
                    && TryGet(c.Nodes[0].Widgets[0].Dictionary, "AF", out _)
                    && TryGet(c.Nodes[1].Widgets[0].Dictionary, "AF", out _)
                    && await FormEffective(c, c.Nodes[0], form, "FT").ConfigureAwait(false) is Name firstWidgetOwnerType
                    && Matches(firstWidgetOwnerType.Bytes, "Ch")
                    && await FormEffective(c, c.Nodes[1], form, "FT").ConfigureAwait(false) is Name secondWidgetOwnerType
                    && Matches(secondWidgetOwnerType.Bytes, "Ch");
                dualFieldWidgetChoiceOwnerLocations = roots.Items.Count == 2
                    && roots.Items[0] is Reference dualFirstRoot && roots.Items[1] is Reference dualSecondRoot
                    && c.Nodes[0].Reference == dualFirstRoot && c.Nodes[1].Reference == dualSecondRoot
                    && c.Nodes[0].Parent is null && c.Nodes[1].Parent is null
                    && c.Nodes[0].Widgets.Count == 1 && c.Nodes[1].Widgets.Count == 1
                    && TryGet(c.Nodes[0].Dictionary, "AF", out _) && TryGet(c.Nodes[1].Dictionary, "AF", out _)
                    && TryGet(c.Nodes[0].Widgets[0].Dictionary, "AF", out _)
                    && TryGet(c.Nodes[1].Widgets[0].Dictionary, "AF", out _)
                    && await FormEffective(c, c.Nodes[0], form, "FT").ConfigureAwait(false) is Name firstDualOwnerType
                    && Matches(firstDualOwnerType.Bytes, "Ch")
                    && await FormEffective(c, c.Nodes[1], form, "FT").ConfigureAwait(false) is Name secondDualOwnerType
                    && Matches(secondDualOwnerType.Bytes, "Ch");
                threeWidgetChoiceOwnerLocations = roots.Items.Count == 3
                    && roots.Items[0] is Reference firstThreeWidgetRoot && roots.Items[1] is Reference secondThreeWidgetRoot
                    && roots.Items[2] is Reference thirdThreeWidgetRoot
                    && c.Nodes[0].Reference == firstThreeWidgetRoot && c.Nodes[1].Reference == secondThreeWidgetRoot
                    && c.Nodes[2].Reference == thirdThreeWidgetRoot;
                if (threeWidgetChoiceOwnerLocations)
                    for (int i = 0; i < c.Nodes.Count; i++)
                    {
                        c.Work();
                        var node = c.Nodes[i];
                        if (node.Parent is not null || node.Widgets.Count != 1
                            || TryGet(node.Dictionary, "AF", out _) || TryGet(node.Dictionary, "AFRelationship", out _)
                            || !TryGet(node.Widgets[0].Dictionary, "AF", out _)
                            || await FormEffective(c, node, form, "FT").ConfigureAwait(false) is not Name fieldType
                            || !Matches(fieldType.Bytes, "Ch"))
                        { threeWidgetChoiceOwnerLocations = false; break; }
                    }
                threeMixedWidgetChoiceOwnerLocations = roots.Items.Count == 3
                    && roots.Items[0] is Reference firstMixedThreeRoot && roots.Items[1] is Reference secondMixedThreeRoot
                    && roots.Items[2] is Reference thirdMixedThreeRoot
                    && c.Nodes[0].Reference == firstMixedThreeRoot && c.Nodes[1].Reference == secondMixedThreeRoot
                    && c.Nodes[2].Reference == thirdMixedThreeRoot;
                if (threeMixedWidgetChoiceOwnerLocations)
                    for (int i = 0; i < c.Nodes.Count; i++)
                    {
                        c.Work();
                        var node = c.Nodes[i];
                        bool expectedFieldOwner = i == 0;
                        bool hasFieldOwner = TryGet(node.Dictionary, "AF", out _);
                        bool hasWidgetOwner = node.Widgets.Count == 1 && TryGet(node.Widgets[0].Dictionary, "AF", out _);
                        if (node.Parent is not null || node.Widgets.Count != 1
                            || hasFieldOwner != expectedFieldOwner || hasWidgetOwner != !expectedFieldOwner
                            || TryGet(node.Dictionary, "AFRelationship", out _)
                            || await FormEffective(c, node, form, "FT").ConfigureAwait(false) is not Name fieldType
                            || !Matches(fieldType.Bytes, "Ch"))
                        { threeMixedWidgetChoiceOwnerLocations = false; break; }
                    }
                threeRootDualChoiceOwnerLocations = roots.Items.Count == 3
                    && roots.Items[0] is Reference firstDualThreeRoot && roots.Items[1] is Reference secondDualThreeRoot
                    && roots.Items[2] is Reference thirdDualThreeRoot
                    && c.Nodes.Count == 3
                    && c.Nodes[0].Reference == firstDualThreeRoot && c.Nodes[1].Reference == secondDualThreeRoot
                    && c.Nodes[2].Reference == thirdDualThreeRoot;
                if (threeRootDualChoiceOwnerLocations)
                    for (int i = 0; i < c.Nodes.Count; i++)
                    {
                        c.Work();
                        var node = c.Nodes[i];
                        if (node.Parent is not null || node.Widgets.Count != 1
                            || !TryGet(node.Dictionary, "AF", out _)
                            || !TryGet(node.Widgets[0].Dictionary, "AF", out _)
                            || TryGet(node.Dictionary, "AFRelationship", out _)
                            || await FormEffective(c, node, form, "FT").ConfigureAwait(false) is not Name fieldType
                            || !Matches(fieldType.Bytes, "Ch"))
                        { threeRootDualChoiceOwnerLocations = false; break; }
                    }
                for (int ownerMapIndex = 0; ownerMapIndex < 5; ownerMapIndex++)
                {
                    int ownerMask = ownerMapIndex switch { 0 => 2, 1 => 4, 2 => 3, 3 => 5, _ => 6 };
                    bool exactOwnerMap = roots.Items.Count == 3
                        && roots.Items[0] is Reference firstPermutationRoot
                        && roots.Items[1] is Reference secondPermutationRoot
                        && roots.Items[2] is Reference thirdPermutationRoot
                        && c.Nodes.Count == 3
                        && c.Nodes[0].Reference == firstPermutationRoot
                        && c.Nodes[1].Reference == secondPermutationRoot
                        && c.Nodes[2].Reference == thirdPermutationRoot;
                    if (!exactOwnerMap) continue;
                    for (int i = 0; i < c.Nodes.Count; i++)
                    {
                        c.Work();
                        var node = c.Nodes[i];
                        bool fieldOwner = (ownerMask & (1 << i)) != 0;
                        bool hasFieldOwner = TryGet(node.Dictionary, "AF", out _);
                        bool hasWidgetOwner = node.Widgets.Count == 1 && TryGet(node.Widgets[0].Dictionary, "AF", out _);
                        if (node.Parent is not null || node.Widgets.Count != 1
                            || hasFieldOwner != fieldOwner || hasWidgetOwner == fieldOwner
                            || TryGet(node.Dictionary, "AFRelationship", out _)
                            || await FormEffective(c, node, form, "FT").ConfigureAwait(false) is not Name fieldType
                            || !Matches(fieldType.Bytes, "Ch"))
                        { exactOwnerMap = false; break; }
                    }
                    if (exactOwnerMap)
                    { threeRootChoiceFieldOwnerMask = ownerMask; break; }
                }
                bool twoRootChoiceAfCandidate = false;
                if (roots.Items.Count == 2)
                {
                    bool twoChoiceRoots = true;
                    bool hasAssociatedFileOwner = false;
                    for (int rootIndex = 0; rootIndex < roots.Items.Count; rootIndex++)
                    {
                        c.Work();
                        if (roots.Items[rootIndex] is not Reference candidateRoot)
                        { twoChoiceRoots = false; break; }
                        FormNode? candidateNode = null;
                        foreach (var node in c.Nodes)
                        {
                            c.Work();
                            if (node.Reference != candidateRoot) continue;
                            candidateNode = node;
                            break;
                        }
                        if (candidateNode is null || candidateNode.Parent is not null
                            || candidateNode.Widgets.Count != 1
                            || await FormEffective(c, candidateNode, form, "FT").ConfigureAwait(false) is not Name candidateType
                            || !Matches(candidateType.Bytes, "Ch"))
                        { twoChoiceRoots = false; break; }
                        hasAssociatedFileOwner |= TryGet(candidateNode.Dictionary, "AF", out _)
                            || TryGet(candidateNode.Widgets[0].Dictionary, "AF", out _);
                    }
                    twoRootChoiceAfCandidate = twoChoiceRoots && hasAssociatedFileOwner;
                }
                bool threeRootChoiceAfCandidate = false;
                if (roots.Items.Count == 3)
                {
                    bool threeChoiceRoots = true;
                    bool hasAssociatedFileOwner = false;
                    for (int rootIndex = 0; rootIndex < roots.Items.Count; rootIndex++)
                    {
                        c.Work();
                        if (roots.Items[rootIndex] is not Reference candidateRoot)
                        { threeChoiceRoots = false; break; }
                        FormNode? candidateNode = null;
                        foreach (var node in c.Nodes)
                        {
                            c.Work();
                            if (node.Reference != candidateRoot) continue;
                            candidateNode = node;
                            break;
                        }
                        if (candidateNode is null || candidateNode.Parent is not null
                            || await FormEffective(c, candidateNode, form, "FT").ConfigureAwait(false) is not Name candidateType
                            || !Matches(candidateType.Bytes, "Ch"))
                        { threeChoiceRoots = false; break; }
                        hasAssociatedFileOwner |= TryGet(candidateNode.Dictionary, "AF", out _);
                        foreach (var widget in candidateNode.Widgets)
                        { c.Work(); hasAssociatedFileOwner |= TryGet(widget.Dictionary, "AF", out _); }
                    }
                    threeRootChoiceAfCandidate = threeChoiceRoots && hasAssociatedFileOwner;
                }
                if (twoRootChoiceAfCandidate || threeRootChoiceAfCandidate)
                    foreach (var node in c.Nodes)
                    {
                        c.Work();
                        if (TryGet(node.Dictionary, "AF", out _))
                        { variableRootChoiceOwnerArrays = true; break; }
                        foreach (var widget in node.Widgets)
                        {
                            c.Work();
                            if (TryGet(widget.Dictionary, "AF", out _))
                            { variableRootChoiceOwnerArrays = true; break; }
                        }
                        if (variableRootChoiceOwnerArrays) break;
                    }
                if (roots.Items.Count == 3 && (choiceRootProfile || threeWidgetChoiceOwnerLocations
                    || threeMixedWidgetChoiceOwnerLocations || threeRootDualChoiceOwnerLocations
                    || threeRootChoiceFieldOwnerMask is not null || threeRootChoiceAfCandidate
                    || variableRootChoiceOwnerArrays)
                    || twoRootChoiceAfCandidate || variableRootChoiceOwnerArrays)
                {
                    multipleWidgetedChoiceAssociatedFiles = await AdmitWidgetedChoiceAssociatedFiles(
                        c, catalog, form, roots, pages, roots.Items.Count,
                        mixedWidgetedChoiceOwnerLocations, widgetWidgetChoiceOwnerLocations,
                        dualFieldWidgetChoiceOwnerLocations, threeWidgetChoiceOwnerLocations,
                        threeMixedWidgetChoiceOwnerLocations, threeRootChoiceFieldOwnerMask,
                        threeRootDualChoiceOwnerLocations, variableRootChoiceOwnerArrays).ConfigureAwait(false);
                    if (!multipleWidgetedChoiceAssociatedFiles)
                        throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-054", sourceOffset: origin);
                }
            }
            foreach (var node in c.Nodes)
            {
                c.Work();
                bool textField = await FormEffective(c,node,form,"FT").ConfigureAwait(false) is Name fieldType
                    && Matches(fieldType.Bytes,"Tx");
                bool hasAssociatedFiles = TryGet(node.Dictionary, "AF", out var associatedFiles) && associatedFiles is not Null;
                bool checkboxAssociatedFile = false;
                if (hasAssociatedFiles && !mixedWidgetedCheckboxAssociatedFiles && !textField
                    && await FormEffective(c,node,form,"FT").ConfigureAwait(false) is Name checkboxType
                    && Matches(checkboxType.Bytes,"Btn"))
                {
                    if (!await AdmitWidgetedCheckboxAssociatedFile(c, node, catalog, form, roots, pages)
                        .ConfigureAwait(false))
                        throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: origin);
                    checkboxAssociatedFile = true;
                }
                bool choiceAssociatedFile = (widgetedChoiceAssociatedFile || widgetedDropdownChoiceAssociatedFile
                    || widgetedEditableComboChoiceAssociatedFile
                    || multipleWidgetedChoiceAssociatedFiles || widgetedChoiceFieldAndWidgetAssociatedFiles) && hasAssociatedFiles;
                if (!mixedWidgetedCheckboxAssociatedFiles && !multipleWidgetedChoiceAssociatedFiles
                    && !widgetedChoiceFieldAndWidgetAssociatedFiles)
                    CaptureSanitizationWidgetedTextFieldAssociatedFile(c,node,textField || checkboxAssociatedFile || choiceAssociatedFile,origin,
                        choiceAssociatedFile ? sanitizationWidgetedChoiceAppearanceReferences : null);
            }
            if (mixedWidgetedCheckboxAssociatedFiles)
                CaptureSanitizationMixedWidgetedCheckboxAssociatedFiles(c, roots, origin);
            if (multipleWidgetedChoiceAssociatedFiles)
                CaptureSanitizationWidgetedChoiceAssociatedFiles(c, roots, origin,
                    mixedWidgetedChoiceOwnerLocations, widgetWidgetChoiceOwnerLocations,
                    dualFieldWidgetChoiceOwnerLocations, threeWidgetChoiceOwnerLocations,
                    threeMixedWidgetChoiceOwnerLocations, threeRootChoiceFieldOwnerMask,
                    threeRootDualChoiceOwnerLocations, variableRootChoiceOwnerArrays);
            if (widgetedChoiceWidgetAssociatedFile)
                CaptureSanitizationWidgetedChoiceWidgetAssociatedFile(c, origin);
            if (widgetedChoiceFieldAndWidgetAssociatedFiles)
                CaptureSanitizationWidgetedChoiceFieldAndWidgetAssociatedFiles(c, origin);
            c.Reserve(256);var widgetDomains=new SortedDictionary<string,List<FormNode>>(new FormTextComparer(c));
            foreach(var node in c.Nodes)
            {
                c.Work();if(!node.Terminal)continue;
                if(!widgetDomains.TryGetValue(node.Full,out var group)){c.Reserve(256);group=[];widgetDomains.Add(node.Full,group);}
                c.Add(group,node);
            }
            foreach(var domain in widgetDomains.Values)
            {
                int count=0;foreach(var node in domain){c.Work();count=checked(count+node.Widgets.Count);}
                int offset=0;foreach(var node in domain){c.Work();node.LogicalWidgetCount=count;node.LogicalWidgetOffset=offset;offset+=node.Widgets.Count;}
            }
            var fields=new List<PdfFormFieldInfo>();
            var hierarchy=new List<PdfFormHierarchyNode>();
            c.Reserve(256);var fieldNames=new SortedDictionary<string,int>(new FormTextComparer(c));
            foreach(var n in c.Nodes)
            {
                c.Node(); c.Reserve(192);
                c.Add(hierarchy,new PdfFormHierarchyNode(hierarchy.Count,n.Parent,n.Partial,n.Full,n.Terminal,c.Array(n.Children)));
                if(!n.Terminal)continue;
                if (n.RemoveSanitizationHiddenTextField || n.RemoveSanitizationHiddenChoiceField
                    || n.RemoveSanitizationHiddenButtonField) continue;
                var info=await FormField(c,n,form,pages).ConfigureAwait(false);
                if(fieldNames.TryGetValue(info.FullName,out int previous))
                {
                    // Compatible unnamed representations retain their topology
                    // while sharing one logical terminal inventory row.
                    var first=c.Nodes[fields[previous].HierarchyIndex];
                    c.Work((first.PrivateValue?.Length??0)+(n.PrivateValue?.Length??0)+(first.PrivateDefaultValue?.Length??0)+(n.PrivateDefaultValue?.Length??0));
                    c.Work((long)(first.PrivateRichXml?.Length??0)+(n.PrivateRichXml?.Length??0)+(first.PrivateDefaultStyle?.Length??0)+(n.PrivateDefaultStyle?.Length??0));
                    if(first.PrivateValue!=n.PrivateValue || first.PrivateDefaultValue!=n.PrivateDefaultValue || first.PrivateRichXml!=n.PrivateRichXml || first.PrivateDefaultStyle!=n.PrivateDefaultStyle || !SameButtonOptions(first.ButtonOptions,n.ButtonOptions) || !FormEquivalent(c,fields[previous],info))throw FormUnsupported(origin);
                    fields[previous]=FormMerge(c,fields[previous],info);
                }
                else {c.Node();c.Reserve(192);fieldNames.Add(info.FullName,fields.Count);c.Add(fields,info);}
            }
            foreach(var w in c.Widgets) { c.Work(); if(!w.Owned)throw FormMalformed(origin); }
            foreach(var field in fields)FormButtonDomain(c,field);
            c.Reserve(256);
            var snapshot=new PdfForm(c.Array(fields),c.Array(hierarchy),need,sig);
            if (importCopier is not null) await importCopier.CaptureForm(c,form,snapshot,pages).ConfigureAwait(false);
            budget.Check(origin);
            if(retainFormInspection)
            {
                inspectedForm=snapshot;inspectedFormStorage=checked(inspectedFormStorage+c.Storage);c.Storage=0;
            }
            bool SameButtonOptions(string[]? a,string[]? b)
            {
                if(a is null||b is null)return a is null&&b is null;if(a.Length!=b.Length)return false;
                for(int i=0;i<a.Length;i++){c.Work(a[i].Length+b[i].Length);if(a[i]!=b[i])return false;}return true;
            }
        }
        finally { pages.Clear(); }
    }

    private async ValueTask PreflightWidgetedChoiceDaFontAcroFormDefault(FormContext c, Dictionary form, Array roots)
    {
        if (!sanitizationAttachmentsSelected || !TryGet(form, "DR", out _)
            || !TryGet(form, "DA", out var rawDefaultAppearance)
            || rawDefaultAppearance is not (Null or Reference))
            return;
        if (roots.Items.Count > c.Limits.MaxFormFields) return;

        for (int i = 0; i < roots.Items.Count; i++)
        {
            c.Work();
            if (roots.Items[i] is not Reference rootReference) continue;
            var root = c.Asynchronous
                ? await ReadImportObjectAsync(rootReference).ConfigureAwait(false)
                : ReadImportObject(rootReference);
            if (root.Stream || root.Value is not Dictionary dictionary
                || !TryGet(dictionary, "FT", out var rawType)
                || rawType is not Name fieldType || !Matches(fieldType.Bytes, "Ch"))
                continue;

            // Keep raw AcroForm DA ownership visible to the selected Choice
            // sanitizer profile. Validate an indirect reference through the
            // normal bounded resolver so fatal reference/grammar and limit
            // failures retain their native behavior, but never use its value
            // as an effective DA. Generic effective-DA resolution would erase
            // that distinction before profile admission.
            if (rawDefaultAppearance is Reference indirectDefaultAppearance)
                _ = await c.Resolve(indirectDefaultAppearance).ConfigureAwait(false);
            throw FormUnsupported(c.Origin);
        }
    }

    private async ValueTask<bool> AdmitHiddenUnwidgetedTextFieldRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        var node = c.Nodes[0];
        if (sourceStructure is not null
            || !TryGet(catalog, "Type", out var rawCatalogType) || rawCatalogType is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog")
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array directFields
            || directFields.Items.Count != 1 || directFields.Items[0] is not Reference directField
            || directField != node.Reference || roots.Items.Count != 1 || roots.Items[0] is not Reference fieldReference
            || fieldReference != node.Reference || c.Widgets.Count != 0 || node.Widgets.Count != 0
            || node.Parent is not null || node.Children.Count != 0
            || !TryGet(node.Dictionary, "FT", out var rawFieldType) || rawFieldType is not Name fieldType
            || !Matches(fieldType.Bytes, "Tx")
            || !TryGet(node.Dictionary, "T", out var rawName) || rawName is not Text
            || !TryGet(node.Dictionary, "V", out var rawValue) || rawValue is not Text
            || TryGet(node.Dictionary, "Ff", out var rawFlags) && rawFlags is not Number { Integer: 0 }
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm")
            || !OnlyKeys(form, "Fields")
            || !OnlyKeys(node.Dictionary, "FT", "T", "V", "Ff")
            || !OnlyKeys(pages.Pages[0].Dictionary, "Type", "Parent", "MediaBox", "Resources", "Annots")
            || !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false)
            || !ExactPage(pages.Pages[0].Dictionary)
            || !TryGet(pages.Pages[0].Dictionary, "Resources", out var rawResources)
            || rawResources is not Dictionary resources || resources.Items.Count != 0
            || TryGet(pages.Pages[0].Dictionary, "Annots", out var rawAnnotations)
                && rawAnnotations is not Array { Items.Count: 0 })
            return false;

        node.RemoveSanitizationHiddenTextField = true;
        CaptureSanitizationHiddenTextField(node.Reference, null, c.Origin);
        return true;

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }

        bool ExactPage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Type", out var rawType) || rawType is not Name pageType
                || !Matches(pageType.Bytes, "Page")
                || !TryGet(dictionary, "MediaBox", out var rawBox) || rawBox is not Array box || box.Items.Count != 4)
                return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 }
                && !TryGet(dictionary, "Contents", out _);
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parent
                || !OnlyKeys(parent, "Type", "Kids", "Count")
                || !TryGet(parent, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parent, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parent, "Kids", out var rawKids) || rawKids is not Array kids
                || kids.Items.Count != 1 || kids.Items[0] is not Reference child || child != sourcePage.Reference)
                return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenUnwidgetedTextFieldChainRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        int count = c.Nodes.Count;
        if (count < 2 || count > c.Limits.MaxFormFields || roots.Items.Count == 0
            || roots.Items.Count > count || roots.Items.Count > c.Limits.MaxFormFields
            || !TryGet(form, "Fields", out var rawFieldRoots) || rawFieldRoots is not Array fieldRoots
            || fieldRoots.Items.Count != roots.Items.Count)
            return false;

        for (int rootIndex = 0; rootIndex < roots.Items.Count; rootIndex++)
        {
            c.Work();
            if (roots.Items[rootIndex] is not Reference expectedRoot
                || fieldRoots.Items[rootIndex] is not Reference fieldRoot
                || fieldRoot != expectedRoot)
                return false;
        }
        int terminalCount = 0;
        int observedRoots = 0;
        for (int i = 0; i < count; i++)
        {
            c.Work();
            var node = c.Nodes[i];
            if (node.Depth < 1 || node.Depth > c.Limits.MaxFormDepth
                || node.Depth > budget.Limits.MaxReferenceTraversalDepth
                || importLimits is not null && node.Depth > importLimits.MaxReferenceDepth
                || node.Parent is { } parentIndex && (parentIndex < 0 || parentIndex >= i)
                || node.Widgets.Count != 0)
                return false;

            bool terminal = node.Children.Count == 0;
            if (terminal)
            {
                if (node.Children.Count != 0 || !node.Terminal || TryGet(node.Dictionary, "Kids", out _))
                    return false;
                terminalCount++;
            }
            else if (node.Terminal || !TryGet(node.Dictionary, "Kids", out var rawKids)
                || rawKids is not Array kids || kids.Items.Count != node.Children.Count)
            {
                return false;
            }
            else
            {
                for (int childIndex = 0; childIndex < node.Children.Count; childIndex++)
                {
                    c.Work();
                    int childNodeIndex = node.Children[childIndex];
                    if (childNodeIndex <= i || childNodeIndex >= count
                        || c.Nodes[childNodeIndex].Parent != i
                        || kids.Items[childIndex] is not Reference child
                        || child != c.Nodes[childNodeIndex].Reference)
                        return false;
                }
            }

            if (node.Parent is null)
            {
                if (observedRoots >= roots.Items.Count
                    || roots.Items[observedRoots] is not Reference expectedRoot
                    || expectedRoot != node.Reference
                    || !TryGet(node.Dictionary, "FT", out var rawType) || rawType is not Name fieldType
                    || !Matches(fieldType.Bytes, "Tx"))
                    return false;
                observedRoots++;
            }
            else if (node.Parent is not { } expectedParent
                || !TryGet(node.Dictionary, "Parent", out var rawParent)
                || rawParent is not Reference parent || parent != c.Nodes[expectedParent].Reference)
            {
                return false;
            }

            if (!TryGet(node.Dictionary, "T", out var rawName) || rawName is not Text)
                return false;
            bool hasValue = TryGet(node.Dictionary, "V", out var rawValue);
            if (hasValue && rawValue is not Text) return false;
            bool hasRichValue = TryGet(node.Dictionary, "RV", out var rawRichValue);
            if (hasRichValue)
            {
                if (rawRichValue is Text) { }
                else if (rawRichValue is Reference richReference)
                {
                    var richHeader = c.Asynchronous
                        ? await ReadImportObjectAsync(richReference).ConfigureAwait(false)
                        : ReadImportObject(richReference);
                    if (!richHeader.Stream || richHeader.Value is not Dictionary richDictionary
                        || !TryGet(richDictionary, "Length", out _) || TryGet(richDictionary, "F", out _)
                        || !UniqueKeys(richDictionary)) return false;
                    c.Text(richHeader.Length);
                    c.Reserve(64);
                    node.SanitizationHiddenRichValueStream = richReference;
                }
                else return false;
            }
            if (!MetadataShape(node.Dictionary)) return false;
            if (node.Parent is null
                ? !OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "Kids", "V", "DV", "RV", "DA", "DS", "Q", "Ff", "MaxLen")
                : !OnlyKeys(node.Dictionary, "Parent", "T", "TU", "TM", "Kids", "V", "DV", "RV", "DA", "DS", "Q", "Ff", "MaxLen"))
                return false;
        }

        if (terminalCount == 0 || !ExactPathValueOwnership()
            || c.Widgets.Count != 0
            || sourceStructure is not null
            || !TryGet(catalog, "Type", out var rawCatalogType) || rawCatalogType is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog")
            || observedRoots != roots.Items.Count
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm") || !OnlyKeys(form, "Fields")
            || !OnlyKeys(pages.Pages[0].Dictionary, "Type", "Parent", "MediaBox", "Resources")
            || !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false)
            || !ExactPage(pages.Pages[0].Dictionary)
            || !TryGet(pages.Pages[0].Dictionary, "Resources", out var rawResources)
            || rawResources is not Dictionary resources || resources.Items.Count != 0)
            return false;

        for (int i = 0; i < count; i++)
        {
            if (c.Nodes[i].SanitizationHiddenRichValueStream is not { } stream) continue;
            for (int fieldIndex = 0; fieldIndex < count; fieldIndex++)
            {
                c.Work(1);
                if (stream == c.Nodes[fieldIndex].Reference) return false;
            }
            for (int previous = 0; previous < i; previous++)
            {
                c.Work(1);
                if (stream == c.Nodes[previous].SanitizationHiddenRichValueStream) return false;
            }
        }

        foreach (var node in c.Nodes) node.RemoveSanitizationHiddenTextField = true;
        CaptureSanitizationHiddenTextFieldChain(c.Nodes, terminalCount, c.Origin);
        return true;

        bool ExactPathValueOwnership()
        {
            for (int i = 0; i < count; i++)
            {
                if (c.Nodes[i].Children.Count != 0) continue;
                int valueOwners = 0;
                int richValueOwners = 0;
                int pathNodeIndex = i;
                while (true)
                {
                    c.Work();
                    var pathNode = c.Nodes[pathNodeIndex];
                    if (TryGet(pathNode.Dictionary, "V", out _)
                        && ++valueOwners > 1)
                        return false;
                    if (TryGet(pathNode.Dictionary, "RV", out _)
                        && ++richValueOwners > 1)
                        return false;
                    if (pathNode.Parent is not { } parentIndex) break;
                    pathNodeIndex = parentIndex;
                }
                if (valueOwners != 1) return false;
            }
            return true;
        }

        bool MetadataShape(Dictionary dictionary)
        {
            bool hasTu = TryGet(dictionary, "TU", out var tu);
            bool hasTm = TryGet(dictionary, "TM", out var tm);
            bool hasDa = TryGet(dictionary, "DA", out var da);
            bool hasDs = TryGet(dictionary, "DS", out var ds);
            bool hasQ = TryGet(dictionary, "Q", out var q);
            bool hasFf = TryGet(dictionary, "Ff", out var ff);
            bool hasMaxLen = TryGet(dictionary, "MaxLen", out var maxLen);
            bool hasDv = TryGet(dictionary, "DV", out var dv);
            bool hasRv = TryGet(dictionary, "RV", out var rv);
            return (!hasTu || tu is Text) && (!hasTm || tm is Text)
                && (!hasDa || da is Text) && (!hasDs || ds is Text)
                && (!hasQ || q is Number { Integer: 0 or 1 or 2 })
                && (!hasFf || ff is Number { Integer: >= 0 and <= 4294967295 })
                && (!hasMaxLen || maxLen is Number { Integer: 0 or 1 or 2147483647 })
                && (!hasDv || dv is Text) && (!hasRv || rv is Text or Reference);
        }

        bool UniqueKeys(Dictionary dictionary)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
            }
            return true;
        }

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
            }
            return true;
        }

        bool ExactPage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Type", out var rawType) || rawType is not Name pageType
                || !Matches(pageType.Bytes, "Page")
                || !TryGet(dictionary, "MediaBox", out var rawBox) || rawBox is not Array box || box.Items.Count != 4)
                return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 }
                && !TryGet(dictionary, "Contents", out _) && !TryGet(dictionary, "Annots", out _);
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parent
                || !OnlyKeys(parent, "Type", "Kids", "Count")
                || !TryGet(parent, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parent, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parent, "Kids", out var rawKids) || rawKids is not Array kids
                || kids.Items.Count != 1 || kids.Items[0] is not Reference pageReference
                || pageReference != sourcePage.Reference)
                return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenMixedUnwidgetedFormRootsRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        int count = c.Nodes.Count;
        if (count < 2 || count > c.Limits.MaxFormFields || roots.Items.Count < 2
            || roots.Items.Count > count || pages.Pages.Count != 1 || sourceStructure is not null
            || c.Widgets.Count != 0 || !TryGet(catalog, "Type", out var rawCatalogType)
            || rawCatalogType is not Name catalogType || !Matches(catalogType.Bytes, "Catalog")
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array fieldRoots
            || fieldRoots.Items.Count != roots.Items.Count
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm") || !OnlyKeys(form, "Fields")
            || !OnlyKeys(pages.Pages[0].Dictionary, "Type", "Parent", "MediaBox", "Resources")
            || !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false)
            || !ExactPage(pages.Pages[0].Dictionary)
            || !TryGet(pages.Pages[0].Dictionary, "Resources", out var rawResources)
            || rawResources is not Dictionary resources || resources.Items.Count != 0)
            return false;

        c.Reserve(checked(64L + roots.Items.Count + 4L * count));
        var rootTypes = new byte[roots.Items.Count];
        int textRoots = 0, choiceRoots = 0, buttonRoots = 0, terminalTextCount = 0;
        for (int rootIndex = 0; rootIndex < roots.Items.Count; rootIndex++)
        {
            c.Work(1);
            if (roots.Items[rootIndex] is not Reference expectedRoot
                || fieldRoots.Items[rootIndex] is not Reference fieldRoot || fieldRoot != expectedRoot)
                return false;
            for (int previousRoot = 0; previousRoot < rootIndex; previousRoot++)
            {
                c.Work(1);
                if (roots.Items[previousRoot] is Reference previous
                    && previous == expectedRoot) return false;
            }
            int nodeIndex = FindRoot(expectedRoot);
            if (nodeIndex < 0) return false;
            var node = c.Nodes[nodeIndex];
            if (!TryGet(node.Dictionary, "FT", out var rawType) || rawType is not Name type)
                return false;
            if (Matches(type.Bytes, "Tx")) { rootTypes[rootIndex] = 1; textRoots++; }
            else if (Matches(type.Bytes, "Ch")) { rootTypes[rootIndex] = 2; choiceRoots++; }
            else if (Matches(type.Bytes, "Btn")) { rootTypes[rootIndex] = 3; buttonRoots++; }
            else return false;
        }
        if ((textRoots == 0 ? 0 : 1) + (choiceRoots == 0 ? 0 : 1) + (buttonRoots == 0 ? 0 : 1) < 2) return false;

        var rootForNode = new int[count];
        System.Array.Fill(rootForNode, -1);
        for (int i = 0; i < count; i++)
        {
            c.Work(1);
            int current = i;
            while (c.Nodes[current].Parent is { } parent)
            {
                c.Work(1);
                if (parent < 0 || parent >= current) return false;
                current = parent;
            }
            int rootIndex = RootIndex(c.Nodes[current].Reference);
            if (rootIndex < 0) return false;
            rootForNode[i] = rootIndex;
        }

        for (int i = 0; i < count; i++)
        {
            c.Work(1);
            var node = c.Nodes[i];
            int rootIndex = rootForNode[i];
            byte profile = rootTypes[rootIndex];
            if (node.Depth < 1 || node.Depth > c.Limits.MaxFormDepth
                || node.Depth > budget.Limits.MaxReferenceTraversalDepth
                || importLimits is not null && node.Depth > importLimits.MaxReferenceDepth
                || node.Widgets.Count != 0)
                return false;

            if (profile == 1)
            {
                bool terminal = node.Children.Count == 0;
                if (node.Parent is null)
                {
                    if (roots.Items[rootIndex] is not Reference expected || expected != node.Reference
                        || !TryGet(node.Dictionary, "FT", out var rawType) || rawType is not Name type
                        || !Matches(type.Bytes, "Tx")) return false;
                }
                else if (node.Parent is not { } parentIndex
                    || !TryGet(node.Dictionary, "Parent", out var rawParent)
                    || rawParent is not Reference parent || parent != c.Nodes[parentIndex].Reference)
                    return false;

                if (terminal)
                {
                    if (!node.Terminal || TryGet(node.Dictionary, "Kids", out _)) return false;
                    terminalTextCount++;
                }
                else if (node.Terminal || !TryGet(node.Dictionary, "Kids", out var rawKids)
                    || rawKids is not Array kids || kids.Items.Count != node.Children.Count)
                    return false;
                else for (int childIndex = 0; childIndex < node.Children.Count; childIndex++)
                {
                    c.Work(1);
                    int childNodeIndex = node.Children[childIndex];
                    if (childNodeIndex <= i || childNodeIndex >= count
                        || rootForNode[childNodeIndex] != rootIndex
                        || c.Nodes[childNodeIndex].Parent != i
                        || kids.Items[childIndex] is not Reference child
                        || child != c.Nodes[childNodeIndex].Reference) return false;
                }
                if (!TryGet(node.Dictionary, "T", out var rawName) || rawName is not Text) return false;
                bool hasValue = TryGet(node.Dictionary, "V", out var rawValue);
                if (hasValue && rawValue is not Text) return false;
                bool hasRichValue = TryGet(node.Dictionary, "RV", out var rawRichValue);
                if (hasRichValue)
                {
                    if (rawRichValue is Text) { }
                    else if (rawRichValue is Reference richReference)
                    {
                        var richHeader = c.Asynchronous
                            ? await ReadImportObjectAsync(richReference).ConfigureAwait(false)
                            : ReadImportObject(richReference);
                        if (!richHeader.Stream || richHeader.Value is not Dictionary richDictionary
                            || !TryGet(richDictionary, "Length", out _) || TryGet(richDictionary, "F", out _)
                            || !UniqueKeys(richDictionary, c)) return false;
                        c.Text(richHeader.Length);
                        c.Reserve(64);
                        node.SanitizationHiddenRichValueStream = richReference;
                    }
                    else return false;
                }
                if (!MetadataShape(node.Dictionary)
                    || !(node.Parent is null
                        ? OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "Kids", "V", "DV", "RV", "DA", "DS", "Q", "Ff", "MaxLen")
                        : OnlyKeys(node.Dictionary, "Parent", "T", "TU", "TM", "Kids", "V", "DV", "RV", "DA", "DS", "Q", "Ff", "MaxLen")))
                    return false;
                node.RemoveSanitizationHiddenTextField = true;
            }
            else
            {
                if (profile == 2)
                {
                    if ((node.Parent is not null || node.Children.Count != 0)
                        && TryGet(node.Dictionary, "Ff", out var rawChoiceFlags)
                        && rawChoiceFlags is not Number { Integer: 0 }) return false;
                    if (node.Parent is null)
                    {
                        if (roots.Items[rootIndex] is not Reference expectedChoiceRoot
                            || expectedChoiceRoot != node.Reference) return false;
                        if (node.Children.Count == 0)
                        {
                            if (!node.Terminal || !TryGet(node.Dictionary, "FT", out var rawFlatChoiceType)
                                || rawFlatChoiceType is not Name flatChoiceType || !Matches(flatChoiceType.Bytes, "Ch")
                                || !TryGet(node.Dictionary, "T", out var rawFlatChoiceName) || rawFlatChoiceName is not Text
                                || !await ValidateHiddenUnwidgetedChoiceRoot(c, node, true).ConfigureAwait(false)) return false;
                            node.RemoveSanitizationHiddenChoiceField = true;
                            continue;
                        }
                        if (!TryGet(node.Dictionary, "FT", out var rawChoiceType)
                            || rawChoiceType is not Name choiceType || !Matches(choiceType.Bytes, "Ch")) return false;
                    }
                    else
                    {
                        if (node.Parent is not { } choiceParentIndex
                            || !TryGet(node.Dictionary, "Parent", out var rawChoiceParent)
                            || rawChoiceParent is not Reference choiceParentReference
                            || choiceParentReference != c.Nodes[choiceParentIndex].Reference
                            || TryGet(node.Dictionary, "FT", out _)) return false;
                    }

                    if (!TryGet(node.Dictionary, "T", out var rawChoiceName) || rawChoiceName is not Text) return false;
                    if (node.Children.Count == 0)
                    {
                        bool parentOwnsCurrentValue = false;
                        for (int ancestor = node.Parent ?? -1; ancestor >= 0; ancestor = c.Nodes[ancestor].Parent ?? -1)
                        {
                            c.Work(1);
                            if (TryGet(c.Nodes[ancestor].Dictionary, "V", out _)) parentOwnsCurrentValue = true;
                        }
                        if (!node.Terminal || !await ValidateHiddenUnwidgetedChoiceRoot(c, node, true,
                                inheritedType: node.Parent is not null,
                                parentOwnsCurrentValue: parentOwnsCurrentValue).ConfigureAwait(false)) return false;
                        node.RemoveSanitizationHiddenChoiceField = true;
                    }
                    else
                    {
                        if (node.Terminal || node.Children.Count == 0
                            || node.Parent is not null && node.Children.Count != 1
                            || !TryGet(node.Dictionary, "Kids", out var rawChoiceKids)
                            || rawChoiceKids is not Array choiceKids || choiceKids.Items.Count != node.Children.Count
                            || !(node.Parent is null
                                ? OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "DV", "DA", "DS", "V", "RV", "Kids", "Ff")
                                : OnlyKeys(node.Dictionary, "Parent", "T", "TU", "TM", "DV", "DA", "DS", "V", "RV", "Kids", "Ff")))
                            return false;

                        bool hasChoiceAlternateName = TryGet(node.Dictionary, "TU", out var rawChoiceAlternateName);
                        bool hasChoiceMappingName = TryGet(node.Dictionary, "TM", out var rawChoiceMappingName);
                        bool hasDefaultValue = TryGet(node.Dictionary, "DV", out var rawDefaultValue);
                        bool hasDefaultAppearance = TryGet(node.Dictionary, "DA", out var rawDefaultAppearance);
                        bool hasDefaultStyle = TryGet(node.Dictionary, "DS", out var rawDefaultStyle);
                        bool hasCurrentValue = TryGet(node.Dictionary, "V", out var rawCurrentValue);
                        bool hasRichValue = TryGet(node.Dictionary, "RV", out var rawRichValue);
                        if (hasChoiceAlternateName && rawChoiceAlternateName is not Text
                            || hasChoiceMappingName && rawChoiceMappingName is not Text
                            || hasDefaultValue && rawDefaultValue is not Text
                            || hasDefaultAppearance && rawDefaultAppearance is not Text
                            || hasDefaultStyle && rawDefaultStyle is not Text
                            || hasCurrentValue && rawCurrentValue is not Text
                            || hasRichValue && rawRichValue is not Text and not Reference) return false;
                        if (node.Parent is null && node.Children.Count > 1 && hasCurrentValue) return false;

                        long metadataBytes = 0;
                        if (hasChoiceAlternateName) metadataBytes = checked(metadataBytes + ((Text)rawChoiceAlternateName!).RawBytes.Length);
                        if (hasChoiceMappingName) metadataBytes = checked(metadataBytes + ((Text)rawChoiceMappingName!).RawBytes.Length);
                        if (hasDefaultValue) metadataBytes = checked(metadataBytes + ((Text)rawDefaultValue!).RawBytes.Length);
                        if (hasDefaultAppearance) metadataBytes = checked(metadataBytes + ((Text)rawDefaultAppearance!).RawBytes.Length);
                        if (hasDefaultStyle) metadataBytes = checked(metadataBytes + ((Text)rawDefaultStyle!).RawBytes.Length);
                        if (hasCurrentValue) metadataBytes = checked(metadataBytes + ((Text)rawCurrentValue!).RawBytes.Length);
                        if (hasRichValue && rawRichValue is Text directRichValue)
                            metadataBytes = checked(metadataBytes + directRichValue.RawBytes.Length);

                        for (int childPosition = 0; childPosition < node.Children.Count; childPosition++)
                        {
                            c.Work(1);
                            int childIndex = node.Children[childPosition];
                            if (childIndex <= i || childIndex >= count
                                || rootForNode[childIndex] != rootIndex
                                || c.Nodes[childIndex].Parent != i
                                || choiceKids.Items[childPosition] is not Reference choiceChildReference
                                || c.Nodes[childIndex].Reference != choiceChildReference
                                || node.Children.Count > 1 && c.Nodes[childIndex].Children.Count != 0)
                                return false;
                            for (int priorChild = 0; priorChild < childPosition; priorChild++)
                            {
                                c.Work(1);
                                if (node.Children[priorChild] == childIndex
                                    || choiceKids.Items[priorChild] is Reference priorReference
                                        && priorReference == choiceChildReference) return false;
                            }
                        }

                        if (hasRichValue && rawRichValue is Reference richReference)
                        {
                            var richHeader = c.Asynchronous
                                ? await ReadImportObjectAsync(richReference).ConfigureAwait(false)
                                : ReadImportObject(richReference);
                            if (!richHeader.Stream || richHeader.Value is not Dictionary richDictionary
                                || !TryGet(richDictionary, "Length", out _) || TryGet(richDictionary, "F", out _)
                                || !UniqueKeys(richDictionary, c)) return false;
                            c.Text(richHeader.Length);
                            c.Reserve(64);
                            node.SanitizationHiddenRichValueStream = richReference;
                        }
                        c.Text(metadataBytes);
                    }
                    continue;
                }

                if (profile != 3 || !TryGet(node.Dictionary, "T", out var rawName) || rawName is not Text)
                    return false;
                bool root = node.Parent is null;
                if (root)
                {
                    if (roots.Items[rootIndex] is not Reference expectedRoot || expectedRoot != node.Reference
                        || !TryGet(node.Dictionary, "FT", out var rawType) || rawType is not Name type
                        || !Matches(type.Bytes, "Btn")) return false;
                }
                else if (node.Parent is not { } parentIndex
                    || !TryGet(node.Dictionary, "Parent", out var rawParent)
                    || rawParent is not Reference parent || parent != c.Nodes[parentIndex].Reference
                    || TryGet(node.Dictionary, "FT", out _)) return false;

                if (TryGet(node.Dictionary, "Ff", out var rawFlags) && rawFlags is not Number { Integer: 0 })
                    return false;
                bool hasAlternateName = TryGet(node.Dictionary, "TU", out var rawAlternateName);
                bool hasMappingName = TryGet(node.Dictionary, "TM", out var rawMappingName);
                if (hasAlternateName && rawAlternateName is not Text || hasMappingName && rawMappingName is not Text)
                    return false;
                long metadataTextBytes = 0;
                if (hasAlternateName) metadataTextBytes = checked(metadataTextBytes + ((Text)rawAlternateName!).RawBytes.Length);
                if (hasMappingName) metadataTextBytes = checked(metadataTextBytes + ((Text)rawMappingName!).RawBytes.Length);
                c.Text(metadataTextBytes);

                if (node.Children.Count == 0)
                {
                    if (!node.Terminal || TryGet(node.Dictionary, "Kids", out _)) return false;
                    bool hasDefaultValue = TryGet(node.Dictionary, "DV", out var rawDefaultValue);
                    if (hasDefaultValue && (rawDefaultValue is not Name defaultValue
                        || !Matches(defaultValue.Bytes, "Off") && !Matches(defaultValue.Bytes, "Yes"))) return false;
                    if (!TryGet(node.Dictionary, "V", out var rawValue) || rawValue is not Name value
                        || !Matches(value.Bytes, "Off") && !Matches(value.Bytes, "Yes")
                        || !(root
                            ? OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "V", "DV", "Ff")
                            : OnlyKeys(node.Dictionary, "Parent", "T", "TU", "TM", "V", "DV", "Ff"))) return false;
                }
                else
                {
                    if (node.Terminal || node.Children.Count != 1
                        || !TryGet(node.Dictionary, "Kids", out var rawKids) || rawKids is not Array kids
                        || kids.Items.Count != 1 || kids.Items[0] is not Reference childReference
                        || node.Parent is null && (TryGet(node.Dictionary, "V", out _)
                            || TryGet(node.Dictionary, "DV", out _))
                        || !(root
                            ? OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "Kids", "Ff")
                            : OnlyKeys(node.Dictionary, "Parent", "T", "TU", "TM", "Kids", "Ff"))) return false;
                    int childIndex = node.Children[0];
                    if (childIndex <= i || childIndex >= count || rootForNode[childIndex] != rootIndex
                        || c.Nodes[childIndex].Parent != i
                        || c.Nodes[childIndex].Reference != childReference) return false;
                }
                node.RemoveSanitizationHiddenButtonField = true;
            }
        }

        for (int i = 0; i < count; i++)
        {
            if (c.Nodes[i].SanitizationHiddenRichValueStream is not { } stream) continue;
            for (int fieldIndex = 0; fieldIndex < count; fieldIndex++)
            {
                c.Work(1);
                if (stream == c.Nodes[fieldIndex].Reference) return false;
            }
            for (int previous = 0; previous < i; previous++)
            {
                c.Work(1);
                if (stream == c.Nodes[previous].SanitizationHiddenRichValueStream) return false;
            }
        }

        for (int rootIndex = 0; rootIndex < roots.Items.Count; rootIndex++)
        {
            if (rootTypes[rootIndex] != 1 && rootTypes[rootIndex] != 2) continue;
            for (int i = 0; i < count; i++)
            {
                if (rootForNode[i] != rootIndex || c.Nodes[i].Children.Count != 0) continue;
                int owners = 0, richOwners = 0, current = i;
                while (true)
                {
                    c.Work(1);
                    var pathNode = c.Nodes[current];
                    if (TryGet(pathNode.Dictionary, "V", out _) && ++owners > 1) return false;
                    if (TryGet(pathNode.Dictionary, "RV", out _) && ++richOwners > 1) return false;
                    if (pathNode.Parent is not { } parent) break;
                    current = parent;
                }
                int rootNodeIndex = RootNodeIndex(rootIndex);
                if (owners != 1 || richOwners > 1) return false;
                if (rootTypes[rootIndex] == 2 && c.Nodes[rootNodeIndex].Children.Count != 0)
                {
                    int hierarchyNodes = 0;
                    current = i;
                    while (true)
                    {
                        c.Work(1);
                        hierarchyNodes++;
                        if (c.Nodes[current].Parent is not { } parent) break;
                        current = parent;
                    }
                    if (hierarchyNodes < 2) return false;
                }
            }
        }

        for (int i = 0; i < count; i++)
            if (rootTypes[rootForNode[i]] == 2 && c.Nodes[RootNodeIndex(rootForNode[i])].Children.Count != 0)
                c.Nodes[i].RemoveSanitizationHiddenChoiceField = true;

        CaptureSanitizationHiddenMixedFormRoots(c.Nodes, terminalTextCount, choiceRoots, buttonRoots, c.Origin);
        return true;

        int FindRoot(Reference reference)
        {
            for (int i = 0; i < count; i++)
            {
                c.Work(1);
                if (c.Nodes[i].Parent is null && c.Nodes[i].Reference == reference) return i;
            }
            return -1;
        }

        int RootIndex(Reference reference)
        {
            for (int i = 0; i < roots.Items.Count; i++)
            {
                c.Work(1);
                if (roots.Items[i] is Reference candidate && candidate == reference) return i;
            }
            return -1;
        }

        int RootNodeIndex(int rootIndex)
        {
            if (roots.Items[rootIndex] is not Reference reference) return -1;
            return FindRoot(reference);
        }

        bool MetadataShape(Dictionary dictionary)
        {
            bool hasTu = TryGet(dictionary, "TU", out var tu), hasTm = TryGet(dictionary, "TM", out var tm);
            bool hasDa = TryGet(dictionary, "DA", out var da), hasDs = TryGet(dictionary, "DS", out var ds);
            bool hasQ = TryGet(dictionary, "Q", out var q), hasFf = TryGet(dictionary, "Ff", out var ff);
            bool hasMaxLen = TryGet(dictionary, "MaxLen", out var maxLen), hasDv = TryGet(dictionary, "DV", out var dv);
            bool hasRv = TryGet(dictionary, "RV", out var rv);
            return (!hasTu || tu is Text) && (!hasTm || tm is Text) && (!hasDa || da is Text)
                && (!hasDs || ds is Text) && (!hasQ || q is Number { Integer: 0 or 1 or 2 })
                && (!hasFf || ff is Number { Integer: >= 0 and <= 4294967295 })
                && (!hasMaxLen || maxLen is Number { Integer: 0 or 1 or 2147483647 })
                && (!hasDv || dv is Text) && (!hasRv || rv is Text or Reference);
        }

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
            }
            return true;
        }

        bool ExactPage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Type", out var rawType) || rawType is not Name pageType
                || !Matches(pageType.Bytes, "Page")
                || !TryGet(dictionary, "MediaBox", out var rawBox) || rawBox is not Array box || box.Items.Count != 4)
                return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 }
                && !TryGet(dictionary, "Contents", out _) && !TryGet(dictionary, "Annots", out _);
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parent
                || !OnlyKeys(parent, "Type", "Kids", "Count")
                || !TryGet(parent, "Type", out var rawType) || rawType is not Name type
                || !Matches(type.Bytes, "Pages") || !TryGet(parent, "Count", out var rawCount)
                || rawCount is not Number { Integer: 1 } || !TryGet(parent, "Kids", out var rawKids)
                || rawKids is not Array kids || kids.Items.Count != 1
                || kids.Items[0] is not Reference child || child != sourcePage.Reference) return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenButtonFieldRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        if (roots.Items.Count != 1 || c.Nodes.Count != 1 || c.Widgets.Count != 1
            || pages.Pages.Count != 1 || sourceStructure is not null)
            return false;
        var node = c.Nodes[0];
        var widget = node.Widgets.Count == 1 ? node.Widgets[0] : null;
        if (node.Parent is not null || node.Children.Count != 0 || !node.Terminal
            || widget is null || widget.Page != 0 || widget.Reference == node.Reference
            || roots.Items[0] is not Reference root || root != node.Reference
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array fields
            || fields.Items.Count != 1 || fields.Items[0] is not Reference fieldReference
            || fieldReference != node.Reference
            || !TryGet(node.Dictionary, "FT", out var rawFieldType) || rawFieldType is not Name fieldType
            || !Matches(fieldType.Bytes, "Btn")
            || !TryGet(node.Dictionary, "T", out var rawName) || rawName is not Text
            || !TryGet(node.Dictionary, "V", out var rawValue) || rawValue is not Name value
            || !Matches(value.Bytes, "Off") && !Matches(value.Bytes, "Yes")
            || TryGet(node.Dictionary, "Ff", out var rawFieldFlags)
                && rawFieldFlags is not Number { Integer: 0 }
            || !TryGet(node.Dictionary, "Kids", out var rawKids) || rawKids is not Array kids
            || kids.Items.Count != 1 || kids.Items[0] is not Reference widgetReference
            || widgetReference != widget.Reference
            || !TryGet(widget.Dictionary, "F", out var rawWidgetFlags)
            || rawWidgetFlags is not Number { Integer: 2 or 32 }
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm")
            || !OnlyKeys(form, "Fields")
            || !OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "Ff", "V", "DV", "Kids")
            || !OnlyKeys(widget.Dictionary, "Type", "Subtype", "Parent", "P", "Rect", "F")
            || !OnlyKeys(pages.Pages[0].Dictionary, "Type", "Parent", "MediaBox", "Resources", "Annots")
            || !ExactPage(pages.Pages[0].Dictionary)
            || !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false)
            || !TryGet(pages.Pages[0].Dictionary, "Resources", out var rawResources)
            || rawResources is not Dictionary resources || resources.Items.Count != 0
            || !TryGet(pages.Pages[0].Dictionary, "Annots", out var rawAnnotations)
            || rawAnnotations is not Array annotations || annotations.Items.Count != 1
            || annotations.Items[0] is not Reference annotation || annotation != widget.Reference
            || !TryGet(widget.Dictionary, "Type", out var rawWidgetType) || rawWidgetType is not Name widgetType
            || !Matches(widgetType.Bytes, "Annot")
            || !TryGet(widget.Dictionary, "Subtype", out var rawSubtype) || rawSubtype is not Name subtype
            || !Matches(subtype.Bytes, "Widget")
            || !TryGet(widget.Dictionary, "Parent", out var rawParent) || rawParent is not Reference parent
            || parent != node.Reference
            || !TryGet(widget.Dictionary, "P", out var rawPage) || rawPage is not Reference page
            || page != pages.Pages[0].Reference
            || !ExactWidgetRect(widget.Dictionary))
            return false;

        bool hasDefault = TryGet(node.Dictionary, "DV", out var rawDefault);
        if (hasDefault && (rawDefault is not Name defaultValue
            || !Matches(defaultValue.Bytes, "Off") && !Matches(defaultValue.Bytes, "Yes")))
            return false;
        bool hasAlternateName = TryGet(node.Dictionary, "TU", out var rawAlternateName);
        bool hasMappingName = TryGet(node.Dictionary, "TM", out var rawMappingName);
        if (hasAlternateName && rawAlternateName is not Text || hasMappingName && rawMappingName is not Text)
            return false;
        long metadataTextBytes = 0;
        if (hasAlternateName) metadataTextBytes = checked(metadataTextBytes + ((Text)rawAlternateName!).RawBytes.Length);
        if (hasMappingName) metadataTextBytes = checked(metadataTextBytes + ((Text)rawMappingName!).RawBytes.Length);
        c.Text(metadataTextBytes);

        node.RemoveSanitizationHiddenButtonField = true;
        CaptureSanitizationHiddenButtonField(node.Reference, c.Origin, widget.Reference);
        return true;

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }

        bool ExactPage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Type", out var rawType) || rawType is not Name pageType
                || !Matches(pageType.Bytes, "Page")
                || !TryGet(dictionary, "MediaBox", out var rawBox) || rawBox is not Array box
                || box.Items.Count != 4) return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        }

        bool ExactWidgetRect(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Rect", out var rawRect) || rawRect is not Array rect
                || rect.Items.Count != 4) return false;
            return rect.Items[0] is Number { Value: 0 } && rect.Items[1] is Number { Value: 0 }
                && rect.Items[2] is Number { Value: 200 } && rect.Items[3] is Number { Value: 100 };
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parentDictionary
                || !OnlyKeys(parentDictionary, "Type", "Kids", "Count")
                || !TryGet(parentDictionary, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parentDictionary, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parentDictionary, "Kids", out var rawKids) || rawKids is not Array pageKids
                || pageKids.Items.Count != 1 || pageKids.Items[0] is not Reference child
                || child != sourcePage.Reference) return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenMixedWidgetedTextFieldRootsRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        int count = roots.Items.Count;
        if (count < 1 || count > c.Limits.MaxFormFields || c.Nodes.Count < count
            || c.Nodes.Count > c.Limits.MaxFormFields || c.Widgets.Count < count
            || c.Widgets.Count > c.Limits.MaxFormWidgets || pages.Pages.Count == 0
            || sourceStructure is not null
            || !TryGet(catalog, "Type", out var rawCatalogType) || rawCatalogType is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog") || !OnlyKeys(catalog, "Type", "Pages", "AcroForm")
            || !OnlyKeys(form, "Fields") || !TryGet(form, "Fields", out var rawFields)
            || rawFields is not Array fields || fields.Items.Count != count
            || !ExactWidgetPageSet(c, pages)
            || pages.Pages.Count == 1 && !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false))
            return false;

        c.Reserve(checked(64L + 64L * count));
        var capturedRoots = new List<(Reference[] Fields, Reference[] Widgets)>(count);
        c.Reserve(checked(16L + 8L * c.Nodes.Count));
        var fieldNodes = new List<FormNode>(c.Nodes.Count);
        long valueBytes = 0;
        long defaultBytes = 0;
        long alternateNameBytes = 0;
        long richValueBytes = 0;
        for (int rootIndex = 0; rootIndex < count; rootIndex++)
        {
            c.Work(1);
            if (roots.Items[rootIndex] is not Reference rootReference
                || fields.Items[rootIndex] is not Reference formRoot || formRoot != rootReference
                || !TryFindNode(rootReference, out int rootNodeIndex)) return false;
            var root = c.Nodes[rootNodeIndex];
            if (root.Parent is not null || root.Depth != 1 || !HasValidTextFieldFlags(root.Dictionary)
                || !TryGet(root.Dictionary, "FT", out var rawRootType) || rawRootType is not Name rootType
                || !Matches(rootType.Bytes, "Tx") || !HasDirectText(root.Dictionary, "T")) return false;

            c.Reserve(checked(64L + 16L * c.Nodes.Count));
            var rootFields = new List<FormNode>();
            var rootWidgets = new List<FormWidget>();
            var pending = new Stack<(int Node, int RichValueOwners, bool HasEffectiveValue)>();
            c.Reserve(32);
            pending.Push((rootNodeIndex, 0, false));
            while (pending.Count != 0)
            {
                c.Work(1);
                var (nodeIndex, inheritedRichValueOwners, inheritedHasEffectiveValue) = pending.Pop();
                if ((uint)nodeIndex >= (uint)c.Nodes.Count) return false;
                var node = c.Nodes[nodeIndex];
                if (node.Parent is { } parentIndex && (uint)parentIndex >= (uint)c.Nodes.Count) return false;
                if (node.Depth < 1 || node.Depth > c.Limits.MaxFormDepth
                    || node.Depth != (node.Parent is { } parent ? c.Nodes[parent].Depth + 1 : 1)
                    || node.Parent is { } expectedParent && !HasParent(node.Dictionary, c.Nodes[expectedParent].Reference)
                    || !TryGetDirectText(node.Dictionary, "T", out var name)
                    || !HasValidTextFieldFlags(node.Dictionary)) return false;
                foreach (var priorNode in fieldNodes)
                {
                    c.Work(1);
                    if (priorNode.Reference == node.Reference) return false;
                }
                c.Add(fieldNodes, node);
                c.Add(rootFields, node);
                c.Text(name.RawBytes.Length);

                bool isRoot = nodeIndex == rootNodeIndex;
                bool terminal = node.Children.Count == 0;
                if (terminal != node.Terminal || (terminal ? node.Widgets.Count < 1 : node.Widgets.Count != 0))
                    return false;
                if (TryGet(node.Dictionary, "FT", out var rawNodeType)
                    && (!isRoot || rawNodeType is not Name nodeType || !Matches(nodeType.Bytes, "Tx"))) return false;
                if (isRoot && (!TryGet(node.Dictionary, "FT", out rawNodeType)
                    || rawNodeType is not Name rootFieldType || !Matches(rootFieldType.Bytes, "Tx"))) return false;

                if (!(terminal
                    ? isRoot
                        ? OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "DA", "DS", "Q", "RV", "V", "DV", "Ff", "MaxLen", "Kids")
                        : OnlyKeys(node.Dictionary, "Parent", "T", "TU", "TM", "DA", "DS", "Q", "RV", "V", "DV", "Ff", "MaxLen", "Kids")
                    : isRoot
                        ? OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "DA", "DS", "Q", "RV", "V", "DV", "Ff", "Kids")
                        : OnlyKeys(node.Dictionary, "Parent", "T", "TU", "TM", "DA", "DS", "Q", "RV", "V", "DV", "Ff", "Kids"))) return false;

                bool hasEffectiveValue = inheritedHasEffectiveValue;
                if (TryGet(node.Dictionary, "V", out var rawCurrentValue))
                {
                    if (rawCurrentValue is not Text currentValue) return false;
                    valueBytes = checked(valueBytes + currentValue.RawBytes.Length);
                    hasEffectiveValue = true;
                }

                if (TryGet(node.Dictionary, "DV", out var rawDefault))
                {
                    if (rawDefault is not Text defaultValue) return false;
                    defaultBytes = checked(defaultBytes + defaultValue.RawBytes.Length);
                }
                if (TryGet(node.Dictionary, "TU", out var rawAlternateName))
                {
                    if (rawAlternateName is not Text alternateName) return false;
                    alternateNameBytes = checked(alternateNameBytes + alternateName.RawBytes.Length);
                }
                if (TryGet(node.Dictionary, "TM", out var rawMappingName))
                {
                    if (rawMappingName is not Text mappingName) return false;
                    alternateNameBytes = checked(alternateNameBytes + mappingName.RawBytes.Length);
                }
                if (TryGet(node.Dictionary, "DA", out var rawAppearance))
                {
                    if (rawAppearance is not Text appearance) return false;
                    alternateNameBytes = checked(alternateNameBytes + appearance.RawBytes.Length);
                }
                if (TryGet(node.Dictionary, "DS", out var rawStyle))
                {
                    if (rawStyle is not Text style) return false;
                    alternateNameBytes = checked(alternateNameBytes + style.RawBytes.Length);
                }
                if (TryGet(node.Dictionary, "Q", out var rawQuadding)
                    && rawQuadding is not Number { Integer: 0 or 1 or 2 }) return false;
                if (TryGet(node.Dictionary, "RV", out var rawRichValue))
                {
                    if (rawRichValue is not Text and not Reference || inheritedRichValueOwners >= 1
                        || !await AdmitHiddenWidgetedTextRichValue(c, node, rawRichValue).ConfigureAwait(false)) return false;
                    inheritedRichValueOwners++;
                    if (rawRichValue is Text richValue)
                        richValueBytes = checked(richValueBytes + richValue.RawBytes.Length);
                }

                if (terminal)
                {
                    if (!hasEffectiveValue || !HasValidWidgetedTextMaximumLength(node.Dictionary)
                        || !TryGet(node.Dictionary, "Kids", out var rawTerminalKids)
                        || rawTerminalKids is not Array terminalKids
                        || !ExactWidgetReferences(c, terminalKids, node.Widgets)) return false;
                    foreach (var widget in node.Widgets)
                    {
                        c.Work(1);
                        if (widget.Page < 0 || widget.Page >= pages.Pages.Count
                            || !ExactWidgetOwnership(c, widget, node.Reference, pages)) return false;
                        foreach (var priorWidget in rootWidgets)
                        {
                            c.Work(1);
                            if (priorWidget.Reference == widget.Reference) return false;
                        }
                        c.Add(rootWidgets, widget);
                    }
                    continue;
                }

                if (node.Children.Count < 1 || !TryGet(node.Dictionary, "Kids", out var rawFieldKids)
                    || rawFieldKids is not Array fieldKids || fieldKids.Items.Count != node.Children.Count) return false;
                for (int childPosition = node.Children.Count - 1; childPosition >= 0; childPosition--)
                {
                    c.Work(1);
                    int childIndex = node.Children[childPosition];
                    if ((uint)childIndex >= (uint)c.Nodes.Count || fieldKids.Items[childPosition] is not Reference childReference
                        || childReference != c.Nodes[childIndex].Reference
                        || c.Nodes[childIndex].Parent != nodeIndex
                        || c.Nodes[childIndex].Depth != node.Depth + 1
                        || !HasParent(c.Nodes[childIndex].Dictionary, node.Reference)) return false;
                    c.Reserve(16);
                    pending.Push((childIndex, inheritedRichValueOwners, hasEffectiveValue));
                }
            }

            if (rootFields.Count == 0 || rootWidgets.Count == 0) return false;
            c.Reserve(checked(16L + 8L * rootFields.Count));
            var pathFields = new Reference[rootFields.Count];
            for (int field = 0; field < pathFields.Length; field++)
            {
                c.Work(1);
                pathFields[field] = rootFields[field].Reference;
            }
            c.Reserve(checked(16L + 8L * rootWidgets.Count));
            var pathWidgets = new Reference[rootWidgets.Count];
            for (int widget = 0; widget < pathWidgets.Length; widget++)
            {
                c.Work(1);
                pathWidgets[widget] = rootWidgets[widget].Reference;
            }
            capturedRoots.Add((pathFields, pathWidgets));
        }

        if (fieldNodes.Count != c.Nodes.Count || capturedRoots.Count != count) return false;
        for (int i = 0; i < fieldNodes.Count; i++)
        {
            c.Work(1);
            if (!TryGetDirectText(fieldNodes[i].Dictionary, "T", out var name)) return false;
            for (int previous = 0; previous < i; previous++)
            {
                c.Work(name.RawBytes.Length + 1L);
                if (!TryGetDirectText(fieldNodes[previous].Dictionary, "T", out var priorName)
                    || name.RawBytes.AsSpan().SequenceEqual(priorName.RawBytes)) return false;
            }
        }
        for (int i = 0; i < capturedRoots.Count; i++)
        {
            c.Work(1);
            var current = capturedRoots[i];
            for (int previous = 0; previous < i; previous++)
            {
                c.Work(1);
                var prior = capturedRoots[previous];
                foreach (var currentField in current.Fields)
                foreach (var priorField in prior.Fields)
                {
                    c.Work(1);
                    if (currentField == priorField) return false;
                }
                foreach (var currentWidget in current.Widgets)
                {
                    c.Work(1);
                    foreach (var currentField in current.Fields)
                    {
                        c.Work(1);
                        if (currentWidget == currentField) return false;
                    }
                    foreach (var priorField in prior.Fields)
                    {
                        c.Work(1);
                        if (currentWidget == priorField) return false;
                    }
                    foreach (var priorWidget in prior.Widgets)
                    {
                        c.Work(1);
                        if (currentWidget == priorWidget) return false;
                    }
                }
                foreach (var priorWidget in prior.Widgets)
                foreach (var priorField in prior.Fields)
                {
                    c.Work(1);
                    if (priorWidget == priorField) return false;
                }
            }
        }

        c.Text(checked(valueBytes + defaultBytes + alternateNameBytes + richValueBytes));
        foreach (var node in c.Nodes) node.RemoveSanitizationHiddenTextField = true;
        CaptureSanitizationHiddenTextField(capturedRoots[0].Fields[0], capturedRoots[0].Widgets[0], c.Origin);
        CaptureSanitizationMixedWidgetedTextFieldRoots(capturedRoots, c.Origin);
        CaptureSanitizationWidgetedTextRichValueStreams(fieldNodes, c.Origin);
        return true;

        bool TryFindNode(Reference reference, out int index)
        {
            for (int i = 0; i < c.Nodes.Count; i++)
            {
                c.Work(1);
                if (c.Nodes[i].Reference == reference) { index = i; return true; }
            }
            index = -1;
            return false;
        }
        bool HasValidTextFieldFlags(Dictionary dictionary) => !TryGet(dictionary, "Ff", out var rawFlags)
            || rawFlags is Number { Integer: >= 0 and <= 4_294_967_295 };
        bool HasDirectText(Dictionary dictionary, string key) => TryGet(dictionary, key, out var raw)
            && raw is Text;
        bool TryGetDirectText(Dictionary dictionary, string key, out Text text)
        {
            if (TryGet(dictionary, key, out var raw) && raw is Text value) { text = value; return true; }
            text = null!;
            return false;
        }
        bool HasParent(Dictionary dictionary, Reference reference)
            => TryGet(dictionary, "Parent", out var raw) && raw is Reference parent && parent == reference;
        bool KidsReference(Dictionary dictionary, Reference reference)
            => TryGet(dictionary, "Kids", out var raw) && raw is Array kids
                && kids.Items.Count == 1 && kids.Items[0] is Reference child && child == reference;
        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i); c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }
        bool ExactPage(Dictionary dictionary) => TryGet(dictionary, "Type", out var rawType)
            && rawType is Name pageType && Matches(pageType.Bytes, "Page")
            && TryGet(dictionary, "MediaBox", out var rawBox) && rawBox is Array box && box.Items.Count == 4
            && box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
            && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        bool ExactWidgetRect(Dictionary dictionary) => TryGet(dictionary, "Rect", out var rawRect)
            && rawRect is Array rect && rect.Items.Count == 4
            && rect.Items[0] is Number { Value: 0 } && rect.Items[1] is Number { Value: 0 }
            && rect.Items[2] is Number { Value: 200 } && rect.Items[3] is Number { Value: 100 };
        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parent
                || !OnlyKeys(parent, "Type", "Kids", "Count")
                || !TryGet(parent, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parent, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parent, "Kids", out var rawKids) || rawKids is not Array kids
                || kids.Items.Count != 1 || kids.Items[0] is not Reference child || child != sourcePage.Reference)
                return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenWidgetedTextFieldRootsRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        int count = roots.Items.Count;
        if (count < 2 || count > c.Limits.MaxFormFields || c.Nodes.Count != count
            || c.Widgets.Count < count || c.Widgets.Count > c.Limits.MaxFormWidgets
            || pages.Pages.Count == 0 || sourceStructure is not null
            || !TryGet(catalog, "Type", out var rawCatalogType) || rawCatalogType is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog")
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array fields
            || fields.Items.Count != count || !OnlyKeys(catalog, "Type", "Pages", "AcroForm")
            || !OnlyKeys(form, "Fields") || !ExactWidgetPageSet(c, pages)
            || pages.Pages.Count == 1 && !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false))
            return false;

        long valueBytes = 0;
        long alternateNameBytes = 0;
        long richValueBytes = 0;
        for (int i = 0; i < count; i++)
        {
            c.Work(1);
            if (roots.Items[i] is not Reference fieldReference || fields.Items[i] is not Reference formReference
                || formReference != fieldReference || !TryFindNode(fieldReference, out var node)
                || node.Parent is not null || node.Children.Count != 0 || !node.Terminal
                || node.Widgets.Count < 1
                || !TryGet(node.Dictionary, "FT", out var rawFieldType) || rawFieldType is not Name fieldType
                || !Matches(fieldType.Bytes, "Tx")
                || !TryGet(node.Dictionary, "T", out var rawName) || rawName is not Text name
                || !TryGet(node.Dictionary, "V", out var rawValue) || rawValue is not Text value
                || TryGet(node.Dictionary, "TU", out var rawAlternateName) && rawAlternateName is not Text
                || TryGet(node.Dictionary, "TM", out var rawMappingName) && rawMappingName is not Text
                || TryGet(node.Dictionary, "DA", out var rawAppearance) && rawAppearance is not Text
                || TryGet(node.Dictionary, "DS", out var rawStyle) && rawStyle is not Text
                || TryGet(node.Dictionary, "Q", out var rawQuadding) && rawQuadding is not Number { Integer: 0 or 1 or 2 }
                || TryGet(node.Dictionary, "RV", out var rawRichValue) && rawRichValue is not Text and not Reference
                || !HasValidWidgetedTextFieldFlags(node.Dictionary)
                || !HasValidWidgetedTextMaximumLength(node.Dictionary)
                || !TryGet(node.Dictionary, "Kids", out var rawKids) || rawKids is not Array kids
                || !ExactWidgetReferences(c, kids, node.Widgets)
                || !OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "DA", "DS", "Q", "RV", "Ff", "MaxLen", "V", "Kids"))
                return false;

            foreach (var widget in node.Widgets)
                if (!ExactWidgetOwnership(c, widget, node.Reference, pages)) return false;

            valueBytes = checked(valueBytes + value.RawBytes.Length);
            if (TryGet(node.Dictionary, "TU", out var alternateName))
                alternateNameBytes = checked(alternateNameBytes + ((Text)alternateName).RawBytes.Length);
            if (TryGet(node.Dictionary, "TM", out var mappingName))
                alternateNameBytes = checked(alternateNameBytes + ((Text)mappingName).RawBytes.Length);
            if (TryGet(node.Dictionary, "DA", out var appearance))
                alternateNameBytes = checked(alternateNameBytes + ((Text)appearance).RawBytes.Length);
            if (TryGet(node.Dictionary, "DS", out var style))
                alternateNameBytes = checked(alternateNameBytes + ((Text)style).RawBytes.Length);
            if (TryGet(node.Dictionary, "RV", out var richValue))
            {
                if (!await AdmitHiddenWidgetedTextRichValue(c, node, richValue).ConfigureAwait(false)) return false;
                if (richValue is Text richText)
                    richValueBytes = checked(richValueBytes + richText.RawBytes.Length);
            }
            c.Text(name.RawBytes.Length);
            for (int previous = 0; previous < i; previous++)
            {
                c.Work(1);
                if (roots.Items[previous] is not Reference previousField || previousField == fieldReference
                    || !TryFindNode(previousField, out var previousNode)
                    || !TryGet(previousNode.Dictionary, "T", out var previousNameValue)
                    || previousNameValue is not Text previousName
                    || name.RawBytes.AsSpan().SequenceEqual(previousName.RawBytes))
                    return false;
                foreach (var currentWidget in node.Widgets)
                foreach (var previousWidget in previousNode.Widgets)
                {
                    c.Work(1);
                    if (currentWidget.Reference == previousWidget.Reference
                        || currentWidget.Reference == previousField || previousWidget.Reference == fieldReference)
                        return false;
                }
            }
        }

        for (int i = 0; i < count; i++)
        {
            c.Work(1);
            if (roots.Items[i] is not Reference reference || !TryFindNode(reference, out var node)) return false;
            node.RemoveSanitizationHiddenTextField = true;
        }
        c.Text(checked(valueBytes + alternateNameBytes + richValueBytes));
        CaptureSanitizationHiddenTextField(c.Nodes[0].Reference, c.Nodes[0].Widgets[0].Reference, c.Origin);
        c.Reserve(checked(64L + 16L * c.Nodes.Count));
        var rootPaths = new List<FormNode[]>(c.Nodes.Count);
        foreach (var node in c.Nodes) { c.Reserve(24); rootPaths.Add([node]); }
        CaptureSanitizationHiddenWidgetedTextFieldRoots(rootPaths, c.Origin);
        CaptureSanitizationWidgetedTextRichValueStreams(c.Nodes, c.Origin);
        return true;

        bool TryFindNode(Reference reference, out FormNode node)
        {
            foreach (var candidate in c.Nodes)
            {
                c.Work(1);
                if (candidate.Reference == reference) { node = candidate; return true; }
            }
            node = null!;
            return false;
        }

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }

        bool ExactPage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Type", out var rawType) || rawType is not Name pageType
                || !Matches(pageType.Bytes, "Page")
                || !TryGet(dictionary, "MediaBox", out var rawBox) || rawBox is not Array box || box.Items.Count != 4)
                return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        }

        bool ExactWidgetRect(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Rect", out var rawRect) || rawRect is not Array rect || rect.Items.Count != 4)
                return false;
            return rect.Items[0] is Number { Value: 0 } && rect.Items[1] is Number { Value: 0 }
                && rect.Items[2] is Number { Value: 200 } && rect.Items[3] is Number { Value: 100 };
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parentDictionary
                || !OnlyKeys(parentDictionary, "Type", "Kids", "Count")
                || !TryGet(parentDictionary, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parentDictionary, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parentDictionary, "Kids", out var rawKids) || rawKids is not Array pageKids
                || pageKids.Items.Count != 1 || pageKids.Items[0] is not Reference child || child != sourcePage.Reference)
                return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenMixedWidgetedButtonFieldRootsRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        int count = roots.Items.Count;
        if (count < 2 || count > c.Limits.MaxFormFields || c.Nodes.Count < count
            || c.Nodes.Count > c.Limits.MaxFormFields || c.Widgets.Count != count || pages.Pages.Count != 1
            || sourceStructure is not null
            || !TryGet(catalog, "Type", out var rawCatalogType) || rawCatalogType is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog") || !OnlyKeys(catalog, "Type", "Pages", "AcroForm")
            || !OnlyKeys(form, "Fields") || !TryGet(form, "Fields", out var rawFields)
            || rawFields is not Array fields || fields.Items.Count != count
            || !OnlyKeys(pages.Pages[0].Dictionary, "Type", "Parent", "MediaBox", "Resources", "Annots")
            || !ExactPage(pages.Pages[0].Dictionary) || !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false)
            || !TryGet(pages.Pages[0].Dictionary, "Resources", out var rawResources)
            || rawResources is not Dictionary resources || resources.Items.Count != 0
            || !TryGet(pages.Pages[0].Dictionary, "Annots", out var rawAnnotations)
            || rawAnnotations is not Array annotations || annotations.Items.Count != count)
            return false;

        var capturedRoots = new List<(Reference Field, Reference Widget, Reference? Child)>(count);
        var fieldNodes = new List<FormNode>(c.Nodes.Count);
        long metadataBytes = 0;
        for (int rootIndex = 0; rootIndex < count; rootIndex++)
        {
            c.Work(1);
            if (roots.Items[rootIndex] is not Reference rootReference
                || fields.Items[rootIndex] is not Reference formRoot || formRoot != rootReference
                || !TryFindNode(rootReference, out int nodeIndex)) return false;
            var root = c.Nodes[nodeIndex];
            if (root.Parent is not null || !TryGet(root.Dictionary, "FT", out var rawFieldType)
                || rawFieldType is not Name fieldType || !Matches(fieldType.Bytes, "Btn")
                || !TryGet(root.Dictionary, "T", out var rawRootName) || rawRootName is not Text rootName
                || TryGet(root.Dictionary, "Ff", out var rawRootFlags) && rawRootFlags is not Number { Integer: 0 })
                return false;

            bool hierarchy = root.Children.Count == 1;
            FormNode owner;
            Reference? childReference = null;
            if (!hierarchy)
            {
                if (root.Children.Count != 0 || !root.Terminal || root.Widgets.Count != 1
                    || !TryGet(root.Dictionary, "V", out var rawValue) || rawValue is not Name value
                    || !IsState(value)
                    || !TryGet(root.Dictionary, "Kids", out var rawKids) || rawKids is not Array kids
                    || kids.Items.Count != 1 || kids.Items[0] is not Reference widgetKid
                    || widgetKid != root.Widgets[0].Reference
                    || !OnlyKeys(root.Dictionary, "FT", "T", "TU", "TM", "Ff", "V", "DV", "Kids"))
                    return false;
                owner = root;
            }
            else
            {
                if (root.Terminal || root.Widgets.Count != 0
                    || !TryGet(root.Dictionary, "Kids", out var rawKids) || rawKids is not Array kids
                    || kids.Items.Count != 1 || kids.Items[0] is not Reference terminalReference
                    || !OnlyKeys(root.Dictionary, "FT", "T", "TU", "TM", "Ff", "Kids")
                    || !TryFindNode(terminalReference, out int childIndex)) return false;
                var terminal = c.Nodes[childIndex];
                if (childIndex == nodeIndex || terminal.Parent != nodeIndex || terminal.Depth != root.Depth + 1
                    || root.Children[0] != childIndex || terminal.Children.Count != 0 || !terminal.Terminal
                    || terminal.Widgets.Count != 1 || terminal.Reference == root.Reference
                    || !TryGet(terminal.Dictionary, "Parent", out var rawParent)
                    || rawParent is not Reference parent || parent != root.Reference
                    || !TryGet(terminal.Dictionary, "T", out var rawTerminalName) || rawTerminalName is not Text
                    || !TryGet(terminal.Dictionary, "V", out var rawTerminalValue)
                    || rawTerminalValue is not Name terminalValue || !IsState(terminalValue)
                    || TryGet(terminal.Dictionary, "Ff", out var rawTerminalFlags)
                        && rawTerminalFlags is not Number { Integer: 0 }
                    || !TryGet(terminal.Dictionary, "Kids", out var rawTerminalKids)
                    || rawTerminalKids is not Array terminalKids || terminalKids.Items.Count != 1
                    || terminalKids.Items[0] is not Reference widgetKid
                    || widgetKid != terminal.Widgets[0].Reference
                    || !OnlyKeys(terminal.Dictionary, "Parent", "T", "TU", "TM", "Ff", "V", "DV", "Kids"))
                    return false;
                if (fields.Items.Contains(terminalReference)) return false;
                fieldNodes.Add(terminal);
                childReference = terminal.Reference;
                owner = terminal;
            }

            if (owner.Widgets.Count != 1 || owner.Widgets[0].Page != 0
                || owner.Widgets[0].Reference == root.Reference
                || !TryGet(owner.Dictionary, "Kids", out var ownerKidsValue)
                || ownerKidsValue is not Array ownerKids || ownerKids.Items.Count != 1
                || ownerKids.Items[0] is not Reference widgetReference
                || widgetReference != owner.Widgets[0].Reference)
                return false;
            var widget = owner.Widgets[0];
            if (!TryGet(widget.Dictionary, "Type", out var rawWidgetType) || rawWidgetType is not Name widgetType
                || !Matches(widgetType.Bytes, "Annot")
                || !TryGet(widget.Dictionary, "Subtype", out var rawSubtype) || rawSubtype is not Name subtype
                || !Matches(subtype.Bytes, "Widget")
                || !TryGet(widget.Dictionary, "Parent", out var rawWidgetParent)
                || rawWidgetParent is not Reference widgetParent || widgetParent != owner.Reference
                || !TryGet(widget.Dictionary, "P", out var rawPage) || rawPage is not Reference page
                || page != pages.Pages[0].Reference || !TryGet(widget.Dictionary, "F", out var rawFlags)
                || rawFlags is not Number { Integer: 2 or 32 } || !ExactWidgetRect(widget.Dictionary)
                || !OnlyKeys(widget.Dictionary, "Type", "Subtype", "Parent", "P", "Rect", "F"))
                return false;

            bool hasDefault = TryGet(owner.Dictionary, "DV", out var rawDefault);
            if (hasDefault && (rawDefault is not Name defaultValue || !IsState(defaultValue))) return false;
            long rootMetadataBytes = MetadataBytes(root);
            long ownerMetadataBytes = hierarchy ? MetadataBytes(owner) : 0;
            if (rootMetadataBytes < 0 || ownerMetadataBytes < 0) return false;
            metadataBytes = checked(metadataBytes + rootMetadataBytes + ownerMetadataBytes);
            c.Text(rootName.RawBytes.Length);
            if (hierarchy && TryGet(owner.Dictionary, "T", out var rawName) && rawName is Text terminalName)
                c.Text(terminalName.RawBytes.Length);

            fieldNodes.Add(root);
            capturedRoots.Add((root.Reference, widgetReference, childReference));
        }

        if (fieldNodes.Count != c.Nodes.Count || capturedRoots.Count != count) return false;
        for (int i = 0; i < fieldNodes.Count; i++)
        {
            c.Work(1);
            if (!TryGet(fieldNodes[i].Dictionary, "T", out var rawName) || rawName is not Text name) return false;
            for (int previous = 0; previous < i; previous++)
            {
                c.Work(name.RawBytes.Length + 1L);
                if (!TryGet(fieldNodes[previous].Dictionary, "T", out var priorRawName)
                    || priorRawName is not Text priorName
                    || name.RawBytes.AsSpan().SequenceEqual(priorName.RawBytes)
                    || fieldNodes[i].Reference == fieldNodes[previous].Reference)
                    return false;
            }
            if (annotations.Items[i] is not Reference annotation) return false;
            for (int previous = 0; previous < i; previous++)
            {
                c.Work(1);
                if (annotations.Items[previous] is not Reference priorAnnotation
                    || priorAnnotation == annotation) return false;
            }
        }
        for (int i = 0; i < capturedRoots.Count; i++)
        {
            c.Work(1);
            var captured = capturedRoots[i];
            if (captured.Field == captured.Widget || captured.Child is { } child
                && (child == captured.Field || child == captured.Widget)) return false;
            bool annotationFound = false;
            foreach (var item in annotations.Items)
            {
                c.Work(1);
                if (item is not Reference annotation) return false;
                if (annotation == captured.Widget)
                {
                    if (annotationFound) return false;
                    annotationFound = true;
                }
            }
            if (!annotationFound) return false;
            for (int previous = 0; previous < i; previous++)
            {
                var prior = capturedRoots[previous];
                foreach (var currentIdentity in Identities(captured))
                    foreach (var priorIdentity in Identities(prior))
                    {
                        c.Work(1);
                        if (currentIdentity == priorIdentity) return false;
                    }
            }
        }

        c.Text(metadataBytes);
        foreach (var node in c.Nodes) node.RemoveSanitizationHiddenButtonField = true;
        CaptureSanitizationMixedWidgetedButtonFieldRoots(capturedRoots, c.Origin);
        return true;

        bool TryFindNode(Reference reference, out int index)
        {
            for (int i = 0; i < c.Nodes.Count; i++)
            {
                c.Work(1);
                if (c.Nodes[i].Reference == reference) { index = i; return true; }
            }
            index = -1;
            return false;
        }
        bool IsState(Name state) => Matches(state.Bytes, "Off") || Matches(state.Bytes, "Yes");
        IEnumerable<Reference> Identities((Reference Field, Reference Widget, Reference? Child) root)
        {
            yield return root.Field;
            if (root.Child is { } child) yield return child;
            yield return root.Widget;
        }
        long MetadataBytes(FormNode node)
        {
            long bytes = 0;
            if (TryGet(node.Dictionary, "TU", out var alternate))
            {
                if (alternate is not Text text) return -1;
                bytes = checked(bytes + text.RawBytes.Length);
            }
            if (TryGet(node.Dictionary, "TM", out var mapping))
            {
                if (mapping is not Text text) return -1;
                bytes = checked(bytes + text.RawBytes.Length);
            }
            return bytes;
        }
        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i); c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }
        bool ExactPage(Dictionary dictionary) => TryGet(dictionary, "Type", out var rawType)
            && rawType is Name pageType && Matches(pageType.Bytes, "Page")
            && TryGet(dictionary, "MediaBox", out var rawBox) && rawBox is Array box && box.Items.Count == 4
            && box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
            && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        bool ExactWidgetRect(Dictionary dictionary) => TryGet(dictionary, "Rect", out var rawRect)
            && rawRect is Array rect && rect.Items.Count == 4
            && rect.Items[0] is Number { Value: 0 } && rect.Items[1] is Number { Value: 0 }
            && rect.Items[2] is Number { Value: 200 } && rect.Items[3] is Number { Value: 100 };
        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parent
                || !OnlyKeys(parent, "Type", "Kids", "Count")
                || !TryGet(parent, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parent, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parent, "Kids", out var rawKids) || rawKids is not Array kids
                || kids.Items.Count != 1 || kids.Items[0] is not Reference child || child != sourcePage.Reference)
                return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenWidgetedButtonFieldRootsRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        int count = roots.Items.Count;
        if (count < 2 || count > c.Limits.MaxFormFields || c.Nodes.Count != count || c.Widgets.Count != count
            || pages.Pages.Count != 1 || sourceStructure is not null
            || !TryGet(catalog, "Type", out var rawCatalogType) || rawCatalogType is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog")
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array fields
            || fields.Items.Count != count || !OnlyKeys(catalog, "Type", "Pages", "AcroForm")
            || !OnlyKeys(form, "Fields")
            || !OnlyKeys(pages.Pages[0].Dictionary, "Type", "Parent", "MediaBox", "Resources", "Annots")
            || !ExactPage(pages.Pages[0].Dictionary)
            || !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false)
            || !TryGet(pages.Pages[0].Dictionary, "Resources", out var rawResources)
            || rawResources is not Dictionary resources || resources.Items.Count != 0
            || !TryGet(pages.Pages[0].Dictionary, "Annots", out var rawAnnotations)
            || rawAnnotations is not Array annotations || annotations.Items.Count != count)
            return false;

        long metadataTextBytes = 0;
        for (int i = 0; i < count; i++)
        {
            c.Work(1);
            if (roots.Items[i] is not Reference fieldReference || fields.Items[i] is not Reference formReference
                || formReference != fieldReference || !TryFindNode(fieldReference, out var node)
                || node.Parent is not null || node.Children.Count != 0 || !node.Terminal
                || node.Widgets.Count != 1 || node.Widgets[0].Page != 0
                || node.Widgets[0].Reference == node.Reference
                || !TryGet(node.Dictionary, "FT", out var rawFieldType) || rawFieldType is not Name fieldType
                || !Matches(fieldType.Bytes, "Btn")
                || !TryGet(node.Dictionary, "T", out var rawName) || rawName is not Text name
                || !TryGet(node.Dictionary, "V", out var rawValue) || rawValue is not Name value
                || !Matches(value.Bytes, "Off") && !Matches(value.Bytes, "Yes")
                || TryGet(node.Dictionary, "Ff", out var rawFieldFlags) && rawFieldFlags is not Number { Integer: 0 }
                || !TryGet(node.Dictionary, "Kids", out var rawKids) || rawKids is not Array kids
                || kids.Items.Count != 1 || kids.Items[0] is not Reference widgetReference
                || widgetReference != node.Widgets[0].Reference
                || !OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "Ff", "V", "DV", "Kids"))
                return false;

            var widget = node.Widgets[0];
            if (!TryGet(widget.Dictionary, "Type", out var rawWidgetType) || rawWidgetType is not Name widgetType
                || !Matches(widgetType.Bytes, "Annot")
                || !TryGet(widget.Dictionary, "Subtype", out var rawSubtype) || rawSubtype is not Name subtype
                || !Matches(subtype.Bytes, "Widget")
                || !TryGet(widget.Dictionary, "Parent", out var rawParent) || rawParent is not Reference parent
                || parent != node.Reference
                || !TryGet(widget.Dictionary, "P", out var rawPage) || rawPage is not Reference page
                || page != pages.Pages[0].Reference
                || !TryGet(widget.Dictionary, "F", out var rawWidgetFlags)
                || rawWidgetFlags is not Number { Integer: 2 or 32 }
                || !ExactWidgetRect(widget.Dictionary)
                || !OnlyKeys(widget.Dictionary, "Type", "Subtype", "Parent", "P", "Rect", "F"))
                return false;

            bool hasDefault = TryGet(node.Dictionary, "DV", out var rawDefault);
            if (hasDefault && (rawDefault is not Name defaultValue
                || !Matches(defaultValue.Bytes, "Off") && !Matches(defaultValue.Bytes, "Yes")))
                return false;
            bool hasAlternateName = TryGet(node.Dictionary, "TU", out var rawAlternateName);
            bool hasMappingName = TryGet(node.Dictionary, "TM", out var rawMappingName);
            if (hasAlternateName && rawAlternateName is not Text || hasMappingName && rawMappingName is not Text)
                return false;
            if (hasAlternateName) metadataTextBytes = checked(metadataTextBytes + ((Text)rawAlternateName!).RawBytes.Length);
            if (hasMappingName) metadataTextBytes = checked(metadataTextBytes + ((Text)rawMappingName!).RawBytes.Length);

            c.Text(name.RawBytes.Length);
            for (int previous = 0; previous < i; previous++)
            {
                c.Work(name.RawBytes.Length + 1L);
                if (roots.Items[previous] is not Reference previousField || !TryFindNode(previousField, out var previousNode)
                    || !TryGet(previousNode.Dictionary, "T", out var previousNameValue)
                    || previousNameValue is not Text previousName
                    || name.RawBytes.AsSpan().SequenceEqual(previousName.RawBytes))
                    return false;
                if (previousField == fieldReference || previousNode.Widgets.Count != 1
                    || previousField == widget.Reference
                    || previousNode.Widgets[0].Reference == node.Reference
                    || previousNode.Widgets[0].Reference == widget.Reference)
                    return false;
            }

            bool annotationFound = false;
            for (int annotationIndex = 0; annotationIndex < annotations.Items.Count; annotationIndex++)
            {
                c.Work(1);
                if (annotations.Items[annotationIndex] is not Reference annotation) return false;
                if (annotation == widget.Reference)
                {
                    if (annotationFound) return false;
                    annotationFound = true;
                }
            }
            if (!annotationFound) return false;
        }

        for (int i = 0; i < count; i++)
        {
            c.Work(1);
            if (roots.Items[i] is not Reference fieldReference || !TryFindNode(fieldReference, out var node)) return false;
            node.RemoveSanitizationHiddenButtonField = true;
        }
        c.Text(metadataTextBytes);
        CaptureSanitizationHiddenWidgetedButtonFieldRoots(c.Nodes, c.Origin);
        return true;

        bool TryFindNode(Reference reference, out FormNode node)
        {
            foreach (var candidate in c.Nodes)
            {
                c.Work(1);
                if (candidate.Reference == reference) { node = candidate; return true; }
            }
            node = null!;
            return false;
        }

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }

        bool ExactPage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Type", out var rawType) || rawType is not Name pageType
                || !Matches(pageType.Bytes, "Page")
                || !TryGet(dictionary, "MediaBox", out var rawBox) || rawBox is not Array box
                || box.Items.Count != 4) return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        }

        bool ExactWidgetRect(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Rect", out var rawRect) || rawRect is not Array rect
                || rect.Items.Count != 4) return false;
            return rect.Items[0] is Number { Value: 0 } && rect.Items[1] is Number { Value: 0 }
                && rect.Items[2] is Number { Value: 200 } && rect.Items[3] is Number { Value: 100 };
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parentDictionary
                || !OnlyKeys(parentDictionary, "Type", "Kids", "Count")
                || !TryGet(parentDictionary, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parentDictionary, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parentDictionary, "Kids", out var rawKids) || rawKids is not Array pageKids
                || pageKids.Items.Count != 1 || pageKids.Items[0] is not Reference child
                || child != sourcePage.Reference) return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenUnwidgetedButtonFieldRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        int count = c.Nodes.Count;
        if (count < 1 || count > c.Limits.MaxFormFields || roots.Items.Count != count
            || pages.Pages.Count != 1 || sourceStructure is not null
            || !TryGet(catalog, "Type", out var rawCatalogType) || rawCatalogType is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog")
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array directFields
            || directFields.Items.Count != count || c.Widgets.Count != 0
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm")
            || !OnlyKeys(form, "Fields")
            || !OnlyKeys(pages.Pages[0].Dictionary, "Type", "Parent", "MediaBox", "Resources")
            || !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false)
            || !ExactPage(pages.Pages[0].Dictionary)
            || !TryGet(pages.Pages[0].Dictionary, "Resources", out var rawResources)
            || rawResources is not Dictionary resources || resources.Items.Count != 0)
            return false;

        for (int i = 0; i < count; i++)
        {
            c.Work(1);
            var node = c.Nodes[i];
            if (roots.Items[i] is not Reference fieldReference || fieldReference != node.Reference
                || directFields.Items[i] is not Reference directField || directField != node.Reference
                || node.Parent is not null || node.Children.Count != 0 || node.Widgets.Count != 0 || !node.Terminal
                || !TryGet(node.Dictionary, "FT", out var rawFieldType) || rawFieldType is not Name fieldType
                || !Matches(fieldType.Bytes, "Btn")
                || !TryGet(node.Dictionary, "T", out var rawName) || rawName is not Text
                || !TryGet(node.Dictionary, "V", out var rawValue) || rawValue is not Name value
                || !Matches(value.Bytes, "Off") && !Matches(value.Bytes, "Yes")
                || TryGet(node.Dictionary, "Ff", out var rawFlags) && rawFlags is not Number { Integer: 0 })
                return false;
            bool hasAlternateName = TryGet(node.Dictionary, "TU", out var rawAlternateName);
            bool hasMappingName = TryGet(node.Dictionary, "TM", out var rawMappingName);
            bool hasDefaultValue = TryGet(node.Dictionary, "DV", out var rawDefaultValue);
            if (hasDefaultValue && (rawDefaultValue is not Name defaultValue
                || !Matches(defaultValue.Bytes, "Off") && !Matches(defaultValue.Bytes, "Yes")))
                return false;
            if (hasAlternateName && rawAlternateName is not Text || hasMappingName && rawMappingName is not Text)
                return false;
            long metadataTextBytes = 0;
            if (hasAlternateName) metadataTextBytes = checked(metadataTextBytes + ((Text)rawAlternateName!).RawBytes.Length);
            if (hasMappingName) metadataTextBytes = checked(metadataTextBytes + ((Text)rawMappingName!).RawBytes.Length);
            c.Text(metadataTextBytes);
            if (!OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "V", "DV", "Ff")) return false;
        }

        foreach (var node in c.Nodes) node.RemoveSanitizationHiddenButtonField = true;
        if (count == 1) CaptureSanitizationHiddenButtonField(c.Nodes[0].Reference, c.Origin);
        else CaptureSanitizationHiddenButtonFieldRoots(c.Nodes, c.Origin);
        return true;

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }

        bool ExactPage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Type", out var rawType) || rawType is not Name pageType
                || !Matches(pageType.Bytes, "Page")
                || !TryGet(dictionary, "MediaBox", out var rawBox) || rawBox is not Array box || box.Items.Count != 4)
                return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 }
                && !TryGet(dictionary, "Contents", out _) && !TryGet(dictionary, "Annots", out _);
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parent
                || !OnlyKeys(parent, "Type", "Kids", "Count")
                || !TryGet(parent, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parent, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parent, "Kids", out var rawKids) || rawKids is not Array kids
                || kids.Items.Count != 1 || kids.Items[0] is not Reference child || child != sourcePage.Reference)
                return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenWidgetedButtonHierarchyRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        if (sourceStructure is not null || roots.Items.Count != 1 || c.Nodes.Count != 2
            || c.Widgets.Count < 1 || c.Widgets.Count > c.Limits.MaxFormWidgets || pages.Pages.Count == 0
            || !TryGet(catalog, "Type", out var rawCatalogType) || rawCatalogType is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog") || !OnlyKeys(catalog, "Type", "Pages", "AcroForm")
            || !OnlyKeys(form, "Fields") || !TryGet(form, "Fields", out var rawFields)
            || rawFields is not Array fields || fields.Items.Count != 1
            || roots.Items[0] is not Reference rootReference || fields.Items[0] is not Reference formRoot
            || formRoot != rootReference || c.Nodes[0].Reference != rootReference)
            return false;

        var root = c.Nodes[0];
        var terminal = c.Nodes[1];
        if (root.Parent is not null || root.Depth != 1 || root.Children.Count != 1 || root.Terminal
            || root.Widgets.Count != 0 || !TryGet(root.Dictionary, "FT", out var rawRootType)
            || rawRootType is not Name rootType || !Matches(rootType.Bytes, "Btn")
            || !TryGet(root.Dictionary, "T", out var rawRootName) || rawRootName is not Text rootName
            || TryGet(root.Dictionary, "Ff", out var rawRootFlags) && rawRootFlags is not Number { Integer: 0 }
            || !TryGet(root.Dictionary, "Kids", out var rawRootKids) || rawRootKids is not Array rootKids
            || rootKids.Items.Count != 1 || rootKids.Items[0] is not Reference terminalReference
            || terminalReference != terminal.Reference || root.Children[0] != 1
            || terminal.Parent != 0 || terminal.Depth != 2 || terminal.Children.Count != 0 || !terminal.Terminal
            || terminal.Widgets.Count != 1 || terminal.Widgets[0].Page != 0
            || !TryGet(terminal.Dictionary, "Parent", out var rawTerminalParent)
            || rawTerminalParent is not Reference terminalParent || terminalParent != root.Reference
            || terminal.Reference == root.Reference
            || !TryGet(terminal.Dictionary, "T", out var rawTerminalName) || rawTerminalName is not Text terminalName
            || !TryGet(terminal.Dictionary, "V", out var rawValue) || rawValue is not Name value
            || !IsState(value) || TryGet(terminal.Dictionary, "Ff", out var rawTerminalFlags)
                && rawTerminalFlags is not Number { Integer: 0 }
            || !TryGet(terminal.Dictionary, "Kids", out var rawTerminalKids)
            || rawTerminalKids is not Array terminalKids || terminalKids.Items.Count != 1
            || terminalKids.Items[0] is not Reference widgetReference
            || widgetReference != terminal.Widgets[0].Reference
            || widgetReference == root.Reference || widgetReference == terminal.Reference
            || !OnlyKeys(root.Dictionary, "FT", "T", "TU", "TM", "Ff", "Kids")
            || !OnlyKeys(terminal.Dictionary, "Parent", "T", "TU", "TM", "Ff", "V", "DV", "Kids"))
            return false;

        var widget = terminal.Widgets[0];
        if (widget.Reference == root.Reference || widget.Reference == terminal.Reference
            || !TryGet(widget.Dictionary, "Type", out var rawWidgetType) || rawWidgetType is not Name widgetType
            || !Matches(widgetType.Bytes, "Annot")
            || !TryGet(widget.Dictionary, "Subtype", out var rawSubtype) || rawSubtype is not Name subtype
            || !Matches(subtype.Bytes, "Widget")
            || !TryGet(widget.Dictionary, "Parent", out var rawWidgetParent)
            || rawWidgetParent is not Reference widgetParent || widgetParent != terminal.Reference
            || !TryGet(widget.Dictionary, "P", out var rawPage) || rawPage is not Reference page
            || page != pages.Pages[0].Reference || !TryGet(widget.Dictionary, "F", out var rawWidgetFlags)
            || rawWidgetFlags is not Number { Integer: 2 or 32 } || !ExactRect(widget.Dictionary)
            || !OnlyKeys(widget.Dictionary, "Type", "Subtype", "Parent", "P", "Rect", "F")
            || !OnlyKeys(pages.Pages[0].Dictionary, "Type", "Parent", "MediaBox", "Resources", "Annots")
            || !ExactPage(pages.Pages[0].Dictionary) || !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false)
            || !TryGet(pages.Pages[0].Dictionary, "Resources", out var rawResources)
            || rawResources is not Dictionary resources || resources.Items.Count != 0
            || !TryGet(pages.Pages[0].Dictionary, "Annots", out var rawAnnotations)
            || rawAnnotations is not Array annotations || annotations.Items.Count != 1
            || annotations.Items[0] is not Reference annotation || annotation != widgetReference)
            return false;

        long rootMetadataTextBytes = MetadataBytes(root);
        long terminalMetadataTextBytes = MetadataBytes(terminal);
        if (rootMetadataTextBytes < 0 || terminalMetadataTextBytes < 0) return false;
        long metadataTextBytes = checked(rootMetadataTextBytes + terminalMetadataTextBytes);
        bool hasDefault = TryGet(terminal.Dictionary, "DV", out var rawDefault);
        if (hasDefault && (rawDefault is not Name defaultValue || !IsState(defaultValue))) return false;
        c.Text(rootName.RawBytes.Length);
        c.Text(terminalName.RawBytes.Length);
        c.Text(metadataTextBytes);
        root.RemoveSanitizationHiddenButtonField = true;
        terminal.RemoveSanitizationHiddenButtonField = true;
        CaptureSanitizationHiddenButtonField(root.Reference, c.Origin, widgetReference, terminal.Reference);
        return true;

        long MetadataBytes(FormNode node)
        {
            long bytes = 0;
            if (TryGet(node.Dictionary, "TU", out var rawAlternateName))
            {
                if (rawAlternateName is not Text alternateName) return -1;
                bytes = checked(bytes + alternateName.RawBytes.Length);
            }
            if (TryGet(node.Dictionary, "TM", out var rawMappingName))
            {
                if (rawMappingName is not Text mappingName) return -1;
                bytes = checked(bytes + mappingName.RawBytes.Length);
            }
            return bytes;
        }
        bool IsState(Name state) => Matches(state.Bytes, "Off") || Matches(state.Bytes, "Yes");
        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i); c.Work(1);
                for (int j = 0; j < i; j++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(j).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(j).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }
        bool ExactPage(Dictionary dictionary) => TryGet(dictionary, "Type", out var rawType)
            && rawType is Name pageType && Matches(pageType.Bytes, "Page")
            && TryGet(dictionary, "MediaBox", out var rawBox) && rawBox is Array box && box.Items.Count == 4
            && box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
            && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        bool ExactRect(Dictionary dictionary) => TryGet(dictionary, "Rect", out var rawRect)
            && rawRect is Array rect && rect.Items.Count == 4
            && rect.Items[0] is Number { Value: 0 } && rect.Items[1] is Number { Value: 0 }
            && rect.Items[2] is Number { Value: 200 } && rect.Items[3] is Number { Value: 100 };
        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parent
                || !OnlyKeys(parent, "Type", "Kids", "Count")
                || !TryGet(parent, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parent, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parent, "Kids", out var rawKids) || rawKids is not Array kids
                || kids.Items.Count != 1 || kids.Items[0] is not Reference child || child != sourcePage.Reference)
                return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenUnwidgetedChoiceFieldRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        int count = c.Nodes.Count;
        if (count < 1 || count > c.Limits.MaxFormFields || roots.Items.Count != count
            || pages.Pages.Count != 1 || sourceStructure is not null
            || !TryGet(catalog, "Type", out var rawCatalogType) || rawCatalogType is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog")
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array directFields
            || directFields.Items.Count != count || c.Widgets.Count != 0
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm")
            || !OnlyKeys(form, "Fields")
            || !OnlyKeys(pages.Pages[0].Dictionary, "Type", "Parent", "MediaBox", "Resources")
            || !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false)
            || !ExactPage(pages.Pages[0].Dictionary)
            || !TryGet(pages.Pages[0].Dictionary, "Resources", out var rawResources)
            || rawResources is not Dictionary resources || resources.Items.Count != 0)
            return false;

        for (int i = 0; i < count; i++)
        {
            c.Work(1);
            var node = c.Nodes[i];
            if (roots.Items[i] is not Reference fieldReference || fieldReference != node.Reference
                || directFields.Items[i] is not Reference directField || directField != node.Reference
                || node.Parent is not null || node.Children.Count != 0 || node.Widgets.Count != 0 || !node.Terminal
                || !TryGet(node.Dictionary, "FT", out var rawFieldType) || rawFieldType is not Name fieldType
                || !Matches(fieldType.Bytes, "Ch")
                || !TryGet(node.Dictionary, "T", out var rawName) || rawName is not Text)
                return false;
            if (!await ValidateHiddenUnwidgetedChoiceRoot(c, node, allowRichValueStream: true).ConfigureAwait(false)) return false;
        }

        for (int i = 0; i < count; i++)
        {
            var stream = c.Nodes[i].SanitizationHiddenRichValueStream;
            if (stream is null) continue;
            for (int fieldIndex = 0; fieldIndex < count; fieldIndex++)
            {
                c.Work(1);
                if (stream == c.Nodes[fieldIndex].Reference) return false;
            }
            for (int previous = 0; previous < i; previous++)
            {
                c.Work(1);
                if (stream == c.Nodes[previous].SanitizationHiddenRichValueStream) return false;
            }
        }

        foreach (var node in c.Nodes) node.RemoveSanitizationHiddenChoiceField = true;
        if (count == 1) CaptureSanitizationHiddenChoiceField(c.Nodes[0].Reference, null, c.Origin,
            c.Nodes[0].SanitizationHiddenRichValueStream);
        else CaptureSanitizationHiddenChoiceFieldRoots(c.Nodes, c.Origin);
        return true;

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }

        bool ExactPage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Type", out var rawType) || rawType is not Name pageType
                || !Matches(pageType.Bytes, "Page")
                || !TryGet(dictionary, "MediaBox", out var rawBox) || rawBox is not Array box || box.Items.Count != 4)
                return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 }
                && !TryGet(dictionary, "Contents", out _) && !TryGet(dictionary, "Annots", out _);
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parent
                || !OnlyKeys(parent, "Type", "Kids", "Count")
                || !TryGet(parent, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parent, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parent, "Kids", out var rawKids) || rawKids is not Array kids
                || kids.Items.Count != 1 || kids.Items[0] is not Reference child || child != sourcePage.Reference)
                return false;
            return true;
        }
    }

    private async ValueTask<bool> ValidateHiddenUnwidgetedChoiceRoot(FormContext c, FormNode node,
        bool allowRichValueStream, bool inheritedType = false, bool parentOwnsCurrentValue = false)
    {
        bool multiSelect = false;
        bool editableCombo = false;
        bool dropdownCombo = false;
        if (TryGet(node.Dictionary, "Ff", out var rawFlags))
        {
            if (rawFlags is not Number { Integer: 0 or 131072 or 393216 or 2097152 } flags) return false;
            multiSelect = flags.Integer == 2097152;
            editableCombo = flags.Integer == 393216;
            dropdownCombo = flags.Integer == 131072;
        }
        if (multiSelect && (!TryGet(node.Dictionary, "Ff", out var requiredFlags)
            || requiredFlags is not Number { Integer: 2097152 })) return false;

        bool hasAlternateName = TryGet(node.Dictionary, "TU", out var rawAlternateName);
        bool hasMappingName = TryGet(node.Dictionary, "TM", out var rawMappingName);
        if (hasAlternateName && rawAlternateName is not Text || hasMappingName && rawMappingName is not Text)
            return false;
        long metadataTextBytes = 0;
        if (hasAlternateName) metadataTextBytes = checked(metadataTextBytes + ((Text)rawAlternateName!).RawBytes.Length);
        if (hasMappingName) metadataTextBytes = checked(metadataTextBytes + ((Text)rawMappingName!).RawBytes.Length);
        c.Text(metadataTextBytes);

        if (!TryGet(node.Dictionary, "Opt", out var rawOptions))
        {
            if (!editableCombo) return false;
            c.Options(0);
            c.Reserve(64);
            if (!OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "V", "Ff", "DV")
                || !TryGet(node.Dictionary, "T", out var rawNoOptionName) || rawNoOptionName is not Text noOptionName
                || !TryGet(node.Dictionary, "V", out var rawNoOptionValue) || rawNoOptionValue is not Text noOptionValue)
                return false;
            Text? noOptionDefault = null;
            if (TryGet(node.Dictionary, "DV", out var rawNoOptionDefault))
            {
                if (rawNoOptionDefault is not Text directNoOptionDefault) return false;
                noOptionDefault = directNoOptionDefault;
            }
            long noOptionTextBytes = checked(noOptionName.RawBytes.Length + noOptionValue.RawBytes.Length);
            if (noOptionDefault is not null)
                noOptionTextBytes = checked(noOptionTextBytes + noOptionDefault.RawBytes.Length);
            c.Text(noOptionTextBytes);
            return true;
        }
        if (rawOptions is not Array options) return false;

        c.Options(options.Items.Count);
        c.Reserve(checked(64L + 16L * options.Items.Count));
        if (options.Items.Count == 0) return false;

        Text? comboDefault = null;
        Text? singleSelectDefault = null;
        Text? singleSelectDefaultAppearance = null;
        Text? singleSelectDefaultStyle = null;
        Text? singleSelectRichValue = null;
        if (editableCombo || dropdownCombo)
        {
            if (!TryGet(node.Dictionary, "V", out var rawComboValue) || rawComboValue is not Text
                || !(editableCombo
                    ? OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "V", "Opt", "Ff", "DV", "TI")
                    : OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "V", "Opt", "Ff", "DV", "TI", "I"))) return false;
            if (TryGet(node.Dictionary, "DV", out var rawComboDefault))
            {
                if (rawComboDefault is not Text directComboDefault) return false;
                comboDefault = directComboDefault;
            }
            if (TryGet(node.Dictionary, "TI", out var rawTopIndex)
                && (rawTopIndex is not Number { Integer: >= 0 } topIndex
                    || topIndex.Integer!.Value >= options.Items.Count)) return false;
            if (dropdownCombo && TryGet(node.Dictionary, "I", out var rawIndex)
                && (rawIndex is not Number { Integer: >= 0 } selectedIndex
                    || selectedIndex.Integer!.Value >= options.Items.Count)) return false;
        }
        else if (TryGet(node.Dictionary, "TI", out var rawListTopIndex)
            && (rawListTopIndex is not Number { Integer: >= 0 } listTopIndex
                || listTopIndex.Integer!.Value >= options.Items.Count)) return false;

        if (!multiSelect && !editableCombo && !dropdownCombo
            && TryGet(node.Dictionary, "Q", out var rawSingleSelectQuadding)
            && rawSingleSelectQuadding is not Number { Integer: 0 or 1 or 2 }) return false;

        if (!multiSelect && !editableCombo && !dropdownCombo
            && TryGet(node.Dictionary, "DV", out var rawSingleSelectDefault))
        {
            if (rawSingleSelectDefault is not Text directSingleSelectDefault) return false;
            singleSelectDefault = directSingleSelectDefault;
        }

        if (!multiSelect && !editableCombo && !dropdownCombo
            && TryGet(node.Dictionary, "DA", out var rawSingleSelectDefaultAppearance))
        {
            if (rawSingleSelectDefaultAppearance is not Text directSingleSelectDefaultAppearance) return false;
            singleSelectDefaultAppearance = directSingleSelectDefaultAppearance;
        }

        if (!multiSelect && !editableCombo && !dropdownCombo
            && TryGet(node.Dictionary, "DS", out var rawSingleSelectDefaultStyle))
        {
            if (rawSingleSelectDefaultStyle is not Text directSingleSelectDefaultStyle) return false;
            singleSelectDefaultStyle = directSingleSelectDefaultStyle;
        }

        if (!multiSelect && !editableCombo && !dropdownCombo
            && TryGet(node.Dictionary, "RV", out var rawSingleSelectRichValue))
        {
            if (rawSingleSelectRichValue is Text directSingleSelectRichValue)
                singleSelectRichValue = directSingleSelectRichValue;
            else if (allowRichValueStream && rawSingleSelectRichValue is Reference richReference)
            {
                var richHeader = c.Asynchronous
                    ? await ReadImportObjectAsync(richReference).ConfigureAwait(false)
                    : ReadImportObject(richReference);
                if (!richHeader.Stream || richHeader.Value is not Dictionary richDictionary
                    || !TryGet(richDictionary, "Length", out _) || TryGet(richDictionary, "F", out _)
                    || !UniqueKeys(richDictionary)) return false;
                c.Text(richHeader.Length);
                c.Reserve(64);
                node.SanitizationHiddenRichValueStream = richReference;
            }
            else return false;
        }

        long choiceTextBytes = 0;
        foreach (var option in options.Items)
        {
            c.Work(1);
            if (option is Text textOption)
            {
                choiceTextBytes = checked(choiceTextBytes + textOption.RawBytes.Length);
                continue;
            }
            if (option is Array { Items.Count: 2 } pair)
            {
                if (pair.Items[0] is Text export) choiceTextBytes = checked(choiceTextBytes + export.RawBytes.Length);
                if (pair.Items[1] is Text display) choiceTextBytes = checked(choiceTextBytes + display.RawBytes.Length);
            }
        }

        if (!multiSelect)
        {
            bool hasCurrentValue = TryGet(node.Dictionary, "V", out var singleValue);
            Text? singleText = singleValue as Text;
            bool invalidCurrentValueOwner = parentOwnsCurrentValue
                ? hasCurrentValue || multiSelect || editableCombo || dropdownCombo
                : !hasCurrentValue || singleText is null;
            if (invalidCurrentValueOwner || !editableCombo && !dropdownCombo
                && !OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "V", "Opt", "Ff", "TI", "DV", "Q", "DA", "DS", "RV")) return false;
            if (TryGet(node.Dictionary, "T", out var rawName) && rawName is Text fieldName)
                choiceTextBytes = checked(choiceTextBytes + fieldName.RawBytes.Length);
            if ((editableCombo || dropdownCombo) && comboDefault is not null)
                choiceTextBytes = checked(choiceTextBytes + comboDefault.RawBytes.Length);
            if (singleSelectDefault is not null)
                choiceTextBytes = checked(choiceTextBytes + singleSelectDefault.RawBytes.Length);
            if (singleSelectDefaultAppearance is not null)
                choiceTextBytes = checked(choiceTextBytes + singleSelectDefaultAppearance.RawBytes.Length);
            if (singleSelectDefaultStyle is not null)
                choiceTextBytes = checked(choiceTextBytes + singleSelectDefaultStyle.RawBytes.Length);
            if (singleSelectRichValue is not null)
                choiceTextBytes = checked(choiceTextBytes + singleSelectRichValue.RawBytes.Length);
            if (singleText is not null)
                choiceTextBytes = checked(choiceTextBytes + singleText.RawBytes.Length);
            c.Text(choiceTextBytes);
            foreach (var option in options.Items)
            {
                c.Work(1);
                if (option is Text) continue;
                if (option is not Array { Items.Count: 2 } pair
                    || pair.Items[0] is not Text || pair.Items[1] is not Text) return false;
                c.Work(2);
            }
            return true;
        }

        if (!TryGet(node.Dictionary, "V", out var rawValues) || rawValues is not Array values
            || !TryGet(node.Dictionary, "I", out var rawIndices) || rawIndices is not Array indices)
            return false;
        Array? defaultValues = null;
        if (TryGet(node.Dictionary, "DV", out var rawDefaultValues))
        {
            if (rawDefaultValues is not Array { Items.Count: > 0 } directDefaultValues) return false;
            defaultValues = directDefaultValues;
        }
        if (values.Items.Count == 0 || indices.Items.Count == 0
            || values.Items.Count != indices.Items.Count || values.Items.Count > options.Items.Count)
            return false;
        int defaultValueCount = defaultValues?.Items.Count ?? 0;
        if (defaultValueCount > 0) c.Options(defaultValueCount);
        c.Reserve(checked(128L + 16L * (values.Items.Count + (long)indices.Items.Count + defaultValueCount)));
        c.Work(checked((long)values.Items.Count + indices.Items.Count + defaultValueCount));
        if (!OnlyKeys(node.Dictionary, "FT", "T", "TU", "TM", "V", "DV", "Opt", "Ff", "I", "TI")) return false;

        foreach (var value in values.Items)
        {
            c.Work(1);
            if (value is Text selectedValue)
                choiceTextBytes = checked(choiceTextBytes + selectedValue.RawBytes.Length);
        }
        if (defaultValues is not null)
        {
            foreach (var defaultValue in defaultValues.Items)
            {
                c.Work(1);
                if (defaultValue is not Text directDefaultValue) return false;
                choiceTextBytes = checked(choiceTextBytes + directDefaultValue.RawBytes.Length);
            }
        }
        if (TryGet(node.Dictionary, "T", out var selectedName) && selectedName is Text fieldNameValue)
            choiceTextBytes = checked(choiceTextBytes + fieldNameValue.RawBytes.Length);
        c.Text(choiceTextBytes);
        foreach (var option in options.Items)
        {
            c.Work(1);
            if (option is Text) continue;
            if (option is not Array { Items.Count: 2 } pair
                || pair.Items[0] is not Text || pair.Items[1] is not Text) return false;
            c.Work(2);
        }
        foreach (var value in values.Items)
        {
            c.Work(1);
            if (value is not Text) return false;
        }
        long previous = -1;
        foreach (var item in indices.Items)
        {
            c.Work(1);
            if (item is not Number { Integer: >= 0 } index
                || index.Integer!.Value >= options.Items.Count
                || index.Integer.Value <= previous) return false;
            previous = index.Integer.Value;
        }
        return true;

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previousIndex = 0; previousIndex < i; previousIndex++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previousIndex).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previousIndex).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    var acceptedKey = inheritedType && key == "FT" ? "Parent" : key;
                    c.Work(entry.Key.Length + acceptedKey.Length);
                    if (Matches(entry.Key, acceptedKey)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }

        bool UniqueKeys(Dictionary dictionary)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(dictionary.Items.ElementAt(i).Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (dictionary.Items.ElementAt(i).Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
            }
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenWidgetedTextRichValue(FormContext c, FormNode node, Value value)
    {
        if (value is Text) return true;
        if (value is not Reference richReference) return false;
        var header = c.Asynchronous
            ? await ReadImportObjectAsync(richReference).ConfigureAwait(false)
            : ReadImportObject(richReference);
        if (!header.Stream || header.Value is not Dictionary dictionary
            || !TryGet(dictionary, "Length", out _) || TryGet(dictionary, "F", out _)
            || !UniqueKeys(dictionary, c)) return false;
        c.Text(header.Length);
        c.Reserve(64);
        node.SanitizationHiddenRichValueStream = richReference;
        return true;
    }

    private bool HasValidWidgetedTextFieldFlags(Dictionary dictionary)
        => !TryGet(dictionary, "Ff", out var rawFlags)
            || rawFlags is Number { Integer: >= 0 and <= 4_294_967_295 };

    private bool HasValidWidgetedTextMaximumLength(Dictionary dictionary)
        => !TryGet(dictionary, "MaxLen", out var rawMaximumLength)
            || rawMaximumLength is Number { Integer: >= 1 and <= 2_147_483_647 };

    private bool ExactWidgetReferences(FormContext c, Array references, IReadOnlyList<FormWidget> widgets)
    {
        if (references.Items.Count != widgets.Count) return false;
        foreach (var item in references.Items)
        {
            c.Work(1);
            if (item is not Reference reference) return false;
            int matches = 0;
            foreach (var widget in widgets)
            {
                c.Work(1);
                if (widget.Reference == reference) matches++;
            }
            if (matches != 1) return false;
        }
        foreach (var widget in widgets)
        {
            c.Work(1);
            int occurrences = 0;
            foreach (var item in references.Items)
            {
                c.Work(1);
                if (item is Reference reference && reference == widget.Reference) occurrences++;
            }
            if (occurrences != 1) return false;
        }
        return true;
    }

    private bool ExactWidgetOwnership(FormContext c, FormWidget widget, Reference owner, SourceNavigationContext pages)
    {
        if (widget.Reference == owner || widget.Page < 0 || widget.Page >= pages.Pages.Count
            || !TryGet(widget.Dictionary, "Type", out var rawType) || rawType is not Name type
            || !Matches(type.Bytes, "Annot")
            || !TryGet(widget.Dictionary, "Subtype", out var rawSubtype) || rawSubtype is not Name subtype
            || !Matches(subtype.Bytes, "Widget")
            || !TryGet(widget.Dictionary, "Parent", out var rawParent)
            || rawParent is not Reference parent || parent != owner
            || !TryGet(widget.Dictionary, "P", out var rawPage) || rawPage is not Reference pageReference
            || pageReference != pages.Pages[widget.Page].Reference
            || !TryGet(widget.Dictionary, "F", out var rawFlags) || rawFlags is not Number { Integer: 2 or 32 }
            || !TryGet(widget.Dictionary, "Rect", out var rawRect) || rawRect is not Array rect || rect.Items.Count != 4
            || rect.Items[0] is not Number { Value: 0 } || rect.Items[1] is not Number { Value: 0 }
            || rect.Items[2] is not Number { Value: 200 } || rect.Items[3] is not Number { Value: 100 }) return false;
        for (int i = 0; i < widget.Dictionary.Items.Count; i++)
        {
            var entry = widget.Dictionary.Items.ElementAt(i);
            c.Work(1);
            for (int previous = 0; previous < i; previous++)
            {
                c.Work(entry.Key.Length + widget.Dictionary.Items.ElementAt(previous).Key.Length);
                if (entry.Key.AsSpan().SequenceEqual(widget.Dictionary.Items.ElementAt(previous).Key)) return false;
            }
            bool allowed = false;
            foreach (var key in ExactWidgetKeys)
            {
                c.Work(entry.Key.Length + key.Length);
                if (Matches(entry.Key, key)) { allowed = true; break; }
            }
            if (!allowed) return false;
        }
        return true;
    }

    private bool ExactWidgetPageSet(FormContext c, SourceNavigationContext pages)
    {
        if (pages.Pages.Count == 0 || pages.Pages.Count > budget.Limits.MaxPages
            || c.Widgets.Count > c.Limits.MaxFormWidgets) return false;
        for (int pageIndex = 0; pageIndex < pages.Pages.Count; pageIndex++)
        {
            c.Work(1);
            var page = pages.Pages[pageIndex];
            if (!OnlyWidgetKeys(c, page.Dictionary, "Type", "Parent", "MediaBox", "Resources", "Annots")
                || !TryGet(page.Dictionary, "Type", out var rawType) || rawType is not Name pageType
                || !Matches(pageType.Bytes, "Page")
                || !TryGet(page.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || !TryGet(page.Dictionary, "MediaBox", out var rawBox) || rawBox is not Array box
                || box.Items.Count != 4 || box.Items[0] is not Number { Value: 0 }
                || box.Items[1] is not Number { Value: 0 } || box.Items[2] is not Number { Value: 200 }
                || box.Items[3] is not Number { Value: 100 }
                || !TryGet(page.Dictionary, "Resources", out var rawResources)
                || rawResources is not Dictionary resources || resources.Items.Count != 0) return false;
            if (TryGet(page.Dictionary, "Annots", out var rawAnnotations))
            {
                if (rawAnnotations is not Array annotations
                    || !ExactPageWidgetReferences(c, annotations, pageIndex)) return false;
            }
            else
            {
                foreach (var widget in c.Widgets)
                {
                    c.Work(1);
                    if (widget.Page == pageIndex) return false;
                }
            }
        }
        return true;
    }

    private bool ExactPageWidgetReferences(FormContext c, Array references, int pageIndex)
    {
        int expectedCount = 0;
        foreach (var widget in c.Widgets)
        {
            c.Work(1);
            if (widget.Page == pageIndex) expectedCount++;
        }
        if (references.Items.Count != expectedCount) return false;
        foreach (var item in references.Items)
        {
            c.Work(1);
            if (item is not Reference reference) return false;
            int matches = 0;
            foreach (var widget in c.Widgets)
            {
                c.Work(1);
                if (widget.Page == pageIndex && widget.Reference == reference) matches++;
            }
            if (matches != 1) return false;
        }
        foreach (var widget in c.Widgets)
        {
            c.Work(1);
            if (widget.Page != pageIndex) continue;
            int occurrences = 0;
            foreach (var item in references.Items)
            {
                c.Work(1);
                if (item is Reference reference && reference == widget.Reference) occurrences++;
            }
            if (occurrences != 1) return false;
        }
        return true;
    }

    private bool OnlyWidgetKeys(FormContext c, Dictionary dictionary, params string[] allowed)
    {
        for (int i = 0; i < dictionary.Items.Count; i++)
        {
            var entry = dictionary.Items.ElementAt(i);
            for (int previous = 0; previous < i; previous++)
            {
                c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
            }
            bool found = false;
            foreach (var key in allowed)
            {
                c.Work(entry.Key.Length + key.Length);
                if (Matches(entry.Key, key)) { found = true; break; }
            }
            if (!found) return false;
        }
        return true;
    }

    private static readonly string[] ExactWidgetKeys = ["Type", "Subtype", "Parent", "P", "Rect", "F"];

    private async ValueTask<bool> AdmitHiddenTextFieldRemoval(FormContext c, Dictionary form, Array roots,
        SourceNavigationContext pages)
    {
        var node = c.Nodes[0];
        if (roots.Items.Count != 1 || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array
            || c.Widgets.Count < 1 || c.Widgets.Count > c.Limits.MaxFormWidgets || c.Widgets.Count != node.Widgets.Count
            || node.Widgets.Count < 1 || pages.Pages.Count == 0
            || node.Widgets[0].Reference == node.Reference
            || !TryGet(node.Dictionary, "FT", out var rawFieldType) || rawFieldType is not Name fieldType
            || !Matches(fieldType.Bytes, "Tx")
            || TryGet(node.Dictionary, "T", out var rawPartialName) && rawPartialName is not Text
            || !TryGet(node.Dictionary, "V", out var rawValue) || rawValue is not Text
            || TryGet(node.Dictionary, "DV", out var rawDefault) && rawDefault is not Text
            || TryGet(node.Dictionary, "TU", out var rawAlternateName) && rawAlternateName is not Text
            || TryGet(node.Dictionary, "TM", out var rawMappingName) && rawMappingName is not Text
            || TryGet(node.Dictionary, "DA", out var rawAppearance) && rawAppearance is not Text
            || TryGet(node.Dictionary, "DS", out var rawStyle) && rawStyle is not Text
            || TryGet(node.Dictionary, "Q", out var rawQuadding) && rawQuadding is not Number { Integer: 0 or 1 or 2 }
            || TryGet(node.Dictionary, "RV", out var rawRichValue) && rawRichValue is not Text and not Reference
            || !HasValidWidgetedTextFieldFlags(node.Dictionary)
            || !HasValidWidgetedTextMaximumLength(node.Dictionary)
            || !TryGet(node.Dictionary, "Kids", out var rawKids) || rawKids is not Array kids
            || !ExactWidgetReferences(c, kids, node.Widgets))
            return false;

        if (sourceStructure is not null
            || !OnlyFormKeys(form, "Fields")
            || !OnlyFormKeys(node.Dictionary, "FT", "T", "TU", "TM", "DA", "DS", "Q", "RV", "Ff", "MaxLen", "V", "DV", "Kids")
            || !ExactWidgetPageSet(c, pages)
            || pages.Pages.Count == 1 && !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false))
            return false;

        foreach (var widget in node.Widgets)
            if (!ExactWidgetOwnership(c, widget, node.Reference, pages)) return false;

        if (TryGet(node.Dictionary, "DV", out var defaultValue))
            c.Text(((Text)defaultValue).RawBytes.Length);
        if (TryGet(node.Dictionary, "TU", out var alternateName))
            c.Text(((Text)alternateName).RawBytes.Length);
        if (TryGet(node.Dictionary, "TM", out var mappingName))
            c.Text(((Text)mappingName).RawBytes.Length);
        if (TryGet(node.Dictionary, "DA", out var appearance))
            c.Text(((Text)appearance).RawBytes.Length);
        if (TryGet(node.Dictionary, "DS", out var style))
            c.Text(((Text)style).RawBytes.Length);
        if (TryGet(node.Dictionary, "RV", out var richValue))
        {
            if (!await AdmitHiddenWidgetedTextRichValue(c, node, richValue).ConfigureAwait(false)) return false;
            if (richValue is Text richText) c.Text(richText.RawBytes.Length);
        }
        node.RemoveSanitizationHiddenTextField = true;
        CaptureSanitizationHiddenTextField(node.Reference, node.Widgets[0].Reference, c.Origin,
            secondWidget: node.Widgets.Count == 2 ? node.Widgets[1].Reference : null);
        c.Reserve(88);
        CaptureSanitizationHiddenWidgetedTextFieldRoots([[node]], c.Origin);
        CaptureSanitizationWidgetedTextRichValueStreams([node], c.Origin);
        return true;

        bool OnlyFormKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed) { c.Work(entry.Key.Length + key.Length); if (Matches(entry.Key, key)) { found = true; break; } }
                if (!found) return false;
            }
            return true;
        }

        bool ExactFixedPage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "MediaBox", out var value) || value is not Array box || box.Items.Count != 4) return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        }

        bool ExactWidgetRect(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Rect", out var value) || value is not Array rect || rect.Items.Count != 4) return false;
            return rect.Items[0] is Number { Value: 0 } && rect.Items[1] is Number { Value: 0 }
                && rect.Items[2] is Number { Value: 200 } && rect.Items[3] is Number { Value: 100 };
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parentDictionary
                || !OnlyFormKeys(parentDictionary, "Type", "Kids", "Count")
                || !TryGet(parentDictionary, "Type", out var rawType) || rawType is not Name pageTreeType
                || !Matches(pageTreeType.Bytes, "Pages")
                || !TryGet(parentDictionary, "Count", out var rawCount) || rawCount is not Number { Value: 1 }
                || !TryGet(parentDictionary, "Kids", out var rawKids) || rawKids is not Array pageKids
                || pageKids.Items.Count != 1 || pageKids.Items[0] is not Reference child
                || child != sourcePage.Reference)
                return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenWidgetedTextHierarchyRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        if (sourceStructure is not null || roots.Items.Count != 1 || c.Nodes.Count != 2
            || c.Widgets.Count < 1 || c.Widgets.Count > c.Limits.MaxFormWidgets || pages.Pages.Count == 0
            || !TryGet(catalog, "Type", out var rawCatalogType) || rawCatalogType is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog")
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm")
            || !OnlyKeys(form, "Fields")
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array fields
            || fields.Items.Count != 1 || roots.Items[0] is not Reference rootReference
            || fields.Items[0] is not Reference fieldRoot || fieldRoot != rootReference
            || !TryFindNode(rootReference, out var root) || root.Parent is not null
            || root.Depth != 1 || root.Children.Count != 1 || root.Terminal || root.Widgets.Count != 0
            || !TryGet(root.Dictionary, "FT", out var rawRootType) || rawRootType is not Name rootType
            || !Matches(rootType.Bytes, "Tx")
            || !TryGet(root.Dictionary, "T", out var rawRootName) || rawRootName is not Text rootName
            || TryGet(root.Dictionary, "TU", out var rawRootAlternateName) && rawRootAlternateName is not Text
            || TryGet(root.Dictionary, "TM", out var rawRootMappingName) && rawRootMappingName is not Text
            || TryGet(root.Dictionary, "DA", out var rawRootAppearance) && rawRootAppearance is not Text
            || TryGet(root.Dictionary, "DS", out var rawRootStyle) && rawRootStyle is not Text
            || TryGet(root.Dictionary, "Q", out var rawRootQuadding) && rawRootQuadding is not Number { Integer: 0 or 1 or 2 }
            || TryGet(root.Dictionary, "RV", out var rawRootRichValue) && rawRootRichValue is not Text and not Reference
            || !HasValidWidgetedTextFieldFlags(root.Dictionary)
            || !TryGet(root.Dictionary, "Kids", out var rawRootKids) || rawRootKids is not Array rootKids
            || rootKids.Items.Count != 1 || rootKids.Items[0] is not Reference terminalReference
            || root.Children[0] != 1 || c.Nodes[1].Reference != terminalReference
            || !TryFindNode(terminalReference, out var terminal) || terminal.Parent != 0
            || terminal.Depth != 2 || terminal.Children.Count != 0 || !terminal.Terminal
            || terminal.Widgets.Count < 1 || terminal.Widgets.Count != c.Widgets.Count
            || terminal.Widgets[0].Reference == root.Reference
            || !TryGet(terminal.Dictionary, "Parent", out var rawTerminalParent)
            || rawTerminalParent is not Reference terminalParent || terminalParent != root.Reference
            || !TryGet(terminal.Dictionary, "T", out var rawTerminalName) || rawTerminalName is not Text terminalName
            || TryGet(terminal.Dictionary, "TU", out var rawTerminalAlternateName) && rawTerminalAlternateName is not Text
            || TryGet(terminal.Dictionary, "TM", out var rawTerminalMappingName) && rawTerminalMappingName is not Text
            || TryGet(terminal.Dictionary, "DA", out var rawTerminalAppearance) && rawTerminalAppearance is not Text
            || TryGet(terminal.Dictionary, "DS", out var rawTerminalStyle) && rawTerminalStyle is not Text
            || TryGet(terminal.Dictionary, "Q", out var rawTerminalQuadding) && rawTerminalQuadding is not Number { Integer: 0 or 1 or 2 }
            || TryGet(terminal.Dictionary, "RV", out var rawTerminalRichValue) && rawTerminalRichValue is not Text and not Reference
            || !TryGet(terminal.Dictionary, "V", out var rawValue) || rawValue is not Text value
            || TryGet(terminal.Dictionary, "DV", out var rawTerminalDefault) && rawTerminalDefault is not Text
            || !HasValidWidgetedTextFieldFlags(terminal.Dictionary)
            || !HasValidWidgetedTextMaximumLength(terminal.Dictionary)
            || !TryGet(terminal.Dictionary, "Kids", out var rawTerminalKids) || rawTerminalKids is not Array terminalKids
            || !WidgetReferencesMatch(terminalKids, terminal.Widgets)
            || !OnlyKeys(root.Dictionary, "FT", "T", "TU", "TM", "DA", "DS", "Q", "RV", "Ff", "Kids")
            || !OnlyKeys(terminal.Dictionary, "Parent", "T", "TU", "TM", "DA", "DS", "Q", "RV", "Ff", "V", "DV", "MaxLen", "Kids"))
            return false;

        foreach (var widget in terminal.Widgets)
            if (widget.Reference == root.Reference || !ExactWidget(widget)) return false;
        if (!ExactWidgetPageSet(c, pages)
            || pages.Pages.Count == 1 && !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false))
            return false;

        c.Text(rootName.RawBytes.Length);
        c.Text(terminalName.RawBytes.Length);
        c.Text(value.RawBytes.Length);
        if (TryGet(root.Dictionary, "TU", out var rootAlternateName)) c.Text(((Text)rootAlternateName).RawBytes.Length);
        if (TryGet(root.Dictionary, "TM", out var rootMappingName)) c.Text(((Text)rootMappingName).RawBytes.Length);
        if (TryGet(root.Dictionary, "DA", out var rootAppearance)) c.Text(((Text)rootAppearance).RawBytes.Length);
        if (TryGet(root.Dictionary, "DS", out var rootStyle)) c.Text(((Text)rootStyle).RawBytes.Length);
        int richValueOwners = 0;
        long richValueBytes = 0;
        if (TryGet(root.Dictionary, "RV", out var rootRichValue))
        {
            richValueOwners++;
            if (!await AdmitHiddenWidgetedTextRichValue(c, root, rootRichValue).ConfigureAwait(false)) return false;
            if (rootRichValue is Text richText) richValueBytes = checked(richValueBytes + richText.RawBytes.Length);
        }
        if (TryGet(terminal.Dictionary, "TU", out var terminalAlternateName)) c.Text(((Text)terminalAlternateName).RawBytes.Length);
        if (TryGet(terminal.Dictionary, "TM", out var terminalMappingName)) c.Text(((Text)terminalMappingName).RawBytes.Length);
        if (TryGet(terminal.Dictionary, "DA", out var terminalAppearance)) c.Text(((Text)terminalAppearance).RawBytes.Length);
        if (TryGet(terminal.Dictionary, "DS", out var terminalStyle)) c.Text(((Text)terminalStyle).RawBytes.Length);
        if (TryGet(terminal.Dictionary, "RV", out var terminalRichValue))
        {
            richValueOwners++;
            if (!await AdmitHiddenWidgetedTextRichValue(c, terminal, terminalRichValue).ConfigureAwait(false)) return false;
            if (terminalRichValue is Text richText) richValueBytes = checked(richValueBytes + richText.RawBytes.Length);
        }
        if (richValueOwners > 1) return false;
        c.Text(richValueBytes);
        if (TryGet(terminal.Dictionary, "DV", out var rawDefault))
            c.Text(((Text)rawDefault).RawBytes.Length);
        root.RemoveSanitizationHiddenTextField = true;
        terminal.RemoveSanitizationHiddenTextField = true;
        CaptureSanitizationHiddenTextField(root.Reference, terminal.Widgets[0].Reference, c.Origin,
            terminal.Reference, secondWidget: terminal.Widgets.Count == 2 ? terminal.Widgets[1].Reference : null);
        c.Reserve(88);
        CaptureSanitizationHiddenWidgetedTextFieldRoots([[root, terminal]], c.Origin);
        CaptureSanitizationWidgetedTextRichValueStreams([root, terminal], c.Origin);
        return true;

        bool TryFindNode(Reference reference, out FormNode node)
        {
            foreach (var candidate in c.Nodes)
            {
                c.Work(1);
                if (candidate.Reference == reference) { node = candidate; return true; }
            }
            node = null!;
            return false;
        }

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }

        bool WidgetReferencesMatch(Array references, List<FormWidget> widgets)
        {
            if (references.Items.Count != widgets.Count) return false;
            foreach (var item in references.Items)
            {
                c.Work(1);
                if (item is not Reference reference) return false;
                int matches = 0;
                foreach (var widget in widgets)
                {
                    c.Work(1);
                    if (widget.Reference == reference) matches++;
                }
                if (matches != 1) return false;
            }
            foreach (var widget in widgets)
            {
                c.Work(1);
                int occurrences = 0;
                foreach (var item in references.Items)
                {
                    c.Work(1);
                    if (item is Reference reference && reference == widget.Reference) occurrences++;
                }
                if (occurrences != 1) return false;
            }
            return true;
        }

        bool ExactWidget(FormWidget widget)
        {
            if (widget.Reference == root.Reference || widget.Reference == terminal.Reference
                || widget.Page < 0 || widget.Page >= pages.Pages.Count
                || !TryGet(widget.Dictionary, "Type", out var rawWidgetType) || rawWidgetType is not Name widgetType
                || !Matches(widgetType.Bytes, "Annot")
                || !TryGet(widget.Dictionary, "Subtype", out var rawSubtype) || rawSubtype is not Name subtype
                || !Matches(subtype.Bytes, "Widget")
                || !TryGet(widget.Dictionary, "Parent", out var rawWidgetParent)
                || rawWidgetParent is not Reference widgetParent || widgetParent != terminal.Reference
                || !TryGet(widget.Dictionary, "P", out var rawPage) || rawPage is not Reference page
                || page != pages.Pages[widget.Page].Reference
                || !TryGet(widget.Dictionary, "F", out var rawWidgetFlags)
                || rawWidgetFlags is not Number { Integer: 2 or 32 }
                || !ExactWidgetRect(widget.Dictionary)
                || !OnlyKeys(widget.Dictionary, "Type", "Subtype", "Parent", "P", "Rect", "F")) return false;
            return true;
        }

        bool ExactPage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Type", out var rawType) || rawType is not Name pageType
                || !Matches(pageType.Bytes, "Page")
                || !TryGet(dictionary, "MediaBox", out var rawBox) || rawBox is not Array box || box.Items.Count != 4)
                return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        }

        bool ExactWidgetRect(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Rect", out var rawRect) || rawRect is not Array rect || rect.Items.Count != 4)
                return false;
            return rect.Items[0] is Number { Value: 0 } && rect.Items[1] is Number { Value: 0 }
                && rect.Items[2] is Number { Value: 200 } && rect.Items[3] is Number { Value: 100 };
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parentDictionary
                || !OnlyKeys(parentDictionary, "Type", "Kids", "Count")
                || !TryGet(parentDictionary, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parentDictionary, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parentDictionary, "Kids", out var rawKids) || rawKids is not Array pageKids
                || pageKids.Items.Count != 1 || pageKids.Items[0] is not Reference child
                || child != sourcePage.Reference) return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenWidgetedTextThreeLevelHierarchyRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        if (sourceStructure is not null || roots.Items.Count != 1 || c.Nodes.Count != 3
            || c.Widgets.Count < 1 || c.Widgets.Count > c.Limits.MaxFormWidgets || pages.Pages.Count == 0
            || !TryGet(catalog, "Type", out var rawCatalogType) || rawCatalogType is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog")
            || !OnlyKeys(catalog, "Type", "Pages", "AcroForm")
            || !OnlyKeys(form, "Fields")
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array fields
            || fields.Items.Count != 1 || roots.Items[0] is not Reference rootReference
            || fields.Items[0] is not Reference fieldRoot || fieldRoot != rootReference
            || !TryFindNode(rootReference, out var root) || root.Parent is not null
            || root.Depth != 1 || root.Children.Count != 1 || root.Terminal || root.Widgets.Count != 0
            || !TryGet(root.Dictionary, "FT", out var rawRootType) || rawRootType is not Name rootType
            || !Matches(rootType.Bytes, "Tx")
            || !TryGet(root.Dictionary, "T", out var rawRootName) || rawRootName is not Text rootName
            || TryGet(root.Dictionary, "TU", out var rawRootAlternateName) && rawRootAlternateName is not Text
            || TryGet(root.Dictionary, "TM", out var rawRootMappingName) && rawRootMappingName is not Text
            || TryGet(root.Dictionary, "DA", out var rawRootAppearance) && rawRootAppearance is not Text
            || TryGet(root.Dictionary, "DS", out var rawRootStyle) && rawRootStyle is not Text
            || TryGet(root.Dictionary, "Q", out var rawRootQuadding) && rawRootQuadding is not Number { Integer: 0 or 1 or 2 }
            || TryGet(root.Dictionary, "RV", out var rawRootRichValue) && rawRootRichValue is not Text and not Reference
            || !HasValidWidgetedTextFieldFlags(root.Dictionary)
            || !TryGet(root.Dictionary, "Kids", out var rawRootKids) || rawRootKids is not Array rootKids
            || rootKids.Items.Count != 1 || rootKids.Items[0] is not Reference intermediateReference
            || root.Children[0] != 1 || c.Nodes[1].Reference != intermediateReference
            || !TryFindNode(intermediateReference, out var intermediate) || intermediate.Parent != 0
            || intermediate.Depth != 2 || intermediate.Children.Count != 1 || intermediate.Terminal
            || intermediate.Widgets.Count != 0
            || !TryGet(intermediate.Dictionary, "Parent", out var rawIntermediateParent)
            || rawIntermediateParent is not Reference intermediateParent || intermediateParent != root.Reference
            || !TryGet(intermediate.Dictionary, "T", out var rawIntermediateName)
            || rawIntermediateName is not Text intermediateName
            || TryGet(intermediate.Dictionary, "TU", out var rawIntermediateAlternateName)
                && rawIntermediateAlternateName is not Text
            || TryGet(intermediate.Dictionary, "TM", out var rawIntermediateMappingName)
                && rawIntermediateMappingName is not Text
            || TryGet(intermediate.Dictionary, "DA", out var rawIntermediateAppearance)
                && rawIntermediateAppearance is not Text
            || TryGet(intermediate.Dictionary, "DS", out var rawIntermediateStyle)
                && rawIntermediateStyle is not Text
            || TryGet(intermediate.Dictionary, "Q", out var rawIntermediateQuadding)
                && rawIntermediateQuadding is not Number { Integer: 0 or 1 or 2 }
            || TryGet(intermediate.Dictionary, "RV", out var rawIntermediateRichValue)
                && rawIntermediateRichValue is not Text and not Reference
            || !HasValidWidgetedTextFieldFlags(intermediate.Dictionary)
            || !TryGet(intermediate.Dictionary, "Kids", out var rawIntermediateKids)
            || rawIntermediateKids is not Array intermediateKids || intermediateKids.Items.Count != 1
            || intermediateKids.Items[0] is not Reference terminalReference
            || intermediate.Children[0] != 2 || c.Nodes[2].Reference != terminalReference
            || !TryFindNode(terminalReference, out var terminal) || terminal.Parent != 1
            || terminal.Depth != 3 || terminal.Children.Count != 0 || !terminal.Terminal
            || terminal.Widgets.Count < 1 || terminal.Widgets.Count != c.Widgets.Count
            || terminal.Widgets[0].Reference == root.Reference
            || terminal.Widgets[0].Reference == intermediate.Reference
            || !TryGet(terminal.Dictionary, "Parent", out var rawTerminalParent)
            || rawTerminalParent is not Reference terminalParent || terminalParent != intermediate.Reference
            || !TryGet(terminal.Dictionary, "T", out var rawTerminalName) || rawTerminalName is not Text terminalName
            || TryGet(terminal.Dictionary, "TU", out var rawTerminalAlternateName) && rawTerminalAlternateName is not Text
            || TryGet(terminal.Dictionary, "TM", out var rawTerminalMappingName) && rawTerminalMappingName is not Text
            || TryGet(terminal.Dictionary, "DA", out var rawTerminalAppearance) && rawTerminalAppearance is not Text
            || TryGet(terminal.Dictionary, "DS", out var rawTerminalStyle) && rawTerminalStyle is not Text
            || TryGet(terminal.Dictionary, "Q", out var rawTerminalQuadding) && rawTerminalQuadding is not Number { Integer: 0 or 1 or 2 }
            || TryGet(terminal.Dictionary, "RV", out var rawTerminalRichValue) && rawTerminalRichValue is not Text and not Reference
            || !TryGet(terminal.Dictionary, "V", out var rawValue) || rawValue is not Text value
            || TryGet(terminal.Dictionary, "DV", out var rawTerminalDefault) && rawTerminalDefault is not Text
            || !HasValidWidgetedTextFieldFlags(terminal.Dictionary)
            || !HasValidWidgetedTextMaximumLength(terminal.Dictionary)
            || !TryGet(terminal.Dictionary, "Kids", out var rawTerminalKids)
            || rawTerminalKids is not Array terminalKids || !ExactWidgetReferences(c, terminalKids, terminal.Widgets)
            || !OnlyKeys(root.Dictionary, "FT", "T", "TU", "TM", "DA", "DS", "Q", "RV", "Ff", "Kids")
            || !OnlyKeys(intermediate.Dictionary, "Parent", "T", "TU", "TM", "DA", "DS", "Q", "RV", "Ff", "Kids")
            || !OnlyKeys(terminal.Dictionary, "Parent", "T", "TU", "TM", "DA", "DS", "Q", "RV", "Ff", "V", "DV", "MaxLen", "Kids"))
            return false;

        foreach (var widget in terminal.Widgets)
            if (widget.Reference == root.Reference || widget.Reference == intermediate.Reference
                || !ExactWidgetOwnership(c, widget, terminal.Reference, pages)) return false;
        if (!ExactWidgetPageSet(c, pages)
            || pages.Pages.Count == 1 && !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false))
            return false;

        c.Text(rootName.RawBytes.Length);
        c.Text(intermediateName.RawBytes.Length);
        c.Text(terminalName.RawBytes.Length);
        c.Text(value.RawBytes.Length);
        if (TryGet(root.Dictionary, "TU", out var rootAlternateName)) c.Text(((Text)rootAlternateName).RawBytes.Length);
        if (TryGet(root.Dictionary, "TM", out var rootMappingName)) c.Text(((Text)rootMappingName).RawBytes.Length);
        if (TryGet(root.Dictionary, "DA", out var rootAppearance)) c.Text(((Text)rootAppearance).RawBytes.Length);
        if (TryGet(root.Dictionary, "DS", out var rootStyle)) c.Text(((Text)rootStyle).RawBytes.Length);
        int richValueOwners = 0;
        long richValueBytes = 0;
        if (TryGet(root.Dictionary, "RV", out var rootRichValue))
        {
            richValueOwners++;
            if (!await AdmitHiddenWidgetedTextRichValue(c, root, rootRichValue).ConfigureAwait(false)) return false;
            if (rootRichValue is Text richText) richValueBytes = checked(richValueBytes + richText.RawBytes.Length);
        }
        if (TryGet(intermediate.Dictionary, "TU", out var intermediateAlternateName)) c.Text(((Text)intermediateAlternateName).RawBytes.Length);
        if (TryGet(intermediate.Dictionary, "TM", out var intermediateMappingName)) c.Text(((Text)intermediateMappingName).RawBytes.Length);
        if (TryGet(intermediate.Dictionary, "DA", out var intermediateAppearance)) c.Text(((Text)intermediateAppearance).RawBytes.Length);
        if (TryGet(intermediate.Dictionary, "DS", out var intermediateStyle)) c.Text(((Text)intermediateStyle).RawBytes.Length);
        if (TryGet(intermediate.Dictionary, "RV", out var intermediateRichValue))
        {
            richValueOwners++;
            if (!await AdmitHiddenWidgetedTextRichValue(c, intermediate, intermediateRichValue).ConfigureAwait(false)) return false;
            if (intermediateRichValue is Text richText) richValueBytes = checked(richValueBytes + richText.RawBytes.Length);
        }
        if (TryGet(terminal.Dictionary, "TU", out var terminalAlternateName)) c.Text(((Text)terminalAlternateName).RawBytes.Length);
        if (TryGet(terminal.Dictionary, "TM", out var terminalMappingName)) c.Text(((Text)terminalMappingName).RawBytes.Length);
        if (TryGet(terminal.Dictionary, "DA", out var terminalAppearance)) c.Text(((Text)terminalAppearance).RawBytes.Length);
        if (TryGet(terminal.Dictionary, "DS", out var terminalStyle)) c.Text(((Text)terminalStyle).RawBytes.Length);
        if (TryGet(terminal.Dictionary, "RV", out var terminalRichValue))
        {
            richValueOwners++;
            if (!await AdmitHiddenWidgetedTextRichValue(c, terminal, terminalRichValue).ConfigureAwait(false)) return false;
            if (terminalRichValue is Text richText) richValueBytes = checked(richValueBytes + richText.RawBytes.Length);
        }
        if (richValueOwners > 1) return false;
        c.Text(richValueBytes);
        if (TryGet(terminal.Dictionary, "DV", out var rawDefault))
            c.Text(((Text)rawDefault).RawBytes.Length);
        root.RemoveSanitizationHiddenTextField = true;
        intermediate.RemoveSanitizationHiddenTextField = true;
        terminal.RemoveSanitizationHiddenTextField = true;
        CaptureSanitizationHiddenTextField(root.Reference, terminal.Widgets[0].Reference, c.Origin,
            intermediate.Reference, terminal.Reference,
            terminal.Widgets.Count == 2 ? terminal.Widgets[1].Reference : null);
        c.Reserve(88);
        CaptureSanitizationHiddenWidgetedTextFieldRoots([[root, intermediate, terminal]], c.Origin);
        CaptureSanitizationWidgetedTextRichValueStreams([root, intermediate, terminal], c.Origin);
        return true;

        bool TryFindNode(Reference reference, out FormNode node)
        {
            foreach (var candidate in c.Nodes)
            {
                c.Work(1);
                if (candidate.Reference == reference) { node = candidate; return true; }
            }
            node = null!;
            return false;
        }

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }

        bool ExactPage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Type", out var rawType) || rawType is not Name pageType
                || !Matches(pageType.Bytes, "Page")
                || !TryGet(dictionary, "MediaBox", out var rawBox) || rawBox is not Array box || box.Items.Count != 4)
                return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        }

        bool ExactWidgetRect(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Rect", out var rawRect) || rawRect is not Array rect || rect.Items.Count != 4)
                return false;
            return rect.Items[0] is Number { Value: 0 } && rect.Items[1] is Number { Value: 0 }
                && rect.Items[2] is Number { Value: 200 } && rect.Items[3] is Number { Value: 100 };
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parentDictionary
                || !OnlyKeys(parentDictionary, "Type", "Kids", "Count")
                || !TryGet(parentDictionary, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parentDictionary, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parentDictionary, "Kids", out var rawKids) || rawKids is not Array pageKids
                || pageKids.Items.Count != 1 || pageKids.Items[0] is not Reference child
                || child != sourcePage.Reference) return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenWidgetedChoiceFieldRootsRemoval(FormContext c, Dictionary catalog,
        Dictionary form, Array roots, SourceNavigationContext pages)
    {
        int count = roots.Items.Count;
        if (count < 2 || count > c.Limits.MaxFormFields || c.Nodes.Count != count || c.Widgets.Count != count
            || pages.Pages.Count != 1 || sourceStructure is not null
            || !TryGet(catalog, "Type", out var rawCatalogType) || rawCatalogType is not Name catalogType
            || !Matches(catalogType.Bytes, "Catalog")
            || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array fields
            || fields.Items.Count != count || !OnlyKeys(catalog, "Type", "Pages", "AcroForm")
            || !OnlyKeys(form, "Fields")
            || !OnlyKeys(pages.Pages[0].Dictionary, "Type", "Parent", "MediaBox", "Resources", "Annots")
            || !ExactPage(pages.Pages[0].Dictionary)
            || !await ExactPageTree(pages.Pages[0]).ConfigureAwait(false)
            || !TryGet(pages.Pages[0].Dictionary, "Resources", out var rawResources)
            || rawResources is not Dictionary resources || resources.Items.Count != 0
            || !TryGet(pages.Pages[0].Dictionary, "Annots", out var rawAnnotations)
            || rawAnnotations is not Array annotations || annotations.Items.Count != count)
            return false;

        for (int i = 0; i < count; i++)
        {
            c.Work(1);
            if (roots.Items[i] is not Reference fieldReference || fields.Items[i] is not Reference formReference
                || formReference != fieldReference || !TryFindNode(fieldReference, out var node)
                || node.Parent is not null || node.Children.Count != 0 || !node.Terminal
                || node.Widgets.Count != 1 || node.Widgets[0].Page != 0
                || node.Widgets[0].Reference == node.Reference
                || !TryGet(node.Dictionary, "FT", out var rawFieldType) || rawFieldType is not Name fieldType
                || !Matches(fieldType.Bytes, "Ch")
                || !TryGet(node.Dictionary, "T", out var rawName) || rawName is not Text name
                || !TryGet(node.Dictionary, "V", out var rawValue)
                || TryGet(node.Dictionary, "Ff", out var rawFieldFlags)
                    && rawFieldFlags is not Number { Integer: 0 or 131072 or 2097152 or 393216 }
                || !TryGet(node.Dictionary, "Kids", out var rawKids) || rawKids is not Array kids
                || kids.Items.Count != 1 || kids.Items[0] is not Reference widgetReference
                || widgetReference != node.Widgets[0].Reference)
                return false;

            bool multiSelect = rawFieldFlags is Number { Integer: 2097152 };
            bool editableCombo = rawFieldFlags is Number { Integer: 393216 };
            bool dropdownCombo = rawFieldFlags is Number { Integer: 131072 };
            bool noOptionsEditableCombo = editableCombo && !TryGet(node.Dictionary, "Opt", out _);
            long multiSelectTextBytes = 0;
            if (multiSelect)
            {
                if (rawValue is not Array selectedValues || selectedValues.Items.Count == 0
                    || !TryGet(node.Dictionary, "Opt", out var rawMultiOptions)
                    || rawMultiOptions is not Array multiOptions || multiOptions.Items.Count == 0
                    || !TryGet(node.Dictionary, "I", out var rawMultiIndices)
                    || rawMultiIndices is not Array multiIndices || multiIndices.Items.Count == 0
                    || multiIndices.Items.Count != selectedValues.Items.Count
                    || !OnlyKeys(node.Dictionary, "FT", "T", "Ff", "V", "DV", "Opt", "I", "Kids"))
                    return false;

                Array? defaults = null;
                if (TryGet(node.Dictionary, "DV", out var rawMultiDefault))
                {
                    if (rawMultiDefault is not Array { Items.Count: > 0 } directDefaults) return false;
                    defaults = directDefaults;
                }

                c.Options(selectedValues.Items.Count);
                c.Options(multiOptions.Items.Count);
                if (defaults is not null) c.Options(defaults.Items.Count);
                c.Reserve(checked(128L + 16L * (selectedValues.Items.Count + (long)multiIndices.Items.Count
                    + multiOptions.Items.Count + (defaults?.Items.Count ?? 0))));

                foreach (var selectedValue in selectedValues.Items)
                {
                    c.Work(1);
                    if (selectedValue is not Text selectedText) return false;
                    multiSelectTextBytes = checked(multiSelectTextBytes + selectedText.RawBytes.Length);
                }

                foreach (var option in multiOptions.Items)
                {
                    c.Work(1);
                    if (option is Text textOption)
                    {
                        multiSelectTextBytes = checked(multiSelectTextBytes + textOption.RawBytes.Length);
                        continue;
                    }
                    if (option is not Array { Items.Count: 2 } pair
                        || pair.Items[0] is not Text export || pair.Items[1] is not Text display) return false;
                    multiSelectTextBytes = checked(multiSelectTextBytes + export.RawBytes.Length + display.RawBytes.Length);
                    c.Work(2);
                }

                int previousIndex = -1;
                foreach (var item in multiIndices.Items)
                {
                    c.Work(1);
                    if (item is not Number { Integer: >= 0 } index
                        || index.Integer!.Value >= multiOptions.Items.Count
                        || index.Integer.Value <= previousIndex) return false;
                    previousIndex = (int)index.Integer.Value;
                }

                if (defaults is not null)
                {
                    foreach (var defaultValue in defaults.Items)
                    {
                        c.Work(1);
                        if (defaultValue is not Text defaultText) return false;
                        multiSelectTextBytes = checked(multiSelectTextBytes + defaultText.RawBytes.Length);
                    }
                }
            }
            else
            {
                if (rawValue is not Text
                    || editableCombo && TryGet(node.Dictionary, "I", out _)
                    || !(editableCombo
                        ? noOptionsEditableCombo
                            ? OnlyKeys(node.Dictionary, "FT", "T", "Ff", "V", "DV", "Kids")
                            : OnlyKeys(node.Dictionary, "FT", "T", "Ff", "V", "DV", "Opt", "TI", "Kids")
                        : dropdownCombo
                            ? OnlyKeys(node.Dictionary, "FT", "T", "Ff", "V", "DV", "Opt", "TI", "I", "Kids")
                            : OnlyKeys(node.Dictionary, "FT", "T", "Ff", "V", "Opt", "Kids")))
                    return false;
                if (TryGet(node.Dictionary, "Opt", out var rawOptions))
                {
                    if (rawOptions is not Array options || options.Items.Count == 0) return false;
                    c.Options(options.Items.Count);
                    c.Reserve(checked(64L + 16L * options.Items.Count));
                    long optionTextBytes = 0;
                    foreach (var option in options.Items)
                    {
                        c.Work(1);
                        if (option is Text textOption)
                        {
                            optionTextBytes = checked(optionTextBytes + textOption.RawBytes.Length);
                            continue;
                        }
                        if (option is not Array { Items.Count: 2 } pair
                            || pair.Items[0] is not Text export || pair.Items[1] is not Text display)
                            return false;
                        optionTextBytes = checked(optionTextBytes + export.RawBytes.Length + display.RawBytes.Length);
                        c.Work(2);
                    }
                    if (editableCombo || dropdownCombo)
                    {
                        long defaultBytes = 0;
                        if (TryGet(node.Dictionary, "DV", out var rawDefault))
                        {
                            if (rawDefault is not Text defaultText) return false;
                            defaultBytes = defaultText.RawBytes.Length;
                        }
                        optionTextBytes = checked(optionTextBytes + ((Text)rawValue).RawBytes.Length + defaultBytes);
                        if (TryGet(node.Dictionary, "TI", out var rawTopIndex)
                            && (rawTopIndex is not Number { Integer: >= 0 } topIndex
                                || topIndex.Integer!.Value >= options.Items.Count)) return false;
                        if (TryGet(node.Dictionary, "I", out var rawSelectedIndex))
                        {
                            if (!dropdownCombo || rawSelectedIndex is not Number { Integer: >= 0 } selectedIndex
                                || selectedIndex.Integer!.Value >= options.Items.Count) return false;
                            c.Work(1);
                        }
                    }
                    else if (TryGet(node.Dictionary, "DV", out _) || TryGet(node.Dictionary, "TI", out _)
                        || TryGet(node.Dictionary, "I", out _)) return false;
                    c.Text(optionTextBytes);
                }
                else if (noOptionsEditableCombo)
                {
                    if (TryGet(node.Dictionary, "TI", out _) || TryGet(node.Dictionary, "I", out _)) return false;
                    long comboValueBytes = ((Text)rawValue).RawBytes.Length;
                    if (TryGet(node.Dictionary, "DV", out var rawNoOptionsDefault))
                    {
                        if (rawNoOptionsDefault is not Text defaultText) return false;
                        comboValueBytes = checked(comboValueBytes + defaultText.RawBytes.Length);
                    }
                    c.Text(comboValueBytes);
                }
                else if (editableCombo || dropdownCombo) return false;
            }

            var widget = node.Widgets[0];
            if (!TryGet(widget.Dictionary, "Type", out var rawWidgetType) || rawWidgetType is not Name widgetType
                || !Matches(widgetType.Bytes, "Annot")
                || !TryGet(widget.Dictionary, "Subtype", out var rawSubtype) || rawSubtype is not Name subtype
                || !Matches(subtype.Bytes, "Widget")
                || !TryGet(widget.Dictionary, "Parent", out var rawParent) || rawParent is not Reference parent
                || parent != node.Reference
                || !TryGet(widget.Dictionary, "P", out var rawPage) || rawPage is not Reference page
                || page != pages.Pages[0].Reference
                || !TryGet(widget.Dictionary, "F", out var rawWidgetFlags)
                || rawWidgetFlags is not Number { Integer: 2 or 32 }
                || !ExactWidgetRect(widget.Dictionary)
                || !OnlyKeys(widget.Dictionary, "Type", "Subtype", "Parent", "P", "Rect", "F"))
                return false;

            c.Text(name.RawBytes.Length);
            if (multiSelect) c.Text(multiSelectTextBytes);
            for (int previous = 0; previous < i; previous++)
            {
                c.Work(name.RawBytes.Length + 1L);
                if (roots.Items[previous] is not Reference previousField || !TryFindNode(previousField, out var previousNode)
                    || !TryGet(previousNode.Dictionary, "T", out var previousNameValue)
                    || previousNameValue is not Text previousName
                    || name.RawBytes.AsSpan().SequenceEqual(previousName.RawBytes)
                    || previousField == fieldReference || previousNode.Widgets.Count != 1
                    || previousField == widget.Reference || previousNode.Widgets[0].Reference == node.Reference
                    || previousNode.Widgets[0].Reference == widget.Reference)
                    return false;
            }

            bool annotationFound = false;
            for (int annotationIndex = 0; annotationIndex < annotations.Items.Count; annotationIndex++)
            {
                c.Work(1);
                if (annotations.Items[annotationIndex] is not Reference annotation) return false;
                if (annotation == widget.Reference)
                {
                    if (annotationFound) return false;
                    annotationFound = true;
                }
                for (int previousAnnotation = 0; previousAnnotation < annotationIndex; previousAnnotation++)
                {
                    c.Work(1);
                    if (annotations.Items[previousAnnotation] is not Reference prior || prior == annotation) return false;
                }
            }
            if (!annotationFound) return false;
        }

        for (int i = 0; i < count; i++)
        {
            c.Work(1);
            if (roots.Items[i] is not Reference reference || !TryFindNode(reference, out var node)) return false;
            node.RemoveSanitizationHiddenChoiceField = true;
        }
        CaptureSanitizationHiddenWidgetedChoiceFieldRoots(c.Nodes, c.Origin);
        return true;

        bool TryFindNode(Reference reference, out FormNode node)
        {
            foreach (var candidate in c.Nodes)
            {
                c.Work(1);
                if (candidate.Reference == reference) { node = candidate; return true; }
            }
            node = null!;
            return false;
        }

        bool OnlyKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed)
                {
                    c.Work(entry.Key.Length + key.Length);
                    if (Matches(entry.Key, key)) { found = true; break; }
                }
                if (!found) return false;
            }
            return true;
        }

        bool ExactPage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Type", out var rawType) || rawType is not Name pageType
                || !Matches(pageType.Bytes, "Page")
                || !TryGet(dictionary, "MediaBox", out var rawBox) || rawBox is not Array box || box.Items.Count != 4)
                return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        }

        bool ExactWidgetRect(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Rect", out var rawRect) || rawRect is not Array rect || rect.Items.Count != 4)
                return false;
            return rect.Items[0] is Number { Value: 0 } && rect.Items[1] is Number { Value: 0 }
                && rect.Items[2] is Number { Value: 200 } && rect.Items[3] is Number { Value: 100 };
        }

        async ValueTask<bool> ExactPageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parentDictionary
                || !OnlyKeys(parentDictionary, "Type", "Kids", "Count")
                || !TryGet(parentDictionary, "Type", out var rawType) || rawType is not Name pagesType
                || !Matches(pagesType.Bytes, "Pages")
                || !TryGet(parentDictionary, "Count", out var rawCount) || rawCount is not Number { Integer: 1 }
                || !TryGet(parentDictionary, "Kids", out var rawKids) || rawKids is not Array pageKids
                || pageKids.Items.Count != 1 || pageKids.Items[0] is not Reference child
                || child != sourcePage.Reference)
                return false;
            return true;
        }
    }

    private async ValueTask<bool> AdmitHiddenChoiceFieldRemoval(FormContext c, Dictionary form, Array roots,
        SourceNavigationContext pages)
    {
        var node = c.Nodes[0];
        if (roots.Items.Count != 1 || !TryGet(form, "Fields", out var rawFields) || rawFields is not Array
            || c.Widgets.Count != 1 || node.Widgets.Count != 1
            || node.Widgets[0].Page != 0 || node.Widgets[0].Reference == node.Reference
            || !TryGet(node.Dictionary, "FT", out var rawFieldType) || rawFieldType is not Name fieldType
            || !Matches(fieldType.Bytes, "Ch")
            || TryGet(node.Dictionary, "T", out var rawPartialName) && rawPartialName is not Text
            || !TryGet(node.Dictionary, "V", out var rawValue)
            || TryGet(node.Dictionary, "Ff", out var rawFieldFlags)
                && rawFieldFlags is not Number { Integer: 0 or 131072 or 2097152 or 393216 }
            || !TryGet(node.Dictionary, "Kids", out var rawKids) || rawKids is not Array kids
            || kids.Items.Count != 1 || kids.Items[0] is not Reference widgetReference
            || widgetReference != node.Widgets[0].Reference
            || !TryGet(node.Widgets[0].Dictionary, "F", out var rawWidgetFlags)
            || rawWidgetFlags is not Number { Integer: 2 or 32 })
            return false;

        bool multiSelect = rawFieldFlags is Number { Integer: 2097152 };
        bool editableCombo = rawFieldFlags is Number { Integer: 393216 };
        bool dropdownCombo = rawFieldFlags is Number { Integer: 131072 };
        bool noOptionsEditableCombo = editableCombo && !TryGet(node.Dictionary, "Opt", out _);
        bool singleSelect = !multiSelect && !editableCombo && !dropdownCombo;
        Array? options = null;
        if (multiSelect)
        {
            if (rawValue is not Array selectedValues || selectedValues.Items.Count == 0
                || !TryGet(node.Dictionary, "Opt", out var rawMultiOptions)
                || rawMultiOptions is not Array multiOptions || multiOptions.Items.Count == 0
                || !TryGet(node.Dictionary, "I", out var rawMultiIndices)
                || rawMultiIndices is not Array multiIndices || multiIndices.Items.Count == 0
                || selectedValues.Items.Count != multiIndices.Items.Count
                || !TryGet(node.Dictionary, "T", out var rawMultiSelectName)
                || rawMultiSelectName is not Text multiSelectName)
                return false;
            Array? defaults = null;
            if (TryGet(node.Dictionary, "DV", out var rawMultiDefault))
            {
                if (rawMultiDefault is not Array { Items.Count: > 0 } directDefaults) return false;
                defaults = directDefaults;
            }

            c.Options(selectedValues.Items.Count);
            c.Options(multiOptions.Items.Count);
            if (defaults is not null) c.Options(defaults.Items.Count);
            c.Reserve(checked(128L + 16L * (selectedValues.Items.Count + (long)multiIndices.Items.Count
                + multiOptions.Items.Count + (defaults?.Items.Count ?? 0))));

            long multiSelectTextBytes = multiSelectName.RawBytes.Length;
            foreach (var selectedValue in selectedValues.Items)
            {
                c.Work(1);
                if (selectedValue is not Text selectedText) return false;
                multiSelectTextBytes = checked(multiSelectTextBytes + selectedText.RawBytes.Length);
            }
            foreach (var option in multiOptions.Items)
            {
                c.Work(1);
                if (option is Text textOption)
                {
                    multiSelectTextBytes = checked(multiSelectTextBytes + textOption.RawBytes.Length);
                    continue;
                }
                if (option is not Array { Items.Count: 2 } pair
                    || pair.Items[0] is not Text export || pair.Items[1] is not Text display)
                    return false;
                multiSelectTextBytes = checked(multiSelectTextBytes + export.RawBytes.Length + display.RawBytes.Length);
                c.Work(2);
            }
            int previousIndex = -1;
            foreach (var item in multiIndices.Items)
            {
                c.Work(1);
                if (item is not Number { Integer: >= 0 } index
                    || index.Integer!.Value >= multiOptions.Items.Count
                    || index.Integer.Value <= previousIndex) return false;
                previousIndex = (int)index.Integer.Value;
            }
            if (defaults is not null)
            {
                foreach (var defaultValue in defaults.Items)
                {
                    c.Work(1);
                    if (defaultValue is not Text defaultText) return false;
                    multiSelectTextBytes = checked(multiSelectTextBytes + defaultText.RawBytes.Length);
                }
            }
            c.Text(multiSelectTextBytes);
        }
        else
        {
            if (rawValue is not Text) return false;
            Text? comboName = null;
            if (editableCombo || dropdownCombo)
            {
                if (!TryGet(node.Dictionary, "T", out var rawComboName) || rawComboName is not Text name
                    || editableCombo && TryGet(node.Dictionary, "I", out _)) return false;
                comboName = name;
            }
            if (TryGet(node.Dictionary, "Opt", out var rawOptions))
            {
                if (rawOptions is not Array directOptions || directOptions.Items.Count == 0) return false;
                options = directOptions;
                c.Options(options.Items.Count);
                if (singleSelect || editableCombo || dropdownCombo)
                    c.Reserve(checked(64L + 16L * options.Items.Count));
                long optionTextBytes = 0;
                foreach (var option in options.Items)
                {
                    c.Work(1);
                    if (option is Text textOption)
                    {
                        optionTextBytes = checked(optionTextBytes + textOption.RawBytes.Length);
                        continue;
                    }
                    if (option is not Array { Items.Count: 2 } pair
                        || pair.Items[0] is not Text export || pair.Items[1] is not Text display)
                        return false;
                    optionTextBytes = checked(optionTextBytes + export.RawBytes.Length + display.RawBytes.Length);
                    c.Work(2);
                }
                if (singleSelect) c.Text(optionTextBytes);
                else if (editableCombo || dropdownCombo)
                {
                    optionTextBytes = checked(optionTextBytes + comboName!.RawBytes.Length + ((Text)rawValue).RawBytes.Length);
                    if (TryGet(node.Dictionary, "DV", out var comboDefault))
                    {
                        if (comboDefault is not Text defaultText) return false;
                        optionTextBytes = checked(optionTextBytes + defaultText.RawBytes.Length);
                    }
                    c.Text(optionTextBytes);
                }
            }
            else if (noOptionsEditableCombo)
            {
                if (TryGet(node.Dictionary, "I", out _) || TryGet(node.Dictionary, "TI", out _)) return false;
                long comboValueBytes = comboName!.RawBytes.Length + ((Text)rawValue).RawBytes.Length;
                if (TryGet(node.Dictionary, "DV", out var rawNoOptionsDefault))
                {
                    if (rawNoOptionsDefault is not Text defaultText) return false;
                    comboValueBytes = checked(comboValueBytes + defaultText.RawBytes.Length);
                }
                c.Text(comboValueBytes);
            }
            else if (editableCombo || dropdownCombo || TryGet(node.Dictionary, "DV", out _)
                || TryGet(node.Dictionary, "I", out _) || TryGet(node.Dictionary, "TI", out _)) return false;

            if (TryGet(node.Dictionary, "DV", out var rawDefault) && rawDefault is not Text) return false;
            if (TryGet(node.Dictionary, "I", out var rawSelectedIndices))
            {
                if (dropdownCombo)
                {
                    if (rawSelectedIndices is not Number { Integer: >= 0 } index
                        || options is null || index.Integer!.Value >= options.Items.Count) return false;
                    c.Work(1);
                }
                else
                {
                    if (rawSelectedIndices is not Array { Items.Count: 1 } singleIndex
                        || singleIndex.Items[0] is not Number { Integer: >= 0 } index
                        || options is null || index.Integer!.Value >= options.Items.Count) return false;
                    c.Work(1);
                }
            }
            if (TryGet(node.Dictionary, "TI", out var rawTopIndex)
                && (rawTopIndex is not Number { Integer: >= 0 } topIndex
                    || options is null || topIndex.Integer!.Value >= options.Items.Count)) return false;
            if ((editableCombo || dropdownCombo) && options is null && !noOptionsEditableCombo) return false;
        }

        if (sourceStructure is not null
            || !OnlyChoiceKeys(form, "Fields")
            || !(multiSelect
                ? OnlyChoiceKeys(node.Dictionary, "FT", "T", "Ff", "V", "DV", "Opt", "I", "Kids")
                : editableCombo
                    ? noOptionsEditableCombo
                        ? OnlyChoiceKeys(node.Dictionary, "FT", "T", "Ff", "V", "DV", "Kids")
                        : OnlyChoiceKeys(node.Dictionary, "FT", "T", "Ff", "V", "DV", "Opt", "TI", "Kids")
                    : dropdownCombo
                        ? OnlyChoiceKeys(node.Dictionary, "FT", "T", "Ff", "V", "DV", "Opt", "I", "TI", "Kids")
                        : OnlyChoiceKeys(node.Dictionary, "FT", "T", "Ff", "V", "DV", "Opt", "I", "TI", "Kids"))
            || !OnlyChoiceKeys(node.Widgets[0].Dictionary, "Type", "Subtype", "Parent", "P", "Rect", "F")
            || !OnlyChoiceKeys(pages.Pages[0].Dictionary, "Type", "Parent", "MediaBox", "Resources", "Annots")
            || !ExactChoicePage(pages.Pages[0].Dictionary)
            || !await ExactChoicePageTree(pages.Pages[0]).ConfigureAwait(false)
            || !TryGet(pages.Pages[0].Dictionary, "Resources", out var rawResources)
            || rawResources is not Dictionary resources
            || resources.Items.Count != 0
            || !TryGet(pages.Pages[0].Dictionary, "Annots", out var rawAnnotations)
            || rawAnnotations is not Array annotations
            || annotations.Items.Count != 1 || annotations.Items[0] is not Reference annotation
            || annotation != widgetReference
            || !TryGet(node.Widgets[0].Dictionary, "Parent", out var rawParent)
            || rawParent is not Reference parent
            || parent != node.Reference
            || !TryGet(node.Widgets[0].Dictionary, "P", out var rawPage)
            || rawPage is not Reference page
            || page != pages.Pages[0].Reference
            || !TryGet(node.Widgets[0].Dictionary, "Type", out var widgetTypeValue)
            || widgetTypeValue is not Name widgetType || !Matches(widgetType.Bytes, "Annot")
            || !ExactChoiceWidgetRect(node.Widgets[0].Dictionary))
            return false;

        node.RemoveSanitizationHiddenChoiceField = true;
        CaptureSanitizationHiddenChoiceField(node.Reference, widgetReference, c.Origin);
        return true;

        bool OnlyChoiceKeys(Dictionary dictionary, params string[] allowed)
        {
            for (int i = 0; i < dictionary.Items.Count; i++)
            {
                var entry = dictionary.Items.ElementAt(i);
                c.Work(1);
                for (int previous = 0; previous < i; previous++)
                {
                    c.Work(entry.Key.Length + dictionary.Items.ElementAt(previous).Key.Length);
                    if (entry.Key.AsSpan().SequenceEqual(dictionary.Items.ElementAt(previous).Key)) return false;
                }
                bool found = false;
                foreach (var key in allowed) { c.Work(entry.Key.Length + key.Length); if (Matches(entry.Key, key)) { found = true; break; } }
                if (!found) return false;
            }
            return true;
        }

        bool ExactChoicePage(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "MediaBox", out var value) || value is not Array box || box.Items.Count != 4) return false;
            return box.Items[0] is Number { Value: 0 } && box.Items[1] is Number { Value: 0 }
                && box.Items[2] is Number { Value: 200 } && box.Items[3] is Number { Value: 100 };
        }

        bool ExactChoiceWidgetRect(Dictionary dictionary)
        {
            if (!TryGet(dictionary, "Rect", out var value) || value is not Array rect || rect.Items.Count != 4) return false;
            return rect.Items[0] is Number { Value: 0 } && rect.Items[1] is Number { Value: 0 }
                && rect.Items[2] is Number { Value: 200 } && rect.Items[3] is Number { Value: 100 };
        }

        async ValueTask<bool> ExactChoicePageTree(SourceNavigationPage sourcePage)
        {
            if (!TryGet(sourcePage.Dictionary, "Parent", out var rawParent) || rawParent is not Reference
                || await c.Resolve(rawParent).ConfigureAwait(false) is not Dictionary parentDictionary
                || !OnlyChoiceKeys(parentDictionary, "Type", "Kids", "Count")
                || !TryGet(parentDictionary, "Type", out var rawType) || rawType is not Name pageTreeType
                || !Matches(pageTreeType.Bytes, "Pages")
                || !TryGet(parentDictionary, "Count", out var rawCount) || rawCount is not Number { Value: 1 }
                || !TryGet(parentDictionary, "Kids", out var rawKids) || rawKids is not Array pageKids
                || pageKids.Items.Count != 1 || pageKids.Items[0] is not Reference child
                || child != sourcePage.Reference)
                return false;
            return true;
        }
    }

    private async ValueTask RefuseOrphanWidgets(FormContext c,Dictionary catalog)
    {
        if(!sourcePageAnnotations)return;
        using var data=new SourceNavigationData(this,c.Origin);
        var pages=new SourceNavigationContext(this,data,c.Origin,c.Asynchronous);
        try { await SourceNavigationPages(pages,catalog).ConfigureAwait(false); await FormPageWidgets(c,pages).ConfigureAwait(false); if(c.Widgets.Count!=0)throw FormMalformed(c.Origin); }
        finally { pages.Clear(); }
    }
    private async ValueTask FormPageWidgets(FormContext c,SourceNavigationContext pages)
    {
        for(int p=0;p<pages.Pages.Count;p++)
        {
            var page=pages.Pages[p];
            var raw=await c.Get(page.Dictionary,"Annots").ConfigureAwait(false);
            if(raw is null)continue;
            if(raw is not Array annotations)throw FormMalformed(c.Origin);
            foreach(var value in annotations.Items)
            {
                c.Node();
                if(await c.Resolve(value).ConfigureAwait(false) is not Dictionary d)throw FormMalformed(c.Origin);
                if(await c.Get(d,"Subtype").ConfigureAwait(false) is not Name type)throw FormMalformed(c.Origin);
                if(!Matches(type.Bytes,"Widget"))continue;
                bool mergedTextPrimaryAction=sanitizationActionsSelected
                    &&TryGet(d,"FT",out var fieldType)&&fieldType is Name fieldName&&Matches(fieldName.Bytes,"Tx")
                    &&TryGet(d,"A",out var primaryAction)&&primaryAction is not Null;
                if(value is not Reference r || c.WidgetPages.ContainsKey(r))
                {if(mergedTextPrimaryAction)throw MergedWidgetFieldUnsupported(c.Origin);throw FormMalformed(c.Origin);}
                if(c.Widgets.Count>=c.Limits.MaxFormWidgets)throw budget.Limit("MaxFormWidgets",c.Origin);
                c.Reserve(384); var widget=new FormWidget(r,d,p);c.WidgetPages.Add(r,p);c.WidgetIdentities.Add(r,widget);c.Add(c.Widgets,widget);
                if(TryGet(d,"P",out var parent) && parent is not Null && (parent is not Reference pr || pr!=page.Reference))
                {if(mergedTextPrimaryAction)throw MergedWidgetFieldUnsupported(c.Origin);throw FormMalformed(c.Origin);}
            }
        }
    }
    private async ValueTask FormHierarchy(FormContext c,Array roots,Dictionary catalog,Dictionary form,
        SourceNavigationContext pages)
    {
        if (roots.Items.Count > c.Limits.MaxFormFields) throw budget.Limit("MaxFormFields", c.Origin);
        if (roots.Items.Count > c.Limits.MaxFormNodes) throw budget.Limit("MaxFormNodes", c.Origin);
        if (1 > c.Limits.MaxFormDepth) throw budget.Limit("MaxFormDepth", c.Origin);
        if (1 > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth", c.Origin);
        if (importLimits is not null && 1 > importLimits.MaxReferenceDepth) throw budget.Limit("MaxReferenceDepth", c.Origin);
        c.Reserve(256);
        var pending=new Stack<(Value Value,int? Parent,int Depth)>();
        // Multiple hidden-content roots use the bounded field-graph gate even
        // when every root is terminal. Apply its pre-enqueue budgets and keep
        // candidate field names private from the first root onward.
        bool hiddenTextChainTraversal = sanitizationHiddenContentSelected && roots.Items.Count > 1;
        for(int i=roots.Items.Count-1;i>=0;i--)
        {
            if (c.Nodes.Count + pending.Count >= c.Limits.MaxFormFields) throw budget.Limit("MaxFormFields", c.Origin);
            c.Node(); c.Reserve(64); pending.Push((roots.Items[i],null,1));
        }
        while(pending.Count!=0)
        {
            c.Work(); var item=pending.Pop();
            if(item.Depth>c.Limits.MaxFormDepth)throw budget.Limit("MaxFormDepth",c.Origin);
            if(item.Depth>budget.Limits.MaxReferenceTraversalDepth)throw budget.Limit("MaxReferenceTraversalDepth",c.Origin);
            if(importLimits is not null && item.Depth>importLimits.MaxReferenceDepth)throw budget.Limit("MaxReferenceDepth",c.Origin);
            if(c.Nodes.Count>=c.Limits.MaxFormFields)throw budget.Limit("MaxFormFields",c.Origin);
            c.Reserve(384);
            if(item.Value is not Reference r)
            {
                if(sanitizationActionsSelected&&item.Value is Dictionary direct
                    &&TryGet(direct,"Subtype",out var subtype)&&subtype is Name directSubtype&&Matches(directSubtype.Bytes,"Widget")
                    &&TryGet(direct,"FT",out var directType)&&directType is Name directFieldType&&Matches(directFieldType.Bytes,"Tx")
                    &&TryGet(direct,"A",out var directAction)&&directAction is not Null)
                    throw MergedWidgetFieldUnsupported(c.Origin);
                throw FormMalformed(c.Origin);
            }
            if(!c.Seen.Add(r))
            {foreach(var previous in c.Nodes){c.Work(1);if(previous.Reference==r&&previous.RemoveMergedPrimaryAction)throw MergedWidgetFieldUnsupported(c.Origin);}throw FormMalformed(c.Origin);}
            if(await c.Resolve(r).ConfigureAwait(false) is not Dictionary d)throw FormMalformed(c.Origin);
            c.Node(); c.Reserve(640);
            await AdmitSourceStructureObjectParent(d,r,c.Asynchronous).ConfigureAwait(false);
            var n=new FormNode(r,d,item.Parent,item.Depth); int at=c.Nodes.Count; c.Add(c.Nodes,n);
            n.Index=at;
            await c.Closed(d,"FT","Parent","Kids","T","TU","TM","Ff","V","DV","DA","Q","MaxLen","Opt","TI","I","RV","DS",
                "Type","Subtype","Rect","Contents","P","NM","M","F","AP","AS","Border","C","H","BS","MK","OC","A","AA","StructParent","AF","AFRelationship","Lock","SV").ConfigureAwait(false);
            bool hasAdditionalActions=TryGet(d,"AA",out var additionalActions)&&additionalActions is not Null;
            bool imageRemovalCheckbox=await IsImageRemovalCheckboxField(c,d).ConfigureAwait(false);
            PdfException ActionUnsupported()=>imageRemovalCheckbox&&redactionOperation is IPdfImageRedactionOperation operation
                ?redactionOperation!.Unsupported("I64-image-widget-closure"):FormUnsupported(c.Origin);
            if(hasAdditionalActions&&(!sanitizationActionsSelected||imageRemovalCheckbox))throw ActionUnsupported();
            bool hasPrimaryAction=TryGet(d,"A",out var primaryAction)&&primaryAction is not Null;
            if(hasPrimaryAction&&(!sanitizationActionsSelected||imageRemovalCheckbox))throw ActionUnsupported();
            foreach (string key in new[]{"Lock","SV"})
                if (await c.Get(d,key).ConfigureAwait(false) is not null) throw FormUnsupported(c.Origin);
            if(item.Parent is { } pi)c.Add(c.Nodes[pi].Children,at);
            if (sanitizationHiddenContentSelected && item.Parent is null
                && TryGet(d, "FT", out var rawTraversalFieldType) && rawTraversalFieldType is Name traversalFieldType
                && Matches(traversalFieldType.Bytes, "Tx")
                && TryGet(d, "Kids", out var rawTraversalKids)
                && rawTraversalKids is Array { Items.Count: > 0 })
                hiddenTextChainTraversal = true;
            bool hasParent=TryGet(d,"Parent",out var parent) && parent is not Null;
            if(item.Parent is { } parentIndex ? !hasParent || parent is not Reference actual || actual!=c.Nodes[parentIndex].Reference : hasParent)throw FormMalformed(c.Origin);
            bool zeroFlags = !TryGet(d,"Ff",out var rawRootFlags) || rawRootFlags is Number { Integer: 0 };
            bool textRoot = TryGet(d,"FT",out var rawRootType) && rawRootType is Name rootType
                && Matches(rootType.Bytes,"Tx") && TryGet(d,"V",out var rawRootTextValue) && rawRootTextValue is Text;
            bool buttonRoot = TryGet(d,"FT",out var rawButtonType) && rawButtonType is Name buttonType
                && Matches(buttonType.Bytes,"Btn") && TryGet(d,"V",out var rawButtonValue)
                && rawButtonValue is Name buttonValue && (Matches(buttonValue.Bytes,"Off") || Matches(buttonValue.Bytes,"Yes"));
            bool choiceRoot = TryGet(d,"FT",out var rawChoiceType) && rawChoiceType is Name choiceType
                && Matches(choiceType.Bytes,"Ch") && TryGet(d,"V",out var rawChoiceValue)
                && rawChoiceValue is Text or Array;
            bool hierarchyRootName = sanitizationHiddenContentSelected && item.Parent is null
                && TryGet(d,"FT",out var rawHierarchyType) && rawHierarchyType is Name hierarchyType
                && Matches(hierarchyType.Bytes,"Tx") && TryGet(d,"T",out var rawHierarchyName) && rawHierarchyName is Text
                && TryGet(d,"Kids",out var rawHierarchyKids)
                && rawHierarchyKids is Array { Items.Count: > 0 } && zeroFlags;
            bool hiddenTextChainRootCandidate = sanitizationHiddenContentSelected && item.Parent is null
                && TryGet(d, "FT", out var rawChainRootType) && rawChainRootType is Name chainRootType
                && Matches(chainRootType.Bytes, "Tx")
                && TryGet(d, "Kids", out var rawChainRootKids)
                && rawChainRootKids is Array { Items.Count: > 0 };
            bool hierarchyChildOwner = false;
            if (sanitizationHiddenContentSelected && item.Parent == 0 && c.Nodes.Count > 0
                && TryGet(c.Nodes[0].Dictionary,"FT",out var rawParentType)
                && rawParentType is Name parentType && Matches(parentType.Bytes,"Tx")
                && TryGet(c.Nodes[0].Dictionary,"Kids",out var rawParentKids)
                && rawParentKids is Array parentKids
                && TryGet(d,"Parent",out var rawDirectParent) && rawDirectParent is Reference directParent
                && directParent == c.Nodes[0].Reference)
            {
                foreach (var parentKid in parentKids.Items)
                {
                    c.Work();
                    if (parentKid is Reference childReference && childReference == r)
                    {
                        hierarchyChildOwner = true;
                        break;
                    }
                }
            }
            bool hierarchyChildName = sanitizationHiddenContentSelected && hierarchyChildOwner
                && TryGet(d,"T",out var rawDirectName) && rawDirectName is Text
                && zeroFlags;
            bool deferPrivateHiddenRootName = sanitizationHiddenContentSelected
                && (item.Parent is null && ((textRoot || buttonRoot || choiceRoot) || hierarchyRootName || hiddenTextChainRootCandidate)
                    || hierarchyChildName)
                && TryGet(d,"T",out var rawRootName) && rawRootName is Text
                && (zeroFlags || hierarchyChildName || hiddenTextChainRootCandidate || choiceRoot);
            bool hiddenTextHierarchyCandidate = sanitizationHiddenContentSelected && hiddenTextChainTraversal;
            if (hiddenTextHierarchyCandidate && TryGet(d, "T", out var rawPrivateName) && rawPrivateName is Text)
                deferPrivateHiddenRootName = true;
            if(!deferPrivateHiddenRootName && await c.Get(d,"T").ConfigureAwait(false) is { } t)
            {
                n.Partial=await FormText(c,t).ConfigureAwait(false); FormPartial(c,n.Partial);
                if(item.Parent is { } s)foreach(int sibling in c.Nodes[s].Children)
                {c.Work();if(sibling!=at && c.Nodes[sibling].Partial is { } name && string.Equals(name,n.Partial,StringComparison.Ordinal))throw FormMalformed(c.Origin);}
                else for(int i=0;i<at;i++){c.Work();if(c.Nodes[i].Parent is null && string.Equals(c.Nodes[i].Partial,n.Partial,StringComparison.Ordinal))throw FormMalformed(c.Origin);}
            }
            string prefix=item.Parent is { } parentAt?c.Nodes[parentAt].Full:"";
            c.Text(checked(2L*(prefix.Length+(n.Partial?.Length??0)+1)));c.Reserve(128L+2L*(prefix.Length+(n.Partial?.Length??0)+1));
            n.Full=n.Partial is null?prefix:prefix.Length==0?n.Partial:prefix+"."+n.Partial;
            if(await c.Get(d,"Subtype").ConfigureAwait(false) is { } subtypeValue)
            {
                if(subtypeValue is not Name subtype)throw FormMalformed(c.Origin);
                if(!Matches(subtype.Bytes,"Widget"))throw FormUnsupported(c.Origin);
                if(hasAdditionalActions)throw MergedWidgetFieldUnsupported(c.Origin);
                if(hasPrimaryAction)
                {
                    if(!sanitizationActionsSelected||imageRemovalCheckbox||item.Parent is not null
                        ||!TryGet(d,"FT",out var fieldType)||fieldType is not Name fieldName||!Matches(fieldName.Bytes,"Tx")
                        ||!c.WidgetIdentities.ContainsKey(r)
                        ||TryGet(d,"Kids",out _)||sourceStructure is { } structure&&structure.ObjectIndex.ContainsKey(r))
                        throw MergedWidgetFieldUnsupported(c.Origin);
                    n.RemoveMergedPrimaryAction=true;
                }
                await Own(r,d,true).ConfigureAwait(false); n.Terminal=true; if(await c.Get(d,"Kids").ConfigureAwait(false) is not null)throw FormMalformed(c.Origin); continue;
            }
            if(hasPrimaryAction)CaptureSanitizationFieldPrimaryActionOwner(c.Origin);
            if(hasAdditionalActions)CaptureSanitizationFieldAdditionalActionOwner(c.Origin);
            if(await c.Get(d,"Kids").ConfigureAwait(false) is not { } kidsValue)
            {
                n.Terminal=true;
                continue;
            }
            if(kidsValue is not Array kids)throw FormMalformed(c.Origin);
            bool? widgetKids=null;
            for(int i=kids.Items.Count-1;i>=0;i--)
            {
                int childDepth = item.Depth + 1;
                bool reservedChainChild = false;
                if (hiddenTextChainTraversal)
                {
                    if (childDepth > c.Limits.MaxFormDepth) throw budget.Limit("MaxFormDepth", c.Origin);
                    if (childDepth > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth", c.Origin);
                    if (importLimits is not null && childDepth > importLimits.MaxReferenceDepth) throw budget.Limit("MaxReferenceDepth", c.Origin);
                    if (c.Nodes.Count + pending.Count >= c.Limits.MaxFormFields) throw budget.Limit("MaxFormFields", c.Origin);
                    c.Reserve(64);
                    reservedChainChild = true;
                }
                c.Node(); if(kids.Items[i] is not Reference kr || await c.Resolve(kr).ConfigureAwait(false) is not Dictionary kd)throw FormMalformed(c.Origin);
                bool fieldRole=false;
                foreach(string key in new[]{"FT","T","TU","TM","Ff","V","DV","Kids","DA","Q","MaxLen","Opt","TI","I","RV","DS"})
                {c.Work();if(TryGet(kd,key,out var property)&&property is not Null){fieldRole=true;break;}}
                bool widget=await c.Get(kd,"Subtype").ConfigureAwait(false) is Name st && Matches(st.Bytes,"Widget") && !fieldRole;
                if(widgetKids.HasValue && widgetKids.Value!=widget)throw FormMalformed(c.Origin);widgetKids=widget;
                if(widget)
                {
                    if (reservedChainChild) c.Release(64);
                    await Own(kr,kd,false).ConfigureAwait(false);
                }
                else
                {
                    if (!reservedChainChild)
                    {
                        if (childDepth > c.Limits.MaxFormDepth) throw budget.Limit("MaxFormDepth", c.Origin);
                        if (childDepth > budget.Limits.MaxReferenceTraversalDepth) throw budget.Limit("MaxReferenceTraversalDepth", c.Origin);
                        if (importLimits is not null && childDepth > importLimits.MaxReferenceDepth) throw budget.Limit("MaxReferenceDepth", c.Origin);
                        if (c.Nodes.Count + pending.Count >= c.Limits.MaxFormFields) throw budget.Limit("MaxFormFields", c.Origin);
                        c.Reserve(64);
                    }
                    pending.Push((kr,at,childDepth));
                }
            }
            n.Widgets.Reverse();n.Terminal=widgetKids!=false;
            bool hasNonterminalAf = TryGet(d, "AF", out var nonterminalAf) && nonterminalAf is not Null;
            bool nonterminalAfRelationship = TryGet(d, "AFRelationship", out var rawNonterminalAfRelationship)
                && rawNonterminalAfRelationship is not Null;
            bool sanitizerTextAf = hasNonterminalAf && sanitizationAttachmentsSelected
                && await FormEffective(c, n, form, "FT").ConfigureAwait(false) is Name nonterminalFieldType
                && Matches(nonterminalFieldType.Bytes, "Tx");
            bool sanitizerButtonAf = hasNonterminalAf && sanitizationAttachmentsSelected
                && await FormEffective(c, n, form, "FT").ConfigureAwait(false) is Name nonterminalButtonType
                && Matches(nonterminalButtonType.Bytes, "Btn");
            if (!n.Terminal && ((hasNonterminalAf && !sanitizerTextAf && !sanitizerButtonAf) || nonterminalAfRelationship))
                throw new PdfException("UnsupportedFeature", budget.OperationName, featureId: "PDF-023", sourceOffset: c.Origin);

            async ValueTask Own(Reference wr,Dictionary wd,bool merged)
            {
                c.Work(); if(!c.WidgetIdentities.TryGetValue(wr,out var w)||w.Owned)throw FormMalformed(c.Origin);
                if(!merged && (!TryGet(wd,"Parent",out var wp) || wp is not Reference wpr || wpr!=r))throw FormMalformed(c.Origin);
                w.Owned=true;c.Add(n.Widgets,w);
                await ValueTask.CompletedTask;
            }
        }
        if (sanitizationHiddenContentSelected)
        {
            bool admitted = pages.Pages.Count == 1 && (roots.Items.Count > 1
                ? await AdmitHiddenWidgetedTextFieldRootsRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                    || await AdmitHiddenWidgetedChoiceFieldRootsRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                    || await AdmitHiddenMixedWidgetedButtonFieldRootsRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                    || await AdmitHiddenWidgetedButtonFieldRootsRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                    || await AdmitHiddenMixedUnwidgetedFormRootsRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                    || await AdmitHiddenUnwidgetedButtonFieldRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                    || await AdmitHiddenUnwidgetedChoiceFieldRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                    || await AdmitHiddenUnwidgetedTextFieldChainRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                    || await AdmitHiddenMixedWidgetedTextFieldRootsRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                : c.Nodes.Count == 1 && c.Nodes[0].Terminal
                    && (await AdmitHiddenTextFieldRemoval(c, form, roots, pages).ConfigureAwait(false)
                        || await AdmitHiddenButtonFieldRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                        || await AdmitHiddenUnwidgetedTextFieldRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                        || await AdmitHiddenUnwidgetedButtonFieldRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                        || await AdmitHiddenUnwidgetedChoiceFieldRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                        || await AdmitHiddenChoiceFieldRemoval(c, form, roots, pages).ConfigureAwait(false)));
            if (!admitted && pages.Pages.Count > 1 && roots.Items.Count > 1 && c.Nodes.Count > 0 && c.Widgets.Count > 0)
                admitted = await AdmitHiddenWidgetedTextFieldRootsRemoval(c, catalog, form, roots, pages).ConfigureAwait(false)
                    || await AdmitHiddenMixedWidgetedTextFieldRootsRemoval(c, catalog, form, roots, pages).ConfigureAwait(false);
            if (!admitted && pages.Pages.Count > 1 && roots.Items.Count == 1 && c.Nodes.Count == 1 && c.Nodes[0].Terminal)
                admitted = await AdmitHiddenTextFieldRemoval(c, form, roots, pages).ConfigureAwait(false);
            if (!admitted && roots.Items.Count == 1 && c.Nodes.Count == 2)
                admitted = await AdmitHiddenWidgetedTextHierarchyRemoval(c, catalog, form, roots, pages).ConfigureAwait(false);
            if (!admitted && roots.Items.Count == 1 && c.Nodes.Count > 1 && c.Widgets.Count > 0)
                admitted = await AdmitHiddenMixedWidgetedTextFieldRootsRemoval(c, catalog, form, roots, pages).ConfigureAwait(false);
            if (!admitted && roots.Items.Count == 1 && c.Nodes.Count == 2)
                admitted = await AdmitHiddenWidgetedButtonHierarchyRemoval(c, catalog, form, roots, pages).ConfigureAwait(false);
            if (!admitted && roots.Items.Count == 1 && c.Nodes.Count == 3)
                admitted = await AdmitHiddenWidgetedTextThreeLevelHierarchyRemoval(c, catalog, form, roots, pages).ConfigureAwait(false);
            if (!admitted)
                throw new PdfException("UnsupportedFeature", budget.OperationName,
                    featureId: "PDF-054", sourceOffset: c.Origin);
        }
    }

    private async ValueTask<Value?> FormEffective(FormContext c,FormNode n,Dictionary form,string key,bool documentDefault=false)
    {
        for(FormNode? current=n;current is not null;current=current.Parent is { } p?c.Nodes[p]:null)
        {
            c.Node();
            if((key is "V" or "DV" or "RV") && TryGet(current.Dictionary,key,out var raw) && raw is Reference reference)
            {
                var header=c.Asynchronous?await ReadImportObjectAsync(reference).ConfigureAwait(false):ReadImportObject(reference);
                if(header.Stream)return reference;
            }
            if(await c.Get(current.Dictionary,key).ConfigureAwait(false) is { } v)return v;
        }
        return documentDefault?await c.Get(form,key).ConfigureAwait(false):null;
    }
    private async ValueTask<uint> FormUnsigned(FormContext c,Dictionary d,string key,uint fallback)
    { var v=await c.Get(d,key).ConfigureAwait(false);return v is null?fallback:v is Number {Integer:>=0 and <=uint.MaxValue} n?(uint)n.Integer!.Value:throw FormMalformed(c.Origin); }
    private void FormPartial(FormContext c,string name)
    { if(name.Length==0)throw FormMalformed(c.Origin);foreach(char ch in name){c.Work();if(ch=='.'||char.IsControl(ch))throw FormMalformed(c.Origin);} }
}
