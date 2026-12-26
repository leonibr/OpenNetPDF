import {advanceCanvasDrag, beginCanvasGesture, cancelCanvasGesture, canvasHit, canvasPoint, finishCanvasDrag} from './canvas-drag.js';
import {canvasPointerCaptured} from './canvas-geometry.js';
import {paintChartRange} from './chart-range.js';
import type {Point} from './scene-model.js';

type Gesture = NonNullable<ReturnType<typeof beginCanvasGesture>>;
type Start = Parameters<typeof beginCanvasGesture>[3];
type Advance = Parameters<typeof advanceCanvasDrag>[3];
type Finish = Parameters<typeof finishCanvasDrag>[2];
type Snapshot = Parameters<Finish['restore']>[0];
type PenPoints = Start['penPoints'];
type Options = {
  paper: HTMLElement;
  facingPaper: HTMLElement;
  available: () => boolean;
  editRoot: () => SVGGraphicsElement;
  facingPage: () => number | undefined;
  activatePage: (index: number) => void;
  previewLinks: () => boolean;
  crop: {
    active: () => boolean;
    pointerId: () => number | undefined;
    begin: (event: PointerEvent) => void;
    move: (event: PointerEvent) => void;
    end: (cancel?: boolean) => void;
  };
  reflow: Advance['reflow'];
  start: () => Omit<Start, 'paper' | 'penPoints'>;
  advance: () => Omit<Advance, 'reflow'>;
  finish: () => Omit<Finish, 'point'>;
  restoreScene: (before: Snapshot) => void;
  redraw: () => void;
  drawSelection: () => void;
  overlay: () => Advance['drawing']['overlay'];
  pen: {
    active: () => boolean;
    points: () => PenPoints;
    hover: (point: Point | null) => void;
  };
  pickNode: (id: string, index: number) => void;
};

export function canvasGestureSession(options: Options) {
  const {paper, facingPaper, crop, reflow, pen, drawSelection} = options;
  let drag: Gesture | null = null;

  function point(event: PointerEvent) {
    return canvasPoint(event, options.editRoot());
  }

  function begin(event: PointerEvent, hit: string | undefined) {
    if (!options.available() || event.button !== 0 || drag) return;
    if (crop.active()) {
      crop.begin(event);
      return;
    }
    const at = point(event);
    if (!at) return;
    drag = beginCanvasGesture(event, hit, at, {...options.start(), paper, penPoints: pen.points()});
    if (drag?.type === 'pen') {
      pen.points().push(drag.anchor);
      pen.hover(null);
      drawSelection();
    } else if (drag?.type === 'node') {
      options.pickNode(drag.entry.id, drag.index);
      drawSelection();
    } else if (drag?.type === 'chart-range') {
      drawSelection();
      paintChartRange(options.overlay(), drag);
    }
  }

  function cancel() {
    if (!drag) return;
    const current = drag;
    drag = null;
    cancelCanvasGesture(current, paper, facingPaper, reflow, pen.points(), options.restoreScene);
    options.redraw();
  }

  facingPaper.addEventListener('pointerdown', event => {
    const index = options.facingPage();
    if (index === undefined || event.button !== 0 || drag) return;
    const hit = canvasHit(event);
    options.activatePage(index);
    if (!options.previewLinks()) begin(event, hit);
  });
  paper.addEventListener('pointerdown', event => begin(event, canvasHit(event)));
  paper.addEventListener('pointermove', event => {
    if (crop.active()) {
      crop.move(event);
      return;
    }
    if (!drag) {
      if (pen.active() && pen.points().length) {
        pen.hover(point(event));
        drawSelection();
      }
      return;
    }
    if (drag.pointer.id !== event.pointerId) return;
    const at = point(event);
    if (at) advanceCanvasDrag(drag, event, at, {...options.advance(), reflow});
  });
  paper.addEventListener('pointerup', event => {
    if (crop.pointerId() === event.pointerId) {
      crop.end();
      return;
    }
    if (drag?.pointer.id !== event.pointerId) return;
    const current = drag;
    drag = null;
    reflow.cancel();
    finishCanvasDrag(current, event, {...options.finish(), point: () => point(event)});
  });
  paper.addEventListener('pointercancel', event => {
    if (crop.pointerId() === event.pointerId) crop.end(true);
    else if (drag?.pointer.id === event.pointerId) cancel();
  });
  paper.addEventListener('lostpointercapture', event => {
    if (crop.pointerId() === event.pointerId) crop.end(true);
    else if (drag?.pointer.id === event.pointerId && !canvasPointerCaptured(paper, drag.pointer)) cancel();
  });

  return {get drag() { return drag; }, cancel};
}
