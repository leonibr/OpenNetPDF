import {cmd, rectCommands} from './scene.js';
import type {PhotoCommand, PhotoCrop, PhotoItem} from './photo-model.js';
import type {Rect} from './scene-model.js';

const q = (value: number) => Number(value.toFixed(6));
const clamp = (value: number) => Math.max(0, Math.min(1, value));
export const photoPositionLimit = 1_000_000;
export const minimumPhotoSize = .000001;

export function validPhotoPlacement(box: unknown): box is number[] {
  return Array.isArray(box) && box.length === 4 && box.every(value =>
    Number.isFinite(value) && Math.abs(value) <= photoPositionLimit)
    && box[2] >= minimumPhotoSize && box[3] >= minimumPhotoSize;
}

export function beginCrop(item: PhotoItem, image: PhotoCommand, clipBounds?: number[] | null): PhotoCrop {
  const [x,y,width,height] = image.values;
  const [left,bottom,right,top] = clipBounds || [x,y,x+width,y+height];
  const frame = [left,bottom,right,top].map(q);
  const excessX = width - (right - left), excessY = height - (top - bottom);
  const clip = item.commands.findIndex(command => command.op === 'clip');
  return {frame, aspect: q(width / height), fit: 'cover', zoom: 100,
    focusX: q(excessX > .001 ? clamp((left - x) / excessX) : .5),
    focusY: q(excessY > .001 ? clamp((y + height - top) / excessY) : .5),
    mask: clipBounds ? 'original' : 'rectangle',
    outline: clip < 0 ? [] : item.commands.slice(0, clip).filter(command =>
      command.op === 'move' || command.op === 'line' || command.op === 'curve' || command.op === 'close')};
}

export function rectangularCrop(crop: PhotoCrop) {
  if (crop.mask === 'rectangle') return true;
  if (crop.mask !== 'original') return false;
  const [left, bottom, right, top] = crop.frame;
  const outline = crop.outline;
  if (outline.length < 4 || outline.length > 6 || outline[0].op !== 'move') return false;
  let points = outline.at(-1)?.op === 'close' ? outline.slice(0, -1) : outline;
  if (points.length === 5 && points[0].values.every((value, axis) => value === points[4].values[axis]))
    points = points.slice(0, -1);
  if (points.length !== 4 || !points.slice(1).every(command => command.op === 'line')
    || new Set(points.map(command => command.values.join(','))).size !== 4) return false;
  return points.every(({values: [x, y]}, index) => {
    const [nextX, nextY] = points[(index + 1) % 4].values;
    return (x === left || x === right) && (y === bottom || y === top)
      && (x === nextX) !== (y === nextY);
  });
}

export function fillPhotoFrame(crop: PhotoCrop, view: Rect, pageHeight: number, aspect: number): PhotoCrop {
  const frame = [view.x, pageHeight - view.y - view.height, view.x + view.width, pageHeight - view.y].map(q);
  return {frame, aspect: q(aspect), fit: 'cover', zoom: 100, mask: 'rectangle', outline: [],
    focusX: crop.focusX, focusY: crop.focusY};
}

export function resizeCrop(crop: PhotoCrop, width: number, height: number) {
  const [left, bottom, right, top] = crop.frame;
  const scaleX = width / (right - left), scaleY = height / (top - bottom);
  crop.frame = [left, q(top - height), q(left + width), top];
  crop.outline = crop.outline.map(command => ({
    ...command, values: command.values.map((value, index) => index % 2 === 0
      ? q(left + (value - left) * scaleX)
      : q(top + (value - top) * scaleY))
  }));
}

export function cropImageBox(crop: PhotoCrop) {
  if (crop.placement) return crop.placement;
  const [left,bottom,right,top] = crop.frame;
  const frameW = right - left, frameH = top - bottom;
  const fit = crop.fit === 'contain' ? Math.min : Math.max;
  const h = fit(frameW / crop.aspect, frameH) * crop.zoom / 100;
  const w = h * crop.aspect;
  const x = left - (w - frameW) * crop.focusX;
  const y = top - h + (h - frameH) * crop.focusY;
  return [x, y, w, h].map(q);
}

export function moveCropImage(crop: PhotoCrop, [x, y, width, height]: number[], dx: number, dy: number) {
  if (crop.placement) {
    const moved = [q(x + dx), q(y + dy), width, height];
    if (validPhotoPlacement(moved)) crop.placement = moved;
    return;
  }
  const [left, bottom, right, top] = crop.frame;
  const slackX = width - (right - left), slackY = height - (top - bottom);
  if (Math.abs(slackX) > .001) crop.focusX = q(clamp((left - x - dx) / slackX));
  if (Math.abs(slackY) > .001) crop.focusY = q(clamp((y + dy + height - top) / slackY));
}

export function centerCropImage(crop: PhotoCrop) {
  if (crop.placement) {
    const [left, bottom, right, top] = crop.frame;
    const [, , width, height] = crop.placement;
    const centered = [q((left + right - width) / 2), q((bottom + top - height) / 2), width, height];
    if (validPhotoPlacement(centered)) crop.placement = centered;
  } else crop.focusX = crop.focusY = .5;
}

export function zoomCropImage(crop: PhotoCrop, zoom: number, box: number[]) {
  const [left, bottom, right, top] = crop.frame;
  const x = (left + right) / 2, y = (bottom + top) / 2;
  const u = clamp((x - box[0]) / box[2]), v = clamp((y - box[1]) / box[3]);
  crop.zoom = zoom;
  const next = cropImageBox(crop);
  moveCropImage(crop, next, x - u * next[2] - next[0], y - v * next[3] - next[1]);
}

export function applyCrop(item: PhotoItem, photo: string) {
  const crop = item.crop;
  if (!crop) throw Error('A photo crop needs a frame.');
  const alpha = item.commands.find(command => command.op === 'alpha');
  item.commands = [cmd('push'), ...(alpha ? [alpha] : []), ...maskCommands(crop),
    cmd('clip'), cmd('end'), cmd('image', cropImageBox(crop), photo), cmd('pop')];
}

export function maskCommands(crop: PhotoCrop) {
  const [left,bottom,right,top] = crop.frame;
  if (crop.mask === 'original' && crop.outline.length) return crop.outline;
  const shape = [];
  const width = right - left, height = top - bottom;
  if (crop.mask === 'ellipse') {
    for (let i = 0; i < 64; i++) {
      const t = 2 * Math.PI * i / 64;
      shape.push([left + width / 2 * (1 + Math.cos(t)), bottom + height / 2 * (1 + Math.sin(t))]);
    }
  } else if (crop.mask === 'arch') {
    const radius = Math.min(width / 2, height);
    shape.push([left,bottom], [right,bottom]);
    for (let i = 0; i <= 32; i++) {
      const t = Math.PI * i / 32;
      shape.push([left + width / 2 * (1 + Math.cos(t)), top - radius + radius * Math.sin(t)]);
    }
  } else return rectCommands(left,bottom,width,height).map(c => ({...c, values: c.values.map(q)}));
  return [...shape.map((point,i) => cmd(i ? 'line' : 'move', point.map(q))), cmd('close')];
}
