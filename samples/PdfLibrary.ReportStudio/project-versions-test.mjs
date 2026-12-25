import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(20000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const dialog = page.getByRole('dialog', {name: 'Project versions'});
  const list = dialog.getByRole('listbox', {name: 'Saved versions on this device'});
  const previewPage = dialog.getByRole('combobox', {name: 'Comparison page'});
  const saved = page.locator('#versions-saved'), current = page.locator('#versions-current');
  const canvas = page.locator('#paper');
  const paint = (root, hex) => root.locator('[fill="' + hex + '"]').first();
  const cover = button('1 · Cover');
  const warm = '#ff7a45', cool = '#54ddc5';

  async function openHistory() {
    await button('Versions').click();
    await dialog.waitFor();
  }

  async function closeHistory() {
    await button('Close project versions').click();
    await dialog.waitFor({state: 'hidden'});
  }

  async function save(name) {
    await dialog.getByRole('textbox', {name: 'Version name'}).fill(name);
    await button('Save version').click();
    await dialog.getByRole('status').filter({hasText: 'Saved “' + name + '”'}).waitFor();
  }

  async function selectVersion(name) {
    const option = list.getByRole('option', {name, exact: true});
    await list.selectOption(await option.getAttribute('value'));
    await dialog.getByRole('heading', {name, exact: true}).waitFor();
  }

  async function download(action) {
    const pending = page.waitForEvent('download');
    await button(action).click();
    const file = await pending;
    return readFile(await file.path());
  }

  // Populate the previous database schema before the application upgrades it.
  await page.route(url + '/draft-migration', route => route.fulfill({contentType: 'text/html', body: '<title>Migration fixture</title>'}));
  await page.goto(url + '/draft-migration');
  await page.evaluate(async () => {
    const response = await fetch('/api/templates/the-grid-at-dusk');
    const scene = await response.json();
    await new Promise((resolve, reject) => {
      const request = indexedDB.open('folio-report-studio', 1);
      request.onupgradeneeded = () => {
        const db = request.result;
        db.createObjectStore('documents', {keyPath: 'id'});
        db.createObjectStore('library', {keyPath: 'id'});
        db.createObjectStore('session');
      };
      request.onsuccess = () => {
        const db = request.result;
        const transaction = db.transaction(['documents', 'library', 'session'], 'readwrite');
        const id = 'the-grid-at-dusk', updated = Date.now();
        transaction.objectStore('documents').put({id, scene, pageIndex: 0, updated});
        transaction.objectStore('library').put({id, title: scene.title, updated});
        transaction.objectStore('session').put(id, 'active');
        transaction.oncomplete = () => { db.close(); resolve(); };
        transaction.onerror = () => reject(transaction.error);
      };
      request.onerror = () => reject(request.error);
    });
  });
  await page.goto(url);
  await canvas.getByText('The Grid', {exact: true}).waitFor();
  // Switching back to the recovered draft aborts the outstanding template load.
  const slowTemplate = url + '/api/templates/how-a-leaf-learns-summer';
  const entered = Promise.withResolvers(), release = Promise.withResolvers();
  const intercept = async route => {
    entered.resolve();
    await release.promise;
    await route.continue().catch(() => {});
  };
  await page.route(slowTemplate, intercept);
  const failed = page.waitForEvent('requestfailed', {predicate: request => request.url() === slowTemplate});
  const template = page.locator('#template');
  await template.selectOption('how-a-leaf-learns-summer');
  await entered.promise;
  await template.selectOption('the-grid-at-dusk');
  await page.locator('#feedback').getByText('The Grid at Dusk', {exact: true}).waitFor();
  release.resolve();
  const canceled = await failed;
  assert.match(canceled.failure().errorText, /abort/i);
  await page.unroute(slowTemplate, intercept);
  await canvas.getByText('The Grid', {exact: true}).waitFor();

  const original = await download('Export PDF');
  await openHistory();
  await saved.getByText('Save a version to compare it here.').waitFor();
  await save('Approved orange cover');
  await paint(saved, warm).waitFor();
  const portable = JSON.parse((await download('Download version')).toString());
  assert.equal(portable.pages.length, 3);
  assert.equal(portable.title, 'The Grid at Dusk');
  const coverId = portable.pages[0].id;
  const lastPage = portable.pages[2];
  await closeHistory();

  await button('Report colors').click();
  await button(warm).click();
  const target = page.getByRole('textbox', {name: 'Replacement color', exact: true});
  await target.fill(cool);
  await target.press('Tab');
  await button('Apply colors').click();
  await paint(canvas, cool).waitFor();
  await openHistory();
  await paint(saved, warm).waitFor();
  await paint(current, cool).waitFor();
  const beforeZoom = (await current.locator('svg').boundingBox()).width;
  await dialog.getByRole('combobox', {name: 'Comparison zoom'}).selectOption('2');
  assert.ok((await current.locator('svg').boundingBox()).width > beforeZoom * 1.5);
  await current.evaluate(node => { node.scrollTop = 140; node.scrollLeft = 70; });
  await page.waitForFunction(() => document.getElementById('versions-saved').scrollTop > 100);
  await dialog.getByRole('combobox', {name: 'Comparison zoom'}).selectOption('1');
  await mkdir(output, {recursive: true});
  await page.screenshot({path: join(output, 'the-grid-at-dusk-project-versions.png')});
  await closeHistory();

  await button('3 · ' + lastPage.name).click();
  await button('Delete page').click();
  await button('+ Add page').click();
  const pageName = page.getByRole('textbox', {name: 'Page name'});
  await pageName.fill('New appendix');
  await pageName.press('Tab');
  await openHistory();
  await saved.getByText('This page was added after this version.').waitFor();
  await previewPage.selectOption(lastPage.id);
  await current.getByText('This page was removed from the current draft.').waitFor();
  assert.equal(await saved.locator('svg').count(), 1);
  await previewPage.selectOption(coverId);
  await paint(current, cool).waitFor();
  await save('Teal with appendix');
  await selectVersion('Approved orange cover');

  await button('Restore version').click();
  await page.keyboard.press('Escape');
  await button('Restore version').click();
  await button('Restore').click();
  await dialog.waitFor({state: 'hidden'});
  await cover.click();
  await paint(canvas, warm).waitFor();
  const restored = await download('Export PDF');
  assert.deepEqual(restored, original);
  await button('Undo').click();
  await cover.click();
  await paint(canvas, cool).waitFor();
  await button('Redo').click();
  await cover.click();
  await paint(canvas, warm).waitFor();

  await page.reload();
  await canvas.getByText('The Grid', {exact: true}).waitFor();
  await openHistory();
  await selectVersion('Before restoring Approved orange cover');
  await paint(saved, cool).waitFor();
  await paint(current, warm).waitFor();
  await button('Delete version').click();
  await button('Delete').click();
  await dialog.getByRole('status').filter({hasText: 'Version deleted.'}).waitFor();
  assert.equal(await list.getByRole('option').count(), 2);
  await closeHistory();

  await page.getByRole('combobox', {name: 'Report template'}).selectOption('how-a-leaf-learns-summer');
  await page.getByRole('status').filter({hasText: 'How a Leaf Learns Summer'}).waitFor();
  const originalLeaf = await download('Export PDF');
  await openHistory();
  await saved.getByText('Save a version to compare it here.').waitFor();
  assert.equal(await list.getByRole('option').count(), 0);
  await save('Original canopy readings');
  const leaf = JSON.parse((await download('Download version')).toString());
  await closeHistory();
  await button('3 · ' + leaf.pages[2].name).click();
  await button('Layers').click();
  await button('Canopy temperature').click();
  const reading = page.getByRole('spinbutton', {name: '30 Jul Open bay'});
  await reading.fill('36.1');
  await reading.press('Tab');
  await canvas.getByText('36.1', {exact: true}).waitFor();
  await openHistory();
  await current.getByText('36.1', {exact: true}).waitFor();
  await saved.locator('svg').waitFor();
  assert.equal(await saved.getByText('36.1', {exact: true}).count(), 0);
  await page.screenshot({path: join(output, 'how-a-leaf-learns-summer-project-versions.png')});
  await button('Restore version').click();
  await button('Restore').click();
  await dialog.waitFor({state: 'hidden'});
  assert.equal(await canvas.getByText('36.1', {exact: true}).count(), 0);
  assert.deepEqual(await download('Export PDF'), originalLeaf);
  const autosave = await page.evaluate(async () => {
    const {activeDraft, loadDraft, saveDraft} = await import('/drafts.js');
    const id = 'snapshot-' + crypto.randomUUID();
    const scene = {title: 'Save snapshot', pages: [{name: 'Initial page'}]};
    const firstSave = saveDraft({id, scene, pageIndex: 0, updated: 1});
    scene.pages[0].name = 'Changed after saving';
    await firstSave;
    const initial = await loadDraft(id);
    const secondSave = saveDraft({id, scene, pageIndex: 0, updated: 2});
    scene.pages[0].name = 'Latest edit';
    const lastSave = saveDraft({id, scene, pageIndex: 0, updated: 3});
    scene.pages[0].name = 'Not submitted';
    await Promise.all([secondSave, lastSave]);
    const latest = await activeDraft();
    return {initial: initial.scene.pages[0].name, latest: latest.scene.pages[0].name, version: latest.updated};
  });
  assert.deepEqual(autosave, {initial: 'Initial page', latest: 'Latest edit', version: 3});
  assert.deepEqual(errors, []);
  console.log('Project versions verified: draft migration, comparison, zoom synchronization, page identity, restore/undo/redo, exact native PDF, recovery after reload, download, deletion, and project isolation.');
} finally {
  await browser.close();
}
