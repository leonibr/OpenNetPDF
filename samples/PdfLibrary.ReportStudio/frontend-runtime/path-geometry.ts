import type {Point} from './scene-model.js';
import type {VectorShape} from './vector-model.js';
import {defaultStroke, makeSmooth, moveAnchor, readSvgPath, svgPath, validPathAnchor} from './vectors.js';

export const maxOutlineAnchors = 512;
type Geometry = Pick<VectorShape, 'points' | 'closed'>;
type PointEdit =
  | {type: 'move-point'; index: number; axis: keyof Point; value: number}
  | {type: 'point-kind' | 'remove-point'; index: number};
export type OutlineEdit = PointEdit | {type: 'replace'; value: string};
type VectorEdit = OutlineEdit
  | {type: 'toggle-closed'}
  | {type: 'taper'; enabled: boolean}
  | {type: 'end'; width: number};
export type PathGeometryEdit = VectorEdit | {type: 'nodes'} | {type: 'select-point'; index: number};

function pointState(geometry: Geometry, index: number | undefined) {
  if (index === undefined) return null;
  const anchor = geometry.points[index];
  return anchor ? {index, x: anchor.x, y: anchor.y, curved: !!(anchor.incoming || anchor.outgoing),
    removable: geometry.points.length > (geometry.closed ? 3 : 2)} : null;
}

export function geometryState(id: string, geometry: Geometry, vector: VectorShape | undefined, editing: boolean, index?: number) {
  return {id, outline: svgPath(geometry.points, geometry.closed), closed: geometry.closed, editing,
    mask: !vector, canToggleClosed: !!vector && vector.points.length >= 3,
    pointCount: geometry.points.length, point: editing ? pointState(geometry, index) : null,
    taper: vector && !vector.closed ? {end: vector.stroke?.endWidth ?? null} : null};
}

export type PathGeometryState = ReturnType<typeof geometryState>;

export function revisedOutline(geometry: Geometry, edit: OutlineEdit) {
  if (edit.type === 'replace') return readSvgPath(edit.value, maxOutlineAnchors, geometry.closed);
  const {index} = edit;
  if (!Number.isInteger(index) || !geometry.points[index]) return null;
  const points = geometry.points.slice();
  if (edit.type === 'remove-point') {
    if (points.length <= (geometry.closed ? 3 : 2)) return null;
    points.splice(index, 1);
    return points;
  }
  const anchor = structuredClone(points[index]);
  points[index] = anchor;
  if (edit.type === 'point-kind') {
    if (anchor.incoming || anchor.outgoing) { anchor.incoming = null; anchor.outgoing = null; }
    else makeSmooth({points, closed: geometry.closed}, index);
  } else if (edit.type === 'move-point') {
    if (!Number.isFinite(edit.value)) return null;
    moveAnchor(anchor, edit.axis === 'x' ? edit.value : anchor.x, edit.axis === 'y' ? edit.value : anchor.y);
  }
  return validPathAnchor(anchor) ? points : null;
}

export function revisedVectorGeometry(vector: VectorShape, edit: VectorEdit) {
  switch (edit.type) {
    case 'toggle-closed': {
      if (vector.points.length < 3) return null;
      const closed = !vector.closed;
      const stroke = vector.stroke && {...vector.stroke};
      if (closed && stroke) delete stroke.endWidth;
      return {vector: {...vector, closed, stroke}, message: 'Path updated'};
    }
    case 'taper':
    case 'end': {
      if (vector.closed) return null;
      const stroke = {...(vector.stroke ?? defaultStroke(vector.color, false))};
      if (edit.type === 'end') {
        if (stroke.endWidth == null || !Number.isFinite(edit.width) || edit.width < 0 || edit.width > 72) return null;
        stroke.endWidth = Number(edit.width.toFixed(6));
      } else if (edit.enabled) stroke.endWidth = stroke.width / 2;
      else delete stroke.endWidth;
      return {vector: {...vector, stroke}, message: 'Stroke profile updated'};
    }
    default: {
      const points = revisedOutline(vector, edit);
      const message = edit.type === 'replace' ? 'Vector path updated' : edit.type === 'remove-point' ? 'Point removed'
        : edit.type === 'move-point' ? 'Vector point moved' : 'Point updated';
      return points ? {vector: {...vector, points}, message} : null;
    }
  }
}
