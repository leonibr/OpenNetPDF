namespace OpenNetPdf;

internal sealed partial class BlankPageParser
{
    private sealed partial class ImportCopier
    {
        private readonly List<CopiedPdfObject> annotationObjects = [];
        private CopiedAnnotationSlot[] annotationSlots = [];
        private System.Collections.Generic.Dictionary<Reference, long>? annotationGeometry, annotationDecoded;
        private async ValueTask CaptureAnnotations(SourceNavigationData data, bool asynchronous)
        {
            annotationGeometry = data.AnnotationGeometry; annotationDecoded = data.AnnotationDecoded;
            retain(256); var slots = new List<CopiedAnnotationSlot>();
            for (int occurrence = 0; occurrence < owner.importSelection!.Length; occurrence++)
            {
                charge(1); int source = owner.importSelection[occurrence]; var page = data.AnnotationPages[source];
                long workspaceBytes = Storage(page.Items.Length, IntPtr.Size); owner.budget.Storage(workspaceBytes);
                try
                {
                    var targets = new CopiedPdfObject?[page.Items.Length];
                    for (int i = 0; i < targets.Length; i++)
                    {
                        charge(1); if (page.RemovedHiddenContent.Length != 0 && page.RemovedHiddenContent[i]) continue;
                        if (!AnnotationMarkupMetadata.IsMarkup(page.Items[i]) && page.Items[i] is not PdfPopupAnnotationInfo
                            && !(retainStampAnnotations && page.Items[i] is PdfStampAnnotationInfo)
                            && !(owner.sanitizationRedactPrimaryActionOwnerOccurrences != 0
                                && page.Items[i] is PdfRemovedAnnotationInfo)
                            && page.Items[i] is not PdfFileAttachmentAnnotationInfo) continue;
                        if (annotationObjects.Count >= limits.MaxClosureObjects - count - formObjects.Length - formRoleObjects.Count) throw owner.budget.Limit("MaxClosureObjects");
                        retain(384); var obj = new CopiedPdfObject(-1, CopiedPdfStreamKind.None); targets[i] = obj;
                        if (annotationObjects.Count == annotationObjects.Capacity) { int capacity = checked(Math.Max(4, annotationObjects.Capacity * 2)); retain(Storage(capacity, IntPtr.Size)); annotationObjects.Capacity = capacity; }
                        annotationObjects.Add(obj);
                    }
                    for (int i = 0; i < targets.Length; i++)
                    {
                        charge(1); if (page.RemovedHiddenContent.Length != 0 && page.RemovedHiddenContent[i]) continue;
                        var target = targets[i];
                        if (target is not null)
                        {
                            var input = page.Dictionaries[i]; retain(128 + Storage(input.Items.Count, 24)); var body = new List<CopiedPdfEntry>();
                            foreach (var pair in input.Items)
                            {
                                charge(1); if (Topology(pair.Key)) continue;
                                if (owner.redactionOperation is IPdfSanitizationOperation { RemoveDocumentMetadata: true }
                                    && owner.Matches(pair.Key, "Metadata")) continue;
                                if (page.Items[i] is PdfFileAttachmentAnnotationInfo && owner.Matches(pair.Key, "FS")) continue;
                                if (page.Items[i] is PdfFileAttachmentAnnotationInfo
                                    && owner.sanitizationAttachmentPassThrough && owner.sanitizationActionsSelected
                                    && owner.Matches(pair.Key, "AA")) continue;
                                if (page.Items[i] is PdfFileAttachmentAnnotationInfo
                                    && owner.sanitizationFileAttachmentPrimaryActionOwnerOccurrences > 0
                                    && owner.Matches(pair.Key, "A")) continue;
                                if (page.Items[i] is PdfPopupAnnotationInfo
                                    && owner.sanitizationPopupPrimaryActionOwnerOccurrences > 0
                                    && owner.Matches(pair.Key, "A")) continue;
                                if (page.Items[i] is PdfRemovedAnnotationInfo
                                    && owner.sanitizationRedactPrimaryActionOwnerOccurrences > 0
                                    && owner.Matches(pair.Key, "A")) continue;
                                CopiedPdfValue value;
                                if (owner.Matches(pair.Key, "AP")) value = await CloneNavigationAppearanceMap(pair.Value, data.OriginalPageResources[source], asynchronous).ConfigureAwait(false);
                                else if (owner.Matches(pair.Key, "RC") && AnnotationMarkupMetadata.RichText(page.Items[i]) is { } xml) value = Text(xml);
                                else value = Clone(pair.Value, 0, CopiedPdfStreamKind.None);
                                body.Add(new(Bytes(pair.Key), value));
                            }
                            retain(128 + Storage(body.Count, 24)); target.Value = new(CopiedPdfKind.Dictionary, entries: body.ToArray());
                            var output = new List<CopiedPdfEntry>(body); retain(128 + Storage(body.Count + 3, 24));
                            if (AnnotationMarkupMetadata.IsMarkup(page.Items[i]))
                            {
                                if (AnnotationMarkupMetadata.Popup(page.Items[i]) is { } popupIndex)
                                {
                                    if (targets[popupIndex] is { } popupTarget) output.Add(Entry("Popup", popupTarget));
                                    else if (!(owner.redactionOperation is IPdfSanitizationOperation { RemoveHiddenContent: true }
                                        && popupIndex < page.RemovedHiddenContent.Length && page.RemovedHiddenContent[popupIndex]
                                        && page.Items[popupIndex] is PdfPopupAnnotationInfo { ParentIndex: var parentIndex }
                                        && parentIndex == i))
                                        throw new InvalidOperationException("An admitted popup lost its owner.");
                                }
                                if (AnnotationMarkupMetadata.Reply(page.Items[i]) is { } reply) output.Add(Entry("IRT", targets[reply] ?? throw new InvalidOperationException("An admitted reply lost its owner.")));
                            }
                            else if (page.Items[i] is PdfPopupAnnotationInfo popup)
                                output.Add(Entry("Parent", targets[popup.ParentIndex] ?? throw new InvalidOperationException("An admitted popup lost its parent.")));
                            retain(128 + Storage(output.Count, 24)); target.FormOutputValue = new(CopiedPdfKind.Dictionary, entries: output.ToArray());
                        }
                        if (slots.Count == slots.Capacity) { int capacity = checked(Math.Max(4, slots.Capacity * 2)); retain(Storage(capacity, IntPtr.Size)); slots.Capacity = capacity; }
                        var sourceIdentity = page.Originals[i] is Reference reference ? reference : (Reference?)null;
                        retain(128); slots.Add(new(occurrence, source, i, page.LinkIndexes[i], target, page.Items[i], page.InertOptionalContent[i],
                            sourceIdentity?.Object, sourceIdentity?.Generation));
                    }
                }
                finally { owner.budget.ReleaseStorage(workspaceBytes); }
            }
            retain(Storage(slots.Count, IntPtr.Size)); annotationSlots = slots.ToArray();

            bool Topology(byte[] name) => owner.Matches(name, "P") || owner.Matches(name, "Popup") || owner.Matches(name, "Parent") || owner.Matches(name, "IRT");
            CopiedPdfEntry Entry(string key, CopiedPdfObject obj) { retain(128); return new(Bytes(System.Text.Encoding.ASCII.GetBytes(key)), new(CopiedPdfKind.Reference, target: obj)); }
            CopiedPdfValue Text(string value)
            {
                retain(256 + Storage(checked(2 + 2 * value.Length))); var bytes = new byte[2 + 2 * value.Length]; bytes[0] = 254; bytes[1] = 255;
                for (int i = 0; i < value.Length; i++) { charge(1); bytes[2 + 2 * i] = (byte)(value[i] >> 8); bytes[3 + 2 * i] = (byte)value[i]; }
                return new(CopiedPdfKind.String, bytes: bytes);
            }
        }
        private void AttachAnnotations(CopiedPdfBatch batch)
        {
            if (annotationObjects.Count > limits.MaxClosureObjects - batch.Objects.Length) throw owner.budget.Limit("MaxClosureObjects");
            retain(Storage(batch.Objects.Length + annotationObjects.Count, IntPtr.Size)); var objects = new CopiedPdfObject[batch.Objects.Length + annotationObjects.Count];
            for (int i = 0; i < batch.Objects.Length; i++) { charge(1); objects[i] = batch.Objects[i]; }
            for (int i = 0; i < annotationObjects.Count; i++) { charge(1); var obj = annotationObjects[i]; obj.Index = batch.Objects.Length + i; objects[obj.Index] = obj; }
            batch.Objects = objects; batch.AnnotationSlots = annotationSlots; annotationObjects.Clear(); annotationSlots = [];
            foreach (var obj in batch.Objects)
            {
                charge(1); if (obj.SourceObject is not { } number) continue;
                if (annotationGeometry is not null) foreach (var metric in annotationGeometry) { charge(1); if (metric.Key.Object == number && metric.Key.Generation == obj.SourceGeneration) obj.AnnotationPoints = metric.Value; }
                if (annotationDecoded is not null) foreach (var metric in annotationDecoded) { charge(1); if (metric.Key.Object == number && metric.Key.Generation == obj.SourceGeneration) obj.AnnotationDecodedBytes = metric.Value; }
            }
            annotationGeometry = annotationDecoded = null;
        }
    }
}
