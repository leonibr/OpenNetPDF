import type {SceneLayer, TextAlignment, TextBlock, TextStyle} from './scene-model.js';

type DrawingHeight = (entry: SceneLayer) => number;
type Line = {entry: SceneLayer; text: string; font: number; x: number; y: number; size: number; width: number; color: number};

import {fontForText, nativeMetrics} from './fonts.js';
import {itemMatrix} from './navigation.js';
import {validText} from './report-text.js';
import {colorHex} from './paint-colors.js';
import {measureRun, paragraphCommands} from './text-composition.js';

const points = (value: number) => Number(value.toFixed(6));

function simpleLine(entry: SceneLayer): Line | null {
  if (entry.kind !== 'text' || entry.hidden || entry.locked || entry.children || entry.textBlock
      || entry.pageField || entry.link || entry.reading || entry.visibilityRule || entry.textWrap || entry.shadow
      || entry.textSlotId || entry.dispatchTotalSource) return null;
  const [first, second] = entry.commands;
  const command = first?.op === 'rgb' && entry.commands.length === 2 ? second
    : entry.commands.length === 1 ? first : null;
  if (command?.op !== 'text' || !command.text || !validText(command.text, 2000) || command.text.trim() !== command.text) return null;
  const [font, x, y, size, extent] = command.values;
  if (!Number.isInteger(font) || font < 0 || ![x, y, size, extent].every(Number.isFinite) || size < 1 || size > 500) return null;
  if (fontForText(font, command.text) !== font) return null;
  const width = measureRun(font, command.text, size);
  if (extent > 0 && Math.abs(extent - width) > 1) return null;
  const color = first.op === 'rgb' ? Number.parseInt(colorHex(first.values).slice(1), 16) : 0;
  return {entry, text: command.text, font, x, y, size, width, color};
}

function linePosition(line: Line, inverse: DOMMatrix, drawingHeight: DrawingHeight) {
  const relative = inverse.multiply(itemMatrix(line.entry));
  const {a, b, c, d} = relative;
  if (Math.abs(a - 1) * line.width > 1 || [b, c, d - 1].some(value => Math.abs(value) > .0001))
    return null;
  const at = new DOMPoint(line.x, drawingHeight(line.entry) - line.y).matrixTransform(relative);
  return {...line, x: at.x, y: at.y};
}

function matchingAlignment(lines: Line[], tolerance: number) {
  const alignments: [TextAlignment, number][] = [['left', 0], ['center', .5], ['right', 1]];
  const best = alignments.map(([alignment, fraction]) => {
    const anchors = lines.map(line => line.x + line.width * fraction);
    const min = Math.min(...anchors), max = Math.max(...anchors);
    return {alignment, fraction, offset: (min + max) / 2, spread: max - min};
  }).sort((a, b) => a.spread - b.spread)[0];
  return best.spread <= tolerance ? best : null;
}

export function mergeTextLines(entries: SceneLayer[], drawingHeight: DrawingHeight) {
  if (entries.length < 2 || entries.length > 100) return null;
  const base = entries[0];
  const inverse = itemMatrix(base).inverse();
  if (![inverse.a, inverse.b, inverse.c, inverse.d].every(Number.isFinite)) return null;
  const lines: Line[] = [];
  for (const entry of entries) {
    const line = simpleLine(entry);
    const placed = line && linePosition(line, inverse, drawingHeight);
    if (!placed || !Number.isFinite(placed.x) || !Number.isFinite(placed.y)) return null;
    lines.push(placed);
  }
  lines.sort((a, b) => a.y - b.y);
  const [first] = lines;
  const text = lines.map(line => line.text).join('\n');
  if (!validText(text, 16000, true) || lines.some(line => line.size !== first.size)) return null;
  const leading = (lines[lines.length - 1].y - first.y) / (lines.length - 1);
  if (leading < Math.max(1, first.size * .55) || leading > Math.min(600, first.size * 2.5)
      || lines.some((line, index) => Math.abs(line.y - first.y - leading * index) > .5)) return null;
  const aligned = matchingAlignment(lines, Math.min(4, first.size * .08));
  if (!aligned) return null;
  const {font, color, size} = first;
  const width = Math.max(16, ...lines.map(line => line.width + Math.max(2, size * .1)));
  const descent = Math.max(...lines.map(line => -nativeMetrics(line.font).descent));
  const height = (nativeMetrics(font).ascent + descent) * size / 1000 + leading * (lines.length - .7);
  if (width > 2880 || height > 2880) return null;

  const styles: TextStyle[] = [];
  let start = 0;
  for (const line of lines) {
    const end = start + line.text.length;
    if (line.font !== font || line.color !== color)
      styles.push({start, end, font: line.font, color: line.color});
    start = end + 1;
  }
  const textBlock: TextBlock = {text, font, size, color, x: points(aligned.offset - width * aligned.fraction),
    baseline: points(first.y), width: points(width), height: points(Math.max(4, height)), leading: points(leading),
    alignment: aligned.alignment, fixedLeading: true};
  if (styles.length) textBlock.styles = styles;
  const name = first.text.slice(0, 80).replace(/[\ud800-\udbff]$/, '');
  const commands = paragraphCommands(textBlock, drawingHeight(base));
  return {...base, name, kind: 'paragraph', textBlock, commands};
}
