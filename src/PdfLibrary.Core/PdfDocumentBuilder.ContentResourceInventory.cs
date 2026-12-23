namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private RemovedBatchPlan StageContentResourceInventory(ContentInventoryContext context, CopiedPdfBatch batch,
        CopiedPdfObject[] objects, CopiedPdfValue replacementResources)
    {
        int scopeCount = 0;
        for (int i = 0; i < pageCount; i++)
        { context.Work(); if (pages[i].Copied is { } source && ReferenceEquals(source.Batch, batch)) scopeCount++; }
        long visitedCount = checked(objects.Length + (long)scopeCount);
        if (visitedCount > Array.MaxLength) throw ContentLimit("MaxAccountedStorageBytes", context.Operation.Name);
        long scratch = checked(256L + ImportArrayStorage(scopeCount, IntPtr.Size)
            + ImportArrayStorage((int)visitedCount, IntPtr.Size) + 128L * scopeCount + ImportArrayStorage(pageCount, IntPtr.Size));
        context.Storage(scratch);
        CopiedPdfValue[]? scopes = null;
        CopiedPdfObject[]? visited = null;
        Page[]? actualPages = null;
        try
        {
            scopes = new CopiedPdfValue[scopeCount];
            visited = new CopiedPdfObject[(int)visitedCount];
            actualPages = new Page[pageCount];
            for (int i = 0; i < objects.Length; i++) { context.Work(); visited[i] = objects[i]; }
            int at = 0;
            for (int i = 0; i < pageCount; i++)
            {
                context.Work(); var page = pages[i];
                actualPages[i] = page;
                if (page.Copied is not { } source || !ReferenceEquals(source.Batch, batch)) continue;
                var scope = ReferenceEquals(page, context.Page) ? replacementResources : source.Resources;
                scopes[at] = scope;
                // Direct root resources are definitions too; Form resources are
                // already found inside their independently owned stream objects.
                visited[objects.Length + at] = new(-1, CopiedPdfStreamKind.None) { Value = scope };
                at++;
            }
            context.Storage(128);
            var plan = new RemovedBatchPlan(batch) { Objects = visited };
            StageRemovedTransparency(plan, actualPages, context.Work, context.Operation.Reserve, context.Operation.Release);
            plan.PatternCounts = CountCopiedPatterns(objects, scopes, context.Work, context.Operation.Reserve,
                context.Operation.Release, false, context.Operation.Name);
            plan.ColorCounts = CountCopiedColors(objects, scopes, context.Work, context.Operation.Reserve,
                context.Operation.Release, false, context.Operation.Name, batch.ColorDeviceMask, batch.OutputIntentSnapshotBytes);
            RequireCapacity(options.MaxTransparencyStates, checked((long)transparencyStateCount + copiedTransparencyStates
                - batch.TransparencyStates + plan.TransparencyStates), "MaxTransparencyStates", context.Operation.Name);
            RequireCapacity(options.MaxTransparencyGroups, checked((long)transparencyGroupCount + copiedTransparencyGroups
                - batch.TransparencyGroups + plan.TransparencyGroups), "MaxTransparencyGroups", context.Operation.Name);
            RequireCapacity(options.MaxSoftMasks, checked((long)softMaskCount + copiedSoftMasks - batch.SoftMasks + plan.SoftMasks),
                "MaxSoftMasks", context.Operation.Name);
            RequireCapacity(options.MaxPatterns, checked((long)patternCount + copiedPatternCount - batch.Patterns + plan.PatternCounts.Patterns),
                "MaxPatterns", context.Operation.Name);
            RequireCapacity(options.MaxShadings, checked((long)patternShadingCount + copiedShadingCount - batch.Shadings + plan.PatternCounts.Shadings),
                "MaxShadings", context.Operation.Name);
            RequireCapacity(options.MaxFunctions, checked((long)patternFunctionCount + copiedFunctionCount - batch.Functions + plan.PatternCounts.Functions),
                "MaxFunctions", context.Operation.Name);
            RequireCapacity(options.MaxPatternDataBytes, checked(patternDataBytes + copiedPatternDataBytes - batch.PatternDataBytes + plan.PatternCounts.Data),
                "MaxPatternDataBytes", context.Operation.Name);
            RequireCapacity(options.MaxIccProfiles, checked((long)iccProfileCount + copiedIccProfileCount - batch.IccProfiles + plan.ColorCounts.Profiles),
                "MaxIccProfiles", context.Operation.Name);
            int devices = System.Numerics.BitOperations.PopCount((uint)(colorDeviceMask | copiedColorDeviceMask | plan.ColorCounts.Devices));
            RequireCapacity(options.MaxColorSpaces, checked((long)nonDeviceColorSpaceCount + copiedColorSpaceCount - batch.ColorSpaces
                + plan.ColorCounts.Spaces + devices), "MaxColorSpaces", context.Operation.Name);
            RequireCapacity(options.MaxColorDataBytes, checked(colorDataBytes + copiedColorDataBytes - batch.ColorDataBytes + plan.ColorCounts.Data),
                "MaxColorDataBytes", context.Operation.Name);
            plan.Objects = [];
            return plan;
        }
        finally { scopes = null; visited = null; actualPages = null; context.Storage(-scratch); }
    }

    private void PublishContentResourceInventory(RemovedBatchPlan plan)
    {
        var batch = plan.Batch;
        copiedTransparencyStates += plan.TransparencyStates - batch.TransparencyStates;
        copiedTransparencyGroups += plan.TransparencyGroups - batch.TransparencyGroups;
        copiedSoftMasks += plan.SoftMasks - batch.SoftMasks;
        copiedPatternCount += plan.PatternCounts.Patterns - batch.Patterns;
        copiedShadingCount += plan.PatternCounts.Shadings - batch.Shadings;
        copiedFunctionCount += plan.PatternCounts.Functions - batch.Functions;
        copiedPatternDataBytes += plan.PatternCounts.Data - batch.PatternDataBytes;
        copiedColorSpaceCount += plan.ColorCounts.Spaces - batch.ColorSpaces;
        copiedIccProfileCount += plan.ColorCounts.Profiles - batch.IccProfiles;
        copiedColorDataBytes += plan.ColorCounts.Data - batch.ColorDataBytes;
        copiedColorDeviceMask |= plan.ColorCounts.Devices;
        batch.TransparencyStates = plan.TransparencyStates; batch.TransparencyGroups = plan.TransparencyGroups; batch.SoftMasks = plan.SoftMasks;
        batch.Patterns = plan.PatternCounts.Patterns; batch.Shadings = plan.PatternCounts.Shadings; batch.Functions = plan.PatternCounts.Functions;
        batch.PatternDataBytes = plan.PatternCounts.Data; batch.ColorSpaces = plan.ColorCounts.Spaces;
        batch.IccProfiles = plan.ColorCounts.Profiles; batch.ColorDataBytes = plan.ColorCounts.Data; batch.ColorDeviceMask |= plan.ColorCounts.Devices;
    }
}
