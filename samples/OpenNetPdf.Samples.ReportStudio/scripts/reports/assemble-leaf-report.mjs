import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';
import {assemblyControls} from './report-assembly.mjs';
import {authorLeafCover} from './leaf-cover.mjs';
import {canopyHeat, linkCanopyHeat, refineCanopyChart} from './leaf-canopy-chart.mjs';
import {authorLeafPlate, leafFinding, linkLeafFinding, linkLeafPlateHeading} from './leaf-plate.mjs';
import {bindHarvestWording, createHarvestWording, linkHarvestRecommendation, recommendationColumns} from './leaf-recommendation.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const plate = process.argv[2] || join(output, 'leaf-specimen-plate-authored-from-blank.folio.json');
const canopy = process.argv[3] || join(output, 'leaf-canopy-authored-from-blank.folio.json');
await mkdir(output, {recursive: true});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(9000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const controls = assemblyControls(page, output);
  const {button, combo, glyph, set, drawRectangle, caption, importPages, image, watermark, download, placeTextBaseline} = controls;
  const slug = 'how-a-leaf-learns-summer-assembled-in-folio';
  const sheet = page.getByRole('dialog', {name: 'Edit table data'});
  const cell = name => sheet.getByRole('textbox', {name, exact: true});
  const calculation = name => sheet.getByRole('combobox', {name, exact: true});
  async function waitForCalculatedCell(name, value) {
    await page.waitForFunction(({name, value}) => {
      const input = document.querySelector('#table-cells[open] input[aria-label="' + name + '"]');
      return input?.value === value;
    }, {name, value});
  }
  async function applyTable() {
    await sheet.evaluate(dialog => {
      dialog.dataset.testClosed = 'false';
      dialog.addEventListener('close', () => {dialog.dataset.testClosed = 'true';}, {once: true});
    });
    await button('Apply').click();
    await page.locator('#table-cells[data-test-closed="true"]').waitFor({state: 'attached'});
  }
  async function pageNamed(name) {
    await button('Pages').click();
    await button(name).click();
  }

  await page.goto(url);
  await glyph('The Grid').waitFor();
  const source = await (await page.request.get(url + '/api/templates/how-a-leaf-learns-summer')).json();
  const result = source.pages[1].items.find(item => item.figure?.type === 'leaf-results').figure;
  const readings = source.pages[2].items.find(item => item.figure?.type === 'canopy').figure;
  const dates = readings.labels.map((_, index) => new Date(Date.UTC(2026, 6,
    6 + Math.floor(index / 2) * 7 + index % 2 * 3)).toISOString().slice(0, 10));
  const readingsCsv = [['Date', ...readings.columns], ...readings.data.map((row, index) => [dates[index], ...row])]
    .map(row => row.join(',')).join('\n');
  const recommendation = source.pages[2].items.find(item => item.textBlock?.binding === 'leaf-recommendation').textBlock.text;
  const concludingParagraphs = source.pages[2].items.filter(item => item.kind === 'paragraph');
  const limitation = concludingParagraphs.at(-2).textBlock.text;
  const method = concludingParagraphs.at(-1).textBlock.text;
  const csv = [['Bay', 'Median °C', 'Water L/day', 'Harvest kg', 'Water L/kg', 'Scorches per 100', ...recommendationColumns].join(','),
    ...result.columns.map((label, column) => [label, '', result.data[1][column], result.data[2][column], '', '', '', '', ''].join(','))].join('\n');

  await button('New').click();
  await page.getByLabel('Report title').fill('How a Leaf Learns Summer');
  await button('Create report').click();
  await set('Page name', 'Cover');
  await combo('Bookmark level').selectOption('1');
  await authorLeafCover(page, controls, source.pages[0]);

  await importPages(plate, ['1 · Life-size plate']);
  await set('Page height (pt)', '792');
  await set('Page name', 'Life-size leaves');
  await combo('Bookmark level').selectOption('1');
  await authorLeafPlate(page, controls);
  await linkLeafPlateHeading(page, controls, applyTable);
  await caption(leafFinding, 36, 714, 540, 2, 14, 19, '#1f3a2c');
  await controls.placeTextBaseline(/^The 50% bay ran/, 'Y', 714);
  await glyph('10.4 cm').waitFor();
  await glyph('under light shade').waitFor();
  await button('Layers').click();
  await page.locator('#nav-scroll').getByRole('button', {name: '50% shade specimen', exact: true}).click();
  for (const [length, heading] of [['11', 'under heavier shade'], ['10.4', 'in more than one bay']]) {
    await button('Edit specimen source data').click();
    await cell('Header 1').waitFor();
    const headers = await sheet.getByRole('textbox', {name: /^Header \d+$/}).all();
    const names = await Promise.all(headers.map(input => input.inputValue()));
    const bayColumn = names.indexOf('Bay') + 1, lengthColumn = names.indexOf('Length cm') + 1;
    assert.ok(bayColumn > 0 && lengthColumn > 0);
    const rows = await sheet.getByRole('textbox', {name: new RegExp('^Row [0-9]+, column ' + bayColumn + '$')}).all();
    const row = (await Promise.all(rows.map(input => input.inputValue()))).indexOf('50% shade') + 1;
    assert.ok(row > 0);
    await cell('Row ' + row + ', column ' + lengthColumn).fill(length);
    await applyTable();
    await glyph(heading).waitFor();
    await button('Undo').click();
    await glyph('under light shade').waitFor();
  }

  await importPages(canopy, ['1 · Canopy temperature']);
  await set('Page height (pt)', '792');
  await set('Page name', 'Canopy heat and harvest');
  await combo('Bookmark level').selectOption('1');
  const snap = button('Snap');
  const restoreSnap = await snap.getAttribute('aria-pressed') === 'true';
  if (restoreSnap) await snap.click();
  await drawRectangle('#f7f1e2', 1, 1, 611, 791);
  await set('Width (pt)', '612');
  await set('Height (pt)', '792');
  await set('X (pt)', '0');
  await set('Y (pt)', '0');
  await button('Send to back').click();
  await glyph('Midday canopy temperature').click();
  await button('Edit source data').click();
  await page.locator('#table-csv-file').setInputFiles({name: 'canopy-dates.csv', mimeType: 'text/csv', buffer: Buffer.from(readingsCsv)});
  await sheet.getByRole('status').filter({hasText: '12 CSV rows loaded'}).waitFor();
  await applyTable();
  await combo('Highlight from').selectOption('2026-07-27');
  await combo('Highlight through').selectOption('2026-07-30');
  await set('Range color', '#f6d695');
  await set('Range opacity (%)', '100');
  await set('Comparison color', '#f0b94f');
  await set('Chart paper', '#f7f1e2');
  await set('Chart height (pt)', '214');
  await set('Y (pt)', '364');
  await set('Value unit', '');
  await page.getByText('Chart scale and target', {exact: true}).click();
  await combo('Horizontal axis').selectOption('date');
  await page.getByRole('checkbox', {name: 'Show chart title'}).uncheck();
  await page.getByRole('checkbox', {name: 'Fixed value scale'}).check();
  await page.getByLabel('Axis minimum', {exact: true}).fill('24');
  await page.getByLabel('Axis maximum', {exact: true}).fill('36');
  await combo('Axis intervals').selectOption('3');
  await button('Apply scale and target').click();
  await glyph('13 Jul').waitFor();
  await refineCanopyChart(controls);
  await caption('How a leaf learns summer', 36, 44, 320, 2, 11, 14, '#56695a');
  await placeTextBaseline('How a leaf learns summer', 'Y', 44);
  await caption('3', 542, 44, 34, 2, 12, 15, '#1f3a2c');
  await combo('Alignment').selectOption('right');
  await placeTextBaseline('3', 'Y', 44);
  await image('Greenhouse interior', 396, 60, 180, 238, 'arch');
  await caption('Photo: Philipp Deus, Pexels', 448, 312, 128, 0, 9, 12, '#56695a');
  await combo('Alignment').selectOption('right');
  await placeTextBaseline('Photo: Philipp Deus, Pexels', 'Y', 312);
  await watermark('FICTIONAL TRIAL', 208, 327, 20, 22, -12, '#1f3a2c');
  await caption('The hottest day\nmade the case\nfor shade', 34, 100, 361, 2, 46, 47, '#1f3a2c');
  await placeTextBaseline('The hottest day', 'Y', 100);
  await caption('Midday canopy temperature, °C', 36, 350, 340, 2, 17, 20, '#1f3a2c');
  await placeTextBaseline(/^Midday canopy temperature,/, 'Y', 350);
  await page.getByRole('checkbox', {name: 'Keep font for supported characters'}).check();
  await createHarvestWording(controls, applyTable);
  await button('Insert table').click();
  await page.getByLabel('Table name').fill('Greenhouse trial results');
  await button('Create table').click();
  await button('Edit cells').click();
  await page.locator('#table-csv-file').setInputFiles({name: 'harvest.csv', mimeType: 'text/csv', buffer: Buffer.from(csv)});
  await page.getByRole('dialog', {name: 'Edit table data'}).getByRole('status').filter({hasText: '3 CSV rows loaded'}).waitFor();
  await cell('Header 2').click();
  await calculation('Calculation').selectOption('median');
  await calculation('Calculation source table').selectOption({label: 'Canopy readings'});
  await waitForCalculatedCell('Row 1, column 2', '31.4');
  await cell('Header 5').click();
  await calculation('Calculation').selectOption('ratio');
  await calculation('Numerator column').selectOption({label: 'Water L/day'});
  await calculation('Denominator column').selectOption({label: 'Harvest kg'});
  await sheet.getByRole('spinbutton', {name: 'Calculation factor', exact: true}).fill('42');
  await sheet.getByRole('spinbutton', {name: 'Calculation factor', exact: true}).press('Tab');
  await waitForCalculatedCell('Row 2, column 5', '59');
  await cell('Header 6').click();
  await calculation('Calculation').selectOption('lookup');
  await calculation('Calculation source table').selectOption({label: 'Specimen measurements'});
  await calculation('Lookup key column').selectOption({label: 'Bay'});
  await calculation('Lookup value column').selectOption({label: 'Scorches per 100'});
  await waitForCalculatedCell('Row 1, column 6', '22');
  await bindHarvestWording(controls, 7);
  await applyTable();
  await button('Layers').click();
  await page.locator('#nav-scroll .layer').filter({has: button('Greenhouse trial results')}).getByRole('button', {name: 'Hide layer'}).click();
  await caption(canopyHeat, 36, 226, 346, 2, 13, 18, '#1f3a2c');
  await placeTextBaseline(/^On 30 July/, 'Y', 226);
  await page.getByRole('checkbox', {name: 'Use exact line spacing'}).check();
  await page.getByRole('checkbox', {name: 'Keep font for supported characters'}).check();
  await linkCanopyHeat(controls);
  for (const [x, heading, body] of [[36, 'Back the 30% cloth', recommendation], [322, 'One summer is not proof', limitation]]) {
    await caption(heading, x, 600, 254, 2, 22, 25, '#1f3a2c');
    await placeTextBaseline(heading, 'Y', 600);
    await caption(body, x, 623, 254, 2, 13, 17.5, '#1f3a2c');
    await set('Height (pt)', '96');
    await placeTextBaseline(new RegExp('^' + body.split(' ').slice(0, 3).join(' ')), 'Y', 623);
  }
  await button('Layers').click();
  await linkHarvestRecommendation(page, controls);
  await page.locator('#nav-scroll').getByRole('button', {name: 'Back the 30% cloth', exact: true}).click();
  await button('Edit Greenhouse trial results').click();
  await cell('Row 3, column 4').fill('55');
  await applyTable();
  await glyph('Back the 50% cloth').waitFor();
  await button('Edit Greenhouse trial results').click();
  await cell('Row 3, column 3').fill('100');
  await applyTable();
  await glyph('Retest the treatments').waitFor();
  const recommendations = await page.locator('#paper text').allTextContents();
  assert.match(recommendations.join(' '), /No bay alone led on both crop weight and water efficiency/);
  await button('Undo').click();
  await glyph('Back the 50% cloth').waitFor();
  await button('Undo').click();
  await glyph('Back the 30% cloth').waitFor();
  await drawRectangle('#cfc8b0', 36, 722, 576, 726);
  await button('Top left').click();
  await set('Height (pt)', '0.6');
  await button('Automatic pivot').click();
  await caption(method, 36, 740, 540, 0, 10.5, 14.5, '#56695a');
  await placeTextBaseline(/^Fictional trial\./, 'Y', 740);
  if (restoreSnap) await snap.click();

  await pageNamed('3 · Canopy heat and harvest');
  await glyph('Hot spell').waitFor();
  await button('Layers').click();
  await page.locator('#nav-scroll').getByRole('button', {name: 'Midday canopy temperature', exact: true}).click();
  await button('Edit source data').click();
  await cell('Row 1, column 2').fill('36');
  await applyTable();
  const paperText = () => page.locator('#paper text').allTextContents().then(values => values.join(' ').replace(/\s*°\s*C/g, '°C'));
  assert.match(await paperText(), /3\.8°C\s+between their medians/);
  await button('Undo').click();
  assert.match(await paperText(), /3\.5°C\s+between their medians/);
  await button('Edit source data').click();
  await cell('Row 8, column 2').fill('36');
  await applyTable();
  assert.match(await paperText(), /reached\s+36°C/);
  assert.match(await paperText(), /5\.6°C\s+gap/);
  await button('Undo').click();
  assert.match(await paperText(), /reached\s+35\.6°C/);

  await pageNamed('2 · Life-size leaves');
  await button('Place specimen results').click();
  await combo('Results source').selectOption({label: 'Greenhouse trial results'});
  await glyph('31.4').waitFor();
  const eightsBefore = await glyph('8').count();
  await glyph('30% shade').first().click();
  await button('Edit specimen source data').click();
  const header = (await sheet.getByRole('textbox', {name: /^Header /}).all());
  const values = await Promise.all(header.map(control => control.inputValue()));
  const scorchColumn = values.indexOf('Scorches per 100') + 1;
  const bayColumn = values.indexOf('Bay') + 1;
  assert.ok(scorchColumn > 0 && bayColumn > 0);
  const bays = await sheet.getByRole('textbox', {name: new RegExp('^Row [0-9]+, column ' + bayColumn + '$')}).all();
  const names = await Promise.all(bays.map(control => control.inputValue()));
  const shadeRow = names.indexOf('30% shade') + 1;
  await cell('Row ' + shadeRow + ', column ' + scorchColumn).fill('8');
  await applyTable();
  assert.equal(await glyph('8').count(), eightsBefore + 1);
  await button('Undo').click();
  assert.equal(await glyph('8').count(), eightsBefore);
  await page.locator('#paper text').filter({hasText: /^The 50% bay ran/}).click();
  await linkLeafFinding(controls);
  const plateText = async () => (await page.locator('#paper text').allTextContents()).join(' ').replace(/\s+/g, ' ');
  for (const [harvest, outcome, efficiency] of [['54', /yielded 11 kg less/, /needed the least water/],
    ['43', /matched the 30% bay’s harvest/, /used more water per kilogram/],
    ['40', /yielded 3 kg more/, /used more water per kilogram/]]) {
    await button('Edit Greenhouse trial results').click();
    await cell('Row 2, column 4').fill(harvest);
    await applyTable();
    assert.match(await plateText(), outcome);
    assert.match(await plateText(), efficiency);
    await glyph(harvest).first().waitFor();
    await button('Undo').click();
    assert.match(await plateText(), /yielded 9 kg less/);
  }
  await pageNamed('3 · Canopy heat and harvest');

  const file = await download('Save project', slug + '.folio.json');
  const project = JSON.parse(await readFile(file, 'utf8'));
  assert.deepEqual(project.pages.map(({width, height}) => [width, height]), [[612, 792], [612, 792], [612, 792]]);
  assert.deepEqual(project.pages.map(page => page.items.filter(item => item.kind === 'watermark').map(item => item.name)),
    project.pages.map(() => ['FICTIONAL TRIAL']));
  const cover = project.pages[0].items.find(item => item.name === 'Leaf cover artwork').children;
  const photo = cover.find(item => item.name === 'Leaf photograph');
  assert.equal(photo.crop.mask, 'original');
  assert.ok(photo.crop.placement);
  assert.ok(photo.crop.outline.filter(command => command.op === 'line').length >= 179);
  assert.equal(cover.find(item => item.name === 'Leaf half tint').vector.opacity, .24);
  const veins = cover.find(item => item.name === 'Leaf veins').children;
  assert.equal(veins.length, 18);
  assert.equal(new Set(veins.map(item => item.shapeStyleId)).size, 1);
  assert.ok(veins.every(item => item.shapeStyleId && item.vector.points.length === 15
    && item.vector.stroke.endWidth === .48 && item.commands.some(command => command.op === 'fill')));
  assert.equal(cover.find(item => item.name === 'Leaf midrib').vector.stroke.endWidth, .72);
  assert.equal(project.pages[1].items.filter(item => item.leafSpecimen?.tableBinding).length, 3);
  const plateResults = project.pages[1].items.find(item => item.specimenResults);
  const plateHeading = project.pages[1].items.find(item => item.textBlock?.text.startsWith('The largest leaves grew'));
  assert.equal(plateHeading.textBlock.text, 'The largest leaves grew\nunder light shade');
  assert.equal(plateHeading.textBlock.dataText.fields[0].kind, 'extreme');
  const measurements = project.tables[plateHeading.textBlock.dataText.fields[0].tableId];
  assert.equal(measurements.columns.find(column => column.label === 'Treatment phrase').calculation.kind, 'lookup');
  const spine = project.pages[1].items.find(item => item.name === 'Centimeter scale');
  const ordinates = spine.vector.points.map(point => point.y);
  assert.ok(Math.abs((Math.max(...ordinates) - Math.min(...ordinates)) * spine.scaleY - 10 * 72 / 2.54) < .001);
  for (const specimen of project.pages[1].items.filter(item => item.leafSpecimen)) {
    assert.equal(specimen.scaleY, 1);
    assert.ok(Math.abs(specimen.x + specimen.leafSpecimen.origin.x - [205, 353, 501][specimen.leafSpecimen.bay]) < .02);
    assert.ok(Math.abs(specimen.y + specimen.leafSpecimen.origin.y - 488) < .02);
  }
  const analysis = project.pages[2].items;
  const chart = analysis.find(item => item.chart?.binding).chart;
  const chartTable = chart.binding.tableId;
  assert.equal(chart.lineStyle.dateTickDays, 7);
  assert.equal(chart.lineStyle.showHeading, false);
  assert.ok(analysis.some(item => item.crop?.mask === 'arch'));
  const harvestFrame = analysis.find(item => project.tables[item.tableFrame?.tableId]?.name === 'Greenhouse trial results');
  assert.ok(harvestFrame.hidden);
  const heat = analysis.find(item => item.textBlock?.dataText);
  assert.equal(heat.textBlock.dataText.fields.length, 4);
  assert.equal(heat.textBlock.fixedLeading, true);
  assert.equal(heat.textBlock.glyphFallback, true);
  assert.equal(heat.commands.filter(command => command.text === '°' && command.values[0] === 0).length, 4);
  assert.ok(heat.commands.some(command => command.text?.includes('35.6') && command.values[0] === 2));
  const heatBaselines = [...new Set(heat.commands.filter(command => command.op === 'text').map(command => command.values[2]))];
  assert.deepEqual(heatBaselines.map(y => Math.round(y * 100) / 100), [566, 548, 530]);
  const harvest = project.tables[harvestFrame.tableFrame.tableId];
  assert.equal(plateResults.specimenResults.binding.tableId, harvestFrame.tableFrame.tableId);
  assert.equal(harvest.columns[1].calculation.tableId, chartTable);
  assert.equal(harvest.columns[4].calculation.factor, 42);
  assert.deepEqual(harvest.rows[1].slice(0, 6), ['30% shade', '27.9', '73', '52', '59', '6']);
  assert.equal(harvest.rows[1][6], 'Back the 30% cloth');
  assert.equal(analysis.filter(item => item.textBlock?.dataText?.fields.some(field => field.extreme?.also)).length, 3);
  const narrative = project.pages[1].items.find(item => item.textBlock?.text.startsWith('The 50% bay ran')).textBlock;
  assert.equal(narrative.text, leafFinding);
  assert.deepEqual(narrative.dataText.fields.map(field => field.comparison.against), ['row', 'row', 'row', 'minimum']);
  assert.ok(narrative.dataText.fields.every(field => field.tableId === harvestFrame.tableFrame.tableId));
  assert.ok(!project.pages.flatMap(entry => entry.items)
    .some(item => !item.hidden && (item.tableFrame?.overflow || item.textBlock?.overflow)));
  const pdf = await download('Export PDF', slug + '.pdf');
  const expected = await readFile(pdf);
  await page.locator('#open-file').setInputFiles(file);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await button('2 · Life-size leaves').click();
  await glyph('10.4 cm').waitFor();
  await button('3 · Canopy heat and harvest').click();
  await glyph('Hot spell').waitFor();
  assert.deepEqual(await readFile(await download('Export PDF', slug + '.pdf')), expected);
  assert.deepEqual(errors, []);
  console.log('Assembled a three-page Letter report with a new cover, life-size plate, canopy chart, harvest results and methods.');
} finally {
  await browser.close();
}
