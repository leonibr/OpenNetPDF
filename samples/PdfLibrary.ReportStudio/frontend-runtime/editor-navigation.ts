import {layerHidden} from './layer-visibility.js';
import type {NavigatorTab} from './navigator.js';
import {duplicatePage, emptyPage, organizePages, type PageOrganizerSession} from './page-authoring.js';
import {projectPageIndex, type EditableProject, type snapshotProject} from './project-state.js';
import type {SceneLayer, ScenePage, SharedGraphic} from './scene-model.js';
import {maxReportPages} from './template-pagination.js';

type EditorLocation = Parameters<typeof snapshotProject>[1];
type Group = SceneLayer & {children: SceneLayer[]};
type LayerContainer = ScenePage | Group;
export type ReportTarget = {entry: Pick<SceneLayer, 'id'>; trail: readonly string[]; owner: Pick<ScenePage, 'name'>};
type Options = {
  report: () => EditableProject;
  viewport: HTMLElement;
  paper: HTMLElement;
  facing: () => {index: number} | null;
  selection: () => ReadonlySet<string>;
  select: (ids: readonly string[]) => void;
  render: () => void;
  save: () => void;
  change: (apply: () => void, message: string) => void;
  cancelGestures: () => void;
  clearLink: () => void;
  isLinking: () => boolean;
  useSelectTool: () => void;
  setLinkPreview: (on: boolean) => void;
  feedback: (message: string) => void;
  thumbnail: (page: ScenePage, index: number, report: EditableProject) => SVGSVGElement;
  showOrganizer: (session: PageOrganizerSession) => void;
};

export function editorNavigation(options: Options) {
  const {viewport, paper} = options;
  const location: EditorLocation & {tab: NavigatorTab} = {
    pageIndex: 0, activeMasterId: null, activeGuideId: null, groupTrail: [], graphicTrail: [], tab: 'pages'
  };

  const activeMaster = () => options.report().masters.find(entry => entry.id === location.activeMasterId);
  const activeGraphic = () => options.report().graphics.find(entry => entry.id === location.graphicTrail.at(-1)?.id);
  const inGraphic = () => location.graphicTrail.length > 0;
  const inMaster = () => location.activeMasterId !== null && !inGraphic();
  const inDefinition = () => inMaster() || inGraphic();
  const inMasterStack = () => inMaster() && location.groupTrail.length === 0;
  const page = () => activeGraphic() ?? activeMaster() ?? options.report().pages[location.pageIndex];

  function scopedGroups() {
    const path: Group[] = [];
    const {tables} = options.report();
    let items = page().items;
    for (const id of location.groupTrail) {
      const group = items.find(entry => entry.id === id);
      if (!group?.children || group.locked || layerHidden(group, tables)) break;
      path.push(group as Group);
      items = group.children;
    }
    return path;
  }

  const activeGroup = () => scopedGroups().at(-1);
  const layerContainer = (): LayerContainer => activeGroup() ?? page();
  const layerItems = (container = layerContainer()) => 'items' in container ? container.items : container.children;
  const activeHeight = () => scopedGroups().reduce((height, group) => group.sourceHeight ?? height, page().height);
  const layerHeight = (entry: SceneLayer) => entry.sourceHeight ?? activeHeight();
  const item = (id?: string) => layerItems().find(entry => entry.id === id);
  const selectedItems = () => {
    const selected = options.selection();
    return layerItems().filter(entry => selected.has(entry.id));
  };

  function setLayerItems(items: SceneLayer[], container = layerContainer()) {
    if ('items' in container) container.items = items;
    else container.children = items;
  }

  function snapshotLocation(): EditorLocation {
    const {pageIndex, activeMasterId, activeGuideId, groupTrail, graphicTrail} = location;
    return {pageIndex, activeMasterId, activeGuideId, groupTrail, graphicTrail};
  }

  function restore(snapshot: EditorLocation) {
    const {pageIndex, activeMasterId, activeGuideId, groupTrail, graphicTrail} = snapshot;
    Object.assign(location, {pageIndex, activeMasterId, activeGuideId, groupTrail, graphicTrail});
  }

  function reset(index: number) {
    restore({pageIndex: projectPageIndex(options.report(), index), activeMasterId: null,
      activeGuideId: null, groupTrail: [], graphicTrail: []});
  }

  function revealActiveInSpread() {
    const visible = viewport.getBoundingClientRect(), box = paper.getBoundingClientRect();
    if (box.left < visible.left || box.right > visible.right) viewport.scrollLeft += box.left - visible.left - 20;
  }

  function activatePage(index: number, {focusPage = false} = {}) {
    if (!Number.isInteger(index) || !options.report().pages[index]) return;
    const keepScroll = index === options.facing()?.index;
    const previousScroll = {left: viewport.scrollLeft, top: viewport.scrollTop};
    options.cancelGestures();
    reset(index);
    options.select([]);
    options.render();
    viewport.scrollTo(keepScroll ? previousScroll : {left: 0, top: 0});
    if (!keepScroll && options.facing()) revealActiveInSpread();
    if (focusPage) {
      paper.tabIndex = -1;
      paper.focus({preventScroll: true});
    }
    options.save();
    options.feedback(options.isLinking() ? 'Select a text frame to complete the link.' : 'Page ' + (index + 1));
  }

  function selectLayers(ids: readonly string[]) {
    location.tab = 'layers';
    options.clearLink();
    options.select(ids);
    options.useSelectTool();
    options.render();
  }

  function editMaster(id: string) {
    if (!options.report().masters.some(master => master.id === id)) return;
    options.cancelGestures();
    reset(location.pageIndex);
    location.activeMasterId = id;
    selectLayers([]);
    viewport.scrollTo(0, 0);
  }

  function addMaster() {
    const {masters} = options.report();
    if (masters.length >= 24) return;
    const {width} = page(), height = activeHeight();
    const id = crypto.randomUUID();
    let number = masters.length + 1;
    while (masters.some(entry => entry.name === 'Master ' + number)) number++;
    options.change(() => {
      masters.push({id, name: 'Master ' + number, width, height, items: []});
      editMaster(id);
    }, 'Master created');
  }

  function returnToPage() {
    location.tab = 'pages';
    activatePage(location.pageIndex);
  }

  function deleteMaster(master: SharedGraphic) {
    const report = options.report();
    if (!report.masters.includes(master)) return;
    options.change(() => {
      for (const entry of report.pages)
        if (entry.masterId === master.id) delete entry.masterId;
      report.masters = report.masters.filter(entry => entry !== master);
      reset(location.pageIndex);
      location.tab = 'masters';
      options.select([]);
    }, 'Master removed from the report');
  }

  function editGroup(entry?: SceneLayer) {
    if (!entry?.children || entry.locked || layerHidden(entry, options.report().tables) || item(entry.id) !== entry) return;
    location.activeGuideId = null;
    location.groupTrail.push(entry.id);
    options.setLinkPreview(false);
    selectLayers([]);
    options.feedback('Editing ' + entry.name);
  }

  function exitGroup() {
    const id = location.groupTrail.pop();
    selectLayers(id && item(id) ? [id] : []);
    const parent = activeGroup();
    options.feedback(parent ? 'Editing ' + parent.name : 'Group editing finished');
  }

  function reveal({entry, trail, owner}: ReportTarget) {
    const {pages, masters, graphics} = options.report();
    const index = pages.findIndex(page => page === owner);
    const master = masters.find(candidate => candidate === owner);
    const graphic = graphics.find(candidate => candidate === owner);
    if (index === -1 && !master && !graphic) return false;
    if (index !== -1) location.pageIndex = index;
    location.activeMasterId = master?.id ?? null;
    location.graphicTrail = graphic ? [{id: graphic.id, groups: []}] : [];
    location.groupTrail = [...trail];
    location.activeGuideId = null;
    location.tab = inDefinition() || trail.length ? 'layers' : 'pages';
    options.setLinkPreview(false);
    options.clearLink();
    options.select([]);
    options.useSelectTool();
    options.select([entry.id]);
    return true;
  }

  function addPage(duplicate: boolean) {
    const report = options.report(), owner = report.pages[location.pageIndex];
    if (!owner || inDefinition() || activeGroup()) return;
    if (report.pages.length >= maxReportPages) {
      options.feedback('The report already has ' + maxReportPages + ' pages.');
      return;
    }
    options.change(() => {
      const newPage = duplicate ? duplicatePage(report, owner) : emptyPage(owner, 'Untitled page');
      report.pages.splice(++location.pageIndex, 0, newPage);
      location.activeGuideId = null;
      options.select([]);
    }, duplicate ? 'Page duplicated' : 'Page added');
  }

  function openOrganizer() {
    options.showOrganizer(organizePages({
      current: () => ({report: options.report(), pageIndex: location.pageIndex}),
      thumbnail: options.thumbnail,
      commit: (edit, message) => options.change(() => {location.pageIndex = edit();}, message),
      reject: options.feedback
    }));
  }

  return {
    location, snapshotLocation, restore, reset, activeMaster, activeGraphic, inMaster, inGraphic, inDefinition, inMasterStack,
    page, scopedGroups, activeGroup, layerContainer, layerItems, activeHeight, layerHeight, item, selectedItems, setLayerItems,
    activatePage, revealActiveInSpread, editMaster, addMaster, returnToPage, deleteMaster, editGroup, exitGroup, reveal, addPage, openOrganizer
  };
}
