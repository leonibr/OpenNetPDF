import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';
import {assemblyControls} from './report-assembly.mjs';
import {authorGridCover, gridWash} from './grid-cover.mjs';
import {authorDispatchPlot, dispatchChartCaption, dispatchRamp, dispatchTotalCaption,
  linkDispatchRamp, styleDispatchTotal} from './grid-dispatch.mjs';
import {authorGridLeasePage} from './grid-lease-page.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const findings = process.argv[2] || join(output, 'grid-lease-comparison-authored-from-blank.folio.json');
await mkdir(output, {recursive: true});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(9000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const controls = assemblyControls(page, output);
  const {paper, button, combo, glyph, set, drawRectangle, caption, importPages, watermark, dataField, download} = controls;
  const slug = 'the-grid-at-dusk-assembled-in-folio';
  const mist = '#e3edf7', ember = '#ff7a45';
  const sheet = page.getByRole('dialog', {name: 'Edit table data'});

  async function layer(name) {
    await button('Layers').click();
    await page.locator('#nav-scroll').getByRole('button', {name, exact: true}).click();
  }
  async function pageNamed(name) {
    await button('Pages').click();
    await button(name).click();
  }
  async function shortfall(style, title, x, y, width, height) {
    await button('Add chart').click();
    await combo('Style').selectOption(style);
    await set('Chart title', title);
    await set('Chart width (pt)', String(width));
    await set('Chart height (pt)', String(height));
    await set('Value unit', 'MWh');
    await set('Label color', mist);
    await combo('Data source').selectOption({label: 'Dispatch readings'});
    await combo('Series 1').selectOption({label: 'Schedule'});
    await combo('Subtract from series 1').selectOption({label: 'Calm output'});
    await set('Series 1 multiplier', '0.5');
    await combo('Series 1 values below zero').selectOption('zero');
    await set('Series 1 color', ember);
    await set('First table row', '3');
    await set('Rows to plot', '9');
    if (style === 'marks') {
      await combo('Heading').selectOption('total');
      await set('Total suffix', 'short');
    }
    await set('X (pt)', String(x));
    await set('Y (pt)', String(y));
  }

  await page.goto(url);
  await glyph('The Grid').waitFor();
  const source = await (await page.request.get(url + '/api/templates/the-grid-at-dusk')).json();
  const advisory = (pageIndex, binding) => source.pages[pageIndex].items.find(item => item.textBlock?.binding === binding).textBlock.text;
  const coverDeck = source.pages[0].items.find(item => item.textBlock).textBlock.text;
  const method = source.pages[2].items.filter(item => item.textBlock).at(-1).textBlock.text;
  const due = method.slice(method.indexOf('Results are due'));

  await button('New').click();
  await page.getByLabel('Report title').fill('The Grid at Dusk');
  await button('Create report').click();
  await set('Page name', 'Cover');
  await combo('Bookmark level').selectOption('1');
  await importPages(findings, ['1 · Lease trial', '2 · Dispatch chart']);
  await pageNamed('3 · Dispatch chart');
  await button('Move up').click();
  await set('Page name', 'Evening dispatch');
  await combo('Bookmark level').selectOption('1');
  await pageNamed('3 · Lease trial');
  await combo('Bookmark level').selectOption('1');

  await pageNamed('1 · Cover');
  await authorGridCover(controls, coverDeck, shortfall);

  await pageNamed('2 · Evening dispatch');
  await drawRectangle('#0e1a2c', 2, 2, 610, 790);
  await button('Send to back').click();
  const snap = button('Snap');
  const restoreSnap = await snap.getAttribute('aria-pressed') === 'true';
  if (restoreSnap) await snap.click();
  await layer('Evening dispatch');
  await combo('Series 3 values below zero').selectOption('zero');
  await set('Chart height (pt)', '386');
  await set('Y (pt)', '245');
  await set('Background', '#0e1a2c');
  await set('Mark thickness (pt)', '2.6');
  await set('Mark spacing (pt)', '3.6');
  await set('Column gap (pt)', '4.5');
  for (const [index, {label, column, subtract, color}] of [
    {label: 'Schedule', column: 'Schedule', color: '#ffffff'},
    {label: 'Calm output', column: 'Calm output', color: '#9cc4ee'},
    {label: 'Calm shortfall', column: 'Schedule', subtract: 'Calm output', color: '#ff7a45'},
    {label: 'Windy output', column: 'Windy output', color: '#c3cfdd'}
  ].entries()) {
    await button('Add chart data row').click();
    const number = index + 1;
    await combo('Row ' + number + ' value column').selectOption({label: column});
    if (subtract) await combo('Row ' + number + ' subtract column').selectOption({label: subtract});
    await set('Row ' + number + ' label', label);
    await set('Row ' + number + ' color', color);
  }
  await page.getByRole('checkbox', {name: 'Show chart title and legend'}).uncheck();
  await combo('Label peak series').selectOption({label: 'Short of schedule'});
  await set('Peak label suffix', 'short');
  await authorDispatchPlot(controls);
  await caption('The Grid at Dusk', 36, 44, 240, 0, 10, 14, '#c3cfdd');
  await caption('2', 536, 44, 40, 1, 10, 14, '#c3cfdd');
  await combo('Alignment').selectOption('right');
  await caption('On calm evenings the fleet\nmisses the entire ramp', 35, 91, 540, 1, 35, 38, '#ffffff');
  await caption(dispatchRamp, 36, 156, 530, 0, 12.5, 18, '#c3cfdd');
  await linkDispatchRamp(controls);
  await shortfall('total', dispatchTotalCaption, 35, 203, 400, 80);
  await styleDispatchTotal(controls);
  await caption('the total of the orange bars', 36, 271, 235, 0, 11, 16, '#ffffff');
  await caption('One bar is 1 MWh', 441, 212, 135, 1, 11.5, 15, '#ffffff');
  for (const [index, [label, color]] of [['Short of schedule', ember], ['Wind delivered', '#5e93c9'], ['Solar delivered', '#f7cf5b']].entries()) {
    const baseline = 229 + index * 16;
    await drawRectangle(color, 441, baseline - 7, 456, baseline - 5);
    await drawRectangle(color, 441, baseline - 3.6, 456, baseline - 1.5);
    await caption(label, 463, baseline, 113, 0, 11.5, 15, '#ffffff');
  }
  await caption(dispatchChartCaption, 36, 649, 540, 0, 11, 15, '#c3cfdd');
  await caption('Windy evenings covered themselves', 36, 690, 250, 1, 14.5, 17, '#ffffff');
  await caption(advisory(1, 'dispatch-windy'), 36, 710, 250, 0, 11.5, 16, '#c3cfdd');
  await caption('The quarterly total hid the gap', 318, 690, 255, 1, 14.5, 17, '#ffffff');
  await caption(advisory(1, 'dispatch-quarter'), 318, 710, 255, 0, 11.5, 16, '#c3cfdd');
  const quarterlyShortfall = {table: 'Dispatch readings', kind: 'sum', column: 'Schedule', subtract: 'Calm output',
    firstRow: 3, rowLimit: 9, floorAtZero: true};
  const megawattHoursToQuarterlyGigawattHours = .5 * 28 / 1000;
  await dataField('2.38', {...quarterlyShortfall, factor: megawattHoursToQuarterlyGigawattHours, format: 'decimal', decimals: 2});
  await dataField('0.9%', {...quarterlyShortfall, factor: megawattHoursToQuarterlyGigawattHours / 268, format: 'percent', decimals: 1});
  await watermark('FICTIONAL REPORT', 406, 133, 18, 30, -17, '#ffffff');
  if (restoreSnap) await snap.click();

  await pageNamed('3 · Lease trial');
  await authorGridLeasePage(controls, layer, due);

  await layer('Battery lease scenarios');
  await combo('Proposed trial').selectOption('0');
  await glyph('Not 30, not 40.').waitFor();
  await button('Undo').click();
  await glyph('Not 20, not 40.').waitFor();
  await set('Calm evenings', '12');
  await paper.getByText(/about 12 such evenings in 45 days/).waitFor();
  await glyph('Under 65').waitFor();
  await button('Undo').click();
  await paper.getByText(/about 14 such evenings in 45 days/).waitFor();
  await button('Edit lease source data').click();
  await sheet.getByRole('textbox', {name: 'Row 7, column 4', exact: true}).fill('150');
  await button('Apply').click();
  await glyph('81 of 86 MWh').waitFor();
  await pageNamed('1 · Cover');
  await glyph('86 MWh short').waitFor();
  await pageNamed('2 · Evening dispatch');
  await glyph('86 MWh').waitFor();
  await glyph('38 MW short').waitFor();
  assert.match((await paper.locator('text').allTextContents()).join(' '), /lost\s+2\.41\s+GWh/);
  assert.match((await paper.locator('text').allTextContents()).join(' '), /schedule climbs\s+38\s+MW/);
  const displayedShortfall = await glyph('Calm shortfall').evaluate(label => {
    const baseline = label.getScreenCTM().f;
    return [...label.closest('[data-item]').querySelectorAll('text')]
      .filter(text => Math.abs(text.getScreenCTM().f - baseline) < .1).map(text => text.textContent);
  });
  assert.equal(displayedShortfall[7], '38');
  await button('Undo').click();
  await glyph('81 of 85 MWh').waitFor();

  await layer('Battery lease scenarios');
  await button('Edit lease source data').click();
  await sheet.getByRole('textbox', {name: 'Row 3, column 3', exact: true}).fill('120');
  await button('Apply').click();
  await glyph('79 of 83 MWh').waitFor();
  await pageNamed('1 · Cover');
  await glyph('83 MWh short').waitFor();
  await pageNamed('2 · Evening dispatch');
  await glyph('83 MWh').waitFor();
  await button('Undo').click();
  await glyph('81 of 85 MWh').waitFor();

  const file = await download('Save project', slug + '.folio.json');
  const report = JSON.parse(await readFile(file, 'utf8'));
  assert.deepEqual(report.pages.map(({name, width, height}) => [name, width, height]),
    [['Cover', 612, 792], ['Evening dispatch', 612, 792], ['Lease trial', 612, 792]]);
  const [cover, dispatch, lease] = report.pages;
  const dispatchChart = dispatch.items.find(item => item.chart?.style === 'stacked-marks');
  assert.equal(dispatchChart.chart.marks.plot.fixedSpacing, true);
  assert.deepEqual(dispatchChart.chart.markTable.rows.map(row => row.label),
    ['Schedule', 'Calm output', 'Calm shortfall', 'Windy output']);
  assert.ok(dispatchChart.commands.some(command => command.op === 'text' && command.text === 'Calm shortfall'));
  const photo = cover.items.find(item => item.name === 'Full-page wind photograph');
  assert.equal(photo.crop.frame[2] - photo.crop.frame[0], cover.width);
  assert.equal(photo.crop.frame[3] - photo.crop.frame[1], cover.height);
  assert.deepEqual(cover.items.slice(1, 4).map(item => item.name), gridWash.map(tint => tint.name));
  assert.equal(cover.items[1].vector.opacity, .15);
  assert.deepEqual(cover.items.slice(2, 4).map(item => item.vector.fade.layers), [30, 40]);
  const markChart = cover.items.find(item => item.chart?.title === 'Cover shortfall');
  assert.equal(markChart.chart.marks.aside, true);
  assert.equal(markChart.commands.filter(command => command.op === 'close').length, 85);
  assert.deepEqual(report.pages.map(page => page.items.filter(item => item.kind === 'watermark').map(item => item.name)),
    report.pages.map(() => ['FICTIONAL REPORT']));
  const table = lease.items.find(item => item.reserveStudy).reserveStudy.tableBinding.tableId;
  const leaseStudy = lease.items.find(item => item.reserveStudy);
  const methodology = lease.items.find(item => item.textBlock?.binding === 'reserve-method');
  const alternatives = lease.items.find(item => item.textBlock?.binding === 'reserve-alternatives');
  assert.deepEqual(leaseStudy.reserveStudy.presentation, {legend: false, assumptions: false});
  assert.equal(methodology.textBlock.reserveSource, leaseStudy.reserveStudy.id);
  assert.equal(alternatives.textBlock.reserveSource, leaseStudy.reserveStudy.id);
  assert.ok(report.tables[table]);
  assert.ok([...cover.items, ...dispatch.items].filter(item => item.chart).every(item => item.chart.binding.tableId === table));
  const narrative = dispatch.items.find(item => item.textBlock?.dataText).textBlock;
  assert.equal(narrative.text, dispatchRamp);
  assert.deepEqual(narrative.dataText.fields.map(field => field.kind), ['difference', 'cell']);
  assert.ok(narrative.dataText.fields.every(field => field.tableId === table));
  const quarterly = dispatch.items.find(item => item.textBlock?.dataText?.fields.some(field => field.kind === 'sum')).textBlock;
  assert.match(quarterly.text, /2\.38 GWh.*0\.9%/);
  assert.equal(quarterly.dataText.fields.length, 2);
  const overset = report.pages.flatMap(entry => entry.items).filter(item => item.tableFrame?.overflow || item.textBlock?.overflow);
  assert.deepEqual(overset.map(item => item.name), []);

  const pdf = await download('Export PDF', slug + '.pdf');
  const expected = await readFile(pdf);
  await page.locator('#open-file').setInputFiles(file);
  await page.getByText('Project opened', {exact: true}).waitFor();
  await glyph('85 MWh short').waitFor();
  await pageNamed('2 · Evening dispatch');
  await glyph('85 MWh').waitFor();
  await pageNamed('3 · Lease trial');
  await glyph('81 of 85 MWh').waitFor();
  assert.deepEqual(await readFile(await download('Export PDF', slug + '.pdf')), expected);
  assert.deepEqual(errors, []);
  console.log('Assembled three Letter pages in Folio with one dispatch table behind the cover, both dispatch figures and the lease analysis.');
} finally {
  await browser.close();
}
