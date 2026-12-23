namespace PdfLibrary;

internal static partial class OptionalContentImportData
{
    private sealed partial class MergeContext
    {
        internal PdfOptionalContent Build(PdfOptionalContent? destination, PdfOptionalContent source)
        {
            Step();
            if (source.DefaultConfiguration.BaseState == PdfOptionalContentBaseState.Unchanged) throw Unsupported();
            for (var i = 0; i < source.DefaultConfiguration.OnGroupIds.Count; i++)
                for (var j = 0; j < source.DefaultConfiguration.OffGroupIds.Count; j++)
                {
                    Step();
                    if (Equal(source.DefaultConfiguration.OnGroupIds[i], source.DefaultConfiguration.OffGroupIds[j])) throw Unsupported();
                }
            bool adopt = destination is null;
            int groupCount = Count(source.Groups.Count + (adopt ? 0L : destination!.Groups.Count), limits.MaxOptionalContentGroups, "MaxOptionalContentGroups");
            int memberCount = Count(source.Memberships.Count + (adopt ? 0L : destination!.Memberships.Count), limits.MaxOptionalContentMemberships, "MaxOptionalContentMemberships");
            int configurationCount = Count(source.Configurations.Count + (adopt ? 0L : destination!.Configurations.Count),
                limits.MaxOptionalContentConfigurations - 1, "MaxOptionalContentConfigurations");
            if (!adopt && !SameIntents(source.DefaultConfiguration.Intents, destination!.DefaultConfiguration.Intents)) throw Unsupported();
            var groups = Array<PdfOptionalContentGroup>(groupCount);
            int at = 0;
            if (!adopt)
                for (; at < destination!.Groups.Count; at++) { Step(); groups[at] = destination.Groups[at]; }
            for (var i = 0; i < source.Groups.Count; i++)
            {
                Step(); var group = source.Groups[i]; var id = Id(group.Id); var intents = Borrow(group.Intents);
                Temp(128); groups[at++] = new(id, group.Name, intents, group.Usage, true);
            }
            var members = Array<PdfOptionalContentMembership>(memberCount); at = 0;
            if (!adopt)
                for (; at < destination!.Memberships.Count; at++) { Step(); members[at] = destination.Memberships[at]; }
            for (var i = 0; i < source.Memberships.Count; i++)
            {
                Step(); var member = source.Memberships[i]; var id = Id(member.Id); var references = Map(member.GroupIds);
                var expression = member.Expression is null ? null : (PdfOptionalContentExpression)Tree(member.Expression);
                Temp(128); members[at++] = new(id, references, member.Policy, expression, true);
            }
            var importedDefault = Configuration(source.DefaultConfiguration, source, adopt ? DefaultMode.Adopt : DefaultMode.Scoped);
            PdfOptionalContentConfiguration defaults;
            if (adopt) defaults = importedDefault;
            else
            {
                var current = destination!.DefaultConfiguration;
                var on = Join(current.OnGroupIds, importedDefault.OnGroupIds);
                var off = Join(current.OffGroupIds, importedDefault.OffGroupIds);
                var intents = Borrow(current.Intents); var locked = Join(current.LockedGroupIds, importedDefault.LockedGroupIds);
                var applications = Join(current.UsageApplications, importedDefault.UsageApplications);
                var order = Join(current.Order, importedDefault.Order);
                var radio = Join(current.RadioButtonGroups, importedDefault.RadioButtonGroups);
                Temp(384);
                defaults = new(current.Id, current.Name, current.Creator, current.BaseState, on, off, intents,
                    applications, order, radio, locked, current.ListMode, true);
            }
            var configurations = Array<PdfOptionalContentConfiguration>(configurationCount); at = 0;
            if (!adopt)
                for (; at < destination!.Configurations.Count; at++) { Step(); configurations[at] = destination.Configurations[at]; }
            for (var i = 0; i < source.Configurations.Count; i++)
            {
                Step(); var configuration = source.Configurations[i];
                if (!adopt && !SameIntents(configuration.Intents, destination!.DefaultConfiguration.Intents)) throw Unsupported();
                configurations[at++] = Configuration(configuration, source, adopt ? DefaultMode.Native : DefaultMode.Scoped);
            }
            Temp(280); return new(groups, members, defaults, configurations, true);
        }

        private enum DefaultMode { Native, Adopt, Scoped }
        private PdfOptionalContentConfiguration Configuration(PdfOptionalContentConfiguration value,
            PdfOptionalContent source, DefaultMode mode)
        {
            var id = Id(value.Id);
            string[] on, off;
            var state = value.BaseState;
            if (mode == DefaultMode.Scoped && state != PdfOptionalContentBaseState.Unchanged
                || mode == DefaultMode.Adopt && state == PdfOptionalContentBaseState.Off)
            {
                States(value, source.Groups, out on, out off);
                state = mode == DefaultMode.Scoped ? PdfOptionalContentBaseState.Unchanged : PdfOptionalContentBaseState.On;
            }
            else { on = Map(value.OnGroupIds); off = Map(value.OffGroupIds); }
            var intents = Borrow(value.Intents); var locked = Map(value.LockedGroupIds);
            var applications = Array<PdfOptionalContentUsageApplication>(value.UsageApplications.Count);
            for (var i = 0; i < applications.Length; i++)
            {
                Step(); var app = value.UsageApplications[i];
                var references = Map(app.GroupIds); var categories = Borrow(app.Categories, 4);
                var unknown = Borrow(app.UnknownSourceCategories);
                Temp(160);
                applications[i] = new(app.Event, references, categories, true)
                {
                    HasUnknownSourceCategories = app.HasUnknownSourceCategories,
                    UnknownSourceCategories = System.Array.AsReadOnly(unknown)
                };
            }
            var order = Array<PdfOptionalContentOrderNode>(value.Order.Count);
            for (var i = 0; i < order.Length; i++) { Step(); order[i] = (PdfOptionalContentOrderNode)Tree(value.Order[i]); }
            var radio = Array<IReadOnlyList<string>>(value.RadioButtonGroups.Count);
            for (var i = 0; i < radio.Length; i++) { Step(); Temp(32); radio[i] = System.Array.AsReadOnly(Map(value.RadioButtonGroups[i])); }
            Temp(384);
            return new(id, value.Name, value.Creator, state, on, off, intents, applications, order, radio, locked, value.ListMode, true);
        }
        private void States(PdfOptionalContentConfiguration value, IReadOnlyList<PdfOptionalContentGroup> groups,
            out string[] on, out string[] off)
        {
            if (value.BaseState == PdfOptionalContentBaseState.Unchanged) throw Unsupported();
            var states = Array<bool>(groups.Count, 1); int onCount = 0;
            for (var i = 0; i < groups.Count; i++)
            {
                Step(); bool enabled = value.BaseState == PdfOptionalContentBaseState.On;
                bool foundOn = false, foundOff = false;
                for (var j = 0; j < value.OnGroupIds.Count; j++) { Step(); if (Equal(groups[i].Id, value.OnGroupIds[j])) foundOn = true; }
                for (var j = 0; j < value.OffGroupIds.Count; j++) { Step(); if (Equal(groups[i].Id, value.OffGroupIds[j])) foundOff = true; }
                if (foundOn && foundOff) throw Unsupported();
                if (foundOn) enabled = true; if (foundOff) enabled = false;
                states[i] = enabled; if (enabled) onCount++;
            }
            on = Array<string>(onCount); off = Array<string>(groups.Count - onCount);
            for (int i = 0, a = 0, b = 0; i < groups.Count; i++)
            { Step(); var id = Id(groups[i].Id); if (states[i]) on[a++] = id; else off[b++] = id; }
        }
    }
}
