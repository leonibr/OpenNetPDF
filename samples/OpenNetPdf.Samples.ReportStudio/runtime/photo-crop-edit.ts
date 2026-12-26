import {beginCrop, centerCropImage, cropImageBox, maskCommands, moveCropImage, resizeCrop, zoomCropImage} from './crop.js';
import {svg} from './scene.js';

const photoCommands = new Set(['push', 'pop', 'alpha', 'move', 'line', 'curve', 'close', 'clip', 'end', 'image']);
const pathOperations: Record<string, string> = {move: 'M', line: 'L', curve: 'C', close: 'Z'};
import type {PhotoCommand, PhotoCrop, PhotoItem} from './photo-model.js';

type CropNode = {outer: SVGGraphicsElement; clipBounds?: number[] | null};
type CropModel = {overlay: SVGGraphicsElement};
type CropPan = {id: number; inverse: DOMMatrixReadOnly; box: number[]; focusX: number; focusY: number;
  placement?: number[]; point: DOMPointReadOnly};
type CropDraft = {entry: PhotoItem; crop: PhotoCrop; original: PhotoCrop; image: PhotoCommand; showOutside: boolean; pan: CropPan | null};

export type CropPanelState =
  | {mode: 'live'; id: string; zoom: number; canZoom: boolean; changed: boolean; showOutside: boolean}
  | {mode: 'frame'; id: string; width: number; height: number; mask: string; hasOutline: boolean;
    canZoom: boolean; fit: PhotoCrop['fit']; zoom: number; focusX: number; focusY: number};
type LiveCropEdit = {kind: 'zoom'; value: number} | {kind: 'show-outside'; value: boolean} | {kind: 'center' | 'apply' | 'cancel'};
type FrameCropEdit = {kind: 'width' | 'height' | 'zoom' | 'focus-x' | 'focus-y'; value: number}
  | {kind: 'mask'; value: string} | {kind: 'fit'; value: PhotoCrop['fit']};
export type CropPanelCommand = {id: string} & ({mode: 'live'} & LiveCropEdit | {mode: 'frame'} & FrameCropEdit);

const round = (value: number) => Number(value.toFixed(6));
const bounded = (value: number, min: number, max: number) => Math.max(min, Math.min(max, value));
let sequence = 0;

function recordedZoom([left, bottom, right, top]: number[], [, , width, height]: number[]) {
  return Math.max(100, Number((100 * Math.min(width / (right - left), height / (top - bottom))).toFixed(6)));
}

export function editableCrop(entry: PhotoItem, node: CropNode | undefined) {
  if (entry.kind !== 'image' || entry.locked || !node || !entry.commands.every(command => photoCommands.has(command.op))) return null;
  const images = entry.commands.filter(command => command.op === 'image');
  const clips = entry.commands.filter(command => command.op === 'clip');
  if (images.length !== 1 || clips.length > 1) return null;
  const image = images[0];
  if (entry.crop || !clips.length) return image;
  if (!node.clipBounds || recordedZoom(node.clipBounds, image.values) > 500) return null;
  const [left, bottom, right, top] = node.clipBounds;
  const [x, y, width, height] = image.values;
  return x <= left + .002 && y <= bottom + .002 && x + width >= right - .002 && y + height >= top - .002 ? image : null;
}

export function cropDraft(entry: PhotoItem, node: CropNode, image: PhotoCommand): CropDraft {
  const crop = entry.crop ? structuredClone(entry.crop) : beginCrop(entry, image, node.clipBounds);
  if (!entry.crop && node.clipBounds) crop.zoom = recordedZoom(crop.frame, image.values);
  return {entry, crop, original: {...crop}, image, showOutside: true, pan: null};
}

export function hasCropEdit({crop, original}: CropDraft) {
  if (crop.placement) return crop.placement.some((value, index) => value !== original.placement?.[index]);
  return crop.zoom !== original.zoom || crop.focusX !== original.focusX || crop.focusY !== original.focusY;
}

export function cropDraftBox(draft: CropDraft) {
  return hasCropEdit(draft) ? cropImageBox(draft.crop) : draft.image.values;
}

export function cropScreenMatrix(node: CropNode, height: number) {
  const matrix = node.outer.getScreenCTM();
  if (!matrix) throw Error('The photo is outside the visible page.');
  return matrix.translate(0, height).flipY();
}

export function mountCropPreview(session: CropDraft, node: CropNode, model: CropModel, height: number) {
  const image = node.outer.querySelector('image');
  const overlayMatrix = model.overlay.getScreenCTM();
  if (!image || !overlayMatrix) throw Error('The photo crop preview is unavailable.');
  const matrix = overlayMatrix.inverse().multiply(cropScreenMatrix(node, height));
  const overlay = svg('g', {transform: 'matrix(' + [matrix.a, matrix.b, matrix.c, matrix.d, matrix.e, matrix.f].join(' ') + ')',
    class: 'crop-view', 'aria-hidden': 'true'});
  const id = 'crop-veil-' + ++sequence;
  const {crop} = session;
  const [left, bottom, right, top] = crop.frame;
  const path = maskCommands(crop).map(({op, values}) => pathOperations[op] + values.join(' ')).join(' ');
  const mask = svg('mask', {id, maskUnits: 'userSpaceOnUse'});
  const maskArea = svg('rect', {fill: 'white'});
  mask.append(maskArea, svg('path', {d: path, fill: 'black'}));
  const source = svg('image', {href: image.href.baseVal, preserveAspectRatio: 'none', class: 'crop-outside'});
  const outside = svg('g', {mask: 'url(#' + id + ')'});
  outside.append(source);
  const edge = svg('rect', {class: 'crop-source-edge'});
  overlay.append(mask, outside, edge, svg('path', {d: path, class: 'crop-aperture'}));
  const hit = svg('rect', {fill: 'transparent', class: 'crop-pan-area', 'data-crop-pan': ''});
  overlay.append(hit);
  model.overlay.append(overlay);

  return () => {
    const [x, y, width, height] = cropDraftBox(session);
    for (const photo of [image, source]) {
      photo.setAttribute('transform', 'translate(' + x + ' ' + (y + height) + ') scale(1 -1)');
      photo.setAttribute('width', String(width));
      photo.setAttribute('height', String(height));
    }
    const bounds = {x, y, width, height};
    for (const element of [mask, maskArea, edge]) {
      for (const [key, value] of Object.entries(bounds)) element.setAttribute(key, String(value));
    }
    outside.style.display = edge.style.display = session.showOutside ? '' : 'none';
    const hitX = session.showOutside ? Math.min(x, left) : left;
    const hitY = session.showOutside ? Math.min(y, bottom) : bottom;
    hit.setAttribute('x', String(hitX));
    hit.setAttribute('y', String(hitY));
    hit.setAttribute('width', String((session.showOutside ? Math.max(x + width, right) : right) - hitX));
    hit.setAttribute('height', String((session.showOutside ? Math.max(y + height, top) : top) - hitY));
  };
}

export function liveCropPanel(draft: CropDraft): CropPanelState {
  return {mode: 'live', id: draft.entry.id, zoom: Math.round(draft.crop.zoom), canZoom: !draft.crop.placement,
    changed: hasCropEdit(draft), showOutside: draft.showOutside};
}

function frameSize(crop: PhotoCrop) {
  const [left, bottom, right, top] = crop.frame;
  return {width: round(right - left), height: round(top - bottom)};
}

export function frameCropPanel(entry: PhotoItem | undefined): CropPanelState | null {
  const crop = entry?.crop;
  if (!entry || entry.locked || !crop || !entry.commands.some(command => command.op === 'image')) return null;
  return {mode: 'frame', id: entry.id, ...frameSize(crop), mask: crop.mask, hasOutline: crop.outline.length > 0,
    canZoom: !crop.placement, fit: crop.fit, zoom: crop.zoom,
    focusX: Number((crop.focusX * 100).toFixed(2)), focusY: Number((crop.focusY * 100).toFixed(2))};
}

export function changeLiveCrop(draft: CropDraft, edit: LiveCropEdit) {
  if (edit.kind === 'zoom' && !draft.crop.placement && Number.isFinite(edit.value))
    zoomCropImage(draft.crop, bounded(edit.value, 100, 500), cropDraftBox(draft));
  else if (edit.kind === 'show-outside') draft.showOutside = edit.value;
  else if (edit.kind === 'center') centerCropImage(draft.crop);
}

export function changeFrameCrop(crop: PhotoCrop, edit: FrameCropEdit) {
  if (edit.kind === 'mask') {
    if (!['rectangle', 'ellipse', 'arch'].includes(edit.value) && !(edit.value === 'original' && crop.outline.length)) return false;
    crop.mask = edit.value;
    return true;
  }
  if (edit.kind === 'fit') {
    if (crop.placement || (edit.value !== 'cover' && edit.value !== 'contain')) return false;
    crop.fit = edit.value;
    return true;
  }
  if (!Number.isFinite(edit.value)) return false;
  if (edit.kind === 'width' || edit.kind === 'height') {
    const size = {...frameSize(crop), [edit.kind]: bounded(edit.value, 4, 2880)};
    resizeCrop(crop, size.width, size.height);
  } else {
    if (crop.placement) return false;
    if (edit.kind === 'zoom') crop.zoom = bounded(edit.value, 100, 500);
    else if (edit.kind === 'focus-x') crop.focusX = round(bounded(edit.value / 100, 0, 1));
    else crop.focusY = round(bounded(edit.value / 100, 0, 1));
  }
  return true;
}

export function beginCropPan(draft: CropDraft, event: PointerEvent, inverse: DOMMatrixReadOnly, capture: HTMLElement) {
  draft.pan = {id: event.pointerId, inverse, box: cropDraftBox(draft),
    focusX: draft.crop.focusX, focusY: draft.crop.focusY, placement: draft.crop.placement,
    point: new DOMPoint(event.clientX, event.clientY).matrixTransform(inverse)};
  capture.setPointerCapture(event.pointerId);
  capture.classList.add('crop-panning');
}

export function finishCropPan(draft: CropDraft, capture: HTMLElement, cancel: boolean) {
  const pan = draft.pan;
  if (!pan) return false;
  draft.pan = null;
  capture.classList.remove('crop-panning');
  if (capture.hasPointerCapture(pan.id)) capture.releasePointerCapture(pan.id);
  if (cancel) {
    draft.crop.focusX = pan.focusX;
    draft.crop.focusY = pan.focusY;
    if (pan.placement) draft.crop.placement = pan.placement;
  }
  return cancel;
}

export function moveCropPan(draft: CropDraft, event: PointerEvent) {
  const pan = draft.pan;
  if (pan?.id !== event.pointerId) return false;
  const at = new DOMPoint(event.clientX, event.clientY).matrixTransform(pan.inverse);
  moveCropImage(draft.crop, pan.box, at.x - pan.point.x, at.y - pan.point.y);
  return true;
}

export function nudgeCrop(draft: CropDraft, x: number, y: number, inverse: DOMMatrixReadOnly) {
  const delta = new DOMPoint(x, y, 0, 0).matrixTransform(inverse);
  moveCropImage(draft.crop, cropDraftBox(draft), delta.x, delta.y);
}
