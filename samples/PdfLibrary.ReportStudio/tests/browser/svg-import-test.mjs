import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});

const artwork = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 320 186">
  <title>Estuary field mark</title>
  <rect id="Ink plate" x="0" y="0" width="320" height="186" fill="#102735"/>
  <g transform="translate(40 28) scale(2)" color="#f2bd79">
    <circle id="Sun" cx="60" cy="29" r="13" fill="currentColor"/>
    <path id="Waterline" d="m 10 50 q 20 -15 40 0 t 40 0 t 20 0" fill="none" stroke="currentColor"
          stroke-linecap="round" stroke-width="2"/>
  </g>
  <polygon id="Shore" points="20,148 99,142 159,158 219,143 300,148 300,166 20,166"
           style="fill:#84b8b5;fill-opacity:.85"/>
</svg>`;

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [], external = [];
  page.on('pageerror', error => errors.push(error.message));
  page.on('request', request => { if (!request.url().startsWith(url + '/')) external.push(request.url()); });
  const button = name => page.getByRole('button', {name, exact: true});
  const library = page.getByRole('dialog', {name: 'Reusable graphics', exact: true});
  const file = library.locator('input[type=file]');
  const paper = page.locator('#paper');
  async function pick(source) {
    await file.setInputFiles({name: 'Estuary.svg', mimeType: 'image/svg+xml', buffer: Buffer.from(source)});
  }
  async function download(name) {
    const pending = page.waitForEvent('download');
    await button(name).click();
    return readFile(await (await pending).path());
  }

  await page.goto(url);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await button('New').click();
  await page.getByLabel('Report title').fill('Estuary field mark');
  await button('Create report').click();
  await button('Graphic library').click();
  await pick('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10"><image href="https://example.invalid/remote.svg"/></svg>');
  await library.getByRole('status').filter({hasText: 'Unsupported SVG element: image.'}).waitFor();
  await pick(artwork);
  await library.waitFor({state: 'hidden', timeout: 5_000}).catch(async () => {
    assert.fail(await library.getByRole('status').textContent());
  });
  await paper.locator('path[fill="#f2bd79"]').waitFor();
  assert.equal(await paper.locator('path[stroke="#f2bd79"]').getAttribute('stroke-width'), '3');
  const saved = await download('Save project');
  const group = JSON.parse(saved).pages[0].items.at(-1);
  assert.equal(group.name, 'Estuary');
  assert.deepEqual(group.children.map(entry => entry.name), ['Ink plate', 'Sun', 'Waterline', 'Shore']);
  assert.deepEqual(group.children[1].vector.points.map(({x, y}) => [x, y]),
    [[325.5, 390.75], [306, 410.25], [286.5, 390.75], [306, 371.25]]);
  assert.ok(group.children[2].vector.points.some(point => point.outgoing));
  assert.equal(group.children[3].vector.opacity, .85);
  assert.doesNotMatch(saved.toString(), /<svg|example\.invalid/);

  await button('Undo').click();
  await paper.locator('path[fill="#f2bd79"]').waitFor({state: 'detached'});
  await button('Redo').click();
  await paper.locator('path[fill="#f2bd79"]').waitFor();
  await page.locator('#open-file').setInputFiles({name: 'drawing.folio.json', mimeType: 'application/json', buffer: saved});
  await page.getByRole('status').filter({hasText: 'Project opened'}).waitFor();
  await button('Layers').click();
  await button('Estuary').click();
  await button('Edit group').click();
  await button('Sun').click();
  await button('Node tool').click();
  assert.equal(await paper.locator('.node-anchor').count(), 4);
  const pdf = (await download('Export PDF')).toString('latin1');
  assert.match(pdf, /^%PDF-/);
  assert.doesNotMatch(pdf, /\/Subtype \/Image/);
  assert.match(pdf, /3 w\n(?:\/\S+ gs\n)?1 J/);
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'svg-artwork-nodes.png')});
  assert.deepEqual(external, []);
  assert.deepEqual(errors, []);
  console.log('SVG imported as editable native vectors, reopened from a saved project, and exported to PDF.');
} finally {
  await browser.close();
}
