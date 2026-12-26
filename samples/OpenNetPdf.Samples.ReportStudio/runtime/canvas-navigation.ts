import type {Point} from './scene-model.js';

type PanGesture = Point & {id: number; left: number; top: number};
type WheelGesture = Point & {delta: number};
type ZoomAnchor = Point & {paper: Element; rect: DOMRect};
type NavigationOptions = {
  viewport: HTMLElement;
  handButton: HTMLButtonElement;
  available: () => boolean;
  zoomBy: (factor: number, anchor: Point) => void;
};

export function canvasNavigation({viewport, handButton, available, zoomBy}: NavigationOptions) {
  let hand = false, temporary = false;
  let gesture: PanGesture | null = null;
  let wheel: WheelGesture | null = null;
  let wheelFrame = 0;

  function showMode() {
    viewport.classList.toggle('hand-ready', hand || temporary);
    viewport.classList.toggle('hand-moving', Boolean(gesture));
    handButton.setAttribute('aria-pressed', String(hand));
  }

  function setTemporary(enabled: boolean) {
    temporary = enabled;
    showMode();
  }

  function clearWheel() {
    if (wheelFrame) cancelAnimationFrame(wheelFrame);
    wheelFrame = 0;
    wheel = null;
  }

  function finish(cancel = false) {
    if (!gesture) return false;
    const {id, left, top} = gesture;
    gesture = null;
    if (cancel) viewport.scrollTo(left, top);
    if (viewport.hasPointerCapture(id)) viewport.releasePointerCapture(id);
    showMode();
    return true;
  }

  handButton.addEventListener('click', () => {
    hand = !hand;
    showMode();
    viewport.focus({preventScroll: true});
  });
  viewport.addEventListener('pointerdown', event => {
    if (!event.isPrimary || !available() || gesture
        || !(event.button === 1 || event.button === 0 && (hand || temporary))) return;
    event.preventDefault();
    event.stopPropagation();
    clearWheel();
    gesture = {id: event.pointerId, x: event.clientX, y: event.clientY,
      left: viewport.scrollLeft, top: viewport.scrollTop};
    if (!temporary) viewport.focus({preventScroll: true});
    viewport.setPointerCapture(event.pointerId);
    showMode();
  }, {capture: true});
  viewport.addEventListener('pointermove', event => {
    if (gesture?.id !== event.pointerId) return;
    event.stopPropagation();
    viewport.scrollTo(gesture.left + gesture.x - event.clientX, gesture.top + gesture.y - event.clientY);
  }, {capture: true});
  for (const name of ['pointerup', 'pointercancel', 'lostpointercapture'] as const) {
    viewport.addEventListener(name, event => {
      if (gesture?.id !== event.pointerId) return;
      event.stopPropagation();
      finish(name === 'pointercancel');
    }, {capture: true});
  }
  viewport.addEventListener('auxclick', event => {
    if (event.button === 1 && available()) event.preventDefault();
  }, {capture: true});
  viewport.addEventListener('wheel', event => {
    if ((!event.ctrlKey && !event.metaKey) || !event.deltaY || !available() || gesture) return;
    event.preventDefault();
    const unit = event.deltaMode === 1 ? 16 : event.deltaMode === 2 ? viewport.clientHeight : 1;
    wheel = {delta: (wheel?.delta ?? 0) + event.deltaY * unit, x: event.clientX, y: event.clientY};
    if (wheelFrame) return;
    wheelFrame = requestAnimationFrame(() => {
      wheelFrame = 0;
      if (!wheel) return;
      const {delta, x, y} = wheel;
      wheel = null;
      if (available()) zoomBy(Math.exp(Math.max(-.65, Math.min(.65, -delta * .0025))), {x, y});
    });
  }, {passive: false});
  window.addEventListener('keyup', event => {
    if (event.code === 'Space' && temporary) {
      event.preventDefault();
      setTemporary(false);
    }
  });
  window.addEventListener('blur', () => {
    clearWheel();
    finish();
    setTemporary(false);
  });

  return {
    startTemporary() {
      if (!available()) return false;
      setTemporary(true);
      return true;
    },
    cancel() {
      if (finish(true)) return true;
      if (!hand && !temporary) return false;
      hand = false;
      setTemporary(false);
      return true;
    },
    get panning() { return Boolean(gesture); }
  };
}

export function viewCenter(viewport: HTMLElement) {
  const {left, top} = viewport.getBoundingClientRect();
  return {x: left + viewport.clientWidth / 2, y: top + viewport.clientHeight / 2};
}

export function zoomAnchor(point: Point, papers: readonly [Element, ...Element[]]): ZoomAnchor {
  const edges = papers.map(paper => {
    const rect = paper.getBoundingClientRect();
    const x = Math.max(rect.left, Math.min(rect.right, point.x));
    const y = Math.max(rect.top, Math.min(rect.bottom, point.y));
    const distance = (x - point.x) ** 2 + (y - point.y) ** 2;
    return {paper, rect, x, y, distance};
  });
  return edges.reduce((closest, edge) => edge.distance < closest.distance ? edge : closest);
}

export function reanchor(viewport: HTMLElement, {paper, rect, x, y}: ZoomAnchor, destination: Point = {x, y}) {
  if (!rect.width || !rect.height) return;
  const after = paper.getBoundingClientRect();
  const left = after.left + (x - rect.left) * after.width / rect.width - destination.x;
  const top = after.top + (y - rect.top) * after.height / rect.height - destination.y;
  viewport.scrollBy(left, top);
}
