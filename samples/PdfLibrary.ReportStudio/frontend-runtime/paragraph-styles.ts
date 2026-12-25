import {validPageId} from './navigation.js';
import type {TextAlignment} from './scene-model.js';

export type ParagraphAppearance = {
  font: number; size: number; leading: number; color: number;
  alignment?: TextAlignment; spaceAfter?: number; characterWidth?: number;
  firstLineIndent?: number; hangingIndent?: number;
};
export type ParagraphStyle = ParagraphAppearance & {id: string; name: string};
type EditableAppearance = Omit<ParagraphAppearance, 'color'> & {color?: number};
type ParagraphBlock = EditableAppearance & {paragraphStyleId?: string; styleOverrides?: Partial<ParagraphAppearance>};
type ParagraphEntry = {textBlock?: ParagraphBlock; children?: ParagraphEntry[]};

export const paragraphProperties = ['font', 'size', 'leading', 'spaceAfter', 'characterWidth', 'firstLineIndent', 'hangingIndent', 'alignment', 'color'] as const satisfies readonly (keyof ParagraphAppearance)[];
export const paragraphAlignments = [['left', 'Left'], ['center', 'Center'], ['right', 'Right'], ['justify', 'Justify']] as const;
export const maxParagraphStyles = 48;
export const maxParagraphSpacing = 288;
export const maxParagraphIndent = 288;
export const minCharacterWidth = 50;
export const maxCharacterWidth = 200;

export function defaultParagraphStyles(): ParagraphStyle[] {
  return [
    {id: '8ec39289-f932-4245-811f-02ca83d7c711', name: 'Body', font: 0, size: 11, leading: 15, alignment: 'left', color: 0x192940},
    {id: '8ec39289-f932-4245-811f-02ca83d7c712', name: 'Heading', font: 1, size: 28, leading: 34, alignment: 'left', color: 0x192940},
    {id: '8ec39289-f932-4245-811f-02ca83d7c713', name: 'Caption', font: 0, size: 9, leading: 12, alignment: 'left', color: 0x4c596c}
  ];
}

export function* paragraphBlocks(items: readonly ParagraphEntry[]): Generator<ParagraphEntry & {textBlock: ParagraphBlock}> {
  for (const entry of items) {
    if (entry.textBlock) yield entry as ParagraphEntry & {textBlock: ParagraphBlock};
    if (entry.children?.length) yield* paragraphBlocks(entry.children);
  }
}

const appearanceDefaults = {alignment: 'left', color: 0, spaceAfter: 0, firstLineIndent: 0, hangingIndent: 0, characterWidth: 100} as const;

export function paragraphProperty<K extends keyof ParagraphAppearance>(model: EditableAppearance, property: K): Required<ParagraphAppearance>[K] {
  const defaults: Partial<ParagraphAppearance> = appearanceDefaults;
  return (model[property] ?? defaults[property]) as Required<ParagraphAppearance>[K];
}

export function paragraphAppearance(block: EditableAppearance): Required<ParagraphAppearance> {
  return Object.fromEntries(paragraphProperties.map(property => [property, paragraphProperty(block, property)])) as Required<ParagraphAppearance>;
}

export function synchronizeParagraph(block: ParagraphBlock, style: ParagraphStyle) {
  let changed = false;
  function synchronize<K extends keyof ParagraphAppearance>(property: K) {
    const value = block.styleOverrides?.[property] ?? paragraphProperty(style, property);
    if (paragraphProperty(block, property) === value) return;
    block[property] = value;
    changed = true;
  }
  for (const property of paragraphProperties) synchronize(property);
  return changed;
}

export function assignParagraphStyle(block: ParagraphBlock, style?: ParagraphStyle | null) {
  delete block.styleOverrides;
  if (style) {
    block.paragraphStyleId = style.id;
    return synchronizeParagraph(block, style);
  }
  delete block.paragraphStyleId;
  return false;
}

export function uniqueStyleName(styles: readonly {name: string}[], preferred: string) {
  const names = new Set(styles.map(style => style.name.toLowerCase()));
  let candidate = preferred, number = 2;
  while (names.has(candidate.toLowerCase())) {
    const suffix = ' ' + number++;
    candidate = preferred.slice(0, 60 - suffix.length) + suffix;
  }
  return candidate;
}

export function importParagraphStyles(styles: readonly ParagraphStyle[], source: readonly ParagraphStyle[], fonts: ReadonlyMap<number, number>) {
  const result = [...styles], ids = new Map<string, string>();
  for (const style of source) {
    const incoming = {...style, font: fonts.get(style.font) ?? style.font};
    const matching = result.find(candidate => candidate.id === incoming.id
      && paragraphProperties.every(property => paragraphProperty(candidate, property) === paragraphProperty(incoming, property)));
    if (matching) {
      ids.set(style.id, matching.id);
      continue;
    }
    if (result.length >= maxParagraphStyles)
      throw Error('The project has reached its 48 paragraph style limit.');
    incoming.name = uniqueStyleName(result, incoming.name);
    if (result.some(candidate => candidate.id === incoming.id)) incoming.id = crypto.randomUUID();
    ids.set(style.id, incoming.id);
    result.push(incoming);
  }
  return {styles: result, ids};
}

export function validParagraphSpacing(value: unknown) {
  return typeof value === 'number' && Number.isFinite(value) && value >= 0 && value <= maxParagraphSpacing;
}

export function validParagraphIndent(value: unknown) {
  return typeof value === 'number' && Number.isFinite(value) && value >= 0 && value <= maxParagraphIndent;
}

export function validCharacterWidth(value: unknown) {
  return typeof value === 'number' && Number.isFinite(value) && value >= minCharacterWidth && value <= maxCharacterWidth;
}

export function validParagraphProperties(values: unknown, count: number, partial = false) {
  if (!values || typeof values !== 'object') return false;
  const properties = values as Record<string, unknown>;
  const within = (value: unknown, min: number, max: number) =>
    typeof value === 'number' && Number.isFinite(value) && value >= min && value <= max;
  const checks: Record<string, (value: unknown) => boolean> = {
    font: value => within(value, 0, count - 1) && Number.isInteger(value),
    size: value => within(value, 1, 500),
    leading: value => within(value, 1, 600),
    spaceAfter: validParagraphSpacing,
    characterWidth: validCharacterWidth,
    firstLineIndent: validParagraphIndent,
    hangingIndent: validParagraphIndent,
    alignment: value => paragraphAlignments.some(([id]) => id === value),
    color: value => within(value, 0, 0xffffff) && Number.isInteger(value)
  };
  const defaults: Readonly<Record<string, unknown>> = appearanceDefaults;
  return (partial ? Object.keys(properties) : paragraphProperties).every(property => {
    const value = properties[property];
    const useDefault = !partial && value === undefined && property !== 'alignment' && Object.hasOwn(defaults, property);
    return Object.hasOwn(checks, property) && checks[property](useDefault ? defaults[property] : value);
  });
}

export function validParagraphStyles(styles: unknown, count: number): styles is ParagraphStyle[] {
  const names = new Set<string>(), ids = new Set<string>();
  return Array.isArray(styles) && styles.length <= maxParagraphStyles && styles.every(style => {
    if (!style || !validPageId(style.id) || typeof style.name !== 'string' || !style.name.trim() || style.name.length > 60
        || ids.has(style.id) || names.has(style.name.toLowerCase()) || !validParagraphProperties(style, count))
      return false;
    ids.add(style.id);
    names.add(style.name.toLowerCase());
    return true;
  });
}
