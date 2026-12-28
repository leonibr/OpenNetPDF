# Bounded source-linked pattern search

`/text-layout/patterns` integrates I40-02, implemented — verification deferred.
The pure API consumes an already detached extraction:

```csharp
var result = text.FindPattern("a|aa", new PdfTextPatternOptions(), token);
```

The selected regular-language profile supports scalar literals, concatenation,
alternation, ordinary noncapturing groups, dot, scalar classes/ranges/complements,
absolute ^/$ anchors and ?, *, +, {m}, {m,n}, {m,} quantifiers. Escapes include
literal metacharacters, newline/carriage-return/tab, scalar hex and explicit ASCII
digit/word/whitespace classes with complements. Dot excludes LF. Anchors refer to
the whole source; $ does not additionally match before a trailing newline.

This is not System.Text.RegularExpressions compatibility. Lookaround, backreferences,
special group syntax including named captures, flags, lazy/possessive/atomic quantifiers,
Unicode property/word-boundary escapes and class subtraction/intersection refuse
UnsupportedFeature/PDF-031. Malformed syntax or ill-formed/empty pattern arguments
fail ArgumentException(pattern). The scanner consumes well-formed Unicode scalars;
source offsets are exact original UTF-16 positions.

Match choice is leftmost start, then longest accepted end, independent of alternation
order. Results do not overlap. Positive matches resume at their end; empty matches
advance a scalar boundary, permitting the final end position once. Empty matches
have no invented glyphs/quads. Positive matches retain all overlapping original
positive-length glyph associations in source glyph order, including ActualText
overlaps. IsPartialFragment reports whether endpoints cut the actual pinned I39
grapheme/mapping closure; it does not expand the match. Quads remain extraction
default user space, without invented geometry for unlocated text.

Compilation/matching use bounded iterative structures. State limits include class
range entries and automaton states. MaxPatternDepth counts nested parentheses from
root depth 0; ordinary long concatenation is not syntax nesting. The selected full
scanner bound is O(S*N*N) work and O(S+N) scanner storage, where S is compiled state/
range extent and N source scalars. Exact source closure, glyph association and output
costs are additional and explicitly charged; overlapping glyphs cannot be bounded
by N alone. No linear full-search, equivalence or measured performance claim is made.

Fixed recipes cover longest alternation, nullable progress, absolute anchors, ASCII
classes, Arabic/CJK, non-BMP scalar offsets, combining text, ActualText and repeated
Forms. The new original input is fontless unlocated ActualText; it cannot establish
rendered appearance. Font-containing existing fixtures retain the ABeeZee SIL OFL.
Reader/input close before matching; no arbitrary upload or user pattern is accepted.

The sample caps patterns at 512 code units, depth 16, states/ranges 2,048, source 8,192
code units, glyphs 4,096, matches 512, work 5M and storage 8 MiB, with 20-second operation
and 90-second request deadlines. Narrow controls isolate unsupported syntax, malformed
classes and one-unit work/state/match/pattern or one-level group-depth limits. Setup is outside
the catch; unexpected success, unrelated failures and cancellation propagate.
Only original offline byte authoring ran. No consumer, tests, builds, output/render/
browser checks, adversarial cancellation or CPU/memory measurements have run.
