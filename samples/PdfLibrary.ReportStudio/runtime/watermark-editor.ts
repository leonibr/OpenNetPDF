import {fontForText} from './fonts.js';
import {validPaintColor} from './paint-colors.js';
import type {EditableProject} from './project-state.js';
import {validText} from './report-text.js';
import {cmd, colorHex, newItem, parseColor} from './scene.js';
import type {Point, SceneLayer, ScenePage} from './scene-model.js';
import {measureRun} from './text-layout.js';

type Watermark = {text: string; size: number; opacity: number; angle: number; color: string; baseline: Point | null};
export type WatermarkSettings = Watermark & {allPages: boolean};
export type WatermarkRequest = {
  width: number;
  height: number;
  allowAll: boolean;
  existing?: Watermark;
  apply: (settings: WatermarkSettings) => string | null;
};
type Location = {
  report: EditableProject; owner: ScenePage; container: SceneLayer | ScenePage; layers: SceneLayer[];
  height: number; allowAll: boolean; revision: number;
};
type Options = {
  current: () => Location | null;
  change: (edit: () => void, message: string) => void;
  select: (id: string) => void;
  show: (request: WatermarkRequest) => void;
};

const round = (number: number) => Number(number.toFixed(6));
const inRange = (value: number, min: number, max: number) => Number.isFinite(value) && value >= min && value <= max;
const near = (left: number, right: number) => Math.abs(left - right) <= .000001;

function watermarkData(entry: SceneLayer, pageWidth: number, height: number) {
  if (entry.kind !== 'watermark' || entry.locked || entry.commands.length !== 6) return null;
  const [push, alpha, rgb, matrix, text, pop] = entry.commands;
  if (push.op !== 'push' || alpha.op !== 'alpha' || rgb.op !== 'rgb' || matrix.op !== 'matrix'
    || text.op !== 'text' || pop.op !== 'pop' || !text.text || !validText(text.text, 100)) return null;
  const [a, b, c, d, x, y] = matrix.values;
  const [font, left, bottom, size] = text.values;
  const opacity = round(alpha.values[0] * 100);
  if (!Number.isInteger(font) || bottom !== 0 || text.values.length !== 5 || !near(Math.hypot(a, b), 1) || !near(a, d)
    || !near(b, -c) || !inRange(size, 8, 300) || !inRange(opacity, 1, 100)) return null;
  const centered = left < 0 && near(x, pageWidth / 2) && near(y, height / 2);
  const baseline = centered ? null : {x: round(x + a * left), y: round(height - y - b * left)};
  if (baseline && (!inRange(baseline.x, -10000, 10000) || !inRange(baseline.y, -10000, 10000))) return null;
  const angle = -Math.atan2(b, a) * 180 / Math.PI;
  // The matrix stores its components at six decimal places. Present a stable angle without extra digits.
  const settings = {text: text.text, size, opacity, angle: Number(angle.toFixed(4)), color: colorHex(rgb.values), baseline};
  return {settings, font};
}

export function editableWatermark(entry: SceneLayer, pageWidth: number, height: number) {
  return watermarkData(entry, pageWidth, height) !== null;
}

function commandsFor(watermark: Watermark, font: number, width: number, height: number) {
  const {text, size, opacity, angle: degrees, color, baseline} = watermark;
  const angle = -degrees * Math.PI / 180;
  const x = baseline?.x ?? width / 2;
  const y = height - (baseline?.y ?? height / 2);
  const advance = measureRun(font, text, size);
  return [
    cmd('push'), cmd('alpha', [round(opacity / 100)]), cmd('rgb', parseColor(color)),
    cmd('matrix', [round(Math.cos(angle)), round(Math.sin(angle)), round(-Math.sin(angle)), round(Math.cos(angle)), round(x), round(y)]),
    cmd('text', [font, baseline ? 0 : round(-advance / 2), 0, size, advance], text), cmd('pop')
  ];
}

export function watermarkEditor(options: Options) {
  return (entry?: SceneLayer) => {
    const initial = options.current();
    if (!initial) return;
    const {report, owner, container, height, revision} = initial;
    const editHeight = entry?.sourceHeight ?? height;
    const existing = entry && watermarkData(entry, owner.width, editHeight);
    if (entry && (!existing || !initial.layers.includes(entry))) return;
    const allowAll = !entry && initial.allowAll;
    const dialogName = entry ? 'Edit watermark' : 'Add watermark';

    options.show({width: owner.width, height: editHeight, allowAll, existing: existing?.settings, apply(settings) {
      const latest = options.current();
      if (!latest || latest.report !== report || latest.owner !== owner || latest.container !== container
        || latest.revision !== revision || (entry && !latest.layers.includes(entry)))
        return 'The editing location changed. Reopen ' + dialogName + '.';
      const text = settings.text.trim().normalize('NFC');
      const font = fontForText(existing?.font ?? 1, text);
      if (!text || !validText(text, 100) || font == null) return 'Enter a single line covered by a report font.';
      const {size, opacity, angle, color, baseline} = settings;
      if (!inRange(size, 8, 300) || !inRange(opacity, 1, 100) || !inRange(angle, -360, 360) || !validPaintColor(color.toLowerCase())
        || (baseline && (!inRange(baseline.x, -10000, 10000) || !inRange(baseline.y, -10000, 10000))))
        return 'Enter valid size, opacity, angle, color, and position values.';

      const watermark = {...settings, text};
      if (entry && existing) {
        const before = existing.settings;
        if (size === before.size && opacity === before.opacity && angle === before.angle && color === before.color
          && text === before.text && baseline?.x === before.baseline?.x && baseline?.y === before.baseline?.y) return null;
        const commands = commandsFor(watermark, font, owner.width, editHeight);
        if (angle === before.angle) {
          // Keep the exact stored rotation when changing other watermark properties.
          commands[3].values.splice(0, 4, ...entry.commands[3].values.slice(0, 4));
        }
        options.change(() => {
          entry.commands = commands;
          if (entry.name === before.text) entry.name = text;
        }, 'Watermark updated');
        return null;
      }

      const destinations = allowAll && settings.allPages ? report.pages : [owner];
      const placements = destinations.map(destination => {
        const current = destination === owner;
        const layers = current ? latest.layers : destination.items;
        const mark = newItem('watermark', text,
          commandsFor(watermark, font, destination.width, current ? latest.height : destination.height));
        return {current, layers, mark};
      });
      options.change(() => {
        for (const {current, layers, mark} of placements) {
          layers.push(mark);
          if (current) options.select(mark.id);
        }
      }, destinations.length > 1 ? 'Watermark added to every page' : 'Watermark added');
      return null;
    }});
  };
}
