import assert from 'node:assert/strict';
import {access, copyFile, mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const folder = await mkdtemp(join(tmpdir(), 'folio-mcp-charts-'));
const client = new Client({name: 'folio-chart-test', version: '1.0.0'});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});

const design = {
  title: 'Two studies in time',
  inputs: [
    {mode: 'dataset', key: 'canopy', name: 'Canopy readings', fields: [
      {key: 'date', label: 'Date'}, {key: 'open', label: 'Open bay'}, {key: 'shade', label: '30% shade'}],
    sample: [
      {date: '2026-07-06', open: 28.6, shade: 26.2}, {date: '2026-07-09', open: 29.4, shade: 26.8},
      {date: '2026-07-13', open: 35.6, shade: 30.4}, {date: '2026-07-20', open: 30.6, shade: 27.5}
    ]},
    {mode: 'dataset', key: 'dispatch', name: 'Dispatch readings', fields: [
      {key: 'time', label: 'Time'}, {key: 'solar', label: 'Solar'}, {key: 'calm', label: 'Calm output'},
      {key: 'schedule', label: 'Schedule'}], sample: [
      {time: '16:00', solar: 18, calm: 114, schedule: 118}, {time: '17:00', solar: 0, calm: 114, schedule: 136},
      {time: '18:00', solar: 0, calm: 112, schedule: 148}
    ]}
  ],
  pages: [
    {name: 'Greenhouse canopy', layers: [
      {kind: 'text', name: 'Greenhouse heading', x: 36, y: 60, width: 540, height: 100,
        parts: ['Midday canopy temperature'], font: 'serif', size: 36, color: '#1f3a2c'},
      {kind: 'chart', name: 'Canopy chart', x: 36, y: 173, width: 540, height: 380, input: 'canopy',
        style: 'line', title: 'Canopy temperature', category: 'date', axis: 'fit',
        series: [{field: 'open', color: '#9a4a1c'}, {field: 'shade', color: '#4f8138'}],
        valueAxis: {minimum: 24, maximum: 40, intervals: 4}, lineStyle: {dateTickDays: 7, endLabels: true,
          showHeading: false, background: '#f7f1e2', ink: '#1f3a2c',
          marker: 'circle', markerSize: 6, lineWidth: 2, gridColor: '#cfc8b0',
          labels: {axisFont: 'mono', axisSize: 10, endFont: 'serif', endSize: 13, readingSize: 11.5},
          highlight: {from: '2026-07-09', to: '2026-07-13', label: 'Hot spell',
            edges: 'points', padding: 9, extendTop: 18, captionPosition: 'inside',
            readings: [{series: 'open', position: 'above', distance: 11},
              {series: 'shade', position: 'below', distance: 19, color: '#1f3a2c'}]},
          band: {first: 'open', second: 'shade'}}},
      {kind: 'text', name: 'Canopy gap', x: 36, y: 600, width: 400, height: 36,
        parts: ['13 July gap: ', {input: 'canopy', field: 'open', subtractField: 'shade',
          rowLabelField: 'date', rowLabel: '2026-07-13'}, ' °C']}
    ]},
    {name: 'Evening dispatch', layers: [
      {kind: 'rectangle', name: 'Paper', x: 0, y: 0, width: 612, height: 792, color: '#0e1a2c'},
      {kind: 'text', name: 'Dispatch heading', x: 36, y: 60, width: 540, height: 100,
        parts: ['Evening dispatch'], size: 36, font: 'serif', color: '#ffffff'},
      {kind: 'chart', name: 'Dispatch chart', x: 36, y: 173, width: 540, height: 380, input: 'dispatch',
        style: 'stacked-marks', title: 'Evening stack', category: 'time', unit: 'MW',
        marks: {pitch: 3.6, thickness: 2.6, gap: 4.5, ink: '#e3edf7', background: '#0e1a2c', valuePerMark: 2,
          plot: {fixedSpacing: true, guides: 'ticks', leftInset: 67.75, rightInset: 1}},
        series: [{field: 'solar', color: '#d2a34e'}, {field: 'calm', subtractField: 'solar', color: '#9cc4ee'},
          {field: 'schedule', subtractField: 'calm', floorAtZero: true, color: '#ff7a45'}],
        markTable: {heading: false, peak: {field: 'schedule', suffix: 'short', size: 15},
          print: {columnHeading: 'MW, from', valueSize: 11.5, rowLeading: 22, ruleColor: '#33445c',
            ink: '#ffffff', footerGap: 6, ruleWidth: .65}, rows: [
          {field: 'schedule', label: 'Schedule', color: '#ffffff'}, {field: 'calm', label: 'Calm output', color: '#9cc4ee'},
          {field: 'schedule', subtractField: 'calm', label: 'Shortfall', color: '#ff7a45', bold: true}]}},
      {kind: 'text', name: 'Trial-window total', x: 36, y: 593, width: 540, height: 70, size: 18, color: '#ffffff',
        parts: ['Trial-window shortfall: ', {input: 'dispatch', sum: 'schedule', subtractField: 'calm', floorAtZero: true,
          firstRow: 2, rowLimit: 2, factor: .5}, ' MWh']},
      {kind: 'chart', name: 'Dispatch total', x: 36, y: 665, width: 300, height: 80, input: 'dispatch',
        style: 'total', title: 'Missing from delivery', category: 'time', unit: 'MWh', firstRow: 2, rowLimit: 2,
        series: [{field: 'schedule', subtractField: 'calm', multiplier: .5, floorAtZero: true, color: '#ff7a45'}],
        marks: {ink: '#ffffff', totalPrint: {numberSize: 44, captionGap: 19}}}
    ]}
  ]
};

try {
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder}
  }));
  async function call(name, args) {
    const reply = await client.callTool({name, arguments: args});
    assert.ok(!reply.isError, JSON.stringify(reply.content));
    return reply.structuredContent;
  }

  const project = 'folio-mcp-chart-studies.folio.json';
  const {sample} = await call('folio_author_template', {design, output: project});
  const path = join(folder, project);
  const portable = JSON.parse(await readFile(path, 'utf8'));
  const line = portable.pages[0].items[1];
  const bars = portable.pages[1].items[2];
  const total = portable.pages[1].items[4];
  assert.equal(line.chart.lineStyle.band.first, line.chart.binding.series[0].column);
  assert.equal(line.chart.lineStyle.band.second, line.chart.binding.series[1].column);
  assert.equal(line.chart.lineStyle.highlight.readings[0].series, line.chart.binding.series[0].column);
  assert.equal(line.commands.find(command => command.text === '35.6').values[3], 11.5);
  assert.ok(line.commands.some(command => command.op === 'alpha' && command.values[0] === .34));
  assert.ok(line.commands.some(command => command.op === 'alpha' && command.values[0] === .45));
  const markerCount = line.commands.filter((command, index) => command.op === 'move'
    && line.commands.slice(index + 1, index + 20).every(next => next.op === 'line')
    && line.commands[index + 20]?.op === 'close').length;
  assert.equal(markerCount, 8);
  assert.equal(bars.chart.markTable.rows[2].subtractColumn, bars.chart.binding.series[1].column);
  assert.equal(bars.chart.markTable.peak.column, bars.chart.binding.series[2].column);
  assert.deepEqual(bars.chart.marks.plot, design.pages[1].layers[2].marks.plot);
  const inspection = await call('folio_inspect_design', {design: project});
  assert.equal(inspection.pages[0].layers[1].chart.axis, 'fit');
  assert.deepEqual(inspection.pages[0].layers[1].chart.lineStyle, line.chart.lineStyle);
  assert.deepEqual(inspection.pages[1].layers[2].chart.markTable, bars.chart.markTable);
  assert.deepEqual(inspection.pages[1].layers[2].chart.marks.plot, bars.chart.marks.plot);
  assert.equal(bars.chart.markTable.rows[2].bold, true);
  assert.equal(bars.chart.markTable.print.valueSize, 11.5);
  assert.equal(total.commands.find(command => command.op === 'text').values[3], 44);
  assert.deepEqual(inspection.pages[1].layers[4].chart.marks.totalPrint, {numberSize: 44, captionGap: 19});

  const invalid = structuredClone(design);
  invalid.pages[0].layers[1].lineStyle.band.first = 'date';
  const rejected = await client.callTool({name: 'folio_author_template', arguments: {design: invalid, output: 'invalid.folio.json'}});
  assert.ok(rejected.isError);
  assert.match(JSON.stringify(rejected.content), /must be a plotted series.*Canopy chart/);
  await assert.rejects(access(join(folder, 'invalid.folio.json')), {code: 'ENOENT'});

  const data = structuredClone(sample);
  data.datasets.canopy[2].open = 36.4;
  data.datasets.dispatch[1].schedule = 108;
  data.datasets.dispatch[2].schedule = 152;
  const invalidData = structuredClone(data);
  invalidData.datasets.canopy[1].date = '2026-07-06';
  invalidData.datasets.dispatch[1].schedule = null;
  invalidData.datasets.dispatch[2].schedule = 200;
  await writeFile(join(folder, 'invalid.data.json'), JSON.stringify(invalidData));
  const blocked = await call('folio_preflight_report', {template: project, data: 'invalid.data.json'});
  assert.equal(blocked.ready, false);
  assert.ok(blocked.issues.some(issue => issue.layer === 'Canopy chart' && /increasing order/.test(issue.detail)));
  assert.ok(blocked.issues.some(issue => issue.layer === 'Trial-window total' && /needs numeric values/.test(issue.detail)));
  assert.ok(blocked.issues.some(issue => /increase the chart height/i.test(issue.detail)));
  const dataFile = 'folio-mcp-chart-studies.data.json';
  await writeFile(join(folder, dataFile), JSON.stringify(data, null, 2));
  const preflight = await call('folio_preflight_report', {template: project, data: dataFile});
  assert.equal(preflight.ready, true, JSON.stringify(preflight.issues));
  assert.equal(preflight.pageCount, 2);
  const pdf = 'folio-mcp-chart-studies.pdf';
  await call('folio_render_report', {template: project, data: dataFile, output: pdf});

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const faults = [];
  page.on('pageerror', fault => faults.push(fault.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const glyph = text => page.locator('#paper').getByText(text, {exact: true});
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(path);
  await glyph('Hot spell').waitFor();
  await glyph('13 Jul').waitFor();
  await button('Layers').click();
  await button('Canopy chart').click();
  assert.equal(await page.getByRole('combobox', {name: 'Horizontal axis'}).inputValue(), 'date');
  assert.equal(await page.getByRole('spinbutton', {name: 'Date tick interval (days)'}).inputValue(), '7');
  assert.equal(await page.getByRole('combobox', {name: 'Series labels'}).inputValue(), 'end');
  assert.equal(await page.getByRole('combobox', {name: 'Point markers'}).inputValue(), 'circle');
  assert.equal(await page.getByRole('combobox', {name: 'Range edges'}).inputValue(), 'points');
  await button('Template data').click();
  await page.getByLabel('Open JSON file', {exact: true}).setInputFiles(join(folder, dataFile));
  await page.getByRole('dialog', {name: 'Template data'}).getByRole('status').filter({hasText: 'Data file loaded.'}).waitFor();
  await button('Apply data').click();
  await glyph('36.4').waitFor();
  await button('Pages').click();
  await button('2 · Evening dispatch').click();
  await glyph('40 MW short').waitFor();
  await glyph('Shortfall').waitFor();
  await glyph('MW, from').waitFor();
  await glyph('20 MWh').waitFor();
  await glyph('Trial-window shortfall: 20 MWh').waitFor();
  const pending = page.waitForEvent('download');
  await button('Export PDF').click();
  const visual = await readFile(await (await pending).path());
  assert.deepEqual(visual, await readFile(join(folder, pdf)));
  const [canopyText, dispatchText] = await page.evaluate(async data => {
    const runtime = '/proof-runtime/';
    const pdfjs = await import(runtime + 'pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(data), wasmUrl: runtime + 'wasm/'});
    try {
      const report = await loader.promise;
      return await Promise.all([1, 2].map(async number => {
        const page = await report.getPage(number);
        return (await page.getTextContent()).items.map(item => item.str).join(' ');
      }));
    } finally { await loader.destroy(); }
  }, visual.toString('base64'));
  for (const label of ['13 Jul', 'Hot spell', '36.4', '13 July gap: 6 °C']) assert.ok(canopyText.includes(label), label);
  for (const label of ['Shortfall', '40 MW short', 'Trial-window shortfall: 20 MWh']) assert.ok(dispatchText.includes(label), label);
  await button('Layers').click();
  await button('Dispatch chart').click();
  await button('Detach chart data').click();
  await glyph('40 MW short').waitFor();
  await page.getByText('Table typography and rules', {exact: true}).click();
  const size = page.getByLabel('Table value size (pt)', {exact: true});
  assert.equal(await size.inputValue(), '11.5');
  await size.fill('12');
  await size.press('Tab');
  const snapshotDownload = page.waitForEvent('download');
  await button('Save project').click();
  const savedSnapshot = JSON.parse(await readFile(await (await snapshotDownload).path(), 'utf8'));
  const detached = savedSnapshot.pages[1].items[2].chart;
  assert.equal(detached.binding, undefined);
  assert.equal(detached.markTable.print.valueSize, 12);
  assert.equal(detached.snapshot.tableRows.length, 3);
  await button('Pages').click();
  await button('1 · Greenhouse canopy').click();
  await button('Layers').click();
  await button('Canopy chart').click();
  await button('Detach chart data').click();
  await glyph('36.4').waitFor();
  await page.getByText('Highlighted reading placement', {exact: true}).click();
  assert.equal(await page.getByRole('combobox', {name: 'Open bay label position'}).inputValue(), 'above');
  assert.equal(await page.getByRole('combobox', {name: '30% shade label position'}).inputValue(), 'below');
  const lineSnapshotDownload = page.waitForEvent('download');
  await button('Save project').click();
  const lineSnapshot = JSON.parse(await readFile(await (await lineSnapshotDownload).path(), 'utf8'));
  assert.deepEqual(lineSnapshot.pages[0].items[1].chart.lineStyle.highlight.readings.map(item => item.series), ['0', '1']);
  assert.deepEqual(faults, []);
  await mkdir(output, {recursive: true});
  for (const file of [project, dataFile, pdf]) await copyFile(join(folder, file), join(output, file));
  console.log('MCP authored and inspected calendar line and stacked mark charts. Browser editing, replacement-data preflight, and native PDF parity passed.');
} finally {
  await client.close();
  await browser.close();
  await rm(folder, {recursive: true, force: true});
}
