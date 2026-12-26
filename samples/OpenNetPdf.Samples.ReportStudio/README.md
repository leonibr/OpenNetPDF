# Folio Report Studio

Folio is an experimental Angular 22 editor for native OpenNetPDF reports. Both report samples can open as
editable scenes with selectable text, photos, vector objects, and watermarks. The editor exports PDF
through OpenNetPDF Core. It also saves and opens editable `.folio.json` projects.
See the [contributor instructions](AGENTS.md) for Angular, ASP.NET Core, OpenNetPDF, and verification guidance.

## Project layout

- `angular/` contains the editor components and their Vitest specs.
- `runtime/` contains shared TypeScript for editing, layout, and export.
- `tests/browser/` contains the Playwright workflows.
- `scripts/reports/` contains the sample assembly and template preparation scripts. The `legacy/` subfolder contains upgrades for older sample projects.

## Run locally

From the repository root, prepare the assets, generate the seed scenes, and launch the studio.
The frontend build requires a Node.js version supported by Angular 22. Use
`npm run build --prefix samples/OpenNetPdf.Samples.ReportStudio` after changing Angular components.
[Angular version compatibility](https://angular.dev/reference/versions)

```sh
python3 samples/OpenNetPdf.Samples.ReportSamples/prepare-assets.py artifacts/report-studio/assets
dotnet run --project samples/OpenNetPdf.Samples.ReportSamples -c Release -- \
  artifacts/report-studio/assets artifacts/report-studio --scene
npm ci --prefix samples/OpenNetPdf.Samples.ReportStudio
npm run build --prefix samples/OpenNetPdf.Samples.ReportStudio
dotnet run --project samples/OpenNetPdf.Samples.ReportStudio -c Release -- \
  --urls http://127.0.0.1:5187 \
  --assets "$PWD/artifacts/report-studio/assets" \
  --scenes "$PWD/artifacts/report-studio"
```

The build compiles strict TypeScript browser modules from `runtime/` into `wwwroot/`
and writes the Angular interface to `wwwroot/folio-app`. Edit the TypeScript sources for these
modules and rebuild with `npm run build`. The npm setup copies the browser
proof renderer and its license into the local web assets. Folio includes a local subset of Lucide icons with their license in
`wwwroot/icons`. Ordinary PDF export works without the PDF.js runtime.
[PDF.js setup and distribution](https://mozilla.github.io/pdf.js/getting_started/)

Open **Commands** or press **Ctrl+K** (**⌘K** on Mac) to search the report, drawing, view, and page
tools. Use the arrow keys to choose a result, **Enter** to run it, and **Esc** to return to the editor.
Commands that depend on the selection are enabled when that selection supports them.
Use **Copy appearance** and **Paste appearance** in Properties or Commands to reuse styling in
another frame, page, or project. Copy a text frame’s base typography or a vector path’s fill,
stroke, and shadow. Paste applies the appearance to compatible unlocked layers in one undoable
edit. It retains the target geometry, data bindings, and named style links. The keyboard shortcuts
are Ctrl+Alt+C and Ctrl+Alt+V (⌘⌥C and ⌘⌥V on Mac).

Open [Folio](http://127.0.0.1:5187). Use the page and layer lists to navigate, or select a visible object
on the page. The navigator shows page thumbnails as you scroll them into view. Drag the object to move it,
drag an edge or corner handle to resize it, or drag the round
handle above it to rotate around the current pivot. Shift preserves proportions during resizing and snaps
rotation to 15° steps. Alt resizes from the center. Escape cancels the current transform.
Rotated text and table frames reflow as you resize them and keep their type size.
In **Transform**, Auto measures X and Y from the top-left of the visible bounds and uses the
object center for resizing, scaling, and rotation. Choose one of the nine reference points to
use a specific pivot. A magenta marker shows that point on the canvas, and the rotation handle
uses it too. Set the Transform units independently of the rulers. Width and height follow the
object’s own axes and stay the same as you rotate it at the page level. When editing inside a
group, measurements use the group’s coordinate system. Enter exact dimensions to resize artwork
or reflow a text or table frame at its current type size. Turn on **Keep proportions** to retain
the width-to-height ratio during numeric resizing or scaling.
Hold Space and drag, drag with the middle mouse button, or turn on **Pan** to move around the
canvas. Ctrl-scroll or ⌘-scroll zooms around the pointer, including on either page of a spread.
Select artwork and choose **Fit selection** or press Shift+2 to frame it in the viewport.
Click the zoom percentage or press 0 to fit the full page or spread again.
Hold Shift when selecting to build a multi-selection, or Alt-drag on the canvas to draw a
selection box. In **Layers**, drag a layer’s icon to
move it or the selected layers in the stack. Use **Arrange** to bring objects to the front or
send them to the back. With a layer name focused, Alt+Up and Alt+Down move it one step, and
Alt+Home and Alt+End move it to either end of its stack. In **Arrange**, align top, bottom, sides,
or centers to the selection, page, margins, or a key object. A dashed outline marks the key object. It stays in place and can be locked. Use **Horizontal spacing** or **Vertical spacing** to equalize gaps using the objects’
transformed bounds. Each arrangement is one undoable edit.
With **Align to** set to **Key object**, use **Match width** or **Match height** to size the other
unlocked objects around their centers. Matching measures along each object's own axes. Text
and table frames reflow at their current type size. Use **Keep proportions when matching** to
resize both axes by the same factor. Locked layers and life-size specimens keep their size.
Attached captions continue to follow their photos.
Use the inspector to group or ungroup objects. Double-click a group or choose **Edit group** to edit its layers in place.
The rest of the layout stays visible. Use **Exit group** or Escape to return one level.
Choose **Repeat grid** in Arrange to lay out a selection in rows and columns. Enter the gaps in
points, inches, centimeters, millimeters, or pixels. The canvas previews the copies and shows
when they extend past trim. The first position is the original selection, and creating the
copies is one undoable edit. Each repeated table has its own source copy.
Open **Find** or press Ctrl+F / ⌘F to search across pages, linked stories, master artwork, and reusable
graphics. Enter jumps to the next match and Shift+Enter goes back. Results show the matching text and
take you to its frame. Match case and Whole words narrow the search. Replace and Replace all preserve
inline styling and act on editable copy, including the prose around inline data fields. Values
supplied by data, chart and table labels, and locked copy appear as read-only results. A bulk
replacement is one undoable edit.

Open **Preflight** from the toolbar to check the current printed report before generating a PDF.
Filter the list by layout, data, or links. Choose a result to select its frame, master, or
reusable graphic, including objects inside groups. Page numbers reflect the printed order
after conditional visibility and table continuations. **Print proof** and **Export PDF**
offer the same review when the report has issues. Expand **Omitted text** on an overset
paragraph in Preflight or in the inspector to see which copy will be left out of the PDF.
For an independent text frame, **Grow frame to fit** in the inspector adds just enough height
to fit within the page. It keeps the top edge and width fixed. The edit can be undone.
Preflight also warns when a text run crosses the page trim or its master edge. Select the
warning to locate the layer or graphic placement. These warnings let you review intentional
bleed while keeping the PDF available.
Use **Review notes** in Print Proof to pin feedback to a page. Enter trim-relative coordinates
in points or choose **Pick position** on the proof. Open a pin to edit or resolve its note.
Notes travel with the editable project and stay out of the PDF. Trial proofs show notes
read-only on authored pages.
Open **Print proof** to review the generated PDF using its trim box, bleed box, or full sheet.
Full sheet includes crop marks when enabled. Turn on **Print guides** to switch to Full sheet
and see the trim and bleed outlines from the generated PDF. The guides are visible only in
the proof. With the page selected, enable **Fill page and bleed** in **Page background** to
print a solid color behind the page artwork through the bleed edge. For a sample cover with
a Paper layer, Folio suggests that color. The proof opens on the current page. Use the page
list or arrow keys to move through the document. Any export issues are listed before handoff
and link back to the editor.

Use **Open** with a local PDF of up to 512 MiB to open the PDF viewer. Navigate its pages, search
and copy text, inspect reading order, or compare it with another PDF. **Download PDF** returns
the original bytes under the original filename. The file stays in the browser and the open Folio
project remains available after closing the viewer. The browser reads the ranges PDF.js requests.
Memory use still depends on the PDF and the pages you open. Editable reports use `.folio.json`.
[PDF.js range transport](https://mozilla.github.io/pdf.js/api/draft/module-pdfjsLib-PDFDataRangeTransport.html)
To recreate a layout, open the destination Folio page first. Open the PDF, choose its source page,
and select **Use as canvas reference**. Folio fits that page over the design without stretching it.
Adjust **Opacity** or **Show reference** as you draw and edit. Each design page can hold one
reference for the active project session. References stay out of saved projects and exports.
Choose **Add tracing page** to insert a blank page after the current page at the PDF's displayed
size and orientation. Folio rounds dimensions to whole points. **Open source PDF** returns
to the same page in the viewer so you can place a different reference or trace the next page
without choosing the file again.
Choose **Import page text** in the viewer to place selectable left-to-right text in an editable
group on the current design page. Folio fits baseline positions and rotation to the page using
the same geometry as the tracing reference. Open the group to edit text runs individually.
Imported text uses Folio fonts and the default ink. The viewer reports text it cannot place.
Scanned images require OCR before their text can be imported.
To edit a recovered headline or caption together, open the group, Shift-select consecutive
text layers in **Layers**, and choose **Combine text lines**. Folio creates one editable frame
from evenly spaced lines that share a size and alignment. The frame keeps the line breaks
and leading, and brings slightly offset lines onto a common edge or center.
[PDF.js text extraction](https://mozilla.github.io/pdf.js/api/draft/module-pdfjsLib-PDFPageProxy.html#getTextContent)
Choose **Import page photos** to recover individual raster images in a group of editable frames.
Folio keeps their displayed position and clips, renders them separately from the page artwork,
and embeds the recovered pixels in the project's image library. Grouped or repeated PDF images
can be skipped. Imported photos use the project's normal image limits.
[PDF.js rendering](https://mozilla.github.io/pdf.js/api/draft/module-pdfjsLib-PDFPageProxy.html#render)
Choose **Import page shapes** to recover supported solid fills and strokes as editable paths.
The group appears behind existing artwork. Open it to edit anchor points, colors, or strokes.
The importer skips unsupported drawing operations, such as gradients, compound or clipped paths,
and custom dash patterns. [PDF.js operator list](https://mozilla.github.io/pdf.js/api/draft/module-pdfjsLib-PDFPageProxy.html#getOperatorList)
Use **Pick color** to sample the reference preview at its original opacity. Click the artwork or
enter image pixel coordinates. Copy the hex value or apply it to selected editable text or vector
artwork. A shape with a solid fill takes the sampled fill color. An outlined shape or open path
takes it as a stroke color. The change is undoable.

Follow internal links in the proof with a click or the keyboard. **Back to link** returns
to the source page, zoom, page box, scroll position, and link. The proof reads the links and
printed page labels from the same PDF it displays and downloads. [PDF.js annotations](https://mozilla.github.io/pdf.js/api/draft/module-pdfjsLib-PDFPageProxy.html#getAnnotations)

Use **Find in proof** or Ctrl+F / ⌘F inside the proof to search the exported PDF. Enter and
Shift+Enter move between matches, and the selected match is highlighted on its page.
You can select and copy the PDF text directly in the proof. Search includes the full PDF page.
Use **Full sheet** to see a match outside the current page box. [PDF.js text extraction](https://mozilla.github.io/pdf.js/api/draft/module-pdfjsLib-PDFPageProxy.html#getTextContent)

Choose **Compare PDF** in Print Proof and open a local reference PDF of up to 512 MiB. The Folio
proof and reference are displayed at the same scale. Change the reference page to align documents
with different pagination. Use **Differences** when the displayed page bounds match. Magenta
marks pixels whose largest color-channel difference exceeds the tolerance. The comparison uses
a fixed raster for each page pair, so zooming leaves the result unchanged. The reference stays
in the browser, and the comparison leaves the downloaded proof bytes intact.

Choose **Photo resolution** in Print Proof to see the effective pixels per inch of each photo
placement. Compare against a target and filter by page or by placements below target. The
check measures the full bitmap at its printed scale, including crop zoom, grouped transforms,
master pages, and reusable graphics. Select a result to locate its photo or graphic instance.
Choose **Organize pages** under the page list to rearrange the report on a thumbnail grid. Drag pages
before or after another page, or use **Move earlier** and **Move later**. Shift selects a range, and
Ctrl-click or ⌘-click adds or removes individual pages. The editor keeps the same active page after
you apply the draft. Page links and master assignments stay attached to their pages. If a move puts a
linked text or table frame ahead of an earlier frame, the organizer flags it. Select **Reflow linked
frames in page order** to preview the redistribution of text and rows in the thumbnails before applying.
The entire arrangement is one undoable edit.
Turn on **Spread** to see facing pages at the same scale. The cover stands alone, followed by
pages 2–3, 4–5, and so on. Click either page to edit it in place. Drag top-level artwork across the
gutter to move it to the other page. Folio previews the move on the destination and keeps the
object's size and shape, including on mixed page sizes. Escape cancels the drag,
and Undo restores the previous page and position. A spread is an editor view. PDFs retain
separate pages.
Turn on **Flow** to see linked text and table frames on the canvas. Arrows connect frames
that are visible in the layout, including across a spread. The ports at a frame's edges
jump to its previous or next continuation. A red port flags overset text or rows.
Use the plus port on a selected text frame, then click the input port of an independent
frame to link it. Escape cancels linking. A table's plus port adds a frame on the next page.
In Text flow properties, **Split story after frame** separates the copy at that frame's current
break and preserves the text and inline styles on both sides.
These guides are editor controls and stay out of the PDF.
Use **Report colors** in the toolbar to find the recorded paint colors used across the report.
Choose an original swatch, enter a replacement, and switch between **Current** and **Proposed** to
compare a page. Apply the changes together or reset individual swatches later. A color override
changes matching fills, strokes, gradient stops, and shadow colors in the editor and PDF while
preserving the authored color values, opacity, and image pixels. Overrides belong to the open report,
so artwork brought in from another project uses the destination report's color overrides.
Name a swatch with **Template color key** to make it replaceable for each edition. If the
template has color keys, its data contract includes a `colors` object. Provide a six-digit hex
color or use `null` to restore each swatch's authored color. Unkeyed replacements stay in
the template. Trial proofs, batch export, and MCP use the same replacements. To define them in
an MCP design, supply `colorInputs: [{key: "accent", source: "#0c5959"}]`.
Open **Place image** to browse the sample photos and the images embedded in the project.
**Import image** places an image immediately. **Add to library** embeds it for later use.
Select **Details** to see an asset's dimensions and where its source objects live, including
masters and reusable graphics. **Replace source** updates every reference in one undoable
operation. Existing masks, crop frames, and focal points stay in place. An uncropped replacement
fits inside a frame set to the old image bounds, which stays fixed on later replacements. **Replace photo** in Properties updates the selected placement.
To exchange two existing photos, select their frames and choose **Swap photo sources** in
Arrange. Each frame keeps its crop, focal point, caption, and template image key. Undo restores
both sources together.
You can rename project assets or remove unused ones from the library.
Choose **Print detail** under **Import quality** to retain more source pixels when placing or
relinking a high-resolution photo. Folio first adjusts JPEG quality and then reduces pixel dimensions
as needed to fit the image budget. Both import modes preserve the existing frame when you relink a source.
Choose **Edit crop on page** or double-click a photo to reframe it in the layout. Drag the photo
inside its fixed mask, use the arrow keys for fine adjustments, and use **Photo zoom** to scale
around the current crop. **Show outside frame** reveals the discarded area while you work.
Press Enter or choose **Apply crop** to record a single undoable edit, or press Escape to discard
the preview. The guide and outside preview stay in the editor.
For a straight, rectangular photo on a page, **Fill page trim** fits its frame to the cut edge.
Use **Fill page bleed** to cover the bleed too. Both keep the source proportions and crop
focus, reset crop zoom to 100%, and leave the photo editable.
Enable **Position photo independently of mask** to enter the bitmap’s left, top, width, and
height in points in the layer’s coordinate space. The mask stays fixed. Entering both dimensions
also lets you compensate for unequal scaling on a parent group. You can still drag or nudge
the photo on the page. Turn independent positioning off to return to the stored fit and focus.
MCP image layers accept the same coordinates through `photoPlacement: {x, y, width, height}`.
A data-driven photo replacement keeps these dimensions. Use automatic fit when the placement
should follow the replacement image’s aspect ratio.
Open **Versions** to capture a named checkpoint and compare it with the current draft. Choose a
page to see the two layouts side by side, including pages added or removed since the checkpoint.
Zoom and pan the previews together. **Restore version** saves a recovery copy of the current
draft first and can be undone in the editor. Versions are stored separately for each project in
this browser. **Download version** saves the selected checkpoint as a portable project.
The Pen tool draws open lines and closed shapes. Drag when placing a point
to create Bézier handles, then use the Node tool to adjust the path. Select a closed path and a
photo to use the path as a custom photo mask. Rectangles and closed paths support solid or
multi-stop linear fills. Each stop has its own color and opacity, so a fill can fade into the photo
or artwork beneath it. **Fill opacity** adjusts the whole gradient. PDF export uses native
shadings and a soft mask for the fade. Choose **Draw gradient direction** to set
the angle by dragging on the page, or type an angle in Properties. Hold Shift while dragging to
snap to 15° increments. Existing single-contour artwork can use these controls through
**Edit path and gradient**. Give a closed shape a solid, dashed, or dotted border, or set its
fill to **None** to draw an outline. Open lines and borders share width, color, opacity,
cap, and join controls. PDF export keeps the strokes as vectors.
For an open path, enable **Tapered stroke** and set **Stroke end width** in points. Folio
interpolates the width along the path and uses a continuous ribbon with flat ends. Set the
end width to zero for a pointed tip. The centerline and its Bézier handles remain editable,
and shared shape styles carry the stroke profile to linked paths. MCP accepts `stroke.endWidth`.
Use **SVG path data** to copy or replace a vector centerline or outline in layer points.
On a photo with a custom outline, choose **Edit mask nodes** to move its anchors and Bézier
handles directly on the page. Use **Mask path data** to copy or replace one closed SVG path
in layer points using absolute `M`, `L`, `C`, and `Z` commands. Editing the mask keeps the
bitmap at its current position and size by enabling independent photo placement. Use **Undo**
to restore the previous mask and crop settings.
For cumulative photo tints, choose **Stacked fade**. Set the angle, distance, tint count,
opacity per layer, and darkest end. Folio clips overlapping translucent vector fills to the
shape, so the tint builds up toward the darkest end in both the editor and the exported PDF.
Template authoring accepts `kind: "stacked-fade"` with `color`, `angle`, `extent`,
`layers`, `opacity`, and `darkest`. Extent and opacity use fractions between 0 and 1.
Select a shape, path, or photo to enable **Drop shadow** and adjust
its color, opacity, blur, and offsets. Photo shadows follow the crop mask. The project stores
the effect settings. PDF export adds a losslessly compressed shadow image beneath the
native artwork. Placements with identical shadow rasters share one PDF image.
Use **Save as shape style** to share a shape’s fill, stroke, and shadow. Select that style
on other shapes, including shapes on a master page or in a reusable graphic. Open paths
share styles with other open paths. Closed shapes can also share gradients. Editing
paint on a linked shape changes that shape locally. Choose **Update style from selection**
to publish its appearance to the other linked shapes, preserving local fill, stroke,
and shadow overrides. **Reset shape appearance** restores the shared style on one shape.
Choose **None** to detach a shape and keep its current appearance. Page import carries the style with the artwork.
The four edge rulers can use inches, centimeters, or CSS pixels. The optional
grid and snapping share the ruler subdivisions. **Page layout** sets margins and bleed on each edge.
Use **Margin all sides** or **Bleed all sides** to set the same measurement on four edges
in one undoable edit.
**Layout guides** reveals the trim, margins, editable bleed area, and custom guides. Purple
ticks on all four rulers mark the margin positions. Drag a purple tick along its ruler to adjust
that margin. Hold Shift to snap to ruler divisions, or enter the margin under **Page layout**.
Zero is at the trimmed page edge, with
negative ruler positions in the top and left bleed. Drag from a top or bottom ruler to add a
horizontal guide, or from a side ruler to add a vertical guide.
Hold Shift to snap the guide to ruler ticks. Select a guide to enter an exact position or remove
it. Guides on a master carry across its assigned pages. Object snapping uses visible guides.
Use **Column grid** on a page or master to divide the space inside the page margins into
2–12 columns. Set the gutter in the current ruler units. A page can inherit its master’s grid,
use its own grid, or turn columns off. Inherited columns and gutters fit the receiving page’s
margins, including on a different page size. With **Layout guides** and **Snap** on, artwork
snaps to the column edges as you draw or move it. Column guides stay out of the PDF.
Use **Baseline grid** on a page or master to set a typographic spacing and an offset from
the top margin in points. Pages can inherit those measurements from a master, override
them, or turn the grid off. In a text frame, turn on **Align to baseline grid**. Lines move
to the next available grid line while respecting the frame’s leading and available height.
Each linked frame uses the grid of its own page. Folio suspends alignment for rotated,
grouped, and vertically scaled frames. **Layout guides** shows the grid while you edit.
The PDF has the aligned text positions and omits the guides.
Alignment guides appear only in the editor. New continuation frames use the page margins. PDF export
writes native trim and bleed boxes and can add crop marks outside the bleed area. Smart guides align the edges or centers of objects while moving. Double-click a
title, caption, or watermark to edit it in place. With the object selected, F2 also opens
the editor. Press Enter to apply or Escape to cancel.
Use **Add watermark** to place translucent text on one page or all pages. Center it on each page,
or choose **Exact baseline** to position the start of the text by its distance from the left
and top edges in points. The angle rotates the text around that baseline origin. Exact coordinates
are reused on every page when you select **All pages**. Select a watermark placed with this tool
and choose **Edit watermark** in the **Arrange** section to revise its text, size, opacity, angle,
color, or placement. Editing updates the selected watermark as one undoable change.
Double-click a paragraph to edit it on the page with live preview. Select words in the text editor to apply a
font, relative size, or color. **Bold** applies Lato Bold. Selected formatting stays with the text
as it flows between linked frames. In an independent paragraph, select words in **Text**
and choose **Insert data field** to replace them with a live cell value or a difference between
rows or columns. Folio displays the resolved value on the page and a numbered placeholder
such as `{{1}}` in the text editor. Format the placeholder to style the whole value.
Choose **Text based on a comparison** to write separate phrases for lower, equal, and higher
values. Compare with a named row or the lowest value in all other rows. Include `{gap}` in a
phrase to show the absolute difference. The text reflows when the data changes.
Choose **Value from the highest or lowest row** to rank rows by one numeric column and insert
the corresponding value from another column. Supply tie text when multiple rows can share the
same rank. Folio reports a preflight issue if the rank is tied and no tie text was supplied.
Turn on **Require one row to lead in both columns** when a recommendation depends on two measures.
Choose the second ranking column and direction. The alternative wording is used when either
ranking has a tie or the two rankings have different leaders.
Select a photo and choose **Add caption**, or select a photo and an independent single-column
paragraph and choose **Attach selected text as caption**. Choose above or below the photo and set the
gap in points. The caption follows the visible photo frame, wraps to its width, and stays upright
when the photo rotates. The caption supports ordinary paragraph styling and data fields. Use
**Detach caption** to keep it as an independently positioned frame.
Use **Continue on next page** to flow copy and its live fields into a linked frame. Edit
the shared text or its fields from any frame in the story. **Detach data fields** keeps the
current values as editable text throughout the story. Splitting a story keeps each field
intact and moves its binding with the placeholder.
Choose a **Paragraph style** to share font, size, leading, paragraph spacing, alignment,
and color across pages. **Manage paragraph styles** edits the shared definitions.
A selected paragraph can keep local overrides, reset them, or detach from its style.
Use **Save as paragraph style** to reuse the current appearance. Template text objects with
a simple fill and text run can enter this workflow through **Use paragraph styles**.
Set **Space after paragraph (pt)** to add a gap after an explicit line break. Wrapped
lines use the normal leading. A paragraph starting a new column or linked frame begins
at that frame’s first baseline, and shrink-to-fit keeps the paragraph gap in points.

Select **Use exact line spacing** in Properties to keep text at the specified leading when
mixed sizes or fallback fonts would otherwise increase the spacing. A baseline grid or text
wrap can still move lines. Allow enough space for the tallest glyphs.
Select **Keep font for supported characters** to apply fallback to individual unsupported
characters. This keeps numerals in the chosen font beside a symbol that needs another font.
Drag a text frame to reflow its contents or link
it to a continuation frame across pages. Overset frames are flagged on the canvas and before export.
Choose up to four **Columns** for a text frame. Set the **Column gutter (pt)** in Properties or
drag a blue gutter edge on the selected frame. **Fill in order** fills each column to the frame's
height before moving to the next. **Balance when text fits** evens out the columns if the remaining
story fits in the frame. Longer stories continue into linked frames using their own column settings.
In **Paragraph breaks**, turn on **Keep two lines at paragraph breaks** to avoid a single line
at the bottom of a column or frame, or at the top of its continuation. Each explicit line break
starts a new paragraph for this setting. Folio uses the text styles and widths of both regions
and falls back to normal flow when moving lines would leave more text overset.
The gutter guides are visible on the selected frame in the editor.
Wrapping and alignment use the advances of the actual PDF fonts. For a photo or closed shape,
select **Around frame** or **Around outline** under **Text wrap**. Set **Wrap gap (pt)** to control
the space between the artwork and the text. Each line uses the widest clear span in its frame.
Text reflows as you drag the artwork. PDF export uses the resulting text positions, including
text that flows to linked frames. The inspector edits text, wrap width,
leading, font, color, transforms, and opacity
where supported by the selected object. Charts support columns, bars, lines, and mark stacks. A mark stack draws one bar per unit
and can use its total as the heading. The Grid cover uses an editable nine-column mark chart.
The cover chart, dispatch total, and its numerical paragraphs share the **Evening dispatch**
figures. Choose **Edit dispatch data** from a linked item to update the source.
To author the dispatch plot from a blank page, choose **Stacked marks by series** on a new chart.
Link a table and set **Value per mark** to 2 MW. Use Solar directly, subtract Solar from Calm output
for Wind delivered, and subtract Calm output from Schedule for Short of schedule. Set the legend
labels and colors in the series controls. Series run from the bottom to the top of each stack.
A blank input leaves a gap for that stack. Values must be non-negative multiples of the value per mark.
Use a **Calculated total** chart to place a single live figure from a table column. A linked series
can subtract a second column and apply a multiplier. The Grid's cover stacks and dispatch total
subtract Calm output from Schedule and multiply by 0.5 to convert half-hour power to energy.
Set **Values below zero** to **Use zero** when output above schedule means no shortfall.
Those figures and the lease analysis share one table.

On page three, select **Battery lease scenarios** to edit the
three power ratings, energy limits, lease prices, or proposed trial. The comparison recomputes
chronological coverage, marginal costs, and the lease break-even threshold using the shared dispatch data.

Choose **Place lease comparison** to build a new comparison. Enter consecutive half-hour
shortfalls in MWh, or link a source table. To use the table behind the stacked dispatch chart,
select Schedule as the value, subtract Calm output, and choose **Average power in MW**. Folio
converts the difference into MWh per half hour and treats output above schedule as zero shortfall.
Choose the interval, edit the three lease options, and set the trial date, expected calm evenings,
shortfall charge, and review threshold. **Insert linked trial summary** creates text frames that
follow the proposed option and computed coverage.

Choose **Stacked columns** or **Stacked bars** to compare contributions across categories.
Positive and negative contributions accumulate independently from zero. A blank value draws no
segment. Reorder series to change their position in the stack and the legend.
On line, bar, and column charts, choose **Legend placement** to place the legend above or
below the plot or hide it. Measured labels use extra rows when the legend is narrow. Line-end
labels take precedence when enabled. MCP accepts `legendPlacement` with `above`, `below`,
or `hidden`.

Use **Chart scale and target** on a line, bar, or column chart to fix the minimum, maximum,
and number of intervals across reporting periods. A fixed bar or column chart includes zero.
Set a target value and optional label to draw a native dashed reference line. An automatic
scale includes the target in its range. Preflight flags fixed scales that would clip data or
put the target outside the plot. For stacked charts, the scale must fit the accumulated totals.
On a line chart, choose **Calendar dates** for a horizontal axis that reflects the time between
readings. Use distinct `YYYY-MM-DD` dates in increasing order in the label column. Choose the
tick interval in days. Folio widens the interval if the labels would crowd the plot. Clear
**Show chart title** when the report uses a separate heading.

For a standalone mark chart, enter manual values or
link one numeric table column, then set the spacing, color, and caption. Choose a table in **Data source**, then select the label
column and up to four value columns. Linked charts update when the table changes, plot signed
values around zero, and leave gaps for blank cells. Line charts can fit the value axis to the
data, and all chart types can label the value unit. Use **Draw range on chart** to drag across dates
or categories, or choose the endpoints in **Highlighted range**. Add a caption and show readings
at the end of the range. **Comparison fill** shades the difference between two series, stops at
gaps, and follows the lines where they cross. The range follows its category labels and the fill
follows the selected table columns. **Series labels** can sit beside the line ends. These controls
let you rebuild the canopy-temperature chart from the original readings.
Under **Line plot styling**, set the line width, marker shape and size, and grid color. Anchor
a highlighted range to the selected points when the boundary should fall on the actual
readings, then set its side padding and top extension in points. Its caption can sit inside
the range or below the plot.
Open **Line chart label typography** to set axis and end-label fonts, sizes, and offsets.
Under **Highlighted reading placement**, choose a series and place its reading above or below
the point. Set the distance to the label baseline and optionally pick a label color. The
reading remains tied to its series and follows the value when the source data changes.
**Detach chart data** freezes the displayed series. Use **Copy values to a new data page** to turn a template figure’s data into an editable
table for new charts. The Grid evening dispatch figure and Leaf canopy temperature figure support direct
data edits in the inspector. The greenhouse results table also supports direct edits. It recalculates
median temperatures and water use per kilogram, and updates the linked narrative. You can detach
a linked paragraph to write your own copy. New tables
accept spreadsheet paste or CSV files with headers, column widths and alignment, and repeated
headers on continuation pages. CSV reimport keeps chart links when matching column headers move.
Select a column in **Edit cells** and choose **Calculation** to create a ratio, median, or lookup.
A ratio combines two columns in the same row and can apply a factor. A median matches each row's
label to a column header in another table. A lookup matches that label to a unique source row.
Calculated cells preview changes while you edit and stay read-only. Source tables travel with
copied or imported pages, including tables without visible frames. CSV imports retain calculated
columns. Export review flags missing references, invalid values, and circular calculations.

Open **Table print view** on a table to filter, sort, or group the rows shown in the report.
Use **Group rows by** to collect matching values under a section heading. Folio filters and
sorts first, then orders groups by their first appearance in that result. Continuation frames
repeat the current section heading and mark it as continued. A heading stays with its first row.
Use **Hide grouping column in print** to show the group name only in the section heading.
Select **Subtotal columns** to add exact decimal sums of the printed rows. Blank cells are
skipped. A subtotal stays with the last detail row and uses the column's number format.
An import or copy that cuts through a group keeps the selected rows and drops subtotals from
that table copy.
The same view applies to linked table frames and generated continuation pages. Edit cells,
charts, calculations, and template input JSON continue to use the source rows in their original
order. Text filters compare case-sensitively. Text sort ignores case, and numeric sort keeps
equal values in source order and places blank or nonnumeric values last. If a column used by
the view disappears, export review identifies the rule that needs repair.

Select a table and drag a column divider on the page to resize its two neighboring columns.
The table keeps its frame width, and linked frames reflow as you drag. For keyboard editing,
open **Edit cells**, focus a column header, and enter its **Column width weight**.

Use **Table highlights** to color a whole row or a cell when a column meets a condition.
Choose a fill, text color, or both. Put more specific highlights first. When rules overlap,
the first matching rule for each cell supplies its colors. Highlights follow the data through
sorts, filters, and continuation pages, and the PDF writes them as native table paint and text.

Open **Column formats** on a table to print numbers, currency, percentages, or dates in
the chosen locale. Folio formats the visible cells before measuring and paginating the table.
Blank cells stay blank. Sorting, filtering, highlights, calculations, and the source sheet
use raw values. Preflight identifies invalid formatted values by their source row and column.

Open **Masters** and choose **New master** to design shared headers, footers, backgrounds, or
watermarks. On a report page, choose a master in **Page master**. Apply it to individual pages or to
the whole report. Each master object can appear behind or above page objects. A master scales
proportionally and centers on pages with a different size. Use **Insert page field** to place a page
number, current and last page number, page count, document title, or page name. The fields update as
the report changes, and **First page number** sets the starting label.
Use **Running chapter title** for the latest level-one bookmark and **Running section title**
for the nearest bookmark at any level. **Page within section** starts at 1 for each bookmark
and includes that section's continuation pages. These fields stay blank before the first bookmark.
Page fields use the printed page order and skip pages excluded by the current data.

Photo, table, and text edits stay in the editable project. You can place, replace, or import photos,
then adjust their crop,
focal point, and mask. Watermarks can be added to one page or to every page in the report. Each project autosaves as a separate draft in browser storage, while **Save project** downloads a
portable file. Use **New** to start from a blank Letter, A4, Legal, A3, or custom page, or to create
an independent copy of one of the report templates. **Import pages** inserts selected pages from
another Folio project after the active page. Shared table data, fonts, styles, masters, and
graphics travel with the pages that use them. If you import only part of a flowing story or
table, the selected frames keep their visible content. Links to omitted pages can be reassigned
in Properties. Change the page width or height without changing object dimensions. Photo crop
width and height adjust the frame while preserving the photo's proportions.


Choose a **Bookmark level** in Page properties to put the page in the document outline.
From **Outline**, choose **Insert table of contents** to list the other bookmarked pages on the
selected report page. Select the frame to set the included levels, dimensions, typography, and
dot leaders. The entries use the printed page numbers, including any generated table continuations.
Click an entry in **Preview links** or in the exported PDF to jump to its page.
The **Outline** tab previews the hierarchy, and PDF bookmarks use the page names. To create a
jump, draw a **Link area** or select an object and choose **Add page link**, then choose its
destination. **Preview links** lets you follow links in the editor. Reordering pages preserves
their destinations. Export preflight identifies unresolved links when a destination is removed.

Select artwork and choose **Create reusable graphic** to put it in the **Graphic library**.
Place multiple instances across report pages and master pages. Each instance keeps its transform,
while **Edit shared graphic** updates the artwork across all instances. A nested graphic cannot
reference itself. **Detach from graphic** makes that instance an independent editable group.
Graphics travel with the project and can be copied into another project with their assets.
Choose **Import SVG** in the Graphic library to place line art as an editable group. Folio
accepts single-contour paths and basic shapes with solid fills and strokes. SVG transforms,
curves, and simple inline styles carry through to editable nodes and native PDF paths. SVG
text, gradients, compound contours, and embedded images require a different import workflow.
[svg-pathdata](https://github.com/nfroidure/svg-pathdata)
Inside a shared graphic, select a text layer and turn on **Allow text overrides on placements**.
Then select a placement and edit its **Placement text**. Each placement can have its own copy
while sharing the typography, frame geometry, and surrounding artwork. **Use shared text**
restores the definition’s copy. For paragraphs, replacement text uses the frame’s base
formatting and reports overset in Preflight. A shared paragraph can use live data for its
default copy. Detaching a graphic keeps the placement’s text.
Choose **Link to data** on a placement to use an existing table field. The data picker
supports row selection, calculations, and formatting. In **Data fields**, edit the text
pattern to add copy around its numbered placeholders, insert more fields, or edit an existing
field. Editing the resolved copy directly makes that placement’s text local.


On page two of **How a Leaf Learns Summer**, select a leaf specimen to change its physical
length in centimeters. The longest-leaf heading updates with the measurements. Scorch spots
follow the trial results, including partial spots for fractional counts. Use **Edit trial
results** to change the source, or detach the count to edit the illustration independently.

To build a new plate, choose **Place leaf specimen** and click where the base of the blade
should sit. Set the length, spot count, shape, caption, and color in Properties. To use a table,
choose **Specimen source**, then map the label, length in centimeters, and scorch columns.
Select a unique row label for each leaf. Edits to the table redraw the plate, and CSV reimports
preserve the links when rows and matching headers move. Export review flags missing or invalid
measurements. Choose **Manual measurements** to keep the displayed values and unlink the source.
Print at 100% to preserve the physical scale.

## Verify

Run the Angular and shared TypeScript unit tests with Vitest through the Angular CLI.
Place `.spec.ts` or `.test.ts` files next to the code in `angular/` or `runtime/`.
The unit tests use jsdom and can run without the ASP.NET Core host.

```sh
npm test --prefix samples/OpenNetPdf.Samples.ReportStudio
```

The browser test requires Playwright in the local Node environment. It accepts an absolute module
path via `PLAYWRIGHT_MODULE`, a browser binary via `CHROMIUM_BINARY`, and a server port via
`STUDIO_URL`. With a running studio, use:

```sh
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/browser-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/text-flow-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/text-fit-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/paragraph-breaks-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/contents-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/data-text-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/field-format-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/text-style-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/paragraph-style-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/running-heads-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/unicode-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/table-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/table-calculation-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/table-print-view-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/table-highlights-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/table-column-format-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/stacked-chart-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/linked-chart-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/line-annotation-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/chart-scale-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/chart-mcp-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/chart-group-mcp-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/lease-mcp-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/reading-order-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/proof-comparison-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/font-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/vector-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/master-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/page-layout-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/page-import-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/navigation-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/graphic-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/graphic-slots-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/graphic-template-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/graphic-slot-data-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/gradient-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/shadow-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/line-editor-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/mark-chart-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/stacked-mark-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/dispatch-link-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/reserve-study-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/reserve-authoring-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/leaf-specimen-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/specimen-authoring-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/layer-order-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/group-edit-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/alignment-guide-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/column-grid-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/baseline-grid-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/arrange-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/repeat-grid-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/text-wrap-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/text-columns-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/transform-handle-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/transform-panel-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/find-text-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/print-proof-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/local-pdf-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/pdf-reference-color-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/pdf-text-import-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/pdf-photo-import-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/pdf-vector-import-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/svg-import-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/proof-notes-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/preflight-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/template-preflight-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/page-organizer-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/report-colors-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/facing-pages-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/frame-flow-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/photo-library-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/project-versions-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/canvas-navigation-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/photo-crop-edit-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/photo-caption-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/photo-swap-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/match-size-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/watermark-placement-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/stroke-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/shape-style-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/vector-authoring-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/photo-resolution-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/print-photo-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/template-data-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/named-values-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/template-authoring-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/template-pagination-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/conditional-page-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/repeat-pages-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/template-images-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/record-photo-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/transparent-photo-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/navigator-test.mjs
```

### Measure editor and export performance

With Folio running, pass the rebuilt Grid template to the browser benchmark from the repository
root. It measures the three-page project and a 30-page document that shares the same report data
and artwork across ten copies of its layout.

```sh
node samples/OpenNetPdf.Samples.ReportStudio/scripts/report-performance.mjs \
  artifacts/report-studio/rebuilt-sample-templates/the-grid-at-dusk.folio.json \
  artifacts/report-studio/editor-performance/current
```

The script opens a local Folio file and reports project loading, page navigation, organizer
opening, and end-to-end PDF export times. It also records Chromium DOM node counts and retained JavaScript heap after an explicit
collection. The heap figures describe the browser renderer. Each run checks that the last page's
thumbnail loads when scrolled into view and that the exported PDF has the expected number of
pages. Set `STUDIO_PERF_ROUNDS` to change the default of three samples per report size.

### Rebuild the two sample reports from blank projects

With the Studio host running, run the following from the repository root. Use a fresh output
directory to keep previous proof files out of the assembly.

```sh
export STUDIO_TEST_OUTPUT="$(mktemp -d)"
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/reserve-authoring-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/scripts/reports/assemble-grid-report.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/specimen-authoring-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/line-annotation-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/scripts/reports/assemble-leaf-report.mjs
```

The component scripts create the lease and dispatch pages, specimen plate, and canopy chart
through the editor. The assembly scripts start new blank reports and import these newly authored
component pages. The original sample projects supply reference copy, data, and geometry.
Both assembly workflows save editable Folio projects and native PDFs, then reopen the projects
and check that the next export matches the saved PDF byte for byte.

Unchanged template exports can also be compared directly against the two PDFs generated by
`OpenNetPdf.Samples.ReportSamples`. The templates preserve their native drawing commands.

The remaining report illustrations are editable vector objects. Edits to figure data update the
selected figure. Narrative outside the linked greenhouse paragraphs remains independently editable. Text objects, paragraphs, and page fields support accented Latin characters, publication
punctuation, and symbols such as ° and €. Text stays searchable in PDF. If a font lacks Unicode
embedding support or coverage, Folio uses a compatible project font for those words. The four
sample fonts and TrueType fonts imported through **Manage fonts** can be used in the editor.
Imported fonts are checked by OpenNetPDF and travel with the editable project. Photo and font credits are in the [report samples README](../OpenNetPdf.Samples.ReportSamples/README.md).

To assemble the three-page greenhouse report through the editor, generate its two component
projects and run the assembly script. The output contains an editable Folio project and a
Letter-size PDF. The cover photograph is clipped to a leaf outline drawn with the Pen tool.
Open **Leaf cover artwork** to reframe the photo or edit the half tint, midrib, and eighteen
veins. The veins share a tapered stroke style. The harvest table calculates medians from the canopy readings, looks up scorch
counts from the specimen measurements, and divides 42 days of water use by harvested kilograms.
Daily water use and harvest weight remain editable source values. The specimen-page summary
uses inline fields for the two harvest weights, their difference, and water use per kilogram.
The analysis page uses a weekly calendar axis for the midday readings, an arched photo crop,
and a two-column conclusion. Its opening paragraph reads the 30 July peaks from the chart's
source data and the trial medians from the calculated harvest table.
All three pages have individually positioned translucent trial watermarks.
On the life-size plate, **Place specimen results** creates a matrix connected to the same
harvest table as the analysis page. The three source rows use the labels **Open bay**,
**30% shade**, and **50% shade**. The five measure rows update from the selected source
columns, including calculated columns.

```sh
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/specimen-authoring-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/line-annotation-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/scripts/reports/assemble-leaf-report.mjs
```

To update the canopy chart and linked narrative in an older assembled Leaf project, run the
following with the Studio host running.

```sh
node samples/OpenNetPdf.Samples.ReportStudio/scripts/reports/legacy/refine-leaf-analysis.mjs \
  path/to/older-how-a-leaf-learns-summer.folio.json \
  artifacts/report-studio/how-a-leaf-learns-summer.pdf \
  artifacts/report-studio/refined-leaf-analysis
```

To realign the bitmap, leaf outline, and photo credit in an existing Leaf project, run the following
command with the Studio host running. It keeps the report data and compares the
export with the reference PDF.

```sh
node samples/OpenNetPdf.Samples.ReportStudio/scripts/reports/legacy/refine-leaf-cover.mjs \
  path/to/older-how-a-leaf-learns-summer.folio.json \
  artifacts/report-studio/how-a-leaf-learns-summer.pdf \
  artifacts/report-studio/how-a-leaf-learns-summer.json \
  artifacts/report-studio/placed-leaf-cover
```

To update the shading and tapered centerlines in an earlier assembled Leaf project, run the
following with the Studio host running.

```sh
node samples/OpenNetPdf.Samples.ReportStudio/scripts/reports/legacy/refine-leaf-illustration.mjs \
  path/to/older-how-a-leaf-learns-summer.folio.json \
  artifacts/report-studio/how-a-leaf-learns-summer.pdf \
  artifacts/report-studio/how-a-leaf-learns-summer.json \
  artifacts/report-studio/tapered-leaf-illustration
```

To assemble the three-page Grid report, build the dispatch and lease pages and then run the
assembly script. The cover uses a full-page wind photograph with editable stacked tints
and a full-width shortfall chart. The cover shortfall, dispatch total, chart, and
lease summary remain linked to the same editable source. The dispatch page prints scheduled
output, calm output, calm shortfall, and windy output below their corresponding stacks. Inline
fields update the dispatch paragraph's scheduled and delivered power figures. The commentary
about the quarter and windy evenings uses the original text.
In **Chart data table**, add rows from the stacked chart's source columns. Each value
aligns with its stack, and a row can subtract one source column from another.
Use **Label peak series** to annotate the highest value in that series. The annotation
and rows update with the source data and stay visible if you detach the chart as a snapshot.
Under **Stacked mark plot**, select grid lines, tick marks, or no value guides, and set the left
and right plot insets in points. **Keep mark spacing fixed** keeps every mark at the specified
pitch when the data or chart height changes. Preflight flags a chart whose stacks no longer fit.
MCP exposes these settings through `marks.plot` on stacked mark charts.
Under **Chart data table**, open **Table typography and rules** to set the column heading,
label and value sizes, spacing, and rule appearance. You can emphasize individual row labels
and set the peak annotation size. Table styling remains editable after you detach the data.
For a **Calculated total**, set the number size, caption size, and the distance between their
baselines. The displayed value still follows the chart’s source data.
The lease page uses **Lease presentation** to replace the comparison legend and assumptions
line with page artwork and linked copy. The alternatives follow the proposed trial and
the methodology follows the number of calm evenings and trial days.
All three pages have individually positioned translucent report watermarks.

```sh
node samples/OpenNetPdf.Samples.ReportStudio/tests/browser/reserve-authoring-test.mjs
node samples/OpenNetPdf.Samples.ReportStudio/scripts/reports/assemble-grid-report.mjs
```

To refine the live dispatch plot in an existing tagged Grid project, run the following with the
Studio host running. The script checks the revised page against the PDF reference and verifies
that the cover and lease page render identically to the previous export.

```sh
node samples/OpenNetPdf.Samples.ReportStudio/scripts/reports/legacy/refine-grid-dispatch.mjs \
  path/to/older-the-grid-at-dusk.folio.json \
  artifacts/report-studio/the-grid-at-dusk.pdf \
  artifacts/report-studio/fixed-grid-dispatch
```

To update an earlier tagged Grid project that still uses **Cover photo fade**, run the refinement
through the editor. It saves the revised project and PDF and measures the cover against the
reference PDF. It also checks that the two interior pages have identical rendered pixels.

```sh
node samples/OpenNetPdf.Samples.ReportStudio/scripts/reports/legacy/refine-grid-cover.mjs \
  path/to/older-the-grid-at-dusk.folio.json \
  artifacts/report-studio/the-grid-at-dusk.pdf \
  artifacts/report-studio/stacked-grid-cover
```

## PDF reading order

With nothing selected on a report page, open **Reading order** in Properties. Add layers in
logical order and choose paragraph, heading, caption, figure, table, or decorative roles. Give figures
an alternate description. Drag a layer name above or below another, or use the arrow buttons
to reorder it with the keyboard. The document language applies across pages. Moving a layer changes its place in the PDF structure while keeping its position and stacking order
on the canvas. A role on a group applies to the whole group. Tags assigned to its children are
used when the group itself has no role.

The native PDF keeps logical order for readers that use the structure tree. Decorative layers
added to the list are marked as artifacts. Hidden layers and pages excluded by template data
are omitted. These authoring controls provide reading semantics, and PDF/UA verification is a
separate process. The CLI and MCP render the saved roles and descriptions with replacement data.
Use **Table** on a table frame or specimen results matrix. Folio associates printed cells with
their column headers, including on generated continuation pages. The specimen matrix also
associates values with their measurement row and uses the visible specimen captions as column
headers when those specimens are present. A standalone matrix supplies text-only bay headers
in the PDF structure. Its layout and paint order stay as authored.
When authoring through MCP, set `readingLanguage` on the design and add a `reading` object to
the page layer. For example, `{"order":1,"role":"H1"}` places a heading first. A `Figure`
also takes `alt`. Use `Artifact` for decorative content.

In **Print Proof**, open **Reading order** to inspect the structure of the generated PDF.
Selecting a tag highlights its associated text on the page. Expand a table and then a row
to inspect individual header and data cells. The panel also shows figure descriptions and
works with trial data and generated continuation pages.

To author reading order for the two assembled sample projects and verify all page pixels against
their untagged exports, run the following command with the Studio host running.

```sh
node samples/OpenNetPdf.Samples.ReportStudio/scripts/reports/tag-sample-reports.mjs \
  artifacts/report-studio/the-grid-at-dusk-assembled-in-folio.folio.json \
  artifacts/report-studio/how-a-leaf-learns-summer-assembled-in-folio.folio.json \
  artifacts/report-studio/tagged-samples
```

## Reusable data templates

Open **Template data**, choose **New named values**, and enter a group name, field names, and sample
values. Use **Place** beside a field to add a live text frame on the current page. Drag and format
the frame like any text object. **Place** saves the input definitions and adds the frame in one
undoable edit.

Choose **Import CSV dataset** in **Template data** to supply rows for charts and calculated text
without placing a table on the page. Use a header row with unique names, then select **Save
inputs**. Select that dataset as the chart's **Data source** or as the source in **Insert data
field**. To print rows in a table, you can also import the CSV through the table's **Edit cells**
dialog and register the table as a template input.
Expand **Used by** under an input to find its chart, table, text, and visibility placements
across the report, including placements that use the input through a calculated column.
Choose a placement to go to it on the canvas. Reopen **Template data** in the same report
to continue editing the draft inputs and trial JSON.

Select an independent text frame and enable **Shrink text to fit** in Properties. Set the
minimum base size to control how much the designer can shrink type on a data-rich page.
Folio keeps the frame in place, adjusts leading proportionally, and shows the resulting point
size. If the text still exceeds the frame at the minimum, preflight flags the remaining
overset copy. When the text fits at its authored size again, Folio restores that size. Linking a
frame to a story switches it to the story's normal flow.

Use **Conditional visibility** in Properties to show a layer or group only when a source value
matches a rule. Choose a named value, then check whether it has a value, is blank, equals
specific text, or differs from that text. Comparisons are case-sensitive and ignore surrounding
spaces. A JSON null counts as blank. The Layers list keeps conditional objects selectable when
the current data hides them. A rule changes visibility while keeping the authored page positions.
The same rule applies to Print Proof, downloaded PDFs, and automated reports. If the source no
longer has one row or its field is missing, preflight flags the layer for repair.

With nothing selected on a report page, open **Conditional page** to include that page only
when a named value matches. The page stays editable and the Pages list flags it when current
data excludes it. Print Proof and automated output omit excluded pages, reflow surviving
linked frames, and recalculate page numbers and bookmarks. Links to an excluded page are
omitted from the PDF. Folio rejects data that would exclude every page.

Choose **Repeat page for records** in page properties to print a designed detail page for
each row of a registered dataset. Choose a column with unique, nonblank record keys. The editor
shows the first record by default. Use **Preview record** above the canvas to edit while viewing
another record. Print Proof starts on that record and still includes the entire report. In an
independent text frame, insert a data field and select **Current page record** to fill it from
that row. The proof, batch export, and automated reports expand
the page in source row order. Edition comparison pairs the generated pages by record key.
A dataset with no rows contributes no detail pages. Repeating pages support independent
text, shared artwork, and charts. Place linked stories and table frames on regular pages.
The report shares the existing 30-page output limit with table continuations. In MCP designs,
set `repeatFor: {input: "sites", keyField: "code"}` on a page and use `{recordField: "name"}`
in a text layer on that page. Use **Filter records by** and **Sort records by** to choose which
detail pages print and in what order. The preview follows the same selection and order, while
charts and tables retain their own data and settings. Keys must be unique among the included
records. In an MCP design, `repeatFor.filter` and `repeatFor.sort` accept public field keys,
for example `filter: {field: "status", operator: "equals", value: "Review"}` and
`sort: {field: "capacity", kind: "number", direction: "descending"}`.
For a photo frame on a repeating page, set **Record photo column** to a dataset field
containing image keys. Find the key in the image library’s **Details** panel. A blank value
uses the authored frame image. Each replacement uses the same mask and crop settings.
MCP image layers accept `recordImageField: "photo"`, where `photo` is a public dataset field.
In **Conditional visibility**, choose a **Current record** column
to display a layer only on matching detail pages. MCP layers accept
`showWhen: {recordField: "status", operator: "equals", value: "Review"}`.

Open **Edit field** to choose how a live value appears in a text frame. **Display format**
supports plain source text, numbers, currency, percentages, and dates. Choose the locale and
decimal places for numbers, the currency code for monetary values, or the short or long date style.
Use fractions for percentages (`0.125` displays as 12.5% with one decimal place), and calendar dates
in `YYYY-MM-DD` form. Supply high-precision amounts as decimal strings. Formatting changes the
displayed text while the input and source table keep their original values. Folio flags an invalid
formatted value during PDF preflight. [Intl number formatting](https://developer.mozilla.org/en-US/docs/Web/JavaScript/Reference/Global_Objects/Intl/NumberFormat/format)

Choose **Sum of rows** when a data field should total a dataset column. Set **Subtract column**
to calculate differences row by row and **Count positive values only** to keep those differences
from offsetting a shortfall. Set the first row and number of rows to match the chart's range.
Use **Multiply total by** to convert units before formatting the result. The Grid report uses
this calculation to express the dispatch shortfall in GWh for the quarter and as a share of its
total output. Blank rows are skipped, while an incomplete pair or nonnumeric entry is flagged
in the field preview and PDF preflight.
For a comparison on one specific date or category, choose **Difference between columns in one row**.
Select a row by its unique label, choose the value column, and choose the column to subtract.
The Leaf analysis uses a date label so the temperature gap follows the reading through data changes.

For report tables and charts, choose an existing source table and give it a public input key and
column keys. **Dataset rows** accepts an array of records. **Named values** accepts one record from a
one-row source with a fixed label in its first cell. Calculated columns stay in the template.
**Download data schema** describes the input contract. Choose **Use sample data**, then
**Download data JSON** to save an example for the system that will supply data. Use **Open JSON file**
to open a replacement file or paste JSON into the editor. Folio validates the draft against the
input definitions. Choose **Check trial data** to see the resulting page count and preflight
issues before rendering a PDF. Select several replacement files under **Check JSON files** to
run the same check against each file without replacing the draft. **Download ready PDFs**
renders the files that passed and saves a ZIP with the PDFs and `results.json`. Choose **Proof**
on a checked file to preview it without replacing the draft. In **Compare editions**, select
another checked file or the project data as the reference. Folio pairs the authored pages
even when replacement data changes their printed order. **Text changes** shows changed
words with surrounding copy on each paired page. It uses the PDF’s selectable text and
ignores line wrapping. For **Find changed pages**, choose **Text** or **Appearance** in
**Review pages by**. Appearance uses the same raster tolerance as **Differences**, including
for changes to photos and colors. It also flags pairs with different page sizes. Open a
result to see the matching proof or a page present in only one edition. The manifest
lists each checked file, including any that were skipped. Selecting a review issue
takes you to the affected layer and retains your draft JSON. For automation,
`folio_preflight_batch` checks a list of JSON files against one template and returns a result
for each file in order. Use `folio_render_batch` with a data path and a new PDF output
path for each edition. It reports failures per file and preserves existing output files.
Choose **Proof with data** to review the trial PDF or **Apply data** to update
the editable report. Save the editable project as the reusable template.

Choose **Download template bundle** to hand off one ZIP containing the editable
`template.folio.json`, its `data.schema.json`, and `sample.data.json`. The bundle uses the
input settings displayed in the dialog and the template's sample values. Creating it leaves
the editor and any trial JSON in place. Use **Open** to edit the ZIP directly, or **Import pages**
to bring selected pages into another Folio report.
For automation, give the ZIP directly to `render-template.mjs` or to MCP as the template path,
and pass the replacement data JSON separately.

```sh
node samples/OpenNetPdf.Samples.ReportStudio/render-template.mjs template.folio.zip replacement.data.json report.pdf
```


Use **Image inputs** in **Template data** to give a placed photo a key. Frames sharing a key
update together, keeping their positions, masks, fit, and focal points. Use the file chooser to
add a photo to preview data, or provide an image value in the JSON. Use `{"asset":"wind"}` to
select a known library key, `{"jpeg":"…"}` or `{"png":"…"}` for base64 image data, or `null` to
retain the current template photo. **Download data schema** lists the image keys. The local MCP design inspector lists the
available library keys. The same image data works in the editor, CLI, and MCP. Folio preserves
transparent artwork as PNG when importing it. Native PDF output retains partial opacity and uses
the image silhouette for drop shadows. Export compresses the PNG color and opacity streams
without loss. Folio scales transparent uploads to fit 1,600 pixels per side, 1.5 megapixels,
and the existing project image budget.

Enable **Add continuation pages** on a dataset whose tables need to grow with incoming rows.
**Proof with data** opens Print Proof with the trial JSON, including uploaded images and any
continuation pages. **Review trial data issues** shows any copy omitted by the trial layout.
Choose **Compare with project data** in Print Proof to open a side-by-side
comparison or highlight raster differences. Folio pairs pages from the same authored page even
when trial data changes pagination. For a trial-only page, choose a project page manually.
Closing the proof returns you to the same draft JSON and input settings. Use **Apply data** when you want those
values in the editable project. Folio adds continuation pages after that dataset’s last visible
table frame, before subsequent authored pages. They repeat the table heading and use the source page’s margins, size, and master. Keep
the master’s artwork outside the printable table area by setting the page margins accordingly.
Continuation pages are generated for proof and export, so the template keeps its authored pages.
Folio reports a row that cannot fit on an empty continuation page or a report that would exceed
30 pages.

An automation job can supply fresh data to the same saved template. The runner uses Folio's browser
layout engine in headless Chromium and sends the resolved scene to OpenNetPDF for export. Start Folio
first. Install the bundled Playwright browser with `npx playwright install chromium` from this sample
directory, or set `CHROMIUM_BINARY` to an existing Chromium binary.

```sh
node samples/OpenNetPdf.Samples.ReportStudio/render-template.mjs template.folio.json data.json report.pdf
```

After assembling both sample reports, run `prepare-sample-templates.mjs` with the two projects
and a destination directory. It configures the dispatch, canopy, specimen, harvest, and photo
inputs in Folio. Each template is saved with its schema, sample data, and replacement-data proofs.
The workflow checks that shorter and longer datasets pass preflight and a missing required field
is rejected. It checks byte-for-byte PDF parity across Print Proof, the CLI, and MCP for both the
numeric and photo trials. The photo trial uses a different library asset to exercise image
replacement. The numeric trial uses the original report photography.

```sh
node samples/OpenNetPdf.Samples.ReportStudio/scripts/reports/prepare-sample-templates.mjs \
  artifacts/report-studio/the-grid-at-dusk-assembled-in-folio.folio.json \
  artifacts/report-studio/how-a-leaf-learns-summer-assembled-in-folio.folio.json \
  artifacts/report-studio/sample-templates
```

Folio’s local MCP server lets a client author a template from a specification, inspect visual
designs, wire source tables, read data schemas, preflight replacement data, and render native PDFs. Launch the server as a stdio process from
your MCP client, with `FOLIO_WORKSPACE` set to the directory containing your Folio files. Set
`STUDIO_URL` for any port other than the standard one.

```sh
FOLIO_WORKSPACE=/absolute/path/to/reports node samples/OpenNetPdf.Samples.ReportStudio/folio-mcp.mjs
```

Use `folio_inspect_design` to obtain source table IDs and column order. Then use
`folio_create_template` to give those tables stable input keys, or configure them visually in
**Template data**. `folio_template_schema` returns the schema and sample data.
Call `folio_preflight_report` with `template` and `data` paths to check replacement data before rendering.
It returns `ready`, the resulting `pageCount`, and a list of `issues`, and writes no files.
Each issue includes a kind, detail, and location. When available, it also includes the printed page
number and folio, and a target with stable IDs and its group path. Use those IDs with
`folio_inspect_design` to find the editable source. If binding or pagination fails before a
report can be projected, the result has a page count of zero and a report-wide issue.
Use `folio_render_report` with the same input paths and a new `output` path to create the PDF.
Rendering applies the same checks before it writes a file. All paths are relative to the
configured workspace. [MCP stdio transport](https://ts.sdk.modelcontextprotocol.io/v2/serving/stdio)


### Author a template with MCP

Call `folio_author_template` with a new `output` path and a `design` object. Coordinates are in
points measured from the page’s top-left corner. Pages default to US Letter. Layers are ordered
back to front. Use rectangles for editable rules and color panels. Set `fitMinSize` in points
on a text layer that should shrink when replacement data needs more room.

A `path` layer defines `points` with absolute `x` and `y` coordinates. Add `incoming` or
`outgoing` coordinates at an anchor for a Bézier segment. Use `closed: false` for an open line.
The anchors stay within the page, while the control handles can extend beyond the trim.
Define shared `shapeStyles` by `key` and `name`, and reference a key with `shapeStyle` on a
`rectangle` or `path` layer. Set `closed: false` on a style for open paths. Closed shapes
accept `fill.kind` of `solid`, `linear`, or `none`. Linear fills use an optional `angle` in
degrees and two to eight `stops` with `color`, `offset`, and optional `opacity`. Start at
offset 0 and end at 1. A `stroke` uses `color`, `width`, `opacity`, `pattern`, `cap`, and
`join`. A `shadow` uses `color`, `opacity`, `blur`, `x`, and `y`. The layer can override
any of these three appearance parts while staying linked to the style. Use `null` for a
local stroke or shadow removal. An open or unfilled path needs a stroke.

Define reusable artwork in `graphics` with a `key`, `name`, `width`, `height`, and `layers`.
Place it on a page, master, or another graphic with a layer of `kind: "graphic"` and a
`graphic` key. A placement with just one dimension specified scales proportionally.
Give a text layer inside the definition a `slot` key, then pass a placement’s replacement
copy in `text` by that key. A replacement can be a literal string or a list of literal
strings and named-value fields, including formats. Omitting a slot uses the shared copy.
For example, a placement might use `"text": {"caption": "NORTH BANK", "flow": [{"input":
"stations", "field": "north", "format": {"kind": "decimal", "decimals": 1}}, " m³/s"]}`.
Data-linked placement copy updates when new template data are applied. Editing the
resolved copy in Properties turns that placement’s value into local text.

#### Reuse several charts as one graphic

The [Grid dispatch panel MCP arguments](examples/grid-dispatch-panel.mcp.json) define a
stacked-mark chart and calculated total inside one entry in `design.graphics`. Both chart
layers bind to the same dispatch dataset. A `kind: "graphic"` layer places the complete
panel on a page by its key. To add another instance in Folio, choose **Graphic library**
in the drawing toolbar and select **Place Evening dispatch panel**. Use **Edit shared graphic**
to edit either chart across all instances. Replacement dispatch data updates both charts.

#### Reproduce the Grid battery lease comparison

This example reproduces the Grid report’s energy analysis. For general reports, compose charts,
text, and shared graphics with your own data.

The battery icon in the drawing toolbar is **Place lease comparison**. It places one live
object with three coverage plots, a marginal-cost comparison, and break-even review
thresholds. MCP exposes that same object as a `lease-comparison` layer. The
[complete MCP arguments](examples/grid-battery-lease.mcp.json) use the nine readings from
page 3 of *The Grid at Dusk*. Pass the file's object as arguments to `folio_author_template`.

The lease layer uses a dataset key in `input`, a half-hour time field in `category`, and a
numeric field in `value`. For the Grid example, set `value` to scheduled MW, set
`subtractField` to calm output, and use `unit: "MW"`. The study floors a negative difference
at zero and converts half-hour MW to MWh. You can also supply shortfall MWh directly with
`unit: "MWh"`. Set `options` and `trialIndex` for the three scenarios and selected trial, and use
`terms` for duration, costs, and review assumptions. Its optional `x` and `y` place the top-left
of the 560 × 490 point area.

Use separate `lease-text` layers to place narrative anywhere on the page. Set `lease` to the
comparison's `key` and choose `reserve-title`, `reserve-alternatives`, `reserve-summary`, or
`reserve-method` in `field`. The chart and narrative recalculate together when you replace the
dispatch dataset. Use the returned `sample` as a data file for `folio_preflight_report` and
`folio_render_report`, or open the generated project in Folio and edit the comparison in
Properties.

Text can mix literal strings
and references to fields in a named-values input. A field reference can include a format such as
`"format": {"kind": "currency", "locale": "en-GB", "currency": "GBP", "decimals": 2}`.
For dates, use `"kind": "date"` with a locale and `"style": "short"` or `"long"`.
Set `bookmark` to 1, 2, or 3 on a page to include it in the outline. A layer with
`"kind": "contents"` lists the other visible bookmarks. Set `maxLevel` to limit the hierarchy
and `firstPageNumber` on the design to set the starting folio.
Define `masters` with a `key`, `name`, page dimensions, and `under` and `over` layer arrays.
Assign a master to a page with `"master":"yourKey"`. A layer with `"kind":"page-field"`
can use `"field":"chapter-title"`, `"field":"section-title"`, or `"field":"section-folio"`
for running page furniture. For page fields, `x` is the alignment anchor and `y` is the
text baseline measured from the top. Optional `prefix` and `suffix` surround the value.
For typographic alignment, set `baselineGrid` on a master or page using `step` and `offset`
in points. Set the page value to `null` to disable its inherited grid. For a `text` or
`story` layer, set `alignToBaselineGrid` to `true` to use the effective grid.
Set a page's `margins` with `top`, `right`, `bottom`, and `left` in points to leave room
for those headers and footers on generated continuation pages.
Use **Character width (%)** in Typography or set `characterWidth` on an MCP text or story layer
to adjust horizontal glyph size and wrapping while keeping the type size and baseline.
The setting can also be shared through paragraph styles. **First-line indent** moves the start
of each paragraph inward. **Hanging indent** moves its subsequent lines, including those that
flow into another column or linked frame. A narrow column limits the inset so text still has
room to wrap. MCP text and story frames accept `firstLineIndent` and `hangingIndent` in points.
Text layers can set `leading` and `spaceAfter` in points and use `"columns": {"count": 2, "gutter": 18, "balance": true}`.
Choose **Justify** for paragraph alignment, or set `"align": "justify"` on a text or story
frame. It expands interword spaces on wrapped lines when the additional gap fits within half an
em. The last line of each paragraph keeps its natural spacing, including after an explicit break.
Set `"fixedLeading": true` on a text or story frame to use the authored spacing even with mixed fonts and sizes.
Set `"glyphFallback": true` to keep supported characters in the authored font within words that need fallback.
Set `"keepParagraphLines": true` on a text layer with columns or a linked story frame to keep
two lines together where the receiving frame has room.
For flowing narrative, define `"stories": [{"key": "overview", "text": "First paragraph\nSecond paragraph"}]`
on the design. Place frames with `"kind": "story"` and `"story": "overview"` anywhere on its pages.
Frames link in page and layer order. Each frame has its own dimensions and typography.
For a story with live fields, replace `text` with `parts` and use the same named-value references
as in a regular text layer. Replacing data reflows the whole story.
`folio_inspect_design` reports text field bindings, column settings, story frame order, and overset counts.
For a standalone design with no template inputs or image slots, render with an empty data object.
Add `"showWhen": {"input":"review","field":"period","operator":"equals","value":"Spring"}`
to a layer or page to include it only for the matching named value. Use `equals` or `differs` with a comparison
value. Use `filled` or `blank` without one. The saved Folio project exposes the same rule in Properties.
An image layer can use a built-in starting photo and a data slot, for example
`{"kind":"image","name":"Cover","x":48,"y":180,"width":516,"height":240,"asset":"wind","imageKey":"cover","fit":"cover"}`.
Image-only templates can omit the table `inputs` array.
A dataset can include a `printView` with an optional filter and sort. Refer to fields by their
public keys. For example, `{"filter":{"field":"lane","operator":"equals","value":"Outbound"},
"sort":{"field":"value","kind":"number","direction":"descending"}}` prints outbound rows by
value. The same dataset still supplies all rows to charts and calculated values.
Use `"group":{"field":"lane","hideColumn":true,"subtotals":["value","loads"]}` in `printView`
to print a section for each lane and subtotal the selected fields. Both `hideColumn` and
`subtotals` are optional. Grouping works with or without a filter and sort.
A dataset can also include `highlights`, an ordered array of table color rules. For example,
`[{"when":{"field":"status","operator":"equals","value":"Delayed"},"target":"row","fill":"#fff2cc"}]`
highlights delayed rows. Use `"target":"cell"` with a target `field` to color one column.
Both targets accept an optional `ink` color and require at least one of `fill` or `ink`.
On line, bar, and column chart layers, use `"valueAxis":{"minimum":0,"maximum":100,"intervals":5}`
to fix the scale and `"referenceLine":{"value":60,"label":"Target","color":"#b04b2d"}` to add a target.
Use `"style":"stacked-column"` or `"style":"stacked-bar"` to stack a chart's series. A series
can also define `label`, `subtractField`, `multiplier`, and `floorAtZero` for calculated contributions.
On a line chart, set `axis` to `fit` to fit the automatic value scale to the readings. Set
`lineStyle.dateTickDays` to space readings by elapsed calendar time. Use
increasing `YYYY-MM-DD` values in the category field. Set `lineStyle.endLabels` to label the ends
of the plotted lines and `lineStyle.showHeading` to `false` when the page has its own heading.
Set `lineStyle.marker` to `square`, `circle`, or `none`. Set `markerSize` and `lineWidth`
in points and use `gridColor` to override the derived grid color.
In `lineStyle.highlight`, set `from` and `to` to category values and optionally supply a `label`,
`color`, `opacity`, and whether to show reading `values`. Set `edges` to `points` for
reading-aligned boundaries and use `padding` and `extendTop` in points. Set `captionPosition`
to `inside` or `below`. Set axis and end-label typography in `lineStyle.labels`. Use
`lineStyle.highlight.readings` to give a plotted `series` a `position` of `above` or
`below`, a baseline `distance` in points, and an optional `color`. In `lineStyle.band`, set `first` and
`second` to public field keys for two plotted series. Use `color` and `opacity` to style the fill.

For a `stacked-marks` chart, use `marks` to set `pitch`, `thickness`, `gap`, `ink`, `background`,
and `valuePerMark`. The first three values are in points. Add `markTable.rows` to print values
beneath each stack. Each row takes a public `field` key and optional `subtractField`, `label`,
and `color`. Use `markTable.peak` with a plotted `field` and a `suffix` to label the largest value
in that series. Set `markTable.heading` to `false` to use the page's own heading and legend.
Set `markTable.print` to control the published heading, point sizes, row spacing, and rules.
Set `bold` on a row to emphasize its label and `size` on the peak annotation to set its type size.
Calculated totals accept `marks.totalPrint` with `numberSize`, `captionSize`, and `captionGap` in points.
On a `marks` chart, set `marks.totalSuffix` to use the calculated total as its heading.
`folio_inspect_design` reports chart geometry, source bindings, and appearance alongside each layer.

Use a dataset sum object in the `parts` of a text frame, linked story, or graphic text placement.
For example, `{"input":"dispatch","sum":"schedule","subtractField":"calm","floorAtZero":true,"firstRow":3,"rowLimit":9,"factor":0.5}`
totals the positive differences between the two columns and converts half-hour MW readings to MWh.
Only `input` and `sum` are required. An optional numeric `format` works as it does for named values.
For one labeled row, use `{"input":"canopy","field":"open","subtractField":"shade","rowLabelField":"date","rowLabel":"2026-07-30"}`
to subtract the shaded reading from the open reading on that date.
To choose wording from a numeric comparison, use a part such as
`{"input":"harvest","field":"weight","rowLabelField":"bay","rowLabel":"Dense shade","otherRow":"Light shade","comparison":{"against":"row","less":"{gap} kg less","equal":"the same weight","greater":"{gap} kg more"}}`.
Use `"against":"minimum"` and omit `otherRow` to compare with the lowest value among the other rows.
To display a value from the highest or lowest row, use a part such as
`{"input":"specimens","field":"treatment","extreme":{"byField":"lengthCm","direction":"maximum","tieText":"in more than one bay"}}`.
Include `"also":{"byField":"waterPerKg","direction":"minimum","otherwiseText":"Retest the treatments"}`
inside `extreme` to require a single common leader in both rankings.

Dataset fields can include `format` for printed table cells. Use the same format objects as
inline text fields. For example, `{"key":"revenue","label":"Revenue","format":{"kind":"currency",
"locale":"en-GB","currency":"GBP","decimals":2}}` formats the table while the input still accepts
a raw number or decimal string.
Point a chart and table at the same dataset to keep them synchronized. Additional table frames
using that dataset continue its rows in page order. Set `"paginate": true` on a dataset input
to generate additional pages when its authored frames fill. The same option is available when
mapping an existing design with `folio_create_template`.

```json
{
  "output": "briefing.folio.json",
  "design": {
    "title": "Operations briefing",
    "inputs": [{
      "mode": "values",
      "key": "report",
      "name": "Report details",
      "fields": [{"key": "period", "label": "Period", "sample": "June"}]
    }],
    "pages": [{
      "name": "Cover",
      "layers": [{
        "kind": "text",
        "name": "Heading",
        "x": 48, "y": 72, "width": 516, "height": 78,
        "size": 36,
        "font": "serif",
        "parts": [{"input": "report", "field": "period"}, " operations briefing"]
      }]
    }]
  }
}
```

Folio lays out the sample data and checks for overset frames and invalid bindings before writing
the project. Open the resulting `.folio.json` in Folio to edit it visually, or pass it to
`folio_render_report` with replacement data. Node.js callers in the sample can also import
`authorTemplate(design)` from `template-automation.mjs` to obtain the editable project, data schema,
and sample JSON in memory. See [the authoring test](template-authoring-test.mjs) for a two-page
specification with a chart and table.
