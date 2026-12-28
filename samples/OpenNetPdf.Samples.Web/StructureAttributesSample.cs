namespace OpenNetPdf.Samples.Web;

internal static partial class StructureAttributesSample
{
    internal static readonly string[] Recipes = ["all-values", "line-height-number", "line-height-auto", "edge-unresolved", "attributes-empty", "classes-empty", "list-unknown", "partial-headers", "repeated-classes", "stale-missing", "headers-empty", "revision-edit", "future-revision", "thickness-none", "thickness-hidden-class", "thickness-mixed", "thickness-cell"];
    internal static readonly string[] Controls = ["attribute-owner", "attribute-stream", "unknown-property", "bad-revision", "missing-class", "bad-color", "bad-null-padding", "precedence", "class-collision", "headers-missing", "headers-role", "nodes-cap", "text-cap", "user-properties", "revision-freshness"];
    internal sealed record Result(byte[] Pdf, object Description);

    private static PdfDocumentBuilder Builder(string? cap = null) => PdfDocumentBuilder.Create(new PdfBuildOptions {
        MaxPages = 8, MaxIndirectObjects = 8192, MaxStructureElements = 256,
        MaxStructureNodes = cap == "nodes-cap" ? 16 : 65536, MaxStructureDepth = 32,
        MaxStructureContentItems = 1024, MaxStructureTextBytes = cap == "text-cap" ? 32 : 262144,
        MaxStructureParentTreeEntries = 2048, MaxContentCommandsPerPage = 8192, MaxContentBytesPerStream = 1048576,
        MaxAccountedStorageBytes = 134217728, MaxWorkPerOperation = 200000000,
        MaxLifetimeWork = 1600000000, Deadline = TimeSpan.FromSeconds(60)
    });
    private static PdfOpenOptions OpenOptions() => new() {
        LeaveOpen = true, MaxInputBytes = ContentInventorySample.OutputLimit, MaxPages = 8, MaxIndirectObjects = 8192,
        MaxStructureElements = 256, MaxStructureNodes = 65536, MaxStructureDepth = 32,
        MaxStructureContentItems = 1024, MaxStructureTextBytes = 262144, MaxStructureParentTreeEntries = 2048,
        MaxCollectionEntries = 16384, MaxTokenBytes = 16384, MaxDirectNesting = 32, MaxReferenceTraversalDepth = 64,
        MaxContentOperatorsPerPage = 8192, MaxContentBytesPerStream = 1048576,
        MaxAccountedStorageBytes = 134217728, MaxWorkPerOperation = 200000000,
        MaxLifetimeWork = 1600000000, Deadline = TimeSpan.FromSeconds(60)
    };
    private static Task<PdfDocument> Open(Stream input, bool asynchronous, CancellationToken token) => asynchronous
        ? PdfDocument.OpenAsync(input, OpenOptions(), token) : Task.FromResult(PdfDocument.Open(input, OpenOptions(), token));
    private static Task Import(PdfDocumentBuilder builder, PdfDocument source, int[] selection, bool asynchronous, CancellationToken token)
    {
        var options = new PdfImportOptions {
            Structure = PdfStructureImportMode.ProjectSelectedPages, MaxPagesPerImport = 8,
            MaxCopiedBytes = 8388608, MaxClosureObjects = 4096, MaxReferenceDepth = 64, Deadline = TimeSpan.FromSeconds(60)
        };
        if (asynchronous) return builder.ImportPagesAsync(source, selection, options, token);
        builder.ImportPages(source, selection, options, token); return Task.CompletedTask;
    }

    private static object Attribute(PdfStructureAttributeObjectInfo attribute) => attribute switch {
        PdfStructureLayoutAttributesInfo layout => layout,
        PdfStructureListAttributesInfo list => list,
        PdfStructureTableAttributesInfo table => table,
        _ => throw new InvalidOperationException("Unknown standard attribute variant.")
    };
    private static object? Project(PdfStructure? structure) => structure is null ? null : new {
        structure.DocumentLanguage, structure.MarkInfo, structure.RoleMap,
        classMap = structure.ClassMap?.Select(definition => new {
            definition.ClassName, definition.IsArray, objects = definition.AttributeObjects.Select(Attribute).ToArray()
        }).ToArray(), roots = structure.RootElements.Select(Element).ToArray()
    };
    private static object Element(PdfStructureElementInfo element) => new {
        element.Index, element.Role, element.ResolvedStandardRole, storedPage = element.PageIndex,
        element.Title, element.Language, element.AlternateDescription, element.ActualText, element.ExpandedText,
        idBytes = element.ElementId?.ToArray(), element.Revision, element.EffectiveRevision,
        attributes = element.Attributes is { } direct ? new {
            direct.IsArray, entries = direct.Entries.Select(binding => new {
                binding.Revision, binding.EffectiveRevision, value = Attribute(binding.AttributeObject)
            }).ToArray()
        } : null,
        classes = element.AttributeClasses is { } classes ? new {
            classes.IsArray, entries = classes.Entries.Select(binding => new { binding.ClassName, binding.Revision, binding.EffectiveRevision }).ToArray()
        } : null,
        element.EffectiveLayout, element.EffectiveList, element.EffectiveTable, element.HeaderElementIndices,
        resolutions = element.AttributeResolutions.Select(value => new {
            property = value.Property.ToString(), owner = value.Owner.ToString(), value.Applicable,
            origins = value.Origins.Select(origin => new {
                kind = origin.Kind.ToString(), origin.ElementIndex, origin.AttributeObjectIndex, origin.ClassName, origin.RevisionIsCurrent
            }).ToArray()
        }).ToArray(), children = element.Children.Select(Item).ToArray()
    };
    private static object Item(PdfStructureItem item) => item switch {
        PdfStructureElementInfo element => Element(element),
        PdfStructureMarkedContentInfo content => new {
            kind = "MCID", content.PageIndex, content.MarkedContentId, scope = content.Scope.ToString(), content.StreamIndex,
            content.AnnotationIndex, appearanceKind = content.AppearanceKind?.ToString(), stateNameBytes = content.AppearanceStateName?.ToArray()
        },
        PdfStructureObjectReferenceInfo reference => new { kind = "OBJR", reference.PageIndex, reference.AnnotationIndex, reference.ObjectIndex },
        _ => throw new InvalidOperationException("Unknown structure snapshot item.")
    };
    private static async Task<object?> Read(PdfDocument source, bool asynchronous, CancellationToken token) =>
        Project(asynchronous ? await source.GetStructureAsync(token).ConfigureAwait(false) : source.GetStructure(token));
    private static async Task<object?> Reopen(Stream input, bool asynchronous, CancellationToken token)
    {
        input.Position = 0; var source = await Open(input, asynchronous, token).ConfigureAwait(false);
        try { return await Read(source, asynchronous, token).ConfigureAwait(false); }
        finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
    }

    internal static async Task<Result> Run(string recipe, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Recipes, recipe) < 0) throw new ArgumentOutOfRangeException(nameof(recipe));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(240)); token = deadline.Token;
        using var output = ContentInventorySample.Slab(); using var second = ContentInventorySample.Slab();
        object? original, before, after, retainedSnapshotAfterMutation;
        using (var builder = Builder()) {
            using var input = new MemoryStream(Native(recipe == "repeated-classes" ? "no-headers" : recipe), false);
            var source = await Open(input, asynchronous, token).ConfigureAwait(false);
            try {
                original = await Read(source, asynchronous, token).ConfigureAwait(false);
                int[] selection = recipe == "repeated-classes" ? [1, 1] : recipe is "partial-headers" or "stale-missing"
                    or "thickness-none" or "thickness-hidden-class" or "thickness-mixed" or "thickness-cell" ? [1] : [0, 1, 2];
                await Import(builder, source, selection, asynchronous, token).ConfigureAwait(false);
            }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
            input.Dispose(); var old = builder.GetStructure(token); before = Project(old);
            if (recipe == "revision-edit") builder.RemovePage(0, PdfStructurePageRemovalMode.ProjectRemainingPages, cancellationToken: token);
            after = Project(builder.GetStructure(token)); retainedSnapshotAfterMutation = Project(old);
            await ContentInventorySample.Save(builder, output, asynchronous, token).ConfigureAwait(false);
            await ContentInventorySample.Save(builder, second, asynchronous, token).ConfigureAwait(false);
        }
        var reopened = await Reopen(output, asynchronous, token).ConfigureAwait(false);
        var secondReopened = await Reopen(second, asynchronous, token).ConfigureAwait(false);
        return new(output.ToArray(), new {
            status = "Implemented — verification deferred", recipe, asynchronous, original, before, after,
            retainedSnapshotAfterMutation, reopened, secondReopened, secondSaveBytes = second.Length,
            qualification = "Fixed original metadata sources; detached observations without assertions. ClassMap/A/C/R and stored versus computed values remain distinct. Header closure can retain descriptions and exact IDs from excluded pages; no confidential extraction, layout truth, accessibility remediation or PDF/UA claim."
        });
    }

    internal static async Task<object> Control(string control, bool asynchronous, CancellationToken token)
    {
        if (Array.IndexOf(Controls, control) < 0) throw new ArgumentOutOfRangeException(nameof(control));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token); deadline.CancelAfter(TimeSpan.FromSeconds(240)); token = deadline.Token;
        using var builder = Builder(control); object? diagnostic = null;
        if (control == "revision-freshness") return await RevisionControl(builder, asynchronous, token).ConfigureAwait(false);
        bool importing = control is "class-collision" or "nodes-cap" or "text-cap";
        if (control == "class-collision") {
            using var baselineInput = new MemoryStream(Native("no-headers"), false);
            var baseline = await Open(baselineInput, asynchronous, token).ConfigureAwait(false);
            try { await Import(builder, baseline, [1], asynchronous, token).ConfigureAwait(false); }
            finally { await ContentInventorySample.Close(baseline, asynchronous).ConfigureAwait(false); }
        }
        var old = builder.GetStructure(token); var before = Project(old);
        using var input = new MemoryStream(Native(importing && control != "class-collision" ? "all-values" : control), false);
        PdfDocument? source = importing ? await Open(input, asynchronous, token).ConfigureAwait(false) : null;
        string operation = importing ? asynchronous ? "ImportPagesAsync" : "ImportPages" : asynchronous ? "OpenAsync" : "Open";
        string? limit = control switch { "nodes-cap" => "MaxStructureNodes", "text-cap" => "MaxStructureTextBytes", _ => null };
        string? boundary = control switch {
            "attribute-owner" or "user-properties" => "I46-structure-attribute-owner", "attribute-stream" => "I46-structure-attribute-stream",
            "unknown-property" => "I46-structure-attribute-property", "precedence" => "I46-structure-attribute-precedence",
            "class-collision" => "I46-structure-class-map-merge", _ => null
        };
        string code = limit is not null ? "ResourceLimitExceeded" : boundary is not null ? "UnsupportedFeature" : "MalformedInput";
        try {
            try {
                if (importing) await Import(builder, source!, [1], asynchronous, token).ConfigureAwait(false);
                else source = await Open(input, asynchronous, token).ConfigureAwait(false);
            }
            catch (PdfException error) when (error.Operation == operation && error.Code == code
                && error.FeatureId == (limit is null ? "PDF-055" : "PDF-080") && error.LimitName == limit
                && (boundary is null || error.Data["PdfLibrary.UnsupportedBoundary"] as string == boundary)) {
                diagnostic = new { error.Code, error.Operation, error.FeatureId, error.LimitName, boundary };
            }
        }
        finally { if (source is not null) await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        if (diagnostic is null) throw new InvalidOperationException("The attribute control unexpectedly succeeded.");
        return new {
            status = "Implemented — verification deferred", control, asynchronous, diagnostic, before,
            after = Project(builder.GetStructure(token)), retainedSnapshotAfterFailure = Project(old),
            qualification = "Valid setup is outside narrow catches. No handler, build, test or output verification has run."
        };
    }
    private static async Task<object> RevisionControl(PdfDocumentBuilder builder, bool asynchronous, CancellationToken token)
    {
        using (var input = new MemoryStream(Native("revision-freshness"), false)) {
            var source = await Open(input, asynchronous, token).ConfigureAwait(false);
            try { await Import(builder, source, [0, 1, 2], asynchronous, token).ConfigureAwait(false); }
            finally { await ContentInventorySample.Close(source, asynchronous).ConfigureAwait(false); }
        }
        var old = builder.GetStructure(token); var before = Project(old); object? diagnostic = null;
        const string boundary = "I46-structure-attribute-revision";
        try { builder.RemovePage(1, PdfStructurePageRemovalMode.ProjectRemainingPages, cancellationToken: token); }
        catch (PdfException error) when (error.Operation == "RemovePage" && error.Code == "UnsupportedFeature"
            && error.FeatureId == "PDF-055" && error.LimitName is null
            && error.Data["PdfLibrary.UnsupportedBoundary"] as string == boundary) {
            diagnostic = new { error.Code, error.Operation, error.FeatureId, error.LimitName, boundary };
        }
        if (diagnostic is null) throw new InvalidOperationException("The revision freshness control unexpectedly succeeded.");
        return new {
            status = "Implemented — verification deferred", control = "revision-freshness", asynchronous,
            diagnostic, before, after = Project(builder.GetStructure(token)), retainedSnapshotAfterFailure = Project(old),
            qualification = "Valid R1 with attachment revision2 is acquired and imported before the catch. Removing its painted page would advance R to2 and falsely make old metadata current. No handler or verification has run."
        };
    }
}
