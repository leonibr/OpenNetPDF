import {setCanvasParagraphText} from './canvas-text-edit.js';
import {dataFieldFromDraft, dataTokens, expandDataSelection, maxDataFields, type DataField} from './data-text.js';
import {builtInCount} from './fonts.js';
import {layerHidden} from './layer-visibility.js';
import {planDetachDataFields, planParagraphFormat, setParagraphProperty, type ParagraphCommand} from './paragraph-inspector.js';
import {validCharacterWidth, validParagraphIndent} from './paragraph-styles.js';
import type {EditableProject} from './project-state.js';
import type {SceneLayer, ScenePage, TextBlock, TextOffsets} from './scene-model.js';
import {constrainHeight, paragraphData, storeParagraphData, storyStyles, storyText, supportedText} from './story-editing.js';
import type {Table} from './table-model.js';
import {heightToFitParagraph, textFrameBounds} from './text-layout.js';
import {transformBounds} from './transform-handles.js';

type Paragraph = SceneLayer & {textBlock: TextBlock};
export type DataFieldConnection = {
  tables: Record<string, Table>;
  field?: DataField;
  repeatTable?: string;
  previewRow: number;
  apply: (binding: unknown) => void;
};
export type ParagraphMeasure = 'characterWidth' | 'firstLineIndent' | 'hangingIndent';
export type ParagraphToggle = 'fixedLeading' | 'glyphFallback';
type Location = {
  report: EditableProject;
  owner: ScenePage;
  selection: readonly SceneLayer[];
  revision: number;
  blocked: boolean;
  inDefinition: boolean;
};
type Options = {
  current: () => Location | null;
  layer: (id: string) => SceneLayer | undefined;
  screen: (id: string) => {root: DOMMatrixReadOnly; layer: DOMMatrixReadOnly} | null;
  layerHeight: (entry: SceneLayer) => number;
  refresh: (entry: SceneLayer) => void;
  change: (apply: () => void, message: string) => void;
  recordRow: (owner: ScenePage) => number;
  openField: (connection: DataFieldConnection) => void;
  openTable: (id: string) => void;
  openPageEditor: (entry: SceneLayer) => void;
  showStyles: (id?: string) => void;
  saveStyle: (entry: SceneLayer) => void;
  flow: (entry: SceneLayer, action: 'previous' | 'next' | 'split' | 'link') => void;
  focusCanvas: () => void;
  feedback: (message: string) => void;
};

const changedFrame = 'The selected frame changed. Reopen the data field.';
const round = (value: number) => Number(value.toFixed(6));

function isParagraph(entry: SceneLayer): entry is Paragraph {
  return Boolean(entry.textBlock);
}

export function canGrowParagraph(report: EditableProject, entry: SceneLayer) {
  const block = entry.textBlock;
  return !entry.locked && !entry.captionAnchor && block && !block.thread && (block.overflow ?? 0) > 0
    && block.height != null && Number.isFinite(block.height) && block.height < 2880 && !layerHidden(entry, report.tables);
}

export function updateParagraphProperty<K extends keyof TextBlock>(report: EditableProject, entry: SceneLayer, key: K,
  value: TextBlock[K], refresh: (entry: SceneLayer) => void) {
  const block = entry.textBlock;
  if (!block) return;
  setParagraphProperty(block, report.paragraphStyles.find(style => style.id === block.paragraphStyleId), key, value);
  refresh(entry);
}

function growthLimit(block: TextBlock & {height: number}, owner: ScenePage, matrix: DOMMatrixReadOnly) {
  const box = textFrameBounds(block);
  const bounds = transformBounds(box, matrix);
  const limits = [];
  for (const [start, size, extent, direction] of [[bounds.x, bounds.width, owner.width, matrix.c],
    [bounds.y, bounds.height, owner.height, matrix.d]]) {
    const end = start + size;
    if (start < -.000001 || end > extent + .000001) return 0;
    if (direction > .000001) limits.push((extent - end) / direction);
    if (direction < -.000001) limits.push(-start / direction);
  }
  return Math.min(2880, box.height + Math.min(...limits));
}

const measures = {
  characterWidth: {valid: validCharacterWidth, message: 'Character width updated'},
  firstLineIndent: {valid: validParagraphIndent, message: 'First-line indent updated'},
  hangingIndent: {valid: validParagraphIndent, message: 'Hanging indent updated'}
};

export function paragraphEditorCommands(options: Options) {
  function target(id: string, sole = false) {
    const location = options.current();
    if (!location || location.blocked || (sole && location.selection.length !== 1)) return null;
    const entry = location.selection.find(candidate => candidate.id === id && !candidate.locked);
    return entry && isParagraph(entry) ? {location, entry} : null;
  }

  function openField(location: Location, entry: Paragraph, selection: TextOffsets | null, field?: DataField) {
    const {report, owner, revision} = location;
    const repeatTable = entry.textBlock.thread ? undefined : owner.repeatFor?.tableId;
    options.openField({
      tables: report.tables, field, repeatTable, previewRow: options.recordRow(owner),
      apply(binding) {
        const latest = options.current();
        if (!latest || latest.report !== report || latest.owner !== owner || latest.revision !== revision || options.layer(entry.id) !== entry)
          throw Error(changedFrame);
        const {textBlock: block} = entry;
        const data = paragraphData(report, block) ?? {source: storyText(report, block), styles: storyStyles(report, block), fields: []};
        const reserved = new Set([...data.fields.map(part => part.id), ...dataTokens(data.source).map(token => Number(token[1]))]);
        let id = field?.id ?? 1;
        if (!field) while (reserved.has(id)) id++;

        const value = dataFieldFromDraft(binding, id, builtInCount + report.fonts.length);
        if (!value) throw Error('Choose a valid data field.');
        if (value.kind === 'record' && (block.thread || owner.repeatFor?.tableId !== value.tableId))
          throw Error('Use the current record on a repeating page’s dataset.');
        if (field) {
          options.change(() => {
            storeParagraphData(report, block, {...data, fields: data.fields.map(previous => previous.id === id ? value : previous)});
            options.refresh(entry);
          }, 'Data field updated');
          return;
        }
        if (!selection || data.fields.length >= maxDataFields) throw Error('This paragraph cannot accept another data field.');
        const {start, end} = expandDataSelection(data, selection.start, selection.end);
        const text = data.source.slice(0, start) + '{{' + id + '}}' + data.source.slice(end);
        if (!supportedText(text)) throw Error('The data field would exceed the supported text length.');
        options.change(() => {
          storeParagraphData(report, block, {...data, fields: [...data.fields, value]});
          setCanvasParagraphText(report, entry, text, () => options.refresh(entry), {start, end});
        }, 'Data field inserted');
      }
    });
  }

  function edit(id: string, command: ParagraphCommand) {
    const selection = target(id, true);
    if (!selection) return;
    const {entry, location} = selection, {report, owner, inDefinition} = location;
    const block = entry.textBlock;
    switch (command.type) {
      case 'text': {
        if (block.binding) return;
        const value = command.value.normalize('NFC');
        if (!supportedText(value)) {
          options.feedback('Use up to 16,000 characters of report text.');
          return;
        }
        options.change(() => setCanvasParagraphText(report, entry, value, () => options.refresh(entry)), 'Paragraph updated');
        return;
      }
      case 'manage-styles':
        options.showStyles(block.paragraphStyleId);
        return;
      case 'save-style':
        options.saveStyle(entry);
        return;
      case 'edit-on-page':
        if (!block.binding) options.openPageEditor(entry);
        return;
      case 'insert-field':
        if (!block.binding && Object.keys(report.tables).length && (paragraphData(report, block)?.fields.length ?? 0) < maxDataFields)
          openField(location, entry, command.selection);
        return;
      case 'edit-field': {
        const field = paragraphData(report, block)?.fields.find(candidate => candidate.id === command.id);
        if (!block.binding && field) openField(location, entry, null, field);
        return;
      }
      case 'edit-table':
        if (!block.binding && paragraphData(report, block)?.fields.some(field => field.tableId === command.id)) options.openTable(command.id);
        return;
      case 'detach-fields': {
        const apply = planDetachDataFields(report, block);
        if (apply) options.change(apply, 'Data fields detached');
        return;
      }
      case 'previous':
      case 'next':
      case 'split':
      case 'link':
        if (!inDefinition && !entry.captionAnchor && !block.binding) options.flow(entry, command.type);
        return;
      default: {
        const plan = planParagraphFormat(report, entry, owner, command);
        if (plan) options.change(() => {
          if (plan.apply()) options.refresh(entry);
        }, plan.message);
      }
    }
  }

  function grow(id: string) {
    const selection = target(id);
    if (!selection) return;
    const {entry, location: {report, owner}} = selection;
    const {textBlock: block} = entry;
    if (!canGrowParagraph(report, entry) || block.height == null) return;
    const screen = options.screen(id);
    const limit = screen ? growthLimit({...block, height: block.height}, owner, screen.root.inverse().multiply(screen.layer)) : 0;
    const height = heightToFitParagraph(report, owner, entry, options.layerHeight(entry), limit);
    if (height == null) {
      options.feedback('The remaining text cannot fit by growing this frame inside the page.');
      return;
    }
    options.change(() => updateParagraphProperty(report, entry, 'height', height, options.refresh), 'Text frame grown to fit');
    options.focusCanvas();
  }

  function fit(id: string, minimum: number | null) {
    const selection = target(id);
    if (!selection) return;
    const {entry, location} = selection, block = entry.textBlock;
    if (block.thread || (minimum !== null && (!Number.isFinite(minimum) || minimum < 1 || minimum > block.size))) return;
    options.change(() => {
      if (minimum === null) delete block.fitMinSize;
      else {
        constrainHeight(entry, location.owner);
        block.fitMinSize = round(minimum);
      }
      options.refresh(entry);
    }, minimum === null ? 'Text fitting disabled' : 'Text fitting updated');
  }

  function protect(id: string, enabled: boolean) {
    const entry = target(id)?.entry;
    if (!entry || !(entry.textBlock.columns || entry.textBlock.thread) || typeof enabled !== 'boolean') return;
    options.change(() => {
      if (enabled) entry.textBlock.keepParagraphLines = true;
      else delete entry.textBlock.keepParagraphLines;
      options.refresh(entry);
    }, 'Paragraph break setting updated');
  }

  function measure(id: string, property: ParagraphMeasure, value: number) {
    const selection = target(id);
    if (!selection || !Object.hasOwn(measures, property) || !measures[property].valid(value)) return;
    options.change(() => updateParagraphProperty(selection.location.report, selection.entry, property, round(value), options.refresh),
      measures[property].message);
  }

  function toggle(id: string, setting: ParagraphToggle, enabled: boolean) {
    const entry = target(id)?.entry;
    if (!entry || (setting !== 'fixedLeading' && setting !== 'glyphFallback') || typeof enabled !== 'boolean') return;
    options.change(() => {
      if (enabled) entry.textBlock[setting] = true;
      else delete entry.textBlock[setting];
      options.refresh(entry);
    }, setting === 'fixedLeading' ? 'Line spacing updated' : 'Font fallback updated');
  }

  return {edit, grow, fit, protect, measure, toggle};
}
