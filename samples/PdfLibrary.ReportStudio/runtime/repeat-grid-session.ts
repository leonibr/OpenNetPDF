import {unionBounds} from './alignment.js';
import {stageLayerStack} from './graphic-authoring.js';
import {validGraphicGraph} from './graphics.js';
import {pointsPerUnit} from './page-layout.js';
import {captionedItems} from './photo-captions.js';
import type {EditableProject} from './project-state.js';
import {maxRepeatCells, repeatOffsets, type RepeatGrid} from './repeat-grid.js';
import {svg, type renderPage} from './scene.js';
import type {Point, Rect, SceneLayer, ScenePage} from './scene-model.js';
import {transformBounds} from './transform-handles.js';

type Drawing = ReturnType<typeof renderPage>;
type Location = {
  report: EditableProject;
  owner: ScenePage;
  container: ScenePage | SceneLayer;
  layers: SceneLayer[];
  trail: readonly string[];
  selection: SceneLayer[];
  selected: ReadonlySet<string>;
  drawing: Drawing;
  revision: number;
  blocked: boolean;
};
type Preview = {count: number; outside: boolean; issue?: string};
export type RepeatGridConnection = {
  units: typeof pointsPerUnit;
  maxCells: number;
  preview: (grid: RepeatGrid) => Preview;
  apply: (grid: RepeatGrid) => Promise<boolean>;
  close: () => void;
};
type Session = {entries: SceneLayer[]; box: Rect; offsets: Point[]; previewCount: number};
type Options = {
  current: () => Location | null;
  bounds: (id: string) => Rect | null;
  repaint: () => void;
  show: (connection: RepeatGridConnection) => void;
  paste: (items: SceneLayer[], options: {offsets: Point[]; message: string; isCurrent: () => boolean}) => Promise<boolean>;
};

const round = (value: number) => Number(value.toFixed(6));

export function repeatGridSession(options: Options) {
  let session: Session | null = null;

  function open() {
    const initial = options.current();
    if (session || !initial || initial.blocked) return;
    const {report, owner, container, selection, drawing, revision, layers} = initial;
    const entries = captionedItems(layers, selection).filter(entry => drawing.nodes.has(entry.id) || selection.includes(entry));
    if (!entries.length || entries.some(entry => entry.locked || !drawing.nodes.has(entry.id))) return;
    const boxes = entries.map(entry => options.bounds(entry.id)).filter(box => box !== null);
    if (boxes.length !== entries.length) return;
    const root = drawing.root.getScreenCTM(), edit = drawing.editRoot.getScreenCTM();
    if (!root || !edit) return;
    const scope = root.inverse().multiply(edit);
    const box = unionBounds(boxes);
    const previewCount = entries.reduce((count, entry) => count + 1 + (drawing.nodes.get(entry.id)?.outer.querySelectorAll('*').length ?? 0), 0);
    const active: Session = session = {entries, box, offsets: [], previewCount};

    function current() {
      const latest = options.current();
      if (session !== active || !latest || latest.report !== report || latest.owner !== owner || latest.container !== container
        || latest.revision !== revision || selection.length !== latest.selected.size
        || selection.some(entry => !latest.selected.has(entry.id) || !latest.layers.includes(entry))) return null;
      return latest;
    }

    function plan(grid: RepeatGrid) {
      const latest = current();
      if (!latest) return {issue: 'The selection changed. Open Repeat grid again.'};
      const offsets = repeatOffsets(box, grid);
      if (!offsets) return {issue: 'Choose 2–100 grid positions and nonnegative gaps up to 2,880 points.'};
      if (offsets.some(({x, y}) => entries.some(entry => Math.abs(round(entry.x + x)) > 10000
        || Math.abs(round(entry.y + y)) > 10000)))
        return {issue: 'Use smaller gaps or fewer copies to keep layer positions within 10,000 points.'};
      return {offsets, latest};
    }

    options.show({
      units: pointsPerUnit, maxCells: maxRepeatCells,
      preview(grid) {
        const {offsets, issue} = plan(grid);
        active.offsets = offsets ?? [];
        options.repaint();
        if (!offsets) return {count: 0, outside: false, issue};
        const outside = offsets.some(({x, y}) => {
          const placed = transformBounds({...box, x: box.x + x, y: box.y + y}, scope);
          return placed.x < -.001 || placed.y < -.001 || placed.x + placed.width > owner.width + .001
            || placed.y + placed.height > owner.height + .001;
        });
        return {count: offsets.length, outside};
      },
      async apply(grid) {
        const {offsets, issue, latest} = plan(grid);
        if (!offsets || !latest) throw Error(issue);
        const copies = captionedItems(latest.layers, selection);
        const proposed = [...latest.layers, ...offsets.flatMap(() => copies)];
        const stage = <Page extends ScenePage>(pages: readonly Page[]) => stageLayerStack(pages, owner, proposed, latest.trail);
        if (!validGraphicGraph(stage(report.pages), stage(report.masters), stage(report.graphics)))
          throw Error('The copies would exceed the report drawing limit.');
        active.offsets = [];
        options.repaint();
        return options.paste(copies, {offsets, message: offsets.length + ' grid copies created', isCurrent: () => current() !== null});
      },
      close() {
        if (session === active) session = null;
        options.repaint();
      }
    });
  }

  function paint() {
    const drawing = options.current()?.drawing;
    if (!session || !drawing) return;
    const {entries, box, offsets, previewCount} = session;
    const layer = svg('g', {class: 'repeat-grid-ghost', 'aria-hidden': 'true'});
    const drawArtwork = previewCount * offsets.length <= 5000;
    for (const {x, y} of offsets) {
      const tile = svg('g', {transform: 'translate(' + x + ' ' + y + ')'});
      if (drawArtwork) {
        const artwork = svg('g', {class: 'repeat-grid-copy'});
        for (const entry of entries) {
          const source = drawing.nodes.get(entry.id)?.outer;
          if (!source) continue;
          const copy = source.cloneNode(true) as SVGGElement;
          copy.removeAttribute('data-item');
          for (const child of copy.querySelectorAll('[id], [data-item]')) {
            child.removeAttribute('id');
            child.removeAttribute('data-item');
          }
          artwork.append(copy);
        }
        tile.append(artwork);
      }
      tile.append(svg('rect', {...box, class: 'repeat-grid-outline'}));
      layer.append(tile);
    }
    drawing.overlay.append(layer);
  }

  return {open, paint, get active() { return session !== null; }, get previewing() { return Boolean(session?.offsets.length); }};
}
