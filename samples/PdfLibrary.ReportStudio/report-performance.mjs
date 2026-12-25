import assert from 'node:assert/strict';
import {randomUUID} from 'node:crypto';
import {mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {join} from 'node:path';
import {tmpdir} from 'node:os';

const [project, output] = process.argv.slice(2);
if (!project || !output) {
  console.error('Usage: node report-performance.mjs <rebuilt-grid.folio.json> <output-directory>');
  process.exit(1);
}
const original = JSON.parse(await readFile(project, 'utf8'));
assert.equal(original.pages.length, 3);
const rounds = Number(process.env.STUDIO_PERF_ROUNDS ?? 3);
assert.ok(Number.isInteger(rounds) && rounds > 0 && rounds <= 10);
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const scratch = await mkdtemp(join(tmpdir(), 'folio-editor-perf-'));

function documentWithPages(count) {
  const draft = structuredClone(original);
  if (count === 3) return draft;
  draft.pages = Array.from({length: count / 3}, (_, chapter) => {
    const {pages} = structuredClone(original);
    const leases = new Map();
    for (const page of pages) for (const entry of page.items)
      if (entry.reserveStudy?.id) leases.set(entry.reserveStudy.id, randomUUID());
    for (const page of pages) {
      page.id = randomUUID();
      page.name += ' ' + (chapter + 1);
      for (const entry of page.items) {
        if (entry.reserveStudy?.id) entry.reserveStudy.id = leases.get(entry.reserveStudy.id);
        if (entry.textBlock?.reserveSource) entry.textBlock.reserveSource = leases.get(entry.textBlock.reserveSource);
      }
    }
    return pages;
  }).flat();
  return draft;
}

async function measure(draft, path, projectBytes) {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}, acceptDownloads: true});
  page.setDefaultTimeout(45000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const cdp = await page.context().newCDPSession(page);
  const button = name => page.getByRole('button', {name, exact: true});
  await cdp.send('Performance.enable');

  async function elapsed(action) {
    const start = performance.now();
    await action();
    return Math.round(performance.now() - start);
  }

  async function memory() {
    await cdp.send('HeapProfiler.collectGarbage');
    const {metrics} = await cdp.send('Performance.getMetrics');
    const read = key => metrics.find(metric => metric.name === key)?.value;
    return {heapMiB: Number((read('JSHeapUsedSize') / 1048576).toFixed(2)), domNodes: read('Nodes')};
  }

  try {
    await page.goto(url);
    await page.locator('html[data-folio-ready="true"]').waitFor();
    const openMs = await elapsed(async () => {
      await page.locator('#open-file').setInputFiles(path);
      await page.getByRole('status').filter({hasText: 'Project opened'}).waitFor();
      await page.locator('#paper').getByText('The Grid', {exact: true}).waitFor();
    });
    const pageCount = draft.pages.length;
    const editor = await memory();

    const organizer = page.getByRole('dialog', {name: 'Organize pages'});
    const organizerMs = await elapsed(async () => {
      await button('Organize pages').click();
      await organizer.locator('.organizer-card[aria-current=true] svg text').filter({hasText: /^The Grid$/}).waitFor();
    });
    assert.equal(await organizer.locator('.organizer-card').count(), pageCount);
    const organizerThumbnails = await organizer.locator('.organizer-card svg').count();
    const organizerMemory = await memory();
    const last = pageCount === 3 ? 'Lease trial' : 'Lease trial ' + pageCount / 3;
    await organizer.getByRole('button', {name: pageCount + ' ' + last, exact: true}).scrollIntoViewIfNeeded();
    await organizer.locator('.organizer-card').last().locator('svg text').filter({hasText: /30 MW/}).first().waitFor();
    await organizer.getByRole('button', {name: 'Cancel', exact: true}).click();
    await organizer.waitFor({state: 'hidden'});

    const navigateMs = await elapsed(async () => {
      await button(pageCount + ' · ' + last).click();
      await page.locator('#paper').getByText('Trial 30 MW.', {exact: true}).waitFor();
    });

    let exported;
    const exportMs = await elapsed(async () => {
      const pending = page.waitForEvent('download');
      await button('Export PDF').click();
      exported = await readFile(await (await pending).path());
      assert.equal(exported.subarray(0, 5).toString(), '%PDF-');
    });
    const exportedPages = await page.evaluate(async bytes => {
      const pdfjs = await import('/proof-runtime/pdf.min.mjs');
      pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
      const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(bytes), wasmUrl: '/proof-runtime/wasm/'});
      try { return (await loader.promise).numPages; }
      finally { await loader.destroy(); }
    }, exported.toString('base64'));
    assert.equal(exportedPages, pageCount);
    assert.deepEqual(errors, []);
    return {openMs, navigateMs, organizerMs, exportMs, editor, organizerMemory, organizerThumbnails,
      projectBytes, pdfBytes: exported.length, exportedPages};
  } finally {
    await page.close();
  }
}

try {
  const results = {chromium: browser.version(), rounds, reports: []};
  for (const count of [3, 30]) {
    const draft = documentWithPages(count);
    const json = JSON.stringify(draft);
    const input = join(scratch, count + '-pages.folio.json');
    await writeFile(input, json);
    const samples = [];
    for (let index = 0; index < rounds; index++) {
      const sample = await measure(draft, input, Buffer.byteLength(json));
      samples.push(sample);
      console.log(JSON.stringify({pages: count, round: index + 1, ...sample}));
    }
    results.reports.push({pages: count, samples});
  }
  await mkdir(output, {recursive: true});
  await writeFile(join(output, 'report-performance.json'), JSON.stringify(results, null, 2) + '\n');
} finally {
  await browser.close();
  await rm(scratch, {recursive: true, force: true});
}
