import {svg} from './scene.js';
import {textFrameBounds} from './text-composition.js';
import {frameFlows, linkableText} from './frame-flow-model.js';
import type {Frame} from './frame-flow-model.js';
import type {Point, Rect, SceneLayer, ScenePage} from './scene-model.js';

export {frameFlows, linkableText};

type Drawing = {frameNodes: ReadonlyMap<SceneLayer, SVGGElement>; root: SVGSVGElement};
type FrameGeometry = {box: Rect; matrix: DOMMatrix; pagePosition: DOMRect};
type Port = Point & {dx: number; dy: number};
type FlowRender = {
  pages: ScenePage[];
  drawings: ReadonlyMap<number, Drawing>;
  selected: SceneLayer[];
  source: {entry: SceneLayer} | null;
  enabled: boolean;
};
type FlowOptions = {
  mount: HTMLElement;
  locate: (frame: Frame) => void;
  begin: (frame: Frame) => void;
  link: (frame: Frame) => void;
  continueTable: (frame: Frame) => void;
};

function framePort({box, matrix}: FrameGeometry, edge: -1 | 1, input: boolean, origin: Pick<DOMRect, 'left' | 'top'>): Port {
  const x = box.x + (edge > 0 ? box.width : 0);
  const y = box.y + (input ? Math.min(18, box.height * .27) : Math.max(0, box.height - Math.min(18, box.height * .27)));
  const anchor = new DOMPoint(x, y).matrixTransform(matrix);
  const normal = new DOMPoint(x + edge, y).matrixTransform(matrix);
  const dx = normal.x - anchor.x, dy = normal.y - anchor.y;
  const size = Math.hypot(dx, dy) || 1;
  return {x: anchor.x - origin.left + 10 * dx / size, y: anchor.y - origin.top + 10 * dy / size,
    dx: dx / size, dy: dy / size};
}

function connector(from: Port, to: Port) {
  const length = Math.max(22, Math.min(85, Math.hypot(to.x - from.x, to.y - from.y) / 3));
  return 'M' + [from.x, from.y].join(' ') + ' C' + [from.x + length * from.dx, from.y + length * from.dy,
    to.x + length * to.dx, to.y + length * to.dy, to.x, to.y].join(' ');
}

function geometry(frame: Frame, drawing: Drawing): FrameGeometry | null {
  const node = drawing.frameNodes.get(frame.item);
  const matrix = node?.getScreenCTM();
  if (!node || !matrix) return null;
  const bounds = frame.kind === 'table' ? frame.block : frame.block.height == null ? node.getBBox() : textFrameBounds(frame.block);
  const {x, y, width, height} = bounds;
  if (width <= 0 || height == null || height <= 0) return null;
  return {box: {x, y, width, height}, matrix, pagePosition: drawing.root.getBoundingClientRect()};
}

function overflowMessage(frame: Frame) {
  if (!frame.block.overflow) return '';
  return frame.block.overflow + (frame.kind === 'table' ? ' overset rows' : ' overset characters');
}

export function frameFlowOverlay({mount, locate, begin, link, continueTable}: FlowOptions) {
  let pendingPath: SVGPathElement | null = null;
  let pendingStart: Port | undefined;
  let indexedDrawing: Drawing | undefined;
  let indexedFrames: Map<SceneLayer, Frame> | undefined;

  function reset() {
    pendingPath = null;
    pendingStart = undefined;
    indexedDrawing = undefined;
    indexedFrames = undefined;
    if (!mount.hidden) {
      mount.replaceChildren();
      mount.hidden = true;
    }
  }

  function render({pages, drawings, selected, source, enabled}: FlowRender) {
    if ((!enabled && !source) || !drawings.size) {reset(); return;}
    mount.hidden = false;
    const origin = mount.getBoundingClientRect();
    const drawing = drawings.values().next().value;
    if (!indexedFrames || indexedDrawing !== drawing) {
      indexedDrawing = drawing;
      indexedFrames = frameFlows(pages);
    }
    const frames = indexedFrames;
    const active = new Set(selected.map(entry => frames.get(entry)));
    const locations = new Map<Frame, FrameGeometry>();
    for (const frame of frames.values()) {
      if (frame.hidden) continue;
      const drawing = drawings.get(frame.index);
      const location = drawing && geometry(frame, drawing);
      if (location) locations.set(frame, location);
    }
    const ports = new Map<Frame, {input: Port; output: Port; location: FrameGeometry}>();
    for (const [frame, location] of locations) {
      const side = (other: Frame | undefined, fallback: -1 | 1) => {
        const peer = other && locations.get(other);
        return !peer || other?.index === frame.index ? fallback
          : peer.pagePosition.left < location.pagePosition.left ? -1 : 1;
      };
      ports.set(frame, {
        location,
        input: framePort(location, side(frame.previous, -1), true, origin),
        output: framePort(location, side(frame.next, 1), false, origin)
      });
    }

    const ink = svg('svg', {class: 'flow-ink', 'aria-hidden': 'true'});
    const marker = svg('marker', {id: 'frame-flow-arrow', viewBox: '0 0 9 9', refX: 8, refY: 4.5,
      markerWidth: 6, markerHeight: 6, orient: 'auto-start-reverse'});
    marker.append(svg('path', {d: 'M0 0 L9 4.5 L0 9 Z', fill: '#596bba'}));
    const defs = svg('defs'); defs.append(marker); ink.append(defs);

    const controls: HTMLButtonElement[] = [];
    const isActive = (frame: Frame) => active.has(frame) || frame.group?.some(other => active.has(other));
    const labelFor = (frame: Frame) => (frame.kind === 'table' ? 'table' : 'text') + ' frame on page ' +
      (frame.index + 1) + ', ' + pages[frame.index].name;
    const availability = (frame: Frame) => frame.hidden ? ' (hidden)' : frame.parentLocked ? ' (inside a locked group)' : '';
    function port(frame: Frame, position: Port, name: string, symbol: string, action: (() => void) | null, extra: string) {
      const button = document.createElement('button');
      button.type = 'button';
      button.className = 'flow-port ' + extra;
      button.dataset.flowFrame = frame.item.id;
      button.title = name;
      button.setAttribute('aria-label', name);
      button.disabled = !action;
      button.style.left = position.x + 'px';
      button.style.top = position.y + 'px';
      button.textContent = symbol;
      if (action) button.addEventListener('click', action);
      controls.push(button);
      return button;
    }

    for (const [frame, points] of ports) {
      const activeStory = isActive(frame);
      const overflow = overflowMessage(frame);
      const activeSource = source?.entry === frame.item;
      const target = source && !activeSource && !frame.parentLocked && frame.kind === 'text' && !frame.block.thread && linkableText(frame.item, true);
      if (!frame.previous && !frame.next && !activeStory && !overflow && !activeSource && !target)
        continue;
      if (enabled || activeSource || target) {
        const {box, matrix} = points.location;
        const corners = [[0, 0], [1, 0], [1, 1], [0, 1]].map(([x, y]) =>
          new DOMPoint(box.x + x * box.width, box.y + y * box.height).matrixTransform(matrix));
        ink.append(svg('polygon', {points: corners.map(({x, y}) => (x - origin.left) + ',' + (y - origin.top)).join(' '),
          class: 'flow-frame ' + (activeStory || activeSource ? 'flow-emphasis' : '')}));
      }
      if (target) {
        const button = port(frame, points.input, 'Link to ' + labelFor(frame), '↓', () => link(frame),
          'flow-link-target');
        button.addEventListener('pointerenter', () => updatePending(points.input));
        continue;
      }
      if (source) continue;

      const nextPort = frame.next && ports.get(frame.next);
      if (nextPort) {
        ink.append(svg('path', {d: connector(points.output, nextPort.input),
          class: 'flow-connection ' + (activeStory ? 'flow-emphasis' : ''), 'marker-end': 'url(#frame-flow-arrow)',
          'data-flow-connection': frame.kind}));
      }
      const {previous, next} = frame;
      if (previous)
        port(frame, points.input,
          'Go to previous ' + labelFor(previous) + availability(previous),
          '‹', availability(previous) ? null : () => locate(previous), 'flow-existing');
      if (next)
        port(frame, points.output,
          'Go to next ' + labelFor(next) + availability(next),
          '›', availability(next) ? null : () => locate(next), 'flow-existing');
      else if (!frame.parentLocked && !frame.item.locked && (activeStory || overflow)) {
        if (frame.kind === 'text' && linkableText(frame.item))
          port(frame, points.output, 'Link from ' + labelFor(frame) + (overflow ? ', ' + overflow : ''),
            '+', () => begin(frame), overflow ? 'flow-overset' : 'flow-new');
        else if (frame.kind === 'table')
          port(frame, points.output, 'Continue table on next page' + (overflow ? ', ' + overflow : ''),
            '+', () => continueTable(frame), overflow ? 'flow-overset' : 'flow-new');
        else if (overflow)
          port(frame, points.output, overflow, '!', null, 'flow-overset');
      } else if (overflow)
        port(frame, points.output, overflow, '!', null, 'flow-overset');
    }

    const sourceFrame = source && frames.get(source.entry);
    pendingStart = sourceFrame ? ports.get(sourceFrame)?.output : undefined;
    pendingPath = pendingStart ? svg('path', {class: 'flow-connection flow-pending'}) : null;
    if (pendingPath) ink.append(pendingPath);
    mount.replaceChildren(ink, ...controls);
  }

  function updatePending(point: Port) {
    if (pendingPath && pendingStart) pendingPath.setAttribute('d', connector(pendingStart, point));
  }

  function move(event: Pick<PointerEvent, 'clientX' | 'clientY'>) {
    if (!pendingPath || !pendingStart) return;
    const {left, top} = mount.getBoundingClientRect();
    updatePending({x: event.clientX - left, y: event.clientY - top, dx: -pendingStart.dx, dy: -pendingStart.dy});
  }

  return {render, reset, move};
}

export function scheduleFrameFlow(overlay: Pick<ReturnType<typeof frameFlowOverlay>, 'render' | 'reset'>) {
  let pending: number | null = null;
  return (current: (() => FlowRender) | null) => {
    if (pending !== null) cancelAnimationFrame(pending);
    pending = null;
    if (!current) {
      overlay.reset();
      return;
    }
    pending = requestAnimationFrame(() => {
      pending = null;
      overlay.render(current());
    });
  };
}
