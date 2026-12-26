import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {assemblyControls} from '../../scripts/reports/report-assembly.mjs';
import {authorTemplate} from '../../template-automation.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  await mkdir(output, {recursive: true});
  const page = await browser.newPage({viewport: {width: 1460, height: 1000}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const {button, set, caption, drawRectangle, download} = assemblyControls(page, output);
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached'});
  await button('New').click();
  await page.getByLabel('Report title').fill('Comparison proof');
  await button('Create report').click();
  await set('Page name', 'First edition');
  await caption('First edition', 36, 95, 450, 2, 42, 47, '#18314b');
  await button('Pages').click();
  await button('+ Add page').click();
  await set('Page name', 'Second edition');
  await caption('Second edition', 36, 95, 450, 2, 42, 47, '#18314b');
  await drawRectangle('#d3514c', 38, 160, 140, 220);
  await button('+ Add page').click();
  await set('Page name', 'Narrow page');
  await set('Page width (pt)', '500');
  await caption('Narrow edition', 36, 95, 420, 2, 42, 47, '#18314b');
  await button('1 · First edition').click();
  const reference = await download('Export PDF', 'folio-proof-comparison-reference.pdf');
  const expected = await readFile(reference);

  await button('Print proof').click();
  const proof = page.getByRole('dialog', {name: 'Print proof', exact: true});
  await proof.getByRole('button', {name: 'Compare PDF'}).click();
  const compare = page.getByRole('dialog', {name: 'Compare PDFs'});
  const view = compare.getByRole('combobox', {name: 'Comparison view'});
  const file = compare.getByLabel('Reference PDF', {exact: true});
  const currentPage = compare.getByRole('spinbutton', {name: /Folio page/});
  const referencePage = compare.getByRole('spinbutton', {name: /Reference page/});
  const status = compare.getByRole('status');
  await file.setInputFiles(reference);
  const current = compare.getByRole('img', {name: 'Folio PDF page 1'});
  const other = compare.getByRole('img', {name: 'Reference PDF page 1'});
  await other.waitFor();
  assert.equal((await current.boundingBox()).width, (await other.boundingBox()).width);
  await view.selectOption('difference');
  await status.getByText('0.00% of pixels exceed the tolerance', {exact: true}).waitFor();

  await compare.getByRole('button', {name: 'Next comparison page'}).click();
  await compare.getByText('Differences · Folio 2 / Reference 2', {exact: true}).waitFor();
  await status.getByText('0.00% of pixels exceed the tolerance', {exact: true}).waitFor();
  assert.equal(await currentPage.inputValue(), '2');
  assert.equal(await referencePage.inputValue(), '2');
  await referencePage.fill('1');
  await referencePage.press('Tab');
  await status.getByText(/^(?!0\.00)\d+\.\d+% of pixels exceed/).waitFor();
  const changed = await status.textContent();
  assert.ok(Number.parseFloat(changed) > 0);
  await compare.getByRole('combobox', {name: 'Comparison zoom'}).selectOption('150');
  assert.equal(await status.textContent(), changed);
  await compare.getByRole('slider', {name: /Tolerance/}).press('End');
  await compare.getByText('64 / 255', {exact: true}).waitFor();
  await view.selectOption('pair');

  await compare.getByRole('button', {name: 'Next comparison page'}).click();
  await status.getByText('The page sizes differ. Compare them side by side.', {exact: true}).waitFor();
  assert.equal(await referencePage.inputValue(), '2');
  assert.equal(await view.locator('option[value="difference"]').isDisabled(), true);
  const reviewMode = compare.getByRole('combobox', {name: 'Review pages by', exact: true});
  const visualScan = compare.getByRole('complementary', {name: 'Page appearance review', exact: true});
  await reviewMode.selectOption('appearance');
  await compare.getByRole('button', {name: 'Find changed pages', exact: true}).click();
  await visualScan.getByRole('status').getByText('4 results to review.', {exact: false}).waitFor();
  assert.deepEqual((await visualScan.getByRole('listitem').allTextContents()).map(text => text.trim()), [
    'Current only · Page 1', 'Appearance changed · Page 2 / 1', 'Page size changed · Page 3 / 2', 'Reference only · Page 3'
  ]);
  await visualScan.getByRole('button', {name: 'Page size changed · Page 3 / 2', exact: true}).click();
  await compare.getByRole('img', {name: 'Reference PDF page 2'}).waitFor();
  await file.setInputFiles({name: 'invalid.pdf', mimeType: 'application/pdf', buffer: Buffer.from('Not a PDF')});
  await status.getByText('The reference PDF could not be opened.', {exact: true}).waitFor();
  await compare.getByRole('img', {name: 'Reference PDF page 2'}).waitFor();
  await compare.getByRole('button', {name: 'Remove reference'}).click();
  await referencePage.waitFor({state: 'hidden'});
  await compare.getByRole('img', {name: 'Folio PDF page 3'}).waitFor();

  await compare.press('Escape');
  await compare.waitFor({state: 'hidden'});
  assert.equal(await proof.isVisible(), true);
  await proof.getByRole('img', {name: 'PDF proof, page 1, First edition'}).waitFor();
  const pending = page.waitForEvent('download');
  await proof.getByRole('button', {name: 'Download PDF', exact: true}).click();
  assert.deepEqual(await readFile(await (await pending).path()), expected);
  await proof.getByRole('button', {name: 'Close print proof', exact: true}).click();

  const visibility = value => ({input: 'edition', field: 'variant', operator: 'equals', value});
  const text = (name, parts) => ({name, kind: 'text', x: 36, y: 48, width: 500, height: 55, size: 32, parts});
  const {template} = await authorTemplate({
    title: 'Edition comparison',
    colorInputs: [{source: '#f8f7f0', key: 'paper'}],
    inputs: [{mode: 'values', key: 'edition', name: 'Edition details', fields: [
      {key: 'variant', label: 'Variant', sample: 'project'},
      {key: 'heading', label: 'Heading', sample: 'Current dispatch'}
    ]}],
    pages: [
      {name: 'Dispatch', layers: [text('Heading', [{input: 'edition', field: 'heading'}])]},
      {name: 'Project appendix', showWhen: visibility('project'), layers: [text('Project appendix', ['Project appendix'])]},
      {name: 'Method', backgroundColor: '#f8f7f0', layers: [text('Method', ['Method'])]},
      {name: 'Trial appendix', showWhen: visibility('trial'), layers: [text('Trial appendix', ['Trial appendix'])]}
    ]
  });
  await page.locator('#open-file').setInputFiles({name: 'edition-comparison.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(template))});
  await page.getByText('Project opened', {exact: true}).waitFor();
  const originalProject = await readFile(await download('Save project', 'folio-edition-before.folio.json'));
  await button('Template data').click();
  const data = page.getByRole('dialog', {name: 'Template data'});
  const trialData = {colors: {paper: null}, values: {edition: {variant: 'trial', heading: 'Revised dispatch'}}};
  const trial = JSON.stringify(trialData);
  await data.getByLabel('Data JSON').fill(trial);
  await button('Proof with data').click();
  const trialCanvas = proof.getByRole('img', {name: 'PDF proof, page 1, Dispatch'});
  await trialCanvas.waitFor();
  const trialPdf = await readFile(await download('Download PDF', 'folio-edition-trial.pdf'));
  await proof.getByRole('button', {name: 'Compare with project data', exact: true}).click();
  const trialPage = compare.getByRole('spinbutton', {name: /Trial data page/});
  const projectPage = compare.getByRole('spinbutton', {name: /Project data page/});
  await compare.getByRole('img', {name: 'Project data PDF page 1'}).waitFor();
  await view.selectOption('difference');
  await status.getByText(/^(?!0\.00)\d+\.\d+% of pixels exceed/).waitFor();
  await compare.getByRole('button', {name: 'Next comparison page'}).click();
  await status.getByText('0.00% of pixels exceed the tolerance', {exact: true}).waitFor();
  assert.equal(await trialPage.inputValue(), '2');
  assert.equal(await projectPage.inputValue(), '3');
  await compare.getByRole('button', {name: 'Next comparison page'}).click();
  await status.getByText(/no matching project page/).waitFor();
  assert.equal(await projectPage.inputValue(), '');
  assert.equal(await view.locator('option[value="difference"]').isDisabled(), true);
  await projectPage.fill('2');
  await projectPage.press('Tab');
  await compare.getByRole('img', {name: 'Project data PDF page 2'}).waitFor();
  await compare.getByRole('button', {name: 'Previous comparison page'}).click();
  await compare.getByRole('img', {name: 'Project data PDF page 3'}).waitFor();
  await compare.press('Escape');
  await compare.waitFor({state: 'hidden'});
  assert.deepEqual(await readFile(await download('Download PDF', 'folio-edition-trial.pdf')), trialPdf);
  await proof.getByRole('button', {name: 'Close print proof', exact: true}).click();
  assert.equal(await data.getByLabel('Data JSON').inputValue(), trial);
  await data.getByLabel('Check JSON files', {exact: true}).setInputFiles([
    {name: 'changed.data.json', mimeType: 'application/json', buffer: Buffer.from(trial)},
    {name: 'baseline.data.json', mimeType: 'application/json', buffer: Buffer.from(JSON.stringify({
      colors: {paper: null}, values: {edition: {variant: 'project', heading: 'Alternate published dispatch'}}
    }))},
    {name: 'palette.data.json', mimeType: 'application/json',
      buffer: Buffer.from(JSON.stringify({...trialData, colors: {paper: '#ead4df'}}))}
  ]);
  await data.getByRole('status').getByText('Checked 3 of 3 files.', {exact: true}).waitFor();
  await data.getByRole('button', {name: 'Proof changed.data.json', exact: true}).click();
  await proof.getByRole('img', {name: 'PDF proof, page 1, Dispatch'}).waitFor();
  await proof.getByText(/changed\.data\.json/).waitFor();
  assert.deepEqual(await readFile(await download('Download PDF', 'folio-edition-named.pdf')), trialPdf);
  await proof.getByRole('button', {name: 'Compare editions', exact: true}).click();
  const edition = compare.getByRole('combobox', {name: 'Reference data', exact: true});
  await edition.selectOption({label: 'baseline.data.json'});
  await compare.getByRole('img', {name: 'changed.data.json PDF page 1'}).waitFor();
  await compare.getByRole('img', {name: 'baseline.data.json PDF page 1'}).waitFor();
  await view.selectOption('text');
  const textChanges = compare.getByRole('region', {name: 'Text changes', exact: true});
  await textChanges.getByText('1 changed passage', {exact: true}).waitFor();
  assert.equal((await textChanges.locator('.text-change-before mark').textContent()).trim(), 'Alternate published');
  assert.equal((await textChanges.locator('.text-change-after mark').textContent()).trim(), 'Revised');
  await compare.getByRole('button', {name: 'Next comparison page'}).click();
  await textChanges.getByText('No text changes on these pages.', {exact: true}).waitFor();
  await compare.getByRole('button', {name: 'Previous comparison page'}).click();
  await textChanges.getByText('1 changed passage', {exact: true}).waitFor();
  await view.selectOption('difference');
  await status.getByText(/^(?!0\.00)\d+\.\d+% of pixels exceed/).waitFor();
  await compare.getByRole('button', {name: 'Next comparison page'}).click();
  const baselinePage = compare.getByRole('spinbutton', {name: /baseline.data.json page/});
  await status.getByText('0.00% of pixels exceed the tolerance', {exact: true}).waitFor();
  assert.equal(await baselinePage.inputValue(), '3');
  await compare.getByRole('button', {name: 'Next comparison page'}).click();
  await status.getByText(/no matching reference page/).waitFor();
  await baselinePage.fill('2');
  await baselinePage.press('Tab');
  await compare.getByRole('img', {name: 'baseline.data.json PDF page 2'}).waitFor();
  await edition.selectOption({label: 'Project data'});
  await compare.getByRole('button', {name: 'Previous comparison page'}).click();
  await compare.getByRole('img', {name: 'Project data PDF page 3'}).waitFor();
  await compare.getByRole('button', {name: 'Find changed pages', exact: true}).click();
  const scan = compare.getByRole('complementary', {name: 'Page text review', exact: true});
  await scan.getByRole('status').getByText('3 results to review.', {exact: true}).waitFor();
  assert.deepEqual((await scan.getByRole('listitem').allTextContents()).map(text => text.trim()), [
    'Text changed · Page 1 / 1', 'Current only · Page 3', 'Reference only · Page 2'
  ]);
  await scan.getByRole('button', {name: 'Reference only · Page 2', exact: true}).click();
  await compare.getByRole('img', {name: 'Project data PDF page 2'}).waitFor();
  assert.equal(await compare.getByRole('img', {name: /^changed.data.json PDF page/}).count(), 0);
  await scan.getByRole('button', {name: 'Current only · Page 3', exact: true}).click();
  await compare.getByRole('img', {name: 'changed.data.json PDF page 3'}).waitFor();
  assert.equal(await compare.getByRole('img', {name: /^Project data PDF page/}).count(), 0);
  await scan.getByRole('button', {name: 'Text changed · Page 1 / 1', exact: true}).click();
  await textChanges.getByText('1 changed passage', {exact: true}).waitFor();

  await edition.selectOption({label: 'palette.data.json'});
  await textChanges.getByText('No text changes on these pages.', {exact: true}).waitFor();
  await compare.getByRole('button', {name: 'Find changed pages', exact: true}).click();
  await scan.getByRole('status').getByText('No page text changes found.', {exact: true}).waitFor();
  await reviewMode.selectOption('appearance');
  await visualScan.getByRole('status').getByText('1 result to review.', {exact: false}).waitFor();
  await visualScan.getByRole('button', {name: 'Appearance changed · Page 2 / 2', exact: true}).click();
  await compare.getByText('Differences · changed.data.json 2 / palette.data.json 2', {exact: true}).waitFor();
  await status.getByText(/^(?!0\.00)\d+\.\d+% of pixels exceed/).waitFor();
  await page.screenshot({path: output + '/folio-edition-appearance-review.png'});
  await compare.press('Escape');
  await compare.waitFor({state: 'hidden'});
  await proof.getByRole('button', {name: 'Close print proof', exact: true}).click();
  assert.equal(await data.getByLabel('Data JSON').inputValue(), trial);
  assert.equal(await data.getByRole('list', {name: 'Trial file results'}).getByRole('listitem').count(), 3);
  await button('Close template data').click();
  assert.deepEqual(await readFile(await download('Save project', 'folio-edition-after.folio.json')), originalProject);
  assert.deepEqual(errors, []);
  console.log('Reference comparison verified with local PDFs, trial versus project data, authored page pairing, manual trial-only pairing, unchanged draft and project, and native proof downloads.');
} finally { await browser.close(); }
