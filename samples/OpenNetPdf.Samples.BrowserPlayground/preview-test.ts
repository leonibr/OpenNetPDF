import assert from 'node:assert/strict';
import { readFile } from 'node:fs/promises';
import { chromium, firefox, type Page } from 'playwright';
import { codeEditor } from './driver.ts';
import { chart } from './client/examples.ts';

const url = process.env.PLAYGROUND_URL ?? 'http://127.0.0.1:4839/OpenNetPDF/examples/live/';

async function ready(page: Page) {
  const output = page.locator('output');
  await page.waitForSelector('output[data-state=ok],output[data-state=error]', {timeout: 50_000});
  assert.equal(await output.getAttribute('data-state'), 'ok', await output.innerText());
  assert.equal(await page.locator('#preview canvas').count(), 1);
}

async function download(page: Page) {
  const pending = page.waitForEvent('download');
  await page.getByText('Download PDF').click();
  const file = await pending;
  const bytes = await readFile(await file.path());
  assert.equal(bytes.subarray(0, 5).toString(), '%PDF-');
  return bytes;
}

for (const engine of [chromium, firefox]) {
  const browser = await engine.launch();
  try {
    const page = await browser.newPage({viewport: {width: 1440, height: 940}});
    const errors: string[] = [];
    const requests: string[] = [];
    page.on('pageerror', error => errors.push(error.message));
    page.on('request', request => requests.push(request.url()));
    await page.goto(new URL('../', url).href);
    await page.getByRole('link', {name: 'Open the C# playground'}).click();
    assert.equal(page.url(), url);
    await page.locator("#source .monaco-editor").waitFor();
    assert.equal(requests.filter(request => request.includes('/_framework/')).length, 0);
    await page.locator('#run').click();
    await ready(page);
    const initial = await download(page);
    const sandbox = page.frames().find(frame => new URL(frame.url()).pathname.endsWith('/runner.html'));
    assert.ok(sandbox);
    assert.equal(await sandbox.evaluate(() => window.origin), 'null');
    assert.equal(await sandbox.locator('body').evaluate(() => {
      try {
        void window.parent.document;
        return false;
      } catch (error) {
        return error instanceof DOMException && error.name === 'SecurityError';
      }
    }), true);
    await page.check('#live');
    await codeEditor(page).fill(chart.replace('Studio orders', 'Live preview orders'));
    await ready(page);
    assert.notDeepEqual(await download(page), initial);
    await page.selectOption('#example', 'layout');
    await ready(page);
    await download(page);

    await page.setViewportSize({width: 390, height: 840});
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
    await page.screenshot({path: '../../artifacts/playground-mobile-' + engine.name() + '.png', fullPage: true});
    assert.deepEqual(errors, []);
    console.log(engine.name(), 'gallery link, sandbox, live edits, Layout and downloads passed');
  } finally {
    await browser.close();
  }
}
