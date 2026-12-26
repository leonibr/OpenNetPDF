import assert from 'node:assert/strict';
import {mkdir, readFile, writeFile} from 'node:fs/promises';
import {join} from 'node:path';
import {draftTemplate} from '../../template-design.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const size = {width: 432, height: 338};
const draft = draftTemplate({
  title: 'Live station labels',
  inputs: [{mode: 'values', key: 'station', name: 'Flow observations', fields: [
    {key: 'flow', label: 'Flow', sample: '27.4'}, {key: 'name', label: 'Station', sample: 'North bank'}
  ]}],
  graphics: [{key: 'gauge', name: 'Flow card', width: 225, height: 90, layers: [
    {kind: 'rectangle', name: 'Card', x: 0, y: 0, width: 225, height: 90, color: '#174952'},
    {kind: 'text', name: 'Flow label', slot: 'reading', x: 14, y: 26, width: 195, height: 45,
      size: 14, color: '#ffffff', parts: ['Awaiting observation']}
  ]}],
  pages: [
    {name: 'Station A', ...size, layers: [{kind: 'graphic', name: 'Inlet card', graphic: 'gauge', x: 50, y: 65}]},
    {name: 'Station B', ...size, layers: [{kind: 'graphic', name: 'Outlet card', graphic: 'gauge', x: 50, y: 65}]}
  ]
});
const live = {values: {station: {flow: '31.25', name: 'North bank'}}};

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const slotPanel = page.getByRole('region', {name: 'Placement text', exact: true});
  const picker = page.locator('#data-field-dialog');
  const exactText = text => page.locator('#paper').getByText(text, {exact: true});

  async function open(buffer) {
    await page.locator('#open-file').setInputFiles({name: 'station-labels.folio.json', mimeType: 'application/json', buffer});
    await page.getByText('Project opened', {exact: true}).waitFor();
  }

  async function download(action) {
    const pending = page.waitForEvent('download');
    await button(action).click();
    return readFile(await (await pending).path());
  }

  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  const project = await page.evaluate(async source => {
    const {prepareAuthoredTemplate} = await import('/studio.js');
    return prepareAuthoredTemplate(source);
  }, draft);
  await open(Buffer.from(JSON.stringify(project)));
  await exactText('Awaiting observation').click();
  await button('Link Flow label to data').click();
  await picker.getByRole('combobox', {name: 'Value column'}).selectOption({label: 'Flow'});
  await picker.getByRole('combobox', {name: 'Display format'}).selectOption('decimal');
  await picker.getByRole('spinbutton', {name: 'Decimal places'}).fill('1');
  await button('Insert field').click();
  await exactText('27.4').waitFor();

  await slotPanel.getByText('Data fields', {exact: true}).click();
  const pattern = slotPanel.getByRole('textbox', {name: 'Placement text pattern', exact: true});
  await pattern.fill('{{1}} m³/s');
  await pattern.press('Tab');
  await exactText('27.4 m³/s').waitFor();
  await pattern.evaluate(node => node.setSelectionRange(0, 0));
  await button('Insert field in pattern').click();
  await picker.getByRole('combobox', {name: 'Value column'}).selectOption({label: 'Station'});
  await button('Insert field').click();
  await pattern.fill('{{2}} · {{1}} m³/s');
  await pattern.press('Tab');
  await exactText('North bank · 27.4 m³/s').waitFor();

  await pattern.fill('{{999}}');
  await pattern.press('Tab');
  await page.getByText('Insert a data field to add it to the placement pattern.', {exact: true}).waitFor();
  await exactText('North bank · 27.4 m³/s').waitFor();

  await button('Template data').click();
  await page.getByRole('textbox', {name: 'Data JSON', exact: true}).fill(JSON.stringify(live));
  await button('Apply data').click();
  await exactText('North bank · 31.3 m³/s').waitFor();
  await button('Edit field 1 for Flow label').click();
  await picker.getByRole('spinbutton', {name: 'Decimal places'}).fill('2');
  await button('Apply field').click();
  await exactText('North bank · 31.25 m³/s').waitFor();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-placement-data-fields.png')});

  const saved = await download('Save project');
  const model = JSON.parse(saved);
  const expression = Object.values(model.pages[0].items[0].graphicText)[0];
  assert.equal(expression.source, '{{2}} · {{1}} m³/s');
  assert.equal(expression.fields[0].format.decimals, 2);
  assert.equal(expression.fields.length, 2);
  assert.equal(model.pages[1].items[0].graphicText, undefined);
  const pdf = await download('Export PDF');
  await open(saved);
  await exactText('North bank · 31.25 m³/s').waitFor();
  assert.deepEqual(await download('Export PDF'), pdf);
  const automated = await page.evaluate(async ({project, values}) => {
    const {renderTemplate} = await import('/studio.js');
    const result = await renderTemplate(project, values);
    return new Uint8Array(await result.arrayBuffer()).toBase64();
  }, {project: model, values: live});
  assert.deepEqual(Buffer.from(automated, 'base64'), pdf);

  await exactText('North bank · 31.25 m³/s').click();
  await button('Use shared text for Flow label').click();
  await exactText('Awaiting observation').waitFor();
  await button('Undo').click();
  await exactText('North bank · 31.25 m³/s').waitFor();
  await button('Pages').click();
  await button('2 · Station B').click();
  await exactText('Awaiting observation').waitFor();

  await writeFile(join(output, 'folio-placement-data-fields.folio.json'), saved);
  await writeFile(join(output, 'folio-placement-data-fields.pdf'), pdf);
  assert.deepEqual(errors, []);
  console.log('Visual placement data fields verified formatting, multi-field patterns, live updates, reset, persistence, and native PDF parity.');
} finally {
  await browser.close();
}
