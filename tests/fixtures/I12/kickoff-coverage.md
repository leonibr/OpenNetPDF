# Original Proof2 coverage and limitations

The immutable first manifest and additive manifest contain eleven complete PDFs. This is fixture preparation, not product implementation, activation, or an independent gate verdict.

| Original bounded preparation requirement | Literal evidence |
| --- | --- |
| Simple TrueType and alternate Type0 Identity-H/CIDFontType2 | Eight first-epoch wrappers, font dictionaries, inherited Pages resources, explicit widths or DW/W, CID maps and full embedded licensed font |
| Descriptor ascent/descent; strings/matrices; xref and streams | Each wrapper uses ascent920/descent−262; manifests pin source codes, declared widths, source objects, matrices/geometry and full file hashes; package proof validates every object header and stream length/trailer |
| Ligature/one-to-many and supplementary surrogate spans | `simple-truetype-unicode-spans.pdf`: A/fi/😀/é/ABA with UTF16 lengths1/2/2/1/3; licensed oracle exact text and five code/glyph records |
| Empty destination | `simple-empty-destination.pdf`: A plus empty B mapping; two glyph records, one text code unit; oracle agrees |
| Last wins, source array and range | Exact cross-byte architect CMap arrays01FE..0201 then0200→X and scalar0300..0302→abc; rectangular codespace fixture agrees with licensed extraction |
| Width range and default | Type0 `/W [1 2 715]`, omitted DW gives code3 width1000; code3 baseline54.3; embedded glyph nominal widths do not override PDF widths |
| Advances, transforms and metric quads | Skew/rotation/Tc/Tw/Tz/Ts worked Decimal geometry; eleven manifests retain typographic metric quads and full spacing advances. Quads are specification arithmetic, not externally certified ink rectangles |
| Exact search glyph associations/quads | `search-associations.json`: overlapping ordinal UTF16 queries, ligature/supplementary/one-to-many spans and whole contributing glyph quads; ABA across ordered content streams and showing operations |
| Form resource and transform controls | Explicit Outer F1→X; omitted Inner resources require root-page F1→A; two Form matrices plus inherited page CTM, repeated Outer appearances; expected XAXA, actual PdfPig XXXX retained as oracle difference |
| Source-array content order and operator reference inputs | Additive complete ordered Contents[4,11] PDF and TJ/quote/doublequote PDF; oracle agrees with ABA and ABHA B and worked baselines |

Two independent-oracle discrepancies remain explicit. PdfPig applies Tw to Identity-H code0020 (third baseline48.34 versus expected46.84). PdfPig uses the nearest Form invoker's resources when Inner omits them (XXXX versus the contract's root-page XAXA). Neither expectation is weakened. Both files open successfully; differing behavior is recorded in separate immutable observation/comparison receipts. This licensed oracle cannot certify these two corrected contractual rules. No new external tooling or implementation is required to preserve the literal specification evidence, but an architect/reviewer must decide its sufficiency for kickoff.

The candidate's larger fixture/test matrix also names cycles, missing/unsupported fonts/maps/operators, output/resource refusal, source/token/reentry/owned failures and detached lifetime. Those are required later public TDD coverage after activation; this bounded Proof2 package does not label them as already-tested behavior. Cyclic and malformed classifications must come from primary rules rather than a recovery-oriented PdfPig oracle. The positive nested/repeated Form inputs and search associations explicitly requested by Proof2 are present. No optional rendering/native-font engine, installed font, dependency installation or product implementation was used.
