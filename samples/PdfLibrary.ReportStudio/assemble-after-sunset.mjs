import assert from 'node:assert/strict';
import {copyFile, mkdir, mkdtemp, readFile, rm} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';
import {assemblyControls} from './report-assembly.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const baseUrl = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const assets = process.env.STUDIO_ARTIFACTS || 'artifacts/report-studio';
const reference = join(assets, 'mcp-after-sunset-final');
const output = process.env.STUDIO_TEST_OUTPUT || join(assets, 'after-sunset-visual');
const read = async filename => JSON.parse(await readFile(join(reference, filename), 'utf8'));
const [design, august, september] = await Promise.all([
  read('design.json'), read('august.data.json'), read('september.data.json')
]);
const fonts = {sans: 0, bold: 1, serif: 2, mono: 3};
const dispatchColumns = {Day: 'day', 'Without reserve': 'uncovered', 'With reserve': 'covered'};
const readinessColumns = {Workstream: 'work', Owner: 'owner', Date: 'when', Status: 'status'};
const dispatch = 'Evening shortfall';
const readiness = 'Readiness register';
const brief = 'Edition and recommendation';
await mkdir(output, {recursive: true});
const scratch = await mkdtemp(join(tmpdir(), 'folio-after-sunset-'));
const client = new Client({name: 'folio-after-sunset-proof', version: '1.0.0'});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});

try {
  const page = await browser.newPage({viewport: {width: 1590, height: 1020}});
  page.setDefaultTimeout(14000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const {paper, button, combo, set, caption, drawRectangle, dataField, download} = assemblyControls(page, output);
  const data = page.getByRole('dialog', {name: 'Template data'});
  const dataCard = name => data.locator('.template-input').filter({has: page.getByRole('heading', {name, exact: true})});

  function csv(name, columns, rows) {
    const quote = text => '"' + text.replaceAll('"', '""') + '"';
    const records = [Object.keys(columns), ...rows.map(row => Object.values(columns).map(key => row[key]))];
    return {name: name + '.csv', mimeType: 'text/csv', buffer: Buffer.from(records.map(row => row.map(quote).join(',')).join('\n'))};
  }

  async function nameFields(name, key, columns) {
    const card = dataCard(name);
    await card.getByLabel('Input key', {exact: true}).fill(key);
    for (const [column, field] of Object.entries(columns))
      await card.getByLabel(column, {exact: true}).fill(field);
  }

  async function position(x, y) {
    await set('X (pt)', String(x));
    await set('Y (pt)', String(y));
  }

  async function rectangle(layer) {
    const {name, x, y, width, height, color} = layer;
    const startX = Math.max(x, 3);
    const startY = Math.max(y, 3);
    await drawRectangle(color, startX, startY, Math.min(x + width, 609), Math.min(y + Math.max(7, height), 789));
    await set('Layer name', name);
    await button('Top left').click();
    await set('Width (pt)', String(width));
    await set('Height (pt)', String(height));
    await position(x, y);
    await button('Automatic pivot').click();
  }

  async function write(layer) {
    const {name, x, y, width, height, color, font, size, align, parts} = layer;
    const leading = layer.leading ?? Math.min(height, size * 1.25);
    const text = parts.map(part => typeof part === 'string' ? part
      : part.sum ? String(august.datasets[part.input].reduce((sum, row) => sum + Number(row[part.sum]), 0))
        : august.values[part.input][part.field]).join('');
    await caption(text, x, y, width, fonts[font], size, leading, color);
    await set('Layer name', name);
    await set('Frame height (pt)', String(height));
    await position(x, y);
    if (align) await combo('Alignment').selectOption(align);
    if (layer.fitMinSize) {
      await page.getByLabel('Shrink text to fit').check();
      await set('Minimum base size (pt)', String(layer.fitMinSize));
    }
    const binding = parts.find(part => typeof part === 'object');
    if (binding?.sum) {
      const needle = text.slice(0, text.indexOf(' '));
      const column = Object.keys(dispatchColumns).find(key => dispatchColumns[key] === binding.sum);
      await dataField(needle, {table: dispatch, kind: 'sum', column, format: 'decimal', decimals: 0});
    } else if (binding) {
      await dataField(text, {table: brief, label: 'Row key', column: binding.field, row: 'Report'});
    }
    if (binding) await set('Layer name', name);
  }

  async function addNamedValues() {
    await button('Template data').click();
    await data.getByLabel('CSV dataset file').setInputFiles(csv(dispatch, dispatchColumns, august.datasets.dispatch));
    await data.getByRole('status').filter({hasText: 'CSV dataset added'}).waitFor();
    await nameFields(dispatch, 'dispatch', dispatchColumns);
    await button('New named values').click();
    const form = data.getByRole('form', {name: 'New named values'});
    await form.getByLabel('Group name').fill(brief);
    for (const [index, [key, value]] of Object.entries(august.values.brief).entries()) {
      if (index) await button('Add value').click();
      await form.getByLabel('Value name').nth(index).fill(key);
      await form.getByLabel('Sample value').nth(index).fill(value);
    }
    await button('Create group').click();
    await nameFields(brief, 'brief', {});
    await data.locator('summary').filter({hasText: 'Image inputs'}).click();
    await data.getByLabel('Image key for PDF photo 1 · Page 1', {exact: true}).fill('cover');
    await button('Save inputs').click();
    await data.waitFor({state: 'hidden'});
  }

  async function addChart(layer) {
    await button('Add chart').click();
    await set('Chart title', layer.title);
    await combo('Style').selectOption('line');
    await combo('Data source').selectOption({label: dispatch});
    await set('Chart width (pt)', String(layer.width));
    await set('Chart height (pt)', String(layer.height));
    await position(layer.x, layer.y);
    await set('Series 1 color', layer.series[0].color);
    await set('Series 2 color', layer.series[1].color);
    await set('Chart paper', layer.lineStyle.background);
    await combo('Series labels').selectOption('end');
    await combo('Point markers').selectOption(layer.lineStyle.marker);
    await set('Grid line color', layer.lineStyle.gridColor);
    await button('Add comparison fill').click();
    await set('Comparison color', layer.lineStyle.band.color);
    await set('Comparison opacity (%)', String(100 * layer.lineStyle.band.opacity));
    const typography = page.getByText('Line chart label typography', {exact: true});
    await typography.click();
    await combo('Axis label font').selectOption('mono');
    for (const [label, value] of [
      ['Axis label size (pt)', layer.lineStyle.labels.axisSize],
      ['End label size (pt)', layer.lineStyle.labels.endSize],
      ['End label gap from plot (pt)', layer.lineStyle.labels.endGap]
    ]) {
      if (!await page.getByLabel(label, {exact: true}).isVisible()) await typography.click();
      await set(label, String(value));
    }
    await page.getByText('Chart scale and target', {exact: true}).click();
    await combo('Horizontal axis').selectOption('date');
    await page.getByLabel('Date tick interval (days)').fill(String(layer.lineStyle.dateTickDays));
    await page.getByLabel('Show chart title', {exact: true}).uncheck();
    await page.getByLabel('Fixed value scale').check();
    await page.getByLabel('Axis minimum').fill(String(layer.valueAxis.minimum));
    await page.getByLabel('Axis maximum').fill(String(layer.valueAxis.maximum));
    await combo('Axis intervals').selectOption(String(layer.valueAxis.intervals));
    await button('Apply scale and target').click();
  }

  async function addTable(layer) {
    await button('Insert table').click();
    await page.getByLabel('Table name').fill(readiness);
    await button('Create table').click();
    await button('Edit cells').click();
    const sheet = page.getByRole('dialog', {name: 'Edit table data'});
    await page.locator('#table-csv-file').setInputFiles(csv(readiness, readinessColumns, august.datasets.readiness));
    await sheet.getByRole('status').filter({hasText: '5 CSV rows loaded'}).waitFor();
    const columnWidth = sheet.getByLabel('Column width weight');
    for (const [index, weight] of ['1.7', '1.0', '0.7', '0.9'].entries()) {
      await sheet.getByRole('textbox', {name: 'Header ' + (index + 1), exact: true}).click();
      await columnWidth.fill(weight);
      await columnWidth.press('Tab');
    }
    await sheet.getByRole('button', {name: 'Apply', exact: true}).click();
    await sheet.waitFor({state: 'hidden'});
    await set('Frame width (pt)', String(layer.width));
    await set('Frame height (pt)', String(layer.height));
    await set('Header fill', '#0a574f');
    await set('Type size (pt)', '12');
    await set('Cell padding (pt)', '8');
    await set('Minimum row (pt)', '33');
    await position(layer.x, layer.y);
    const highlights = page.getByText('Table highlights', {exact: true});
    const addHighlight = button('Add highlight');
    for (const rule of design.inputs.find(input => input.key === 'readiness').highlights) {
      if (!await addHighlight.isVisible()) await highlights.click();
      await addHighlight.click();
      await combo('Condition column').selectOption({label: 'Status'});
      await combo('Match when').selectOption(rule.when.operator);
      await page.getByLabel('Compare with', {exact: true}).fill(rule.when.value);
      const editor = page.locator('.table-highlight-form');
      await editor.getByRole('checkbox', {name: 'Fill', exact: true}).check();
      await editor.getByLabel('Highlight fill color').fill(rule.fill);
      await button('Save highlight').click();
      await editor.waitFor({state: 'hidden'});
    }
    await button('Template data').click();
    const source = data.getByRole('combobox', {name: 'Source table', exact: true});
    await source.waitFor();
    await source.selectOption({label: readiness});
    await button('Add input').click();
    await nameFields(readiness, 'readiness', readinessColumns);
    await button('Save inputs').click();
    await data.waitFor({state: 'hidden'});
  }

  async function collect(action) {
    const pending = page.waitForEvent('download');
    await button(action).click();
    return readFile(await (await pending).path());
  }

  async function authorReadingOrder(project) {
    const dialog = page.getByRole('dialog', {name: 'Reading order'});
    const coverNames = {'Publication title': 'After the sun', 'Replaceable solar panorama': 'PDF photo 1 · Page 1',
      Standfirst: 'What a limited battery reserve can do for the evening gap.'};
    function leaves(items) {
      return items.flatMap(item => item.hidden ? [] : item.children?.length ? leaves(item.children) : [item]);
    }
    for (const [index, printed] of design.pages.entries()) {
      const sheet = project.pages[index];
      const content = leaves(sheet.items);
      await button('Pages').click();
      await button((index + 1) + ' · ' + sheet.name).click();
      await button('Reading order').click();
      await dialog.getByLabel('Document language').fill(design.readingLanguage);
      async function add(id, role, alt) {
        await dialog.getByLabel('Available layer').selectOption(id);
        await button('Add layer').click();
        const row = dialog.locator('li[data-layer-id=' + JSON.stringify(id) + ']');
        await row.getByRole('combobox').selectOption(role);
        if (alt) await row.getByRole('textbox').fill(alt);
      }
      const tagged = new Set();
      const semantic = printed.layers.filter(layer => layer.reading).sort((a, b) => a.reading.order - b.reading.order);
      for (const layer of semantic) {
        const name = index === 0 ? coverNames[layer.name] ?? layer.name : layer.name;
        const matches = content.filter(item => item.name === name);
        assert.equal(matches.length, 1, sheet.name + ' · ' + name);
        const [{id}] = matches;
        await add(id, layer.reading.role, layer.reading.alt);
        tagged.add(id);
      }
      for (const item of content.filter(item => item.commands.length && !tagged.has(item.id)))
        await add(item.id, 'Artifact');
      await button('Apply reading order').click();
      await dialog.waitFor({state: 'hidden'});
    }
  }

  async function inspectPrintedReport(bytes) {
    return page.evaluate(async payload => {
      const runtime = '/proof-runtime/';
      const pdfjs = await import(runtime + 'pdf.min.mjs');
      pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
      const loading = pdfjs.getDocument({data: Uint8Array.fromBase64(payload), wasmUrl: runtime + 'wasm/'});
      try {
        const pdf = await loading.promise;
        const pages = [];
        for (let index = 1; index <= pdf.numPages; index++) {
          const sheet = await pdf.getPage(index);
          const content = await sheet.getTextContent();
          const text = content.items.map(item => item.str).join(' ').replace(/\s+/g, ' ');
          const tree = await sheet.getStructTree();
          const section = tree?.children.find(tag => tag.role === 'Document')?.children.find(tag => tag.role === 'Sect');
          const tags = section?.children.map(({role, alt}) => ({role, alt})) ?? [];
          const table = section?.children.find(tag => tag.role === 'Table');
          const tableRoles = table?.children.map(row => row.children.map(cell => cell.role));
          const viewport = sheet.getViewport({scale: 1});
          const canvas = document.createElement('canvas');
          canvas.width = viewport.width;
          canvas.height = viewport.height;
          await sheet.render({canvas, viewport}).promise;
          const pixels = canvas.getContext('2d').getImageData(0, 0, canvas.width, canvas.height);
          const digest = await crypto.subtle.digest('SHA-256', pixels.data);
          pages.push({text, tags, tableRoles, pixels: new Uint8Array(digest).toBase64()});
        }
        return pages;
      } finally { await loading.destroy(); }
    }, bytes.toString('base64'));
  }

  await page.goto(baseUrl);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await page.locator('#open-file').setInputFiles(join(assets, 'after-sunset-cover-visual-rebuild.folio.json'));
  await page.getByText('Project opened', {exact: true}).waitFor();
  await set('Page name', design.pages[0].name);
  await combo('Bookmark level').selectOption(String(design.pages[0].bookmark));
  await addNamedValues();
  console.log('Imported the dispatch CSV and created named edition inputs.');
  await button('Layers').click();
  await button('PDF text · Page 1').click();
  await button('Edit group').click();
  await button('After the sun').click();
  await button('goes down.').click({modifiers: ['Shift']});
  await button('Combine text lines').click();
  await page.getByRole('status').filter({hasText: 'Text lines combined into one frame'}).waitFor();
  for (const name of ['05–14', 'AUGUST 2026']) {
    await page.locator('#nav-scroll .layer').filter({has: button(name)}).getByRole('button', {name: 'Hide layer'}).click();
  }
  await button('Exit group').click();
  await write(design.pages[0].layers.find(layer => layer.name === 'Edition marker'));


  await button('Pages').click();
  await button('+ Add page').click();
  await set('Page name', design.pages[1].name);
  await combo('Bookmark level').selectOption(String(design.pages[1].bookmark));
  await button('Masters').click();
  await button('+ New master').click();
  const master = design.masters[0];
  await set('Master name', master.name);
  for (const layer of master.under) {
    await rectangle(layer);
    await combo('Master placement').selectOption('under');
  }
  for (const layer of master.over.filter(layer => layer.kind === 'text')) await write(layer);
  await button('Insert page field').click();
  await combo('Font').selectOption('3');
  await combo('Field content').selectOption('folio');
  await set('Fill', '#0a574f');
  await position(530, 750);
  await button('Back to page').click();
  await combo('Page master').selectOption({label: master.name});
  console.log('Authored the shared interior master.');
  for (const section of design.pages.slice(1)) {
    if (section === design.pages[2]) {
      await button('+ Add page').click();
      await set('Page name', section.name);
      await combo('Bookmark level').selectOption(String(section.bookmark));
      await combo('Page master').selectOption({label: master.name});
    }
    for (const layer of section.layers) {
      console.log('Placing ' + layer.name);
      if (layer.kind === 'rectangle') await rectangle(layer);
      if (layer.kind === 'text') await write(layer);
      if (layer.kind === 'chart') await addChart(layer);
      if (layer.kind === 'table') await addTable(layer);
    }
    await page.keyboard.press('Escape');
    await paper.screenshot({path: join(output, section.name + '.png')});
  }

  const draft = JSON.parse(await collect('Save project'));
  const untagged = await inspectPrintedReport(await collect('Export PDF'));
  assert.ok(untagged.every(page => !page.tags.length));
  await authorReadingOrder(draft);
  const referenceReading = await inspectPrintedReport(await readFile(join(reference, 'august.pdf')));
  const project = await download('Save project', 'after-sunset.folio.json');
  const model = JSON.parse(await readFile(project, 'utf8'));
  assert.equal(model.pages.length, 3);
  const recoveredCoverText = model.pages[0].items.find(layer => layer.name === 'PDF text · Page 1');
  assert.ok(recoveredCoverText.children.some(layer => layer.textBlock?.text === 'After the sun\ngoes down.'));
  assert.equal(model.pages[1].masterId, model.pages[2].masterId);
  assert.ok(model.pages[1].items.some(layer => layer.chart?.binding));
  assert.ok(model.pages[2].items.some(layer => layer.tableFrame));
  assert.deepEqual(model.templateInputs.map(input => input.key).sort(), ['brief', 'dispatch', 'readiness']);
  await button('Template data').click();
  const bundle = await download('Download template bundle', 'after-sunset.folio.zip');
  await button('Close template data').click();
  await copyFile(bundle, join(scratch, 'after-sunset.folio.zip'));

  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('./folio-mcp.mjs', import.meta.url))],
    env: {...process.env, STUDIO_URL: baseUrl, FOLIO_WORKSPACE: scratch}
  }));
  const proof = page.getByRole('dialog', {name: 'Print proof'});
  for (const [edition, values] of [['august', august], ['september', september]]) {
    const dataFile = edition + '.data.json';
    const pdfFile = edition + '.pdf';
    await copyFile(join(reference, dataFile), join(scratch, dataFile));
    await copyFile(join(reference, dataFile), join(output, dataFile));
    await button('Template data').click();
    await data.getByLabel('Open JSON file', {exact: true}).setInputFiles(join(scratch, dataFile));
    await data.getByRole('status').filter({hasText: 'Data file loaded'}).waitFor();
    await button('Proof with data').click();
    await proof.waitFor();
    const bytes = await readFile(await download('Download PDF', pdfFile));
    await proof.press('Escape');
    await button('Close template data').click();

    const printed = await inspectPrintedReport(bytes);
    const observed = printed.map(page => page.text);
    assert.equal(printed.length, 3);
    assert.deepEqual(printed.map(page => page.tags), referenceReading.map(page => page.tags));
    assert.deepEqual(printed[2].tableRoles, referenceReading[2].tableRoles);
    assert.deepEqual(printed[2].tableRoles[0], ['TH', 'TH', 'TH', 'TH']);
    assert.equal(printed[2].tableRoles.length, 6);
    if (edition === 'august') assert.deepEqual(printed.map(page => page.pixels), untagged.map(page => page.pixels));
    assert.ok(observed[1].includes('2 of 3'), observed[1]);
    assert.ok(observed[2].includes('3 of 3'), observed[2]);
    const {edition: dates, decision, tag} = values.values.brief;
    assert.ok(observed[0].includes(dates), observed[0]);
    for (const field of ['uncovered', 'covered']) {
      const total = values.datasets.dispatch.reduce((sum, row) => sum + Number(row[field]), 0);
      assert.ok(observed[1].includes(total + ' MWh'), observed[1]);
    }
    for (const label of ['Without reserve', 'With reserve']) assert.ok(observed[1].includes(label), observed[1]);
    for (const expected of [tag, decision, values.datasets.readiness[3].status])
      assert.ok(observed[2].includes(expected), observed[2]);

    const args = {template: 'after-sunset.folio.zip', data: dataFile};
    const preflight = await client.callTool({name: 'folio_preflight_report', arguments: args});
    assert.ok(!preflight.isError, JSON.stringify(preflight.content));
    assert.deepEqual(preflight.structuredContent, {ready: true, pageCount: 3, issues: []});
    const render = await client.callTool({name: 'folio_render_report', arguments: {...args, output: pdfFile}});
    assert.ok(!render.isError, JSON.stringify(render.content));
    assert.deepEqual(await readFile(join(scratch, pdfFile)), bytes);
    console.log(edition + ' verified with three tagged pages and identical Print Proof and MCP PDF bytes.');
  }
  assert.deepEqual(errors, []);
} finally {
  await client.close();
  await browser.close();
  await rm(scratch, {recursive: true, force: true});
}
