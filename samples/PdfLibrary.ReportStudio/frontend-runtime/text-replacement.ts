import {dataTokens, resolveDataText, validDataText} from './data-text.js';
import {builtInCount, fontForText} from './fonts.js';
import {replaceText, type SearchDocument, type SearchMatch} from './find-text.js';
import type {PhotoCommand} from './photo-model.js';
import type {EditableProject} from './project-state.js';
import {validText} from './report-text.js';
import type {SceneLayer, ScenePage, TextOffsets, TextStyle} from './scene-model.js';
import {paragraphData, setStoryStyles, storeParagraphData, storyStyles, storyText, supportedText} from './story-editing.js';
import {measureRun} from './text-layout.js';
import {replaceStyledRanges} from './text-styles.js';

export type LineReplacement = {text: string; font: number; width: number};
type RenderTarget = {entry: SceneLayer; owner: ScenePage};
type TextPlan = () => RenderTarget | undefined;

export function editableLine(entry: SceneLayer | undefined) {
  return !!entry && !entry.locked && !entry.hidden && !entry.pageField && !entry.dispatchTotalSource
    && (entry.kind === 'text' || entry.kind === 'watermark')
    && entry.commands.filter(command => command.op === 'text').length === 1;
}

export function lineReplacement(command: PhotoCommand, value: string): LineReplacement | null {
  const text = value.normalize('NFC');
  const font = fontForText(command.values[0], text);
  if (!validText(text, 2000) || font == null) return null;
  return {text, font, width: measureRun(font, text, command.values[3])};
}

export function applyLineText(entry: SceneLayer, command: PhotoCommand, replacement: LineReplacement) {
  command.text = replacement.text;
  command.values[0] = replacement.font;
  command.values[4] = replacement.width;
  entry.name = replacement.text || 'Text';
}

function distinctEdits(edits: TextOffsets[], length: number) {
  const sorted = edits.sort((a, b) => a.start - b.start || a.end - b.end);
  const unique: TextOffsets[] = [];
  for (const edit of sorted) {
    const previous = unique.at(-1);
    if (edit.start === previous?.start && edit.end === previous.end) continue;
    if (edit.start < (previous?.end ?? 0) || edit.start >= edit.end || edit.end > length)
      throw Error('The search results changed. Run Find again before replacing text.');
    unique.push(edit);
  }
  return unique;
}

function normalizedStyles(before: string, after: string, ranges: TextStyle[]) {
  if (before === after || !ranges.length) return ranges;
  const positions = [...new Set(ranges.flatMap(range => [range.start, range.end]))].sort((a, b) => a - b);
  const offsets = new Map<number, number>();
  let next = 0, normalizedIndex = 0;
  for (const {segment, index} of new Intl.Segmenter('und', {granularity: 'grapheme'}).segment(before)) {
    const normalized = segment.normalize('NFC');
    const end = index + segment.length;
    while (next < positions.length && positions[next] <= end) {
      const position = positions[next++];
      // If replacement combines with an adjoining accent, keep offsets in the stored NFC text.
      const local = position - index;
      const prefix = normalized === segment ? local : segment.slice(0, local).normalize('NFC').length;
      offsets.set(position, normalizedIndex + Math.min(normalized.length, prefix));
    }
    normalizedIndex += normalized.length;
    if (next === positions.length) break;
  }
  return ranges.flatMap(range => {
    const start = offsets.get(range.start), end = offsets.get(range.end);
    return start !== undefined && end !== undefined && end > start ? [{...range, start, end}] : [];
  });
}

function planDocument(report: EditableProject, document: SearchDocument, edits: TextOffsets[], replacement: string): TextPlan {
  const limit = document.kind === 'line' ? 2000 : 16000;
  const length = edits.reduce((size, {start, end}) => size + replacement.length - end + start, document.source.length);
  if (length > limit) throw Error('The replacement would exceed ' + limit.toLocaleString() + ' characters in a text frame.');
  const raw = replaceText(document.source, edits, replacement), value = raw.normalize('NFC');
  const {entry, owner} = document;

  if (document.kind === 'line') {
    const {command} = document;
    if (!entry.commands.includes(command) || command.text !== document.source)
      throw Error('The search results changed. Run Find again before replacing text.');
    const change = lineReplacement(command, value);
    if (!change) throw Error('The replacement contains characters unavailable in the line’s font.');
    return () => {
      const name = entry.name, caption = command.text;
      applyLineText(entry, command, change);
      if (name !== caption) entry.name = name;
      return undefined;
    };
  }

  const block = entry.textBlock;
  if (!block || storyText(report, block) !== document.source)
    throw Error('The search results changed. Run Find again before replacing text.');
  if (!supportedText(value)) throw Error('The replacement contains characters unavailable in the report fonts.');
  const styles = normalizedStyles(raw, value, replaceStyledRanges(storyStyles(report, block), edits, replacement.length));
  const data = paragraphData(report, block);
  if (data) {
    const tokens = (source: string) => dataTokens(source).map(token => token[0]).join(',');
    if (tokens(document.source) !== tokens(value)) throw Error('The replacement would change a linked data field.');
    const candidate = {...data, source: value, styles};
    if (!validDataText(candidate, builtInCount + report.fonts.length))
      throw Error('The replacement is invalid for a linked paragraph.');
    if (resolveDataText(candidate, report.tables).issues.some(issue => issue.includes('exceeds 16,000')))
      throw Error('The replacement would make a linked paragraph exceed 16,000 characters.');
    return () => {
      storeParagraphData(report, block, candidate);
      if (block.thread) {
        report.stories[block.thread] = value;
        setStoryStyles(report, block, styles);
      }
      return {entry, owner};
    };
  }

  return () => {
    setStoryStyles(report, block, styles);
    if (block.thread) {
      report.stories[block.thread] = value;
      return undefined;
    }
    if (entry.name === block.text.slice(0, 100)) entry.name = value.slice(0, 100) || 'Paragraph';
    block.text = value;
    return {entry, owner};
  };
}

export function planTextReplacement(report: EditableProject, matches: readonly SearchMatch[], replacement: string) {
  const value = replacement.normalize('NFC');
  const byDocument = new Map<SearchDocument, TextOffsets[]>();
  for (const {document, edit} of matches) {
    if (!edit || !document.editable || document.source.slice(edit.start, edit.end) === value) continue;
    const edits = byDocument.get(document) ?? [];
    edits.push(edit);
    byDocument.set(document, edits);
  }
  let count = 0;
  const plans: TextPlan[] = [];
  for (const [document, edits] of byDocument) {
    const unique = distinctEdits(edits, document.source.length);
    plans.push(planDocument(report, document, unique, value));
    count += unique.length;
  }
  return {count, apply() { return plans.map(apply => apply()).filter(target => target !== undefined); }};
}
