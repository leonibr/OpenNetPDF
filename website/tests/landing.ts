import assert from 'node:assert/strict';
import { chromium } from 'playwright';

const url = process.env.SITE_URL ?? 'http://localhost:4321/';
const browser = await chromium.launch();
try {
  for (const width of [320, 390, 820, 1024, 1440]) {
    const page = await browser.newPage({
      viewport: { width, height: 930 },
      permissions: ['clipboard-read', 'clipboard-write'],
      reducedMotion: 'reduce',
    });
    const errors: string[] = [];
    page.on('pageerror', error => errors.push(error.message));
    await page.goto(url);
    await page.evaluate(() => document.fonts.ready);
    assert.ok(await page.evaluate(() => document.documentElement.scrollWidth <= innerWidth));
    assert.ok(await page.evaluate(() => [...document.images].every(img => img.naturalWidth > 0)));
    await page.screenshot({path: '../artifacts/landing-' + width + '.png'});
    if (width <= 820) {
      await page.locator('#menu').focus();
      await page.keyboard.press('Enter');
      assert.ok(await page.locator('nav').isVisible());
      assert.equal(await page.evaluate(() => document.activeElement?.textContent), 'Quickstart');
      await page.keyboard.press('Tab');
      assert.equal(await page.evaluate(() => document.activeElement?.textContent), 'Workflows');
      await page.keyboard.press('Escape');
      assert.ok(await page.locator('nav').isHidden());
    }
    const workflows = page.getByRole('region', {name: 'Supported workflows'});
    assert.equal(await workflows.locator('article').count(), 6);
    await workflows.getByRole('link', {name: 'Create and save a PDF'}).click();
    assert.equal(new URL(page.url()).hash, '#start');
    for (const name of ['the-grid-at-dusk', 'how-a-leaf-learns-summer', 'invoice']) {
      await page.getByRole('button', {name: 'Next example'}).click();
      assert.equal(await page.locator('#current').getAttribute('href'), new URL('examples/' + name + '.pdf', url).href);
    }
    await page.getByRole('button', {name: 'Previous example'}).click();
    assert.equal(await page.locator('#current').textContent(), 'How a Leaf Learns Summer');
    await page.locator('#theme').click();
    await page.reload();
    assert.equal(await page.locator('#theme').getAttribute('aria-pressed'), 'true');
    if (width === 1440) {
      await page.screenshot({path: '../artifacts/landing-dark.png'});
      for (const href of await page.locator('a').evaluateAll(links => links.map(a => (a as HTMLAnchorElement).href))) {
        if (!href.startsWith(url) || href.includes('#')) continue;
        const response = await page.request.get(href);
        assert.equal(response.status(), 200, href);
        if (href.endsWith('.pdf')) assert.equal((await response.body()).subarray(0,5).toString(), '%PDF-');
      }
      await page.getByText('Get started').click();
      const install = await page.locator('.install-option code').allTextContents();
      assert.equal(install.length, 2);
      assert.match(install[0], /dotnet add package OpenNetPdf --version 0\.1\.0-alpha\.1$/);
      assert.match(install[1], /dotnet add package OpenNetPdf --version 0\.1\.0-alpha\.1 --source \.\.$/);
      for (const editor of await page.locator('.editor').all()) {
        await editor.locator('.copy').click();
        assert.equal(await page.evaluate(() => navigator.clipboard.readText()), await editor.locator('code').textContent());
      }
    }
    assert.deepEqual(errors, []);
    await page.close();
    console.log(width + 'px passed');
  }
} finally {
  await browser.close();
}
