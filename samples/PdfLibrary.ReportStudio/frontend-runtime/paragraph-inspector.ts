import {maxDataFields, readDataField, resolveDataText} from './data-text.js';
import {fontChoices} from './fonts.js';
import {assignParagraphStyle, maxParagraphSpacing, maxParagraphStyles, paragraphAlignments, paragraphProperties, paragraphProperty} from './paragraph-styles.js';
import type {ParagraphStyle} from './paragraph-styles.js';
import type {EditableProject} from './project-state.js';
import {validPaintColor} from './paint-colors.js';
import type {SceneLayer, ScenePage, TextBlock, TextOffsets} from './scene-model.js';
import {constrainHeight, paragraphData, setStoryStyles, storeParagraphData, storyText} from './story-editing.js';
import {fitTextColumns, minimumTextWidth, storyFrames} from './text-layout.js';

type Paragraph = SceneLayer & {textBlock: TextBlock};
export const paragraphNumbers = [
  {key: 'size', label: 'Size (pt)'},
  {key: 'leading', label: 'Leading (pt)'},
  {key: 'spaceAfter', label: 'Space after paragraph (pt)'},
  {key: 'width', label: 'Wrap width (pt)'},
  {key: 'height', label: 'Frame height (pt)'}
] as const;
export type ParagraphNumber = typeof paragraphNumbers[number]['key'] | 'gutter';
type ParagraphFormat =
  | {type: 'font' | 'columns'; value: number}
  | {type: 'number'; key: ParagraphNumber; value: number}
  | {type: 'alignment' | 'fill' | 'style'; value: string}
  | {type: 'balance'; enabled: boolean}
  | {type: 'reset-style'};
export type ParagraphCommand = ParagraphFormat
  | {type: 'text'; value: string}
  | {type: 'manage-styles' | 'save-style' | 'edit-on-page' | 'detach-fields' | 'previous' | 'next' | 'split' | 'link'}
  | {type: 'insert-field'; selection: TextOffsets}
  | {type: 'edit-field'; id: number}
  | {type: 'edit-table'; id: string};

export function paragraphInspectorState(report: EditableProject, entry: Paragraph, definition: boolean, linking: boolean) {
  const block = entry.textBlock;
  const style = report.paragraphStyles.find(style => style.id === block.paragraphStyleId);
  const data = !block.binding ? paragraphData(report, block) : null;
  const frames = definition || entry.captionAnchor || block.binding ? null : storyFrames(report, block.thread);
  const order = frames?.findIndex(frame => frame.entry === entry) ?? -1;
  const continued = !!frames && order >= 0 && order < frames.length - 1;
  const flow = frames ? {previous: order > 0, continued, linkable: !block.thread || !continued, linking,
    summary: (block.overflow ? block.overflow + ' overset characters. ' : '')
      + (frames.length ? 'Linked frame ' + (order + 1) + ' of ' + frames.length + '.' : 'Independent text frame.'),
    overset: !!block.overflow} : null;
  return {
    id: entry.id, block, source: storyText(report, block), fonts: fontChoices(), styles: report.paragraphStyles,
    style: style?.id ?? '', canReset: !!style && !!Object.keys(block.styleOverrides ?? {}).length,
    canSaveStyle: report.paragraphStyles.length < maxParagraphStyles,
    fill: '#' + (block.color ?? 0).toString(16).padStart(6, '0'), caption: !!entry.captionAnchor,
    showInsertField: !block.binding && Object.keys(report.tables).length > 0,
    canInsertField: (data?.fields.length ?? 0) < maxDataFields,
    data: data ? {
      fields: data.fields.map(field => ({id: field.id,
        value: readDataField(field, report.tables[field.tableId]).text ?? 'Unavailable'})),
      tables: [...new Set(data.fields.map(field => field.tableId))].flatMap(id => {
        const table = report.tables[id];
        return table ? [{id, name: table.name}] : [];
      }),
      issue: resolveDataText(data, report.tables).issues[0]
    } : null,
    flow
  };
}

export type ParagraphInspectorState = ReturnType<typeof paragraphInspectorState>;

export function setParagraphProperty<K extends keyof TextBlock>(block: TextBlock, style: ParagraphStyle | undefined,
  key: K, value: TextBlock[K]) {
  block[key] = value;
  const appearance = paragraphProperties.find(property => property === key);
  if (!style || !appearance) return;
  if (value !== paragraphProperty(style, appearance)) Object.assign(block.styleOverrides ??= {}, {[appearance]: value});
  else if (block.styleOverrides) delete block.styleOverrides[appearance];
}

const round = (value: number) => Number(value.toFixed(6));
const clamp = (value: number, low: number, high: number) => round(Math.max(low, Math.min(value, high)));

type FormatPlan = {message: string; apply: () => boolean};

export function planParagraphFormat(report: EditableProject, entry: Paragraph, owner: ScenePage,
  edit: ParagraphFormat): FormatPlan | undefined {
  const block = entry.textBlock;
  const style = report.paragraphStyles.find(style => style.id === block.paragraphStyleId);
  const set = <K extends keyof TextBlock>(key: K, value: TextBlock[K]): FormatPlan => ({
    message: 'Paragraph updated', apply() { setParagraphProperty(block, style, key, value); return true; }
  });
  switch (edit.type) {
    case 'style': {
      const selection = report.paragraphStyles.find(style => style.id === edit.value);
      if (edit.value && !selection) return;
      return {message: edit.value ? 'Paragraph style applied' : 'Paragraph style detached',
        apply: () => assignParagraphStyle(block, selection)};
    }
    case 'reset-style':
      return style ? {message: 'Paragraph overrides reset', apply: () => assignParagraphStyle(block, style)} : undefined;
    case 'font':
      if (fontChoices().some(([id]) => Number(id) === edit.value)) return set('font', edit.value);
      return;
    case 'alignment': {
      const choice = paragraphAlignments.find(([key]) => key === edit.value);
      return choice ? set('alignment', choice[0]) : undefined;
    }
    case 'fill':
      return validPaintColor(edit.value) ? set('color', Number.parseInt(edit.value.slice(1), 16)) : undefined;
    case 'number': {
      const {key, value} = edit;
      if (!Number.isFinite(value)) return;
      switch (key) {
        case 'size': return set(key, clamp(value, 1, 500));
        case 'leading': return set(key, clamp(value, 1, 600));
        case 'spaceAfter': return set(key, clamp(value, 0, maxParagraphSpacing));
        case 'width': return entry.captionAnchor ? undefined : set(key, clamp(value, minimumTextWidth(block.columns), 2880));
        case 'height': return set(key, clamp(value, 4, 2880));
        case 'gutter':
          return block.columns ? set('columns', fitTextColumns({...block.columns, gutter: Math.max(0, value)}, block.width)) : undefined;
      }
      break;
    }
    case 'columns': {
      const count = edit.value;
      if (entry.captionAnchor || !Number.isInteger(count) || count < 1 || count > 4) return;
      return {message: 'Text columns updated', apply() {
        if (count === 1) delete block.columns;
        else {
          block.width = Math.max(block.width, minimumTextWidth({count, gutter: 0}));
          block.columns = fitTextColumns({count, gutter: block.columns?.gutter ?? 18, balance: block.columns?.balance ?? false}, block.width);
          constrainHeight(entry, owner);
        }
        return true;
      }};
    }
    case 'balance':
      return block.columns ? set('columns', {...block.columns, balance: edit.enabled}) : undefined;
  }
}

export function planDetachDataFields(report: EditableProject, block: TextBlock) {
  const data = paragraphData(report, block);
  if (!data || block.binding) return;
  const {text, styles} = resolveDataText(data, report.tables);
  return () => {
    storeParagraphData(report, block, null);
    if (block.thread) {
      report.stories[block.thread] = text;
      setStoryStyles(report, block, styles);
    }
  };
}
