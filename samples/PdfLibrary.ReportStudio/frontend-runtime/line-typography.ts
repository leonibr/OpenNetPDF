import {fontChoices, fontForText} from './fonts.js';
import {pageFieldKinds} from './masters.js';
import type {PhotoCommand} from './photo-model.js';
import {validText} from './report-text.js';
import type {PageField, SceneLayer} from './scene-model.js';
import {colorHex} from './scene.js';
import {measureRun} from './text-layout.js';
import {applyLineText, editableLine, lineReplacement} from './text-replacement.js';

export const pageFieldAlignments = [['left', 'Left'], ['center', 'Center'], ['right', 'Right']] as const;

export type LineTypographyEdit =
  | {type: 'text'; value: string}
  | {type: 'font' | 'size'; value: number}
  | {type: 'field'; value: PageField['kind']}
  | {type: 'alignment'; value: PageField['alignment']}
  | {type: 'affix'; key: 'prefix' | 'suffix'; value: string}
  | {type: 'convert'};
export type LineTypographyCommand = LineTypographyEdit | {type: 'edit-on-page'};

type Plan = {apply: () => void; message?: string} | {error: string} | undefined;

function textCommand(entry: SceneLayer) {
  if (entry.locked || entry.vector || entry.tableFrame || entry.textBlock || entry.leafSpecimen || entry.reserveStudy
      || entry.figure || entry.chart || entry.dispatchTotalSource || entry.specimenResults) return undefined;
  const commands = entry.commands.filter(command => command.op === 'text');
  return commands.length === 1 ? commands[0] : undefined;
}

function canUseParagraphStyles(entry: SceneLayer) {
  return entry.kind === 'text' && !entry.pageField
    && entry.commands.every(command => command.op === 'rgb' || command.op === 'text');
}

export function lineTypographyState(entry: SceneLayer) {
  const command = textCommand(entry);
  return command ? {id: entry.id, text: command.text ?? '', font: command.values[0], size: command.values[3],
    fonts: fontChoices(), pageField: entry.pageField, editable: editableLine(entry), canConvert: canUseParagraphStyles(entry)} : null;
}

export type LineTypographyState = NonNullable<ReturnType<typeof lineTypographyState>>;

const round = (value: number) => Number(value.toFixed(6));
const clamp = (value: number, low: number, high: number) => Math.min(high, Math.max(low, value));

function convertLine(entry: SceneLayer, command: PhotoCommand, drawingHeight: number, pageWidth: number) {
  const [font, x, y, size, extent] = command.values;
  const color = entry.commands.find(candidate => candidate.op === 'rgb');
  const block = {text: command.text ?? '', x, baseline: round(drawingHeight - y), size, font,
    width: round(clamp(Math.max(extent + 1, pageWidth - x - 24), 16, 2880)),
    leading: round(clamp(size * 1.2, 1, 600)), color: color ? Number.parseInt(colorHex(color.values).slice(1), 16) : 0};
  return {message: 'Text converted to a paragraph', apply() {
    entry.kind = 'paragraph';
    entry.textBlock = block;
  }};
}

export function planLineTypography(entry: SceneLayer, edit: LineTypographyEdit, drawingHeight: number, pageWidth: number): Plan {
  const command = textCommand(entry);
  if (!command) return;
  const field = entry.pageField;
  const [font, , , size] = command.values;
  const text = command.text ?? '';
  switch (edit.type) {
    case 'text': {
      if (field) return;
      const replacement = lineReplacement(command, edit.value);
      if (!replacement) return {error: 'Use a single line of characters covered by a report font.'};
      return {apply: () => applyLineText(entry, command, replacement)};
    }
    case 'font': {
      if (!fontChoices().some(([id]) => Number(id) === edit.value)) return;
      if (!field && fontForText(edit.value, text) !== edit.value)
        return {error: 'This font is missing characters in the selected text.'};
      const width = measureRun(edit.value, text, size);
      return {apply() { command.values[0] = edit.value; command.values[4] = width; }};
    }
    case 'size': {
      if (!Number.isFinite(edit.value)) return;
      const next = round(clamp(edit.value, 1, 500));
      const width = measureRun(font, text, next);
      return {apply() { command.values[3] = next; command.values[4] = width; }};
    }
    case 'field':
      if (field && pageFieldKinds.some(([kind]) => kind === edit.value))
        return {apply() { field.kind = edit.value; }};
      return;
    case 'alignment':
      if (field && pageFieldAlignments.some(([alignment]) => alignment === edit.value))
        return {apply() { field.alignment = edit.value; }};
      return;
    case 'affix': {
      if (!field) return;
      const value = edit.value.normalize('NFC');
      if (!validText(value, 80) || fontForText(0, value) == null)
        return {error: 'Use up to 80 characters covered by a report font.'};
      return {apply() { field[edit.key] = value; }};
    }
    case 'convert':
      if (canUseParagraphStyles(entry)) return convertLine(entry, command, drawingHeight, pageWidth);
      return;
  }
}
