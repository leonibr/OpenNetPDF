import {conditionResult} from './layer-visibility.js';
import {masterPlacement, movableLayer} from './layer-order.js';
import {pageBookmarks} from './navigation.js';
import type {EditableProject} from './project-state.js';
import type {SceneLayer, ScenePage} from './scene-model.js';

export type NavigatorTab = 'pages' | 'layers' | 'masters' | 'outline';
type Card = {id: string; label: string; current: boolean; index?: number; count?: string; thumbnail: () => SVGSVGElement};
type Bookmark = {index: number; title: string; level: number; current: boolean};
type Layer = {id: string; label: string; icon: string; selected: boolean; hidden: boolean; conditionHidden: boolean; locked: boolean; movable: boolean};
type Band = {id: string; band: string};

export type NavigatorState = {
  tab: NavigatorTab; cards: Card[]; bookmarks: Bookmark[]; layers: (Layer | Band)[];
  footer: {label: string; disabled: boolean; hidden: boolean; organize: boolean; importDisabled: boolean; contents: boolean};
};

export type NavigatorCommand =
  | {command: 'tab'; id: NavigatorTab}
  | {command: 'page'; id: number}
  | {command: 'master' | 'visibility' | 'lock'; id: string}
  | {command: 'select'; id: string; event: MouseEvent}
  | {command: 'key'; id: string; event: KeyboardEvent}
  | {command: 'dragstart'; id: string; event: DragEvent}
  | {command: 'dragover' | 'dragleave' | 'drop' | 'dragend'; event: DragEvent};

type NavigatorView = {
  tab: NavigatorTab; pageIndex: number; masterId: string | null; inGraphic: boolean; inGroup: boolean;
  masterStack: boolean; items: readonly SceneLayer[]; selected: ReadonlySet<string>;
};
type DrawPage = (page: ScenePage, index: number, master: boolean) => SVGSVGElement;

const icons: Readonly<Record<string, string>> = {
  paper: 'file', shape: 'square', text: 'type', paragraph: 'pilcrow', group: 'group', vector: 'spline',
  table: 'table-2', chart: 'chart-column', image: 'image', watermark: 'droplets', specimen: 'leaf', link: 'link-2', graphic: 'shapes'
};

export function navigatorModel(draw: DrawPage) {
  let thumbnails = new WeakMap<ScenePage, () => SVGSVGElement>();

  function thumbnail(page: ScenePage, index: number, master = false) {
    const cached = thumbnails.get(page);
    if (cached) return cached;
    const render = () => draw(page, index, master);
    thumbnails.set(page, render);
    return render;
  }

  return {
    invalidate() { thumbnails = new WeakMap(); },
    present(report: EditableProject, {tab, pageIndex, masterId, inGraphic, inGroup, masterStack, items, selected}: NavigatorView): NavigatorState {
      const inMaster = masterId !== null && !inGraphic, inDefinition = inMaster || inGraphic;
      const footer = {
        label: inGroup ? 'Exit group' : inGraphic ? 'Return to layout' : tab === 'masters' ? '+ New master' : inMaster ? 'Back to page' : '+ Add page',
        disabled: !inGroup && !inGraphic && tab === 'masters' && report.masters.length >= 24,
        hidden: !inGroup && tab === 'outline',
        organize: tab === 'pages' && !inDefinition && !inGroup,
        contents: tab === 'outline' && !inDefinition && !inGroup,
        importDisabled: inDefinition || inGroup
      };
      const state: NavigatorState = {tab, footer, cards: [], bookmarks: [], layers: []};
      if (tab === 'pages') {
        state.cards = report.pages.map((entry, index) => ({
          id: entry.id, index, label: (index + 1) + ' · ' + entry.name,
          current: !inDefinition && index === pageIndex,
          count: conditionResult(entry.visibilityRule, report.tables) === 'hidden' ? 'Excluded by data' : undefined,
          thumbnail: thumbnail(entry, index)
        }));
      } else if (tab === 'outline') {
        state.bookmarks = pageBookmarks(report.pages).map(bookmark => ({
          ...bookmark, current: !inDefinition && bookmark.index === pageIndex
        }));
      } else if (tab === 'masters') {
        const counts = new Map<string, number>();
        for (const page of report.pages) {
          if (page.masterId) counts.set(page.masterId, (counts.get(page.masterId) ?? 0) + 1);
        }
        state.cards = report.masters.map(master => {
          const uses = counts.get(master.id) ?? 0;
          return {id: master.id, label: master.name, current: master.id === masterId,
            count: uses + (uses === 1 ? ' page' : ' pages'), thumbnail: thumbnail(master, pageIndex, true)};
        });
      } else {
        const order = masterStack ? items.filter(item => masterPlacement(item) === 'over').reverse()
          .concat(items.filter(item => masterPlacement(item) === 'under').reverse()) : [...items].reverse();
        let lastPlacement: ReturnType<typeof masterPlacement> | undefined;
        for (const layer of order) {
          const placement = masterPlacement(layer);
          if (masterStack && placement !== lastPlacement) {
            state.layers.push({id: 'band-' + placement, band: placement === 'over' ? 'Above page objects' : 'Behind page objects'});
            lastPlacement = placement;
          }
          state.layers.push({id: layer.id, label: layer.name, icon: icons[layer.kind] || 'square',
            selected: selected.has(layer.id), hidden: Boolean(layer.hidden),
            conditionHidden: conditionResult(layer.visibilityRule, report.tables) === 'hidden',
            locked: Boolean(layer.locked), movable: movableLayer(layer)});
        }
      }
      return state;
    }
  };
}
