namespace PdfLibrary;

public sealed partial class PdfDocumentBuilder
{
    private static void RequireFormFieldEditRights(FormAppearanceCandidate c, PdfFormFieldInfo field, bool changed, bool regenerate)
    {
        if (!regenerate && changed && (field.Flags & PdfFormFieldFlags.ReadOnly) != 0) throw c.Unsupported();
        foreach (var widget in field.Widgets)
        {
            c.Work();
            if ((widget.Flags & PdfFormWidgetFlags.LockedContents) != 0
                || (regenerate || !changed) && (widget.Flags & PdfFormWidgetFlags.Locked) != 0) throw c.Unsupported();
        }
    }

    private PdfFormWidgetInfo FormButtonWidgetSnapshot(FormAppearanceCandidate c, PdfFormWidgetInfo info, string state)
    {
        c.Reserve(640); var names = c.Array<string>(2, IntPtr.Size); names[0] = "Off"; names[1] = info.OnStateName ?? throw c.Malformed();
        return new(info.PageIndex, info.Rectangle, info.Flags, info.Rotation, state, names, true, true,
            info.Caption, info.RolloverCaption, info.DownCaption, info.OnStateName, info.ExportValue, info.OptionalContentId);
    }

    private CopiedPdfValue CanonicalFormButtonDecoration(FormAppearanceCandidate c, CopiedPdfValue value, int rotation)
    {
        value = ReplaceFormEntry(c, value, "MK", c.Dictionary([c.Entry("R", c.Number(rotation))]));
        value = ReplaceFormEntry(c, value, "BS", null); return ReplaceFormEntry(c, value, "Border", null);
    }
}
