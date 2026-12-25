import {dataFieldFromDraft, maxDataFields, type DataText} from './data-text.js';
import {builtInCount} from './fonts.js';
import {
  createGraphicPlan, detachGraphicInstance, editGraphicDataField, graphicCanDelete, graphicCards,
  graphicPlacement, graphicSlotsPanel, graphicTextPattern, prepareGraphicSlot, setGraphicSlotExposure,
  svgArtworkPlacement, type GraphicLibraryState, type GraphicSlotEdit, type SvgImport
} from './graphic-authoring.js';
import {canExposeGraphicText, graphicSlots, maxGraphicSlots} from './graphic-slots.js';
import {type DataFieldConnection} from './paragraph-commands.js';
import {maxOutlineAnchors} from './path-geometry.js';
import type {EditableProject} from './project-state.js';
import type {Rect, SceneLayer, ScenePage, SharedGraphic} from './scene-model.js';

type Trail = {id: string; groups: string[]}[];
type GraphicScope = Parameters<typeof createGraphicPlan>[1];
type Location = {
  report: EditableProject;
  scope: GraphicScope;
  container: ScenePage | SceneLayer;
  trail: Trail;
  inMaster: boolean;
  revision: number;
  blocked: boolean;
};
type Slot = ReturnType<typeof graphicSlots>[number];
type Options = {
  current: () => Location;
  selection: () => readonly SceneLayer[];
  bounds: (id: string) => Rect | null;
  activeHeight: () => number;
  layer: (id: string) => SceneLayer | undefined;
  change: (apply: () => void, message: string) => void;
  replaceLayers: (items: SceneLayer[]) => void;
  select: (entry: SceneLayer) => void;
  add: (entry: SceneLayer) => void;
  showScope: (trail: Trail, groups: string[], tab: 'pages' | 'layers', entering: boolean) => void;
  preview: (graphic: SharedGraphic) => SVGSVGElement;
  openLibrary: (state: GraphicLibraryState) => void;
  closeLibrary: () => void;
  libraryOpen: () => boolean;
  openField: (connection: DataFieldConnection) => void;
  useSelectTool: () => void;
  feedback: (message: string) => void;
};

const errorMessage = (error: unknown) => error instanceof Error ? error.message : String(error);

export function graphicSession(options: Options) {
  const {current, change, feedback} = options;

  function create(entries: readonly SceneLayer[]) {
    const {report, scope} = current();
    try {
      const {graphic, instance, replacement} = createGraphicPlan(report, scope, entries,
        entry => options.bounds(entry.id), options.activeHeight());
      change(() => {
        options.replaceLayers(replacement);
        report.graphics.push(graphic);
        options.select(instance);
      }, 'Reusable graphic created');
    } catch (error) {
      feedback(errorMessage(error));
    }
  }

  function enter(id: string) {
    const {report, trail, scope} = current();
    if (!report.graphics.some(graphic => graphic.id === id)) return;
    const previous = trail.findIndex(frame => frame.id === id);
    const next = previous < 0 ? [...trail, {id, groups: [...scope.trail]}] : trail.slice(0, previous + 1);
    options.showScope(next, [], 'layers', true);
  }

  function leave() {
    const {trail, inMaster} = current();
    const frame = trail.at(-1);
    if (!frame) return;
    const next = trail.slice(0, -1), groups = [...frame.groups];
    options.showScope(next, groups, inMaster || next.length || groups.length ? 'layers' : 'pages', false);
  }

  function place(graphic: SharedGraphic) {
    const {report, scope, trail} = current();
    try {
      options.add(graphicPlacement(report, scope, graphic, trail.at(-1)?.id));
      return true;
    } catch (error) {
      feedback(errorMessage(error));
      return false;
    }
  }

  function detach(entry: SceneLayer, graphic: SharedGraphic) {
    const {report} = current();
    change(() => detachGraphicInstance(entry, graphic, report), 'Graphic detached as editable objects');
  }

  function showLibrary() {
    const {report, trail} = current();
    const cards = graphicCards(report, new Set(trail.map(frame => frame.id)), trail.at(-1)?.id, options.preview);
    options.openLibrary({
      cards,
      command(action, id) {
        const latest = current();
        if (latest.report !== report) return false;
        const graphic = report.graphics.find(candidate => candidate.id === id);
        if (!graphic) return false;
        if (action === 'place') return place(graphic);
        if (action === 'edit') {
          enter(id);
          return true;
        }
        if (action !== 'delete' || !graphicCanDelete(report, id, new Set(latest.trail.map(frame => frame.id)))) return false;
        change(() => { report.graphics = report.graphics.filter(candidate => candidate.id !== id); }, 'Unused graphic removed');
        showLibrary();
        return true;
      }
    });
  }

  async function importSvg({read, finish}: SvgImport) {
    const {report, scope, container, revision} = current();
    try {
      const source = await read();
      const latest = current();
      if (latest.report !== report || latest.scope.owner !== scope.owner || latest.container !== container
        || latest.revision !== revision || !options.libraryOpen()) {
        finish();
        return;
      }
      const artwork = svgArtworkPlacement(report, latest.scope, source, options.activeHeight(), maxOutlineAnchors);
      options.closeLibrary();
      change(() => {
        latest.scope.items.push(artwork);
        options.select(artwork);
      }, 'SVG artwork placed');
      options.useSelectTool();
      finish();
    } catch (error) {
      finish(errorMessage(error) || 'The SVG could not be imported.');
    }
  }

  function slots(entry: SceneLayer | null) {
    const {report, trail} = current();
    return graphicSlotsPanel(report, entry, trail.length > 0, maxDataFields);
  }

  function updateSlot(report: EditableProject, entry: SceneLayer, slots: readonly Slot[],
    slot: Slot, replacement: DataText | string | null, message: string) {
    const values = prepareGraphicSlot(report, entry, slots, slot, replacement);
    change(() => {
      if (values) entry.graphicText = values;
      else delete entry.graphicText;
    }, message);
  }

  function openField(location: Location, entry: SceneLayer, slots: readonly Slot[], slot: Slot,
    {id, selection}: Extract<GraphicSlotEdit, {field: unknown}>['field']) {
    const {report, container, revision} = location;
    if (!Object.keys(report.tables).length) return;
    const previous = entry.graphicText?.[slot.textSlotId];
    const data = typeof previous === 'object' && previous?.fields ? previous : {source: '', fields: []};
    const field = data.fields.find(candidate => candidate.id === id);
    if (id !== undefined && !field) return;
    options.openField({
      tables: report.tables, field, previewRow: 0,
      apply(binding) {
        const latest = current();
        if (latest.report !== report || latest.container !== container || latest.revision !== revision
          || options.layer(entry.id) !== entry || entry.graphicText?.[slot.textSlotId] !== previous)
          throw Error('The selected placement changed. Reopen its data field.');
        const value = dataFieldFromDraft(binding, 1, builtInCount + report.fonts.length);
        if (!value || value.kind === 'record') throw Error('Choose a valid data field for the graphic placement.');
        updateSlot(report, entry, slots, slot, editGraphicDataField(data, field, value, selection),
          field ? 'Placement data field updated' : 'Placement text linked to data');
      }
    });
  }

  function editSlot(entryId: string, edit: GraphicSlotEdit) {
    const location = current(), {report, trail} = location;
    const [entry, extra] = options.selection();
    if (location.blocked || extra || entry?.id !== entryId || entry.locked) return;
    if ('exposed' in edit) {
      const owner = report.graphics.find(graphic => graphic.id === trail.at(-1)?.id);
      if (!owner || !canExposeGraphicText(entry) || edit.exposed === Boolean(entry.textSlotId)) return;
      if (edit.exposed && graphicSlots(owner).length >= maxGraphicSlots) {
        feedback('A reusable graphic supports up to ' + maxGraphicSlots + ' text slots.');
        return;
      }
      change(() => setGraphicSlotExposure(entry, owner, report, edit.exposed), edit.exposed ? 'Text slot exposed' : 'Text slot removed');
      return;
    }

    const graphic = report.graphics.find(candidate => candidate.id === entry.graphicId);
    if (!graphic) return;
    const slots = graphicSlots(graphic), slot = slots.find(candidate => candidate.textSlotId === edit.slotId);
    if (!slot) return;
    if ('field' in edit) {
      openField(location, entry, slots, slot, edit.field);
      return;
    }
    try {
      if ('pattern' in edit) {
        const previous = entry.graphicText?.[slot.textSlotId];
        if (typeof previous !== 'object' || !previous?.fields) return;
        updateSlot(report, entry, slots, slot, graphicTextPattern(edit.pattern, previous.fields), 'Placement text pattern updated');
      } else {
        const text = edit.value === null ? null : edit.value.normalize('NFC');
        updateSlot(report, entry, slots, slot, text, text === null ? 'Shared graphic text restored' : 'Placement text updated');
      }
    } catch (error) {
      feedback(errorMessage(error));
    }
  }

  return {create, enter, leave, detach, showLibrary, importSvg, slots, editSlot};
}
