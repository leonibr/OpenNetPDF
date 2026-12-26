import type {PDFDocumentLoadingTask, PDFDocumentProxy, PDFPageProxy} from 'pdfjs-dist';
import type {Command, Comparison, ComparisonMode, PageReview, ReviewEntry, ReviewMode} from './proof-comparison-model.js';
import type {PdfJs, ProofZoom} from './proof-model.js';
import type {TextComparison} from './proof-text-diff.js';
import type {Size} from './scene-model.js';
import {loadLocalPdf} from './local-pdf.js';
import {comparePageText, pageTextStatus} from './proof-text-diff.js';

type Intent = 'display' | 'print';
type Reference = {file: File; label?: string; pagePairs?: number[]};
type Prepare = (signal: AbortSignal) => Reference | Promise<Reference>;
type Baseline = {id: string; label: string; prepare: Prepare};
type ComparisonOptions = {local?: boolean; trialName?: string; baselines?: Baseline[]};
type Session = {
  document: PDFDocumentProxy; pdfjs: PdfJs; title: string; local: boolean; trial: boolean; trialName?: string;
  baselines: Baseline[]; page: number; pages: number; reference: number; referencePages: number;
  choice: string; loadedChoice: string; zoom: ProofZoom; mode: ComparisonMode;
  file: string; label: string; offset: number; result: string; status: string; threshold: number;
  reviewMode: ReviewMode; fileVersion: number; loading: boolean; ready: boolean; matchSize: boolean;
  opening?: string; rendering?: boolean; currentSize?: Size | null; referenceSize?: Size | null;
  observer?: ResizeObserver; frame?: number; pixels?: [Uint8ClampedArray, Uint8ClampedArray] | null;
  textResult?: TextComparison | null; pageReview?: PageReview | null;
  request?: AbortController | null; renderRequest?: AbortController | null; reviewRequest?: AbortController | null;
  pending?: PDFDocumentLoadingTask | null; referenceLoader?: PDFDocumentLoadingTask | null;
  referenceDocument?: PDFDocumentProxy | null; pagePairs?: number[] | null;
};
type Raster = HTMLCanvasElement | null;
type Appearance = 'size' | 'appearance' | 'same';

const maxRasterSide = 1600;
const cssPixelsPerPoint = 96 / 72;

const clamp = (value: number, maximum: number) => Math.max(1, Math.min(maximum, Math.round(value)));
const size = (page: PDFPageProxy): Size => {
  const {width, height} = page.getViewport({scale: 1});
  if (![width, height].every(value => Number.isFinite(value) && value > 0)) throw Error('Invalid PDF page size.');
  return {width, height};
};
const displaySize = ({width, height}: Size) => ({width: Number(width.toFixed(2)), height: Number(height.toFixed(2))});
const reset = (canvas: HTMLCanvasElement) => {canvas.width = canvas.height = 0;};
const sameSize = (a?: Size | null, b?: Size | null) => Boolean(a && b && Math.abs(a.width - b.width) < .001 && Math.abs(a.height - b.height) < .001);

async function withPageRasters<T>(current: PDFPageProxy | null | undefined, reference: PDFPageProxy | null | undefined,
  intent: Intent, signal: AbortSignal, use: (left: Raster, right: Raster) => T): Promise<T> {
  const maxSide = Math.max(1, ...[current, reference].flatMap(page => page ? Object.values(size(page)) : []));
  const scale = Math.min(2, maxRasterSide / maxSide);
  const buffers: HTMLCanvasElement[] = [];
  async function raster(page: PDFPageProxy | null | undefined): Promise<Raster> {
    if (!page) return null;
    signal.throwIfAborted();
    const viewport = page.getViewport({scale});
    const canvas = document.createElement('canvas');
    buffers.push(canvas);
    canvas.width = Math.max(1, Math.ceil(viewport.width));
    canvas.height = Math.max(1, Math.ceil(viewport.height));
    const task = page.render({canvas, viewport, background: '#fff', intent});
    const cancel = () => task.cancel();
    signal.addEventListener('abort', cancel, {once: true});
    try { await task.promise; }
    finally { signal.removeEventListener('abort', cancel); }
    return canvas;
  }
  try {
    const [left, right] = await Promise.allSettled([raster(current), raster(reference)]);
    signal.throwIfAborted();
    if (left.status === 'rejected' || right.status === 'rejected') throw Error('Could not render comparison pages.');
    return use(left.value, right.value);
  } finally {
    for (const canvas of buffers) reset(canvas);
  }
}

function sameRasterSize(left: Raster, right: Raster) {
  return Boolean(left && right && left.width === right.width && left.height === right.height);
}

function context(canvas: HTMLCanvasElement, settings?: CanvasRenderingContext2DSettings) {
  const context = canvas.getContext('2d', settings);
  if (!context) throw Error('The comparison canvas is unavailable.');
  return context;
}

function rasterPixels(canvas: HTMLCanvasElement) {
  return context(canvas).getImageData(0, 0, canvas.width, canvas.height).data;
}

function pixelDelta(current: Uint8ClampedArray, reference: Uint8ClampedArray, offset: number) {
  return Math.max(Math.abs(current[offset] - reference[offset]), Math.abs(current[offset + 1] - reference[offset + 1]),
    Math.abs(current[offset + 2] - reference[offset + 2]));
}

async function pageAppearanceStatus(current: PDFPageProxy, reference: PDFPageProxy, intent: Intent, signal: AbortSignal, threshold: number): Promise<Appearance> {
  if (!sameSize(size(current), size(reference))) return 'size';
  return withPageRasters(current, reference, intent, signal, (left, right) => {
    if (!left || !right || !sameRasterSize(left, right)) return 'size';
    const current = rasterPixels(left), reference = rasterPixels(right);
    for (let i = 0; i < current.length; i += 4)
      if (pixelDelta(current, reference, i) > threshold) return 'appearance';
    return 'same';
  });
}


function required<T extends Element>(root: ParentNode, selector: string): T {
  const element = root.querySelector<T>(selector);
  if (!element) throw Error('PDF comparison element is missing: ' + selector);
  return element;
}

export function proofComparison() {
  const component = required<HTMLElement>(document, 'folio-proof-comparison');
  const dialog = required<HTMLDialogElement>(component, 'dialog');
  const viewport = required<HTMLElement>(dialog, '#comparison-viewport');
  const currentCanvas = required<HTMLCanvasElement>(dialog, '#comparison-current');
  const referenceCanvas = required<HTMLCanvasElement>(dialog, '#comparison-reference');
  const differenceCanvas = required<HTMLCanvasElement>(dialog, '#comparison-difference');
  let session: Session | null = null;

  function present(state: Session) {
    if (session !== state) return;
    const {title, local, trial, trialName, file, label, page, pages, reference, referencePages, zoom, mode, ready, matchSize, threshold,
      loading, rendering, result, status, currentSize, referenceSize} = state;
    const detail: Comparison = {
      title, local, trial, trialName, file, label, page, pages, reference, referencePages, zoom, mode, ready, matchSize, threshold,
      choices: state.baselines.map(({id, label}) => ({id, label})), choice: state.choice,
      reviewMode: state.reviewMode, loading: loading || Boolean(rendering), difference: result, textResult: state.textResult, pageReview: state.pageReview,
      status: status || (loading ? state.opening ?? ''
        : rendering ? (mode === 'text' ? 'Reading text from both pages…' : 'Rendering comparison pages…')
        : ready && referencePages && !reference ? missingPageMessage(state)
        : ready && !page ? 'This page appears only in the reference.'
        : ready && mode !== 'text' && referenceSize && currentSize && !matchSize ? 'The page sizes differ. Compare them side by side.' : ''),
      currentSize: currentSize && displaySize(currentSize), referenceSize: referenceSize && displaySize(referenceSize)
    };
    component.dispatchEvent(new CustomEvent('folio-proof-comparison-state', {detail}));
  }

  function missingPageMessage(state: Session) {
    const label = state.loadedChoice === 'project' ? 'project' : 'reference';
    return 'This trial page has no matching ' + label + ' page. Choose a ' + label + ' page to compare.';
  }

  function resize(state: Session) {
    if (session !== state || !state.ready || state.mode === 'text') return;
    const {currentSize, referenceSize} = state;
    const sizes = (state.mode === 'pair' ? [currentSize, referenceSize] : [currentSize]).filter(size => size != null);
    if (!sizes.length) return;
    const scale = state.zoom === 'fit' ? Math.max(.05, Math.min(cssPixelsPerPoint * 1.5,
      (viewport.clientWidth - (sizes.length > 1 ? 56 : 32)) / sizes.reduce((sum, size) => sum + size.width, 0),
      (viewport.clientHeight - 68) / Math.max(...sizes.map(size => size.height))))
      : cssPixelsPerPoint * Number(state.zoom) / 100;
    for (const [canvas, dimensions] of [[currentCanvas, currentSize], [referenceCanvas, referenceSize], [differenceCanvas, currentSize]] as const) {
      if (!dimensions) continue;
      canvas.style.width = dimensions.width * scale + 'px';
      canvas.style.height = dimensions.height * scale + 'px';
    }
  }

  function compare(state: Session) {
    state.result = '';
    if (!state.ready || state.mode !== 'difference' || !state.matchSize) return;
    const {width, height} = currentCanvas;
    const [current, reference] = state.pixels ??= [rasterPixels(currentCanvas), rasterPixels(referenceCanvas)];
    differenceCanvas.width = width;
    differenceCanvas.height = height;
    const layer = context(differenceCanvas);
    const image = layer.createImageData(width, height);
    const rgba = image.data;
    let changed = 0;
    for (let i = 0; i < rgba.length; i += 4) {
      const delta = pixelDelta(current, reference, i);
      const gray = 255 * .25 + (current[i] * .2126 + current[i + 1] * .7152 + current[i + 2] * .0722) * .75;
      if (delta > state.threshold) {
        changed++;
        const strength = .34 + delta / 255 * .66;
        rgba[i] = gray * (1 - strength) + 210 * strength;
        rgba[i + 1] = gray * (1 - strength) + 18 * strength;
        rgba[i + 2] = gray * (1 - strength) + 112 * strength;
      } else rgba[i] = rgba[i + 1] = rgba[i + 2] = gray;
      rgba[i + 3] = 255;
    }
    layer.putImageData(image, 0, 0);
    const percent = changed / (width * height) * 100;
    state.result = (changed && percent < .01 ? '<0.01' : percent.toFixed(2)) + '% of pixels exceed the tolerance';
  }

  function queueCompare(state: Session) {
    if (state.frame !== undefined) cancelAnimationFrame(state.frame);
    state.frame = requestAnimationFrame(() => {
      if (session !== state) return;
      compare(state);
      present(state);
    });
  }

  async function render(state: Session) {
    state.renderRequest?.abort();
    const request = state.renderRequest = new AbortController();
    const {signal} = request;
    const isCurrent = () => session === state && state.renderRequest === request;
    state.textResult = null;
    state.ready = false;
    state.rendering = true;
    state.pixels = null;
    state.result = '';
    present(state);
    try {
      const [current, reference] = await Promise.all([state.page ? state.document.getPage(state.page) : null,
        state.reference ? state.referenceDocument?.getPage(state.reference) : null]);
      if (!isCurrent()) return;
      const currentSize = current ? size(current) : null, referenceSize = reference ? size(reference) : null;
      const matchSize = sameSize(currentSize, referenceSize);
      if (state.mode === 'text') {
        if (current && reference) {
          const result = await comparePageText(reference, current, signal);
          if (!isCurrent()) return;
          state.textResult = result;
        }
        Object.assign(state, {currentSize, referenceSize, matchSize, ready: true});
        return;
      }
      await withPageRasters(current, reference, state.local ? 'display' : 'print', signal, (left, right) => {
        if (!isCurrent()) return;
        for (const [canvas, buffer] of [[currentCanvas, left], [referenceCanvas, right]] as const) {
          reset(canvas);
          if (!buffer) continue;
          canvas.width = buffer.width;
          canvas.height = buffer.height;
          context(canvas, {willReadFrequently: true}).drawImage(buffer, 0, 0);
        }
        reset(differenceCanvas);
        Object.assign(state, {currentSize, referenceSize, matchSize: matchSize && sameRasterSize(left, right), ready: true});
        if (!state.matchSize) state.mode = 'pair';
        resize(state);
        compare(state);
      });
    } catch (error) {
      if (isCurrent()) state.status = state.mode === 'text' ? (error instanceof Error && error.message) || 'The page text could not be compared.'
        : 'The comparison pages could not be displayed.';
    } finally {
      if (isCurrent()) {
        state.renderRequest = null;
        state.rendering = false;
        present(state);
      }
    }
  }

  function pairedPage(state: Session) {
    return state.pagePairs ? state.pagePairs[state.page - 1] : clamp(state.page + state.offset, state.referencePages);
  }

  function closePageReview(state: Session) {
    state.reviewRequest?.abort();
    state.reviewRequest = null;
    state.pageReview = null;
  }

  function reviewPairs(state: Session) {
    const paired = new Set<number>();
    const pairs = Array.from({length: state.pages}, (_, index) => {
      const page = index + 1;
      const candidate = state.pagePairs ? state.pagePairs[index] : page + state.offset;
      const reference = candidate >= 1 && candidate <= state.referencePages ? candidate : 0;
      if (reference) paired.add(reference);
      return {page, reference};
    });
    for (let reference = 1; reference <= state.referencePages; reference++)
      if (!paired.has(reference)) pairs.push({page: 0, reference});
    return pairs;
  }

  async function reviewPages(state: Session) {
    if (!state.referenceDocument || state.loading) return;
    closePageReview(state);
    const request = state.reviewRequest = new AbortController();
    const {signal} = request;
    const document = state.document, referenceDocument = state.referenceDocument;
    const pairs = reviewPairs(state);
    const {reviewMode: mode, threshold} = state;
    const intent = state.local ? 'display' : 'print';
    const review: PageReview = state.pageReview = {mode, threshold, total: pairs.length, done: 0, empty: 0, entries: [], running: true};
    const isCurrent = () => session === state && state.reviewRequest === request;
    present(state);
    try {
      for (const {page, reference} of pairs) {
        signal.throwIfAborted();
        let kind: ReviewEntry['kind'] | 'same' | 'empty';
        if (!page) kind = 'reference-only';
        else if (!reference) kind = 'current-only';
        else {
          try {
            const [before, after] = await Promise.all([referenceDocument.getPage(reference), document.getPage(page)]);
            signal.throwIfAborted();
            kind = mode === 'appearance' ? await pageAppearanceStatus(after, before, intent, signal, threshold)
              : await pageTextStatus(before, after, signal);
          } catch {
            signal.throwIfAborted();
            kind = 'unavailable';
          }
        }
        if (!isCurrent()) return;
        if (kind === 'empty') review.empty++;
        else if (kind !== 'same') review.entries.push({page, reference, kind});
        review.done++;
        present(state);
      }
    } catch {
      // Cancellation keeps completed results until the reference or pairing changes.
    } finally {
      if (isCurrent()) {
        state.reviewRequest = null;
        review.running = false;
        present(state);
      }
    }
  }

  function showReviewedPage(state: Session, page: number, reference: number) {
    const review = state.pageReview;
    if (!review || state.loading) return;
    const entry = review.entries.find(entry => entry.page === page && entry.reference === reference);
    if (!entry) return;
    state.page = page;
    state.reference = reference;
    const {mode, threshold} = review;
    if (entry.kind === 'appearance') state.threshold = threshold;
    state.mode = entry.kind === 'appearance' ? 'difference' : mode === 'text' && page && reference ? 'text' : 'pair';
    state.status = '';
    viewport.scrollTo(0, 0);
    void render(state);
  }

  async function loadReference(state: Session, prepare: Prepare, opening = 'Opening reference PDF…', choice = '') {
    const version = ++state.fileVersion;
    const isCurrent = () => session === state && state.fileVersion === version;
    state.request?.abort();
    closePageReview(state);
    const request = state.request = new AbortController();
    state.pending?.destroy().catch(() => {});
    state.pending = null;
    state.status = '';
    state.loading = true;
    state.opening = opening;
    state.choice = choice;
    present(state);
    let loader: PDFDocumentLoadingTask | undefined;
    try {
      const {file, label = 'Reference', pagePairs} = await prepare(request.signal);
      if (!isCurrent()) return;
      const loading = loadLocalPdf(state.pdfjs, file);
      loader = state.pending = loading.loader;
      const reference = await loading.document;
      if (!isCurrent()) return;
      const previous = state.referenceLoader;
      state.referenceLoader = loader;
      state.referenceDocument = reference;
      state.referencePages = reference.numPages;
      state.pagePairs = pagePairs;
      state.page ||= 1;
      state.offset = 0;
      state.reference = pairedPage(state);
      state.label = label;
      state.loadedChoice = choice;
      state.file = pagePairs ? label : file.name;
      void render(state);
      previous?.destroy().catch(() => {});
    } catch (error) {
      if (isCurrent()) {
        state.choice = state.loadedChoice;
        state.status = error instanceof Error && error.name !== 'InvalidPDFException' && error.message
          ? error.message : 'The reference PDF could not be opened.';
      }
    } finally {
      if (loader && state.referenceLoader !== loader) loader.destroy().catch(() => {});
      if (isCurrent()) {
        state.pending = null;
        state.request = null;
        state.loading = false;
        present(state);
      }
    }
  }

  function loadDataReference(state: Session, source: Baseline) {
    return loadReference(state, source.prepare, 'Preparing the ' + source.label + ' PDF…', source.id);
  }

  function removeReference(state: Session) {
    closePageReview(state);
    state.page ||= 1;
    state.fileVersion++;
    state.request?.abort();
    state.pending?.destroy().catch(() => {});
    const previous = state.referenceLoader;
    Object.assign(state, {file: '', referenceLoader: null, referenceDocument: null, referencePages: 0, reference: 1,
      pending: null, request: null, status: '', loading: false, offset: 0, mode: 'pair',
      label: 'Reference', pagePairs: null, choice: '', loadedChoice: ''});
    render(state);
    previous?.destroy().catch(() => {});
  }

  component.addEventListener('folio-proof-comparison-command', event => {
    const command = (event as CustomEvent<Command>).detail;
    const {type} = command;
    const state = session;
    if (!state) return;
    if (type === 'file') {void loadReference(state, () => ({file: command.file})); return;}
    if (type === 'data') {
      const reference = state.baselines.find(source => source.id === command.value);
      if (reference && reference.id !== state.choice) void loadDataReference(state, reference);
      return;
    }
    if (type === 'remove') {removeReference(state); return;}
    if (type === 'scan-mode' && (command.value === 'text' || command.value === 'appearance')) {
      if (command.value === state.reviewMode) return;
      state.reviewMode = command.value;
      if (state.pageReview) void reviewPages(state);
      else present(state);
      return;
    }
    if (type === 'scan') {
      if (state.pageReview) {closePageReview(state); present(state);}
      else void reviewPages(state);
      return;
    }
    if (type === 'stop-scan') {state.reviewRequest?.abort(); return;}
    if (type === 'review-page') {showReviewedPage(state, command.page, command.reference); return;}
    if (type === 'page' || type === 'reference') {
      const {value} = command;
      if (!Number.isFinite(value)) return;
      if (type === 'page') {
        state.page = clamp(value, state.pages);
        if (state.referencePages) state.reference = pairedPage(state);
      } else if (state.referencePages) {
        state.reference = clamp(value, state.referencePages);
        if (state.page) {
          closePageReview(state);
          if (state.pagePairs) state.pagePairs[state.page - 1] = state.reference;
          else state.offset = state.reference - state.page;
        }
      }
      state.status = '';
      render(state);
    } else if (type === 'mode' && (command.value === 'pair' || (command.value === 'difference' && state.matchSize)
      || (command.value === 'text' && state.page && state.reference))) {
      const needsRender = state.mode === 'text' || command.value === 'text';
      state.mode = command.value;
      state.status = '';
      if (needsRender) void render(state);
      else {
        resize(state);
        queueCompare(state);
      }
    } else if (type === 'zoom' && (command.value === 'fit' || command.value === '100' || command.value === '150')) {
      state.zoom = command.value;
      resize(state);
      present(state);
    } else if (type === 'threshold' && Number.isFinite(command.value)) {
      state.threshold = Math.max(0, Math.min(64, Math.round(command.value)));
      queueCompare(state);
    }
  });

  function dispose() {
    const state = session;
    session = null;
    if (!state) return;
    state.observer?.disconnect();
    closePageReview(state);
    state.renderRequest?.abort();
    if (state.frame !== undefined) cancelAnimationFrame(state.frame);
    state.request?.abort();
    state.pending?.destroy().catch(() => {});
    state.referenceLoader?.destroy().catch(() => {});
    for (const canvas of [currentCanvas, referenceCanvas, differenceCanvas]) reset(canvas);
  }
  dialog.addEventListener('close', () => {if (!dialog.open) dispose();});

  return {
    open(document: PDFDocumentProxy, pdfjs: PdfJs, title: string, page: number, {local = false, trialName, baselines = []}: ComparisonOptions = {}) {
      if (dialog.open) return;
      dispose();
      const state: Session = session = {document, pdfjs, title, local, trial: baselines.length > 0, trialName, baselines, page, pages: document.numPages,
        choice: '', loadedChoice: '',
        reference: 1, referencePages: 0, zoom: 'fit', mode: 'pair', file: '', label: 'Reference', offset: 0,
        result: '', status: '', threshold: 8,
        reviewMode: 'text', fileVersion: 0, loading: false, ready: false, matchSize: false};
      dialog.showModal();
      state.observer = new ResizeObserver(() => resize(state));
      state.observer.observe(viewport);
      viewport.scrollTo(0, 0);
      void render(state);
      const initial = baselines[1] ?? baselines[0];
      if (initial) void loadDataReference(state, initial);
    },
    close() {
      if (dialog.open) dialog.close();
      dispose();
    }
  };
}
