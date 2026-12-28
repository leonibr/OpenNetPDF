// Reuse the pinned Playwright installation from the database comparison.
import { createRequire } from 'node:module';
import { access, readFile } from 'node:fs/promises';
import { pathToFileURL } from 'node:url';
import { createServer } from 'node:http';
import assert from 'node:assert/strict';

const require = createRequire(new URL('../../tests/integration/DatabaseReports/package.json', import.meta.url));
const { chromium } = require('playwright');
const root = pathToFileURL(process.cwd() + '/artifacts/gallery/');
const browser = await chromium.launch();
const server = createServer(async (request, response) => {
  const name = request.url.slice(1);
  if (/^(benchmark\/)?[\w-]+\.[a-z]+$/.test(name)) {
    const types = {html: 'text/html', pdf: 'application/pdf', css: 'text/css', svg: 'image/svg+xml',
      png: 'image/png', zip: 'application/zip', md: 'text/markdown', txt: 'text/plain'};
    try {
      const data = await readFile(new URL(name, root));
      response.writeHead(200, { 'Content-Type': types[name.split('.').at(-1)] });
      return response.end(data);
    } catch { /* Missing files fail the browser assertions. */ }
  }
  response.writeHead(404).end();
});
try {
  await new Promise(resolve => server.listen(0, '127.0.0.1', resolve));
  for (const width of [375, 820, 1440]) {
    const page = await browser.newPage({ viewport: { width, height: 940 } });
    await page.goto('http://127.0.0.1:' + server.address().port + '/index.html');
    assert.equal(await page.locator('article').count(), 5);
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
    assert.ok(await page.evaluate(() => [...document.images].every(img => img.naturalWidth && (img.alt || img.closest('.wordmark')))));
    await page.keyboard.press('Tab');
    assert.ok(await page.locator('.wordmark').evaluate(el => el === document.activeElement));
    const links = await page.locator('a').evaluateAll(anchors => anchors.map(el => el.getAttribute('href')));
    for (const href of links) {
      if (href.startsWith('#')) assert.equal(await page.locator(href).count(), 1);
      else if (!href.startsWith('https://')) await access(new URL(href, root));
    }
    if (width === 1440) {
      const checked = new Set();
      for (const link of await page.locator('a[download]').all()) {
        const href = await link.getAttribute('href');
        if (checked.has(href)) continue;
        checked.add(href);
        const [download] = await Promise.all([page.waitForEvent('download'), link.click()]);
        assert.equal(download.suggestedFilename(), href.split('/').at(-1));
        assert.deepEqual(await readFile(await download.path()), await readFile(new URL(href, root)));
        await download.delete();
      }
    }
    await page.evaluate(() => { document.activeElement.blur(); scrollTo(0, 0); });
    await page.screenshot({path: 'artifacts/gallery-' + width + '.png'});
    await page.close();
    console.log(width + 'px passed');
  }
} finally {
  server.close();
  await browser.close();
}
