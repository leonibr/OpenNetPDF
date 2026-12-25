import {planPageResize} from './page-authoring.js';
import type {EditableProject} from './project-state.js';

export type PagePropertyEdit =
  | {type: 'title' | 'name' | 'master'; value: string}
  | {type: 'number' | 'width' | 'height'; value: number}
  | {type: 'bookmark'; value: 1 | 2 | 3 | undefined}
  | {type: 'move'; direction: -1 | 1}
  | {type: 'styles' | 'reading-order' | 'open-master' | 'apply-master' | 'new-master' | 'duplicate' | 'delete'};

type Page = EditableProject['pages'][number];
type Location = {report: EditableProject; index: number};
type PagePropertyControls = {
  current: () => Location | null;
  change: (edit: () => void, message?: string) => void;
  selectPage: (index: number) => void;
  clearSelection: () => void;
  openStyles: () => void;
  openReadingOrder: (page: Page) => void;
  openMaster: (id: string) => void;
  addMaster: () => void;
  duplicate: () => void;
};

export function pageProperties({current, change, selectPage, clearSelection, openStyles, openReadingOrder, openMaster,
  addMaster, duplicate}: PagePropertyControls) {
  const location = current();
  if (!location) return null;
  const {report, index} = location;
  const owner = report.pages[index];
  const masterId = owner.masterId;
  return {
    id: owner.id, title: report.title, firstPageNumber: report.firstPageNumber, name: owner.name,
    width: owner.width, height: owner.height, bookmark: owner.bookmark, masterId,
    masters: report.masters.map(({id, name}) => ({id, name})),
    canApplyMaster: !!masterId && report.pages.some(page => page.masterId !== masterId),
    canMoveUp: index > 0,
    canMoveDown: index + 1 < report.pages.length,
    canDelete: report.pages.length > 1,
    edit(command: PagePropertyEdit): string | undefined {
      const live = current();
      if (live?.report !== report || report.pages[live.index] !== owner) return;
      switch (command.type) {
        case 'title':
          change(() => { report.title = command.value; });
          break;
        case 'name':
          change(() => { owner.name = command.value; });
          break;
        case 'number':
          if (Number.isFinite(command.value))
            change(() => { report.firstPageNumber = Math.min(9999, Math.max(1, Math.round(command.value))); });
          break;
        case 'width':
        case 'height': {
          const apply = planPageResize(owner, command.type, command.value);
          if (!apply) return 'Bring margins and guides inside the new page dimensions first.';
          change(apply, 'Page size updated');
          break;
        }
        case 'bookmark':
          change(() => {
            if (command.value === undefined) delete owner.bookmark;
            else owner.bookmark = command.value;
          });
          break;
        case 'master':
          if (!command.value || report.masters.some(master => master.id === command.value)) change(() => {
            if (command.value) owner.masterId = command.value;
            else delete owner.masterId;
          });
          break;
        case 'styles':
          openStyles();
          break;
        case 'reading-order':
          openReadingOrder(owner);
          break;
        case 'open-master':
          if (owner.masterId) openMaster(owner.masterId);
          break;
        case 'apply-master': {
          const id = owner.masterId;
          if (id) change(() => {
            for (const page of report.pages) page.masterId = id;
          }, 'Master applied to all pages');
          break;
        }
        case 'new-master':
          addMaster();
          break;
        case 'duplicate':
          duplicate();
          break;
        case 'move': {
          const next = live.index + command.direction;
          if (next < 0 || next >= report.pages.length) break;
          change(() => {
            [report.pages[live.index], report.pages[next]] = [report.pages[next], owner];
            selectPage(next);
          }, 'Page moved');
          break;
        }
        case 'delete':
          if (report.pages.length > 1) change(() => {
            report.pages.splice(live.index, 1);
            selectPage(Math.min(live.index, report.pages.length - 1));
            clearSelection();
          }, 'Page deleted');
          break;
      }
    }
  };
}

export type PageProperties = NonNullable<ReturnType<typeof pageProperties>>;
