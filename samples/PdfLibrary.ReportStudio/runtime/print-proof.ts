import type {PDFDocumentProxy, PDFPageProxy, PageViewport, RenderTask} from 'pdfjs-dist';
import type {
  Box, InternalLink, LinkLocation, PageBox, PdfJs, ProofAction, ProofCommand, ProofFocus, ProofIssue,
  ProofOptions, ProofOverlay, ProofPage, ProofPlacements, ProofScene, ProofServices, ProofSession, ProofView, ProofZoom
} from './proof-model.js';
import type {OutputReport} from './report-output.js';
import type {ProofMatch} from './proof-text.js';
import type {NoteCommand} from './proof-notes.js';
import type {ProofReadingCommand, ProofReadingState, ReadingEntry} from './proof-reading.js';
import {findProofText, highlightProofText, paintProofRects, proofPageText} from './proof-text.js';
import {maxProofNotes, maxProofNoteLength} from './proof-notes.js';
import {proofReadingOrder} from './proof-reading.js';
import {proofComparison} from './proof-comparison.js';
import {loadLocalPdf, pdfLoadOptions, validateLocalPdf} from './local-pdf.js';
import {sourceTextRuns} from './pdf-text-placement.js';
import {pdfPageVectors} from './pdf-page-vectors.js';
import {svg} from './scene.js';
import {continuationOrigin} from './template-pagination.js';

const runtime = '/proof-runtime/';
const maxCanvasSide = 2350;
const boxNames = ['Trim', 'Bleed', 'Full sheet'];

function comparisonPageKey(page: ProofPage) {
  if (page.repeatRecord) return JSON.stringify([page.repeatRecord.pageId, page.repeatRecord.key]);
  const origin = continuationOrigin(page);
  return origin ? JSON.stringify(origin) : page.id ?? '';
}

function boundsInViewport(viewport: PageViewport, [left, bottom, right, top]: readonly number[]) {
  const [x, y] = viewport.convertToViewportPoint(left, bottom);
  const [farX, farY] = viewport.convertToViewportPoint(right, top);
  return {x: Math.min(x, farX), y: Math.min(y, farY),
    width: Math.abs(farX - x), height: Math.abs(farY - y)};
}

async function internalLinks(document: PDFDocumentProxy, page: PDFPageProxy): Promise<InternalLink[]> {
  const annotations = await page.getAnnotations({intent: 'display'});
  const links = (annotations as {subtype: string; dest?: string | unknown[] | null; rect: Box}[]).filter(({subtype, dest, rect}) => subtype === 'Link' && dest
    && Array.isArray(rect) && rect.length === 4 && rect.every(Number.isFinite));
  const resolved = await Promise.all(links.map(async ({dest, rect}) => {
    try {
      const destination = typeof dest === 'string' ? await document.getDestination(dest) : dest;
      const ref = Array.isArray(destination) ? destination[0] : null;
      if (ref == null) return null;
      let index: number;
      if (typeof ref === 'number') index = ref;
      else if (typeof ref === 'object' && 'num' in ref && 'gen' in ref
          && typeof ref.num === 'number' && typeof ref.gen === 'number') {
        index = await document.getPageIndex({num: ref.num, gen: ref.gen});
      } else return null;
      return Number.isInteger(index) && index >= 0 && index < document.numPages ? {index, rect} : null;
    } catch {
      return null;
    }
  }));
  return resolved.filter(link => link !== null);
}

function required<T extends Element>(root: ParentNode, selector: string): T {
  const element = root.querySelector<T>(selector);
  if (!element) throw Error('Print Proof element is missing: ' + selector);
  return element;
}

function errorText(error: unknown, fallback: string) {
  return error instanceof Error && error.message ? error.message : fallback;
}

export function printProof({generate, download, review, checkPhotos}: ProofServices) {
  const dialog = required<HTMLDialogElement>(document, '#print-proof');
  const shell = required<HTMLElement>(document, 'folio-print-proof');
  const control = (name: string) => required<HTMLElement>(dialog, '#proof-' + name);
  const list = control('pages'), viewport = control('viewport'), mount = control('page');
  const pager = required(dialog, 'folio-proof-pager'), find = required(dialog, 'folio-proof-find');
  const notes = control('notes'), reading = control('reading');
  let box: PageBox = '0', zoom: ProofZoom = 'fit', message = '', details = '';
  let proof: ProofSession | null = null, drawing: RenderTask | null = null, overlay: ProofOverlay | null = null;
  let pageIndex = 0, drawVersion = 0;
  let observer: ResizeObserver | null = null;
  let activeMatch: ProofMatch | null = null, revealMatch = false;
  let notesOpen = false, readingOpen = false;
  const printGuides = control('guides');
  const comparison = proofComparison();
  let readingVersion = 0, readingEntries: ReadingEntry[] = [];
  let selectedReading: ReadingEntry | undefined, revealReading = false;
  let pickingNote = false;

  function canChangeNotes() {
    const id = proof?.scene.pages[pageIndex]?.id;
    return Boolean(id && proof?.updateNotes && proof.pageIds?.has(id));
  }

  function paintNotes() {
    if (!proof?.boxes || !overlay || overlay.index !== pageIndex) return;
    const {noteLayer, pickLayer, pageViewport, clip, canvas} = overlay;
    noteLayer.replaceChildren();
    pickLayer.hidden = !notesOpen || !pickingNote;
    if (!notesOpen) return;
    const trim = proof.boxes[pageIndex][0];
    const owner = proof.scene.pages[pageIndex];
    if (owner.width === undefined || owner.height === undefined) return;
    for (const [index, note] of (owner.proofNotes ?? []).entries()) {
      if (note.x > owner.width || note.y > owner.height) continue;
      const [left, top] = pageViewport.convertToViewportPoint(trim[0] + note.x, trim[3] - note.y);
      const x = left - clip.x, y = top - clip.y;
      if (x < -.001 || y < -.001 || x > clip.width + .001 || y > clip.height + .001) continue;
      const pin = document.createElement('button');
      pin.type = 'button';
      pin.textContent = String(index + 1);
      pin.className = 'proof-note-pin';
      pin.dataset.resolved = String(note.resolved);
      pin.setAttribute('aria-label', 'Open review note ' + (index + 1));
      pin.style.left = x / canvas.width * 100 + '%';
      pin.style.top = y / canvas.height * 100 + '%';
      pin.addEventListener('click', () =>
        notes.dispatchEvent(new CustomEvent('folio-proof-note-select', {detail: note.id})));
      noteLayer.append(pin);
    }
  }

  function presentNotes() {
    const owner = proof?.scene.pages[pageIndex];
    let detail = null;
    if (proof && owner && notesOpen) {
      const {id, name, width, height, proofNotes = []} = owner;
      const page = id && width !== undefined && height !== undefined && proof.pageIds?.has(id) ? {id, name, width, height, notes: proofNotes} : null;
      detail = {page, editable: Boolean(canChangeNotes()), picking: pickingNote,
        maxNotes: maxProofNotes, maxLength: maxProofNoteLength};
    }
    notes.dispatchEvent(new CustomEvent('folio-proof-notes-state', {detail}));
    paintNotes();
  }

  function focusShell(target: ProofFocus) {
    shell.dispatchEvent(new CustomEvent('folio-print-proof-focus', {detail: target}));
  }

  function showNotes(open: boolean, restoreFocus = true) {
    if (open && readingOpen) showReading(false, false);
    pickingNote = false;
    notesOpen = open;
    presentNotes();
    presentShell();
    if (!open && restoreFocus && proof && dialog.open) focusShell('notes-toggle');
  }

  function presentReading(status = '') {
    reading.dispatchEvent(new CustomEvent<ProofReadingState | null>('folio-proof-reading-state', {detail: !readingOpen ? null
      : {page: pageIndex, entries: readingEntries, status}}));
  }

  async function loadReading() {
    const snapshot = proof, index = pageIndex, version = ++readingVersion;
    readingEntries = [];
    selectedReading = undefined;
    revealReading = false;
    if (!snapshot?.document || !readingOpen) return;
    const isCurrent = () => proof === snapshot && readingVersion === version;
    presentReading('Reading tags from the PDF…');
    paintReading();
    try {
      const entries = await proofReadingOrder({document: snapshot.document, text: snapshot.text, reading: snapshot.reading}, index);
      if (!isCurrent()) return;
      readingEntries = entries;
      presentReading(entries.length ? '' : 'No reading tags on this page.');
    } catch {
      if (isCurrent()) presentReading('The PDF reading tags could not be displayed.');
    }
  }

  function showReading(open: boolean, restoreFocus = true) {
    readingOpen = open;
    if (open) {
      if (notesOpen) showNotes(false, false);
      presentShell();
      focusShell('reading');
      loadReading();
    } else {
      readingVersion++;
      readingEntries = [];
      selectedReading = undefined;
      revealReading = false;
      presentReading();
      paintReading();
      presentShell();
      if (restoreFocus && proof && dialog.open) focusShell('reading-toggle');
    }
  }

  function paintReading() {
    if (!overlay) return;
    const {root, readingMarks, textLayer, text, index} = overlay;
    readingMarks.replaceChildren();
    if (!readingOpen || !text || !textLayer || index !== pageIndex || !selectedReading) return;
    const ink = selectedReading.items.flatMap(item => {
      const span = textLayer.textDivs[item];
      if (!span?.textContent?.trim()) return [];
      return [...span.getClientRects()];
    });
    const regions = selectedReading.hasChildren && ink.length ? [ink.reduce<Pick<DOMRectReadOnly, 'left' | 'top' | 'right' | 'bottom'>>((bounds, rect) => ({
      left: Math.min(bounds.left, rect.left), top: Math.min(bounds.top, rect.top),
      right: Math.max(bounds.right, rect.right), bottom: Math.max(bounds.bottom, rect.bottom)
    }), ink[0])] : ink;
    const marks = paintProofRects(regions, root, 'proof-reading-match');
    readingMarks.append(...marks);
    if (revealReading) {
      marks[0]?.scrollIntoView({block: 'nearest', inline: 'nearest'});
      revealReading = false;
    }
  }

  function placeNote(event: MouseEvent, current: ProofOverlay) {
    if (!proof?.boxes || current !== overlay || !pickingNote) return;
    const {pickLayer, canvas, clip, pageViewport} = current;
    const rect = pickLayer.getBoundingClientRect();
    const [horizontal, vertical] = pageViewport.convertToPdfPoint(
      clip.x + (event.clientX - rect.left) / rect.width * canvas.width,
      clip.y + (event.clientY - rect.top) / rect.height * canvas.height);
    const trim = proof.boxes[pageIndex][0], owner = proof.scene.pages[pageIndex];
    const x = horizontal - trim[0], y = trim[3] - vertical;
    if (owner.width === undefined || owner.height === undefined || x < 0 || y < 0 || x > owner.width || y > owner.height) return;
    pickingNote = false;
    presentNotes();
    notes.dispatchEvent(new CustomEvent('folio-proof-note-position', {detail: {
      x: Number(x.toFixed(2)), y: Number(y.toFixed(2))
    }}));
  }


  function guideBoxes() {
    const [trim, bleed] = proof?.boxes?.[pageIndex] ?? [];
    return {trim, bleed, separateBleed: Boolean(trim && bleed && bleed.some((value, index) => value !== trim[index]))};
  }

  function presentPrintGuides() {
    const {trim, separateBleed} = guideBoxes();
    printGuides.dispatchEvent(new CustomEvent('folio-proof-guides-state', {detail: {
      available: Boolean(proof?.document && trim), enabled: Boolean(proof?.guides), separateBleed
    }}));
  }

  function paintPrintGuides() {
    if (!overlay || overlay.index !== pageIndex) return;
    const {root, canvas, pageViewport, clip} = overlay;
    root.querySelector('.proof-print-guides')?.remove();
    if (!proof?.guides) return;
    const {trim, bleed, separateBleed} = guideBoxes();
    if (!trim) return;
    const layer = svg('svg', {class: 'proof-print-guides', 'aria-hidden': 'true',
      viewBox: '0 0 ' + canvas.width + ' ' + canvas.height, preserveAspectRatio: 'none'});
    function outline(bounds: Box, kind: 'trim' | 'bleed') {
      const rect = boundsInViewport(pageViewport, bounds);
      layer.append(svg('rect', {x: rect.x - clip.x, y: rect.y - clip.y, width: rect.width, height: rect.height,
        class: 'proof-guide-outline ' + kind}));
    }
    if (separateBleed && bleed) outline(bleed, 'bleed');
    outline(trim, 'trim');
    root.insertBefore(layer, overlay.noteLayer);
  }

  function presentNavigation() {
    const detail = proof ? {page: pageIndex, pages: proof.navigation, local: Boolean(proof.file), go: showPage} : null;
    pager.dispatchEvent(new CustomEvent('folio-proof-navigation-state', {detail}));
    list.dispatchEvent(new CustomEvent('folio-proof-navigation-state', {detail}));
  }

  function presentShell() {
    const detail: ProofView | null = proof ? {
      ...proof.presentation,
      ready: Boolean(proof.document),
      download: Boolean(proof.bytes),
      pageReady: overlay?.index === pageIndex && !proof.placementPending,
      back: proof.history.length > 0,
      notes: notesOpen,
      reading: readingOpen,
      box, zoom, message, details
    } : null;
    shell.dispatchEvent(new CustomEvent('folio-print-proof-state', {detail}));
  }

  function setStatus(text: string, pageDetails = details) {
    message = text;
    details = pageDetails;
    presentShell();
  }

  function updatedControls() {
    presentNavigation();
    presentShell();
    presentPrintGuides();
  }

  function clearPage() {
    observer?.disconnect();
    observer = null;
    overlay?.textLayer?.cancel();
    overlay = null;
    const old = mount.querySelector('canvas');
    mount.replaceChildren();
    if (old) old.width = old.height = 0;
  }

  function paintMatch() {
    if (!overlay) return;
    const {root, marks, textLayer, text, index} = overlay;
    const active = activeMatch;
    marks.replaceChildren();
    if (!text || !textLayer || active?.index !== index) return;
    const painted = highlightProofText(active, text, textLayer.textDivs, root);
    marks.append(...painted);
    if (revealMatch) {
      painted[0]?.scrollIntoView({block: 'nearest', inline: 'nearest'});
      revealMatch = false;
    }
  }

  function presentFind(snapshot: ProofSession | null) {
    const document = snapshot?.document;
    const detail = snapshot && document ? {
      local: Boolean(snapshot.file),
      page: () => pageIndex,
      search: (term: string, isCurrent: () => boolean) => findProofText({document, text: snapshot.text}, term, () => snapshot === proof && isCurrent()),
      select(match: ProofMatch | null) {
        if (snapshot !== proof) return;
        activeMatch = match;
        revealMatch = Boolean(match);
        if (match) showPage(match.index);
        else paintMatch();
      }
    } : null;
    find.dispatchEvent(new CustomEvent('folio-proof-find-session', {detail}));
  }

  function restoreLinkLocation(location?: LinkLocation) {
    if (!location) return;
    viewport.scrollTo(location.x, location.y);
    const link = [...mount.querySelectorAll<HTMLAnchorElement>('[data-proof-link]')].find(anchor => anchor.dataset.proofLink === location.link);
    (link ?? mount.querySelector('canvas'))?.focus({preventScroll: true});
  }

  function mountLayers(canvas: HTMLCanvasElement, links: InternalLink[], pageViewport: PageViewport,
    clip: ProofOverlay['clip'], baseViewport: PageViewport, bounds: readonly number[], snapshot: ProofSession,
    pdfPage: PDFPageProxy, fit: boolean) {
    const {document: pdfDocument, pdfjs} = snapshot;
    if (!pdfDocument || !pdfjs) return;
    const root = document.createElement('div');
    root.className = 'proof-overlays';
    const textClip = document.createElement('div');
    textClip.className = 'proof-text-clip';
    const documentText = document.createElement('div');
    documentText.className = 'proof-text';
    documentText.style.setProperty('--total-scale-factor', String(baseViewport.scale * baseViewport.userUnit));
    textClip.append(documentText);
    const marks = document.createElement('div');
    marks.className = 'proof-matches';
    marks.setAttribute('aria-hidden', 'true');
    const readingMarks = document.createElement('div');
    readingMarks.className = 'proof-reading-marks';
    readingMarks.setAttribute('aria-hidden', 'true');
    root.append(textClip, marks, readingMarks);
    const layer = document.createElement('nav');
    layer.className = 'proof-links';
    layer.setAttribute('aria-label', 'Links on PDF page');
    for (const [linkIndex, {index, rect}] of links.entries()) {
      const target = snapshot.scene.pages[index];
      if (!target) continue;
      const bounds = boundsInViewport(pageViewport, rect);
      const x = Math.max(0, bounds.x - clip.x), y = Math.max(0, bounds.y - clip.y);
      const right = Math.min(clip.width, bounds.x + bounds.width - clip.x);
      const bottom = Math.min(clip.height, bounds.y + bounds.height - clip.y);
      if (right <= x || bottom <= y) continue;
      const anchor = document.createElement('a');
      anchor.href = '#proof-page';
      anchor.dataset.proofLink = String(linkIndex);
      anchor.title = 'Go to ' + target.name;
      anchor.setAttribute('aria-label', anchor.title);
      anchor.style.left = x / canvas.width * 100 + '%';
      anchor.style.top = y / canvas.height * 100 + '%';
      anchor.style.width = (right - x) / canvas.width * 100 + '%';
      anchor.style.height = (bottom - y) / canvas.height * 100 + '%';
      anchor.addEventListener('click', event => {
        event.preventDefault();
        if (snapshot !== proof || index === pageIndex) return;
        snapshot.history.push({index: pageIndex, box, zoom,
          x: viewport.scrollLeft, y: viewport.scrollTop, link: anchor.dataset.proofLink});
        showPage(index, {x: 0, y: 0});
      });
      layer.append(anchor);
    }
    if (layer.childElementCount) root.append(layer);
    const noteLayer = document.createElement('div'), pickLayer = document.createElement('div');
    noteLayer.className = 'proof-note-markers';
    pickLayer.className = 'proof-note-pick';
    pickLayer.setAttribute('aria-hidden', 'true');
    root.append(noteLayer, pickLayer);
    const current: ProofOverlay = overlay = {root, marks, readingMarks, index: pageIndex, noteLayer, pickLayer,
      pageViewport, baseViewport, clip, canvas};
    pickLayer.addEventListener('click', event => placeNote(event, current));
    const baseClip = boundsInViewport(baseViewport, bounds);
    function position() {
      if (overlay !== current || !canvas.isConnected) return;
      const surface = canvas.getBoundingClientRect(), frame = mount.getBoundingClientRect();
      const scale = Math.min(surface.width / canvas.width, surface.height / canvas.height);
      const width = fit ? canvas.width * scale : surface.width;
      const height = fit ? canvas.height * scale : surface.height;
      root.style.left = surface.left - frame.left + (surface.width - width) / 2 + 'px';
      root.style.top = surface.top - frame.top + (surface.height - height) / 2 + 'px';
      root.style.width = width + 'px';
      root.style.height = height + 'px';
      const scaleX = width * pageViewport.scale / canvas.width;
      const scaleY = height * pageViewport.scale / canvas.height;
      documentText.style.transform = `translate(${-baseClip.x * scaleX}px,${-baseClip.y * scaleY}px) scale(${scaleX},${scaleY})`;
      paintMatch();
      paintReading();
    }
    mount.append(root);
    position();
    paintNotes();
    paintPrintGuides();
    observer = new ResizeObserver(position);
    observer.observe(canvas);
    observer.observe(mount);
    proofPageText({document: pdfDocument, text: snapshot.text}, current.index, pdfPage).then(async text => {
      if (overlay !== current) return;
      const textLayer = current.textLayer = new pdfjs.TextLayer({textContentSource: text.content,
        container: documentText, viewport: baseViewport});
      documentText.style.width = baseViewport.width + 'px';
      documentText.style.height = baseViewport.height + 'px';
      await textLayer.render();
      if (overlay !== current) return;
      current.text = text;
      paintMatch();
      paintReading();
    }).catch(() => {});
  }

  async function showPage(index: number, location?: LinkLocation) {
    if (!proof || index < 0 || index >= proof.scene.pages.length) return;
    if (pageIndex !== index) pickingNote = false;
    const previousIndex = pageIndex;
    pageIndex = index;
    updatedControls();
    if (previousIndex !== index) {
      if (overlay) {overlay.noteLayer.replaceChildren(); overlay.pickLayer.hidden = true;}
      presentNotes();
      if (readingOpen) loadReading();
    }
    const pdfDocument = proof.document;
    if (!pdfDocument) return;
    const boxName = proof.file ? 'PDF page' : boxNames[Number(box)];
    if (viewport.dataset.page === String(index + 1) && viewport.dataset.box === boxName
        && viewport.dataset.zoom === zoom) {
      restoreLinkLocation(location);
      paintMatch();
      return;
    }
    const snapshot = proof, version = ++drawVersion;
    const selectedBox = Number(box), fit = zoom === 'fit';
    const zoomFactor = fit ? 1 : Number(zoom) / 100;
    const isCurrent = () => snapshot === proof && version === drawVersion && dialog.open;
    drawing?.cancel();
    clearPage();
    delete viewport.dataset.page;
    delete viewport.dataset.box;
    delete viewport.dataset.zoom;
    viewport.scrollTo(0, 0);
    setStatus('Rendering page ' + (index + 1) + '…', '');
    let canvas: HTMLCanvasElement | null = null, task: RenderTask | undefined;
    try {
      const page = await pdfDocument.getPage(index + 1);
      if (!isCurrent()) return;
      let pendingLinks = snapshot.links.get(index);
      if (!pendingLinks) {
        pendingLinks = internalLinks(pdfDocument, page).catch(() => []);
        snapshot.links.set(index, pendingLinks);
      }
      const bounds = snapshot.file ? page.view : snapshot.boxes?.[index]?.[selectedBox];
      if (!bounds) throw Error('This page has no proof bounds.');
      const viewportAtOne = page.getViewport({scale: 1});
      const {width, height} = boundsInViewport(viewportAtOne, bounds);
      const cssScale = zoomFactor * 96 / 72;
      const pixelScale = Math.min(cssScale * Math.min(devicePixelRatio, 2), maxCanvasSide / Math.max(width, height));
      const pageViewport = page.getViewport({scale: pixelScale});
      const clip = boundsInViewport(pageViewport, bounds);
      canvas = document.createElement('canvas');
      canvas.width = Math.max(1, Math.ceil(clip.width));
      canvas.height = Math.max(1, Math.ceil(clip.height));
      canvas.setAttribute('role', 'img');
      canvas.tabIndex = -1;
      canvas.setAttribute('aria-label', snapshot.file ? 'PDF page ' + (index + 1)
        : 'PDF proof, page ' + (index + 1) + ', ' + snapshot.scene.pages[index].name);
      const canvasStyle = canvas.style;
      const cssWidth = width * cssScale, cssHeight = height * cssScale;
      canvasStyle.setProperty('--proof-width', cssWidth + 'px');
      canvasStyle.setProperty('--proof-height', cssHeight + 'px');
      mount.classList.toggle('fit', fit);
      task = drawing = page.render({canvas, viewport: pageViewport, transform: [1, 0, 0, 1, -clip.x, -clip.y],
        background: '#fff', intent: snapshot.file ? 'display' : 'print'});
      const [, links] = await Promise.all([task.promise, pendingLinks]);
      if (!isCurrent()) return;
      mount.replaceChildren(canvas);
      mountLayers(canvas, links, pageViewport, clip, viewportAtOne, bounds, snapshot, page, fit);
      canvas = null;
      viewport.dataset.page = String(index + 1);
      viewport.dataset.box = boxName;
      viewport.dataset.zoom = zoom;
      details = boxName + ' · ' +
        width.toLocaleString(undefined, {maximumFractionDigits: 2}) + ' × ' +
        height.toLocaleString(undefined, {maximumFractionDigits: 2}) + ' pt';
      message = '';
      updatedControls();
      restoreLinkLocation(location);
    } catch (error) {
      if (isCurrent()) setStatus(errorText(error, 'This proof page could not be displayed.'));
    } finally {
      if (drawing === task) drawing = null;
      if (canvas) canvas.width = canvas.height = 0;
    }
  }

  async function openScene(source: {report: OutputReport} | {file: File}, from: number, issues: ProofIssue[],
    {preview = false, pageIds, updateNotes, placeReference, placeText, placePhotos, placeVectors, trialName, baselines = []}: ProofOptions = {}) {
    if (dialog.open) return;
    const file = 'file' in source ? source.file : undefined;
    const report = 'report' in source ? source.report : undefined;
    const scene: ProofScene = 'file' in source ? {title: source.file.name, pages: []} : source.report;
    const local = Boolean(file);
    const presentation: ProofSession['presentation'] = {
      local,
      title: scene.title + (preview ? ' · ' + (trialName ?? 'Trial data') : ''),
      comparing: baselines.length > 1 ? 'Compare editions' : baselines.length === 1 ? 'Compare with project data' : 'Compare PDF',
      issueCount: issues.length,
      review: !preview && issues.length > 0,
      trialIssues: preview ? issues.map(issue => ({
        text: 'Page ' + (issue.index + 1) + ' · ' + issue.entry.name + ' · '
          + (issue.warning ? 'Warning · ' : '') + issue.detail,
        omittedText: issue.omittedText
      })) : [],
      placeReference: Boolean(placeReference),
      placeText: Boolean(placeText),
      placePhotos: Boolean(placePhotos),
      placeVectors: Boolean(placeVectors)
    };
    const snapshot: ProofSession = proof = {scene, report, issues, preview, pageIds, updateNotes, file, placeReference, placeText, placePhotos, placeVectors, trialName, baselines, presentation,
      request: new AbortController(),
      links: new Map(), text: new Map(), reading: new Map(), history: [], navigation: []};
    pageIndex = from;
    dialog.returnValue = '';
    details = '';
    message = local ? 'Opening PDF…' : 'Preparing the native PDF…';
    box = '0';
    zoom = 'fit';
    snapshot.navigation = scene.pages.map(({name}, index) => ({name, label: String(index + 1)}));
    updatedControls();
    dialog.showModal();
    try {
      const pdfjsPromise = (import(runtime + 'pdf.min.mjs') as Promise<PdfJs>).catch(() => {
        throw Error('The print proof runtime is missing. Install the local PDF.js assets using the studio setup instructions.');
      });
      const output = 'file' in source ? Promise.resolve({bytes: source.file, boxes: undefined, artwork: undefined})
        : generate(source.report, snapshot.request.signal);
      const [generated, pdfjs] = await Promise.all([output, pdfjsPromise]);
      const {bytes, boxes, artwork} = generated;
      if (artwork) {
        snapshot.scene = artwork;
        snapshot.report = artwork;
      }
      if (snapshot !== proof) return;
      if (!local) snapshot.bytes = bytes;
      snapshot.boxes = boxes;
      updatedControls();
      pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
      snapshot.pdfjs = pdfjs;
      if (file) {
        const {loader, document} = loadLocalPdf(pdfjs, file);
        snapshot.loader = loader;
        snapshot.document = await document;
      } else {
        const data = new Uint8Array(await bytes.arrayBuffer());
        if (snapshot !== proof) return;
        snapshot.loader = pdfjs.getDocument({...pdfLoadOptions, data});
        snapshot.document = await snapshot.loader.promise;
      }
      if (snapshot !== proof) return;
      const labels = await snapshot.document.getPageLabels().catch(() => null);
      if (snapshot !== proof) return;
      if (local) {
        snapshot.bytes = bytes;
        scene.pages = Array.from({length: snapshot.document.numPages}, (_, index) => ({name: 'Page ' + (index + 1)}));
      }
      snapshot.navigation = snapshot.scene.pages.map(({name}, index) => ({name, label: labels?.[index] ?? String(index + 1)}));
      presentFind(snapshot);
      await showPage(pageIndex);
    } catch (error) {
      if (snapshot !== proof) return;
      snapshot.request.abort();
      if (local) void snapshot.loader?.destroy().catch(() => {});
      setStatus(errorText(error, 'The PDF proof could not be prepared.'));
    }
  }

  function open(report: OutputReport, from: number, issues: ProofIssue[], options?: ProofOptions) {
    return openScene({report}, from, issues, options);
  }

  function openFile(file: File, placements: ProofPlacements = {}, index = 0) {
    validateLocalPdf(file);
    return openScene({file}, index, [], placements);
  }

  function close() {
    if (dialog.open) return;
    const snapshot = proof;
    proof = null;
    comparison.close();
    drawVersion++;
    drawing?.cancel();
    drawing = null;
    snapshot?.request.abort();
    snapshot?.loader?.destroy().catch(() => {});
    clearPage();
    activeMatch = null;
    revealMatch = false;
    presentFind(null);
    presentNavigation();
    presentPrintGuides();
    showNotes(false, false);
    showReading(false, false);
    delete viewport.dataset.page;
    delete viewport.dataset.box;
    delete viewport.dataset.zoom;
    if (dialog.returnValue === 'review' && snapshot?.report && snapshot.issues.length) review(snapshot.issues, snapshot.report);
  }

  printGuides.addEventListener('folio-proof-guides-toggle', event => {
    const enabled = (event as CustomEvent<unknown>).detail;
    if (!proof?.document || !guideBoxes().trim || typeof enabled !== 'boolean') return;
    proof.guides = enabled;
    presentPrintGuides();
    if (enabled && box !== '2') {
      box = '2';
      showPage(pageIndex);
    } else paintPrintGuides();
  });
  reading.addEventListener('folio-proof-reading-command', event => {
    const action = (event as CustomEvent<ProofReadingCommand>).detail;
    if (action.type === 'close') {showReading(false); return;}
    selectedReading = readingEntries.find(entry => entry.id === action.id);
    revealReading = true;
    paintReading();
  });
  notes.addEventListener('folio-proof-note-command', event => {
    const action = (event as CustomEvent<NoteCommand>).detail;
    if (action.type === 'close') {showNotes(false); return;}
    if (!proof?.updateNotes || !canChangeNotes()) return;
    if (action.type === 'pick' || action.type === 'cancel-pick') {
      pickingNote = action.type === 'pick';
      presentNotes();
      return;
    }
    const current = proof.scene.pages[pageIndex];
    if (!current.id) return;
    try {
      current.proofNotes = proof.updateNotes(current.id, action);
      pickingNote = false;
      presentNotes();
    } catch (error) {
      notes.dispatchEvent(new CustomEvent('folio-proof-note-error', {detail: errorText(error, 'The note could not be updated.')}));
    }
  });
  function compare() {
    const snapshot = proof;
    if (!snapshot?.document || !snapshot.pdfjs) return;
    const baselines = snapshot.baselines.map(source => ({
      id: source.id, label: source.label, async prepare(signal: AbortSignal) {
        const output = await source.output();
        signal.throwIfAborted();
        const pages = new Map(output.pages.map((page, index) => [comparisonPageKey(page), index + 1]));
        const pagePairs = snapshot.scene.pages.map(page => pages.get(comparisonPageKey(page)) ?? 0);
        const {bytes} = await generate(output, signal);
        return {file: new File([bytes], 'Reference data.pdf', {type: 'application/pdf'}), label: source.label, pagePairs};
      }
    }));
    comparison.open(snapshot.document, snapshot.pdfjs, snapshot.scene.title, pageIndex + 1,
      {local: Boolean(snapshot.file), trialName: snapshot.trialName, baselines});
  }

  function downloadPdf() {
    if (proof?.bytes) download(proof.bytes, '.pdf',
      proof.trialName?.replace(/(?:\.data)?\.json$/i, '') || proof.scene.title, proof.file?.name);
  }

  async function placeReference(addPage: boolean) {
    const snapshot = proof, rendered = overlay;
    if (!snapshot?.placeReference || rendered?.index !== pageIndex || snapshot.placementPending) return;
    snapshot.placementPending = true;
    updatedControls();
    try {
      const blob = await new Promise<Blob | null>(resolve => rendered.canvas.toBlob(resolve));
      if (snapshot !== proof || rendered !== overlay || !dialog.open) return;
      if (!blob) throw Error('This PDF page could not be copied to the canvas.');
      const {width, height} = rendered.baseViewport;
      snapshot.placeReference({blob, width, height, index: pageIndex, addPage});
      dialog.close();
    } catch (error) {
      if (snapshot === proof && rendered === overlay) setStatus(errorText(error, 'This PDF page could not be imported.'));
    } finally {
      snapshot.placementPending = false;
      if (snapshot === proof) updatedControls();
    }
  }
  async function placeText() {
    const snapshot = proof, rendered = overlay, index = pageIndex;
    if (!snapshot?.placeText || !snapshot.document || !snapshot.pdfjs || rendered?.index !== index || snapshot.placementPending) return;
    snapshot.placementPending = true;
    updatedControls();
    try {
      const {content} = await proofPageText({document: snapshot.document, text: snapshot.text}, index);
      if (snapshot !== proof || rendered !== overlay || !dialog.open) return;
      const text = sourceTextRuns(content, rendered.baseViewport, snapshot.pdfjs.Util.transform);
      if (!text.runs.length) throw Error(text.skipped
        ? 'This page has no text Folio can place as editable horizontal text.'
        : 'This page has no selectable text to import.');
      snapshot.placeText(text, index + 1);
      dialog.close();
    } catch (error) {
      if (snapshot === proof && rendered === overlay) setStatus(errorText(error, 'This PDF page could not be imported.'));
    } finally {
      snapshot.placementPending = false;
      if (snapshot === proof) updatedControls();
    }
  }

  async function placePhotos() {
    const snapshot = proof, rendered = overlay, index = pageIndex;
    if (!snapshot?.placePhotos || !snapshot.document || !snapshot.pdfjs || rendered?.index !== index || snapshot.placementPending) return;
    const isCurrent = () => snapshot === proof && rendered === overlay && dialog.open;
    snapshot.placementPending = true;
    updatedControls();
    setStatus('Recovering photos from page ' + (index + 1) + '…');
    try {
      const page = await snapshot.document.getPage(index + 1);
      if (!isCurrent()) return;
      await snapshot.placePhotos(snapshot.pdfjs, page, index + 1, {signal: snapshot.request.signal, isCurrent});
      if (isCurrent()) dialog.close();
    } catch (error) {
      if (isCurrent()) setStatus(errorText(error, 'This PDF page could not be imported.'));
    } finally {
      snapshot.placementPending = false;
      if (snapshot === proof) updatedControls();
    }
  }

  async function placeVectors() {
    const snapshot = proof, rendered = overlay, index = pageIndex;
    if (!snapshot?.placeVectors || !snapshot.document || !snapshot.pdfjs || rendered?.index !== index || snapshot.placementPending) return;
    const isCurrent = () => snapshot === proof && rendered === overlay && dialog.open;
    snapshot.placementPending = true;
    updatedControls();
    setStatus('Recovering vector shapes…');
    try {
      const page = await snapshot.document.getPage(index + 1);
      const ops = snapshot.pdfjs.OPS;
      const list = await page.getOperatorList({intent:'display', annotationMode:snapshot.pdfjs.AnnotationMode.DISABLE});
      if (!isCurrent()) return;
      const source = pdfPageVectors(list, rendered.baseViewport, ops);
      snapshot.placeVectors(source, index + 1);
      dialog.close();
    } catch (error) {
      if (isCurrent()) setStatus(errorText(error, 'This PDF page could not be imported.'));
    } finally {
      snapshot.placementPending = false;
      if (snapshot === proof) updatedControls();
    }
  }

  function backToLink() {
    const location = proof?.history.pop();
    if (!location) return;
    box = location.box;
    zoom = location.zoom;
    showPage(location.index, location);
  }

  function setView(action: 'box' | 'zoom', value: PageBox | ProofZoom) {
    if (!proof?.document) return;
    if (action === 'box') {
      if (proof.file || (value !== '0' && value !== '1' && value !== '2')) return;
      box = value;
    } else {
      if (value !== 'fit' && value !== '100' && value !== '150') return;
      zoom = value;
    }
    revealMatch = activeMatch?.index === pageIndex;
    showPage(pageIndex);
  }

  const commands: Record<ProofAction, () => void> = {
    close: () => dialog.close(),
    review: () => dialog.close('review'),
    resolution: () => { if (proof?.report) checkPhotos(proof.report, proof.preview); },
    compare, download: downloadPdf,
    'use-reference': () => placeReference(false),
    'add-tracing-page': () => placeReference(true),
    'import-text': placeText,
    'import-photos': placePhotos,
    'import-vectors': placeVectors,
    notes: () => showNotes(!notesOpen),
    reading: () => showReading(!readingOpen),
    back: backToLink
  };
  shell.addEventListener('folio-print-proof-command', event => {
    const command = (event as CustomEvent<ProofCommand>).detail;
    const {action} = command;
    if (!proof || !dialog.open) return;
    if (action === 'box' || action === 'zoom') setView(action, command.value);
    else if (Object.hasOwn(commands, action)) commands[action]();
  });

  dialog.addEventListener('copy', event => {
    const selection = document.getSelection();
    if (!event.clipboardData || !selection || selection.isCollapsed
        || !overlay?.root.querySelector('.proof-text')?.contains(selection.anchorNode)) return;
    event.clipboardData.setData('text/plain', selection.toString());
    event.preventDefault();
  });
  dialog.addEventListener('close', close);
  dialog.addEventListener('keydown', event => {
    if ((event.ctrlKey || event.metaKey) && event.key.toLowerCase() === 'f' && proof?.document) {
      event.preventDefault();
      find.dispatchEvent(new Event('folio-proof-find-open'));
      return;
    }
    if (event.key === 'Escape' && pickingNote) {
      event.preventDefault();
      pickingNote = false;
      presentNotes();
      return;
    }
    if (event.key === 'Escape' && !find.dispatchEvent(new Event('folio-proof-find-escape', {cancelable: true}))) {
      event.preventDefault();
      return;
    }
    if (event.key === 'Escape' && readingOpen) {
      event.preventDefault();
      showReading(false);
      return;
    }
    if ((event.target instanceof Element && event.target.matches('input, select, textarea')) || (!['ArrowLeft', 'ArrowRight'].includes(event.key))) return;
    event.preventDefault();
    showPage(pageIndex + (event.key === 'ArrowLeft' ? -1 : 1));
  });
  return {open, openFile, dismiss() { if (dialog.open) dialog.close(); }, get active() { return dialog.open; }};
}
