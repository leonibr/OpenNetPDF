import type {Point, Rect} from './scene-model.js';

export function facingPageIndex(index: number, count: number) {
  if (index < 1 || index >= count) return -1;
  const adjacent = index % 2 ? index + 1 : index - 1;
  return adjacent < count ? adjacent : -1;
}

export function facingGeometry(active: Rect, facing: Rect) {
  const trimTop = Math.max(-active.y, -facing.y);
  return {
    width: active.width + facing.width,
    height: trimTop + Math.max(active.y + active.height, facing.y + facing.height),
    activeInset: trimTop + active.y,
    facingInset: trimTop + facing.y
  };
}

export function withinPageView(point: Point, view: Rect) {
  return point.x >= view.x && point.x <= view.x + view.width &&
    point.y >= view.y && point.y <= view.y + view.height;
}
