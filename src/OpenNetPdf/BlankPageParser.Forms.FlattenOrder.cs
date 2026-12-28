namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed partial class ImportCopier
    {
        private CopiedFormAnnotationOrder[] formAnnotationOrder = [];

        private async ValueTask CaptureFormAnnotationOrder(FormContext c, SourceNavigationContext pages,
            List<(FormWidget Source, int Occurrence, int Field, CopiedPdfObject Native, FormNode Owner)> widgets)
        {
            c.Reserve(64); var order = new List<CopiedFormAnnotationOrder>();
            var selection = owner.importSelection!;
            for (int occurrence = 0; occurrence < selection.Length; occurrence++)
            {
                c.Node(); int sourcePage = selection[occurrence];
                Value? raw = await c.Get(pages.Pages[sourcePage].Dictionary, "Annots").ConfigureAwait(false);
                if (raw is null) continue;
                if (raw is not Array annotations) throw owner.FormMalformed(c.Origin);
                int linkIndex = 0;
                for (int ordinal = 0; ordinal < annotations.Items.Count; ordinal++)
                {
                    c.Node(); var original = annotations.Items[ordinal];
                    if (await c.Resolve(original).ConfigureAwait(false) is not Dictionary annotation
                        || await c.Get(annotation, "Subtype").ConfigureAwait(false) is not Name subtype) throw owner.FormMalformed(c.Origin);
                    CopiedPdfObject? widget = null; int link = -1;
                    if (owner.Matches(subtype.Bytes, "Widget"))
                    {
                        if (original is not Reference reference) throw owner.FormMalformed(c.Origin);
                        foreach (var candidate in widgets)
                        {
                            c.Work(); if (candidate.Occurrence == occurrence && candidate.Source.Reference == reference)
                            { widget = candidate.Native; break; }
                        }
                        if (widget is null)
                        {
                            bool retired = false;
                            foreach (var node in c.Nodes)
                            {
                                c.Work();
                                if (node.RemoveSanitizationHiddenTextField || node.RemoveSanitizationHiddenChoiceField
                                    || node.RemoveSanitizationHiddenButtonField)
                                    foreach (var ownedWidget in node.Widgets)
                                    {
                                        c.Work();
                                        if (ownedWidget.Reference == reference) { retired = true; break; }
                                    }
                                if (retired) break;
                            }
                            if (retired) continue;
                            throw owner.FormMalformed(c.Origin);
                        }
                    }
                    else if (owner.Matches(subtype.Bytes, "Link"))
                    {
                        // Navigation owns admission/copy of links. Preserve its
                        // exact source-page link ordinal; never infer z-order
                        // from source object numbers or separate output lists.
                        link = linkIndex++;
                    }
                    c.Add(order, new(occurrence, sourcePage, ordinal, widget, link));
                }
            }
            retain(96L + 40L * order.Count); charge(order.Count);
            var result = new CopiedFormAnnotationOrder[order.Count];
            for (int i = 0; i < result.Length; i++) { charge(1); result[i] = order[i]; }
            formAnnotationOrder = result;
        }
    }
}
