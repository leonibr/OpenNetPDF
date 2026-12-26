import assert from 'node:assert/strict';
import {access, mkdir, mkdtemp, readFile, realpath, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const root = await mkdtemp(join(tmpdir(), 'folio-author-template-'));
const folder = await realpath(root);
const client = new Client({name: 'folio-author-test', version: '1.0.0'});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});

const box = (name, x, y, width, height) => ({name, x, y, width, height});
const design = {
  title: 'Waterfront Operations',
  author: 'North Basin Authority',
  readingLanguage: 'en-GB',
  colorInputs: [{source: '#174F56', key: 'accent'}],
  stories: [{key: 'harborNotes', parts: ['Notes\nAlpha ', {input: 'review', field: 'summary'}, ' Charlie Delta']}],
  inputs: [
    {mode: 'values', key: 'review', name: 'Review', fields: [
      {key: 'period', label: 'Reporting period', sample: 'Spring'},
      {key: 'summary', label: 'Harbor summary', sample: 'Bravo'}]},
    {mode: 'dataset', key: 'freight', name: 'Port activity', headerColor: '#174f56',
      printView: {group: {field: 'dock', hideColumn: true, subtotals: ['tonnage']}},
      fields: [{key: 'dock', label: 'Terminal'}, {key: 'tonnage', label: 'Tonnage'}, {key: 'hours', label: 'Turnaround hours'}],
      sample: [{dock: 'East Pier', tonnage: 35, hours: 5}, {dock: 'Roosevelt Wharf', tonnage: 51, hours: 7}]}
  ],
  pages: [
    {name: 'Operations review', layers: [
      {kind: 'text', ...box('Masthead', 44, 43, 524, 22), parts: ['NORTH BASIN AUTHORITY'],
        font: 'bold', size: 10, color: '#174f56'},
      {kind: 'text', ...box('Edition title', 44, 78, 524, 72),
        parts: [{input: 'review', field: 'period'}, ' Operations Review'], font: 'serif', size: 39, characterWidth: 91,
        firstLineIndent: 8, hangingIndent: 14, align: 'justify',
        reading: {role: 'H1', order: 1}},
      {kind: 'text', ...box('Standfirst', 44, 151, 405, 84),
        parts: ['Comparing cargo volumes across the terminals served\nby the North Basin Authority at 45° north.\n',
          {input: 'freight', field: 'tonnage', rowLabelField: 'dock', rowLabel: 'Roosevelt Wharf',
            comparison: {against: 'minimum', less: 'Roosevelt Wharf handled {gap} fewer tonnes.',
              equal: 'Roosevelt Wharf tied for the lowest volume.', greater: 'Roosevelt Wharf handled {gap} more tonnes.'}}],
        font: 'serif', size: 16, leading: 18, spaceAfter: 6, fixedLeading: true, glyphFallback: true, color: '#364755'},
      {kind: 'chart', ...box('Tonnage comparison', 44, 246, 524, 390), title: 'Cargo volume by terminal',
        style: 'bar', input: 'freight', category: 'dock', series: [{field: 'tonnage', color: '#12857e'}], unit: 't',
        reading: {role: 'Figure', order: 2, alt: 'Horizontal bars compare the cargo volume received at each terminal.'}},
      {kind: 'rectangle', ...box('Masthead rule', 44, 67, 524, 1), color: '#12857e'},
      {kind: 'rectangle', ...box('Footer band', 44, 710, 524, 25),
        fill: {kind: 'stacked-fade', color: '#12857e', layers: 8, extent: .8, opacity: .04}},
      {kind: 'text', ...box('Edition footer', 54, 716, 270, 17), parts: ['PORT ACTIVITY  /  OPERATIONS SERIES'],
        font: 'bold', size: 8, color: '#174f56',
        showWhen: {input: 'review', field: 'period', operator: 'equals', value: 'Spring'}},
      {kind: 'story', ...box('Harbor notes', 458, 151, 66, 46), story: 'harborNotes',
        size: 18, leading: 22, keepParagraphLines: true},
      {kind: 'text', ...box('Smallest terminal', 44, 680, 524, 25), size: 12,
        parts: ['Lowest volume: ', {input: 'freight', field: 'dock',
          extreme: {byField: 'tonnage', direction: 'minimum', tieText: 'Multiple terminals'}}]},
      {kind: 'text', ...box('Common leader', 290, 680, 278, 25), size: 12,
        parts: ['Combined ranking: ', {input: 'freight', field: 'dock',
          extreme: {byField: 'tonnage', direction: 'minimum',
            also: {byField: 'hours', direction: 'minimum', otherwiseText: 'No common leader'}}}]}
    ]},
    {name: 'Activity register', layers: [
      {kind: 'text', ...box('Register heading', 44, 48, 524, 60), parts: ['Activity register'], font: 'serif', size: 30},
      {kind: 'table', ...box('Activity by terminal', 44, 129, 524, 390), input: 'freight'},
      {kind: 'story', ...box('Harbor notes continued', 44, 546, 66, 110), story: 'harborNotes',
        size: 18, leading: 22},
      {kind: 'text', ...box('Season marker', 215, 546, 150, 70),
        parts: ['West North South ', {input: 'review', field: 'period'}], size: 18, leading: 22,
        columns: {count: 2, balance: true}, keepParagraphLines: true}
    ]}
  ]
};
const data = {colors: {accent: '#7D2946'}, values: {review: {period: 'Autumn', summary: 'Harbor arrivals'}},
  datasets: {freight: [{dock: 'Granite Wharf', tonnage: 47, hours: 7}, {dock: 'Roosevelt Wharf', tonnage: 66, hours: 5}]}};

try {
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: folder}
  }));

  async function call(name, args) {
    const reply = await client.callTool({name, arguments: args});
    if (reply.isError) assert.fail(JSON.stringify(reply.content));
    return reply.structuredContent;
  }

  const created = await call('folio_author_template', {design, output: 'waterfront.folio.json'});
  assert.deepEqual(created.schema.properties.values.properties.review.required, ['period', 'summary']);
  assert.deepEqual(created.schema.properties.datasets.required, ['freight']);
  assert.equal(created.sample.datasets.freight[0].tonnage, '35');
  assert.deepEqual(created.sample.colors, {accent: null});
  assert.deepEqual(created.schema.properties.colors.required, ['accent']);
  const path = join(folder, 'waterfront.folio.json');
  const portable = JSON.parse(await readFile(path, 'utf8'));
  const [first, second] = portable.pages;
  assert.deepEqual(portable.templateColorInputs, {'#174f56': 'accent'});
  assert.equal(first.items[1].textBlock.dataText.fields.length, 1);
  assert.equal(first.items[1].textBlock.characterWidth, 91);
  assert.equal(first.items[1].textBlock.firstLineIndent, 8);
  assert.equal(first.items[1].textBlock.hangingIndent, 14);
  assert.equal(first.items[1].textBlock.alignment, 'justify');
  assert.ok(first.items[1].commands.some(command => command.op === 'matrix' && command.values[0] === .91));
  const standfirstBaselines = [...new Set(first.items[2].commands.filter(command => command.op === 'text')
    .map(command => command.values[2]))];
  assert.deepEqual(standfirstBaselines.map(y => Math.round(standfirstBaselines[0] - y)), [0, 24, 48]);
  assert.ok(first.items[2].commands.some(command => command.text === '°' && command.values[0] === 0));
  assert.ok(first.items[2].commands.some(command => command.text?.endsWith('45') && command.values[0] === 2));
  assert.equal(first.items[3].chart.binding.tableId, second.items[1].tableFrame.tableId);
  assert.ok(first.items[0].commands.some(command => command.text === 'NORTH BASIN AUTHORITY'));
  assert.equal(first.items[4].vector.color, '#12857e');
  assert.deepEqual(first.items[5].vector.fade, {angle: 90, extent: .8, layers: 8, opacity: .04, darkest: 'end'});
  assert.equal(first.items[5].commands.filter(command => command.op === 'fill').length, 8);
  assert.equal(first.items[6].visibilityRule.tableId, first.items[1].textBlock.dataText.fields[0].tableId);
  assert.ok(second.items[1].commands.some(command => command.text === 'East Pier'));
  const opening = first.items[7].textBlock;
  const continuation = second.items[2].textBlock;
  assert.equal(portable.stories[opening.thread], 'Notes\nAlpha {{1}} Charlie Delta');
  assert.equal(portable.storyFields[opening.thread].length, 1);
  assert.equal(opening.text, 'Notes');
  assert.equal(opening.order, 0);
  assert.equal(continuation.thread, opening.thread);
  assert.equal(continuation.text, 'Alpha Bravo Charlie Delta');
  assert.equal(continuation.order, 1);
  assert.equal(continuation.overflow, 0);
  const inspected = await call('folio_inspect_design', {design: 'waterfront.folio.json'});
  assert.equal(inspected.readingLanguage, 'en-GB');
  assert.equal(inspected.pages[0].layers[2].textFrame.spaceAfter, 6);
  assert.equal(inspected.pages[0].layers[2].textFrame.fixedLeading, true);
  assert.equal(inspected.pages[0].layers[2].textFrame.glyphFallback, true);
  assert.equal(inspected.pages[0].layers[8].fields[0].extreme.direction, 'minimum');
  assert.equal(inspected.pages[0].layers[9].fields[0].extreme.also.otherwiseText, 'No common leader');
  assert.deepEqual(inspected.pages[0].layers[1].reading, {role: 'H1', order: 1});
  assert.deepEqual(inspected.pages[0].layers[3].reading, design.pages[0].layers[3].reading);
  const freight = inspected.tables.find(table => table.name === 'Port activity');
  assert.deepEqual(freight.printView.group, {columnId: freight.columns[0].id, hideColumn: true, subtotals: [freight.columns[1].id]});
  assert.deepEqual(inspected.pages[1].layers[2].textFrame.story, {id: opening.thread, order: 1});
  assert.equal(inspected.pages[1].layers[2].fields[0].id, 1);
  assert.equal(inspected.pages[0].layers[7].textFrame.keepParagraphLines, true);
  assert.deepEqual(inspected.pages[1].layers[3].textFrame.columns, {count: 2, gutter: 18, balance: true});
  assert.equal(inspected.pages[1].layers[3].textFrame.overflow, 0);

  const rejected = structuredClone(design);
  rejected.pages[0].layers[1].height = 4;
  const errors = await client.callTool({name: 'folio_author_template',
    arguments: {design: rejected, output: 'overset.folio.json'}});
  assert.equal(errors.isError, true);
  assert.match(JSON.stringify(errors.content), /Edition title.*characters/);
  await assert.rejects(access(join(folder, 'overset.folio.json')), {code: 'ENOENT'});
  const badStory = structuredClone(design);
  badStory.pages[1].layers[2].story = 'missing';
  const missingStory = await client.callTool({name: 'folio_author_template',
    arguments: {design: badStory, output: 'missing-story.folio.json'}});
  assert.equal(missingStory.isError, true);
  assert.match(JSON.stringify(missingStory.content), /Unknown story.*missing/);
  await assert.rejects(access(join(folder, 'missing-story.folio.json')), {code: 'ENOENT'});
  const badColumns = structuredClone(design);
  badColumns.pages[1].layers[3].columns.gutter = 144;
  const impossibleGutter = await client.callTool({name: 'folio_author_template',
    arguments: {design: badColumns, output: 'invalid-columns.folio.json'}});
  assert.equal(impossibleGutter.isError, true);
  assert.match(JSON.stringify(impossibleGutter.content), /too narrow.*columns/);
  await assert.rejects(access(join(folder, 'invalid-columns.folio.json')), {code: 'ENOENT'});
  const cutStory = structuredClone(design);
  cutStory.pages[1].layers[2].height = 24;
  const storyOverset = await client.callTool({name: 'folio_author_template',
    arguments: {design: cutStory, output: 'story-overset.folio.json'}});
  assert.equal(storyOverset.isError, true);
  assert.match(JSON.stringify(storyOverset.content), /Harbor notes continued.*characters/);
  await assert.rejects(access(join(folder, 'story-overset.folio.json')), {code: 'ENOENT'});
  const conflict = await client.callTool({name: 'folio_author_template',
    arguments: {design, output: 'waterfront.folio.json'}});
  assert.equal(conflict.isError, true);
  assert.deepEqual(JSON.parse(await readFile(path, 'utf8')), portable);

  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const faults = [];
  page.on('pageerror', fault => faults.push(fault.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const canvas = page.locator('#paper');
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await page.locator('#open-file').setInputFiles(path);
  await canvas.getByText('Spring Operations Review', {exact: true}).waitFor();
  const seasonFooter = canvas.getByText('PORT ACTIVITY  /  OPERATIONS SERIES', {exact: true});
  await seasonFooter.waitFor();
  await button('Layers').click();
  await button('Harbor notes').click();
  const keepLines = page.getByRole('checkbox', {name: 'Keep two lines at paragraph breaks'});
  assert.equal(await keepLines.isChecked(), true);
  await keepLines.uncheck();
  const firstWord = canvas.getByText('Alpha', {exact: true});
  await firstWord.waitFor();
  await keepLines.check();
  await firstWord.waitFor({state: 'detached'});
  const storyText = page.getByRole('textbox', {name: 'Text', exact: true});
  await storyText.fill('Review\nAlpha {{1}} Charlie Delta');
  await storyText.press('Tab');
  await canvas.getByText('Review', {exact: true}).waitFor();
  await button('Standfirst').click();
  const visibility = page.getByRole('region', {name: 'Conditional visibility'});
  await visibility.getByText('Conditional visibility', {exact: true}).click();
  await visibility.getByLabel('Show layer when').selectOption({label: 'Review · Reporting period'});
  await visibility.getByLabel('Condition').selectOption('equals');
  await visibility.getByLabel('Compare with').fill('Spring');
  await button('Apply rule').click();
  await visibility.getByText('Condition met with current data.').waitFor();
  const saved = page.waitForEvent('download');
  await button('Save project').click();
  const changedPath = join(folder, 'visual-rules.folio.json');
  await (await saved).saveAs(changedPath);
  await page.locator('#open-file').setInputFiles(changedPath);
  await canvas.getByText('Spring Operations Review', {exact: true}).waitFor();
  await button('Template data').click();
  const dialog = page.getByRole('dialog', {name: 'Template data'});
  await dialog.getByRole('textbox', {name: 'Data JSON'}).fill(JSON.stringify(data));
  await button('Apply data').click();
  await canvas.getByText('Autumn Operations Review', {exact: true}).waitFor();
  assert.equal(await canvas.getByText('NORTH BASIN AUTHORITY', {exact: true}).getAttribute('fill'), '#7d2946');
  await seasonFooter.waitFor({state: 'detached'});
  const standfirst = canvas.getByText('Comparing cargo volumes', {exact: false});
  await standfirst.waitFor({state: 'detached'});
  await button('Layers').click();
  await button('Standfirst').click();
  await visibility.getByText('Hidden by current data.').waitFor();
  await button('Remove rule').click();
  await standfirst.waitFor();
  await button('Undo').click();
  await standfirst.waitFor({state: 'detached'});
  await canvas.getByText('Granite Wharf', {exact: true}).waitFor();
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'folio-mcp-authored-waterfront.png')});
  await button('Pages').click();
  await button('2 · Activity register').click();
  const dock = canvas.getByText('Granite Wharf', {exact: true});
  await dock.first().waitFor();
  assert.equal(await dock.count(), 1, 'The group heading replaces the hidden dock column');
  assert.equal(await canvas.getByText('Subtotal', {exact: true}).count(), 2);
  await canvas.getByText('Alpha', {exact: true}).waitFor();
  await canvas.getByText('Delta', {exact: true}).waitFor();
  await canvas.getByText('Autumn', {exact: true}).waitFor();
  const pending = page.waitForEvent('download');
  await button('Export PDF').click();
  const visualPdf = await readFile(await (await pending).path());
  await button('Print proof').click();
  await page.getByRole('dialog', {name: 'Print proof'}).locator('canvas').waitFor();
  const proofDownload = page.waitForEvent('download');
  await button('Download PDF').click();
  assert.deepEqual(await readFile(await (await proofDownload).path()), visualPdf);

  await writeFile(join(folder, 'data.json'), JSON.stringify(data));
  await call('folio_render_report', {template: 'visual-rules.folio.json', data: 'data.json', output: 'waterfront.pdf'});
  assert.deepEqual(await readFile(join(folder, 'waterfront.pdf')), visualPdf);
  const extractText = (pdf, pageNumber = 1) => page.evaluate(async ({encoded, pageNumber}) => {
    const pdfjs = await import('/proof-runtime/pdf.min.mjs');
    pdfjs.GlobalWorkerOptions.workerSrc = '/proof-runtime/pdf.worker.min.mjs';
    const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(encoded), wasmUrl: '/proof-runtime/wasm/'});
    try {
      const pdf = await loader.promise;
      return (await (await pdf.getPage(pageNumber)).getTextContent()).items.map(item => item.str).join(' ');
    } finally {
      await loader.destroy();
    }
  }, {encoded: pdf.toString('base64'), pageNumber});
  const exportedText = await extractText(visualPdf);
  assert.match(exportedText, /Autumn Operations Review/);
  assert.match(exportedText, /Lowest volume:\s*Granite Wharf/);
  assert.match(exportedText, /Combined ranking:\s*No common leader/);
  assert.doesNotMatch(exportedText, /Alpha/);
  assert.doesNotMatch(exportedText, /Comparing cargo|OPERATIONS SERIES/);
  const registerText = await extractText(visualPdf, 2);
  assert.match(registerText, /Alpha\s+Harbor\s+arrivals\s+Charlie\s+Delta/);
  assert.match(registerText, /Autumn/);
  await writeFile(join(folder, 'spring.json'), JSON.stringify(created.sample));
  await call('folio_render_report', {template: 'visual-rules.folio.json', data: 'spring.json', output: 'spring.pdf'});
  const springText = await extractText(await readFile(join(folder, 'spring.pdf')));
  assert.match(springText, /Spring Operations Review/);
  assert.match(springText, /Comparing cargo/);
  assert.match(springText, /Roosevelt Wharf handled 16 more tonnes/);
  assert.match(springText, /Lowest volume:\s*East Pier/);
  assert.match(springText, /Combined ranking:\s*East Pier/);
  assert.match(springText, /OPERATIONS SERIES/);
  const standalone = {
    title: 'Harbor notes',
    stories: [{key: 'harborNotes', text: 'Notes\nAlpha Bravo Charlie Delta'}],
    pages: design.pages.map(({name, layers}) => ({name, layers: layers.filter(layer => layer.kind === 'story')}))
  };
  const unbound = await call('folio_author_template', {design: standalone, output: 'standalone.folio.json'});
  assert.deepEqual(unbound.schema.required, []);
  assert.deepEqual(unbound.sample, {});
  await writeFile(join(folder, 'empty.json'), '{}');
  await call('folio_render_report', {template: 'standalone.folio.json', data: 'empty.json', output: 'standalone.pdf'});
  const standalonePdf = await readFile(join(folder, 'standalone.pdf'));
  assert.equal((await extractText(standalonePdf)).trim(), 'Notes');
  assert.match(await extractText(standalonePdf, 2), /Alpha\s+Bravo\s+Charlie\s+Delta/);
  assert.deepEqual(faults, []);
  const snapshot = 'folio-mcp-authored-waterfront';
  await writeFile(join(output, snapshot + '.folio.json'), await readFile(changedPath));
  await writeFile(join(output, snapshot + '.pdf'), visualPdf);
  console.log('MCP authored two editable Folio pages with linked narrative, live text columns, a shared chart and table source, preflight, and matching native PDF output.');
} finally {
  await client.close();
  await browser.close();
  await rm(root, {recursive: true, force: true});
}
