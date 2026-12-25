import type {FlowOrder, SceneLayer, TextBlock} from './scene-model.js';

type PageId = {id?: string};
type FlowEntry = {frame: FlowOrder; page: number};
type PageFlowEdits = {stories: FlowOrder[][]; tables: FlowOrder[][]};

function hasFlowOrder(block: TextBlock | undefined): block is TextBlock & FlowOrder {
  return block?.order !== undefined;
}

export function stepPages<Page extends PageId>(pages: readonly Page[], selected: ReadonlySet<string | undefined>, step: -1 | 1) {
  const result = pages.slice();
  for (let index = step < 0 ? 1 : pages.length - 2; index >= 0 && index < pages.length; index -= step) {
    const neighbor = result[index + step];
    if (selected.has(result[index].id) && neighbor && !selected.has(neighbor.id))
      [result[index], result[index + step]] = [neighbor, result[index]];
  }
  return result;
}

export function dropPages<Page extends PageId>(pages: Page[], selected: ReadonlySet<string | undefined>, target: Page, after: boolean) {
  if (selected.has(target.id) || !pages.includes(target)) return pages;
  const moving = pages.filter(page => selected.has(page.id));
  if (!moving.length) return pages;
  const next = pages.filter(page => !selected.has(page.id));
  next.splice(next.indexOf(target) + (after ? 1 : 0), 0, ...moving);
  return next;
}

export function samePageOrder(before: readonly PageId[], after: readonly PageId[]) {
  return before.length === after.length && before.every((page, index) => page.id === after[index].id);
}

export function pageFlowEdits(pages: readonly {items: SceneLayer[]}[]): PageFlowEdits {
  const stories = new Map<string, FlowEntry[]>(), tables = new Map<string, FlowEntry[]>();
  function record(groups: Map<string, FlowEntry[]>, key: string | null | undefined, frame: FlowOrder | undefined, page: number) {
    if (key == null || !frame) return;
    const entries = groups.get(key);
    const entry = {frame, page};
    if (entries) entries.push(entry);
    else groups.set(key, [entry]);
  }
  function visit(items: readonly SceneLayer[], page: number) {
    for (const item of items) {
      const block = item.textBlock;
      if (hasFlowOrder(block)) record(stories, block.thread, block, page);
      record(tables, item.tableFrame?.tableId, item.tableFrame, page);
      if (item.children) visit(item.children, page);
    }
  }
  pages.forEach((page, index) => visit(page.items, index));

  function edits(groups: Map<string, FlowEntry[]>) {
    const changed = [];
    for (const frames of groups.values()) {
      const readingOrder = frames.slice().sort((a, b) => a.page - b.page || a.frame.order - b.frame.order);
      if (readingOrder.some(({frame}, index) => index && frame.order < readingOrder[index - 1].frame.order))
        changed.push(readingOrder.map(({frame}) => frame));
    }
    return changed;
  }

  return {stories: edits(stories), tables: edits(tables)};
}

export function applyPageFlowEdits({stories, tables}: PageFlowEdits) {
  for (const order of [...stories, ...tables])
    order.forEach((frame, index) => { frame.order = index; });
}
