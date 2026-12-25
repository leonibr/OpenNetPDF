import type {Point, SceneLayer, ScenePage, Side, Size, TextBlock} from './scene-model.js';

type Scope = 'page' | 'master';
type Target = {ownerId?: string; recordKey?: string; scope: Scope; entryId: string; trail: string[]};
type TrimIssue = {entry: SceneLayer; index: number; pageId?: string; target: Target;
  kind: 'layout'; warning: true; location: string; detail: string};
type Report = {pages: ScenePage[]; masters: ScenePage[]};
type PlacedText<Graphic extends ScenePage> = (entry: SceneLayer, graphic: Graphic) => SceneLayer[];

import {itemMatrix} from './navigation.js';
import {measureRun, textFrameBounds} from './text-composition.js';

const tolerance = .05;

function trimEdges(entry: SceneLayer, matrix: DOMMatrix, height: number, trim: Size) {
  const edges = new Set<Side>();
  const inspect = ({x, y}: Point) => {
    if (x < -tolerance) edges.add('left');
    if (x > trim.width + tolerance) edges.add('right');
    if (y < -tolerance) edges.add('top');
    if (y > trim.height + tolerance) edges.add('bottom');
  };

  if (entry.textBlock?.height != null) {
    const {x, y, width, height} = textFrameBounds(entry.textBlock as TextBlock & {height: number});
    for (const left of [x, x + width])
      for (const top of [y, y + height]) inspect(new DOMPoint(left, top).matrixTransform(matrix));
    if (!edges.size) return [];
    edges.clear();
  }

  // Spatially test text advances on their baselines. Empty frame space and
  // decorative paths can extend beyond trim without triggering this check.
  let native = matrix.translate(0, height).scale(1, -1);
  const stack: DOMMatrix[] = [];
  for (const {op, values, text} of entry.commands) {
    if (op === 'push') stack.push(native);
    else if (op === 'pop') native = stack.pop() ?? native;
    else if (op === 'matrix') native = native.multiply(new DOMMatrix(values));
    else if (op === 'text' && text?.trim()) {
      const [font, x, y, size, advance] = values;
      const width = advance > 0 ? advance : measureRun(font, text, size);
      inspect(new DOMPoint(x, y).matrixTransform(native));
      inspect(new DOMPoint(x + width, y).matrixTransform(native));
    }
  }
  return [...edges];
}

export function* textTrimIssues<Graphic extends ScenePage>(report: Report, graphics: ReadonlyMap<string, Graphic>, placedText: PlacedText<Graphic>) {
  function* visit(entries: SceneLayer[], owner: ScenePage, scope: Scope, index: number, parent: DOMMatrix,
    sourceHeight: number, trail: string[] = [], placement: Target | null = null): Generator<TrimIssue> {
    for (const entry of entries) {
      if (entry.hidden) continue;
      const matrix = parent.multiply(itemMatrix(entry));
      const height = entry.sourceHeight ?? sourceHeight;
      const target = placement ?? {ownerId: owner.repeatRecord?.pageId ?? owner.id, recordKey: owner.repeatRecord?.key, scope, entryId: entry.id, trail};
      if ((entry.textBlock || entry.kind === 'text') && !entry.pageField) {
        const edges = trimEdges(entry, matrix, height, owner);
        if (edges.length) {
          const edge = edges.join(', ');
          const area = scope === 'master' ? 'master edge' : 'page trim';
          yield {entry, index, pageId: report.pages[index].id, target, kind: 'layout', warning: true,
            location: scope === 'master' ? 'Master ' + owner.name : 'Page ' + (index + 1) + ' · ' + owner.name,
            detail: 'Text runs past the ' + area + ' (' + edge + ').'};
        }
      }
      if (entry.children?.length)
        yield* visit(entry.children, owner, scope, index, matrix, height, [...trail, entry.id],
          placement ?? (entry.locked ? target : null));
      const graphic = entry.graphicId ? graphics.get(entry.graphicId) : undefined;
      if (graphic)
        yield* visit(placedText(entry, graphic), owner, scope, index, matrix, graphic.height, trail, target);
    }
  }

  for (const [index, owner] of report.pages.entries())
    yield* visit(owner.items, owner, 'page', index, new DOMMatrix(), owner.height);
  const firstUse = new Map<string | undefined, number>();
  report.pages.forEach(({masterId}, index) => {if (!firstUse.has(masterId)) firstUse.set(masterId, index);});
  for (const master of report.masters) {
    const index = firstUse.get(master.id);
    if (index !== undefined)
      yield* visit(master.items, master, 'master', index, new DOMMatrix(), master.height);
  }
}
