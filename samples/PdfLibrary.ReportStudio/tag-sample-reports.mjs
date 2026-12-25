import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {assemblyControls} from './report-assembly.mjs';

const [grid, leaf, output] = process.argv.slice(2);
if (!grid || !leaf || !output) {
  console.error('Usage: node tag-sample-reports.mjs <grid.folio.json> <leaf.folio.json> <output-directory>');
  process.exit(1);
}

const plans = [
  {path: grid, stem: 'the-grid-at-dusk', pages: [
    [
      ['H1', /^The Grid\nat Dusk$/], ['P', 'Lumen Coast Energy'], ['P', /^Operating review/],
      ['P', /^The quarter beat/], ['Figure', 'Cover shortfall', 'Orange marks show when the calm-evening fleet fell below schedule. Each mark represents one megawatt-hour.'],
      ['P', 'Fictional company and data'], ['Caption', /^Photo:/]
    ], [
      ['H1', /^On calm evenings/], ['P', /^(At 15:00 the schedule|Between 15:00 and 18:00)/], ['P', /^missing from an average/i],
      ['Caption', 'the total of the orange bars'],
      ['Figure', 'Evening dispatch', 'Stacks compare solar and wind delivery with scheduled power across the evening. Orange marks show shortfalls. The table below the stacks lists scheduled, calm, shortfall, and windy power by time.'],
      ['Caption', /^Average power in each half hour/], ['H2', 'Windy evenings covered themselves'], ['P', /^On the other 64 evenings/],
      ['H2', 'The quarterly total hid the gap'], ['P', /^Output reached/]
    ], [
      ['H1', 'Trial 30 MW.'], ['P', /^Not 20, not 40/], ['P', /^Approve/], ['H2', 'What each reserve would cover'],
      ['Figure', 'Battery lease scenarios', 'Three candidate reserve sizes are compared across the calm evening. The stacks distinguish the shortfall covered by each reserve from the shortfall that remains.'],
      ['P', /^Fictional data/], ['P', /^Results are due/], ['Caption', /^Photo:/]
    ]]
  },
  {path: leaf, stem: 'how-a-leaf-learns-summer', pages: [
    [
      ['H1', /^How a leaf\nlearns\nsummer$/], ['P', /^Three bays/], ['P', /^Field notebook/], ['P', /^6 July/],
      ['Figure', 'Leaf cover artwork', 'A photograph clipped to a leaf silhouette with an illustrated midrib and veins.'], ['Caption', /^Photo:/]
    ], [
      ['H1', /^The largest leaves grew/], ['P', /^The average leaf/],
      ['Figure', 'Open bay specimen', 'Life-size drawing of the open-bay specimen. The results matrix lists its measurements.'],
      ['Figure', '30% shade specimen', 'Life-size drawing of the light-shade specimen. The results matrix lists its measurements.'],
      ['Figure', '50% shade specimen', 'Life-size drawing of the heavier-shade specimen. The results matrix lists its measurements.'],
      ['Table', 'Specimen results matrix'],
      ['P', /^The (30% bay yielded|50% bay ran)/]
    ], [
      ['H1', /^The hottest day/], ['P', /^On 30 July/], ['H2', /^Midday canopy temperature,/],
      ['Figure', 'Midday canopy temperature', 'A calendar line chart compares midday temperatures in the open bay and under the two shade cloths. The shaded interval calls out readings from the hot spell.'],
      ['Figure', 'Greenhouse interior', 'An arched photograph looking down a planted greenhouse aisle.'], ['Caption', /^Photo:/],
      ['H2', 'Back the 30% cloth'], ['P', /^It gave the most crop/], ['H2', 'One summer is not proof'],
      ['P', /^Each treatment had one bay/], ['P', /^Fictional trial\./]
    ]]
  }
];

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  await mkdir(output, {recursive: true});
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  await page.goto(process.env.STUDIO_URL || 'http://127.0.0.1:5187');
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  const {button, download} = assemblyControls(page, output);
  const dialog = page.getByRole('dialog', {name: 'Reading order'});
  for (const plan of plans) {
    const original = JSON.parse(await readFile(plan.path, 'utf8'));
    await page.locator('#open-file').setInputFiles(plan.path);
    await page.getByText('Project opened', {exact: true}).waitFor();
    const baseline = await download('Export PDF', plan.stem + '.baseline.pdf');
    for (const [index, entries] of plan.pages.entries()) {
      const sheet = original.pages[index];
      await button('Pages').click();
      await button((index + 1) + ' · ' + sheet.name).click();
      await button('Reading order').click();
      const assigned = new Set();
      async function add(item, role, alt) {
        assigned.add(item.id);
        await dialog.getByLabel('Available layer').selectOption(item.id);
        await button('Add layer').click();
        const row = dialog.locator('li[data-layer-id=' + JSON.stringify(item.id) + ']');
        await row.getByRole('combobox').selectOption(role);
        if (alt) await row.getByRole('textbox').fill(alt);
      }
      for (const [role, match, alt] of entries) {
        const candidates = sheet.items.filter(item => !item.hidden && !assigned.has(item.id)
          && (match instanceof RegExp ? match.test(item.name) : item.name === match));
        assert.equal(candidates.length, 1, sheet.name + ' · ' + match);
        await add(candidates[0], role, alt);
      }
      for (const item of sheet.items) {
        if (!item.hidden && !assigned.has(item.id) && (item.commands.length || item.children?.length || item.graphicId))
          await add(item, 'Artifact');
      }
      await button('Apply reading order').click();
      try { await dialog.waitFor({state: 'hidden', timeout: 3000}); }
      catch (error) {
        const status = await dialog.getByRole('status').textContent();
        const invalid = await dialog.locator(':invalid').evaluateAll(elements => elements.map(element => element.validationMessage));
        throw Error(sheet.name + ': ' + (status || invalid.filter(Boolean).join(', ') || 'Reading order did not save.'), {cause: error});
      }
    }
    const project = await download('Save project', plan.stem + '.folio.json');
    const tagged = await download('Export PDF', plan.stem + '.pdf');
    const observed = await page.evaluate(async files => {
      const runtime = '/proof-runtime/';
      const pdfjs = await import(runtime + 'pdf.min.mjs');
      pdfjs.GlobalWorkerOptions.workerSrc = runtime + 'pdf.worker.min.mjs';
      async function inspect(bytes) {
        const loader = pdfjs.getDocument({data: Uint8Array.fromBase64(bytes), wasmUrl: runtime + 'wasm/'});
        try {
          const report = await loader.promise;
          const result = [];
          for (let index = 1; index <= report.numPages; index++) {
            const sheet = await report.getPage(index);
            const viewport = sheet.getViewport({scale: 1});
            const canvas = window.document.createElement('canvas');
            canvas.width = viewport.width;
            canvas.height = viewport.height;
            await sheet.render({canvas, viewport}).promise;
            const pixels = canvas.getContext('2d').getImageData(0, 0, canvas.width, canvas.height).data;
            const digest = await crypto.subtle.digest('SHA-256', pixels);
            const tree = await sheet.getStructTree();
            const section = tree?.children.find(node => node.role === 'Document')?.children.find(node => node.role === 'Sect');
            const table = section?.children.find(node => node.role === 'Table');
            const content = table && (await sheet.getTextContent({includeMarkedContent: true})).items;
            const rows = table?.children.map(row => row.children.map(cell => {
              const ids = new Set(cell.children.filter(child => child.type === 'content').map(child => child.id));
              const text = [];
              let inside = false;
              for (const item of content) {
                if (ids.has(item.id)) inside = true;
                else if (item.type === 'endMarkedContent') inside = false;
                else if (inside && item.str) text.push(item.str);
              }
              return {role: cell.role, text: text.join(' ')};
            }));
            result.push({pixels: Uint8Array.from(new Uint8Array(digest)).toBase64(),
              tags: section?.children.map(({role, alt}) => ({role, alt})) ?? [], rows});
          }
          return result;
        } finally { await loader.destroy(); }
      }
      return Promise.all(files.map(inspect));
    }, await Promise.all([baseline, tagged].map(file => readFile(file, 'base64'))));
    assert.equal(observed[1].length, plan.pages.length);
    assert.deepEqual(observed[0].map(item => item.pixels), observed[1].map(item => item.pixels));
    assert.deepEqual(observed[1].map(item => item.tags), plan.pages.map(entries => entries.map(([role, , alt]) => ({role, alt}))));
    if (plan.stem === 'how-a-leaf-learns-summer') {
      const rows = observed[1][1].rows;
      assert.equal(rows.length, 6);
      assert.deepEqual(rows[0].slice(1), ['Open bay', '30% shade', '50% shade'].map(text => ({role: 'TH', text})));
      assert.deepEqual(rows[1].map(cell => cell.role), ['TH', 'TD', 'TD', 'TD']);
      assert.match(rows[1][2].text, /27\.9/);
    }
    await page.locator('#open-file').setInputFiles(project);
    await page.getByText('Project opened', {exact: true}).waitFor();
    const taggedBytes = await readFile(tagged);
    assert.deepEqual(await readFile(await download('Export PDF', plan.stem + '.pdf')), taggedBytes);
    console.log(`${plan.stem}: authored the reading order for all ${plan.pages.length} pages and matched the original page pixels.`);
  }
} finally { await browser.close(); }
