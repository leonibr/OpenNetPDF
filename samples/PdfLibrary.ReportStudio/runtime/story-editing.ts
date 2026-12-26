import {dataTokens, pruneDataFields, referencedDataFields, sourceOffsetAtBreak, storyData, type DataText} from './data-text.js';
import {fontForGlyph} from './fonts.js';
import {linkableText} from './frame-flow-model.js';
import {pageMargins, safeArea} from './page-layout.js';
import type {EditableProject} from './project-state.js';
import {validText} from './report-text.js';
import type {SceneLayer, ScenePage, TextBlock, TextOffsets, TextStyle} from './scene-model.js';
import {newItem} from './scene.js';
import {fitTextColumns, storyFrames, storySpan, textFrameBounds} from './text-layout.js';
import {moveStyles, sliceStyles} from './text-styles.js';

type StoryReport = Pick<EditableProject, 'pages' | 'stories' | 'storyFields' | 'storyStyles' | 'tables'>;
type Paragraph = SceneLayer & {textBlock: TextBlock};
type Frame = {entry: Paragraph; owner: ScenePage};
type StoryPart = {frames: Frame[]; thread: string; text: string; styles: TextStyle[]; data: DataText | null};

const round = (value: number) => Number(value.toFixed(6));

export function supportedText(text: string) {
  return validText(text, 16000, true) && [...text].every(glyph => glyph === '\n' || fontForGlyph(0, glyph) != null);
}

export function storyText(report: StoryReport, block: TextBlock) {
  return block.thread ? report.stories[block.thread] ?? block.text : block.dataText?.source ?? block.text;
}

export function storyStyles(report: StoryReport, block: TextBlock) {
  return (block.thread ? report.storyStyles[block.thread] : block.dataText ? block.dataText.styles : block.styles) ?? [];
}

export function paragraphData(report: StoryReport, block: TextBlock) {
  return block.thread ? storyData(report, block.thread) : block.dataText;
}

export function storeParagraphData(report: StoryReport, block: TextBlock, data: DataText | null) {
  if (!block.thread) {
    if (data) block.dataText = data;
    else delete block.dataText;
  } else if (data) {
    (report.storyFields ??= {})[block.thread] = data.fields;
  } else if (report.storyFields) delete report.storyFields[block.thread];
}

export function setStoryStyles(report: StoryReport, block: TextBlock, styles: TextStyle[]) {
  if (block.thread) {
    if (styles.length) report.storyStyles[block.thread] = styles;
    else delete report.storyStyles[block.thread];
  } else if (block.dataText) block.dataText.styles = styles;
  else if (styles.length) block.styles = styles;
  else delete block.styles;
}

export function updateStoryText(report: StoryReport, block: TextBlock, value: string, selection?: TextOffsets | null) {
  setStoryStyles(report, block, moveStyles(storyStyles(report, block), storyText(report, block), value, selection));
  if (block.thread) report.stories[block.thread] = value;
  else if (block.dataText) block.dataText.source = value;
  else block.text = value;
}

export function pruneParagraphFields(report: StoryReport, block: TextBlock) {
  if (!block.thread) { pruneDataFields(block); return; }
  const data = paragraphData(report, block);
  if (data) storeParagraphData(report, block, dataTokens(data.source).length ? {...data, fields: referencedDataFields(data)} : null);
}

export function constrainHeight(entry: Paragraph, owner: ScenePage) {
  const block = entry.textBlock;
  if (block.height != null) return;
  const frame = textFrameBounds(block);
  const available = owner.height - pageMargins(owner).bottom - frame.y;
  block.height = round(Math.max(Math.max(4, block.leading), Math.min(2880, available)));
}

function beginStory(report: StoryReport, block: TextBlock) {
  const text = storyText(report, block), styles = storyStyles(report, block), data = block.dataText;
  delete block.fitMinSize;
  delete block.fittedSize;
  delete block.dataText;
  const thread = block.thread = crypto.randomUUID();
  block.order = 0;
  report.stories[thread] = text;
  setStoryStyles(report, block, styles);
  if (data) storeParagraphData(report, block, data);
  return thread;
}

export function continueTextStory(report: StoryReport, entry: Paragraph, owner: ScenePage, destination: ScenePage): Paragraph {
  const block = entry.textBlock;
  constrainHeight(entry, owner);
  if (!block.thread) beginStory(report, block);
  const area = safeArea(destination);
  const width = Math.min(block.width, area.width);
  const baseline = round(area.y + block.baseline - textFrameBounds(block).y);
  const continuation = newItem('paragraph', 'Continuation', []);
  return {...continuation, textBlock: {...structuredClone(block), text: '', width, baseline,
    x: area.x, height: area.height, columns: fitTextColumns(block.columns, width), order: (block.order ?? 0) + 1, overflow: 0}};
}

export function lastTextFrame(report: StoryReport, entry: SceneLayer | undefined): entry is Paragraph {
  return linkableText(entry) && (!entry.textBlock.thread || storyFrames(report, entry.textBlock.thread).at(-1)?.entry === entry);
}

export function planTextLink(report: StoryReport, source: Frame, target: SceneLayer | undefined, targetPage: ScenePage) {
  if (source.entry === target || !lastTextFrame(report, source.entry) || !linkableText(target, true) || target.textBlock.thread)
    return {issue: 'Choose an unlocked, independent frame with plain text. Escape cancels.'};
  const origin = source.entry.textBlock, destination = target.textBlock;
  const old = storyText(report, origin), added = destination.text === 'New text' ? '' : destination.text;
  const combined = old && added ? old + '\n' + added : old || added;
  if (!supportedText(combined)) return {issue: 'The linked story would exceed the supported text length.'};
  const offset = old.length + (old && added ? 1 : 0);
  const formats = [...storyStyles(report, origin), ...(added ? storyStyles(report, destination).map(style =>
    ({...style, start: style.start + offset, end: style.end + offset})) : [])];
  return {apply() {
    constrainHeight(source.entry, source.owner);
    constrainHeight(target, targetPage);
    delete destination.fitMinSize;
    delete destination.fittedSize;
    const thread = origin.thread || beginStory(report, origin);
    report.stories[thread] = combined;
    setStoryStyles(report, origin, formats);
    destination.thread = thread;
    destination.order = (origin.order ?? 0) + 1;
  }};
}

export function planStorySplit(report: StoryReport, entry: Paragraph) {
  const block = entry.textBlock, thread = block.thread;
  if (!thread) return null;
  const frames = storyFrames(report, thread);
  const index = frames.findIndex(frame => frame.entry === entry);
  const span = storySpan(entry);
  if (!span || index < 0 || index + 1 >= frames.length) return null;
  const text = storyText(report, block), styles = storyStyles(report, block), data = paragraphData(report, block);
  const boundary = data ? sourceOffsetAtBreak(data, report.tables, span.end) : span.end;
  function part(frames: Frame[], thread: string, start: number, end: number): StoryPart {
    const value = text.slice(start, end), runs = sliceStyles(styles, start, end);
    const binding = data && dataTokens(value).length
      ? {source: value, styles: runs, fields: referencedDataFields({...data, source: value})} : null;
    return {frames, thread, text: value, styles: runs, data: binding};
  }
  const parts = [part(frames.slice(0, index + 1), thread, 0, boundary),
    part(frames.slice(index + 1), crypto.randomUUID(), boundary, text.length)];
  return {apply() {
    const independent: Frame[] = [];
    delete report.stories[thread];
    delete report.storyStyles[thread];
    storeParagraphData(report, block, null);
    for (const part of parts) {
      const first = part.frames[0];
      if (part.frames.length === 1) {
        delete first.entry.textBlock.thread;
        first.entry.textBlock.order = 0;
        first.entry.textBlock.text = part.text;
        independent.push(first);
      } else {
        report.stories[part.thread] = part.text;
        part.frames.forEach(({entry}, order) => {
          entry.textBlock.thread = part.thread;
          entry.textBlock.order = order;
        });
      }
      storeParagraphData(report, first.entry.textBlock, part.data);
      setStoryStyles(report, first.entry.textBlock, part.styles);
    }
    return independent;
  }};
}
