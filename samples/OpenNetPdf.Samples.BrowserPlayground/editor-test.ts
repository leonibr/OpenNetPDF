import { chromium, firefox } from 'playwright';
import { codeEditor } from './driver.ts';
import assert from 'node:assert/strict';

for (const engine of [chromium, firefox]) {
  const browser = await engine.launch();
  try {
    const page = await browser.newPage({viewport: {width: 1440, height: 940}});
    const errors: string[] = [];
    page.on('pageerror', e => errors.push(e.message));
    page.on('console', m => { if (m.type() === 'error') console.log(m.text().slice(0, 250)); });
    await page.goto(process.env.PLAYGROUND_URL ?? 'http://127.0.0.1:4839/OpenNetPDF/examples/live/');
    const input = codeEditor(page);
    const output = page.locator('output');
    await page.waitForSelector('.view-line span span');
    const colors = await page.locator('.view-line span span').evaluateAll(nodes => new Set(nodes.map(n => getComputedStyle(n).color)).size);
    assert.ok(colors >= 4);
    await page.uncheck('#live');
    await input.fill('using var pdf = PdfDocumentBuilder.Create();\npdf');
    await page.keyboard.type('.');
    const list = page.locator('.suggest-widget.visible');
    await page.keyboard.type('AddPa');
    await list.waitFor({timeout: 50000});
    await list.getByText('AddPage', {exact: true}).first().waitFor();
    await page.keyboard.press('Enter');
    assert.ok((await page.locator('.view-line').last().innerText()).includes('pdf.AddPage'));
    assert.equal(await page.locator('#download').getAttribute('href'), null);
    await input.fill('var size = PdfPageSize.Le');
    await page.keyboard.press('Control+Space');
    await list.getByText('Letter', {exact: true}).first().waitFor();
    await page.keyboard.press('Escape');
    await input.fill('return missingVariable;');
    await page.click('#run');
    await page.waitForSelector('output[data-state=error]');
    assert.match(await output.innerText(), /CS0103/);
    await page.waitForSelector('#source .squiggly-error');
    await page.click('#reset');
    await page.locator('#source .squiggly-error').waitFor({state:'detached'});
    await page.click('#run');
    await page.waitForSelector('output[data-state=ok]');
    await page.screenshot({path: '../../artifacts/monaco-' + engine.name() + '.png', fullPage: true});
    assert.deepEqual(errors, []);
    console.log(engine.name(), colors, 'token colors, completions, keyboard acceptance, diagnostics and reset passed');
  } finally {
    await browser.close();
  }
}
