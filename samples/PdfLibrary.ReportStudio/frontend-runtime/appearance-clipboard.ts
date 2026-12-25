import {addCopiedFont, builtInCount, prepareFonts, type FontAsset} from './fonts.js';
import {paragraphAppearance, paragraphProperty, type ParagraphAppearance, type ParagraphStyle} from './paragraph-styles.js';
import {colorHex} from './paint-colors.js';
import type {SceneLayer, TextBlock} from './scene-model.js';
import {paintShape, shapeAppearance} from './shape-styles.js';
import {canShadow} from './shadows.js';
import type {ShapeAppearance, VectorShape} from './vector-model.js';

type CopiedParagraph = {kind: 'paragraph'; paint: ParagraphAppearance; fixedLeading: boolean; glyphFallback: boolean; fontAsset?: FontAsset};
type CopiedShape = {kind: 'closed path' | 'open path'; paint: ShapeAppearance};
export type CopiedAppearance = CopiedParagraph | CopiedShape;
export type AppearanceState = {canCopy: boolean; targets: number};
type AppearancePaste = {appearance: CopiedAppearance; fonts: FontAsset[]; font: number | undefined};

function isPaintableShape(entry: SceneLayer): entry is SceneLayer & {vector: VectorShape} {
  return !!entry.vector && canShadow(entry);
}

function appearanceKind(entry: SceneLayer): CopiedAppearance['kind'] | null {
  if (entry.textBlock) return 'paragraph';
  if (isPaintableShape(entry)) return entry.vector.closed ? 'closed path' : 'open path';
  return null;
}

function plainTextAppearance(entry: SceneLayer): ParagraphAppearance | null {
  if (entry.kind !== 'text' || entry.pageField || entry.dispatchTotalSource
    || !entry.commands.every(command => command.op === 'text' || command.op === 'rgb')) return null;
  const [text, ...others] = entry.commands.filter(command => command.op === 'text');
  if (!text || others.length) return null;
  const [font, , , size] = text.values;
  const fill = entry.commands.find(command => command.op === 'rgb');
  return {font, size, leading: Number(Math.max(1, Math.min(600, size * 1.2)).toFixed(6)),
    spaceAfter: 0, characterWidth: 100, firstLineIndent: 0, hangingIndent: 0, alignment: 'left',
    color: fill ? Number.parseInt(colorHex(fill.values).slice(1), 16) : 0};
}

export function copyAppearance(entry: SceneLayer, fonts: readonly FontAsset[]): CopiedAppearance | null {
  const block = entry.textBlock;
  const paint = block ? paragraphAppearance({...block, color: block.color ?? 0}) : plainTextAppearance(entry);
  if (paint) {
    return {kind: 'paragraph', paint, fixedLeading: block?.fixedLeading === true, glyphFallback: block?.glyphFallback === true,
      fontAsset: fonts[paint.font - builtInCount]};
  }
  if (isPaintableShape(entry)) {
    return {kind: entry.vector.closed ? 'closed path' : 'open path',
      paint: shapeAppearance(entry)};
  }
  return null;
}

export function appearanceTargets(entries: readonly SceneLayer[], clipboard: CopiedAppearance | null) {
  return clipboard ? entries.filter(entry => !entry.locked && appearanceKind(entry) === clipboard.kind) : [];
}

export function appearancePanel(entries: readonly SceneLayer[], clipboard: CopiedAppearance | null): AppearanceState | null {
  const canCopy = entries.length === 1 && Boolean(appearanceKind(entries[0]) || plainTextAppearance(entries[0]));
  return canCopy || entries.some(appearanceKind) ? {canCopy, targets: appearanceTargets(entries, clipboard).length} : null;
}

export async function prepareAppearancePaste(appearance: CopiedAppearance, destinationFonts: FontAsset[]): Promise<AppearancePaste> {
  if (appearance.kind !== 'paragraph') return {appearance, fonts: destinationFonts, font: undefined};
  const asset = appearance.fontAsset;
  if (!asset) return {appearance, fonts: destinationFonts, font: appearance.paint.font};
  const fonts = [...destinationFonts];
  const font = builtInCount + addCopiedFont(fonts, asset);
  if (fonts.length === destinationFonts.length) return {appearance, fonts: destinationFonts, font};
  await prepareFonts(fonts);
  return {appearance, fonts, font};
}

function paintParagraph(block: TextBlock, appearance: CopiedParagraph, font: number, style: ParagraphStyle | undefined) {
  const paint = {...appearance.paint, font};
  Object.assign(block, paint);
  for (const property of ['fixedLeading', 'glyphFallback'] as const) {
    if (appearance[property]) block[property] = true;
    else delete block[property];
  }
  if (style) {
    const keys = Object.keys(paint) as (keyof ParagraphAppearance)[];
    const overrides = keys.filter(key => paint[key] !== paragraphProperty(style, key));
    if (overrides.length) block.styleOverrides = Object.fromEntries(overrides.map(key => [key, paint[key]]));
    else delete block.styleOverrides;
  }
}

export function applyAppearancePaste(entry: SceneLayer, {appearance, font}: AppearancePaste,
  style: ParagraphStyle | undefined, height: () => number) {
  if (entry.locked || appearanceKind(entry) !== appearance.kind) return;
  if (appearance.kind === 'paragraph' && entry.textBlock && font !== undefined) {
    paintParagraph(entry.textBlock, appearance, font, style);
    return 'paragraph';
  }
  if (appearance.kind !== 'paragraph' && isPaintableShape(entry)) {
    paintShape(entry, appearance.paint, height());
    return 'shape';
  }
}
