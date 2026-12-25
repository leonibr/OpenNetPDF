import type {DataText} from './data-text.js';
import type {Tables} from './layer-visibility.js';
import type {SceneLayer, ScenePage, SharedGraphic} from './scene-model.js';

type SlotValue = string | DataText;
type GraphicValues = Record<string, SlotValue>;
type GraphicScope = {tables: Tables; graphics: SharedGraphic[]};
type GraphicReport = GraphicScope & {pages: ScenePage[]; masters: ScenePage[]};

import {fontForText} from './fonts.js';
import {resolveDataText, validDataText} from './data-text.js';
import {graphicClosure, walkItems} from './graphics.js';
import {baselineGridForText} from './page-layout.js';
import {validPageId} from './navigation.js';
import {validText} from './report-text.js';
import {measureRun, paintParagraph} from './text-layout.js';
import {textWrapContexts} from './text-wrap.js';

export const maxGraphicSlots = 24;
export const maxGraphicSlotText = 2000;

function lineCommand(entry: SceneLayer) {
  if (entry.kind !== 'text' || entry.pageField || entry.dispatchTotalSource) return null;
  const text = (entry.commands ?? []).filter(command => command.op === 'text');
  return text.length === 1 ? text[0] : null;
}

export function canExposeGraphicText(entry: SceneLayer) {
  if (entry.textBlock) {
    const {thread, binding} = entry.textBlock;
    return !thread && !binding;
  }
  return !!lineCommand(entry);
}

export function graphicSlots(graphic: SharedGraphic) {
  return [...walkItems(graphic.items)].filter((entry): entry is SceneLayer & {textSlotId: string} =>
    typeof entry.textSlotId === 'string' && entry.textSlotId.length > 0 && canExposeGraphicText(entry));
}

export function graphicSlotText(entry: SceneLayer) {
  return entry.textBlock?.text ?? lineCommand(entry)?.text ?? '';
}

export function validGraphicSlotText(entry: SceneLayer, value: unknown) {
  if (typeof value !== 'string' || !validText(value, maxGraphicSlotText, !!entry.textBlock)) return false;
  if (entry.textBlock) return true;
  const line = lineCommand(entry);
  return !!line && fontForText(line.values[0], value) != null;
}

export function validGraphicSlotValues(values: unknown, fontCount: number): values is GraphicValues | undefined {
  return values === undefined || (!!values && !Array.isArray(values) && typeof values === 'object'
    && Object.keys(values).length <= maxGraphicSlots && Object.entries(values).every(([key, value]) =>
      validPageId(key) && (typeof value === 'string' ? validText(value, maxGraphicSlotText, true)
        : validDataText(value, fontCount) && value.source.length <= maxGraphicSlotText)));
}

export function resolveGraphicSlot(value: SlotValue, tables: Tables) {
  return typeof value === 'string' ? {text: value, issues: []} : resolveDataText(value, tables);
}

export function graphicTextItems(instance: SceneLayer, graphic: SharedGraphic, report: GraphicScope): SceneLayer[] {
  const values: GraphicValues = instance.graphicText ?? {};
  if (!Object.keys(values).length) return graphic.items;
  let contexts: ReturnType<typeof textWrapContexts> | undefined;
  function visit(items: SceneLayer[], height: number): SceneLayer[] {
    let edited = false;
    const result = items.map(item => {
      const origin = item.sourceHeight ?? height;
      const value = item.textSlotId ? values[item.textSlotId] : undefined;
      const text = value === undefined ? undefined : resolveGraphicSlot(value, report.tables).text;
      let next = item;
      if (text !== undefined && canExposeGraphicText(item) && validGraphicSlotText(item, text)) {
        if (item.textBlock) {
          const {dataText, ...frame} = item.textBlock;
          next = {...item, textBlock: {...frame, text, styles: []}};
          contexts ??= textWrapContexts({pages: [], masters: [], tables: report.tables,
            graphics: [graphic, ...graphicClosure(graphic.items, report.graphics)]});
          paintParagraph(next, origin, contexts.get(item)?.wrap, baselineGridForText(item, graphic));
        } else {
          const command = lineCommand(item);
          const font = command ? fontForText(command.values[0], text) : null;
          if (command && font != null) {
            const measured = measureRun(font, text, command.values[3]);
            next = {...item, commands: item.commands.map(part =>
              part === command ? {...part, text, values: [font, ...part.values.slice(1, 4), measured]} : part)};
          }
        }
      }
      if (item.children) {
        const children = visit(item.children, origin);
        if (children !== item.children) next = {...next, children};
      }
      edited ||= next !== item;
      return next;
    });
    return edited ? result : items;
  }
  return visit(graphic.items, graphic.height);
}

export function materializeGraphicText<Report extends GraphicReport>(report: Report): Report {
  const graphics = new Map(report.graphics.map(graphic => [graphic.id, graphic]));
  // The normal PDF group path handles drawing origins, links, and shadow preparation.
  function visit(item: SceneLayer): SceneLayer {
    const graphic = item.graphicId ? graphics.get(item.graphicId) : undefined;
    if (graphic && item.graphicText) {
      const parts = graphicTextItems(item, graphic, report);
      if (parts !== graphic.items) {
        const {graphicId, graphicText, ...group} = item;
        return {...group, kind: 'group', sourceHeight: graphic.height, children: parts.map(visit)};
      }
    }
    if (item.children) {
      const original = item.children;
      const children = original.map(visit);
      if (children.some((child, index) => child !== original[index])) return {...item, children};
    }
    return item;
  }
  function update<Owner extends ScenePage>(owners: Owner[]): Owner[] {
    const next = owners.map(owner => {
      const items = owner.items.map(visit);
      return items.some((item, index) => item !== owner.items[index]) ? {...owner, items} : owner;
    });
    return next.some((owner, index) => owner !== owners[index]) ? next : owners;
  }
  const pages = update(report.pages), masters = update(report.masters), definitions = update(report.graphics);
  return pages !== report.pages || masters !== report.masters || definitions !== report.graphics
    ? {...report, pages, masters, graphics: definitions} : report;
}
