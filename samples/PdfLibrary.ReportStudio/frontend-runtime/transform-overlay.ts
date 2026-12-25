import type {Point} from './scene-model.js';
import {svg} from './scene.js';
import {boxPoint, resizeGrips, type selectionGeometry} from './transform-handles.js';

export function drawTransformControls(id: string, {box, matrix}: Pick<ReturnType<typeof selectionGeometry>, 'box' | 'matrix'>,
  screen: DOMMatrixReadOnly | null, resizable: boolean, pivot: Point | null) {
  if (!screen) return null;
  const handles = svg('g');
  const inverse = screen.inverse();
  const localPoint = (x: number, y: number) => boxPoint(box, x, y).matrixTransform(matrix);
  const corners = [[-1, -1], [1, -1], [1, 1], [-1, 1]];
  const points = corners.map(([x, y]) => localPoint(x, y)).map(({x, y}) => x + ',' + y).join(' ');
  handles.append(svg('polygon', {points, class: 'selection-rect'}));

  const gripTransform = ({x, y}: Point) => 'matrix(' + [inverse.a, inverse.b, inverse.c, inverse.d, x, y].join(' ') + ')';
  const center = localPoint(0, 0).matrixTransform(screen);
  if (resizable) for (const [name, x, y] of resizeGrips) {
    if ((x && box.width <= .001) || (y && box.height <= .001)) continue;
    const position = localPoint(x, y);
    const direction = position.matrixTransform(screen);
    const steps = Math.round(Math.atan2(direction.y - center.y, direction.x - center.x) / (Math.PI / 4));
    const cursor = ['ew-resize', 'nwse-resize', 'ns-resize', 'nesw-resize'][(steps + 4) % 4];
    handles.append(svg('rect', {x: -4, y: -4, width: 8, height: 8, transform: gripTransform(position),
      style: 'cursor:' + cursor, class: 'transform-grip', 'data-resize': id, 'data-grip': name}));
  }
  const top = localPoint(0, -1);
  const topScreen = top.matrixTransform(screen);
  const dx = topScreen.x - center.x, dy = topScreen.y - center.y;
  const length = Math.hypot(dx, dy);
  const rotation = new DOMPoint(topScreen.x + (length ? 22 * dx / length : 0),
    topScreen.y + (length ? 22 * dy / length : -22)).matrixTransform(inverse);
  handles.append(svg('line', {x1: top.x, y1: top.y, x2: rotation.x, y2: rotation.y, class: 'rotation-stem'}),
    svg('circle', {r: 4.5, transform: gripTransform(rotation), class: 'transform-grip rotation-grip', 'data-rotate': id}));
  if (pivot) {
    const marker = svg('g', {transform: gripTransform(pivot), class: 'transform-pivot-marker', 'data-pivot': id});
    marker.append(svg('circle', {r: 4.25}), svg('line', {x1: -2.5, y1: 0, x2: 2.5, y2: 0}),
      svg('line', {x1: 0, y1: -2.5, x2: 0, y2: 2.5}));
    handles.append(marker);
  }
  return handles;
}
