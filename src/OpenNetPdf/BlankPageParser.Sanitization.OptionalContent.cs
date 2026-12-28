namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private PdfException UnsupportedSanitizationFeature(string reason)
        => redactionOperation is IPdfSanitizationOperation sanitization
            ? sanitization.UnsupportedSanitization(reason)
            : budget.Unsupported(lexer.Position);

    private Reference? SanitizationHiddenOptionalSingleGroupReference(Value value)
    {
        if (sourceOptionalContent is not { Active: true } optional) return null;
        if (value is Reference directGroup && OptionalFindGroup(optional, directGroup) is not null)
            return directGroup;
        if (value is Reference arrayReference)
        {
            var target = ReadImportObject(arrayReference);
            if (target.Stream) return null;
            value = target.Value;
        }
        return value is Array { Items.Count: 1 } groups && groups.Items[0] is Reference arrayGroup
            ? arrayGroup
            : null;
    }

    private async ValueTask<Reference?> SanitizationHiddenOptionalSingleGroupReferenceAsync(Value value)
    {
        if (sourceOptionalContent is not { Active: true } optional) return null;
        if (value is Reference directGroup && OptionalFindGroup(optional, directGroup) is not null)
            return directGroup;
        if (value is Reference arrayReference)
        {
            var target = await ReadImportObjectAsync(arrayReference).ConfigureAwait(false);
            if (target.Stream) return null;
            value = target.Value;
        }
        return value is Array { Items.Count: 1 } groups && groups.Items[0] is Reference arrayGroup
            ? arrayGroup
            : null;
    }

    private Reference[]? SanitizationHiddenOptionalGroupReferences(Value value, bool allowMultipleGroups)
    {
        if (value is Reference reference)
        {
            if (sourceOptionalContent is not { Active: true } activeOptional) return null;
            if (OptionalFindGroup(activeOptional, reference) is not null) return [reference];
            var target = ReadImportObject(reference);
            if (target.Stream) return null;
            value = target.Value;
        }
        if (value is not Array groups) return null;
        if (groups.Items.Count == 1 && groups.Items[0] is Reference singleGroup) return [singleGroup];
        if (!allowMultipleGroups || sourceOptionalContent is not { Active: true } multipleGroupOptional
            || groups.Items.Count < 2 || groups.Items.Count > multipleGroupOptional.Limits.MaxOptionalContentGroups)
            return null;
        long workspace = checked(64L + 48L * groups.Items.Count);
        budget.Storage(workspace, multipleGroupOptional.Origin);
        budget.Work(groups.Items.Count, multipleGroupOptional.Origin);
        var references = new Reference[groups.Items.Count];
        var distinct = new HashSet<Reference>();
        for (int i = 0; i < groups.Items.Count; i++)
        {
            if (groups.Items[i] is not Reference groupReference || !distinct.Add(groupReference)) return null;
            references[i] = groupReference;
        }
        return references;
    }

    private async ValueTask<Reference[]?> SanitizationHiddenOptionalGroupReferencesAsync(Value value, bool allowMultipleGroups)
    {
        if (value is Reference reference)
        {
            if (sourceOptionalContent is not { Active: true } activeOptional) return null;
            if (OptionalFindGroup(activeOptional, reference) is not null) return [reference];
            var target = await ReadImportObjectAsync(reference).ConfigureAwait(false);
            if (target.Stream) return null;
            value = target.Value;
        }
        if (value is not Array groups) return null;
        if (groups.Items.Count == 1 && groups.Items[0] is Reference singleGroup) return [singleGroup];
        if (!allowMultipleGroups || sourceOptionalContent is not { Active: true } multipleGroupOptional
            || groups.Items.Count < 2 || groups.Items.Count > multipleGroupOptional.Limits.MaxOptionalContentGroups)
            return null;
        long workspace = checked(64L + 48L * groups.Items.Count);
        budget.Storage(workspace, multipleGroupOptional.Origin);
        budget.Work(groups.Items.Count, multipleGroupOptional.Origin);
        var references = new Reference[groups.Items.Count];
        var distinct = new HashSet<Reference>();
        for (int i = 0; i < groups.Items.Count; i++)
        {
            if (groups.Items[i] is not Reference groupReference || !distinct.Add(groupReference)) return null;
            references[i] = groupReference;
        }
        return references;
    }

    private bool SanitizationOptionalContentOverrideIsEmpty(Dictionary configuration, string key) =>
        !TryGet(configuration, key, out var value) || value is Array { Items.Count: 0 };

    private static bool SanitizationOptionalContentReferencesMatch(Array values, Reference[] expected)
    {
        if (values.Items.Count != expected.Length) return false;
        for (int i = 0; i < expected.Length; i++)
            if (values.Items[i] is not Reference reference || reference != expected[i])
                return false;
        return true;
    }

    private static bool SanitizationOptionalContentReferencesAreProperSubset(
        Array values, Reference[] all, Action chargeNode)
    {
        if (values.Items.Count == 0 || values.Items.Count >= all.Length) return false;
        int previousIndex = -1;
        foreach (var value in values.Items)
        {
            chargeNode();
            if (value is not Reference reference) return false;
            int index = previousIndex + 1;
            while (index < all.Length)
            {
                chargeNode();
                if (all[index] == reference) break;
                index++;
            }
            if (index == all.Length) return false;
            previousIndex = index;
        }
        return true;
    }

    private async ValueTask<bool> IsHiddenOptionalContentMembership(
        Value membership, string unsupportedReason, string visibleReason, Action chargeNode,
        bool allowAllGroupsOffBaseState = false, bool allowInheritedOnBaseState = false,
        bool allowDefaultOnEmptyOnOverride = false, Reference? expectedGroupReference = null,
        bool allowExactFormMembershipDictionary = false,
        bool allowImplicitAnyOnMembership = false, bool allowIndirectOffArray = false,
        bool allowAllOnMembership = false, bool allowAnyOffAllOffMembership = false,
        bool allowMultipleGroupOffPolicyMembership = false,
        bool allowIndirectMultiGroupMembershipArray = false,
        PdfOptionalContentPolicy? exactPageTextMembershipPolicy = null,
        bool allowBoundedVisibilityExpression = false,
        bool allowBoundedVisibilityExpressionProperSubset = false)
    {
        var optional = sourceOptionalContent;
        if (optional is not { Active: true, Default: not null }
            || (optional.Groups.Count != 1 && !(allowMultipleGroupOffPolicyMembership
                && optional.Groups.Count >= 2 && optional.Groups.Count <= optional.Limits.MaxOptionalContentGroups))
            || (!allowExactFormMembershipDictionary && optional.Members.Count != 0)
            || optional.Configurations.Count != 0)
            throw UnsupportedSanitizationFeature(unsupportedReason);

        Reference groupReference;
        if (expectedGroupReference is { } expectedGroup)
            groupReference = expectedGroup;
        else if (membership is Reference membershipGroup && OptionalFindGroup(optional, membershipGroup) is not null)
            groupReference = membershipGroup;
        else
            throw UnsupportedSanitizationFeature(unsupportedReason);

        if (exactPageTextMembershipPolicy is not null
            && (membership is not Reference exactMembershipReference
                || OptionalFindGroup(optional, exactMembershipReference) is not null))
            throw UnsupportedSanitizationFeature(unsupportedReason);

        Reference[] groupReferences = [groupReference];
        bool exactBoundedVisibilityExpression = false;
        bool exactPageTextCompleteSetPolicyOrderIndependent = false;
        if (membership is not Reference directReference || directReference != groupReference)
        {
            if (!allowExactFormMembershipDictionary || membership is not Reference membershipReferenceForGroups)
                throw UnsupportedSanitizationFeature(unsupportedReason);
            var membershipObjectForGroups = optional.Asynchronous
                ? await ReadImportObjectAsync(membershipReferenceForGroups).ConfigureAwait(false)
                : ReadImportObject(membershipReferenceForGroups);
            if (membershipObjectForGroups.Stream || membershipObjectForGroups.Value is not Dictionary membershipDictionaryForGroups
                || !TryGet(membershipDictionaryForGroups, "OCGs", out var rawGroupsForMembership))
                throw UnsupportedSanitizationFeature(unsupportedReason);
            groupReferences = optional.Asynchronous
                ? await SanitizationHiddenOptionalGroupReferencesAsync(rawGroupsForMembership, allowMultipleGroupOffPolicyMembership)
                    .ConfigureAwait(false) ?? throw UnsupportedSanitizationFeature(unsupportedReason)
                : SanitizationHiddenOptionalGroupReferences(rawGroupsForMembership, allowMultipleGroupOffPolicyMembership)
                    ?? throw UnsupportedSanitizationFeature(unsupportedReason);
            if (allowBoundedVisibilityExpression && TryGet(membershipDictionaryForGroups, "VE", out _))
            {
                if (groupReferences.Length != optional.Groups.Count
                    && !(allowBoundedVisibilityExpressionProperSubset
                        && groupReferences.Length >= 2 && groupReferences.Length < optional.Groups.Count))
                    throw UnsupportedSanitizationFeature(unsupportedReason);
                if (groupReferences.Length == optional.Groups.Count)
                {
                    for (int catalogIndex = 0; catalogIndex < optional.Groups.Count; catalogIndex++)
                    {
                        int matchingIndex = -1;
                        for (int groupIndex = catalogIndex; groupIndex < groupReferences.Length; groupIndex++)
                        {
                            chargeNode();
                            if (groupReferences[groupIndex] == optional.Groups[catalogIndex].Identity)
                            {
                                matchingIndex = groupIndex;
                                break;
                            }
                        }
                        if (matchingIndex < 0)
                            throw UnsupportedSanitizationFeature(unsupportedReason);
                        (groupReferences[catalogIndex], groupReferences[matchingIndex]) =
                            (groupReferences[matchingIndex], groupReferences[catalogIndex]);
                    }
                    groupReference = groupReferences[0];
                }
            }
        }
        if (groupReferences.Length > optional.Groups.Count
            || (exactPageTextMembershipPolicy is null && groupReferences.Length != optional.Groups.Count
                && !(allowBoundedVisibilityExpressionProperSubset
                    && groupReferences.Length >= 2 && groupReferences.Length < optional.Groups.Count))
            || (exactPageTextMembershipPolicy is not null
                && groupReferences.Length < optional.Groups.Count && groupReferences.Length < 2))
            throw UnsupportedSanitizationFeature(unsupportedReason);

        if (exactPageTextMembershipPolicy is not null)
        {
            if (groupReferences.Length == optional.Groups.Count)
            {
                for (int i = 0; i < groupReferences.Length; i++)
                {
                    chargeNode();
                    if (OptionalFindGroup(optional, groupReferences[i]) is null)
                        throw UnsupportedSanitizationFeature(unsupportedReason);
                }
                for (int i = 0; i < groupReferences.Length; i++)
                    groupReferences[i] = optional.Groups[i].Identity;
            }
            else
            {
                int catalogIndex = -1;
                for (int i = 0; i < groupReferences.Length; i++)
                {
                    int nextCatalogIndex = catalogIndex + 1;
                    while (nextCatalogIndex < optional.Groups.Count
                        && optional.Groups[nextCatalogIndex].Identity != groupReferences[i])
                    {
                        chargeNode();
                        nextCatalogIndex++;
                    }
                    if (nextCatalogIndex == optional.Groups.Count)
                        throw UnsupportedSanitizationFeature(unsupportedReason);
                    catalogIndex = nextCatalogIndex;
                }
            }
            groupReference = groupReferences[0];
        }

        if (groupReferences.Length == optional.Groups.Count)
            for (int i = 0; i < groupReferences.Length; i++)
                if (optional.Groups[i].Identity != groupReferences[i])
                    throw UnsupportedSanitizationFeature(unsupportedReason);

        var group = OptionalFindGroup(optional, groupReference)
            ?? throw UnsupportedSanitizationFeature(unsupportedReason);

        string membershipId;
        if (membership is Reference directGroup && directGroup == groupReference)
        {
            if (optional.Members.Count != 0)
                throw UnsupportedSanitizationFeature(unsupportedReason);
            membershipId = group.Group.Id;
        }
        else
        {
            if (!allowExactFormMembershipDictionary || expectedGroupReference is null || membership is not Reference membershipReference)
                throw UnsupportedSanitizationFeature(unsupportedReason);
            var membershipObject = optional.Asynchronous
                ? await ReadImportObjectAsync(membershipReference).ConfigureAwait(false)
                : ReadImportObject(membershipReference);
            if (membershipObject.Stream || membershipObject.Value is not Dictionary membershipDictionary
                || (membershipDictionary.Items.Count != 3
                    && !(allowImplicitAnyOnMembership && membershipDictionary.Items.Count == 2))
                || !TryGet(membershipDictionary, "Type", out var rawMembershipType)
                || rawMembershipType is not Name membershipType || !Matches(membershipType.Bytes, "OCMD")
                || !TryGet(membershipDictionary, "OCGs", out var rawMembershipGroups))
                throw UnsupportedSanitizationFeature(unsupportedReason);

            string exactSingleGroupPolicyName = exactPageTextMembershipPolicy switch
            {
                PdfOptionalContentPolicy.AnyOn => "AnyOn",
                PdfOptionalContentPolicy.AllOn => "AllOn",
                PdfOptionalContentPolicy.AnyOff => "AnyOff",
                PdfOptionalContentPolicy.AllOff => "AllOff",
                _ => string.Empty
            };
            bool exactSingleGroupPolicyMatches = exactSingleGroupPolicyName.Length != 0
                && TryGet(membershipDictionary, "P", out var rawSingleGroupPolicy)
                && rawSingleGroupPolicy is Name singleGroupPolicy
                && Matches(singleGroupPolicy.Bytes, exactSingleGroupPolicyName);
            bool exactCompoundGroupExpressionMatches = groupReferences.Length > 0
                && TryGet(membershipDictionary, "VE", out var rawCompoundExpression)
                && (rawCompoundExpression is Array or Reference)
                && !TryGet(membershipDictionary, "P", out _);
            exactBoundedVisibilityExpression = (exactPageTextMembershipPolicy is not null || allowBoundedVisibilityExpression)
                && exactCompoundGroupExpressionMatches;
            exactPageTextCompleteSetPolicyOrderIndependent = exactPageTextMembershipPolicy is not null
                && groupReferences.Length == optional.Groups.Count
                && TryGet(membershipDictionary, "P", out _)
                && !TryGet(membershipDictionary, "VE", out _);
            bool exactMembershipGroupsMatch = rawMembershipGroups is Array
                || allowIndirectMultiGroupMembershipArray && groupReferences.Length > 1
                    && rawMembershipGroups is Reference;
            if (exactPageTextMembershipPolicy is not null
                && (membershipDictionary.Items.Count != 3
                    || !exactMembershipGroupsMatch
                    || !(exactSingleGroupPolicyMatches || exactCompoundGroupExpressionMatches))
                || allowBoundedVisibilityExpression
                    && TryGet(membershipDictionary, "VE", out _)
                    && (membershipDictionary.Items.Count != 3
                        || !exactMembershipGroupsMatch
                        || !exactCompoundGroupExpressionMatches))
                throw UnsupportedSanitizationFeature(unsupportedReason);

            var membershipGroupReferences = optional.Asynchronous
                ? await SanitizationHiddenOptionalGroupReferencesAsync(rawMembershipGroups, allowMultipleGroupOffPolicyMembership)
                    .ConfigureAwait(false)
                : SanitizationHiddenOptionalGroupReferences(rawMembershipGroups, allowMultipleGroupOffPolicyMembership);
            if (membershipGroupReferences is null || membershipGroupReferences.Length != groupReferences.Length)
                throw UnsupportedSanitizationFeature(unsupportedReason);
            if (exactPageTextMembershipPolicy is not null || exactBoundedVisibilityExpression)
            {
                for (int i = 0; i < membershipGroupReferences.Length; i++)
                {
                    bool found = false;
                    for (int j = 0; j < groupReferences.Length; j++)
                    {
                        chargeNode();
                        if (membershipGroupReferences[i] == groupReferences[j])
                        {
                            found = true;
                            break;
                        }
                    }
                    if (!found) throw UnsupportedSanitizationFeature(unsupportedReason);
                }
            }
            else
            {
                for (int i = 0; i < groupReferences.Length; i++)
                    if (membershipGroupReferences[i] != groupReferences[i])
                        throw UnsupportedSanitizationFeature(unsupportedReason);
            }

            bool anyOnPolicy = TryGet(membershipDictionary, "P", out var rawMembershipPolicy)
                && rawMembershipPolicy is Name membershipPolicy && Matches(membershipPolicy.Bytes, "AnyOn");
            bool allOnPolicy = allowAllOnMembership
                && TryGet(membershipDictionary, "P", out var rawAllOnPolicy)
                && rawAllOnPolicy is Name allOnMembershipPolicy && Matches(allOnMembershipPolicy.Bytes, "AllOn");
            bool anyOffPolicy = allowAnyOffAllOffMembership
                && TryGet(membershipDictionary, "P", out var rawAnyOffPolicy)
                && rawAnyOffPolicy is Name anyOffMembershipPolicy && Matches(anyOffMembershipPolicy.Bytes, "AnyOff");
            bool allOffPolicy = allowAnyOffAllOffMembership
                && TryGet(membershipDictionary, "P", out var rawAllOffPolicy)
                && rawAllOffPolicy is Name allOffMembershipPolicy && Matches(allOffMembershipPolicy.Bytes, "AllOff");
            bool implicitAnyOnPolicy = allowImplicitAnyOnMembership
                && membershipDictionary.Items.Count == 2
                && !TryGet(membershipDictionary, "P", out _)
                && !TryGet(membershipDictionary, "VE", out _);
            bool directGroupExpression = groupReferences.Length == 1
                && TryGet(membershipDictionary, "VE", out var rawVisibilityExpression)
                && rawVisibilityExpression is Reference expressionGroup
                && expressionGroup == groupReference
                && !TryGet(membershipDictionary, "P", out _);
            anyOnPolicy |= implicitAnyOnPolicy;
            bool explicitPolicy = anyOnPolicy || allOnPolicy || anyOffPolicy || allOffPolicy;
            if (explicitPolicy == (directGroupExpression || exactBoundedVisibilityExpression))
                throw UnsupportedSanitizationFeature(unsupportedReason);
            if (groupReferences.Length > 1
                && !(anyOnPolicy || allOnPolicy || anyOffPolicy || allOffPolicy || exactBoundedVisibilityExpression))
                throw UnsupportedSanitizationFeature(unsupportedReason);

            if (optional.Asynchronous)
                membershipId = await ReadSourceOptionalMembershipAsync(membership, optional.Origin).ConfigureAwait(false)
                    ?? throw UnsupportedSanitizationFeature(unsupportedReason);
            else
                membershipId = ReadSourceOptionalMembership(membership, optional.Origin)
                    ?? throw UnsupportedSanitizationFeature(unsupportedReason);
            bool membershipGroupIdsOrderIndependent = exactPageTextCompleteSetPolicyOrderIndependent
                || exactBoundedVisibilityExpression;
            if (optional.Members.Count != 1
                || optional.Members[0].Identity is not Reference sourceMembershipReference
                || sourceMembershipReference != membershipReference
                || (optional.Members[0].Membership.Policy != PdfOptionalContentPolicy.AnyOn
                    && !(allowAllOnMembership && optional.Members[0].Membership.Policy == PdfOptionalContentPolicy.AllOn)
                    && !(allowAnyOffAllOffMembership
                        && optional.Members[0].Membership.Policy is PdfOptionalContentPolicy.AnyOff or PdfOptionalContentPolicy.AllOff))
                || optional.Members[0].Membership.GroupIds.Count != groupReferences.Length
                || !membershipGroupIdsOrderIndependent
                    && !string.Equals(optional.Members[0].Membership.GroupIds[0], group.Group.Id, StringComparison.Ordinal))
                throw UnsupportedSanitizationFeature(unsupportedReason);
            for (int i = 0; i < groupReferences.Length; i++)
            {
                var membershipGroup = OptionalFindGroup(optional, groupReferences[i]);
                if (membershipGroup is null)
                    throw UnsupportedSanitizationFeature(unsupportedReason);
                if (membershipGroupIdsOrderIndependent)
                {
                    bool found = false;
                    for (int j = 0; j < optional.Members[0].Membership.GroupIds.Count; j++)
                    {
                        chargeNode();
                        if (string.Equals(optional.Members[0].Membership.GroupIds[j], membershipGroup.Group.Id, StringComparison.Ordinal))
                        {
                            found = true;
                            break;
                        }
                    }
                    if (!found)
                        throw UnsupportedSanitizationFeature(unsupportedReason);
                }
                else if (!string.Equals(optional.Members[0].Membership.GroupIds[i], membershipGroup.Group.Id, StringComparison.Ordinal))
                    throw UnsupportedSanitizationFeature(unsupportedReason);
            }
            var parsedExpression = optional.Members[0].Membership.Expression;
            bool parsedDirectGroupExpressionMatches = directGroupExpression
                && parsedExpression is PdfOptionalContentGroupExpression directGroupNode
                && string.Equals(directGroupNode.GroupId, group.Group.Id, StringComparison.Ordinal);
            bool parsedBoundedExpressionMatches = exactBoundedVisibilityExpression
                && parsedExpression is not null
                && VisibilityExpressionGroupsMatch(parsedExpression, optional.Members[0].Membership.GroupIds);
            if (explicitPolicy && parsedExpression is not null
                || parsedExpression is not null
                    && !parsedDirectGroupExpressionMatches && !parsedBoundedExpressionMatches
                || exactBoundedVisibilityExpression && !parsedBoundedExpressionMatches)
                throw UnsupportedSanitizationFeature(unsupportedReason);

            bool VisibilityExpressionGroupsMatch(PdfOptionalContentExpression expression,
                IReadOnlyList<string> membershipGroupIds)
            {
                if (membershipGroupIds.Count == 0
                    || membershipGroupIds.Count > optional.Limits.MaxOptionalContentGroups)
                    return false;

                int frameCapacity = Math.Min(optional.Limits.MaxOptionalContentDepth,
                    optional.Limits.MaxOptionalContentNodes);
                long storage = checked((long)membershipGroupIds.Count * 128
                    + (long)frameCapacity * (IntPtr.Size + sizeof(int) * 2));
                budget.Storage(storage, optional.Origin);
                try
                {
                    var groupIndexes = new Dictionary<string, int>(membershipGroupIds.Count, StringComparer.Ordinal);
                    var seen = new bool[membershipGroupIds.Count];
                    var expressionFrames = new PdfOptionalContentExpression[frameCapacity];
                    var nextOperands = new int[frameCapacity];
                    var parentDepths = new int[frameCapacity];
                    for (int i = 0; i < membershipGroupIds.Count; i++)
                    {
                        chargeNode();
                        if (!groupIndexes.TryAdd(membershipGroupIds[i], i)) return false;
                    }
                    int visited = 0;
                    int seenCount = 0;
                    int frameCount = 0;
                    int currentDepth = 1;
                    PdfOptionalContentExpression current = expression;
                    bool valid = true;
                    while (valid)
                    {
                        chargeNode();
                        if (++visited > optional.Limits.MaxOptionalContentNodes
                            || currentDepth > optional.Limits.MaxOptionalContentDepth)
                        {
                            valid = false;
                            break;
                        }

                        switch (current)
                        {
                            case PdfOptionalContentGroupExpression leaf:
                            {
                                chargeNode();
                                if (!groupIndexes.TryGetValue(leaf.GroupId, out int groupIndex))
                                {
                                    valid = false;
                                    break;
                                }
                                if (!seen[groupIndex])
                                {
                                    seen[groupIndex] = true;
                                    seenCount++;
                                }
                                break;
                            }
                            case PdfOptionalContentNot notExpression:
                                if (frameCount >= frameCapacity)
                                {
                                    valid = false;
                                    break;
                                }
                                expressionFrames[frameCount] = current;
                                nextOperands[frameCount] = 0;
                                parentDepths[frameCount++] = currentDepth;
                                current = notExpression.Operand;
                                currentDepth++;
                                continue;
                            case PdfOptionalContentAnd andExpression when andExpression.Operands.Count >= 2:
                                if (frameCount >= frameCapacity)
                                {
                                    valid = false;
                                    break;
                                }
                                expressionFrames[frameCount] = current;
                                nextOperands[frameCount] = 0;
                                parentDepths[frameCount++] = currentDepth;
                                current = andExpression.Operands[0];
                                currentDepth++;
                                continue;
                            case PdfOptionalContentOr orExpression when orExpression.Operands.Count >= 2:
                                if (frameCount >= frameCapacity)
                                {
                                    valid = false;
                                    break;
                                }
                                expressionFrames[frameCount] = current;
                                nextOperands[frameCount] = 0;
                                parentDepths[frameCount++] = currentDepth;
                                current = orExpression.Operands[0];
                                currentDepth++;
                                continue;
                            default:
                                valid = false;
                                break;
                        }

                        if (!valid) break;
                        bool advanced = false;
                        while (frameCount > 0)
                        {
                            int frameIndex = frameCount - 1;
                            int operandCount = expressionFrames[frameIndex] switch
                            {
                                PdfOptionalContentNot _ => 1,
                                PdfOptionalContentAnd andFrame => andFrame.Operands.Count,
                                PdfOptionalContentOr orFrame => orFrame.Operands.Count,
                                _ => 0
                            };
                            int nextOperand = ++nextOperands[frameIndex];
                            if (nextOperand < operandCount)
                            {
                                current = expressionFrames[frameIndex] switch
                                {
                                    PdfOptionalContentNot notFrame => notFrame.Operand,
                                    PdfOptionalContentAnd andFrame => andFrame.Operands[nextOperand],
                                    PdfOptionalContentOr orFrame => orFrame.Operands[nextOperand],
                                    _ => throw new InvalidOperationException("Unknown optional-content expression frame.")
                                };
                                currentDepth = parentDepths[frameIndex] + 1;
                                advanced = true;
                                break;
                            }
                            expressionFrames[frameIndex] = null!;
                            frameCount--;
                        }
                        if (!advanced) break;
                    }

                    return valid && seenCount == membershipGroupIds.Count;
                }
                finally
                {
                    budget.ReleaseStorage(storage);
                }
            }
        }

        var properties = optional.NativeCatalog;
        var resolvedDefault = properties is null || !TryGet(properties, "D", out var rawDefault)
            ? null : await optional.Resolve(rawDefault).ConfigureAwait(false);
        Reference? indirectOffArrayGroup = null;
        if (allowIndirectOffArray && expectedGroupReference is not null
            && resolvedDefault is Dictionary indirectOffDictionary
            && TryGet(indirectOffDictionary, "OFF", out var rawIndirectOff)
            && rawIndirectOff is Reference indirectOffReference
            && OptionalFindGroup(optional, indirectOffReference) is null)
        {
            indirectOffArrayGroup = optional.Asynchronous
                ? await SanitizationHiddenOptionalSingleGroupReferenceAsync(indirectOffReference).ConfigureAwait(false)
                : SanitizationHiddenOptionalSingleGroupReference(indirectOffReference);
        }
        bool inheritedOnDefault = allowInheritedOnBaseState
            && resolvedDefault is Dictionary inheritedOnDictionary
            && inheritedOnDictionary.Items.Count == 1
            && TryGet(inheritedOnDictionary, "OFF", out var rawInheritedOff)
            && (rawInheritedOff is Array { Items.Count: 1 } inheritedOff
                    && inheritedOff.Items[0] is Reference inheritedOffGroup
                    && inheritedOffGroup == groupReference
                || rawInheritedOff is Reference && indirectOffArrayGroup == groupReference);
        bool defaultOnWithEmptyOnOverride = allowDefaultOnEmptyOnOverride
            && resolvedDefault is Dictionary defaultOnOverrideDictionary
            && defaultOnOverrideDictionary.Items.Count == 3
            && TryGet(defaultOnOverrideDictionary, "BaseState", out var rawExplicitOnBaseState)
            && rawExplicitOnBaseState is Name explicitOnBaseState && Matches(explicitOnBaseState.Bytes, "ON")
            && SanitizationOptionalContentOverrideIsEmpty(defaultOnOverrideDictionary, "ON")
            && TryGet(defaultOnOverrideDictionary, "OFF", out var rawExplicitOff)
            && (rawExplicitOff is Array { Items.Count: 1 } explicitOff
                    && explicitOff.Items[0] is Reference explicitOffGroup
                    && explicitOffGroup == groupReference
                || rawExplicitOff is Reference && indirectOffArrayGroup == groupReference);
        bool defaultOnMembershipConfiguration = (allowAnyOffAllOffMembership || exactBoundedVisibilityExpression)
            && resolvedDefault is Dictionary membershipDefaultDictionary
            && membershipDefaultDictionary.Items.Count <= 3
            && (!TryGet(membershipDefaultDictionary, "BaseState", out var rawMembershipBaseState)
                || rawMembershipBaseState is Name membershipBaseState && Matches(membershipBaseState.Bytes, "ON"))
            && SanitizationOptionalContentOverrideIsEmpty(membershipDefaultDictionary, "ON")
            && SanitizationOptionalContentOverrideIsEmpty(membershipDefaultDictionary, "OFF");
        bool exactMultiGroupDefaultOnConfiguration = groupReferences.Length > 1
            && resolvedDefault is Dictionary multiGroupDefaultDictionary
            && (multiGroupDefaultDictionary.Items.Count == 0
                    && !TryGet(multiGroupDefaultDictionary, "BaseState", out _)
                || TryGet(multiGroupDefaultDictionary, "BaseState", out var rawMultiGroupBaseState)
                    && rawMultiGroupBaseState is Name multiGroupBaseState && Matches(multiGroupBaseState.Bytes, "ON")
                    && (multiGroupDefaultDictionary.Items.Count == 1
                        || (multiGroupDefaultDictionary.Items.Count == 2
                            && (TryGet(multiGroupDefaultDictionary, "ON", out var rawMultiGroupOnOverride)
                                    && rawMultiGroupOnOverride is Array { Items.Count: 0 }
                                || !TryGet(multiGroupDefaultDictionary, "ON", out _)
                                    && TryGet(multiGroupDefaultDictionary, "OFF", out var rawMultiGroupOffOverride)
                                    && rawMultiGroupOffOverride is Array { Items.Count: 0 }))
                        || (multiGroupDefaultDictionary.Items.Count == 3
                            && SanitizationOptionalContentOverrideIsEmpty(multiGroupDefaultDictionary, "ON")
                            && SanitizationOptionalContentOverrideIsEmpty(multiGroupDefaultDictionary, "OFF"))));
        bool exactMultiGroupAllOffDefaultOnConfiguration = allowAllGroupsOffBaseState
            && groupReferences.Length > 1
            && resolvedDefault is Dictionary multiGroupAllOffDefaultOnDictionary
            && multiGroupAllOffDefaultOnDictionary.Items.Count is >= 1 and <= 3
            && (!TryGet(multiGroupAllOffDefaultOnDictionary, "BaseState", out var rawMultiGroupAllOffBaseState)
                || rawMultiGroupAllOffBaseState is Name multiGroupAllOffBaseState
                    && Matches(multiGroupAllOffBaseState.Bytes, "ON"))
            && TryGet(multiGroupAllOffDefaultOnDictionary, "OFF", out var rawMultiGroupAllOffGroups)
            && rawMultiGroupAllOffGroups is Array multiGroupAllOffGroups
            && SanitizationOptionalContentReferencesMatch(multiGroupAllOffGroups, groupReferences)
            && SanitizationOptionalContentOverrideIsEmpty(multiGroupAllOffDefaultOnDictionary, "ON");
        bool exactMultiGroupExplicitOnConfiguration = allowAnyOffAllOffMembership
            && groupReferences.Length > 1
            && resolvedDefault is Dictionary multiGroupExplicitOnDictionary
            && multiGroupExplicitOnDictionary.Items.Count is 2 or 3
            && TryGet(multiGroupExplicitOnDictionary, "BaseState", out var rawMultiGroupExplicitOnBaseState)
            && rawMultiGroupExplicitOnBaseState is Name multiGroupExplicitOnBaseState
            && Matches(multiGroupExplicitOnBaseState.Bytes, "OFF")
            && TryGet(multiGroupExplicitOnDictionary, "ON", out var rawMultiGroupExplicitOnGroups)
            && rawMultiGroupExplicitOnGroups is Array multiGroupExplicitOnGroups
            && SanitizationOptionalContentReferencesMatch(multiGroupExplicitOnGroups, groupReferences)
            && (multiGroupExplicitOnDictionary.Items.Count == 2
                || TryGet(multiGroupExplicitOnDictionary, "OFF", out var rawMultiGroupExplicitOff)
                    && rawMultiGroupExplicitOff is Array { Items.Count: 0 });
        bool exactMultiGroupMixedDefaultOnConfiguration = (allowAnyOffAllOffMembership || allowAllOnMembership
                || exactBoundedVisibilityExpression)
            && groupReferences.Length > 1
            && resolvedDefault is Dictionary multiGroupMixedDefaultOnDictionary
            && multiGroupMixedDefaultOnDictionary.Items.Count is >= 1 and <= 3
            && (!TryGet(multiGroupMixedDefaultOnDictionary, "BaseState", out var rawMultiGroupMixedOnBaseState)
                || rawMultiGroupMixedOnBaseState is Name multiGroupMixedOnBaseState
                    && Matches(multiGroupMixedOnBaseState.Bytes, "ON"))
            && TryGet(multiGroupMixedDefaultOnDictionary, "OFF", out var rawMultiGroupMixedOffGroups)
            && rawMultiGroupMixedOffGroups is Array multiGroupMixedOffGroups
            && SanitizationOptionalContentReferencesAreProperSubset(multiGroupMixedOffGroups, groupReferences, chargeNode)
            && SanitizationOptionalContentOverrideIsEmpty(multiGroupMixedDefaultOnDictionary, "ON");
        bool exactMultiGroupMixedDefaultOffConfiguration = (allowAnyOffAllOffMembership || allowAllOnMembership
                || exactBoundedVisibilityExpression)
            && groupReferences.Length > 1
            && resolvedDefault is Dictionary multiGroupMixedDefaultOffDictionary
            && multiGroupMixedDefaultOffDictionary.Items.Count is 2 or 3
            && TryGet(multiGroupMixedDefaultOffDictionary, "BaseState", out var rawMultiGroupMixedOffBaseState)
            && rawMultiGroupMixedOffBaseState is Name multiGroupMixedOffBaseState
            && Matches(multiGroupMixedOffBaseState.Bytes, "OFF")
            && TryGet(multiGroupMixedDefaultOffDictionary, "ON", out var rawMultiGroupMixedOnGroups)
            && rawMultiGroupMixedOnGroups is Array multiGroupMixedOnGroups
            && SanitizationOptionalContentReferencesAreProperSubset(multiGroupMixedOnGroups, groupReferences, chargeNode)
            && SanitizationOptionalContentOverrideIsEmpty(multiGroupMixedDefaultOffDictionary, "OFF");
        if (properties is null || properties.Items.Count != 2
            || !TryGet(properties, "OCGs", out var rawGroups)
            || rawGroups is not Array groups || groups.Items.Count != optional.Groups.Count
            || resolvedDefault is not Dictionary defaultDictionary
            || (groupReferences.Length > 1 && !exactMultiGroupDefaultOnConfiguration
                && !exactMultiGroupAllOffDefaultOnConfiguration
                && !exactMultiGroupExplicitOnConfiguration
                && !exactMultiGroupMixedDefaultOnConfiguration
                && !exactMultiGroupMixedDefaultOffConfiguration)
            || (defaultDictionary.Items.Count != 2 && !inheritedOnDefault
                && !defaultOnWithEmptyOnOverride
                && !defaultOnMembershipConfiguration
                && !exactMultiGroupDefaultOnConfiguration
                && !exactMultiGroupAllOffDefaultOnConfiguration
                && !exactMultiGroupExplicitOnConfiguration
                && !exactMultiGroupMixedDefaultOnConfiguration
                && !exactMultiGroupMixedDefaultOffConfiguration
                && !(allowAllGroupsOffBaseState && defaultDictionary.Items.Count is >= 1 and <= 3)))
            throw UnsupportedSanitizationFeature(unsupportedReason);

        for (int i = 0; i < groups.Items.Count; i++)
        {
            chargeNode();
            if (groups.Items[i] is not Reference catalogGroup || catalogGroup != optional.Groups[i].Identity)
                throw UnsupportedSanitizationFeature(unsupportedReason);
        }

        for (int i = 0; i < properties.Items.Count; i++)
        {
            var entry = properties.Items.ElementAt(i);
            chargeNode();
            if (!(Matches(entry.Key, "OCGs") || Matches(entry.Key, "D")))
                throw UnsupportedSanitizationFeature(unsupportedReason);
            for (int j = 0; j < i; j++)
            {
                chargeNode();
                if (entry.Key.AsSpan().SequenceEqual(properties.Items.ElementAt(j).Key))
                    throw UnsupportedSanitizationFeature(unsupportedReason);
            }
        }
        for (int i = 0; i < defaultDictionary.Items.Count; i++)
        {
            var entry = defaultDictionary.Items.ElementAt(i);
            chargeNode();
            if (!(Matches(entry.Key, "BaseState") || Matches(entry.Key, "ON") || Matches(entry.Key, "OFF")))
                throw UnsupportedSanitizationFeature(unsupportedReason);
            for (int j = 0; j < i; j++)
            {
                chargeNode();
                if (entry.Key.AsSpan().SequenceEqual(defaultDictionary.Items.ElementAt(j).Key))
                    throw UnsupportedSanitizationFeature(unsupportedReason);
            }
        }

        for (int groupIndex = 0; groupIndex < groupReferences.Length; groupIndex++)
        {
            var currentGroup = OptionalFindGroup(optional, groupReferences[groupIndex]);
            if (currentGroup is null) throw UnsupportedSanitizationFeature(unsupportedReason);
            if (currentGroup.Group.Usage is not null || currentGroup.Group.Intents.Count != 1
                || !string.Equals(currentGroup.Group.Intents[0], "View", StringComparison.Ordinal))
                throw UnsupportedSanitizationFeature(unsupportedReason);
            var groupDictionary = await optional.Resolve(groupReferences[groupIndex]).ConfigureAwait(false) as Dictionary;
            if (groupDictionary is null || groupDictionary.Items.Count != 2)
                throw UnsupportedSanitizationFeature(unsupportedReason);
            for (int i = 0; i < groupDictionary.Items.Count; i++)
            {
                chargeNode();
                var entry = groupDictionary.Items.ElementAt(i);
                if (!(Matches(entry.Key, "Type") || Matches(entry.Key, "Name")))
                    throw UnsupportedSanitizationFeature(unsupportedReason);
                for (int j = 0; j < i; j++)
                {
                    chargeNode();
                    if (entry.Key.AsSpan().SequenceEqual(groupDictionary.Items.ElementAt(j).Key))
                        throw UnsupportedSanitizationFeature(unsupportedReason);
                }
            }
        }

        var defaultConfiguration = optional.Default!;
        bool explicitlyOff = defaultConfiguration.BaseState == PdfOptionalContentBaseState.On
            && defaultConfiguration.OnGroupIds.Count == 0
            && defaultConfiguration.OffGroupIds.Count == 1
            && string.Equals(defaultConfiguration.OffGroupIds[0], group.Group.Id, StringComparison.Ordinal);
        explicitlyOff |= defaultOnWithEmptyOnOverride
            && defaultConfiguration.BaseState == PdfOptionalContentBaseState.On
            && defaultConfiguration.OnGroupIds.Count == 0
            && defaultConfiguration.OffGroupIds.Count == 1
            && string.Equals(defaultConfiguration.OffGroupIds[0], group.Group.Id, StringComparison.Ordinal);
        bool explicitAllOffGroupIdsMatch = defaultConfiguration.OffGroupIds.Count == groupReferences.Length;
        for (int i = 0; explicitAllOffGroupIdsMatch && i < groupReferences.Length; i++)
        {
            var currentGroup = OptionalFindGroup(optional, groupReferences[i]);
            explicitAllOffGroupIdsMatch = currentGroup is not null
                && string.Equals(defaultConfiguration.OffGroupIds[i], currentGroup.Group.Id, StringComparison.Ordinal);
        }
        bool allOffMembershipPolicyAllowed = groupReferences.Length == 1
            || (optional.Members.Count == 1
                && (optional.Members[0].Membership.Policy == PdfOptionalContentPolicy.AnyOn
                    || optional.Members[0].Membership.Policy == PdfOptionalContentPolicy.AllOn));
        bool allGroupsOff = allowAllGroupsOffBaseState && allOffMembershipPolicyAllowed
            && ((defaultConfiguration.BaseState == PdfOptionalContentBaseState.Off
                    && defaultConfiguration.OnGroupIds.Count == 0
                    && defaultConfiguration.OffGroupIds.Count == 0
                    && defaultDictionary.Items.Count is >= 1 and <= 3
                    && TryGet(defaultDictionary, "BaseState", out var rawAllOffBaseState)
                    && rawAllOffBaseState is Name allOffBaseState && Matches(allOffBaseState.Bytes, "OFF")
                    && SanitizationOptionalContentOverrideIsEmpty(defaultDictionary, "ON")
                    && SanitizationOptionalContentOverrideIsEmpty(defaultDictionary, "OFF"))
                || (exactMultiGroupAllOffDefaultOnConfiguration
                    && defaultConfiguration.BaseState == PdfOptionalContentBaseState.On
                    && defaultConfiguration.OnGroupIds.Count == 0
                    && explicitAllOffGroupIdsMatch));
        bool allGroupsOn = (defaultOnMembershipConfiguration || exactMultiGroupDefaultOnConfiguration)
            && defaultConfiguration.BaseState == PdfOptionalContentBaseState.On
            && defaultConfiguration.OnGroupIds.Count == 0
            && defaultConfiguration.OffGroupIds.Count == 0;
        bool explicitOnGroupIdsMatch = defaultConfiguration.OnGroupIds.Count == groupReferences.Length;
        for (int i = 0; explicitOnGroupIdsMatch && i < groupReferences.Length; i++)
        {
            var currentGroup = OptionalFindGroup(optional, groupReferences[i]);
            explicitOnGroupIdsMatch = currentGroup is not null
                && string.Equals(defaultConfiguration.OnGroupIds[i], currentGroup.Group.Id, StringComparison.Ordinal);
        }
        allGroupsOn |= exactMultiGroupExplicitOnConfiguration
            && defaultConfiguration.BaseState == PdfOptionalContentBaseState.Off
            && explicitOnGroupIdsMatch
            && defaultConfiguration.OffGroupIds.Count == 0;
        bool mixedGroupsOnForAllOffMembership = allowAnyOffAllOffMembership
            && expectedGroupReference is not null
            && optional.Members.Count == 1
            && optional.Members[0].Membership.Policy == PdfOptionalContentPolicy.AllOff
            && (exactMultiGroupMixedDefaultOnConfiguration
                    && defaultConfiguration.BaseState == PdfOptionalContentBaseState.On
                    && defaultConfiguration.OnGroupIds.Count == 0
                    && defaultConfiguration.OffGroupIds.Count > 0
                    && defaultConfiguration.OffGroupIds.Count < groupReferences.Length
                || exactMultiGroupMixedDefaultOffConfiguration
                    && defaultConfiguration.BaseState == PdfOptionalContentBaseState.Off
                    && defaultConfiguration.OnGroupIds.Count > 0
                    && defaultConfiguration.OnGroupIds.Count < groupReferences.Length
                    && defaultConfiguration.OffGroupIds.Count == 0);
        bool mixedGroupsOffForAllOnMembership = allowAllOnMembership
            && expectedGroupReference is not null
            && optional.Members.Count == 1
            && optional.Members[0].Membership.Policy == PdfOptionalContentPolicy.AllOn
            && (exactMultiGroupMixedDefaultOnConfiguration
                    && defaultConfiguration.BaseState == PdfOptionalContentBaseState.On
                    && defaultConfiguration.OnGroupIds.Count == 0
                    && defaultConfiguration.OffGroupIds.Count > 0
                    && defaultConfiguration.OffGroupIds.Count < groupReferences.Length
                || exactMultiGroupMixedDefaultOffConfiguration
                    && defaultConfiguration.BaseState == PdfOptionalContentBaseState.Off
                    && defaultConfiguration.OnGroupIds.Count > 0
                    && defaultConfiguration.OnGroupIds.Count < groupReferences.Length
                    && defaultConfiguration.OffGroupIds.Count == 0);
        bool mixedGroupsForBoundedExpression = exactBoundedVisibilityExpression
            && optional.Members.Count == 1
            && optional.Members[0].Membership.Expression is not null
            && (exactMultiGroupMixedDefaultOnConfiguration
                    && defaultConfiguration.BaseState == PdfOptionalContentBaseState.On
                    && defaultConfiguration.OnGroupIds.Count == 0
                    && defaultConfiguration.OffGroupIds.Count > 0
                    && defaultConfiguration.OffGroupIds.Count < groupReferences.Length
                || exactMultiGroupMixedDefaultOffConfiguration
                    && defaultConfiguration.BaseState == PdfOptionalContentBaseState.Off
                    && defaultConfiguration.OnGroupIds.Count > 0
                    && defaultConfiguration.OnGroupIds.Count < groupReferences.Length
                    && defaultConfiguration.OffGroupIds.Count == 0);
        if ((!explicitlyOff && !allGroupsOff && !allGroupsOn
                && !mixedGroupsForBoundedExpression
                && !mixedGroupsOnForAllOffMembership && !mixedGroupsOffForAllOnMembership)
            || defaultConfiguration.UsageApplications.Count != 0
            || defaultConfiguration.Order.Count != 0
            || defaultConfiguration.RadioButtonGroups.Count != 0
            || defaultConfiguration.LockedGroupIds.Count != 0)
            throw UnsupportedSanitizationFeature(unsupportedReason);

        if (membership is Reference directGroupReference && directGroupReference == groupReference
            && !string.Equals(membershipId, group.Group.Id, StringComparison.Ordinal))
            throw UnsupportedSanitizationFeature(unsupportedReason);

        var graph = SnapshotSourceOptionalContent(optional.Origin);
        graph.BindEvaluationGraphLimits(optional.Limits.MaxOptionalContentGroups,
            optional.Limits.MaxOptionalContentMemberships,
            optional.Limits.MaxOptionalContentConfigurations,
            optional.Limits.MaxOptionalContentNodes,
            optional.Limits.MaxOptionalContentDepth,
            optional.Limits.MaxOptionalContentTextBytes);
        long retainedStateStorage = 0;
        PdfOptionalContentState? state = null;
        try
        {
            state = graph.EvaluateForOwner(amount => budget.Work(amount, optional.Origin), SignedStorage,
                () => budget.Check(optional.Origin), budget.OperationName, out retainedStateStorage);
            bool visible = graph.IsVisibleForOwner(membershipId, state,
                amount => budget.Work(amount, optional.Origin), SignedStorage,
                () => budget.Check(optional.Origin), budget.OperationName);
            if (visible)
                throw UnsupportedSanitizationFeature(visibleReason);
            return true;
        }
        finally
        {
            state = null;
            if (retainedStateStorage != 0) budget.ReleaseStorage(retainedStateStorage);
        }

        void SignedStorage(long amount)
        {
            if (amount >= 0) budget.Storage(amount, optional.Origin);
            else budget.ReleaseStorage(checked(-amount));
        }
    }
}
