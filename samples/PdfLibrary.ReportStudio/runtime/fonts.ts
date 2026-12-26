import {validPageId} from './navigation.js';
import type {SceneLayer} from './scene-model.js';

export type FontAsset = {id: string; name: string; data: string};
type FontMetrics = {ascent: number; descent: number; advances: number[]; extended: Readonly<Partial<Record<number, number>>>};
type Font = {name: string; family: string; metrics?: FontMetrics};

const builtIn: Font[] = [
  {name: 'Lato Regular', family: 'ReportSans'},
  {name: 'Lato Bold', family: 'ReportBold'},
  {name: 'Spectral', family: 'ReportSerif'},
  {name: 'IBM Plex Mono', family: 'ReportMono'}
];
let active: (Font | undefined)[] = builtIn;
const embedded = new Map<string, FontAsset & Font>();
const pending = new Map<string, {data: string; ready: Promise<void>}>();
let sequence = 0;

export async function readImportedFont(file: File, importedCount: number): Promise<FontAsset> {
  if (file.size > 2_000_000 || importedCount >= 6)
    throw Error('Use a TrueType font under 2 MB. A project supports up to six imported fonts.');
  const data = await new Promise<string>((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(',')[1]);
    reader.onerror = () => reject(reader.error);
    reader.readAsDataURL(file);
  });
  return {id: crypto.randomUUID(), name: file.name.replace(/\.ttf$/i, '').slice(0, 100).trim(), data};
}

export async function loadFontMetrics() {
  const response = await fetch('/api/font-metrics');
  if (!response.ok) throw Error('The studio could not load native font metrics.');
  const metrics: unknown = await response.json();
  if (!Array.isArray(metrics) || metrics.length !== builtIn.length || !metrics.every(validMetrics))
    throw Error('The studio received incomplete font metrics.');
  metrics.forEach((font, index) => { builtIn[index].metrics = font; });
}

function validMetrics(value: unknown): value is FontMetrics {
  if (!value || typeof value !== 'object') return false;
  const {ascent, descent, advances, extended} = value as Partial<Record<keyof FontMetrics, unknown>>;
  return Number.isFinite(ascent) && Number.isFinite(descent)
    && Array.isArray(advances) && advances.length === 95 && advances.every(Number.isFinite)
    && !!extended && typeof extended === 'object' && !Array.isArray(extended)
    && Object.values(extended).every(Number.isFinite);
}

function isFontAsset(value: unknown): value is FontAsset {
  if (!value || typeof value !== 'object') return false;
  const {id, name, data} = value as Partial<Record<keyof FontAsset, unknown>>;
  return validPageId(id) && typeof name === 'string' && name.trim().length >= 1 && name.length <= 100
    && typeof data === 'string' && data.length <= 2_700_000;
}

export function validAssets(fonts: unknown): fonts is FontAsset[] {
  return Array.isArray(fonts) && fonts.length <= 6 && fonts.every(isFontAsset)
    && fonts.reduce((sum, font) => sum + font.data.length, 0) <= 8_000_000
    && new Set(fonts.map(font => font.id)).size === fonts.length;
}

export async function prepareFonts(fonts: FontAsset[] = []) {
  if (!validAssets(fonts)) throw Error('This project contains invalid fonts or exceeds the font budget.');
  for (const font of fonts) {
    const previous = embedded.get(font.id);
    const loading = pending.get(font.id);
    const existing = previous ?? loading;
    if (existing && existing.data !== font.data) throw Error('Two different font files share an identifier.');
    if (previous) continue;
    if (loading) {
      await loading.ready;
      continue;
    }

    const ready = installFont(font).finally(() => pending.delete(font.id));
    pending.set(font.id, {data: font.data, ready});
    await ready;
  }
}

async function installFont(font: FontAsset) {
  const response = await fetch('/api/fonts/inspect', {
    method: 'POST', headers: {'Content-Type': 'application/json'}, body: JSON.stringify(font)
  });
  const result: unknown = await response.json();
  if (!response.ok) {
    const message = result && typeof result === 'object' && 'error' in result ? result.error : undefined;
    throw Error(typeof message === 'string' && message ? message : 'The font could not be opened.');
  }
  if (!validMetrics(result)) throw Error('The font returned incomplete metrics.');
  const family = 'FolioCustom' + ++sequence;
  const face = new FontFace(family, 'url(data:font/ttf;base64,' + font.data + ')');
  document.fonts.add(await face.load());
  embedded.set(font.id, {...font, family, metrics: result});
}

export function activateFonts(fonts: FontAsset[] = []) {
  active = [...builtIn, ...fonts.map(font => embedded.get(font.id))];
}

export function fontFamily(index: number) {
  return active[index]?.family || builtIn[0].family;
}

export function nativeMetrics(index: number): FontMetrics {
  const metrics = active[index]?.metrics ?? builtIn[0].metrics;
  if (!metrics) throw Error('Native font metrics have not been loaded.');
  return metrics;
}

export function fontChoices(): [string, string][] {
  return active.flatMap((font, index) => font ? [[String(index), font.name]] : []);
}

export function glyphAdvance(font: number, glyph: string) {
  const code = glyph.charCodeAt(0);
  const metrics = nativeMetrics(font);
  return code >= 32 && code <= 126 ? metrics.advances[code - 32] : metrics.extended[code];
}

export function fontForGlyph(preferred: number, glyph: string) {
  if (glyphAdvance(preferred, glyph) != null) return preferred;
  const index = active.findIndex((_, candidate) => glyphAdvance(candidate, glyph) != null);
  return index === -1 ? null : index;
}

export function fontForText(preferred: number, value: string) {
  const glyphs = [...value];
  const covers = (index: number) => glyphs.every(glyph => glyphAdvance(index, glyph) != null);
  if (covers(preferred)) return preferred;
  const index = active.findIndex((_, candidate) => covers(candidate));
  return index === -1 ? null : index;
}

export const builtInCount = builtIn.length;

export function fontIndices(item: SceneLayer): number[] {
  const indices = item.commands.filter(command => command.op === 'text').map(command => command.values[0]);
  if (item.contents) indices.push(item.contents.font);
  const block = item.textBlock;
  if (block) {
    indices.push(block.font);
    if (block.styleOverrides?.font != null) indices.push(block.styleOverrides.font);
    for (const range of [...(block.styles ?? []), ...(block.dataText?.styles ?? [])])
      if (range.font != null) indices.push(range.font);
  }
  return indices.concat((item.children ?? []).flatMap(fontIndices));
}

export function remapFonts(item: SceneLayer, mapping: ReadonlyMap<number, number>) {
  const remap = (font: number) => mapping.get(font) ?? font;
  for (const command of item.commands)
    if (command.op === 'text') command.values[0] = remap(command.values[0]);
  if (item.contents) item.contents.font = remap(item.contents.font);
  const block = item.textBlock;
  if (block) {
    block.font = remap(block.font);
    if (block.styleOverrides?.font != null) block.styleOverrides.font = remap(block.styleOverrides.font);
    for (const range of [...(block.styles ?? []), ...(block.dataText?.styles ?? [])])
      if (range.font != null) range.font = remap(range.font);
  }
  for (const child of item.children ?? []) remapFonts(child, mapping);
}

export function addCopiedFont(fonts: FontAsset[], font: FontAsset) {
  const index = fonts.findIndex(candidate => candidate.id === font.id);
  if (index === -1) return fonts.push(font) - 1;
  if (fonts[index].data === font.data) return index;

  // A font ID also identifies the decoded asset in the browser font cache.
  const sameFile = fonts.findIndex(candidate => candidate.data === font.data);
  return sameFile === -1 ? fonts.push({...font, id: crypto.randomUUID()}) - 1 : sameFile;
}
