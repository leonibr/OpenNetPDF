# OpenNetPDF examples

Start with the [preview guide](r1-guide.md) for supported operations and resource limits. Use the [Web sample](../../samples/OpenNetPdf.Samples.Web/README.md) to explore fixed examples. This catalog also includes experimental features outside the preview.

## Common tasks

- [Preview and validate, extract text, merge pages, or paginate a table](common-workflows.md) with runnable console examples.
- [Create your first chart](../../README.md#draw-your-first-chart) and [download complete examples](../gallery/README.md).
- [Read and assemble pages](page-import.md) or [stamp and reopen an invoice](product-workflow.md).
- [Paginate paragraphs](paragraph-layout.md) or [build a table with repeated headings](table-reports.md).
- [Choose resource limits](r1-guide.md#hostile-input-defaults) and [check package contents](distribution.md).

## Full catalog including experimental features

| Start here | Guide | Shared sample route |
| --- | --- | --- |
| Portable managed Flate/PNG, resource limits and actual execution coverage | [Codec portability](codec-hosts.md) | `/features/PDF-002`; `/features/PDF-014/png#codec-hosts` |
| Initial `0.1.0-alpha.1` package scope and known limits | [Prerelease notes](release-notes-0.1.0-alpha.1.md) | `/release/distribution` |
| R1 quickstart, capability/refusal matrix, ownership and unmeasured default limits | [R1 consumer guide](r1-guide.md) | `/release/distribution?handler=Guide` |
| OpenNetPDF package identity, redistribution notices and dependency inventory | [Distribution](distribution.md) | `/release/distribution` |
| Managed Gray/RGB paths, clips and simple embedded TrueType glyph rendering | [Rendering](rendering.md) | `/render/paths` |
| Gray/RGB images, Decode, masks, native Matte, interpolation and transforms | [Image rendering](rendering.md#selected-image-rendering) | `/render/images` |
| CalGray/CalRGB/Lab, non-ICC defaults and Indexed color on paths/images/stencils | [Calibrated rendering](rendering.md#selected-calibrated-color) | `/render/color` |
| Actual ICC profiles, defaults/Indexed bases and Separation/DeviceN tint rendering | [ICC rendering](icc-rendering.md) | `/render/icc` |
| Bounded calculator operators, tint transforms and mask transfer | [Calculator rendering](calculator-rendering.md) | `/render/functions`;12 journeys/13 controls; implemented — verification deferred |
| Native function/axial/radial/mesh and shading-pattern rendering | [Shading rendering](shading-rendering.md) | `/render/shadings`;41 journeys/6 controls; implemented — verification deferred |
| Colored/uncolored tiling, spacing policies and actual cell replay | [Tiling rendering](tiling-rendering.md) | `/render/patterns`;24 journeys/6 controls; implemented — verification deferred |
| Selected fax/JBIG2, progressive JPEG, JP2, TIFF-normalized and inline rendering | [Codec rendering](codec-rendering.md) | `/render/codecs`;59 journeys/14 controls; implemented — verification deferred |
| Optional-content visibility and hidden graphics/text state | [Layer rendering](layer-rendering.md) | `/render/layers`;31 journeys/9 controls; implemented — verification deferred |
| Normal annotation/widget appearance execution | [Appearance rendering](appearance-rendering.md) | `/render/appearances`;51 journeys/8 controls; implemented — verification deferred |
| Regions, page boxes/rotation and bounded thumbnails | [Region rendering](region-rendering.md) | `/render/regions`;40 journeys/10 controls; implemented — verification deferred |
| Lossless deduplication, unused-binding removal and stream recompression | [Lossless optimization](lossless-optimization.md) | `/optimization/lossless`;45 journeys/18 controls; implemented — verification deferred |
| Explicit authored/copied image resolution reduction | [Lossy image optimization](lossy-optimization.md) | `/optimization/lossy`;38 journeys/30 controls; implemented — verification deferred |
| Selected clear/protected page/catalog linearized output | [Linearization](linearization.md) | `/optimization/linearization`;71 journeys/52 controls, including R6 and selected lossless/lossy combinations; implemented — verification deferred |
| Modern encrypted full rewrite | [Encrypted writing](security-writing.md) | `/security/write`;35 journeys/29 controls; implemented — verification deferred |
| Referenced historical signature inventory and physical coverage | [Signature inventory](signature-inventory.md) | `/security/signatures`;26 journeys/17 controls; implemented — verification deferred; CMS NotEvaluated |
| Selected detached CMS integrity and per-signer results | [Signature integrity](signature-integrity.md) | `/security/signature-integrity`;22 journeys/15 controls; implemented — verification deferred; trust/revocation/time/change policy NotEvaluated |
| Explicit anchors and caller-time certificate-path policy | [Signature path trust](signature-trust.md) | `/security/signature-trust`;16 journeys/12 controls; implemented — verification deferred; revocation/trusted time/change policy NotEvaluated |
| Explicit authenticated complete direct-issuer CRL evidence | [Offline CRL evaluation](signature-revocation.md) | `/security/signature-revocation`;28 journeys/16 controls; implemented — verification deferred; OCSP/providers/trusted time/change policy remain separate scope |
| External-provider first approval signature | [Approval signing](signature-signing.md) | `/signatures/sign`;8 journeys/30 controls; implemented — verification deferred; clear PDF1.7/existing unsigned field/SHA256-RSA selected profile |
| Explicit successive approval preservation | [Multiple signatures](multiple-signatures.md) | `/signatures/multiple`;8 journeys/16 controls; implemented — verification deferred; old own-revision integrity is separate from acceptance of later changes |
| Explicit offline issuer/delegated OCSP and mixed-evidence findings | [Offline OCSP](signature-ocsp.md) | `/security/signature-ocsp`;39 journeys/18 controls; implemented — verification deferred; providers/trusted time/change policy remain separate |
| Original-source native paths/outlined text/images and owned staged SVG output | [SVG export](svg-export.md) | `/svg/export`;273 journeys/41 controls; implemented — verification deferred |
| Blend modes, alpha/shape, groups and Alpha/Luminosity masks | [Transparency rendering](transparency-rendering.md) | `/render/transparency`;23 journeys/two controls; implemented — verification deferred |
| Composite metrics, text modes 0–7 and explicit indirect font bindings | [Text rendering](rendering.md#selected-text-rendering) | `/render/text` |
| Sync/async RGBA8/RGB8 PNG, opaque matte, DPI and bounded ownership | [PNG output](rendering.md#png-output) | `/render/png` |
| Native SVG geometry/paint, bound-font text, resolved images/fragments/CSS and reuse | [SVG import](svg-import.md) | `/svg/import`;92 sources/30 controls |
| R6 AESV3 reading, roles, preparation and ownership | [Encrypted reading](encrypted-reading.md) | `/security/read`;52 reader journeys/14 controls plus18 import journeys/10 controls and12 edit journeys/10 controls plus16 clear-save journeys/19 controls; implemented — verification deferred |
| Attachment metadata, extraction and authoring/removal | [Attachments](attachments.md) | `/attachments/inspect`, `/attachments/extract`, `/attachments/create` |
| Collection schema and typed item metadata | [Attachments and collections](attachments.md) | `/attachments/portfolio` |
| Explicit attachment and collection assembly | [Attachment assembly](attachments.md) | `/attachments/assembly` |
| Optional-content layer inventory | [Layers](layers.md) | `/layers` |
| Layer visibility decisions | [Layer evaluation](layers.md) | `/layers/evaluate` |
| Page, Form and pattern layer authoring | [Layer authoring](layers.md#authoring-consumer) | `/layers/create` |
| Logical text with explicit layer visibility | [Layer extraction](layers.md#extraction-consumer) | `/layers/extract` |
| Object membership and nested contexts | [Layer object bindings](layers.md#object-membership-consumer) | `/layers/objects` |
| Layer graph import, edits and lifecycle | [Layer assembly](layers.md#assembly-consumer) | `/layers/assembly` |
| Image asset inventory, dependencies, encoded/transport output and intrinsic samples | [Image assets](assets.md) | `/assets/images` |
| Font inventory, original embedded programs and auxiliary streams | [Font assets](assets.md#font-programs) | `/assets/fonts` |
| Native per-segment path geometry, paint state and all-kind inventory | [Path assets](assets.md#native-paths) | `/assets/paths` |
| Selected nested text/image/path edits through private Form ancestry | [Nested edits](content-editing.md#nested-occurrence-edits) | `/content/forms` |
| Content edits with page/catalog/stamp/import/revision lifecycle | [Content assembly](content-editing.md#assembly-and-lifecycle) | `/content/assembly` |
| All seven native AcroForm field types and minimal unchanged preservation | [Form inventory](forms.md) | `/forms/inspect` |
| Text form authoring, explicit defaults/flags/fonts and authored replacement | [Text forms](forms.md#text-authoring) | `/forms/create` |
| Checkbox/radio/export/unison and inert pushbutton structures | [Buttons](forms.md#buttons) | `/forms/create` |
| Combo/editable/list/multiselect options and exact current selections | [Choices](forms.md#choices) | `/forms/create` |
| Inert rich text, unsigned signatures and password rich-data redaction | [Rich text and unsigned signatures](forms.md#rich-text-and-unsigned-signatures) | `/forms/create` and `/forms/inspect` |
| Form import prefixes, representable repetitions, page edits and retention | [Form assembly](forms.md#assembly-and-preservation-lifecycle) | `/forms/assembly` |
| Atomic plain-text fill/regeneration, explicit fonts and native geometry | [Appearances](form-appearances.md) | `/forms/fill`, `/forms/appearances`; plain text implemented, verification deferred |
| Fixed multiline/international, LTR comb and restricted auto-size | [Text layout appearances](form-appearances.md#bounded-text-layout) | Same shared form pages |
| Checkbox/radio fills, exact states and generated/native artwork | [Button appearances](form-appearances.md#buttons-choices-and-rich-appearances) | Same shared form pages |
| Combo/list fill, exact V/I/TI and selected visible rows | [Choice appearances](form-appearances.md#buttons-choices-and-rich-appearances) | Same shared form pages |
| Rich/push/unsigned-signature appearance sections | [Appearances](form-appearances.md) | Same shared form pages |
| Selective whole-field flatten, data retention and Screen/Print | [Flattening](form-flattening.md) | `/forms/flatten` |
| FDF/XFDF current-value export, omissions and representability | [Interchange](form-data.md) | `/forms/interchange` |
| FDF typed application, missing/null policies and hostile-input controls | [FDF application](form-data.md#fdf-application) | `/forms/interchange` |
| XFDF typed application, XML encoding/hierarchy/rich bodies and hostile-input controls | [XFDF application](form-data.md#xfdf-application) | `/forms/interchange` |
| Text notes, owned popups, fixed-view icons and annotation order | [Notes and popups](annotations.md) | `/annotations/notes` |
| Oriented text markup and native quad preservation | [Text markup](annotation-markup.md) | `/annotations/markup`; Highlight/Underline/StrikeOut/Squiggly implemented |
| Independent ink paths, round caps/joins and native preservation | [Ink paths](annotation-ink.md) | `/annotations/ink` |
| Lines, ten ending vectors and native leader/caption metadata | [Lines and endings](annotation-lines.md) | `/annotations/lines` |
| Square and ellipse appearances, native RD and border-effect facts | [Square and Circle](annotation-shapes.md) | `/annotations/shapes` |
| Closed nonzero polygons and open paths with actual endings | [Polygon and PolyLine](annotation-paths.md) | `/annotations/paths` |
| Supplied text/image stamp artwork and independent resource lifetimes | [Annotation stamps](annotation-stamps.md) | `/annotations/stamps` |
| Repeated annotation edits, shared resources and flattened survivors | [Annotation resource lifetimes](annotation-retirement.md) | `/annotations/retirement` |
| Five styled-link border designs, targets and annotation-index editing | [Styled links](annotation-links.md) | `/annotations/links` |
| Logical structure, page MCIDs, roles and inverse parent relationships | [Structure foundation](structure.md) | `/structure/foundation` |
| Missing authored language and Figure/Formula alternatives on detached snapshots | [Semantic advisories](structure-semantic-validation.md) | `/structure/validation` |
| Annotation and whole image/Form logical relationships | [Whole-object structure](structure-objects.md) | `/structure/foundation#object-associations` |
| Ordinary Form MCIDs, single invocation and stream-local inverse domains | [Form-stream structure](structure-streams.md) | `/structure/streams` |
| Native AP MCIDs, StmOwn and all-state annotation-slot ownership | [Appearance-stream structure](structure-appearances.md) | `/structure/streams#appearance-associations` |
| Tagged multi-widget button/text appearance removal, replacement, tail addition and scaling | [Appearance-stream structure](structure-appearances.md) | `/structure/foundation`, `/structure/streams` |
| Explicit partial/unequal structure import and associated page removal | [Structure assembly](structure-assembly.md) | `/structure/assembly` |
| Stored/effective Layout/List/Table attributes, classes, revisions, header metadata closure, authored ListNumbering and text-flow Layout | [Structure attributes](structure-attributes.md) | `/structure/assembly#attributes`, `/structure/foundation` |
| Ordinary painting occurrence inventory | [Content inventory](content-editing.md) | `/content/inspect` |
| Whole root text-show replacement/removal | [Content editing](content-editing.md) | `/content/text` |
| Tagged Form text edits through unique nested untagged ancestors | [Tagged Form edits](tagged-form-content-edits.md) | `/content/tagged-form` |
| One root image occurrence replacement/removal | [Content editing](content-editing.md) | `/content/images` |
| Root path geometry replacement/paint removal | [Content editing](content-editing.md) | `/content/paths` |
| Source-linked text fragments and metric geometry | [Text layout](text-layout.md) | `/text-layout/provenance` |
| Source-linked word candidates | [Text layout](text-layout.md) | `/text-layout/words` |
| Line candidates and explicit page coordinates | [Text layout](text-layout.md) | `/text-layout/lines` |
| Reading-order and geometric block candidates | [Text layout](text-layout.md) | `/text-layout/reading-order` |
| Source-linked metric region selection | [Text layout](text-layout.md) | `/text-layout/regions` |
| Reader-to-layout sync/async lifecycle | [Text layout](text-layout.md) | `/text-layout/workflow` |
| Source-linked table candidates and CSV | [Table candidates](text-tables.md) | `/text-layout/tables` |
| Bounded scalar pattern search | [Pattern search](text-patterns.md) | `/text-layout/patterns` |
| XMP and navigation preservation | [Navigation and XMP](navigation-xmp.md) | `/navigation`; six selected workflows implemented, verification deferred |
| Native device/CIE/ICC, Indexed and spot resources; further color consumers | [Native color](native-color.md) | `/color`; per-recipe integration status, verification deferred |
| Full/Subset font ownership and embedding | [Font subsetting](font-subsetting.md) | `/features/PDF-012` |
| Static OpenType and selected collection faces | [OpenType fonts](opentype-fonts.md) | `/features/PDF-013/opentype`; implemented — verification deferred |
| Latin and Arabic shaping with logical text | [Shaping](shaping.md) | `/Shaping`; Latin/Arabic and shaped stamp/edit/revision workflows implemented |
| Mixed bidi and named Japanese/Chinese/Korean | [Typography](typography.md) | `/Typography`; mixed bidi, three CJK profiles and controls-only consumer implemented |
| Transparency, blend modes, groups and masks | [Transparency](transparency.md) | `/transparency`; alpha, all blends, groups, masks and import/edit/revision journey implemented |
| JPEG registration, reuse and quotas | [JPEG images](jpeg-images.md), [async JPEG](async-jpeg-images.md) | `/features/PDF-010` |
| PNG color/transparency/masks and quotas | [PNG images](png-images.md) | `/features/PDF-014/png` |
| Measured text and paragraph pagination | [Paragraph layout](paragraph-layout.md) | `/features/PDF-011` |
| Table/report layout and fixed invoice inputs | [Table reports](table-reports.md) | `/features/PDF-011/invoices` |
| Merge, split, resource copying and source disposal | [Page import](page-import.md) | `/features/PDF-020` |
| Reorder, remove, insert, rotate, crop and resize | [Page editing](page-editing.md) | `/features/PDF-020/edits` |
| Opaque text overlays and underlays | [Text stamps](text-stamps.md) | `/features/PDF-021` |
| Awaited text extraction | [Async extraction](async-text-extraction.md) | `/features/PDF-030#async-extraction` |
| Explicit scratch ownership | [Async scratch](async-explicit-scratch.md) | See the guide; import composition is on `/features/PDF-020#scratch-import` |
| Complete sync/async/scratch consumer pipeline | [Stream workflows](stream-workflows.md) | `/features/PDF-081/workflows` |
| Invoice generation through merge/split, stamps and Save | [Product workflow](product-workflow.md) | `/features/PDF-003/product-workflow` |
| Source/destination and shared operation limits | [Import budgets](import-budgets.md) | Shared stream/import examples; implemented — verification deferred |
| Incremental revisions and structural signature policy | [Incremental revisions](incremental-revisions.md) | `/features/PDF-004/revisions`; implemented — verification deferred |
| Explicit audited recovery and retained provenance | [Recovery](recovery.md) | `/features/PDF-005/recovery`; implemented — verification deferred |
| Additional codecs and bounded declaration inspection | [Additional filters](additional-filters.md) | `/features/PDF-006/stream-features`; implemented — verification deferred |
| Version facts, BX/EX and narrow Unicode Info inspection | [Versions and preservation](version-preservation.md) | `/features/PDF-006/versions`; implemented — verification deferred |
| Permanent path, literal-text, whole-image-unit removal and unmasked image sample replacement | [Redaction](path-redaction.md), [text](text-redaction.md), [image units](image-unit-redaction.md) | `/redaction`, `/redaction/text`, `/redaction/images`; implemented — verification deferred, broader I64 in progress |
| Trailer Info/catalog XMP and bounded attachment/portfolio removal | [Sanitization policies](document-metadata-sanitization.md) | `/sanitization`; I65-01–I65-04 implemented — verification deferred; other policies remain unsupported |

Choose the guide for the operation you need, then its fixed demo or public API
snippet. Sync/async variants do not imply arbitrary PDF compatibility. Imported
streams retain their admitted encoding; a compression option does not promise
to recompress every stream. Source-disposal independence applies after successful
owned import; the caller must keep a source stable during that call.

Cropping, opaque stamps and covering content do not delete hidden information.
Signature and unsupported-relationship refusals are not signature authentication.
Sample-managed scratch factories do not select a Core default, production provider
or host isolation policy.
