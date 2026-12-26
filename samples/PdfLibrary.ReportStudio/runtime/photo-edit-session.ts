import {applyCrop, beginCrop, cropImageBox, fillPhotoFrame, minimumPhotoSize, photoPositionLimit, rectangularCrop, validPhotoPlacement} from './crop.js';
import {layerHidden} from './layer-visibility.js';
import {pageBleed, pageView} from './page-layout.js';
import {photoDimensions, photoUrl} from './photo-assets.js';
import {beginCropPan, changeFrameCrop, changeLiveCrop, cropDraft, cropScreenMatrix, editableCrop, finishCropPan,
  frameCropPanel, hasCropEdit, liveCropPanel, mountCropPreview, moveCropPan, nudgeCrop,
  type CropPanelCommand, type CropPanelState} from './photo-crop-edit.js';
import type {EditableProject} from './project-state.js';
import {previewRecordPhoto} from './record-photos.js';
import type {renderPage} from './scene.js';
import type {Rect, SceneLayer, ScenePage} from './scene-model.js';

type Drawing = Pick<ReturnType<typeof renderPage>, 'overlay' | 'nodes'>;
type Draft = ReturnType<typeof cropDraft> & {entry: SceneLayer; owner: ScenePage; paint?: () => void};
export type PhotoPlacementState = {
  id: string; position: Rect | null; cropped: boolean; limit: number; minimum: number; canFillPage: boolean; hasBleed: boolean;
};
type PlacementEdit = {id: string; target?: 'trim' | 'bleed'; enabled?: boolean; key?: keyof Rect; value?: number};
type Location = {
  report: EditableProject;
  owner: ScenePage;
  selection: readonly SceneLayer[];
  drawing: Drawing;
  revision: number;
  inDefinition: boolean;
  inGroup: boolean;
  previewLinks: boolean;
  dragging: boolean;
  guideActive: boolean;
  guideSelected: boolean;
};
type Options = {
  paper: HTMLElement;
  current: () => Location | null;
  layer: (id: string) => SceneLayer | undefined;
  layerHeight: (entry: SceneLayer) => number;
  recordRow: (owner: ScenePage) => number;
  refreshPhoto: () => void;
  prepareCrop: () => void;
  change: (apply: () => void, message: string) => void;
  render: () => void;
  repaintSelection: () => void;
  showCropInspector: () => void;
  presentCrop: (state: CropPanelState | null) => void;
  showLayoutGuides: () => void;
  focusViewport: () => void;
  feedback: (message: string) => void;
};

const round = (value: number) => Number(value.toFixed(6));

function placementPosition([x, bottom, width, height]: number[], layer: number): Rect {
  return {x, y: round(layer - bottom - height), width, height};
}

function pagePhotoCrop(entry: SceneLayer, location: Location) {
  if (entry.kind !== 'image' || entry.basis || entry.rotation % 360 !== 0 || entry.scaleX <= 0 || entry.scaleY <= 0
    || entry.children?.length || location.inDefinition || location.inGroup || location.previewLinks
    || layerHidden(entry, location.report.tables)) return null;
  const node = location.drawing.nodes.get(entry.id);
  const photo = editableCrop(entry, node);
  if (!node || !photo?.text) return null;
  const crop = entry.crop ?? beginCrop(entry, photo, node.clipBounds);
  return rectangularCrop(crop) ? {photo, crop} : null;
}

export function photoEditSession(options: Options) {
  const {current, change, feedback} = options;
  let draft: Draft | null = null;

  function selection(id: string) {
    const location = current();
    const [entry, extra] = location?.selection ?? [];
    return location && entry?.id === id && !extra && !entry.locked ? {entry, location} : null;
  }

  function panelState(entry: SceneLayer | undefined | null, canArrange: boolean) {
    const location = current();
    const crop = draft ? liveCropPanel(draft) : canArrange ? frameCropPanel(entry ?? undefined) : null;
    if (!location || !canArrange || !entry || entry.locked) return {crop, photo: null, placement: null};
    const photo = entry.commands.some(command => command.op === 'image') ? {
      id: entry.id, canEditCrop: Boolean(editableCrop(entry, location.drawing.nodes.get(entry.id))),
      canAddCrop: !entry.crop && entry.kind === 'image'
    } : null;
    const placed = entry.kind === 'image' ? entry.crop : undefined;
    const canFillPage = Boolean(pagePhotoCrop(entry, location));
    const placement: PhotoPlacementState | null = placed || canFillPage ? {
      id: entry.id, position: placed?.placement ? placementPosition(placed.placement, options.layerHeight(entry)) : null,
      cropped: Boolean(placed), limit: photoPositionLimit, minimum: minimumPhotoSize, canFillPage,
      hasBleed: Object.values(pageBleed(location.owner)).some(value => value > 0)
    } : null;
    return {crop, photo, placement};
  }

  async function fillPage(entry: SceneLayer, location: Location, target: 'trim' | 'bleed') {
    const placement = pagePhotoCrop(entry, location);
    if (!placement) return;
    const {photo, crop} = placement, key = photo.text;
    if (!key) return;
    const {report, owner, revision} = location;
    const source = await photoDimensions(photoUrl(report.images, key)).catch(() => null);
    const latest = selection(entry.id);
    if (!latest || latest.entry !== entry || latest.location.report !== report || latest.location.owner !== owner
      || latest.location.revision !== revision || latest.location.dragging || latest.location.guideActive
      || latest.location.guideSelected || latest.location.previewLinks || draft || !entry.commands.includes(photo)
      || photo.text !== key) return;
    if (!source) {
      feedback('The photo could not be opened.');
      return;
    }
    const view = pageView(owner, target === 'bleed');
    const filled = fillPhotoFrame(crop, view, owner.height, source.width / source.height);
    if (!validPhotoPlacement(cropImageBox(filled))) {
      feedback('This photo’s proportions are outside the supported range for the page frame.');
      return;
    }
    change(() => {
      Object.assign(entry, {x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, crop: filled});
      delete entry.sourceHeight;
      if (entry.link) Object.assign(entry.link, view);
      applyCrop(entry, key);
      if (target === 'bleed') options.showLayoutGuides();
    }, target === 'bleed' ? 'Photo fills page bleed' : 'Photo fills page trim');
  }

  function place(edit: PlacementEdit) {
    const selected = selection(edit.id);
    if (!selected || draft || selected.entry.kind !== 'image') return;
    const {entry, location} = selected;
    if (edit.target === 'trim' || edit.target === 'bleed') {
      void fillPage(entry, location, edit.target);
      return;
    }
    const crop = entry.crop, image = entry.commands.find(command => command.op === 'image');
    const key = image?.text;
    if (!crop || !image || !key) return;
    let next: number[] | undefined;
    if (edit.enabled === true) next = image.values.slice();
    else if (edit.enabled !== false && crop.placement) {
      const height = options.layerHeight(entry);
      const position = placementPosition(crop.placement, height);
      if (!edit.key || !Object.hasOwn(position, edit.key) || edit.value == null || !Number.isFinite(edit.value)) return;
      position[edit.key] = edit.value;
      next = [position.x, height - position.y - position.height, position.width, position.height].map(round);
    } else if (edit.enabled !== false) return;
    if (next && !validPhotoPlacement(next)) {
      feedback('Photo placement is outside the supported point range.');
      return;
    }
    change(() => {
      if (next) crop.placement = next;
      else delete crop.placement;
      applyCrop(entry, key);
    }, 'Photo placement updated');
  }

  function open(entry: SceneLayer) {
    const location = current();
    if (!location || draft || location.dragging || location.guideActive) return;
    const {owner, report} = location;
    const node = location.drawing.nodes.get(entry.id);
    const preview = entry.recordPhoto ? previewRecordPhoto(report, owner, entry, options.recordRow(owner), options.refreshPhoto) : entry;
    const image = editableCrop(preview, node);
    if (!node || !image) return;
    options.prepareCrop();
    draft = {...cropDraft(preview, node, image), entry, owner};
    options.showCropInspector();
    options.repaintSelection();
    options.focusViewport();
  }

  function refresh() {
    draft?.paint?.();
    if (draft) options.presentCrop(liveCropPanel(draft));
  }

  function clear() {
    if (!draft) return;
    const active = draft;
    draft = null;
    finishCropPan(active, options.paper, false);
  }

  function reconcile() {
    const location = current();
    if (draft && (!location || draft.owner !== location.owner || !location.selection.includes(draft.entry)
      || options.layer(draft.entry.id) !== draft.entry)) clear();
  }

  function close(apply: boolean) {
    const active = draft;
    if (!active) return;
    clear();
    const key = active.entry.commands.find(command => command.op === 'image')?.text;
    if (apply && key && hasCropEdit(active)) {
      change(() => {
        if (active.entry.recordPhoto && active.entry.crop) active.crop.aspect = active.entry.crop.aspect;
        active.entry.crop = active.crop;
        applyCrop(active.entry, key);
      }, 'Photo crop applied');
    } else {
      options.render();
      feedback(apply ? 'Photo crop unchanged' : 'Photo crop canceled');
    }
    options.focusViewport();
  }

  function edit(command: CropPanelCommand) {
    if (command.mode === 'live') {
      if (draft?.entry.id !== command.id) return;
      if (command.kind === 'apply' || command.kind === 'cancel') close(command.kind === 'apply');
      else {
        changeLiveCrop(draft, command);
        refresh();
      }
      return;
    }
    if (draft) return;
    const entry = selection(command.id)?.entry;
    if (!entry?.crop) return;
    const key = entry.commands.find(part => part.op === 'image')?.text;
    if (!key) return;
    const crop = structuredClone(entry.crop);
    if (!changeFrameCrop(crop, command)) return;
    change(() => {
      entry.crop = crop;
      applyCrop(entry, key);
    }, command.kind === 'width' || command.kind === 'height' ? 'Crop frame resized' : 'Photo crop updated');
  }

  function paint() {
    const location = current();
    if (!draft || !location) return;
    const node = location.drawing.nodes.get(draft.entry.id);
    if (!node) return;
    draft.paint = mountCropPreview(draft, node, location.drawing, options.layerHeight(draft.entry));
    draft.paint();
  }

  function pointerMatrix(active: Draft) {
    const node = current()?.drawing.nodes.get(active.entry.id);
    if (!node?.outer.getScreenCTM()) return null;
    return cropScreenMatrix(node, options.layerHeight(active.entry)).inverse();
  }

  function beginPan(event: PointerEvent) {
    if (!draft || event.button !== 0 || draft.pan || !(event.target instanceof Element)
      || !event.target.closest('[data-crop-pan]')) return;
    const inverse = pointerMatrix(draft);
    if (!inverse) return;
    event.preventDefault();
    options.focusViewport();
    beginCropPan(draft, event, inverse, options.paper);
  }

  function endPan(cancel = false) {
    if (draft && finishCropPan(draft, options.paper, cancel)) refresh();
  }

  function movePan(event: PointerEvent) {
    if (draft && moveCropPan(draft, event)) refresh();
  }

  function nudge(x: number, y: number) {
    if (!draft) return;
    const inverse = pointerMatrix(draft);
    if (!inverse) return;
    nudgeCrop(draft, x, y, inverse);
    refresh();
  }

  return {get draft() { return draft; }, panelState, open, clear, reconcile, close, paint, edit, place, beginPan, endPan, movePan, nudge};
}
