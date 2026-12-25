import {validAlignmentGuides} from './alignment-guides.js';
import {copyLinkedTables, detachCopiedArtwork} from './artwork-copy.js';
import {retargetPageLinks} from './navigation.js';
import {validColumnGrid, validPageLayout} from './page-layout.js';
import {applyPageFlowEdits, pageFlowEdits} from './page-order.js';
import type {EditableProject} from './project-state.js';
import type {ScenePage} from './scene-model.js';
import {reflowTables} from './tables.js';
import {reflowText} from './text-layout.js';

type Page = EditableProject['pages'][number];
type PagePreview = Pick<Page, 'id' | 'name' | 'width' | 'height'> & {thumbnail: () => SVGSVGElement};

export type PageOrganizerSession = {
  title: string;
  active: string;
  pages: Page[];
  preview: (pages: Page[], reflow: boolean) => PagePreview[];
  apply: (pages: Page[], reflow: boolean) => void;
};

type OrganizerControls = {
  current: () => {report: EditableProject; pageIndex: number};
  thumbnail: (page: Page, index: number, report: EditableProject) => SVGSVGElement;
  commit: (edit: () => number, message: string) => void;
  reject: (message: string) => void;
};

export function organizePages({current, thumbnail, commit, reject}: OrganizerControls): PageOrganizerSession {
  const {report, pageIndex} = current();
  const original = report.pages.slice();
  const originals = new Set(original);
  return {
    title: report.title,
    active: original[pageIndex].id,
    pages: original,
    preview(pages, reflow) {
      const arrangement = {...report, pages};
      const preview = reflow ? structuredClone(arrangement) : arrangement;
      if (reflow) {
        applyPageFlowEdits(pageFlowEdits(preview.pages));
        reflowTables(preview);
        reflowText(preview);
      }
      return preview.pages.map(({id, name, width, height}, index) => ({
        id, name, width, height, thumbnail: () => thumbnail(preview.pages[index], index, preview)
      }));
    },
    apply(pages, reflow) {
      const live = current();
      if (live.report !== report || report.pages.length !== original.length
          || report.pages.some((page, index) => page !== original[index])
          || pages.length !== original.length || new Set(pages).size !== originals.size
          || pages.some(page => !originals.has(page))) {
        reject('The report changed. Reopen Organize pages.');
        return;
      }
      const active = report.pages[live.pageIndex];
      const flows = reflow ? pageFlowEdits(pages) : null;
      commit(() => {
        report.pages = pages.slice();
        if (flows) applyPageFlowEdits(flows);
        return report.pages.indexOf(active);
      }, flows ? 'Page order applied and linked frames reflowed' : 'Page order applied');
    }
  };
}

export function emptyPage(owner: ScenePage, name: string): Page {
  const {width, height, masterId, layout, baselineGrid, backgroundColor} = owner;
  return {id: crypto.randomUUID(), name, width, height, masterId, backgroundColor,
    layout: structuredClone(layout), baselineGrid: structuredClone(baselineGrid), items: []};
}

export function duplicatePage(report: EditableProject, owner: Page): Page {
  const copy = structuredClone(owner);
  copy.name += ' copy';
  copy.id = crypto.randomUUID();
  retargetPageLinks(copy.items, owner.id, copy.id);
  const links = copyLinkedTables(copy.items, report.tables, report.tables, true);
  detachCopiedArtwork(copy.items, report.tables, report.tables, links);
  return copy;
}

export function planPageResize(page: ScenePage, dimension: 'width' | 'height', value: number) {
  const size = Math.min(2880, Math.max(72, Math.round(value)));
  const adjusted = {...page, [dimension]: size};
  if (!Number.isFinite(value) || !validPageLayout(page.layout, adjusted) || !validAlignmentGuides(adjusted)
      || !validColumnGrid(page.columnGrid, adjusted)) return null;
  return () => {
    if (dimension === 'height' && size !== page.height)
      for (const entry of page.items) entry.sourceHeight ??= page.height;
    page[dimension] = size;
  };
}
