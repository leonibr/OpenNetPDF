import assert from 'node:assert/strict';
import {execFile} from 'node:child_process';
import {copyFile, mkdir, mkdtemp, readFile, rm, writeFile} from 'node:fs/promises';
import {tmpdir} from 'node:os';
import {join} from 'node:path';
import {fileURLToPath} from 'node:url';
import {promisify} from 'node:util';
import {Client} from '@modelcontextprotocol/client';
import {StdioClientTransport} from '@modelcontextprotocol/client/stdio';

const [grid, leaf, output] = process.argv.slice(2);
if (!grid || !leaf || !output) {
  console.error('Usage: node prepare-sample-templates.mjs <grid.folio.json> <leaf.folio.json> <output-directory>');
  process.exit(1);
}

const reports = [
  {
    source: grid, stem: 'the-grid-at-dusk', heading: 'The Grid',
    photos: {'Full-page wind photograph': 'coverPhoto', 'Solar farm': 'leasePhoto'},
    alternateCover: 'solar', dataset: 'dispatch', requiredField: 'scheduleMw',
    more(rows) {
      rows.push({...rows.at(-1), time: '22:00'}, {...rows.at(-1), time: '22:30'});
    },
    inputs: {
      'Dispatch readings': {key: 'dispatch', columns: {Time: 'time', Solar: 'solarMw', 'Calm output': 'calmMw',
        Schedule: 'scheduleMw', 'Windy output': 'windyMw'}}
    },
    revise(data) {
      data.datasets.dispatch.find(row => row.time === '18:00').scheduleMw = 150;
      data.datasets.dispatch.find(row => row.time === '18:30').calmMw = 102;
    },
    evidence: [[0, /93 MWh short/], [1, /delivery schedule climbs 38 MW/], [1, /44 MW short/],
      [1, /lost 2\.60 GWh/], [1, /1\.0% of that total/], [2, /81 of the 93 MWh/]]
  },
  {
    source: leaf, stem: 'how-a-leaf-learns-summer', heading: 'How a leaf',
    photos: {'Leaf photograph': 'coverPhoto', 'Greenhouse interior': 'analysisPhoto'},
    alternateCover: 'greenhouse', dataset: 'canopy', requiredField: 'openC',
    more(rows) {
      rows.push({...rows.at(-1), date: '2026-08-17'}, {...rows.at(-1), date: '2026-08-20'});
    },
    inputs: {
      'Canopy readings': {key: 'canopy', columns: {Date: 'date', 'Open bay': 'openC', '30% shade': 'shade30C', '50% shade': 'shade50C'}},
      'Greenhouse trial results': {key: 'harvest', columns: {Bay: 'bay', 'Water L/day': 'litersPerDay', 'Harvest kg': 'harvestKg'}},
      'Specimen measurements': {key: 'specimens', columns: {Bay: 'bay', 'Length cm': 'lengthCm', 'Scorches per 100': 'scorchesPer100'}}
    },
    revise(data) {
      data.datasets.canopy.find(row => row.date === '2026-07-30').shade30C = 30.8;
      data.datasets.harvest.find(row => row.bay === '30% shade').harvestKg = 54;
      const heavierShade = data.datasets.harvest.find(row => row.bay === '50% shade');
      heavierShade.harvestKg = 55;
      heavierShade.litersPerDay = 100;
      data.datasets.specimens.find(row => row.bay === '30% shade').scorchesPer100 = 8;
      data.datasets.specimens.find(row => row.bay === '50% shade').lengthCm = 11;
    },
    evidence: [[1, /under heavier shade/], [1, /11\.0 cm/], [1, /yielded 1 kg more/], [2, /30\.8\s*°\s*C/],
      [2, /Retest the treatments/], [2, /No bay alone led on both crop weight and water efficiency/],
      [2, /Wait to buy cloth until a treatment leads on both measures in repeat trials/]]
  }
];

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const scratch = await mkdtemp(join(tmpdir(), 'folio-sample-handoff-'));
const client = new Client({name: 'folio-sample-handoff', version: '1.0.0'});
const run = promisify(execFile);
try {
  await client.connect(new StdioClientTransport({
    command: process.execPath, args: [fileURLToPath(new URL('../../folio-mcp.mjs', import.meta.url))],
    env: {...process.env, FOLIO_WORKSPACE: scratch}
  }));
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const dialog = page.getByRole('dialog', {name: 'Template data'});
  const proof = page.locator('#print-proof');
  await page.goto(process.env.STUDIO_URL || 'http://127.0.0.1:5187');
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await mkdir(output, {recursive: true});

  async function download(action, path) {
    const pending = page.waitForEvent('download');
    pending.catch(() => {});
    await button(action).click();
    const file = await pending;
    if (path) await file.saveAs(path);
    return readFile(path ?? await file.path());
  }

  async function call(name, args) {
    const reply = await client.callTool({name, arguments: args});
    assert.ok(!reply.isError, JSON.stringify(reply.content));
    return reply.structuredContent;
  }

  for (const report of reports) {
    const {stem} = report;
    const path = suffix => join(output, stem + suffix);
    const projectFile = stem + '.folio.json';
    const trialFile = stem + '.trial.data.json';
    await page.locator('#open-file').setInputFiles(report.source);
    await page.getByText('Project opened', {exact: true}).waitFor();
    await page.locator('#paper text').filter({hasText: report.heading}).first().waitFor();
    const original = await download('Export PDF');
    await button('Template data').click();
    for (const [table, definition] of Object.entries(report.inputs)) {
      const section = dialog.locator('.template-input').filter({has: page.getByRole('heading', {name: table, exact: true})});
      if (!await section.count()) {
        await dialog.getByRole('combobox', {name: 'Source table'}).selectOption({label: table});
        await button('Add input').click();
      }
      await section.getByLabel('Input key', {exact: true}).fill(definition.key);
      for (const [label, key] of Object.entries(definition.columns))
        await section.getByLabel(label, {exact: true}).fill(key);
    }
    const imageInputs = dialog.getByText('Image inputs', {exact: true});
    if (!await imageInputs.evaluate(summary => summary.parentElement.open)) await imageInputs.click();
    for (const [label, key] of Object.entries(report.photos))
      await dialog.getByRole('textbox', {name: 'Image key for ' + label, exact: true}).fill(key);
    const schema = JSON.parse(await download('Download data schema', path('.schema.json')));
    await button('Use sample data').click();
    const sample = JSON.parse(await download('Download data JSON', path('.sample.data.json')));
    assert.deepEqual(Object.keys(sample.images).sort(), Object.values(report.photos).sort());
    assert.ok(Object.values(sample.images).every(value => value === null));
    await button('Save inputs').click();
    await dialog.waitFor({state: 'hidden'});
    const portable = await download('Save project', join(scratch, projectFile));
    await copyFile(join(scratch, projectFile), path('.folio.json'));
    assert.deepEqual(await download('Export PDF'), original);
    assert.deepEqual(await call('folio_template_schema', {template: projectFile}), {schema, sample});

    await button('Template data').click();
    const replacement = structuredClone(sample);
    report.revise(replacement);
    await dialog.getByLabel('Data JSON', {exact: true}).fill(JSON.stringify(replacement, null, 2));
    await download('Download data JSON', join(scratch, trialFile));
    await copyFile(join(scratch, trialFile), path('.trial.data.json'));
    await dialog.getByLabel('Open JSON file', {exact: true}).setInputFiles(path('.trial.data.json'));
    await dialog.getByRole('status').filter({hasText: 'Data file loaded.'}).waitFor();
    await button('Proof with data').click();
    await proof.waitFor({state: 'visible'});
    const revised = await download('Download PDF', path('.trial.pdf'));
    assert.notDeepEqual(revised, original);
    await proof.press('Escape');
    await proof.waitFor({state: 'hidden'});
    await button('Close template data').click();
    assert.deepEqual(await download('Save project'), portable);

    const observed = await page.evaluate(async bytes => {
      const runtime = '/proof-runtime/';
      const pdfjs = await import(runtime + 'pdf.min.mjs');
      pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
      const loading = pdfjs.getDocument({data: Uint8Array.fromBase64(bytes), wasmUrl: runtime + 'wasm/'});
      try {
        const document = await loading.promise;
        const content = await Promise.all(Array.from({length: document.numPages}, async (_, index) =>
          (await (await document.getPage(index + 1)).getTextContent()).items.map(item => item.str).join(' ')));
        return content.map(text => text.replace(/\s+/g, ' '));
      } finally { await loading.destroy(); }
    }, revised.toString('base64'));
    assert.equal(observed.length, 3);
    for (const [index, expected] of report.evidence) assert.match(observed[index], expected);
    const preflight = await call('folio_preflight_report', {template: projectFile, data: trialFile});
    assert.equal(preflight.ready, true, JSON.stringify(preflight.issues));
    assert.equal(preflight.pageCount, 3);
    async function parity(data, expected, tag) {
      const mcpPdf = stem + '.' + tag + '.mcp.pdf';
      await call('folio_render_report', {template: projectFile, data, output: mcpPdf});
      const result = await readFile(join(scratch, mcpPdf));
      const cliPdf = join(scratch, stem + '.' + tag + '.cli.pdf');
      await run(process.execPath, [fileURLToPath(new URL('../../render-template.mjs', import.meta.url)),
        join(scratch, projectFile), join(scratch, data), cliPdf]);
      assert.deepEqual(await readFile(cliPdf), result);
      if (expected) assert.deepEqual(result, expected);
      return result;
    }
    await parity(trialFile, revised, 'trial');

    async function checkInput(data, suffix) {
      const name = stem + '.' + suffix + '.data.json';
      await writeFile(join(scratch, name), JSON.stringify(data, null, 2) + '\n');
      const result = await call('folio_preflight_report', {template: projectFile, data: name});
      return {name, result};
    }

    const shorter = structuredClone(replacement);
    shorter.datasets[report.dataset].pop();
    const longer = structuredClone(replacement);
    report.more(longer.datasets[report.dataset]);
    const incomplete = structuredClone(replacement);
    delete incomplete.datasets[report.dataset][0][report.requiredField];

    const short = await checkInput(shorter, 'short');
    const long = await checkInput(longer, 'long');
    const missing = await checkInput(incomplete, 'missing');
    for (const {name, result} of [short, long]) {
      assert.equal(result.ready, true, name + ': ' + JSON.stringify(result.issues));
      assert.equal(result.pageCount, 3);
      await copyFile(join(scratch, name), join(output, name));
    }
    assert.equal(missing.result.ready, false);
    assert.ok(missing.result.issues.some(issue => issue.detail.includes(report.requiredField)), JSON.stringify(missing.result));

    const photoTrial = structuredClone(replacement);
    photoTrial.images.coverPhoto = {asset: report.alternateCover};
    const photo = await checkInput(photoTrial, 'photo-trial');
    assert.equal(photo.result.ready, true, JSON.stringify(photo.result.issues));
    await button('Template data').click();
    await dialog.getByLabel('Open JSON file', {exact: true}).setInputFiles(join(scratch, photo.name));
    await dialog.getByRole('status').filter({hasText: 'Data file loaded.'}).waitFor();
    await button('Proof with data').click();
    await proof.waitFor({state: 'visible'});
    const photoProof = await download('Download PDF', path('.photo-trial.pdf'));
    assert.notDeepEqual(photoProof, revised);
    await proof.press('Escape');
    await proof.waitFor({state: 'hidden'});
    await button('Close template data').click();
    assert.deepEqual(await download('Save project'), portable);
    await parity(photo.name, photoProof, 'photo-trial');
    await copyFile(join(scratch, photo.name), join(output, photo.name));
    await writeFile(path('.verification.json'), JSON.stringify({
      trial: preflight, short: short.result, long: long.result,
      missing: missing.result, photoTrial: photo.result, pdfParity: ['trial', 'photo-trial']
    }, null, 2) + '\n');
    console.log(`${stem} verified with three pages and short and long data checks, missing-field validation, and identical Print Proof, CLI, and MCP files for the numeric and photo trials.`);
  }
  assert.deepEqual(errors, []);
} finally {
  await client.close();
  await browser.close();
  await rm(scratch, {recursive: true, force: true});
}
