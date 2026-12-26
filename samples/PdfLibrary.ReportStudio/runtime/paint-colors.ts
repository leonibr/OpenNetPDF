import type {ColorOverrides, SceneLayer, ScenePage} from './scene-model.js';

export type ColorReport = {
  title: string;
  pages: ScenePage[];
  graphics: ScenePage[];
  masters: ScenePage[];
  colorOverrides?: ColorOverrides;
  templateColorInputs?: Readonly<Record<string, string>>;
};
export type ReportSwatch = {color: string; pages: Set<number>; count: number};

const hex = /^#[0-9a-f]{6}$/;

export function colorHex(rgb: number[]) {
  return '#' + rgb.map(value => Math.round(value * 255).toString(16).padStart(2, '0')).join('');
}

export function validPaintColor(value: unknown): value is string {
  return typeof value === 'string' && hex.test(value) && value.length === 7;
}

export function paintColor(overrides: ColorOverrides | undefined, color: string) {
  return overrides?.[color.toLowerCase()] ?? color;
}

export function validColorOverrides(value: unknown) {
  return value == null || (typeof value === 'object' && !Array.isArray(value)
    && Object.entries(value).every(([from, to]) => validPaintColor(from) && validPaintColor(to)));
}

export function normalizePaintColor(value: string) {
  const normalized = value.trim().toLowerCase();
  const color = normalized.startsWith('#') ? normalized : '#' + normalized;
  return hex.test(color) ? color : null;
}

export function sameColorOverrides(a: ColorOverrides = {}, b: ColorOverrides = {}) {
  return Object.keys(a).length === Object.keys(b).length && Object.entries(a).every(([key, value]) => b[key] === value);
}

export function reportColors(scene: ColorReport): ReportSwatch[] {
  const colors = new Map<string, ReportSwatch>();
  const uses = new WeakMap<SceneLayer, Set<string>>();
  const graphics = new Map(scene.graphics.map(graphic => [graphic.id, graphic]));
  const masters = new Map(scene.masters.map(master => [master.id, master]));

  function paints(item: SceneLayer) {
    const known = uses.get(item);
    if (known) return known;
    const entries = new Set<string>();
    const stack: {fill?: string; stroke?: string}[] = [];
    let fill: string | undefined, stroke: string | undefined;
    for (const command of item.commands) {
      const {op, values} = command;
      if (op === 'push') stack.push({fill, stroke});
      else if (op === 'pop') ({fill, stroke} = stack.pop() ?? {});
      else if (op === 'rgb') fill = colorHex(values);
      else if (op === 'stroke-rgb') stroke = colorHex(values);
      else if ((op === 'fill' || op === 'text') && fill) entries.add(fill);
      else if (op === 'stroke' && stroke) entries.add(stroke);
      else if (op === 'gradient-fill' || op === 'gradient-alpha-fill') {
        const stride = op === 'gradient-fill' ? 4 : 5;
        for (let index = 8; index < values.length; index += stride)
          entries.add(colorHex(values.slice(index + 1, index + 4)));
      }
    }
    if (item.shadow && item.shadow.opacity > 0) entries.add(item.shadow.color.toLowerCase());
    uses.set(item, entries);
    return entries;
  }

  function record(color: string, page: number) {
    const usage = colors.get(color) ?? {color, pages: new Set<number>(), count: 0};
    usage.pages.add(page);
    usage.count++;
    colors.set(color, usage);
  }

  function visit(items: SceneLayer[], page: number, seenGraphics: Set<string | undefined>) {
    for (const item of items) {
      if (item.hidden) continue;
      for (const color of paints(item)) record(color, page);
      if (item.children) visit(item.children, page, seenGraphics);
      const graphic = graphics.get(item.graphicId);
      if (graphic && !seenGraphics.has(graphic.id)) {
        const descendants = new Set(seenGraphics).add(graphic.id);
        visit(graphic.items, page, descendants);
      }
    }
  }

  scene.pages.forEach((page, index) => {
    if (page.backgroundColor) record(page.backgroundColor, index);
    visit(page.items, index, new Set());
    const master = masters.get(page.masterId);
    if (master) visit(master.items, index, new Set());
  });
  for (const color of new Set([...Object.keys(scene.colorOverrides ?? {}), ...Object.keys(scene.templateColorInputs ?? {})]))
    if (!colors.has(color)) colors.set(color, {color, pages: new Set(), count: 0});
  return [...colors.values()].sort((a, b) => b.pages.size - a.pages.size || b.count - a.count || a.color.localeCompare(b.color));
}
