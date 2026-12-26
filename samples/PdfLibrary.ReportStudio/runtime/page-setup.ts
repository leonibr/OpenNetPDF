import {baselineGridGeometry, canAlignTextToGrid, columnGridGeometry, maxBaselineOffset, maxBaselineStep, maxColumnGutter,
  maxGridColumns, minBaselineStep, pageBleed, pageMargins, pointsPerUnit, sides, validBaselineGrid, validColumnGrid,
  validPageLayout} from './page-layout.js';
import {validPaintColor} from './paint-colors.js';
import type {EditableProject} from './project-state.js';
import {colorHex} from './scene.js';
import type {BaselineGrid, ColumnGrid, GridBaselines, PageLayout, SceneLayer, ScenePage, Side} from './scene-model.js';

type Unit = keyof typeof pointsPerUnit;
type InsetKind = 'margins' | 'bleed';
type GridMode = 'master' | 'custom' | 'off';
type Location = {
  report: EditableProject;
  owner: ScenePage;
  selection: SceneLayer[];
  inGroup: boolean;
  inMaster: boolean;
  inGraphic: boolean;
  blocked: boolean;
};
type Options = {
  current: () => Location | null;
  change: (edit: () => void, message: string, settings?: {refreshDerived: boolean}) => void;
  unit: () => Unit;
  showGuides: () => void;
  refreshParagraph: (entry: SceneLayer) => void;
  clearSelection: () => void;
  marginSelected: () => void;
  layoutError: (message: string) => void;
  columnError: (message: string) => void;
};

export type LayoutEdit =
  | {type: 'inset'; kind: InsetKind; side: Side | 'all'; points: number}
  | {type: 'marks'; enabled: boolean}
  | {type: 'apply-all'}
  | {type: 'open'; open: boolean};
export type PageLayoutCommand = LayoutEdit & {id: string};
export type PageBackgroundEdit = {pageId: string; color: string | null};
export type ColumnGridEdit = ({count: number | null} | {gutter: number}) & {id: string};
export type BaselineEdit = {mode: GridMode} | {step: number} | {offset: number} | {aligned: boolean};
export type BaselineGridEdit = BaselineEdit & {id: string};
export type BaselineState =
  | {kind: 'page'; id: string; isMaster: boolean; mode: GridMode; grid: GridBaselines | null; inherited: boolean;
    minStep: number; maxStep: number; maxOffset: number}
  | {kind: 'frame'; id: string; aligned: boolean; available: boolean; supported: boolean};

const columnCounts = Array.from({length: maxGridColumns - 1}, (_, index) => index + 2);
const round = (points: number) => Number(points.toFixed(6));

function masterOf({report, owner}: Location) {
  return report.masters.find(candidate => candidate.id === owner.masterId);
}

function layoutFits(owner: ScenePage, layout: PageLayout) {
  return validPageLayout(layout, owner) && validColumnGrid(owner.columnGrid, {...owner, layout});
}

function plainPage(location: Location) {
  return !location.inMaster && !location.inGraphic && !location.inGroup && !location.selection.length && !location.blocked;
}

export function pageSetup(options: Options) {
  let open = false;

  function pageStates() {
    const location = options.current();
    const id = location?.owner.id;
    if (!location || !id || !plainPage(location)) return {layout: null, background: null};
    const {owner, report} = location;
    const unit = options.unit();
    const paperColor = owner.items.find(entry => entry.kind === 'paper' && !entry.hidden)
      ?.commands.find(command => command.op === 'rgb');
    return {
      layout: {id, unit, pointsPerUnit: pointsPerUnit[unit], open,
        margins: pageMargins(owner), bleed: pageBleed(owner), cropMarks: owner.layout?.cropMarks ?? false,
        canApplyAll: Boolean(owner.layout && report.pages.length > 1)},
      background: {pageId: id, color: owner.backgroundColor ?? undefined,
        suggested: paperColor ? colorHex(paperColor.values) : '#ffffff'}
    };
  }

  function editBackground({pageId, color}: PageBackgroundEdit) {
    const location = options.current();
    if (!location || !plainPage(location) || location.owner.id !== pageId || (color !== null && !validPaintColor(color))) return;
    const {owner} = location;
    options.change(() => {
      if (color === null) delete owner.backgroundColor;
      else owner.backgroundColor = color;
    }, color === null ? 'Page background removed' : 'Page background updated');
  }

  function editLayout(edit: PageLayoutCommand) {
    const location = options.current();
    if (!location || !plainPage(location) || location.owner.id !== edit.id) return;
    const {report, owner} = location;
    if (edit.type === 'open') {
      open = edit.open === true;
      return;
    }
    if (edit.type === 'apply-all') {
      const layout = owner.layout;
      if (!layout) return;
      if (report.pages.some(entry => !layoutFits(entry, layout))) {
        options.layoutError('At least one page is too small for these margins.');
        return;
      }
      options.change(() => {
        for (const entry of report.pages) entry.layout = structuredClone(layout);
      }, 'Layout applied to all pages');
      return;
    }

    const layout = {cropMarks: false, ...owner.layout};
    let message;
    if (edit.type === 'marks' && typeof edit.enabled === 'boolean') {
      layout.cropMarks = edit.enabled;
      message = 'Crop marks updated';
    } else if (edit.type === 'inset' && (edit.kind === 'margins' || edit.kind === 'bleed')
      && (edit.side === 'all' || sides.includes(edit.side)) && Number.isFinite(edit.points)) {
      const {kind, side} = edit;
      const points = round(edit.points);
      const values = kind === 'margins' ? pageMargins(owner) : pageBleed(owner);
      layout[kind] = side === 'all' ? {top: points, right: points, bottom: points, left: points}
        : {...values, [side]: points};
      if (!layoutFits(owner, layout)) {
        options.layoutError(kind === 'margins' ? 'Leave enough space between the margins for the current columns and gutters.'
          : 'Bleed must be between 0 and 72 points per side.');
        return;
      }
      message = kind === 'margins' ? 'Margins updated' : 'Bleed updated';
    } else return;
    open = true;
    options.showGuides();
    options.change(() => {owner.layout = layout;}, message);
  }

  function finishMargin(owner: ScenePage, layout?: PageLayout) {
    if (options.current()?.owner !== owner) return;
    open = true;
    if (layout) {
      options.change(() => {
        owner.layout = layout;
        options.clearSelection();
      }, 'Margin updated');
    } else options.marginSelected();
  }

  function columnState() {
    const location = options.current();
    const id = location?.owner.id;
    if (!location || !id || location.inGraphic || location.inGroup || location.blocked || location.selection.length) return null;
    const {owner, inMaster} = location;
    const unit = options.unit();
    return {id, isMaster: inMaster, grid: owner.columnGrid, active: columnGridGeometry(owner, masterOf(location)),
      unit, pointsPerUnit: pointsPerUnit[unit], counts: columnCounts};
  }

  function editColumns(edit: ColumnGridEdit) {
    const location = options.current();
    if (!location || location.inGraphic || location.inGroup || location.blocked || location.selection.length
      || location.owner.id !== edit.id) return;
    const {owner, inMaster} = location;
    const previous = owner.columnGrid;
    let next: ColumnGrid | undefined;
    if ('count' in edit) {
      const {count} = edit;
      if (count === null) {
        if (inMaster || !previous) return;
      } else {
        if (!Number.isInteger(count) || count < 1 || count > maxGridColumns) return;
        const inherited = columnGridGeometry(owner, masterOf(location));
        const desired = previous && previous.count > 1 ? previous.gutter : inherited?.gutter ?? 12;
        next = {count, gutter: Math.floor(Math.min(desired, maxColumnGutter(owner, count)) * 1e6) / 1e6};
      }
    } else if (previous && previous.count > 1 && Number.isFinite(edit.gutter)) {
      next = {count: previous.count, gutter: round(edit.gutter)};
    } else return;
    if (!validColumnGrid(next, owner)) {
      options.columnError('Use a gutter that leaves at least 2 points for each column.');
      return;
    }
    if (next?.count === previous?.count && next?.gutter === previous?.gutter) return;
    if (!next || next.count > 1) options.showGuides();
    options.change(() => {
      if (next) owner.columnGrid = next;
      else delete owner.columnGrid;
    }, 'Column grid updated', {refreshDerived: false});
  }

  function baselineState(): BaselineState | null {
    const location = options.current();
    if (!location || location.blocked || location.inGraphic) return null;
    const {owner, inMaster, inGroup, selection} = location;
    const grid = baselineGridGeometry(owner, masterOf(location));
    const entry = selection.length === 1 ? selection[0] : null;
    if (entry && !entry.locked && !entry.captionAnchor && entry.textBlock) {
      return {kind: 'frame', id: entry.id, aligned: Boolean(entry.textBlock.alignToBaselineGrid),
        available: Boolean(grid), supported: canAlignTextToGrid(entry, owner)};
    }
    if (selection.length || inGroup || !owner.id) return null;
    const mode = owner.baselineGrid ? 'custom' : owner.baselineGrid === null || inMaster ? 'off' : 'master';
    return {kind: 'page', id: owner.id, isMaster: inMaster, mode, grid,
      inherited: Boolean(grid?.inherited), minStep: minBaselineStep, maxStep: maxBaselineStep, maxOffset: maxBaselineOffset};
  }

  function editBaseline(edit: BaselineGridEdit) {
    const location = options.current();
    if (!location || location.blocked || location.inGraphic) return;
    const {owner, inMaster, inGroup, selection} = location;
    if ('aligned' in edit) {
      const entry = selection.length === 1 ? selection[0] : null;
      const block = entry?.textBlock;
      if (!entry || !block || entry.id !== edit.id || entry.locked || entry.captionAnchor
        || typeof edit.aligned !== 'boolean' || (edit.aligned && !canAlignTextToGrid(entry, owner))) return;
      options.change(() => {
        if (edit.aligned) block.alignToBaselineGrid = true;
        else delete block.alignToBaselineGrid;
        options.refreshParagraph(entry);
      }, 'Baseline alignment updated');
      return;
    }
    if (owner.id !== edit.id || selection.length || inGroup) return;
    const previous = owner.baselineGrid;
    let next: BaselineGrid | null | undefined;
    if ('mode' in edit) {
      if (edit.mode === 'custom') {
        const grid = baselineGridGeometry(owner, masterOf(location));
        next = grid ? {step: grid.step, offset: grid.offset} : {step: 14, offset: 0};
      } else if (edit.mode === 'off') next = null;
      else if (edit.mode !== 'master' || inMaster) return;
    } else if (previous) {
      next = 'step' in edit ? {...previous, step: round(edit.step)} : {...previous, offset: round(edit.offset)};
    } else return;
    if (!validBaselineGrid(next) || next === previous
      || (next && previous && next.step === previous.step && next.offset === previous.offset)) return;
    if (next !== null) options.showGuides();
    options.change(() => {
      if (next === undefined) delete owner.baselineGrid;
      else owner.baselineGrid = next;
    }, 'Baseline grid updated');
  }

  return {pageStates, editBackground, editLayout, finishMargin, columnState, editColumns, baselineState, editBaseline};
}

export type PageSetup = ReturnType<typeof pageSetup>;
