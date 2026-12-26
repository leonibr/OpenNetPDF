import {syncRecordVisibility} from './layer-visibility.js';
import {paintContours, textWrapContexts} from './text-wrap.js';
import {captionPhotos} from './photo-captions.js';
import {itemMatrix} from './navigation.js';
import {drawingHeight, walkItems} from './graphics.js';
import {refreshDataText, resolveDataText, storyData} from './data-text.js';
import {nativeMetrics} from './fonts.js';
import {sliceStyles} from './text-styles.js';
import {baselineGridForText} from './page-layout.js';
import {layoutFrame, minColumnWidth, textColumns, validTextFit} from './text-composition.js';
import type {DataField} from './data-text.js';
import type {Tables} from './layer-visibility.js';
import type {SceneLayer, ScenePage, TextBlock, TextOffsets, TextStyle} from './scene-model.js';
import type {LayoutBlock, Receiver} from './text-composition.js';
import type {WrapFor} from './text-wrap.js';

type TextReport = {
  pages: ScenePage[];
  masters: ScenePage[];
  graphics: ScenePage[];
  tables: Tables;
  stories?: Record<string, string>;
  storyStyles?: Record<string, TextStyle[]>;
  storyFields?: Record<string, DataField[]>;
};
type Paragraph = SceneLayer & {textBlock: TextBlock};
type StoryFrame = {entry: Paragraph; owner: ScenePage};
type GridFor = (entry: SceneLayer, owner: ScenePage) => LayoutBlock['lineGrid'];

export {fitTextColumns, fitTextLabel, fittedTextSize, layoutFrame, maxColumnCount, maxColumnGutter,
  measureRun, minimumTextWidth, paragraphCommands, textColumns, textFrameBounds, validTextColumns, validTextFit}
  from './text-composition.js';

const q = (value: number) => Number(value.toFixed(6));
const wrappedFrames = new WeakMap<TextReport, Map<SceneLayer, ScenePage>>();
const fittedFrames = new WeakSet<TextBlock>();
const captionHeights = new WeakMap<SceneLayer, number>();
export function paintParagraph(entry: SceneLayer, pageHeight: number, wrapFor: WrapFor | null = null, lineGrid: LayoutBlock['lineGrid'] = null) {
  const block = entry.textBlock;
  if (!block) return;
  const result = layoutFrame(lineGrid ? {...block, lineGrid} : block, pageHeight, block.text, block.styles || [], wrapFor);
  entry.commands = result.commands;
  block.overflow = block.text.length - result.consumed;
  if (result.renderedSize === undefined) {
    delete block.fittedSize;
    fittedFrames.delete(block);
  } else {
    block.fittedSize = result.renderedSize;
    fittedFrames.add(block);
  }
}

export function heightToFitParagraph(scene: TextReport, owner: ScenePage, entry: SceneLayer, pageHeight: number, maximum: number) {
  const block = entry.textBlock;
  if (block?.height == null) return null;
  const maximumStep = Math.floor(maximum * 4);
  let low = Math.floor(block.height * 4) + 1;
  if (low > maximumStep) return null;

  const master = scene.masters.find(candidate => candidate.id === owner.masterId);
  const lineGrid = baselineGridForText(entry, owner, master);
  const context = textWrapContexts(scene, {entry, height: maximumStep / 4}).get(entry);
  const fits = (step: number) => {
    const candidate = {...block, height: step / 4, lineGrid};
    return layoutFrame(candidate, pageHeight, block.text, block.styles, context?.wrap).consumed === block.text.length;
  };

  if (!fits(maximumStep)) return null;
  let high = maximumStep;
  while (low < high) {
    const middle = Math.floor((low + high) / 2);
    if (fits(middle)) high = middle;
    else low = middle + 1;
  }
  return low / 4;
}

export function storyFrames(scene: Pick<TextReport, 'pages'>, thread: string | null | undefined) {
  if (!thread) return [];
  const frames: StoryFrame[] = [];
  const story = thread;
  function visit(entry: SceneLayer, owner: ScenePage) {
    if (isStoryParagraph(entry, story)) frames.push({entry, owner});
    for (const child of entry.children || []) visit(child, owner);
  }
  for (const owner of scene.pages) for (const entry of owner.items) visit(entry, owner);
  return frames.sort((a,b) => (a.entry.textBlock.order ?? 0) - (b.entry.textBlock.order ?? 0));
}

function isStoryParagraph(entry: SceneLayer, thread: string): entry is Paragraph {
  return entry.textBlock?.thread === thread;
}

const storySpans = new WeakMap<SceneLayer, TextOffsets>();

export function storySpan(entry: SceneLayer) {
  return storySpans.get(entry);
}

export function omittedParagraphText(entry: SceneLayer | undefined, scene: TextReport) {
  const block = entry?.textBlock;
  if (!block?.overflow) return '';
  if (!block.thread) return block.text.slice(-block.overflow);

  // A linked frame stores only its visible copy. Its overset count is relative to the story.
  const data = storyData(scene, block.thread);
  const text = data ? resolveDataText(data, scene.tables).text : scene.stories?.[block.thread];
  return text?.slice(-block.overflow) ?? '';
}

function reflowStories(scene: TextReport, contexts: ReturnType<typeof textWrapContexts>,
  repainted: Set<SceneLayer>, gridFor: GridFor) {
  function layoutBlock(entry: Paragraph, owner: ScenePage): LayoutBlock {
    const block = entry.textBlock;
    const lineGrid = gridFor(entry, owner);
    return lineGrid ? {...block, lineGrid} : block;
  }

  const stories = scene.stories || {};
  const storyStyles = scene.storyStyles || {};
  for (const [thread, source] of Object.entries(stories)) {
    const frames = storyFrames(scene, thread);
    if (!frames.length) {
      delete stories[thread];
      delete storyStyles[thread];
      if (scene.storyFields) delete scene.storyFields[thread];
      continue;
    }
    const data = storyData(scene, thread);
    const {text, styles} = data ? resolveDataText(data, scene.tables) : {text: source, styles: storyStyles[thread] || []};
    function plan(protect: boolean) {
      let offset = 0;
      return frames.map(({entry, owner}, index) => {
        const block = layoutBlock(entry, owner);
        const keep = protect && block.keepParagraphLines;
        const next = keep ? frames[index + 1] : null;
        let receiver: Receiver | undefined;
        if (next) {
          const nextBlock = layoutBlock(next.entry, next.owner);
          const {columns} = nextBlock;
          const frames = columns ? textColumns({...nextBlock, columns}).map(column => ({...nextBlock, ...column})) : [nextBlock];
          receiver = {frames, balancedBlock: columns?.balance ? nextBlock : null,
            pageHeight: drawingHeight(next.entry, next.owner), wrapFor: contexts.get(next.entry)?.wrap};
        }
        const result = layoutFrame(keep || !block.keepParagraphLines ? block : {...block, keepParagraphLines: false},
          drawingHeight(entry, owner), text.slice(offset), sliceStyles(styles, offset, text.length),
          contexts.get(entry)?.wrap, {receiver, startsMidParagraph: offset > 0 && text[offset - 1] !== '\n'});
        const end = offset + result.consumed;
        const placement = {commands: result.commands, start: offset, end};
        offset = end;
        return placement;
      });
    }
    let placements = plan(true);
    if (placements[placements.length - 1].end < text.length && frames.some(({entry}) => entry.textBlock.keepParagraphLines)) {
      const unprotected = plan(false);
      if (unprotected[unprotected.length - 1].end > placements[placements.length - 1].end) placements = unprotected;
    }
    frames.forEach(({entry}, index) => {
      const block = entry.textBlock;
      const {commands, start, end} = placements[index];
      repainted.add(entry);
      entry.commands = commands;
      block.text = text.slice(start, end).trimEnd();
      block.styles = sliceStyles(styles, start, start + block.text.length);
      storySpans.set(entry, {start, end});
      block.order = index;
      block.overflow = index === frames.length - 1 ? text.length - end : 0;
    });
  }
}

function layoutCaptions(items: SceneLayer[], height: number, changed: Set<SceneLayer>) {
  for (const [entry, photo] of captionPhotos(items)) {
    if (!photo) {
      delete entry.captionAnchor;
      continue;
    }
    const photoHeight = photo.sourceHeight ?? height;
    const frame = photo.crop?.frame;
    const contours = frame
      ? [[[frame[0], photoHeight - frame[1]], [frame[0], photoHeight - frame[3]],
        [frame[2], photoHeight - frame[1]], [frame[2], photoHeight - frame[3]]]]
      : paintContours(photo, photoHeight);
    const matrix = itemMatrix(photo);
    let left = Infinity, right = -Infinity, top = Infinity, bottom = -Infinity;
    for (const contour of contours) for (const [x, y] of contour) {
      const point = new DOMPoint(x, y).matrixTransform(matrix);
      left = Math.min(left, point.x);
      right = Math.max(right, point.x);
      top = Math.min(top, point.y);
      bottom = Math.max(bottom, point.y);
    }
    if (![left, right, top, bottom].every(Number.isFinite)) continue;
    const block = entry.textBlock;
    if (block?.height == null || !entry.captionAnchor) continue;
    const {gap, position} = entry.captionAnchor;
    const width = q(Math.min(2880, Math.max(minColumnWidth, right - left)));
    const x = q(left);
    const y = position === 'above' ? top - gap - block.height : bottom + gap;
    const baseline = q(y + nativeMetrics(block.font).ascent * block.size / 1000);
    const transformed = entry.x !== 0 || entry.y !== 0 || entry.rotation !== 0
      || entry.scaleX !== 1 || entry.scaleY !== 1 || entry.basis;
    const nativeHeight = entry.sourceHeight ?? height;
    if (!transformed && x === block.x && baseline === block.baseline && width === block.width
      && captionHeights.get(entry) === nativeHeight) continue;
    Object.assign(entry, {x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1});
    delete entry.basis;
    Object.assign(block, {x, baseline, width});
    captionHeights.set(entry, nativeHeight);
    changed.add(entry);
  }
  for (const entry of items)
    if (entry.children?.length) layoutCaptions(entry.children, entry.sourceHeight ?? height, changed);
}

export function reflowText(scene: TextReport, recordPreview?: (owner: ScenePage) => number | undefined) {
  const captionChanges = new Set<SceneLayer>();
  const owners = [...scene.pages, ...scene.masters, ...scene.graphics];
  const previewRows = new Map<ScenePage, number>();
  for (const owner of owners) {
    const previewRow = recordPreview?.(owner);
    if (previewRow !== undefined) previewRows.set(owner, previewRow);
    const record = owner.repeatRecord ?? (owner.repeatFor && {tableId: owner.repeatFor.tableId, row: previewRow ?? 0});
    syncRecordVisibility(owner.items, record);
    layoutCaptions(owner.items, owner.height, captionChanges);
  }
  const contexts = textWrapContexts(scene);
  const repainted = new Set<SceneLayer>();
  const masters = new Map(scene.masters.map(master => [master.id, master]));
  const gridFor: GridFor = (entry, owner) => baselineGridForText(entry, owner, masters.get(owner.masterId));
  reflowStories(scene, contexts, repainted, gridFor);
  for (const owner of owners) {
    const previewRow = previewRows.get(owner);
    for (const entry of walkItems(owner.items)) {
      const block = entry.textBlock;
      if (!block || block.thread) continue;
      const updated = refreshDataText(block, scene.tables, previewRow);
      if (!contexts.get(entry)?.wrap && (captionChanges.has(entry) || updated || block.alignToBaselineGrid
        || (validTextFit(block) && !fittedFrames.has(block)))) {
        paintParagraph(entry, drawingHeight(entry, owner), null, gridFor(entry, owner));
        repainted.add(entry);
      }
    }
  }
  const previous = wrappedFrames.get(scene) ?? new Map<SceneLayer, ScenePage>();
  const next = new Map<SceneLayer, ScenePage>();
  for (const [entry, {owner, wrap}] of contexts) {
    if (!wrap || !entry.textBlock) continue;
    next.set(entry, owner);
    if (entry.textBlock.thread) continue;
    paintParagraph(entry, drawingHeight(entry, owner), wrap, gridFor(entry, owner));
    repainted.add(entry);
  }
  for (const [entry, owner] of previous) {
    if (next.has(entry) || repainted.has(entry) || !entry.textBlock || entry.textBlock.thread) continue;
    paintParagraph(entry, drawingHeight(entry, owner), null, gridFor(entry, owner));
    repainted.add(entry);
  }
  wrappedFrames.set(scene, next);
  return repainted;
}

export function detachedStoryCopy<Item extends SceneLayer>(entry: Item) {
  if (entry.textBlock?.thread) {
    entry.textBlock.thread = null;
    entry.textBlock.order = 0;
    entry.textBlock.overflow = 0;
  }
  for (const child of entry.children || []) detachedStoryCopy(child);
  return entry;
}
