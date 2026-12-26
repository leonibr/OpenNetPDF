import {z} from 'zod';
import {applyCrop, minimumPhotoSize, photoPositionLimit, validPhotoPlacement} from './wwwroot/crop.js';
import {samplePhotos} from './wwwroot/photo-assets.js';
import {photoSlotKeys} from './wwwroot/template-images.js';
import {chartColors, chartLegendPlacements, chartStyles, defaultMarks, markAxisGuides, maxChartRows, maxMarkPlotInset, maxMarkTableRows} from './wwwroot/chart-data.js';
import {chartHasValueAxis, maxAxisIntervals, maxAxisValue, maxTargetLabel, validValueAxis} from './wwwroot/chart-scale.js';
import {defaultLineHighlight, lineCaptionPositions, lineLabelFonts, lineMarkerTypes, lineRangeEdges,
  readingLabelPositions} from './wwwroot/line-chart.js';
import {readingRoles, validReadingLanguage, validReadingTag} from './wwwroot/reading-order.js';
import {comparisonTextLimit, dataTokens, maxDataFields} from './wwwroot/data-text.js';
import {fieldCurrencies, fieldDateStyles, fieldLocales} from './wwwroot/field-format.js';
import {validText} from './wwwroot/report-text.js';
import {maxParagraphSpacing, minCharacterWidth, maxCharacterWidth, maxParagraphIndent, paragraphAlignments} from './wwwroot/paragraph-styles.js';
import {visibilityOperators, visibilityTextLimit, validVisibilityRule} from './wwwroot/layer-visibility.js';
import {cmd, newItem, parseColor} from './wwwroot/scene.js';
import {pageFieldKinds} from './wwwroot/masters.js';
import {maxBaselineOffset, maxBaselineStep, minBaselineStep, validPageLayout} from './wwwroot/page-layout.js';
import {newTable, tableLimits} from './wwwroot/tables.js';
import {maxTableHighlights, validTableHighlights} from './wwwroot/table-highlights.js';
import {printFilterOperators, printSortDirections, printSortKinds, printValueLimit, validTablePrintView} from './wwwroot/table-print-view.js';
import {newReserveStudy, reserveParagraphs, validReserveStudy} from './wwwroot/reserve-study.js';
import {maxReportPages} from './wwwroot/template-pagination.js';
import {maxColumnCount, maxColumnGutter, validTextColumns} from './wwwroot/text-layout.js';
import {defaultFade, defaultStroke, maxFadeLayers, rectangleVector, strokeCaps, strokeJoins, strokePatterns,
  validFade, validGradient, vectorCommands} from './wwwroot/vectors.js';
import {maxShapeStyles, paintShape} from './wwwroot/shape-styles.js';
import {maxGraphics, validGraphicGraph} from './wwwroot/graphics.js';
import {maxGraphicSlots, maxGraphicSlotText} from './wwwroot/graphic-slots.js';
import {bindTemplateData, createNamedSource, maxNamedValues, maxTemplateColorInputs, namedTextField, validTemplateColorInputs} from './wwwroot/template-data.js';

const key = z.string().regex(/^[a-zA-Z][a-zA-Z0-9_]{0,63}$/);
const color = z.string().regex(/^#[0-9a-f]{6}$/i);
const printable = (limit, multiline = false) => z.string().normalize().max(limit)
  .refine(value => validText(value, limit, multiline), 'Use characters supported by Folio.');
const label = (limit = 100) => printable(limit).refine(value => !!value.trim(), 'Enter a name.');
const field = z.strictObject({key, label: label()});
const cell = z.union([printable(tableLimits.cell, true), z.number(), z.null()]);
const cellCondition = z.strictObject({field: key, operator: z.enum(printFilterOperators), value: printable(printValueLimit).optional()});
const rowSort = z.strictObject({field: key, kind: z.enum(printSortKinds), direction: z.enum(printSortDirections)});
const printView = z.strictObject({
  filter: cellCondition.optional(),
  sort: rowSort.optional(),
  group: z.strictObject({field: key, hideColumn: z.boolean().optional(),
    subtotals: z.array(key).max(tableLimits.columns).optional()}).optional()
}).optional();
const highlightPaint = {when: cellCondition, fill: color.optional(), ink: color.optional()};
const highlights = z.array(z.discriminatedUnion('target', [
  z.strictObject({...highlightPaint, target: z.literal('row')}),
  z.strictObject({...highlightPaint, target: z.literal('cell'), field: key})
])).max(maxTableHighlights).optional();
const locale = z.enum(fieldLocales).default('en-US');
const decimals = z.number().int().min(0).max(6).default(2);
const format = z.discriminatedUnion('kind', [
  z.strictObject({kind: z.literal('decimal'), locale, decimals}),
  z.strictObject({kind: z.literal('percent'), locale, decimals}),
  z.strictObject({kind: z.literal('currency'), locale, decimals, currency: z.enum(fieldCurrencies)}),
  z.strictObject({kind: z.literal('date'), locale, style: z.enum(fieldDateStyles).default('long')})
]);
const source = z.discriminatedUnion('mode', [
  z.strictObject({mode: z.literal('values'), key, name: label(),
    fields: z.array(field.extend({sample: printable(tableLimits.cell).refine(value => !!value.trim())})).min(1).max(maxNamedValues)}),
  z.strictObject({mode: z.literal('dataset'), key, name: label(), headerColor: color.optional(), paginate: z.boolean().optional(), printView, highlights,
    fields: z.array(field.extend({format: format.optional()})).min(1).max(tableLimits.columns),
    sample: z.array(z.record(key, cell)).max(tableLimits.rows)})
]);

const condition = {operator: z.enum(visibilityOperators), value: printable(visibilityTextLimit).optional()};
const namedVisibility = z.strictObject({input: key, field: key, ...condition}).optional();
const showWhen = z.union([namedVisibility.unwrap(), z.strictObject({recordField: key, ...condition})]).optional();
const reading = z.strictObject({order: z.number().int().min(1).max(4096), role: z.enum(readingRoles),
  alt: z.string().normalize().max(500).optional()}).refine(validReadingTag,
  'Supply an alternate description for a figure.').optional();
const frame = {
  name: label(), x: z.number().min(0).max(2880), y: z.number().min(0).max(2880),
  width: z.number().min(16).max(2880), height: z.number().min(4).max(2880), showWhen, reading
};
const namedValue = z.strictObject({input: key, field: key, format: format.optional()});
const summedValue = z.strictObject({input: key, sum: key.describe('Dataset column to sum.'),
  subtractField: key.optional(), floorAtZero: z.boolean().optional(),
  firstRow: z.number().int().min(1).max(tableLimits.rows).optional(),
  rowLimit: z.number().int().min(1).max(tableLimits.rows).optional(),
  factor: z.number().positive().max(1_000_000).optional(), format: format.optional()});
const rowDifference = z.strictObject({input: key, field: key, subtractField: key,
  rowLabelField: key, rowLabel: label(tableLimits.cell), format: format.optional()});
const comparison = z.strictObject({input: key, field: key, rowLabelField: key, rowLabel: label(tableLimits.cell),
  otherRow: label(tableLimits.cell).optional(), comparison: z.strictObject({against: z.enum(['row', 'minimum']),
    less: label(comparisonTextLimit), equal: label(comparisonTextLimit), greater: label(comparisonTextLimit)})});
const rank = {byField: key, direction: z.enum(['maximum', 'minimum'])};
const extreme = z.strictObject({input: key, field: key, extreme: z.strictObject({...rank,
  tieText: label(comparisonTextLimit).optional(),
  also: z.strictObject({...rank, otherwiseText: label(comparisonTextLimit)}).optional()}), format: format.optional()});
const recordValue = z.strictObject({recordField: key, format: format.optional()});
const dataParts = [recordValue, namedValue, summedValue, rowDifference, comparison, extreme];
const textParts = z.array(z.union([printable(16000, true), ...dataParts])).min(1).max(maxDataFields * 2 + 1);
const placementText = z.union([printable(maxGraphicSlotText, true),
  z.array(z.union([printable(maxGraphicSlotText, true), ...dataParts])).min(1).max(maxDataFields * 2 + 1)]);
const fonts = ['sans', 'bold', 'serif', 'mono'];
const textFrame = {
  ...frame,
  font: z.enum(fonts).default('sans'),
  size: z.number().min(6).max(144).default(12),
  leading: z.number().min(1).max(600).optional().describe('Baseline spacing in points. Defaults to 1.25 times size.'),
  spaceAfter: z.number().min(0).max(maxParagraphSpacing).optional().describe('Extra points after an explicit paragraph break.'),
  characterWidth: z.number().min(minCharacterWidth).max(maxCharacterWidth).optional()
    .describe('Horizontal glyph scale in percent, without changing the type size or baseline.'),
  firstLineIndent: z.number().min(0).max(maxParagraphIndent).optional().describe('First line inset in points from the frame or column edge.'),
  hangingIndent: z.number().min(0).max(maxParagraphIndent).optional().describe('Inset in points for each subsequent line of the paragraph.'),
  fixedLeading: z.boolean().optional().describe('Use the authored leading even when styled or fallback glyphs need more vertical space.'),
  glyphFallback: z.boolean().optional().describe('Keep supported characters in the selected font and use fallback only for unsupported characters.'),
  color: color.default('#192940'),
  align: z.enum(paragraphAlignments.map(([id]) => id)).default('left'),
  columns: z.strictObject({
    count: z.number().int().min(2).max(maxColumnCount),
    gutter: z.number().min(0).max(maxColumnGutter).default(18),
    balance: z.boolean().default(false)
  }).optional(),
  alignToBaselineGrid: z.boolean().optional().describe('Align this frame to the effective page or master baseline grid.'),
  keepParagraphLines: z.boolean().optional()
    .describe('Use two-line paragraph break protection when columns or a linked continuation have room.')
};
const axisValue = z.number().min(-maxAxisValue).max(maxAxisValue);
const valueAxis = z.strictObject({minimum: axisValue, maximum: axisValue,
  intervals: z.number().int().min(2).max(maxAxisIntervals).default(4)}).optional();
const referenceLine = z.strictObject({value: axisValue, label: printable(maxTargetLabel).default(''),
  color: color.default('#b04b2d')}).optional();
const opacity = z.number().min(0).max(1);
const chartOpacity = z.number().min(.01).max(1);
const lineStyle = z.strictObject({
  background: color.optional(), ink: color.optional(), endLabels: z.boolean().optional(),
  gridColor: color.optional(), marker: z.enum(lineMarkerTypes).optional(),
  markerSize: z.number().min(.25).max(24).optional(), lineWidth: z.number().min(.25).max(12).optional(),
  labels: z.strictObject({axisFont: z.enum(lineLabelFonts).optional(), endFont: z.enum(lineLabelFonts).optional(),
    axisSize: z.number().min(6).max(24).optional(), valueGap: z.number().min(0).max(72).optional(),
    endSize: z.number().min(6).max(24).optional(), endGap: z.number().min(0).max(72).optional(),
    endBaseline: z.number().min(-24).max(24).optional(), readingSize: z.number().min(6).max(24).optional()
  }).optional(),
  showHeading: z.boolean().optional(), gridIntervals: z.number().int().min(3).max(8).optional(),
  dateTickDays: z.number().int().min(1).max(365).optional()
    .describe('Space points by elapsed time and place ticks this many days apart. Category values must be increasing ISO dates.'),
  highlight: z.strictObject({from: label(tableLimits.cell), to: label(tableLimits.cell), label: printable(60).optional(),
    color: color.optional(), opacity: chartOpacity.optional(), values: z.boolean().optional(),
    edges: z.enum(lineRangeEdges).optional(), padding: z.number().min(0).max(72).optional(),
    extendTop: z.number().min(0).max(144).optional(), captionPosition: z.enum(lineCaptionPositions).optional(),
    readings: z.array(z.strictObject({series: key, position: z.enum(readingLabelPositions),
      distance: z.number().min(0).max(72).optional(), color: color.optional()})).max(4)
      .refine(items => new Set(items.map(item => item.series)).size === items.length, 'Choose each series once.').optional()
  }).optional(),
  band: z.strictObject({first: key, second: key, color: color.default('#f0b94f'), opacity: chartOpacity.default(.34)})
    .optional().describe('Fill between two plotted series identified by their public field keys.')
}).optional();
const marks = z.strictObject({
  pitch: z.number().min(.25).max(40).optional(), thickness: z.number().min(.25).max(40).optional(),
  gap: z.number().min(0).max(100).optional(), ink: color.optional(), background: color.optional(),
  valuePerMark: z.number().min(.000001).max(1_000_000).optional(), aside: z.boolean().optional(),
  note: printable(60).optional(), totalSuffix: printable(18).nullable().optional(),
  totalPrint: z.strictObject({numberSize: z.number().min(6).max(144).optional(),
    captionSize: z.number().min(6).max(36).optional(), captionGap: z.number().min(6).max(72).optional()}).optional(),
  plot: z.strictObject({fixedSpacing: z.boolean().default(false), guides: z.enum(markAxisGuides).default('grid'),
    leftInset: z.number().min(0).max(maxMarkPlotInset).optional(), rightInset: z.number().min(0).max(maxMarkPlotInset).optional()
  }).optional().describe('Stacked mark plot insets in points, spacing behavior, and value guides.')
}).optional();
const markTable = z.strictObject({heading: z.boolean().default(true),
  rows: z.array(z.strictObject({field: key, subtractField: key.optional(), label: printable(24).optional(), color: color.optional(),
    bold: z.boolean().optional()}))
    .min(1).max(maxMarkTableRows),
  peak: z.strictObject({field: key, suffix: printable(24).default(''), size: z.number().min(6).max(36).optional()}).optional(),
  print: z.strictObject({columnHeading: printable(24).optional(),
    categorySize: z.number().min(6).max(24).optional(), labelSize: z.number().min(6).max(24).optional(),
    valueSize: z.number().min(6).max(24).optional(), rowLeading: z.number().min(12).max(72).optional(),
    ruleWidth: z.number().min(0).max(4).optional(), ruleColor: color.optional(), ink: color.optional(),
    footerGap: z.number().min(0).max(72).optional()}).optional()
}).optional();
const fill = z.discriminatedUnion('kind', [
  z.strictObject({kind: z.literal('solid'), color, opacity: opacity.default(1)}),
  z.strictObject({kind: z.literal('linear'), angle: z.number().min(-360).max(360).default(0), opacity: opacity.default(1),
    stops: z.array(z.strictObject({offset: opacity, color, opacity: opacity.default(1)})).min(2).max(8)
  }).refine(validGradient, 'Gradient stops must increase from 0 to 1.'),
  z.strictObject({kind: z.literal('stacked-fade'), color, angle: z.number().default(defaultFade.angle),
    extent: z.number().default(defaultFade.extent), layers: z.number().int().min(2).max(maxFadeLayers).default(defaultFade.layers),
    opacity: opacity.default(defaultFade.opacity), darkest: z.enum(['start', 'end']).default(defaultFade.darkest)
  }).refine(validFade, 'Stacked fades need a valid angle, distance, and layer count.'),
  z.strictObject({kind: z.literal('none')})
]);
const stroke = z.strictObject({color, width: z.number().min(.25).max(72).default(1), opacity: opacity.default(1),
  endWidth: z.number().min(0).max(72).optional().describe('End width in points for a tapered open stroke.'),
  pattern: z.enum(strokePatterns).default('solid'), cap: z.enum(strokeCaps).optional(), join: z.enum(strokeJoins).default('miter')});
const shadowOffset = z.number().min(-96).max(96);
const shadow = z.strictObject({x: shadowOffset.default(0), y: shadowOffset.default(5), blur: z.number().min(0).max(36).default(5),
  color: color.default('#192940'), opacity: opacity.default(.32)});
const paint = {fill: fill.optional(), stroke: stroke.nullable().optional(), shadow: shadow.nullable().optional()};
const shapeStyle = key.optional().describe('Key of a shape style in design.shapeStyles.');
const handleCoordinate = z.number().min(-2880).max(5760);
const handle = z.strictObject({x: handleCoordinate, y: handleCoordinate});
const point = z.strictObject({x: frame.x, y: frame.y, incoming: handle.optional(), outgoing: handle.optional()});

// The toolbar's lease study uses these top-down coordinates for its fixed-size artwork.
const leaseFrame = {x: 28, y: 263, width: 560, height: 490};
const leaseOption = z.strictObject({power: z.number().int().min(2).max(200),
  energy: z.number().int().min(1).max(1000), lease: z.number().int().min(1).max(1_000_000)});
const leaseTerms = z.strictObject({starts: z.iso.date(), days: z.number().int().min(1).max(365),
  calmEvenings: z.number().int().min(1).max(365), shortfallCharge: z.number().int().min(1).max(100000),
  reviewThreshold: z.number().int().min(1).max(1050)});

const layer = z.discriminatedUnion('kind', [
  z.strictObject({kind: z.literal('rectangle'), ...frame,
    width: z.number().min(.25).max(2880), height: z.number().min(.25).max(2880),
    color: color.optional(), opacity: opacity.optional(), shapeStyle, ...paint}),
  z.strictObject({kind: z.literal('path'), name: label(), showWhen, reading, shapeStyle, ...paint,
    closed: z.boolean().default(true), points: z.array(point).min(2).max(256)}),
  z.strictObject({kind: z.literal('text'), ...textFrame,
    parts: textParts, slot: key.optional().describe('Expose this text frame by this key within its reusable graphic.'),
    fitMinSize: z.number().min(1).max(144).optional()}),
  z.strictObject({kind: z.literal('story'), ...textFrame, story: key.describe('Key of a story defined in design.stories.')}),
  z.strictObject({kind: z.literal('contents'), ...frame,
    font: z.enum(fonts).default('sans'), size: z.number().min(6).max(144).default(12),
    leading: z.number().min(6).max(288).default(22), color: color.default('#192940'),
    maxLevel: z.number().int().min(1).max(3).default(3), leaders: z.boolean().default(true)}),
  z.strictObject({kind: z.literal('page-field'), name: label(), field: z.enum(pageFieldKinds.map(([kind]) => kind)),
    x: frame.x, y: frame.y.describe('Text baseline in points from the top of the page or master.'),
    showWhen, reading, font: z.enum(fonts).default('sans'), size: z.number().min(6).max(144).default(11),
    color: color.default('#192940'), align: z.enum(['left', 'center', 'right']).default('left'),
    prefix: printable(80).default(''), suffix: printable(80).default('')}),
  z.strictObject({kind: z.literal('graphic'), name: label(), x: frame.x, y: frame.y, showWhen, reading,
    width: frame.width.optional(), height: frame.height.optional(),
    graphic: key.describe('Key of a reusable graphic in design.graphics.'),
    text: z.record(key, placementText).optional().describe('Replacement copy by text slot key. Use a string or an array of literal and named-value parts.')}),
  z.strictObject({kind: z.literal('image'), ...frame,
    asset: z.enum(Object.keys(samplePhotos)).describe('Built-in sample used as the starting image.'),
    imageKey: key.optional(), recordImageField: key.optional(), fit: z.enum(['contain', 'cover']).default('contain'),
    photoPlacement: z.strictObject({
      x: z.number().min(-photoPositionLimit).max(photoPositionLimit),
      y: z.number().min(-photoPositionLimit).max(photoPositionLimit),
      width: z.number().min(minimumPhotoSize).max(photoPositionLimit),
      height: z.number().min(minimumPhotoSize).max(photoPositionLimit)
    }).optional().describe('Exact bitmap position from the top left in points, independent of the frame.')}),
  z.strictObject({kind: z.literal('table'), ...frame, input: key}),
  z.strictObject({kind: z.literal('lease-comparison'), name: label(), key, showWhen, reading,
    x: frame.x.default(leaseFrame.x), y: frame.y.default(leaseFrame.y),
    input: key, category: key, value: key, subtractField: key.optional(), unit: z.enum(['MW', 'MWh']).default('MWh'),
    firstRow: z.number().int().min(1).max(tableLimits.rows).default(1), rowLimit: z.number().int().min(3).max(14).default(14),
    options: z.tuple([leaseOption, leaseOption, leaseOption]).optional(), trialIndex: z.number().int().min(0).max(2).optional(),
    terms: leaseTerms.optional(), presentation: z.strictObject({legend: z.boolean(), assumptions: z.boolean()}).optional()}),
  z.strictObject({kind: z.literal('lease-text'), ...textFrame, lease: key, field: z.enum(reserveParagraphs)}),
  z.strictObject({kind: z.literal('chart'), ...frame, title: label(70), input: key,
    style: z.enum(chartStyles).default('column'), category: key,
    series: z.array(z.strictObject({field: key, color: color.optional(), label: printable(60).optional(),
      subtractField: key.optional(), multiplier: z.number().min(-1_000_000).max(1_000_000).refine(value => value !== 0).optional(),
      floorAtZero: z.boolean().optional()})).min(1).max(chartColors.length),
    firstRow: z.number().int().min(1).max(tableLimits.rows).default(1),
    rowLimit: z.number().int().min(1).max(maxChartRows).default(12), unit: printable(12).optional(),
    legendPlacement: z.enum(chartLegendPlacements).optional().describe('Position of the measured series legend in a line, bar, or column chart.'),
    axis: z.enum(['zero', 'fit']).optional().describe('Include zero or fit an automatic line scale to the data.'), valueAxis, referenceLine,
    lineStyle, marks, markTable})
]);

const pageDimensions = {width: z.number().int().min(72).max(2880).default(612),
  height: z.number().int().min(72).max(2880).default(792)};
const inset = z.number().min(0).max(2880);
const margins = z.strictObject({top: inset, right: inset, bottom: inset, left: inset}).optional();
const bleedInset = z.number().min(0).max(72);
const bleed = z.strictObject({top: bleedInset, right: bleedInset, bottom: bleedInset, left: bleedInset})
  .optional().describe('Bleed in points.');
const baselineGrid = z.strictObject({step: z.number().min(minBaselineStep).max(maxBaselineStep),
  offset: z.number().min(0).max(maxBaselineOffset).default(0)})
  .nullable().optional().describe('Text baseline grid in points. Null turns off inheritance.');

export const templateDesignSchema = z.strictObject({
  title: label(160), author: printable(160).default(''), subject: printable(160).default(''),
  firstPageNumber: z.number().int().min(1).max(9999).optional(),
  readingLanguage: z.string().refine(validReadingLanguage, 'Enter a language such as en or en-GB.').optional(),
  colorInputs: z.array(z.strictObject({key, source: color})).max(maxTemplateColorInputs).optional()
    .describe('Name original paint colors for edition-specific replacement. Data supplies colors by key.'),
  inputs: z.array(source).max(24).default([]),
  shapeStyles: z.array(z.strictObject({key, name: label(60), closed: z.boolean().default(true), ...paint}))
    .max(maxShapeStyles).default([]),
  stories: z.array(z.union([
    z.strictObject({key, text: printable(16000, true).refine(value => !!value.trim(), 'Enter story text.')}),
    z.strictObject({key, parts: textParts})
  ]))
    .max(maxReportPages * 40).default([]),
  graphics: z.array(z.strictObject({key, name: label(60), ...pageDimensions,
    layers: z.array(layer).min(1).max(40)})).max(maxGraphics).default([]),
  masters: z.array(z.strictObject({key, name: label(), ...pageDimensions, baselineGrid,
    under: z.array(layer).max(40).default([]), over: z.array(layer).max(40).default([])})).max(24).default([]),
  pages: z.array(z.strictObject({name: label(), bookmark: z.number().int().min(1).max(3).optional(),
    master: key.optional(), margins, bleed, cropMarks: z.boolean().optional(),
    backgroundColor: color.optional().describe('Solid color behind all artwork, including the bleed.'),
    repeatFor: z.strictObject({input: key, keyField: key, filter: cellCondition.optional(), sort: rowSort.optional()}).optional()
      .describe('Print one copy of this page per dataset record, pairing editions by the unique key field.'),
    baselineGrid, ...pageDimensions, showWhen: namedVisibility, layers: z.array(layer).max(40)})).min(1).max(maxReportPages)
});

export function draftTemplate(design) {
  const {title, author, subject, firstPageNumber, readingLanguage, inputs, stories, masters, pages, shapeStyles, graphics, colorInputs} = templateDesignSchema.parse(design);
  const template = {title, author, subject, ...(firstPageNumber === undefined ? {} : {firstPageNumber}),
    ...(readingLanguage === undefined ? {} : {readingLanguage}),
    images: {}, stories: {}, storyStyles: {}, tables: {}, fonts: [],
    masters: [], graphics: [], templateInputs: [], pages: []};
  if (colorInputs?.length) {
    const colors = Object.fromEntries(colorInputs.map(({source, key}) => [source.toLowerCase(), key]));
    if (Object.keys(colors).length !== colorInputs.length || !validTemplateColorInputs(colors))
      throw Error('Give each original paint color a different template key.');
    template.templateColorInputs = colors;
  }
  const styles = new Map(), styleNames = new Set();
  for (const style of shapeStyles) {
    if (styles.has(style.key)) throw Error('Duplicate shape style key “' + style.key + '”.');
    const name = style.name.trim();
    if (styleNames.has(name.toLowerCase())) throw Error('Duplicate shape style name “' + name + '”.');
    styleNames.add(name.toLowerCase());
    styles.set(style.key, {id: crypto.randomUUID(), name, appearance: designAppearance(style, style.closed)});
  }
  if (styles.size) template.shapeStyles = [...styles.values()];
  const inputSources = new Map();
  const storySources = new Map();
  const sample = {};
  for (const input of inputs) {
    if (inputSources.has(input.key)) throw Error('Duplicate template input “' + input.key + '”.');
    const tableId = crypto.randomUUID();
    const isValues = input.mode === 'values';
    const table = isValues
      ? createNamedSource(input.name, input.fields.map(({label, sample}) => ({label, sample})))
      : newTable(input.name, input.fields.length, 0,
        {headerFill: input.headerColor ?? '#192b55', headerText: '#ffffff'});
    const columns = table.columns.slice(isValues ? 1 : 0).map((column, index) => {
      column.label = input.fields[index].label;
      if (!isValues && input.fields[index].format) column.format = input.fields[index].format;
      return {id: column.id, key: input.fields[index].key};
    });
    template.tables[tableId] = table;
    template.templateInputs.push({tableId, key: input.key, mode: input.mode, columns, ...(input.paginate ? {paginate: true} : {})});
    const inputSource = {tableId, table, mode: input.mode,
      columns: new Map(columns.map(({key, id}) => [key, id])), frameCount: 0};
    inputSources.set(input.key, inputSource);
    if (!isValues && input.printView) {
      const {filter, sort, group} = input.printView;
      const view = {
        ...(filter ? {filter: {columnId: columnId(inputSource, filter.field), operator: filter.operator, value: filter.value}} : {}),
        ...(sort ? {sort: {columnId: columnId(inputSource, sort.field), kind: sort.kind, direction: sort.direction}} : {}),
        ...(group ? {group: {columnId: columnId(inputSource, group.field),
          ...(group.hideColumn === undefined ? {} : {hideColumn: group.hideColumn}),
          ...(group.subtotals?.length ? {subtotals: group.subtotals.map(field => columnId(inputSource, field))} : {})}} : {})
      };
      if (!validTablePrintView(view)) throw Error('“' + input.name + '” needs a valid print view filter, sort, or group.');
      table.printView = view;
    }
    if (!isValues && input.highlights?.length) {
      table.highlights = input.highlights.map(rule => ({
        target: rule.target, when: {columnId: columnId(inputSource, rule.when.field), operator: rule.when.operator, value: rule.when.value},
        ...(rule.target === 'cell' ? {columnId: columnId(inputSource, rule.field)} : {}),
        ...(rule.fill ? {fill: rule.fill} : {}), ...(rule.ink ? {ink: rule.ink} : {})
      }));
      if (!validTableHighlights(table.highlights)) throw Error('“' + input.name + '” needs valid table highlights.');
    }
    const section = isValues ? 'values' : 'datasets';
    sample[section] ??= Object.create(null);
    sample[section][input.key] = isValues
      ? Object.fromEntries(input.fields.map(({key}, index) => [key, table.rows[0][index + 1]]))
      : input.sample;
  }
  for (const story of stories) {
    if (storySources.has(story.key)) throw Error('Duplicate story “' + story.key + '”.');
    const thread = crypto.randomUUID();
    const data = story.parts ? composeText(story.parts, story.key, inputSources) : {source: story.text, fields: []};
    template.stories[thread] = data.source;
    if (data.fields.length) (template.storyFields ??= {})[thread] = data.fields;
    storySources.set(story.key, {thread, frameCount: 0});
  }
  const graphicSources = new Map(), graphicNames = new Set();
  for (const graphic of graphics) {
    if (graphicSources.has(graphic.key)) throw Error('Duplicate reusable graphic key “' + graphic.key + '”.');
    const name = graphic.name.trim();
    if (graphicNames.has(name.toLowerCase())) throw Error('Duplicate reusable graphic name “' + name + '”.');
    graphicNames.add(name.toLowerCase());
    const slots = new Map();
    for (const layer of graphic.layers) {
      if (layer.reading) throw Error('Assign the reading role to the graphic placement on a report page.');
      if (['contents', 'story', 'table', 'lease-comparison', 'lease-text'].includes(layer.kind))
        throw Error('“' + layer.name + '” needs a report page and cannot be in a reusable graphic.');
      if (!layer.slot) continue;
      if (slots.has(layer.slot)) throw Error('Duplicate text slot “' + layer.slot + '” in “' + name + '”.');
      if (slots.size >= maxGraphicSlots) throw Error('“' + name + '” exceeds the ' + maxGraphicSlots + ' text slot limit.');
      slots.set(layer.slot, crypto.randomUUID());
    }
    graphicSources.set(graphic.key, {id: crypto.randomUUID(), name, width: graphic.width, height: graphic.height, slots});
  }
  const leases = new Map();
  for (const page of pages) for (const layer of page.layers) {
    if (layer.kind !== 'lease-comparison') continue;
    if (leases.has(layer.key)) throw Error('Duplicate lease comparison key “' + layer.key + '”.');
    leases.set(layer.key, crypto.randomUUID());
  }
  function place(layer, owner, slots) {
    const visibility = visibilityRule(layer.showWhen, layer.name, inputSources, owner.repeatFor);
    const semantics = layer.reading ? {reading: layer.reading} : {};
    if (layer.kind === 'graphic') return {...placeGraphic(layer, owner, graphicSources, inputSources), ...visibility, ...semantics};
    const outside = layer.kind === 'path'
      ? layer.points.some(({x, y}) => x > owner.width || y > owner.height)
      : layer.x + (layer.width ?? (layer.kind === 'lease-comparison' ? leaseFrame.width : 0)) > owner.width
        || layer.y + (layer.height ?? (layer.kind === 'lease-comparison' ? leaseFrame.height : 0)) > owner.height;
    if (outside) throw Error('“' + layer.name + '” extends beyond “' + owner.name + '”.');
    if (layer.slot && !slots) throw Error('“' + layer.name + '” needs a reusable graphic to expose a text slot.');
    const slot = layer.slot ? {textSlotId: slots.get(layer.slot), textSlotKey: layer.slot} : {};
    return {...createLayer(layer, owner.height, inputSources, storySources, styles, owner.repeatFor, leases), ...slot, ...visibility, ...semantics};
  }
  template.graphics = graphics.map(graphic => {
    const {slots, ...definition} = graphicSources.get(graphic.key);
    return {...definition, items: graphic.layers.map(layer => place(layer, definition, slots))};
  });
  const masterIds = new Map();
  template.masters = masters.map(master => {
    if (masterIds.has(master.key)) throw Error('Duplicate master “' + master.key + '”.');
    const id = crypto.randomUUID();
    masterIds.set(master.key, id);
    const items = ['under', 'over'].flatMap(placement => master[placement].map(layer => {
      if (layer.reading) throw Error('Assign reading roles to layers on report pages.');
      if (['story', 'contents', 'table', 'lease-comparison', 'lease-text'].includes(layer.kind))
        throw Error('Place “' + layer.name + '” on a report page to use it.');
      return {...place(layer, master), masterLayer: placement};
    }));
    return {id, name: master.name, width: master.width, height: master.height, items,
      ...(master.baselineGrid === undefined ? {} : {baselineGrid: master.baselineGrid})};
  });
  template.pages = pages.map(page => {
    const {name, bookmark, width, height, layers, showWhen, master, margins, bleed, cropMarks, backgroundColor} = page;
    const masterId = master ? masterIds.get(master) : undefined;
    if (master && !masterId) throw Error('Unknown master “' + master + '” on page “' + name + '”.');
    const layout = margins || bleed || cropMarks ? {margins, bleed, cropMarks: cropMarks ?? false} : undefined;
    if (!validPageLayout(layout, page)) throw Error('“' + name + '” needs at least 24 points inside its margins and valid bleed in points.');
    const input = page.repeatFor && getSource(inputSources, page.repeatFor.input, 'dataset');
    const repeatFor = input && {tableId: input.tableId, keyColumn: columnId(input, page.repeatFor.keyField)};
    if (repeatFor && (page.repeatFor.filter || page.repeatFor.sort)) {
      const {filter, sort} = page.repeatFor;
      const view = {};
      if (filter) view.filter = {columnId: columnId(input, filter.field), operator: filter.operator, value: filter.value};
      if (sort) view.sort = {columnId: columnId(input, sort.field), kind: sort.kind, direction: sort.direction};
      if (!validTablePrintView(view)) throw Error('“' + name + '” needs a valid record filter and sort order.');
      repeatFor.view = view;
    }
    return {id: crypto.randomUUID(), name, width, height, ...(bookmark === undefined ? {} : {bookmark}),
      ...(repeatFor ? {repeatFor} : {}),
      ...(masterId ? {masterId} : {}), ...(layout ? {layout} : {}),
      ...(backgroundColor ? {backgroundColor: backgroundColor.toLowerCase()} : {}),
      ...(page.baselineGrid === undefined ? {} : {baselineGrid: page.baselineGrid}),
      ...visibilityRule(showWhen, name, inputSources),
      items: layers.map(layer => place(layer, {...page, repeatFor: input}))};
  });
  if (!validGraphicGraph(template.pages, template.masters, template.graphics))
    throw Error('A reusable graphic is cyclic or exceeds the report drawing or nesting limit.');
  for (const [key, story] of storySources)
    if (!story.frameCount) throw Error('Story “' + key + '” needs at least one frame.');
  const images = photoSlotKeys(template);
  if (images.length) sample.images = Object.fromEntries(images.map(key => [key, null]));
  if (colorInputs?.length) sample.colors = Object.fromEntries(colorInputs.map(({key}) => [key, null]));
  const updates = bindTemplateData(template, sample);
  for (const [id, rows] of Object.entries(updates)) template.tables[id].rows = rows;
  return template;
}

function placeGraphic(layer, owner, graphics, sources) {
  const graphic = graphics.get(layer.graphic);
  if (!graphic) throw Error('Unknown reusable graphic “' + layer.graphic + '” on “' + layer.name + '”.');
  const scaleX = layer.width !== undefined ? layer.width / graphic.width
    : layer.height !== undefined ? layer.height / graphic.height : 1;
  const scaleY = layer.height !== undefined ? layer.height / graphic.height : scaleX;
  if ([scaleX, scaleY].some(scale => scale < .01 || scale > 100))
    throw Error('“' + layer.name + '” must scale between 1 and 10,000 percent.');
  if (layer.x + graphic.width * scaleX > owner.width + .000001 || layer.y + graphic.height * scaleY > owner.height + .000001)
    throw Error('“' + layer.name + '” extends beyond “' + owner.name + '”.');
  const values = Object.entries(layer.text ?? {}).map(([key, value]) => {
    const slot = graphic.slots.get(key);
    if (!slot) throw Error('Unknown text slot “' + key + '” on “' + layer.name + '”.');
    if (typeof value === 'string') return [slot, value];
    const data = composeText(value, layer.name + ' · ' + key, sources, maxGraphicSlotText);
    return [slot, data.fields.length ? data : data.source];
  });
  return {...newItem('graphic', layer.name, []), graphicId: graphic.id, x: layer.x, y: layer.y, scaleX, scaleY,
    ...(values.length ? {graphicText: Object.fromEntries(values)} : {})};
}

function visibilityRule(showWhen, name, sources, recordInput) {
  if (!showWhen) return {};
  const {input, field, recordField, operator, value} = showWhen;
  const source = recordField ? recordInput : getSource(sources, input, 'values');
  if (!source) throw Error('“' + name + '” needs a repeating page to use current-record visibility.');
  const rule = {tableId: source.tableId, columnId: columnId(source, recordField ?? field), operator, value,
    ...(recordField ? {record: true} : {})};
  if (!validVisibilityRule(rule))
    throw Error('“' + name + '” needs a comparison value for equals or differs. Leave it out for filled or blank.');
  return {visibilityRule: rule};
}

function getSource(sources, key, mode) {
  const input = sources.get(key);
  if (input?.mode !== mode) throw Error('“' + key + '” must refer to a ' + (mode === 'values' ? 'named-values input.' : 'dataset.'));
  return input;
}

function columnId(input, key) {
  const id = input.columns.get(key);
  if (!id) throw Error('Unknown input field “' + key + '” in “' + input.table.name + '”.');
  return id;
}

function chartAppearance(layer, input, series) {
  const {style, name, lineStyle, marks, markTable} = layer;
  const result = {};
  const plottedColumn = field => {
    const column = columnId(input, field);
    if (!series.some(item => item.column === column)) throw Error('“' + field + '” must be a plotted series on “' + name + '”.');
    return column;
  };
  if (lineStyle) {
    if (style !== 'line') throw Error('“' + name + '” needs a line chart to configure line appearance.');
    const {highlight, band, ...appearance} = lineStyle;
    if (highlight) {
      appearance.highlight = {...defaultLineHighlight(highlight.from, highlight.to), ...highlight};
      if (highlight.readings) appearance.highlight.readings = highlight.readings.map(reading =>
        ({...reading, series: plottedColumn(reading.series)}));
    }
    if (band) {
      const first = plottedColumn(band.first), second = plottedColumn(band.second);
      if (first === second) throw Error('Choose two different series for the comparison fill on “' + name + '”.');
      appearance.band = {...band, first, second};
    }
    result.lineStyle = appearance;
  }
  if (marks) {
    if (!['marks', 'stacked-marks', 'total'].includes(style))
      throw Error('“' + name + '” needs a mark chart or calculated total to configure mark appearance.');
    if (marks.plot && style !== 'stacked-marks') throw Error('“' + name + '” needs stacked marks to configure the plot.');
    if (marks.totalPrint && style !== 'total') throw Error('“' + name + '” needs a calculated total to use total typography.');
    result.marks = {...defaultMarks, ...marks};
    if (result.marks.thickness > result.marks.pitch) throw Error('Mark thickness must fit the spacing on “' + name + '”.');
  }
  if (markTable) {
    if (style !== 'stacked-marks') throw Error('“' + name + '” needs stacked marks to display its chart data table.');
    const {heading, peak, rows, print} = markTable;
    result.markTable = {heading, ...(print ? {print} : {}), rows: rows.map(({field, subtractField, label, color, bold}) => {
      if (field === layer.category || subtractField === layer.category || subtractField === field)
        throw Error('Choose value fields for the chart data table on “' + name + '”.');
      const column = columnId(input, field);
      return {column, label: label ?? '', color: color ?? result.marks?.ink ?? defaultMarks.ink,
        ...(subtractField ? {subtractColumn: columnId(input, subtractField)} : {}), ...(bold === undefined ? {} : {bold})};
    })};
    if (peak) result.markTable.peak = {column: plottedColumn(peak.field), suffix: peak.suffix,
      ...(peak.size === undefined ? {} : {size: peak.size})};
  }
  return result;
}

function composeText(parts, name, sources, limit = 16000, recordInput) {
  const fields = [];
  const source = parts.map(part => {
    if (typeof part === 'string') return part;
    let field;
    if ('recordField' in part) {
      if (!recordInput) throw Error('“' + name + '” needs a repeating page to read the current record.');
      field = {kind: 'record', tableId: recordInput.tableId, valueColumn: columnId(recordInput, part.recordField)};
    } else if ('sum' in part) {
      const {sum, subtractField, firstRow, rowLimit, factor, floorAtZero} = part;
      const input = getSource(sources, part.input, 'dataset');
      if (subtractField === sum || part.format?.kind === 'date')
        throw Error('Use separate columns and a numeric format for the total on “' + name + '”.');
      field = {kind: 'sum', tableId: input.tableId, valueColumn: columnId(input, sum), firstRow, rowLimit, factor, floorAtZero,
        ...(subtractField ? {subtractColumn: columnId(input, subtractField)} : {})};
    } else if ('extreme' in part) {
      const input = getSource(sources, part.input, 'dataset');
      const {byField, direction, tieText, also} = part.extreme;
      if (also?.byField === byField) throw Error('Choose different ranking fields for “' + name + '”.');
      field = {kind: 'extreme', tableId: input.tableId, valueColumn: columnId(input, part.field),
        extreme: {byColumn: columnId(input, byField), direction, ...(tieText === undefined ? {} : {tieText}),
          ...(also ? {also: {byColumn: columnId(input, also.byField), direction: also.direction, otherwiseText: also.otherwiseText}} : {})}};
    } else if ('comparison' in part) {
      const input = getSource(sources, part.input, 'dataset');
      if (part.comparison.against === 'row' && (!part.otherRow || part.otherRow === part.rowLabel))
        throw Error('Choose a different comparison row for “' + name + '”.');
      field = {kind: 'comparison', tableId: input.tableId, rowLabel: part.rowLabel,
        labelColumn: columnId(input, part.rowLabelField), valueColumn: columnId(input, part.field),
        comparison: part.comparison, ...(part.comparison.against === 'row' ? {otherRow: part.otherRow} : {})};
    } else if ('rowLabelField' in part) {
      const input = getSource(sources, part.input, 'dataset');
      if (part.field === part.subtractField || part.format?.kind === 'date')
        throw Error('Use separate value columns and a numeric format for the row difference on “' + name + '”.');
      field = {kind: 'row-difference', tableId: input.tableId, rowLabel: part.rowLabel,
        labelColumn: columnId(input, part.rowLabelField), valueColumn: columnId(input, part.field),
        subtractColumn: columnId(input, part.subtractField)};
    } else {
      const input = getSource(sources, part.input, 'values');
      field = namedTextField(input.tableId, input.table, columnId(input, part.field));
    }
    fields.push({...field, id: fields.length + 1, ...(part.format ? {format: part.format} : {})});
    return '{{' + fields.length + '}}';
  }).join('');
  if (!source.trim() || !validText(source, limit, true) || fields.length > maxDataFields
      || dataTokens(source).length !== fields.length)
    throw Error('“' + name + '” needs valid text within the frame limits. Use data field objects for token references.');
  return {source, fields};
}

function designAppearance(layer, closed, base) {
  let fill = base?.fill ?? (closed ? {color: '#2457d6', opacity: 1, noFill: false, gradient: null} : null);
  const definedFill = layer.fill;
  if (!closed && definedFill && definedFill.kind !== 'none')
    throw Error('“' + layer.name + '” needs a closed path to use a fill.');
  if (closed && definedFill) {
    if (definedFill.kind === 'linear') {
      const {angle, stops, opacity} = definedFill;
      fill = {color: stops[0].color, opacity, noFill: false, gradient: {angle, stops}};
    } else if (definedFill.kind === 'stacked-fade') {
      const {color, angle, extent, layers, opacity, darkest} = definedFill;
      fill = {color, opacity: 1, noFill: false, gradient: null, fade: {angle, extent, layers, opacity, darkest}};
    } else if (definedFill.kind === 'solid') {
      fill = {color: definedFill.color, opacity: definedFill.opacity, noFill: false, gradient: null};
    } else fill = {...fill, noFill: true, gradient: null};
  }
  const stroke = layer.stroke === undefined ? (base ? base.stroke : closed ? null : defaultStroke('#192940', false))
    : layer.stroke && {...layer.stroke, cap: layer.stroke.cap ?? (layer.stroke.pattern === 'dotted' ? 'round' : 'butt')};
  if (closed && stroke?.endWidth != null) throw Error('“' + layer.name + '” needs an open path to use a tapered stroke.');
  if (!stroke && (!closed || fill.noFill)) throw Error('“' + layer.name + '” needs a stroke when it has no fill.');
  const shadow = layer.shadow === undefined ? base?.shadow ?? null : layer.shadow;
  return {closed, fill, stroke, shadow};
}

function createShape(layer, pageHeight, styles) {
  const rectangle = layer.kind === 'rectangle';
  const closed = rectangle || layer.closed;
  if (!rectangle && closed && layer.points.length < 3)
    throw Error('“' + layer.name + '” needs at least three anchors to close the path.');
  const style = styles.get(layer.shapeStyle);
  if (layer.shapeStyle && !style) throw Error('Unknown shape style “' + layer.shapeStyle + '” on “' + layer.name + '”.');
  if (style && style.appearance.closed !== closed)
    throw Error('The shape style for “' + layer.name + '” must match its open or closed path.');
  const legacyFill = layer.color !== undefined || layer.opacity !== undefined;
  if (legacyFill && (style || layer.fill))
    throw Error('Set color and opacity inside the fill on “' + layer.name + '” when using a style or explicit fill.');
  const vector = rectangle ? rectangleVector(layer, layer.color) : {closed, points: layer.points, color: '#192940'};
  if (rectangle && !style && !layer.fill && layer.stroke === undefined && layer.shadow === undefined) {
    vector.opacity = layer.opacity ?? 1;
    return {...newItem('shape', layer.name, vectorCommands(vector, pageHeight)), vector};
  }
  const entry = {...newItem(rectangle ? 'shape' : 'vector', layer.name, []), vector};
  const properties = legacyFill
    ? {...layer, fill: {kind: 'solid', color: vector.color, opacity: layer.opacity ?? 1}} : layer;
  paintShape(entry, designAppearance(properties, closed, style?.appearance), pageHeight);
  if (style) entry.shapeStyleId = style.id;
  return entry;
}

function createLayer(layer, pageHeight, sources, stories, styles, recordInput, leases) {
  const {kind, name, x, y, width, height} = layer;
  if (kind === 'page-field') {
    const commands = [cmd('rgb', parseColor(layer.color)),
      cmd('text', [fonts.indexOf(layer.font), x, pageHeight - y, layer.size, 0], '')];
    return {...newItem('text', name, commands), pageField: {kind: layer.field, alignment: layer.align,
      prefix: layer.prefix, suffix: layer.suffix}};
  }
  if (kind === 'contents') {
    const {size, leading, color, maxLevel, leaders} = layer;
    return {...newItem('contents', name, []),
      contents: {x, y, width, height, font: fonts.indexOf(layer.font), size, leading, color, maxLevel, leaders}};
  }
  if (kind === 'rectangle' || kind === 'path') return createShape(layer, pageHeight, styles);
  if (kind === 'image') {
    const entry = newItem('image', name, []);
    entry.crop = {frame: [x, pageHeight - y - height, x + width, pageHeight - y],
      aspect: width / height, fit: layer.fit, zoom: 100, focusX: .5, focusY: .5, mask: 'rectangle', outline: []};
    if (layer.photoPlacement) {
      const {x, y, width, height} = layer.photoPlacement;
      const placement = [x, pageHeight - y - height, width, height];
      if (!validPhotoPlacement(placement)) throw Error('Photo placement for “' + name + '” is outside the supported range.');
      entry.crop.placement = placement;
    }
    if (layer.imageKey) entry.templateImage = layer.imageKey;
    if (layer.recordImageField) {
      if (!recordInput) throw Error('“' + name + '” needs a repeating page to choose an image from its record.');
      entry.recordPhoto = {tableId: recordInput.tableId, columnId: columnId(recordInput, layer.recordImageField)};
    }
    applyCrop(entry, layer.asset);
    return entry;
  }
  if (kind === 'lease-comparison') {
    const input = getSource(sources, layer.input, 'dataset');
    const fields = [layer.category, layer.value, layer.subtractField].filter(Boolean);
    if (new Set(fields).size !== fields.length)
      throw Error('Choose separate time and value fields for “' + name + '”.');
    const series = {column: columnId(input, layer.value), color: chartColors[0],
      ...(layer.subtractField ? {subtractColumn: columnId(input, layer.subtractField)} : {})};
    const reserveStudy = newReserveStudy();
    Object.assign(reserveStudy, {id: leases.get(layer.key),
      tableBinding: {tableId: input.tableId, category: columnId(input, layer.category), series: [series],
        first: layer.firstRow, limit: layer.rowLimit, unit: layer.unit}});
    for (const property of ['options', 'trialIndex', 'terms', 'presentation'])
      if (layer[property] !== undefined) reserveStudy[property] = layer[property];
    if (!validReserveStudy(reserveStudy))
      throw Error('Choose valid lease options in increasing power order and review the trial terms for “' + name + '”.');
    return {...newItem('chart', name, []), x: x - leaseFrame.x, y: y - leaseFrame.y, reserveStudy};
  }
  if (kind === 'text' || kind === 'story' || kind === 'lease-text') {
    if (layer.fitMinSize !== undefined && layer.fitMinSize > layer.size)
      throw Error('The minimum type size for “' + name + '” must be at or below its authored size.');
    if (layer.columns && !validTextColumns(layer))
      throw Error('“' + name + '” is too narrow for its text columns and gutter.');
    if (kind === 'text' && layer.keepParagraphLines && !layer.columns)
      throw Error('“' + name + '” needs columns to protect paragraph breaks.');
    const block = {text: '', x, baseline: y, width, height, size: layer.size,
      leading: layer.leading ?? layer.size * 1.25, font: fonts.indexOf(layer.font),
      color: parseInt(layer.color.slice(1), 16), alignment: layer.align,
      ...(layer.spaceAfter === undefined ? {} : {spaceAfter: layer.spaceAfter}),
      ...(layer.characterWidth === undefined ? {} : {characterWidth: layer.characterWidth}),
      ...(layer.firstLineIndent === undefined ? {} : {firstLineIndent: layer.firstLineIndent}),
      ...(layer.hangingIndent === undefined ? {} : {hangingIndent: layer.hangingIndent}),
      ...(layer.fixedLeading ? {fixedLeading: true} : {}),
      ...(layer.glyphFallback ? {glyphFallback: true} : {}),
      ...(layer.columns ? {columns: layer.columns} : {}),
      ...(layer.keepParagraphLines ? {keepParagraphLines: true} : {}),
      ...(layer.alignToBaselineGrid ? {alignToBaselineGrid: true} : {})};
    const entry = {...newItem('paragraph', name, []), textBlock: block};
    if (kind === 'lease-text') {
      const reserveSource = leases.get(layer.lease);
      if (!reserveSource) throw Error('Unknown lease comparison “' + layer.lease + '” on “' + name + '”.');
      Object.assign(block, {binding: layer.field, reserveSource});
      return entry;
    }
    if (kind === 'story') {
      const story = stories.get(layer.story);
      if (!story) throw Error('Unknown story “' + layer.story + '” on frame “' + name + '”.');
      block.thread = story.thread;
      block.order = story.frameCount++;
      return entry;
    }
    if (layer.fitMinSize !== undefined) block.fitMinSize = layer.fitMinSize;
    const data = composeText(layer.parts, name, sources, 16000, recordInput);
    if (data.fields.length) block.dataText = data;
    else block.text = data.source;
    return entry;
  }
  const input = getSource(sources, layer.input, 'dataset');
  const entry = newItem(kind, name, []);
  if (kind === 'table') {
    entry.tableFrame = {tableId: input.tableId, x, y, width, height, order: input.frameCount++};
  } else {
    const series = layer.series.map(({field, color, label, subtractField, multiplier, floorAtZero}, index) => {
      if (subtractField && (subtractField === field || subtractField === layer.category))
        throw Error('“' + name + '” needs a separate numeric field for subtraction.');
      return {column: columnId(input, field), color: color ?? chartColors[index],
        ...(label === undefined ? {} : {label}),
        ...(subtractField ? {subtractColumn: columnId(input, subtractField)} : {}),
        ...(multiplier === undefined ? {} : {multiplier}),
        ...(floorAtZero === undefined ? {} : {floorAtZero})};
    });
    const category = columnId(input, layer.category);
    const distinct = new Set([category, ...series.map(part => part.column)]);
    if (distinct.size !== series.length + 1) throw Error('“' + name + '” needs separate category and series fields.');
    if ((layer.valueAxis || layer.referenceLine) && !chartHasValueAxis(layer.style))
      throw Error('“' + name + '” needs a line, bar, or column chart to configure a value scale or target.');
    if (layer.legendPlacement && !chartHasValueAxis(layer.style))
      throw Error('“' + name + '” needs a line, bar, or column chart to place its legend.');
    if (layer.axis && layer.style !== 'line') throw Error('“' + name + '” needs a line chart to configure its automatic value scale.');
    if (!validValueAxis(layer.valueAxis)) throw Error('“' + name + '” needs an increasing fixed scale.');
    entry.chart = {title: layer.title, style: layer.style, unit: layer.unit, x, y, width, height,
      ...(layer.axis ? {axis: layer.axis} : {}),
      ...(layer.legendPlacement ? {legendPlacement: layer.legendPlacement} : {}),
      ...(layer.valueAxis ? {valueAxis: layer.valueAxis} : {}), ...(layer.referenceLine ? {referenceLine: layer.referenceLine} : {}),
      ...chartAppearance(layer, input, series),
      accent: series[0].color, rows: [], binding: {tableId: input.tableId, category, series,
        first: layer.firstRow, limit: layer.rowLimit}};
  }
  return entry;
}
