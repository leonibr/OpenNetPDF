namespace PdfLibrary;

internal static partial class OptionalContentGraphData
{
    private sealed partial class CopyContext
    {
        internal PdfOptionalContent Build(PdfOptionalContent source)
        {
            CheckCount(source.Groups.Count, limits.MaxOptionalContentGroups, "MaxOptionalContentGroups");
            CheckCount(source.Memberships.Count, limits.MaxOptionalContentMemberships, "MaxOptionalContentMemberships");
            CheckCount(source.Configurations.Count, limits.MaxOptionalContentConfigurations - 1, "MaxOptionalContentConfigurations");
            var groups = OwnedArray<PdfOptionalContentGroup>(source.Groups.Count);
            for (int i = 0; i < groups.Length; i++) { Step(); groups[i] = Group(source.Groups[i]); }
            var memberships = OwnedArray<PdfOptionalContentMembership>(source.Memberships.Count);
            for (int i = 0; i < memberships.Length; i++) { Step(); memberships[i] = Membership(source.Memberships[i]); }
            var defaults = Configuration(source.DefaultConfiguration);
            var configs = OwnedArray<PdfOptionalContentConfiguration>(source.Configurations.Count);
            for (int i = 0; i < configs.Length; i++) { Step(); configs[i] = Configuration(source.Configurations[i]); }
            Node(); Own(280); // Graph, its read-only wrappers, and its fresh 24-byte identity token.
            var result = new PdfOptionalContent(groups, memberships, defaults, configs, true);
            result.BindEvaluationGraphLimits(limits.MaxOptionalContentGroups, limits.MaxOptionalContentMemberships,
                limits.MaxOptionalContentConfigurations, limits.MaxOptionalContentNodes,
                limits.MaxOptionalContentDepth, limits.MaxOptionalContentTextBytes);
            Step(); return result;
        }

        private PdfOptionalContentGroup Group(PdfOptionalContentGroup? source)
        {
            if (source is null) throw Changed();
            if (Existing<PdfOptionalContentGroup>(source) is { } cached) return cached;
            Node(); string id = Text(source.Id), name = Text(source.Name);
            var intents = Strings(source.Intents);
            var usage = source.Usage is null ? null : Usage(source.Usage);
            Own(128); var result = new PdfOptionalContentGroup(id, name, intents, usage, true);
            Remember(source, result, 1); return result;
        }

        private PdfOptionalContentMembership Membership(PdfOptionalContentMembership? source)
        {
            if (source is null) throw Changed();
            if (Existing<PdfOptionalContentMembership>(source) is { } cached) return cached;
            Node(); string id = Text(source.Id); var ids = Strings(source.GroupIds);
            var expression = source.Expression is null ? null : (PdfOptionalContentExpression)Tree(source.Expression);
            Own(128); var result = new PdfOptionalContentMembership(id, ids, source.Policy, expression, true);
            Remember(source, result, 1); return result;
        }

        private PdfOptionalContentUsage Usage(PdfOptionalContentUsage source)
        {
            if (Existing<PdfOptionalContentUsage>(source) is { } cached) return cached;
            Node();
            string? creator = NullableText(source.Creator), subtype = NullableText(source.CreatorSubtype),
                language = NullableText(source.Language), print = NullableText(source.PrintSubtype),
                element = NullableText(source.PageElementSubtype);
            var users = Strings(source.UserNames);
            Own(192);
            var result = new PdfOptionalContentUsage(creator, subtype, language, source.PreferredLanguage,
                source.ExportState, source.ViewState, source.PrintState, print, source.MinimumZoom,
                source.MaximumZoom, source.UserType, users, element, true);
            Remember(source, result, 1); return result;
        }

        private PdfOptionalContentUsageApplication Application(PdfOptionalContentUsageApplication? source)
        {
            if (source is null) throw Changed();
            if (Existing<PdfOptionalContentUsageApplication>(source) is { } cached) return cached;
            Node(); var groups = Strings(source.GroupIds);
            var categories = OwnedArray<PdfOptionalContentUsageCategory>(source.Categories.Count, 4);
            for (int i = 0; i < categories.Length; i++) { Step(); categories[i] = source.Categories[i]; }
            var unknown = Strings(source.UnknownSourceCategories);
            Own(160);
            var result = new PdfOptionalContentUsageApplication(source.Event, groups, categories, true)
            {
                HasUnknownSourceCategories = source.HasUnknownSourceCategories,
                UnknownSourceCategories = System.Array.AsReadOnly(unknown)
            };
            Remember(source, result, 1); return result;
        }

        private PdfOptionalContentConfiguration Configuration(PdfOptionalContentConfiguration? source)
        {
            if (source is null) throw Changed();
            if (Existing<PdfOptionalContentConfiguration>(source) is { } cached) return cached;
            Node(); string id = Text(source.Id);
            string? name = NullableText(source.Name), creator = NullableText(source.Creator);
            var on = Strings(source.OnGroupIds); var off = Strings(source.OffGroupIds);
            var intents = Strings(source.Intents); var locked = Strings(source.LockedGroupIds);
            var applications = OwnedArray<PdfOptionalContentUsageApplication>(source.UsageApplications.Count);
            for (int i = 0; i < applications.Length; i++) { Step(); applications[i] = Application(source.UsageApplications[i]); }
            var order = OwnedArray<PdfOptionalContentOrderNode>(source.Order.Count);
            for (int i = 0; i < order.Length; i++) { Step(); order[i] = (PdfOptionalContentOrderNode)Tree(source.Order[i]); }
            var radio = OwnedArray<IReadOnlyList<string>>(source.RadioButtonGroups.Count);
            for (int i = 0; i < radio.Length; i++)
            { Step(); var ids = Strings(source.RadioButtonGroups[i]); radio[i] = System.Array.AsReadOnly(ids); }
            Own(384);
            var result = new PdfOptionalContentConfiguration(id, name, creator, source.BaseState, on, off,
                intents, applications, order, radio, locked, source.ListMode, true);
            Remember(source, result, 1); return result;
        }
    }
}
