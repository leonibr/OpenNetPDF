namespace OpenNetPdf;

public sealed class PdfSanitizationReport
{
    internal PdfSanitizationReport(PdfSanitizationPolicy policies, bool removedInfo, bool removedXmp,
        int sourceObjects, int attachmentOwners, int portfolioOwners, int attachmentSourceObjects,
        long metadataBytes, long outputBytes, int actionOwners, int removedPageXmpMetadataOwnerOccurrences = 0,
        int retainedFileAttachmentAnnotationOccurrences = 0, int retainedEmbeddedFilesEntryOccurrences = 0,
        int removedAnnotationXmpMetadataOwnerOccurrences = 0,
        int removedFormFieldXmpMetadataOwnerOccurrences = 0,
        int removedFormXObjectXmpMetadataOwnerOccurrences = 0,
        int removedImageXObjectXmpMetadataOwnerOccurrences = 0,
        int removedIccProfileXmpMetadataOwnerOccurrences = 0,
        int removedHiddenTextAnnotationOwnerOccurrences = 0,
        int removedHiddenAnnotationOwnerOccurrences = 0,
        int removedPagePieceInfoOwnerOccurrences = 0,
        int removedCatalogPieceInfoOwnerOccurrences = 0,
        int removedHiddenTextContentOccurrences = 0,
        int removedHiddenOptionalContentFormXObjectOccurrences = 0,
        int removedHiddenOptionalContentImageXObjectOccurrences = 0,
        int removedTransparentImageOccurrences = 0,
        int removedHiddenPageVectorContentOccurrences = 0,
        int removedOffPageVectorContentOccurrences = 0,
        int removedHiddenTextFieldOccurrences = 0,
        int removedHiddenChoiceFieldOccurrences = 0,
        int removedHiddenButtonFieldOccurrences = 0)
    {
        Policies = policies;
        RemovedInfoDictionary = removedInfo;
        RemovedCatalogXmpStream = removedXmp;
        RemovedSourceObjectIdentities = sourceObjects;
        RemovedAttachmentOwnerOccurrences = attachmentOwners;
        RemovedPortfolioOwnerOccurrences = portfolioOwners;
        RemovedAttachmentSourceObjectIdentities = attachmentSourceObjects;
        RemovedAttachmentsAndPortfolio = attachmentOwners != 0 || portfolioOwners != 0;
        MetadataBytesAccounted = metadataBytes;
        OutputBytes = outputBytes;
        RemovedActionOwnerOccurrences = actionOwners;
        RemovedPageXmpMetadataOwnerOccurrences = removedPageXmpMetadataOwnerOccurrences;
        RemovedPagePieceInfoOwnerOccurrences = removedPagePieceInfoOwnerOccurrences;
        RemovedCatalogPieceInfoOwnerOccurrences = removedCatalogPieceInfoOwnerOccurrences;
        RemovedAnnotationXmpMetadataOwnerOccurrences = removedAnnotationXmpMetadataOwnerOccurrences;
        RemovedFormFieldXmpMetadataOwnerOccurrences = removedFormFieldXmpMetadataOwnerOccurrences;
        RemovedFormXObjectXmpMetadataOwnerOccurrences = removedFormXObjectXmpMetadataOwnerOccurrences;
        RemovedImageXObjectXmpMetadataOwnerOccurrences = removedImageXObjectXmpMetadataOwnerOccurrences;
        RemovedIccProfileXmpMetadataOwnerOccurrences = removedIccProfileXmpMetadataOwnerOccurrences;
        RemovedHiddenTextAnnotationOwnerOccurrences = removedHiddenTextAnnotationOwnerOccurrences;
        RemovedHiddenTextContentOccurrences = removedHiddenTextContentOccurrences;
        RemovedHiddenOptionalContentFormXObjectOccurrences = removedHiddenOptionalContentFormXObjectOccurrences;
        RemovedHiddenOptionalContentImageXObjectOccurrences = removedHiddenOptionalContentImageXObjectOccurrences;
        RemovedTransparentImageOccurrences = removedTransparentImageOccurrences;
        RemovedHiddenPageVectorContentOccurrences = removedHiddenPageVectorContentOccurrences;
        RemovedOffPageVectorContentOccurrences = removedOffPageVectorContentOccurrences;
        RemovedHiddenTextFieldOccurrences = removedHiddenTextFieldOccurrences;
        RemovedHiddenChoiceFieldOccurrences = removedHiddenChoiceFieldOccurrences;
        RemovedHiddenButtonFieldOccurrences = removedHiddenButtonFieldOccurrences;
        RemovedHiddenAnnotationOwnerOccurrences = removedHiddenAnnotationOwnerOccurrences;
        RetainedFileAttachmentAnnotationOccurrences = retainedFileAttachmentAnnotationOccurrences;
        RetainedEmbeddedFilesEntryOccurrences = retainedEmbeddedFilesEntryOccurrences;
    }

    public PdfSanitizationPolicy Policies { get; }
    public bool RemovedInfoDictionary { get; }
    public bool RemovedCatalogXmpStream { get; }
    public int RemovedSourceObjectIdentities { get; }
    public bool RemovedAttachmentsAndPortfolio { get; }
    /// <summary>Attachment/catalog ownership slots removed and confirmed absent. For field-associated files, each catalog entry and corresponding field `/AF` reference contributes a slot.</summary>
    public int RemovedAttachmentOwnerOccurrences { get; }
    public int RemovedPortfolioOwnerOccurrences { get; }
    public int RemovedAttachmentSourceObjectIdentities { get; }
    /// <summary>Info and catalog/page PieceInfo private-value bytes plus validated encoded stream extents in selected metadata closures during the sanitization rewrite pass.</summary>
    public long MetadataBytesAccounted { get; }
    public long OutputBytes { get; }
    public int RemovedActionOwnerOccurrences { get; }
    /// <summary>Leaf-page and intermediate page-tree Metadata/XML stream owner slots removed under DocumentMetadata.</summary>
    public int RemovedPageXmpMetadataOwnerOccurrences { get; }
    /// <summary>Leaf-page `/PieceInfo` private-data owner slots omitted under `DocumentMetadata` and confirmed absent by the candidate audit.</summary>
    public int RemovedPagePieceInfoOwnerOccurrences { get; }
    /// <summary>Catalog `/PieceInfo` private-data owner slots omitted under `DocumentMetadata` and confirmed absent by the candidate audit.</summary>
    public int RemovedCatalogPieceInfoOwnerOccurrences { get; }
    /// <summary>Supported page-owned annotation Metadata/XML stream owner slots removed under DocumentMetadata and confirmed by the final candidate audit.</summary>
    public int RemovedAnnotationXmpMetadataOwnerOccurrences { get; }
    /// <summary>Supported terminal and nonterminal form-field Metadata/XML stream owner slots removed under DocumentMetadata and confirmed by the final candidate audit.</summary>
    public int RemovedFormFieldXmpMetadataOwnerOccurrences { get; }
    /// <summary>Supported Form XObject Metadata/XML stream owner slots removed under DocumentMetadata and confirmed by the final candidate audit.</summary>
    public int RemovedFormXObjectXmpMetadataOwnerOccurrences { get; }
    /// <summary>Supported Image XObject Metadata/XML stream owner slots removed under DocumentMetadata and confirmed by the final candidate audit.</summary>
    public int RemovedImageXObjectXmpMetadataOwnerOccurrences { get; }
    /// <summary>Supported ICC profile Metadata/XML stream owner slots removed under DocumentMetadata and confirmed by the final candidate audit.</summary>
    public int RemovedIccProfileXmpMetadataOwnerOccurrences { get; }
    /// <summary>Hidden Text annotation objects omitted from the full rewrite and confirmed absent from the final page annotation inventory.</summary>
    public int RemovedHiddenTextAnnotationOwnerOccurrences { get; }
    /// <summary>Exact page-text streams hidden by rendering mode 3 or a default-off optional-content group, omitted and confirmed unreachable by the final candidate audit under HiddenContent.</summary>
    public int RemovedHiddenTextContentOccurrences { get; }
    /// <summary>Hidden terminal text fields and their widgets, or exact bounded unwidgeted /Tx chains, trees, and independent roots. Each root-to-terminal path has exactly one current-value owner and at most one rich-value owner; bounded opaque rich-value streams on Text chains preserve field/stream associations and join the candidate identity audit. Multiple widgeted terminal Text roots are counted only after every field and Widget identity passes one audit. The count is terminal fields after all field and associated stream identities across the roots are audited absent.</summary>
    public int RemovedHiddenTextFieldOccurrences { get; }
    /// <summary>Exact hidden choice fields removed under HiddenContent, including bounded unwidgeted MultiSelect arrays with sorted in-range indices. Multiple independent roots and mixed Text/Choice/Checkbox arrays are counted only after a global candidate audit confirms every source identity is absent. The exact unwidgeted MultiSelect profile also permits an optional non-empty direct PDF-string `/DV` array independently sized from `/V` and `/I` (I65-346); its contents remain private. Optional direct integer `/TI` in `[0, Opt.Count)` is also admitted on the exact existing unwidgeted single-select and MultiSelect list-box profiles (I65-347); malformed indexes refuse, while Combo behavior is unchanged. The exact unwidgeted single-select list-box profile also permits optional direct-string `/DV`, which remains private and may differ from `/V` (I65-348). It may also carry optional direct integer `/Q` in `[0, 2]` (I65-349); malformed values refuse and quadding is not interpreted. It may also carry optional direct PDF-string `/DA`, which is byte-budgeted but never interpreted or exposed; indirect and non-string values refuse (I65-350). It also permits optional direct PDF-string `/DS`; bytes are budgeted but the style is never interpreted or exposed, and indirect/non-string values refuse (I65-351). It also permits optional direct PDF-string `/RV`; rich markup is byte-budgeted but never parsed, copied, or exposed, and indirect and non-string values refuse (I65-352); I65-353 admits a bounded opaque stream for one exact standalone root, and I65-354 extends it to multiple roots with distinct field-associated stream identities audited before counts. I65-355 adds the same opaque stream form to Choice roots and I65-356 adds it to Text roots in the exact mixed Text/Choice/Checkbox profile; one combined candidate audit retires all mixed field identities and associated Text/Choice streams before existing per-type counts, while other Text and Checkbox value behavior is unchanged. Stream bytes remain undecoded and private. I65-357 extends the opaque stream form to nodes in the exact Text field-chain profile, preserving field/stream pairs through the bounded snapshot and auditing all field and stream identities before the existing Text count; bytes remain undecoded and private. I65-358 composes that bounded Text-chain profile with flat Choice and Checkbox roots in the mixed profile; one global candidate audit retires every field and associated stream before existing per-type counts. The exact unwidgeted editable Combo `/Ff 393216` shape permits direct-string `/DV` and in-range direct-integer `/TI`, and refuses `/I` (I65-341). The exact non-editable Dropdown Combo `/Ff 131072` permits optional direct-string `/DV` and in-range direct-integer `/TI` and `/I` (I65-342). The exact editable Combo `/Ff 393216` profile without `/Opt` requires direct `/T` and `/V` strings, permits optional direct-string `/DV`, and refuses even an explicit empty `/Opt`, `/TI`, `/I`, other flags and malformed defaults (I65-343). Exact unwidgeted Choice roots may also carry optional direct-string `/TU` and `/TM` independently or together (I65-344). A two-node Choice hierarchy in the mixed profile may independently carry direct-string `/TU` and `/TM` on parent and terminal child (I65-361); the hierarchy remains one Choice root, with both nodes and associated streams covered by the existing audit. On the single-select hierarchy only (terminal `/Ff` absent or integer zero), parent `/DV`, `/DA` and `/DS` may independently be direct strings; these are byte-budgeted before snapshotting, while non-single-select behavior is unchanged (I65-362). I65-363 permits a current-value owner on exactly one node of the single-select hierarchy: parent or terminal child; parent values are direct strings charged before snapshotting, while terminal option validation and other hierarchy profiles are unchanged. I65-364 permits exactly one parent or terminal `/RV` on that single-select hierarchy: a direct string or bounded opaque stream, with direct/indirect `/Length`, supported filter metadata and a global field/stream identity audit; parent and child owners together refuse, and stream bytes remain undecoded and private. I65-365 extends the hierarchy to linear paths of three or more nodes under existing form limits without a new fixed depth cap; each path has one direct-string `/V` and at most one direct-string or bounded opaque `/RV`. All field and associated stream identities are audited before the existing one-root count, and contents remain private.</summary>
    /// <remarks>I65-366 also admits one `/Ch` parent with multiple direct terminal Choice children, bounded by existing field, depth, work, storage and text limits. Each child retains its own direct `/V` and terminal Choice profile; optional rich values remain unique per path. All parent, child and stream identities join the global candidate audit before the single Choice-root count.</remarks>
    public int RemovedHiddenChoiceFieldOccurrences { get; }
    /// <summary>Exact unwidgeted terminal checkbox fields with `/V /Off` or `/V /Yes` omitted and confirmed absent by the final candidate audit. Multiple independent roots are counted only after all identities are audited absent; mixed Text/Choice/Checkbox arrays expose this count only after one combined unique-identity audit (I65-339). Exact unwidgeted Checkbox roots may also carry optional direct-string `/TU` and `/TM` independently or together (I65-344), and optional direct-name `/DV /Off` or `/Yes` without requiring it to match `/V` (I65-345). Current and default state values remain private.</summary>
    /// <remarks>I65-367 also admits bounded linear unwidgeted Checkbox paths of two or more nodes in the mixed form profile. The root owns `/FT /Btn`; intermediate nodes inherit it, and the terminal preserves exact `/V /Off` or `/Yes` plus optional direct `/DV /Off` or `/Yes`. All field identities are audited before the unchanged one-root count.</remarks>
    /// <remarks>I65-368 also removes one exact widget-bearing Checkbox field under HiddenContent. The field and its page Widget identities must both pass the candidate audit before this count is reported.</remarks>
    /// <remarks>I65-369 also removes multiple independent widgeted terminal Checkbox roots. Every field and Widget identity passes one candidate audit before the root count is reported; names and state values remain private.</remarks>
    /// <remarks>I65-370 also removes multiple independent widgeted terminal Text roots. Every field and Widget identity passes one candidate audit before the root count is reported; field names and values remain private.</remarks>
/// <remarks>I65-371 also removes multiple independent widgeted terminal Choice roots under the exact I65-312 profile. I65-372 permits the existing direct-string or two-string-pair `/Opt` grammar on these roots and absent `/Opt`; option labels remain private and are bounded before extraction. I65-373 also admits exact widgeted MultiSelect Choice roots with bounded direct `/Opt`, `/V`, `/I` and optional `/DV` arrays. I65-374 adds only the exact editable and non-editable widgeted Combo profiles with non-empty `/Opt`, optional direct `/DV` and `/TI`, and `/I` only on non-editable Combo. I65-375 adds one exact widgeted Text hierarchy with a `/Tx` root, one terminal direct-string `/V` owner, and one terminal Widget. I65-376 adds the exact three-node linear widgeted Text chain, with the current value and Widget on the terminal node. I65-377 adds one exact two-field widgeted Checkbox hierarchy with root `/FT /Btn`, terminal `/V /Off` or `/Yes`, optional direct `/DV` state, and one terminal Widget; optional direct-string `/TU` and `/TM` are allowed on either field. Root, terminal and Widget identities are jointly audited before the existing single-root count. Longer/branching chains, visible fields and other owners remain unsupported; multiple roots require the separate exact I65-378 profile. Names and values remain private.</remarks>
    /// <remarks>I65-378 permits multiple widgeted Checkbox roots, each using only the exact flat or two-field hierarchy profile. One global candidate audit covers every field and Widget identity before per-root counts; `/Annots` order may differ from `/Fields`, while names remain unique and annotations map one-to-one. Deeper hierarchies and other field types remain unsupported.</remarks>
    /// <remarks>I65-379 permits multiple independent widgeted Text roots composed only from the exact flat, two-node or three-node profiles. One global candidate audit covers every root, intermediate, terminal and Widget identity before per-root counts; `/Annots` order may differ from `/Fields`, while raw field names remain unique and values remain private. Other depths, branching, multiple Widgets and unlisted owners remain unsupported.</remarks>
    /// <remarks>I65-380 also admits the exact widgeted editable Combo profile with `/Ff 393216`, direct `/V`, optional direct-string `/DV` and an absent `/Opt` key. Explicit empty `/Opt`, `/TI`, `/I`, other flags and unsupported Widget owners remain refused; values and defaults stay private.</remarks>
    /// <remarks>I65-381 also permits a direct PDF-string `/DV` on the terminal of the exact two-field widgeted Text hierarchy. A root default, indirect or non-string terminal default, three-level hierarchy and other owners remain unsupported; values stay private.</remarks>
    /// <remarks>I65-382 also permits a direct PDF-string `/DV` only on the terminal of the exact three-field widgeted Text hierarchy. Root/intermediate defaults, indirect or non-string terminal defaults, other depths and owners remain unsupported; values stay private.</remarks>
    /// <remarks>I65-383 also permits an optional direct PDF-string `/DV` on the exact flat widgeted Text field. I65-384 composes the flat, two-field and three-field roots from I65-379 and permits an independent direct-string `/DV` only on each flat root or hierarchy terminal; defaults are charged before snapshot extraction and all field/Widget identities share the existing audit. Indirect, non-string, nonterminal and over-budget defaults and other field shapes or owners remain unsupported; values stay private.</remarks>
    /// <remarks>I65-385 permits optional direct PDF-string `/TU` and `/TM` independently on any field node in the exact flat, two-node, three-node and I65-379 multi-root widgeted Text profiles. I65-386 also permits optional direct PDF-string `/DA` and `/DS` and direct integer `/Q` in [0, 2] on those field nodes. I65-387 permits at most one direct-string `/RV` on any node in each exact Text root path; I65-388 also permits one bounded indirect in-file `/RV` stream per root path. I65-389 permits optional direct-integer `/Ff` in [0, 4294967295] independently on each field node; its bits are opaque. Stream extents and filter metadata are validated without decoding, external-file streams and aliases refuse, and encoded lengths are charged before snapshot extraction. Formatting, flags and rich values are not interpreted or exposed. Field names and contents stay private under the existing joint field/Widget/stream candidate audits.</remarks>
    public int RemovedHiddenButtonFieldOccurrences { get; }
    /// <summary>Exact default-off optional-content Form XObject occurrences omitted with their page content and confirmed absent from the final candidate resource and object closure.</summary>
    public int RemovedHiddenOptionalContentFormXObjectOccurrences { get; }

    /// <summary>Number of exact hidden optional-content Image XObjects removed.</summary>
    public int RemovedHiddenOptionalContentImageXObjectOccurrences { get; }
    /// <summary>Fully transparent Image XObjects omitted and confirmed unreachable by the final candidate audit. Supported exact profiles include bounded soft-mask images with absent DecodeParms or exact direct Predictor 1 on direct-name FlateDecode DeviceGray masks (I65-289), plus singleton `/Filter [/FlateDecode]` with DecodeParms absent (I65-290) or paired with that exact direct Predictor 1 dictionary (I65-291), and direct-name ASCIIHexDecode DeviceGray soft masks with DecodeParms absent (I65-292), and direct-name ASCII85Decode DeviceGray soft masks with DecodeParms absent (I65-293), and direct-name RunLengthDecode DeviceGray soft masks with DecodeParms absent (I65-294), and direct-name LZWDecode DeviceGray soft masks with DecodeParms absent and default EarlyChange 1 (I65-295), plus singleton Filter arrays for direct ASCIIHexDecode, ASCII85Decode, RunLengthDecode or LZWDecode soft masks with DecodeParms absent (I65-296), with exact direct EarlyChange 0/1 dictionaries additionally accepted for LZW names and arrays (I65-297), and equivalent one-slot DecodeParms arrays accepted for those LZW spellings (I65-298), plus exact one-slot Predictor 1 DecodeParms arrays accepted for direct-name and singleton-array Flate soft masks (I65-299), plus direct Matte arrays on DeviceGray soft masks with one finite [0,1] component per direct DeviceGray/RGB/CMYK parent image component (I65-300), direct full-range color-key arrays, and matched partial color-key arrays using unfiltered data or one ASCIIHexDecode, ASCII85Decode, RunLengthDecode, LZWDecode, or FlateDecode filter. Singleton /Filter arrays accept absent DecodeParms or a direct /DecodeParms dictionary containing exactly Predictor 1 for FlateDecode or EarlyChange 0/1 for LZWDecode; I65-287 singleton /DecodeParms arrays remain a bounded compatibility spelling; direct-name filters allow no DecodeParms for ASCIIHexDecode, ASCII85Decode and RunLengthDecode, absent parameters or exact EarlyChange 0/1 for LZWDecode, and absent parameters or exact Predictor 1 for FlateDecode. Filtered partial ranges are validated by bounded streaming; full-range keys require no sample reads.</summary>
    public int RemovedTransparentImageOccurrences { get; }
    /// <summary>Exact zero-alpha page vector content streams omitted from the full rewrite and confirmed unreachable by the final candidate audit under HiddenContent.</summary>
    public int RemovedHiddenPageVectorContentOccurrences { get; }
    /// <summary>Exact fixed off-page vector content streams removed under HiddenContent after candidate audit.</summary>
    public int RemovedOffPageVectorContentOccurrences { get; }
    /// <summary>Hidden annotation objects of any supported subtype omitted from the full rewrite and confirmed absent from the final page annotation inventory.</summary>
    public int RemovedHiddenAnnotationOwnerOccurrences { get; }
    /// <summary>Retained FileAttachment annotation owners proven by the final candidate reference audit.</summary>
    public int RetainedFileAttachmentAnnotationOccurrences { get; }
    /// <summary>Retained EmbeddedFiles entries proven by the final candidate reference audit.</summary>
    public int RetainedEmbeddedFilesEntryOccurrences { get; }
    public bool CleanupFailed { get; private set; }
    /// <summary>High-level summary of selected policy effects. Detailed supported profiles and limitations are documented separately.</summary>
    private string BaseScope => "A full rewrite applies the selected policies to supported document metadata, attachments and portfolios, actions and scripts, and hidden-content profiles.";
    public string Scope => BaseScope;
    public string Exclusions => "The report does not establish complete or forensic removal. Unsupported, malformed, ambiguous, or over-budget profiles fail closed with diagnostics; only documented profiles covered by selected policies are removed.";
    public bool FullRewrite => true;
    /// <summary>Exact supported HiddenContent annotation and page-text profiles; unsupported content is refused.</summary>
    public string HiddenContentScope => "The HiddenContent policy removes only supported hidden or non-visible text, annotations, form fields, optional-content XObjects, transparent images, and vector content under documented bounded profiles. It does not establish that all hidden content is absent; unsupported or ambiguous profiles are refused.";
    internal void MarkCleanupFailed() => CleanupFailed = true;
}
