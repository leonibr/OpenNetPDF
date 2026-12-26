import {canvasZoom, drawCanvasSurfaces, fitCanvasSelection, positionCanvasZoom, resizeCanvasSurfaces} from './canvas-surface.js';
import {canvasEditingScale, canvasSelectionBounds, localSelectionBounds} from './selection-overlay.js';
import type {Point, SceneLayer} from './scene-model.js';

type Mounts = Parameters<typeof drawCanvasSurfaces>[0] & Parameters<typeof resizeCanvasSurfaces>[0];
type Render = Parameters<typeof drawCanvasSurfaces>[1];
type Sizing = Omit<Parameters<typeof resizeCanvasSurfaces>[1], 'zoom' | 'facing'>;
type Options = {
  sizing: () => Sizing;
  blocked: () => boolean;
  item: (id: string) => SceneLayer | undefined;
  selection: () => readonly SceneLayer[];
  layerHeight: (entry: SceneLayer) => number;
  resized: () => void;
  repaint: () => void;
};

export function canvasViewport(mounts: Mounts, options: Options) {
  const {viewport, paper, facingPaper} = mounts;
  let drawings: ReturnType<typeof drawCanvasSurfaces> | undefined;
  let zoom = 0, scale = 1;

  function render(state: Render) {
    drawings = drawCanvasSurfaces(mounts, state);
  }

  function resize() {
    scale = resizeCanvasSurfaces(mounts, {...options.sizing(), zoom, facing: drawings?.facing?.entry});
    options.resized();
  }

  function applyZoom(value: number, anchor?: Parameters<typeof positionCanvasZoom>[2], destination?: Point) {
    if (value === zoom && value !== 0 && !destination) return;
    zoom = value;
    resize();
    positionCanvasZoom(viewport, value, anchor, destination);
    options.repaint();
  }

  function localBounds(id: string) {
    const entry = options.item(id);
    return entry && drawings ? localSelectionBounds(drawings.model, entry, options.layerHeight) : null;
  }

  function bounds(id: string) {
    const local = localBounds(id);
    return local && drawings ? canvasSelectionBounds(drawings.model, id, local) : null;
  }

  function layerBounds() {
    const drawing = drawings?.model;
    const inverse = drawing?.editRoot.getScreenCTM()?.inverse();
    return (entry: SceneLayer) => {
      if (!drawing || !inverse) return null;
      const local = localSelectionBounds(drawing, entry, options.layerHeight);
      return local ? canvasSelectionBounds(drawing, entry.id, local, inverse) : null;
    };
  }

  return {
    get model() { return drawings?.model; },
    get facing() { return drawings?.facing ?? null; },
    get scale() { return scale; },
    render, resize, localBounds, bounds, layerBounds,
    editingScale: () => drawings ? canvasEditingScale(drawings.model, scale) : scale,
    resetZoom() { zoom = 0; },
    fit() {
      if (!options.blocked()) applyZoom(0);
    },
    zoomBy(factor: number, position?: Point) {
      if (options.blocked()) return;
      const target = canvasZoom(viewport, scale, factor, drawings?.facing ? [paper, facingPaper] : [paper], position);
      if (target) applyZoom(target.value, target.anchor);
    },
    fitSelection() {
      if (options.blocked() || !drawings) return;
      const target = fitCanvasSelection(viewport, paper, scale, drawings.model, options.selection(), localBounds);
      if (target) applyZoom(target.value, target.anchor, target.destination);
    }
  };
}
