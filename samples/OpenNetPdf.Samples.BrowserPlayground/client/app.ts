import { chart, layout } from './examples.js';
import { CompilerSession } from './compiler-session.js';

import { editor, diagnostics, enableSuggestions } from './editor.js';
const example = document.querySelector('select')!;
const output = document.querySelector('output')!;
const preview = document.querySelector('#preview')!;
const size = document.querySelector('#size')!;
const download = document.querySelector<HTMLAnchorElement>('#download')!;
const run = document.querySelector<HTMLButtonElement>('#run')!;
const stop = document.querySelector<HTMLButtonElement>('#stop')!;
const live = document.querySelector<HTMLInputElement>('#live')!;
editor.setValue(chart);
let worker: CompilerSession | undefined;
let runs = 0;
let activated = false;
let revision = 0;
let timer = 0;
let pending = 0;

function status(state: string, text: string) {
  output.dataset.state = state;
  output.textContent = text;
}

function discard() {
  if (download.hasAttribute('href')) URL.revokeObjectURL(download.href);
  download.removeAttribute('href');
  size.textContent = '';
  preview.replaceChildren();
  delete output.dataset.sample;
}

function retire() {
  worker?.terminate();
  worker = undefined;
  runs = 0;
}

let queued = false;
function finish() {
  clearTimeout(timer);
  run.disabled = false;
  stop.disabled = true;
  if (queued && live.checked) queueMicrotask(execute);
  queued = false;

}

function cancel(message: string) {
  revision++;
  queued = false;
  clearTimeout(pending);
  retire();
  discard();
  finish();
  status('error', message);
}

async function render(pdf: Uint8Array<ArrayBuffer>) {
  const url = './pdf.min.mjs';
  const library: typeof import('pdfjs-dist') = await import(url);
  library.GlobalWorkerOptions.workerSrc = './pdf.worker.min.mjs';
  const task = library.getDocument({data: pdf.slice(), useSystemFonts: false});
  try {
    const documentPdf = await task.promise;
    const page = await documentPdf.getPage(1);
    const viewport = page.getViewport({scale: 1});
    const scale = Math.min(2, 1600 / Math.max(viewport.width, viewport.height));
    const scaled = page.getViewport({scale});
    const canvas = document.createElement('canvas');
    canvas.width = Math.ceil(scaled.width);
    canvas.height = Math.ceil(scaled.height);
    canvas.setAttribute('aria-label', 'Generated PDF, page one');
    await page.render({canvas, viewport: scaled}).promise;
    return {canvas, pages: documentPdf.numPages};
  } finally {
    await task.destroy();
  }
}

function compiler() {
  return worker ??= new CompilerSession();
}
enableSuggestions(compiler);

function execute() {
  clearTimeout(pending);
  if (run.disabled) { queued = true; return; }
  activated = true;
  discard();
  const id = ++revision;
  const submitted = editor.getValue();
  const start = performance.now();
  if (runs >= 10) retire();
  const cold = !worker?.isReady;
  worker = compiler();
  runs++;
  run.disabled = true;

  stop.disabled = false;
  let readyMs = 0;
  status('running', cold ? 'Loading .NET and Roslyn…' : 'Compiling in the browser…');
  timer = window.setTimeout(() => cancel('Run timed out. The compiler worker was terminated.'), cold ? 45000 : 10000);
  worker.onmessage = async event => {
    if (revision !== id || !event.data || event.data.request !== undefined) return;
    const {ready, error, pdf, metrics} = event.data;
    if (ready) {
      readyMs = performance.now() - start;
      status('running', 'Compiling C# and generating PDF…');
      return;
    }
    if (editor.getValue() !== submitted) {
      finish();
      return;
    }
    if (error) {
      finish();
      diagnostics(error);
      status('error', error);
      return;
    }
    try {
      if (!(pdf instanceof Uint8Array) || pdf.byteLength > 2_097_152 ||
          !Array.isArray(metrics) || metrics.length !== 4 || !metrics.every(Number.isFinite)) {
        throw Error('The compiler did not return a valid PDF response.');
      }
      const bytes = new Uint8Array(pdf);
      const receivedMs = performance.now() - start;
      const {canvas, pages} = await render(bytes);
      if (revision !== id) return;
      if (editor.getValue() !== submitted) {
        finish();
        return;
      }
      preview.replaceChildren(canvas);
      download.href = URL.createObjectURL(new Blob([bytes], {type: 'application/pdf'}));
      size.textContent = 'Page 1 of ' + pages + ' · ' + pdf.length.toLocaleString() + ' bytes';
      const [compileMs, generateMs, threadBytes, managedBytes] = metrics;
      const totalMs = performance.now() - start;
      output.dataset.sample = JSON.stringify({cold, readyMs, compileMs, generateMs, receivedMs,
        totalMs, threadBytes, managedBytes, bytes: pdf.length});
      status('ok', 'Compile ' + compileMs.toFixed(1) + ' ms   ·   Generate ' + generateMs.toFixed(1) +
        ' ms   ·   Preview ready in ' + totalMs.toFixed(1) + ' ms');
      finish();
    } catch (error) {
      if (revision === id) cancel(String(error));
    }
  };
  worker.postMessage(submitted);
}

function reset() {
  clearTimeout(pending);
  if (run.disabled) cancel('Reset.');
  discard();
  editor.setValue(example.value === 'chart' ? chart : layout);
  status('idle', 'Choose Run C# to compile this example.');
  if (activated && live.checked) execute();
}
editor.onDidChangeModelContent(() => {
  diagnostics();
  queued = false;
  clearTimeout(pending);
  discard();
  status('idle', 'Edited. Run to update the preview.');
  if (activated && live.checked) pending = window.setTimeout(execute, 750);
});
live.onchange = () => { if (!live.checked) clearTimeout(pending); };
example.onchange = reset;
document.querySelector<HTMLButtonElement>('#reset')!.onclick = reset;
run.onclick = execute;
run.disabled = false;
stop.onclick = () => cancel('Stopped. The next run starts a new worker.');
