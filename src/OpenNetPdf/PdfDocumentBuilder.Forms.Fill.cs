using System.Globalization;

namespace OpenNetPdf;

public sealed partial class PdfDocumentBuilder
{
    // Both public entry points and interchange apply through this unpublished
    // candidate. No owner value/font/resource is changed during preparation.
    private sealed class FormFillPlan
    {
        internal FormLifecycle Lifecycle = null!;
        internal (CopiedPdfObject Object, CopiedPdfValue Value)[] Values = [];
        internal (CopiedPdfBatch Batch, CopiedPdfObject[] Objects, PdfForm Snapshot)[] Batches = [];
        internal (CopiedPdfBatch Batch, long Text, long Appearance, int Nodes)[] Metrics = [];
        internal FontUse[] Uses = [], NewUses = [];
        internal CopiedPdfObject[] CurrentAppearances = [];
        internal StructureAppearanceRemap[] StructureAppearanceRemaps = [];
        internal long Storage, TextUnits, Serial, RetiredStorage;
        internal int ObjectCount, FontCount, FontObjects;
    }
    private sealed record FormFillRequest(int Field, PdfFormFieldUpdate? Update,
        FormButtonStatePlan? Button = null, FormChoiceValuePlan? Choice = null);

    public void FillForm(IReadOnlyList<PdfFormFieldUpdate> updates, PdfFormAppearanceOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(FillForm), cancellationToken, AuthorizationAccess.Fill);
        var plan = StageFormFill(operation, updates, options, cancellationToken);
        CommitFormFill(operation, plan);
    }

    public void RegenerateFormAppearances(PdfFormAppearanceOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        using var operation = PatternOperation.Begin(this, nameof(RegenerateFormAppearances), cancellationToken, AuthorizationAccess.Fill);
        var plan = StageFormFill(operation, null, options, cancellationToken, true);
        CommitFormFill(operation, plan);
    }

    private FormFillPlan StageFormFill(PatternOperation operation, IReadOnlyList<PdfFormFieldUpdate>? updates,
        PdfFormAppearanceOptions? appearanceOptions, CancellationToken token, bool regenerate = false)
    {
        RequireAuthorization(AuthorizationAccess.Fill, operation.Name);
        if (appearanceOptions is { ReplaceNativeAppearance: true } || appearanceOptions?.Styles?.Count > 0)
            RequireAuthorization(AuthorizationAccess.General, operation.Name);
        RequireFormFillStructureCompatibility(operation);
        var c = new FormAppearanceCandidate(this, operation); c.Reserve(4096);
        var a = new FormAuthoringCandidate(this, operation);
        using var typography = new FormTypographyContext(this, c);
        var current = formLifecycle;
        var snapshot = FormSnapshotForOperation();
        var replacements = new List<(CopiedPdfObject Object, CopiedPdfValue Value)>();
        var outputReplacements = new List<(CopiedPdfObject Object, CopiedPdfValue Value)>();
        var additions = new List<(CopiedPdfBatch Batch, CopiedPdfObject Object)>();
        var requested = new List<FormFillRequest>();
        var styles = SnapshotFormAppearanceStyles(c, appearanceOptions is null ? [] : appearanceOptions.Styles);
        bool replace = appearanceOptions?.ReplaceNativeAppearance ?? false;
        long serial = checked(formImportSerial + 1), textUnits = 0;
        var selectedNames = appearanceOptions?.FieldNames;
        if (!regenerate && selectedNames is not null) throw new ArgumentException("Fill selection is supplied by updates.", "options");
        if (!regenerate) ArgumentNullException.ThrowIfNull(updates);
        int count = regenerate ? selectedNames?.Count ?? snapshot?.Fields.Count ?? 0 : updates!.Count;
        RequireCapacity(options.MaxFormFields, count, "MaxFormFields", operation.Name);
        var inputs = c.Array<PdfFormFieldUpdate>(count);
        for (int i = 0; i < count; i++)
        {
            c.Work();
            if (!regenerate) inputs[i] = updates![i] ?? throw BadUpdate();
            else
            {
                string name = selectedNames is null ? snapshot!.Fields[i].FullName : selectedNames[i] ?? throw new ArgumentException("Null field name.", "options");
                int index = FindField(name); var field = snapshot!.Fields[index];
                if (field is not PdfTextFieldInfo text)
                {
                    if (requested.Any(r => { c.Work(); return r.Field == index; })) throw new ArgumentException("Duplicate selected field.", "options");
                    FormButtonStatePlan? button = field is PdfCheckBoxFieldInfo or PdfRadioFieldInfo ? PlanFormButtonStates(c, field, null) : null;
                    FormChoiceValuePlan? choice = field is PdfComboBoxFieldInfo or PdfListBoxFieldInfo ? PrepareFormChoiceValue(c, field, null, true) : null;
                    c.Reserve(128); Add(requested, new(index, null, button, choice)); continue;
                }
                // Private RV/DS presence is not a nonempty current password.
                // An empty public V can regenerate empty artwork without reading
                // or removing the retained private rich metadata.
                if (text.ValueRedacted) throw c.Unsupported();
                c.Reserve(128); inputs[i] = new PdfFormTextUpdate(name, text.Value, text.RichText);
            }
        }
        foreach (var input in inputs)
        {
            if (input is null) continue;
            c.Work(); int index = FindField(input.FullName);
            foreach (var item in requested) { c.Work(); if (item.Field == index) throw regenerate ? new ArgumentException("Duplicate selected field.", "options") : BadUpdate(); }
            var field = snapshot!.Fields[index];
            if ((input, field) is (PdfFormCheckBoxUpdate, PdfCheckBoxFieldInfo) or (PdfFormRadioUpdate, PdfRadioFieldInfo))
            {
                PdfFormFieldUpdate owned;
                string buttonName = CopyFormFillText(c, input.FullName);
                c.Reserve(128);
                if (input is PdfFormCheckBoxUpdate check) owned = new PdfFormCheckBoxUpdate(buttonName, check.State is null ? null : CopyFormFillText(c, check.State));
                else owned = new PdfFormRadioUpdate(buttonName, ((PdfFormRadioUpdate)input).SelectedWidgetIndex);
                var button = PlanFormButtonStates(c, field, owned);
                bool buttonChanged = button.Value != (field is PdfRadioFieldInfo radio ? radio.Value : ((PdfCheckBoxFieldInfo)field).Value);
                RequireFormFieldEditRights(c, field, buttonChanged, regenerate);
                c.Reserve(128); Add(requested, new(index, owned, button)); continue;
            }
            if ((input, field) is (PdfFormComboBoxUpdate, PdfComboBoxFieldInfo) or (PdfFormListBoxUpdate, PdfListBoxFieldInfo))
            {
                string choiceName = CopyFormFillText(c, input.FullName); c.Reserve(128); PdfFormFieldUpdate owned;
                if (input is PdfFormComboBoxUpdate combo) owned = new PdfFormComboBoxUpdate(choiceName, combo.Value is null ? null : CopyFormFillText(c, combo.Value));
                else
                {
                    var list = (PdfFormListBoxUpdate)input; var indexes = c.Array<int>(list.SelectedIndexes.Count, sizeof(int));
                    for (int i = 0; i < indexes.Length; i++) { c.Work(); indexes[i] = list.SelectedIndexes[i]; }
                    c.Reserve(ImportArrayStorage(indexes.Length, sizeof(int)) + 128); owned = new PdfFormListBoxUpdate(choiceName, indexes, list.TopIndex);
                }
                var choice = PrepareFormChoiceValue(c, field, owned, false); c.Reserve(128); Add(requested, new(index, owned, Choice: choice)); continue;
            }
            if (input is not PdfFormTextUpdate text || field is not PdfTextFieldInfo existing)
            {
                if ((input, field) is (PdfFormCheckBoxUpdate, PdfCheckBoxFieldInfo) or (PdfFormRadioUpdate, PdfRadioFieldInfo)
                    or (PdfFormComboBoxUpdate, PdfComboBoxFieldInfo) or (PdfFormListBoxUpdate, PdfListBoxFieldInfo)) throw c.Unsupported();
                throw BadUpdate();
            }
            string name = CopyFormFillText(c, text.FullName);
            string? value = text.Value is null ? null : CopyFormFillText(c, text.Value);
            if ((existing.Flags & PdfFormFieldFlags.Password) != 0 && (!string.IsNullOrEmpty(value) || text.RichText is not null)) throw BadUpdate();
            PdfFormRichText? rich = SnapshotFormFillRichText(c, text.RichText, value, regenerate);
            if (!regenerate && (existing.Flags & PdfFormFieldFlags.RichText) != 0 && value is not null && rich is null)
                throw BadUpdate();
            FormTextLayout.ValidateValue(value, existing.Flags, existing.MaximumLength, regenerate, typography.Budget, BadUpdate, c.Unsupported);
            bool changed = value != existing.Value || existing.ValueRedacted || rich != existing.RichText || existing.RichTextRedacted;
            if (!regenerate && changed && (existing.Flags & PdfFormFieldFlags.ReadOnly) != 0) throw c.Unsupported();
            foreach (var widget in existing.Widgets)
            {
                c.Work();
                if ((widget.Flags & PdfFormWidgetFlags.LockedContents) != 0
                    || (regenerate || !changed) && (widget.Flags & PdfFormWidgetFlags.Locked) != 0) throw c.Unsupported();
            }
            c.Reserve(128); Add(requested, new(index, new PdfFormTextUpdate(name, value, rich)));
        }
        foreach (var style in styles)
        {
            int index = FindField(style.FullName, optionsTarget: true);
            if (!requested.Any(r => { c.Work(); return r.Field == index; })) throw new ArgumentException("Style targets an unselected field.", "options");
            if (style.WidgetIndex is { } widget && (widget < 0 || widget >= snapshot!.Fields[index].Widgets.Count))
                throw new ArgumentOutOfRangeException("options");
        }
        if (requested.Count == 0)
        {
            c.Reserve(256); return new() { Lifecycle = current!, Storage = 0, ObjectCount = copiedObjectCount, Serial = formImportSerial,
                Uses = authoredFormFontUses, FontCount = usedFontCount, FontObjects = usedFontObjectCount };
        }
        if (current is null) throw c.Unsupported();
        var nextParts = c.Array<OwnedFormPart>(current.Parts.Length);
        for (int p = 0; p < current.Parts.Length; p++)
        {
            c.Work(); var part = current.Parts[p];
            var fields = c.Array<PdfFormFieldInfo>(part.Snapshot.Fields.Count);
            var widgets = c.Array<OwnedFormWidget>(part.Widgets.Length);
            for (int w = 0; w < widgets.Length; w++) { c.Work(); widgets[w] = part.Widgets[w]; }
            bool need = false;
            for (int f = 0; f < fields.Length; f++)
            {
                c.Work(); var field = part.Snapshot.Fields[f];
                FormFillRequest? requestForField = null;
                foreach (var request in requested) { c.Work(snapshot!.Fields[request.Field].FullName.Length + field.FullName.Length + 1L); if (snapshot.Fields[request.Field].FullName == field.FullName) requestForField = request; }
                if (requestForField is null)
                {
                    fields[f] = field;
                    foreach (var binding in part.Widgets) { c.Work(); if (binding.Field == f && !FormWidgetKnownCurrent(c, binding.Native, Value)) need = true; }
                    continue;
                }
                if (requestForField.Button is { } buttonPlan)
                {
                    RequireFormFieldEditRights(c, field, buttonPlan.Value != (field is PdfRadioFieldInfo radio ? radio.Value : ((PdfCheckBoxFieldInfo)field).Value), regenerate);
                    if (styles.Any(s => { c.Work(); return s.FullName == field.FullName; })) throw new ArgumentException("Button states do not accept text styles.", "options");
                    var buttonInfos = c.Array<PdfFormWidgetInfo>(field.Widgets.Count); int buttonAt = 0; OwnedFormWidget? selected = null;
                    for (int w = 0; w < widgets.Length; w++)
                    {
                        c.Work(); var binding = widgets[w]; if (binding.Field != f) continue;
                        string state = buttonPlan.AppearanceStates[buttonAt];
                        var ap = BuildFormButtonWidgetAppearances(c, binding, field is PdfRadioFieldInfo, replace, obj => Add(additions, (part.Batch, obj)), token);
                        var next = ReplaceFormEntry(c, Value(binding.Native), "AP", ap);
                        next = ReplaceFormEntry(c, next, "AS", ButtonFillWidgetStateValue(c, binding, state));
                        if (replace) next = CanonicalFormButtonDecoration(c, next, binding.Info.Rotation);
                        Set(binding.Native, next);
                        var output = ReplaceFormEntry(c, Output(binding.Native), "AP", ap);
                        output = ReplaceFormEntry(c, output, "AS", ButtonFillWidgetStateValue(c, binding, state));
                        if (replace) output = CanonicalFormButtonDecoration(c, output, binding.Info.Rotation);
                        SetOutput(binding.Native, output);
                        var info = FormButtonWidgetSnapshot(c, binding.Info, state);
                        buttonInfos[buttonAt++] = info; c.Reserve(64); widgets[w] = new(binding.Page, binding.Native, f, info, binding.Merged);
                        if (state != "Off") selected ??= binding;
                    }
                    if (buttonAt != buttonInfos.Length) throw new InvalidOperationException("Button widget bindings differ.");
                    CopiedPdfValue buttonValue = buttonPlan.Value is null ? NullValue() : buttonPlan.Value == "Off" ? c.Name("Off")
                        : selected is not null ? ButtonFillWidgetStateValue(c, selected, buttonPlan.Value) : throw c.Malformed();
                    foreach (var node in part.Snapshot.Hierarchy)
                    { c.Work(); if (node.IsTerminal && node.FullName == field.FullName) { var native = part.Batch.FormHierarchyObjects[node.Index]; Set(native, ReplaceFormEntry(c, Value(native), "V", buttonValue)); } }
                    c.Reserve(512);
                    fields[f] = field is PdfRadioFieldInfo r
                        ? new PdfRadioFieldInfo(r.HierarchyIndex, r.FullName, r.AlternateName, r.MappingName, (uint)r.Flags, buttonInfos, buttonPlan.Value, r.DefaultValue)
                        : new PdfCheckBoxFieldInfo(field.HierarchyIndex, field.FullName, field.AlternateName, field.MappingName, (uint)field.Flags, buttonInfos, buttonPlan.Value, ((PdfCheckBoxFieldInfo)field).DefaultValue);
                    continue;
                }
                if (field is PdfPushButtonFieldInfo or PdfUnsignedSignatureFieldInfo)
                {
                    RequireFormFieldEditRights(c, field, false, true);
                    var inertInfos = c.Array<PdfFormWidgetInfo>(field.Widgets.Count); int inertAt = 0;
                    for (int w = 0; w < widgets.Length; w++)
                    {
                        c.Work(); var binding = widgets[w]; if (binding.Field != f) continue;
                        var appearance = FindStyle(field.FullName, inertAt) ?? FindStyle(field.FullName, null);
                        long captionUnits = 0;
                        var ap = field is PdfUnsignedSignatureFieldInfo
                            ? BuildFormUnsignedSignatureAppearances(c, binding, replace, obj => obj.FormAppearanceCanonical, obj => Add(additions, (part.Batch, obj)))
                            : BuildFormPushButtonAppearances(c, binding, replace, (caption, native) =>
                            {
                                if (caption.Length == 0 && appearance?.TextStyle is null) return GenerateFormButtonAppearance(c, binding.Info, false, false);
                                var style = appearance?.TextStyle ?? throw c.Unsupported();
                                var captionAppearance = EffectiveFormAppearance(c, appearance!, style, field.FullName,
                                    caption != (binding.Info.Caption ?? ""));
                                c.Reserve(512); var view = new PdfTextFieldInfo(field.HierarchyIndex, field.FullName, null, null, 0, [], caption, null, null, null, [], PdfFormQuadding.Center);
                                bool shaped = UsesFormTypography(view, caption, style, captionAppearance); byte[] fontDa = BindStyle(part, style, shaped);
                                var reference = BoundFontReference(part, fontDa); var use = a.FontUses.First(u => { c.Work(); return u.Shaped == shaped && ReferenceEquals(u.Font, style.Font); });
                                FormPlainTextAppearancePlan planned;
                                if (shaped)
                                {
                                    var fontPlan = typography.Prepare(captionAppearance, style, caption, font =>
                                    { c.Reserve(128); byte[] fd = BindStyle(part, new(font, style.FontSize, style.Red, style.Green, style.Blue), true); return (a.FontUses.First(u => { c.Work(); return u.Shaped && ReferenceEquals(u.Font, font); }), BoundFontReference(part, fd)); });
                                    planned = PlanFormTypographyAppearance(c, typography, fontPlan, binding.Page, binding.Info, PdfFormQuadding.Center, caption, 0, null, native, replace, token);
                                }
                                else planned = PlanFormPlainTextAppearance(c, binding.Page, binding.Info, style, PdfFormQuadding.Center, caption, use, reference, native, replace, token);
                                captionUnits = checked(captionUnits + planned.TextUnits); return planned.Appearance;
                            }, obj => Add(additions, (part.Batch, obj)));
                        textUnits = checked(textUnits + captionUnits);
                        var next = ReplaceFormEntry(c, Value(binding.Native), "AP", ap); var output = ReplaceFormEntry(c, Output(binding.Native), "AP", ap);
                        if (replace)
                        {
                            next = CanonicalFormWidgetDecoration(c, next, binding.Info.Rotation); output = CanonicalFormWidgetDecoration(c, output, binding.Info.Rotation);
                            if (field is PdfPushButtonFieldInfo)
                            {
                                next = PreservePushCaptions(next); output = PreservePushCaptions(output);
                                CopiedPdfValue PreservePushCaptions(CopiedPdfValue value)
                                {
                                    var mk = FormAppearanceResolve(c, FormEntry(value, "MK")!);
                                    if (binding.Info.Caption is { } normal) mk = ReplaceFormEntry(c, mk, "CA", TextValue(normal));
                                    if (binding.Info.RolloverCaption is { } rollover) mk = ReplaceFormEntry(c, mk, "RC", TextValue(rollover));
                                    if (binding.Info.DownCaption is { } down) mk = ReplaceFormEntry(c, mk, "AC", TextValue(down));
                                    return ReplaceFormEntry(c, value, "MK", mk);
                                }
                            }
                        }
                        Set(binding.Native, next); SetOutput(binding.Native, output);
                        var oldInfo = binding.Info; c.Reserve(512);
                        var info = new PdfFormWidgetInfo(oldInfo.PageIndex, oldInfo.Rectangle, oldInfo.Flags, oldInfo.Rotation, null, [], true, false,
                            oldInfo.Caption, oldInfo.RolloverCaption, oldInfo.DownCaption, oldInfo.OnStateName, oldInfo.ExportValue, oldInfo.OptionalContentId);
                        inertInfos[inertAt++] = info; c.Reserve(64); widgets[w] = new(binding.Page, binding.Native, f, info, binding.Merged);
                    }
                    fields[f] = FormSnapshotProjection.Field(field, field.HierarchyIndex, field.FullName, inertInfos, c.Reserve, c.Work); continue;
                }
                var choicePlan = requestForField.Choice;
                PdfFormTextUpdate update;
                PdfTextFieldInfo text;
                if (choicePlan is not null)
                {
                    c.Reserve(768); string? display = field is PdfListBoxFieldInfo list ? PrepareFormChoiceLabels(c, list.Options) : choicePlan.ComboValue;
                    var appearance = field is PdfListBoxFieldInfo l ? l.DefaultAppearance : ((PdfComboBoxFieldInfo)field).DefaultAppearance;
                    var alignment = field is PdfListBoxFieldInfo ll ? ll.Quadding : ((PdfComboBoxFieldInfo)field).Quadding;
                    text = new(field.HierarchyIndex, field.FullName, field.AlternateName, field.MappingName, 0, [], display, null, null, null, CopyBytes(appearance), alignment);
                    update = new(field.FullName, display);
                }
                else { update = requestForField.Update as PdfFormTextUpdate ?? throw c.Unsupported(); text = (PdfTextFieldInfo)field; }
                var defaultAppearance = FindStyle(field.FullName, null);
                var retainedStyle = InferFormFillStyle(c, part, text);
                var defaultStyle = defaultAppearance?.TextStyle ?? retainedStyle;
                if (defaultStyle is null && field.Widgets.Count != 0) { defaultAppearance = FindStyle(field.FullName, 0); defaultStyle = defaultAppearance?.TextStyle; }
                byte[] da = CopyBytes(text.DefaultAppearance);
                FormRichTypographyPlan? defaultRichPlan = null;
                if (update.RichText is not null && defaultStyle is not null && field.Widgets.Count != 0)
                {
                    defaultAppearance = EffectiveFormAppearance(c, defaultAppearance, defaultStyle, field.FullName);
                    defaultRichPlan = PrepareRich(defaultAppearance, defaultStyle);
                }
                c.Work(update.Value?.Length ?? 0);
                if (defaultStyle is not null) da = BindStyle(part, defaultStyle, field.Widgets.Count == 0 && update.RichText is not null
                    ? defaultStyle.Font.Unicode is not null || defaultStyle.Font.Options.EmbeddingMode == PdfFontEmbeddingMode.Subset
                    : defaultRichPlan is not null ? !defaultRichPlan.Basic : choicePlan?.IsList == true || UsesFormTypography(text, update.Value ?? "", defaultStyle, defaultAppearance));
                var infos = c.Array<PdfFormWidgetInfo>(field.Widgets.Count);
                int at = 0;
                for (int w = 0; w < widgets.Length; w++)
                {
                    c.Work(); var binding = widgets[w]; if (binding.Field != f) continue;
                    var widgetAppearance = FindStyle(field.FullName, at);
                    var style = widgetAppearance is null ? defaultStyle : widgetAppearance.TextStyle ?? retainedStyle;
                    if (style is null) throw c.Unsupported();
                    widgetAppearance ??= defaultAppearance;
                    FormRichTypographyPlan? richPlan = null;
                    if (update.RichText is not null)
                    {
                        RequireFormRichAppearanceDesign(c, binding, retainedStyle is not null, replace);
                        widgetAppearance = EffectiveFormAppearance(c, widgetAppearance, style, field.FullName);
                        richPlan = ReferenceEquals(widgetAppearance, defaultAppearance) ? defaultRichPlan : PrepareRich(widgetAppearance, style);
                        richPlan ??= PrepareRich(widgetAppearance, style);
                    }
                    c.Work(update.Value?.Length ?? 0);
                    bool shaped = richPlan is not null ? !richPlan.Basic : choicePlan?.IsList == true || UsesFormTypography(text, update.Value ?? "", style, widgetAppearance);
                    byte[] widgetDa = BindStyle(part, style, shaped);
                    var reference = BoundFontReference(part, widgetDa);
                    FontUse use = a.FontUses.First(u => { c.Work(); return u.Shaped == shaped && ReferenceEquals(u.Font, style.Font); });
                    FormTypographyPlan? typographyPlan = null;
                    if (shaped && richPlan is null)
                    {
                        if (widgetAppearance is null) { c.Reserve(256); widgetAppearance = new(field.FullName) { TextStyle = style }; }
                        typographyPlan = typography.Prepare(widgetAppearance, style, update.Value ?? "", font =>
                        {
                            c.Reserve(128); var fontStyle = new PdfFormTextStyle(font, style.FontSize, style.Red, style.Green, style.Blue);
                            byte[] fontDa = BindStyle(part, fontStyle, true);
                            var fontUse = a.FontUses.First(u => { c.Work(); return u.Shaped && ReferenceEquals(u.Font, font); });
                            return (fontUse, BoundFontReference(part, fontDa));
                        });
                    }
                    var old = Value(binding.Native);
                    var ap = BuildFormTextWidgetAppearances(c, binding, style, text.Quadding, update.Value ?? "", use, reference, replace,
                        obj => Add(additions, (part.Batch, obj)), token, ref textUnits, typography, typographyPlan, text.Flags, text.MaximumLength,
                        richPlan is not null ? native => PlanFormRichAppearance(c, typography, richPlan, binding, native, replace, token)
                            : choicePlan?.IsList == true ? native => PlanFormListAppearance(c, typography, typographyPlan!, binding, (PdfListBoxFieldInfo)field, choicePlan, native, replace, token) : null);
                    var next = ReplaceFormEntry(c, old, "AP", ap);
                    // A pure widget's style belongs in its AP resources. Adding
                    // DA would turn it into an unnamed field representation and
                    // change ownership of noninherited Opt/RV/DS semantics.
                    if (binding.Merged) next = ReplaceFormEntry(c, next, "DA", ByteValue(widgetDa));
                    if (replace) next = CanonicalFormWidgetDecoration(c, next, binding.Info.Rotation);
                    Set(binding.Native, next);
                    var output = Output(binding.Native);
                    output = ReplaceFormEntry(c, output, "AP", ap);
                    if (binding.Merged) output = ReplaceFormEntry(c, output, "DA", ByteValue(widgetDa));
                    if (replace) output = CanonicalFormWidgetDecoration(c, output, binding.Info.Rotation);
                    SetOutput(binding.Native, output);
                    c.Reserve(512);
                    var oldInfo = binding.Info;
                    var info = new PdfFormWidgetInfo(oldInfo.PageIndex, oldInfo.Rectangle, oldInfo.Flags, oldInfo.Rotation,
                        replace ? null : oldInfo.AppearanceState, replace ? [] : CopyStrings(oldInfo.NormalAppearanceStates), true,
                        !replace && oldInfo.NormalAppearanceIsStateDictionary, oldInfo.Caption, oldInfo.RolloverCaption,
                        oldInfo.DownCaption, oldInfo.OnStateName, oldInfo.ExportValue, oldInfo.OptionalContentId);
                    infos[at++] = info; c.Reserve(64); widgets[w] = new(binding.Page, binding.Native, f, info, binding.Merged);
                }
                if (at != infos.Length) throw new InvalidOperationException("Form widget bindings differ from their snapshot.");
                bool richTextRedacted = false;
                foreach (var node in part.Snapshot.Hierarchy)
                {
                    c.Work(node.FullName.Length + field.FullName.Length + 1L); if (!node.IsTerminal || node.FullName != field.FullName) continue;
                    var native = part.Batch.FormHierarchyObjects[node.Index];
                    var value = ReplaceFormEntry(c, Value(native), "V", choicePlan is null ? update.Value is null ? NullValue() : TextValue(update.Value) : ChoiceNativeValue(choicePlan));
                    if (choicePlan is null && !regenerate)
                    {
                        value = ReplaceFormEntry(c, value, "RV", update.RichText is null ? null : TextValue(update.RichText.Xml));
                        if (update.RichText is not null)
                        {
                            value = ReplaceFormEntry(c, value, "DS", TextValue(update.RichText.DefaultStyle));
                        }
                    }
                    if (choicePlan?.IsList == true)
                    {
                        CopiedPdfValue? indexes = null;
                        if (choicePlan.SelectedIndexes.Length != 0)
                        { var items = c.Array<CopiedPdfValue>(choicePlan.SelectedIndexes.Length); for (int i = 0; i < items.Length; i++) items[i] = c.Number(choicePlan.SelectedIndexes[i]); c.Reserve(128); indexes = new(CopiedPdfKind.Array, items: items); }
                        value = ReplaceFormEntry(c, value, "I", indexes); value = ReplaceFormEntry(c, value, "TI", c.Number(choicePlan.TopIndex));
                    }
                    value = ReplaceFormEntry(c, value, "DA", ByteValue(da)); Set(native, value);
                    if ((text.Flags & PdfFormFieldFlags.Password) != 0)
                    {
                        var rv = FormEntry(value, "RV"); var ds = FormEntry(value, "DS");
                        richTextRedacted |= rv is not null && FormAppearanceResolve(c, rv).Kind != CopiedPdfKind.Null
                            || ds is not null && FormAppearanceResolve(c, ds).Kind != CopiedPdfKind.Null;
                    }
                }
                c.Reserve(512); fields[f] = choicePlan is not null ? SnapshotFormChoiceValue(c, field, choicePlan, infos, da) : new PdfTextFieldInfo(text.HierarchyIndex, text.FullName, text.AlternateName, text.MappingName,
                    (uint)text.Flags, infos, update.Value, text.DefaultValue, text.MaximumLength, update.RichText, da, text.Quadding,
                    false, text.DefaultValueRedacted, richTextRedacted);
                FormRichTypographyPlan PrepareRich(PdfFormAppearanceStyle appearance, PdfFormTextStyle style)
                {
                    var literal = PrepareFormRichStylePlan(c, update.RichText!, update.Value, appearance, regenerate, true, text.Quadding);
                    return PrepareFormRichTypography(c, typography, literal, appearance, (font, shaped) =>
                    { c.Reserve(128); byte[] fd = BindStyle(part, new(font, style.FontSize, style.Red, style.Green, style.Blue), shaped); return (a.FontUses.First(u => { c.Work(); return u.Shaped == shaped && ReferenceEquals(u.Font, font); }), BoundFontReference(part, fd)); });
                }
            }
            c.Reserve(256); var partSnapshot = new PdfForm(fields, CopyHierarchy(part.Snapshot.Hierarchy), need, part.Snapshot.SignatureFlags);
            c.Reserve(128); nextParts[p] = part with { Snapshot = partSnapshot, Widgets = widgets };
            var root = part.Batch.FormRoot!.Target!;
            Set(root, ReplaceFormEntry(c, Value(root), "NeedAppearances", Boolean(need)));
        }
        var destination = c.Array<Page>(pageCount); for (int i = 0; i < destination.Length; i++) { c.Work(); destination[i] = pages[i]; }
        var lifecycle = StageFormLifecycle(nextParts, destination, c.Reserve, c.Work, operation.Name,
            candidateValue: Value, candidateOutput: Output);
        var metrics = c.Array<(CopiedPdfBatch, long, long, int)>(nextParts.Length, 32);
        var reachable = new List<CopiedPdfObject>();
        long retainedText = 0, retainedAppearance = 0, retainedNodes = 0;
        for (int p = 0; p < nextParts.Length; p++)
        {
            var part = nextParts[p];
            var totals = MeasureFormFillGraph(c, part.Batch.FormRoot!, Value, obj =>
            { if (!reachable.Any(o => { c.Work(); return ReferenceEquals(o, obj); })) Add(reachable, obj); }, token);
            retainedText = checked(retainedText + totals.Text); retainedAppearance = checked(retainedAppearance + totals.Appearance); retainedNodes = checked(retainedNodes + totals.Nodes);
            metrics[p] = (part.Batch, totals.Text, totals.Appearance, checked((int)totals.Nodes));
        }
        RequireCapacity(options.MaxFormTextBytes, retainedText, "MaxFormTextBytes", operation.Name);
        var normalStructureAppearanceRemaps = StageGeneratedWidgetNormalAppearanceRemaps(c, Output,
            operation.Name, token, ref retainedAppearance);
        var alternateStructureAppearanceRemaps = StageGeneratedWidgetAlternateAppearanceRemaps(c, Output,
            operation.Name, token, ref retainedAppearance);
        var structureAppearanceRemaps = c.Array<StructureAppearanceRemap>(
            checked(normalStructureAppearanceRemaps.Length + alternateStructureAppearanceRemaps.Length), 24);
        int structureAppearanceRemapAt = 0;
        foreach (var remap in normalStructureAppearanceRemaps) { c.Work(); structureAppearanceRemaps[structureAppearanceRemapAt++] = remap; }
        foreach (var remap in alternateStructureAppearanceRemaps) { c.Work(); structureAppearanceRemaps[structureAppearanceRemapAt++] = remap; }
        RequireCapacity(options.MaxFormAppearanceBytes, retainedAppearance, "MaxFormAppearanceBytes", operation.Name);
        RequireCapacity(options.MaxFormNodes, retainedNodes, "MaxFormNodes", operation.Name);
        // Flattened APs are ordinary page roots. They keep their actual glyph
        // recipes and resources alive independently of the remaining form graph.
        if (annotationOwnerActive)
        {
            var livePages = c.Array<Page>(pageCount, IntPtr.Size); for (int p = 0; p < pageCount; p++) { c.Work(); livePages[p] = pages[p]; }
            var ordinary = CollectRemovalPaintedClosure(livePages, c.Work, c.Reserve, c.Release);
            for (int i = 0; i < ordinary.Count; i++) { c.Work(); PaintedRoot(ordinary.Objects[i]); }
        }
        for (int page = 0; page < pageCount; page++)
            for (var stamp = pages[page].Stamps; stamp is not null; stamp = stamp.Next)
            {
                c.Work(); if (stamp.FlattenPaint is not { } paint) continue;
                _ = MeasureFormFillGraph(c, paint.AppearanceReference, Value, PaintedRoot, token);
                if (paint.Membership is { } membership) _ = MeasureFormFillGraph(c, membership, Value, PaintedRoot, token);
            }
        var batches = c.Array<(CopiedPdfBatch, CopiedPdfObject[], PdfForm)>(nextParts.Length, 32);
        long objectCount = copiedObjectCount, retiredStorage = 0;
        for (int p = 0; p < nextParts.Length; p++)
        {
            var part = nextParts[p]; int extra = 0, retired = 0;
            foreach (var addition in additions) { c.Work(); if (ReferenceEquals(addition.Batch, part.Batch)) extra++; }
            foreach (var obj in part.Batch.Objects) if (Retire(obj)) { retired++; retiredStorage = checked(retiredStorage + obj.FormAppearanceStorage); }
            var objects = c.Array<CopiedPdfObject>(checked(part.Batch.Objects.Length + extra - retired)); int at = 0;
            foreach (var obj in part.Batch.Objects) { c.Work(); if (!Retire(obj)) objects[at++] = obj; }
            foreach (var addition in additions) if (ReferenceEquals(addition.Batch, part.Batch)) { c.Work(); objects[at++] = addition.Object; }
            objectCount = checked(objectCount + extra - retired); batches[p] = (part.Batch, objects, part.Snapshot);
        }
        var allUses = new List<FontUse>(); foreach (var use in authoredFormFontUses) Add(allUses, use);
        foreach (var use in a.FontUses) if (!allUses.Any(u => { c.Work(); return ReferenceEquals(u, use); })) Add(allUses, use);
        foreach (var obj in reachable)
        {
            c.Work(); if (obj.FormParagraphRecipe is FormParagraphAppearance recipe)
                foreach (var use in recipe.Paint.Uses) { c.Work(); if (!allUses.Any(u => { c.Work(); return ReferenceEquals(u, use); })) Add(allUses, use); }
            if (obj.FormFont is not { } font) continue;
            for (var use = usedFonts; use is not null; use = use.Next)
            { c.Work(); if (use.Shaped != obj.FormFontShaped || !ReferenceEquals(use.Font, font)) continue; if (!allUses.Any(u => { c.Work(); return ReferenceEquals(u, use); })) Add(allUses, use); break; }
        }
        var uses = CopyList(allUses); var newUses = CopyList(a.NewFontUses);
        PreflightFormEncodings(c, typography, uses, reachable);
        long fontObjects = 0; foreach (var use in newUses) { c.Work(); fontObjects += FontObjectCount(use.Font); }
        RequireCapacity(options.MaxFonts, (long)usedFontCount + copiedFontCount + newUses.Length, "MaxFonts", operation.Name);
        RequireCapacity(options.MaxIndirectObjects, 2L + pageCount + contentPageCount + usedFontObjectCount + fontObjects + usedImageObjectCount + objectCount + ScaleObjectCount,
            "MaxIndirectObjects", operation.Name);
        RequireCapacity(options.MaxLifetimeTextCodeUnits - lifetimeTextUnits, textUnits, "MaxLifetimeTextCodeUnits", operation.Name);
        c.DropCffInk();
        typography.Dispose();
        if (annotationOwnerActive)
        {
            using var annotationBudget = PatternOperation.Borrow(this, operation.Name, c.Work, c.Reserve, c.Release, operation.Check);
            MeasureAnnotationCandidate(new(this, annotationBudget), token: token, valueResolver: Value);
        }
        c.Reserve(256); return new() { Lifecycle = lifecycle, Values = CopyList(replacements), Batches = batches, Metrics = metrics, RetiredStorage = retiredStorage,
            Uses = uses, NewUses = newUses, CurrentAppearances = CopyList(c.CurrentAppearances), Storage = checked(c.Storage + a.Storage), TextUnits = textUnits,
            StructureAppearanceRemaps = structureAppearanceRemaps,
            ObjectCount = checked((int)objectCount), Serial = serial, FontCount = checked(usedFontCount + newUses.Length),
            FontObjects = checked(usedFontObjectCount + (int)fontObjects) };

        ArgumentException BadUpdate() => new("Invalid form field update.", "updates");
        bool Retire(CopiedPdfObject obj) { c.Work(); return obj.FormAppearanceCurrent && !reachable.Any(o => { c.Work(); return ReferenceEquals(o, obj); }); }
        void PaintedRoot(CopiedPdfObject obj) { if (!reachable.Any(o => { c.Work(); return ReferenceEquals(o, obj); })) Add(reachable, obj); }
        int FindField(string name, bool optionsTarget = false)
        {
            if (snapshot is not null) for (int i = 0; i < snapshot.Fields.Count; i++) { c.Work(name.Length + 1L); if (snapshot.Fields[i].FullName == name) return i; }
            throw regenerate || optionsTarget ? new ArgumentException("Unknown form field.", "options") : BadUpdate();
        }
        void Add<T>(List<T> list, T item) { if (list.Count == list.Capacity) { int capacity = checked(Math.Max(4, list.Capacity * 2)); c.Reserve(ImportArrayStorage(capacity, 32)); list.Capacity = capacity; } c.Work(); list.Add(item); }
        T[] CopyList<T>(List<T> list) { var array = c.Array<T>(list.Count, 32); for (int i = 0; i < array.Length; i++) { c.Work(); array[i] = list[i]; } return array; }
        byte[] CopyBytes(IReadOnlyList<byte> bytes) { var result = c.Array<byte>(bytes.Count, 1); for (int i = 0; i < result.Length; i++) { c.Work(); result[i] = bytes[i]; } return result; }
        string[] CopyStrings(IReadOnlyList<string> strings) { var result = c.Array<string>(strings.Count, IntPtr.Size); for (int i = 0; i < result.Length; i++) { c.Work(); result[i] = strings[i]; } return result; }
        PdfFormHierarchyNode[] CopyHierarchy(IReadOnlyList<PdfFormHierarchyNode> nodes) { var result = c.Array<PdfFormHierarchyNode>(nodes.Count, IntPtr.Size); for (int i = 0; i < result.Length; i++) { c.Work(); result[i] = nodes[i]; } return result; }
        CopiedPdfValue Value(CopiedPdfObject obj) { foreach (var pair in replacements) { c.Work(); if (ReferenceEquals(pair.Object, obj)) return pair.Value; } return obj.Value; }
        CopiedPdfValue Output(CopiedPdfObject obj) { foreach (var pair in outputReplacements) { c.Work(); if (ReferenceEquals(pair.Object, obj)) return pair.Value; } return obj.FormOutputValue ?? Value(obj); }
        void Put(List<(CopiedPdfObject Object, CopiedPdfValue Value)> list, CopiedPdfObject obj, CopiedPdfValue value) { for (int i = 0; i < list.Count; i++) { c.Work(); if (ReferenceEquals(list[i].Object, obj)) { list[i] = (obj, value); return; } } Add(list, (obj, value)); }
        void Set(CopiedPdfObject obj, CopiedPdfValue value) => Put(replacements, obj, value);
        void SetOutput(CopiedPdfObject obj, CopiedPdfValue value) => Put(outputReplacements, obj, value);
        CopiedPdfValue ByteValue(byte[] bytes) { c.Node(); c.Reserve(128); return new(CopiedPdfKind.String, bytes: bytes); }
        CopiedPdfValue NullValue() { c.Node(); c.Reserve(128); return new(CopiedPdfKind.Null); }
        CopiedPdfValue Boolean(bool value) { c.Node(); c.Reserve(128); return new(CopiedPdfKind.Boolean, integer: value ? 1 : 0); }
        CopiedPdfValue TextValue(string value) { var bytes = c.Array<byte>(checked(2 + 2 * value.Length), 1); bytes[0] = 254; bytes[1] = 255; for (int i = 0; i < value.Length; i++) { c.Work(); bytes[2 + 2 * i] = (byte)(value[i] >> 8); bytes[3 + 2 * i] = (byte)value[i]; } c.Text(bytes.Length); return ByteValue(bytes); }
        CopiedPdfValue? ChoiceNativeValue(FormChoiceValuePlan choice)
        {
            if (!choice.IsList) return choice.ComboValue is null ? null : TextValue(choice.ComboValue);
            if (choice.ListValue is null || choice.ListValue.Length == 0) return null;
            if (choice.ListValue.Length == 1) return TextValue(choice.ListValue[0]);
            var values = c.Array<CopiedPdfValue>(choice.ListValue.Length); for (int i = 0; i < values.Length; i++) values[i] = TextValue(choice.ListValue[i]);
            c.Reserve(128); return new(CopiedPdfKind.Array, items: values);
        }
        PdfFormAppearanceStyle? FindStyle(string name, int? widget) { foreach (var style in styles) { c.Work(style.FullName.Length + name.Length + 1L); if (style.FullName == name && style.WidgetIndex == widget) return style; } return null; }
        byte[] BindStyle(OwnedFormPart part, PdfFormTextStyle style, bool shaped = false)
        {
            if (!shaped) BuildAuthoredDefaultAppearance(a, style);
            else
            {
                _ = typography.Metadata(style.Font);
                bool staged = a.FontUses.Any(u => { c.Work(); return u.Shaped && ReferenceEquals(u.Font, style.Font); });
                if (!staged)
                {
                    FontUse? use = null;
                    for (var existing = usedFonts; existing is not null; existing = existing.Next) { c.Work(); if (existing.Shaped && ReferenceEquals(existing.Font, style.Font)) { use = existing; break; } }
                    if (use is null) { a.Reserve(256); a.PersistentFontStorage += 256; use = new(style.Font, 0) { Shaped = true }; a.Add(a.NewFontUses, use); }
                    a.Add(a.FontUses, use); a.Node(); a.Reserve(128); var proxy = a.Object(new(CopiedPdfKind.Null));
                    proxy.FormFont = style.Font; proxy.FormFontShaped = true; a.Add(a.FontReferences, a.Ref(proxy));
                }
            }
            int fontIndex = a.FontUses.FindIndex(u => { c.Work(); return u.Shaped == shaped && ReferenceEquals(u.Font, style.Font); });
            var root = part.Batch.FormRoot!.Target!; var rootValue = Value(root);
            var dr = FormEntry(rootValue, "DR"); var fontMap = dr is null ? null : FormEntry(FormAppearanceResolve(c, dr), "Font");
            if (fontMap is not null) fontMap = FormAppearanceResolve(c, fontMap);
            string? key = null;
            if (fontMap is not null) foreach (var entry in fontMap.Entries) { c.Work(); if (entry.Value.Target?.FormFont is { } font && entry.Value.Target.FormFontShaped == shaped && ReferenceEquals(font, style.Font)) { c.Reserve(128 + 2L * entry.Name.Length); key = System.Text.Encoding.ASCII.GetString(entry.Name); break; } }
            if (key is null)
            {
                int partIndex = -1;
                for (int i = 0; i < current!.Parts.Length; i++) { c.Work(); if (ReferenceEquals(current.Parts[i], part)) { partIndex = i; break; } }
                if (partIndex < 0) throw new InvalidOperationException("A form part lost its owner.");
                c.Reserve(256); key = "FM" + serial.ToString(CultureInfo.InvariantCulture) + "P" + partIndex.ToString(CultureInfo.InvariantCulture) + "F" + fontIndex.ToString(CultureInfo.InvariantCulture);
                if (fontMap is not null && FormEntry(fontMap, key) is not null) throw c.Malformed();
                var reference = a.FontReferences[fontIndex]; var proxy = reference.Target!;
                if (!additions.Any(x => { c.Work(); return ReferenceEquals(x.Object, proxy); })) Add(additions, (part.Batch, proxy));
                var entries = c.Array<CopiedPdfEntry>((fontMap?.Entries.Length ?? 0) + 1, 24);
                if (fontMap is not null) for (int i = 0; i < fontMap.Entries.Length; i++) { c.Work(); entries[i] = fontMap.Entries[i]; }
                entries[^1] = c.Entry(key, reference);
                var resources = dr is null ? c.Dictionary([]) : FormAppearanceResolve(c, dr);
                resources = ReplaceFormEntry(c, resources, "Font", c.Dictionary(entries));
                Set(root, ReplaceFormEntry(c, rootValue, "DR", resources));
            }
            c.Reserve(512); string da = SerializedMetric(style.Red).ToString(CultureInfo.InvariantCulture) + " " + SerializedMetric(style.Green).ToString(CultureInfo.InvariantCulture) + " " + SerializedMetric(style.Blue).ToString(CultureInfo.InvariantCulture) + " rg /" + key + " " + SerializedMetric(style.FontSize).ToString(CultureInfo.InvariantCulture) + " Tf";
            c.Appearance(da.Length); return c.Ascii(da);
        }
        CopiedPdfValue BoundFontReference(OwnedFormPart part, byte[] da)
        {
            int slash = Array.IndexOf(da, (byte)'/'), end = slash + 1; while (end < da.Length && da[end] != ' ') { c.Work(); end++; }
            c.Reserve(128 + 2L * (end - slash)); string name = System.Text.Encoding.ASCII.GetString(da, slash + 1, end - slash - 1);
            var dr = FormAppearanceResolve(c, FormEntry(Value(part.Batch.FormRoot!.Target!), "DR")!);
            return FormEntry(FormAppearanceResolve(c, FormEntry(dr, "Font")!), name) ?? throw c.Malformed();
        }
    }

    private void CommitFormFill(PatternOperation operation, FormFillPlan plan, PatternOperation? owningOperation = null,
        PlaintextRetirementPlan? plaintext = null, bool plaintextPrepared = false, bool deferPlaintextRetirement = false)
    {
        if(!plaintextPrepared)plaintext=StagePlaintextRetirement(operation.Reserve,operation.Release,operation.Charge,
            valueFor:Value,outputFor:Output);
        operation.CommitRetained(plan.Storage+(plaintext?.Storage??0));
        owningOperation?.CommitRetained(plan.Storage+(plaintext?.Storage??0));
        foreach (var appearance in plan.CurrentAppearances) appearance.FormAppearanceCurrent = true;
        foreach (var remap in plan.StructureAppearanceRemaps)
        {
            remap.Scope.Stream = remap.Stream;
            if (remap.Scope.AppearanceItem is { } item) item.Stream = remap.Stream;
        }
        foreach (var value in plan.Values) value.Object.Value = value.Value;
        foreach (var batch in plan.Batches) { batch.Batch.Objects = batch.Objects; batch.Batch.FormSnapshot = batch.Snapshot; }
        foreach (var metric in plan.Metrics) { metric.Batch.FormTextBytes = metric.Text; metric.Batch.FormAppearanceBytes = metric.Appearance; metric.Batch.FormNodes = metric.Nodes; }
        if (plan.NewUses.Length != 0)
        {
            for (int i = 0; i < plan.NewUses.Length; i++) { var use = plan.NewUses[i]; use.Id = usedFontCount + i + 1; use.Next = i + 1 < plan.NewUses.Length ? plan.NewUses[i + 1] : null; }
            if (lastUsedFont is null) usedFonts = plan.NewUses[0]; else lastUsedFont.Next = plan.NewUses[0]; lastUsedFont = plan.NewUses[^1];
        }
        usedFontCount = plan.FontCount; usedFontObjectCount = plan.FontObjects; authoredFormFontUses = plan.Uses;
        formFontsRequireResourceSave |= plan.Uses.Length != 0;
        copiedObjectCount = plan.ObjectCount; lifetimeTextUnits += plan.TextUnits; formImportSerial = plan.Serial;
        if (plan.Lifecycle is not null && !ReferenceEquals(plan.Lifecycle, formLifecycle)) PublishFormLifecycle(plan.Lifecycle);
        liveStorage -= plan.RetiredStorage;
        if (plan.Values.Length != 0 || plan.Batches.Length != 0 || plan.CurrentAppearances.Length != 0)
            InvalidateStructureAuthoringClaim();
        if(!deferPlaintextRetirement)plaintext?.Apply();

        CopiedPdfValue? Value(CopiedPdfObject obj)
        {
            if(plan.Lifecycle is { } lifecycle)foreach(var item in lifecycle.Values)
            {operation.Charge(1);if(ReferenceEquals(item.Object,obj))return item.Value;}
            foreach(var item in plan.Values){operation.Charge(1);if(ReferenceEquals(item.Object,obj))return item.Value;}
            return obj.Value;
        }
        CopiedPdfValue? Output(CopiedPdfObject obj)
        {
            if(plan.Lifecycle is { } lifecycle)foreach(var item in lifecycle.Outputs)
            {operation.Charge(1);if(ReferenceEquals(item.Object,obj))return item.Output;}
            return obj.FormOutputValue;
        }
    }
}
