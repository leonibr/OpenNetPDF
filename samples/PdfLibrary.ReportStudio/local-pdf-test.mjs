import assert from 'node:assert/strict';
import {mkdtemp, open, readFile, rm, writeFile, truncate} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';

async function writeLargePdf(path) {
  const file = await open(path, 'w');
  let cursor = 0;
  const offsets = [];
  async function write(text) {
    const bytes = Buffer.from(text, 'ascii');
    await file.write(bytes, 0, bytes.length, cursor);
    cursor += bytes.length;
  }
  async function object(number, body) {
    offsets[number] = cursor;
    await write(`${number} 0 obj\n${body}\nendobj\n`);
  }
  async function content(number, text) {
    const commands = `BT /F1 24 Tf 30 200 Td (${text}) Tj ET\n`;
    await object(number, `<< /Length ${commands.length} >>\nstream\n${commands}endstream`);
  }
  try {
    await write('%PDF-1.7\n');
    await object(1, '<< /Type /Catalog /Pages 2 0 R >>');
    await object(2, '<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>');
    const page = '<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 5 0 R >> >>';
    await object(3, page + ' /MediaBox [0 0 300 300] /Contents 6 0 R >>');
    await object(4, page + ' /MediaBox [0 0 300.4 420.6] /Rotate 90 /Contents 8 0 R >>');
    await object(5, '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>');
    await content(6, 'First page');
    const padding = 500 * 1024 * 1024;
    offsets[7] = cursor;
    await write(`7 0 obj\n<< /Length ${padding} >>\nstream\n`);
    // Sparse storage keeps the unreferenced stream out of memory and off disk.
    cursor += padding;
    await write('\nendstream\nendobj\n');
    await content(8, 'Last page');
    const xref = cursor;
    const entries = offsets.slice(1).map(offset => String(offset).padStart(10, '0') + ' 00000 n \n');
    await write('xref\n0 9\n0000000000 65535 f \n' + entries.join('')
      + `trailer\n<< /Size 9 /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF\n`);
  } finally {
    await file.close();
  }
}

const folder = await mkdtemp(join(tmpdir(), 'folio-large-pdf-'));
try {
  const source = join(folder, 'Large local drawing.pdf');
  const oversized = join(folder, 'Above viewer limit.pdf');
  await writeLargePdf(source);
  await writeFile(oversized, '%PDF-1.7\n');
  await truncate(oversized, 512 * 1024 * 1024 + 1);
  const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
  try {
    const page = await browser.newPage({viewport: {width: 1440, height: 960}});
    const errors = [], posts = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('request', request => { if (request.method() === 'POST') posts.push(request.url()); });
    await page.addInitScript(() => {
      const read = FileReader.prototype.readAsArrayBuffer;
      const buffer = Blob.prototype.arrayBuffer;
      window.pdfReadSizes = [];
      const record = blob => window.pdfReadSizes.push(blob.size);
      FileReader.prototype.readAsArrayBuffer = function (blob) {
        record(blob);
        return read.call(this, blob);
      };
      Blob.prototype.arrayBuffer = function () {
        record(this);
        return buffer.call(this);
      };
    });
    await page.goto(url);
    await page.locator('#paper').getByText('The Grid', {exact: true}).waitFor();
    const input = page.locator('#open-file');
    await input.setInputFiles(oversized);
    await page.getByRole('status').filter({hasText: 'Choose a nonempty PDF of up to 512 MiB.'}).waitFor();
    assert.deepEqual(await page.evaluate(() => window.pdfReadSizes), []);
    await input.setInputFiles(source);
    const viewer = page.getByRole('dialog', {name: 'PDF viewer', exact: true});
    await viewer.getByRole('img', {name: 'PDF page 1', exact: true}).waitFor();
    await viewer.getByRole('button', {name: 'Next proof page', exact: true}).click();
    await viewer.getByRole('img', {name: 'PDF page 2', exact: true}).waitFor();
    await viewer.getByText('Last page', {exact: true}).waitFor();
    await viewer.getByRole('button', {name: 'Compare PDF', exact: true}).click();
    const comparison = page.getByRole('dialog', {name: 'Compare PDFs', exact: true});
    await comparison.getByLabel('Reference PDF', {exact: true}).setInputFiles(source);
    await comparison.getByRole('img', {name: 'Reference PDF page 2', exact: true}).waitFor();
    await comparison.getByRole('button', {name: 'Close PDF comparison', exact: true}).click();
    await viewer.getByRole('button', {name: 'Use as canvas reference', exact: true}).click();
    const reference = page.getByRole('region', {name: 'PDF tracing reference', exact: true});
    const sourceLabel = reference.getByText('Large local drawing.pdf · Page 2', {exact: true});
    await sourceLabel.waitFor();
    await reference.getByRole('button', {name: 'Open source PDF', exact: true}).click();
    await viewer.getByRole('img', {name: 'PDF page 2', exact: true}).waitFor();
    await viewer.getByRole('button', {name: 'Add tracing page', exact: true}).click();
    await viewer.waitFor({state: 'hidden'});
    await page.locator('#page-meta').filter({hasText: /421 × 300 pt.*2 of 4/}).waitFor();
    await sourceLabel.waitFor();

    await page.getByRole('button', {name: 'Undo', exact: true}).click();
    assert.match(await page.locator('#page-meta').textContent(), /612 × 792 pt.*1 of 3/);
    await page.getByRole('button', {name: 'Redo', exact: true}).click();
    await page.locator('#page-meta').filter({hasText: /421 × 300 pt.*2 of 4/}).waitFor();
    await sourceLabel.waitFor();
    const saved = page.waitForEvent('download');
    await page.getByRole('button', {name: 'Save project', exact: true}).click();
    const project = await readFile(await (await saved).path(), 'utf8');
    const {name, width, height, items} = JSON.parse(project).pages[1];
    assert.deepEqual({name, width, height, items}, {name: 'PDF page 2', width: 421, height: 300, items: []});
    assert.doesNotMatch(project, /Large local drawing\.pdf|blob:/);
    const reads = await page.evaluate(() => window.pdfReadSizes);
    const bytes = reads.reduce((sum, size) => sum + size, 0);
    assert.ok(reads.length > 1 && bytes < 2 * 1024 * 1024, JSON.stringify(reads));
    assert.deepEqual(posts, []);
    assert.deepEqual(errors, []);
    const output = page.waitForResponse(reply => reply.url().endsWith('/api/export?proof=true'));
    await page.getByRole('button', {name: 'Print proof', exact: true}).click();
    const reply = await output;
    if (!reply.ok()) assert.fail(await reply.text());
    assert.deepEqual(JSON.parse(reply.headers()['x-folio-print-boxes'])[1][0], [0, 0, 421, 300]);
    console.log(`Opened, compared, and traced a 500 MiB PDF using ${bytes.toLocaleString('en-US')} bytes of local reads.`);
  } finally {
    await browser.close();
  }
} finally {
  await rm(folder, {recursive: true});
}
