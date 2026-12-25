import assert from 'node:assert/strict';
import {createHash, randomUUID} from 'node:crypto';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const digest = bytes => createHash('sha256').update(bytes).digest('hex');

try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}, deviceScaleFactor: 1});
  page.setDefaultTimeout(90000);
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const dialog = page.getByRole('dialog', {name: 'Print proof'});
  const proofBox = page.getByRole('combobox', {name: 'Proof page box'});
  const proofZoom = page.getByRole('combobox', {name: 'Proof zoom'});
  const details = page.locator('#proof-details');
  const canvasSelector = (number, box) => '#proof-viewport[data-page="' + number + '"][data-box="' + box + '"] canvas';

  async function rendered(number, box = 'Trim') {
    const canvas = page.locator(canvasSelector(number, box));
    await canvas.waitFor({timeout: 90000}).catch(async error => {
      throw Error((await page.locator('#proof-message').textContent()) + '\n' + error.message);
    });
    return canvas;
  }

  async function openProof() {
    const response = page.waitForResponse(reply => reply.url().endsWith('/api/export?proof=true'), {timeout: 90000});
    await button('Print proof').click();
    const reply = await response;
    if (!reply.ok()) assert.fail(await reply.text());
    return reply;
  }

  await page.goto(url);
  await page.locator('#paper').getByText('The Grid', {exact: true}).waitFor();
  let existingPdf;
  for (const key of ['the-grid-at-dusk', 'how-a-leaf-learns-summer']) {
    await page.locator('#template').selectOption(key);
    await page.getByRole('status').filter({hasText: key === 'the-grid-at-dusk' ? /^The Grid at Dusk$/i : /^How a leaf learns summer$/i}).waitFor();
    await button('2 · Page 2').click();
    const response = await openProof();
    assert.match(response.headers()['content-type'], /^application\/pdf/);
    assert.deepEqual(JSON.parse(response.headers()['x-folio-print-boxes'])[0][0], [0, 0, 612, 792]);
    await rendered(2);
    assert.equal(await page.locator('#proof-position').textContent(), '2 / 3');
    async function inspectPage(number) {
      const canvas = await rendered(number);
      const pixels = await canvas.evaluate(node => {
        const context = node.getContext('2d');
        const {data} = context.getImageData(0, 0, node.width, node.height);
        let dark = 0;
        const sample = [];
        for (let y = 3; y < node.height; y += 17) for (let x = 3; x < node.width; x += 13) {
          const offset = (y * node.width + x) * 4;
          const tone = Math.min(data[offset], data[offset + 1], data[offset + 2]);
          if (tone < 180) dark++;
          sample.push(tone);
        }
        return {dark, sample};
      });
      assert.ok(pixels.dark > 20, `Page ${number} of ${key} must contain visible artwork`);
      return digest(Buffer.from(pixels.sample));
    }

    const second = await inspectPage(2);
    await button('Next proof page').click();
    const third = await inspectPage(3);
    await dialog.getByRole('navigation', {name: 'Proof pages'}).getByRole('button').first().click();
    const first = await inspectPage(1);
    assert.equal(new Set([first, second, third]).size, 3);
    const download = page.waitForEvent('download');
    await button('Download PDF').click();
    const saved = await readFile(await (await download).path());
    assert.equal(digest(saved), digest(await response.body()));
    if (!existingPdf) existingPdf = saved;
    await mkdir(output, {recursive: true});
    await page.screenshot({path: join(output, key + '-print-proof.png')});
    await page.keyboard.press('Escape');
    await dialog.waitFor({state: 'hidden'});
    assert.match(await page.locator('#page-meta').textContent(), /2 of 3/);
    console.log(key + ' proof rendered all three pages and downloaded an exact copy.');
  }

  const currentProject = await page.locator('#template').inputValue();
  async function saveProject() {
    const saved = page.waitForEvent('download');
    await button('Save project').click();
    return readFile(await (await saved).path());
  }
  const projectBeforeReference = await saveProject();
  const requests = [];
  const observe = request => { if (request.method() === 'POST') requests.push(request.url()); };
  page.on('request', observe);
  const viewer = page.getByRole('dialog', {name: 'PDF viewer', exact: true});
  await page.locator('#open-file').setInputFiles({name: 'Grid review copy.pdf', mimeType: 'application/pdf', buffer: existingPdf});
  await viewer.waitFor();
  await rendered(1, 'PDF page');
  assert.equal(await viewer.getByRole('button', {name: 'Review notes'}).count(), 0);
  assert.equal(await viewer.getByRole('button', {name: 'Photo resolution'}).count(), 0);
  assert.equal(await viewer.getByRole('button', {name: 'Print guides', exact: true}).count(), 0);
  await button('Next proof page').click();
  await rendered(2, 'PDF page');
  await viewer.getByRole('button', {name: 'Find in PDF', exact: true}).click();
  const pdfSearch = viewer.getByRole('searchbox', {name: 'Find PDF text', exact: true});
  await pdfSearch.fill('quarter');
  await viewer.locator('#proof-find-count').filter({hasText: /of [1-9]/}).waitFor();
  const original = page.waitForEvent('download');
  await button('Download PDF').click();
  const file = await original;
  assert.equal(file.suggestedFilename(), 'Grid review copy.pdf');
  assert.deepEqual(await readFile(await file.path()), existingPdf);
  await viewer.getByRole('button', {name: 'Compare PDF', exact: true}).click();
  const compareLocal = page.getByRole('dialog', {name: 'Compare PDFs', exact: true});
  await compareLocal.getByLabel('Reference PDF', {exact: true}).setInputFiles({name: 'Reference.pdf', mimeType: 'application/pdf', buffer: existingPdf});
  await compareLocal.getByRole('img', {name: /^Opened PDF page /}).waitFor();
  await compareLocal.getByRole('img', {name: /^Reference PDF page /}).waitFor();
  await compareLocal.getByRole('button', {name: 'Close PDF comparison', exact: true}).click();
  await viewer.getByRole('button', {name: 'Use as canvas reference', exact: true}).click();
  await viewer.waitFor({state: 'hidden'});
  assert.equal(await page.locator('#template').inputValue(), currentProject);
  const reference = page.getByRole('region', {name: 'PDF tracing reference', exact: true});
  await reference.getByText('Grid review copy.pdf · Page 2', {exact: true}).waitFor();
  const referenceImage = page.locator('#paper .pdf-reference-overlay');
  await referenceImage.waitFor();
  assert.deepEqual(await referenceImage.evaluate(async image => {
    const bitmap = new Image();
    bitmap.src = image.getAttribute('href');
    await bitmap.decode();
    return {loaded: bitmap.naturalWidth > 100, pointerEvents: getComputedStyle(image).pointerEvents};
  }), {loaded: true, pointerEvents: 'none'});
  await reference.getByRole('slider', {name: 'Opacity', exact: true}).focus();
  await page.keyboard.press('ArrowRight');
  assert.equal(await referenceImage.getAttribute('opacity'), '0.5');
  await reference.getByRole('button', {name: 'Show reference', exact: true}).click();
  await referenceImage.waitFor({state: 'detached'});
  await reference.getByRole('button', {name: 'Show reference', exact: true}).click();
  await referenceImage.waitFor();
  await button('1 · Cover').click();
  await reference.waitFor({state: 'hidden'});
  await button('2 · Page 2').click();
  await referenceImage.waitFor();
  await page.screenshot({path: join(output, 'pdf-canvas-reference.png')});
  assert.deepEqual(await saveProject(), projectBeforeReference);
  page.off('request', observe);
  assert.deepEqual(requests, []);
  const referenceProof = await openProof();
  assert.doesNotMatch(referenceProof.request().postData(), /Grid review copy\.pdf|blob:/);
  await rendered(2);
  await dialog.getByRole('button', {name: 'Close print proof', exact: true}).click();
  await reference.getByRole('button', {name: 'Remove reference', exact: true}).click();
  await reference.waitFor({state: 'hidden'});
  await referenceImage.waitFor({state: 'detached'});

  await page.locator('#open-file').setInputFiles({name: 'Invalid.pdf', mimeType: 'application/pdf', buffer: Buffer.from('invalid')});
  await viewer.getByRole('status').filter({hasText: /invalid pdf/i}).waitFor();
  assert.equal(await viewer.getByRole('button', {name: 'Download PDF', exact: true}).isDisabled(), true);
  await viewer.getByRole('button', {name: 'Close PDF viewer', exact: true}).click();
  await viewer.waitFor({state: 'hidden'});

  const source = await page.request.get(url + '/api/templates/how-a-leaf-learns-summer');
  const project = await source.json();
  for (const page of project.pages) page.id ??= randomUUID();
  project.pages[1].name = 'Field observations';
  project.pages[0].layout = {cropMarks: true, bleed: {left: 12, right: 24, top: 18, bottom: 6}};
  project.pages[0].items.push({id: randomUUID(), kind: 'link', name: 'Missing destination',
    x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, commands: [],
    link: {x: 200, y: 200, width: 72, height: 22, target: null}});
  project.pages[0].items.push({id: randomUUID(), kind: 'link', name: 'Proof link',
    x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, commands: [],
    link: {x: 120, y: 210, width: 88, height: 22, target: project.pages[1].id}});
  for (const owner of [project.pages[0], project.pages[2]]) {
    owner.items.push({id: randomUUID(), kind: 'text', name: 'Search proof marker',
      x: 0, y: 0, rotation: 0, scaleX: 1, scaleY: 1, commands: [
        {op: 'text', values: [0, 80, 600, 16, 35], text: 'Proof'},
        {op: 'text', values: [1, 120, 600, 16, 55], text: ' marker'}
      ]});
  }
  await page.locator('#open-file').setInputFiles({name: 'print-sheet.folio.json', mimeType: 'application/json',
    buffer: Buffer.from(JSON.stringify(project))});
  await page.getByRole('status').filter({hasText: 'Project opened'}).waitFor();
  const fillPage = page.getByRole('checkbox', {name: 'Fill page and bleed', exact: true});
  await fillPage.check();
  const background = page.getByLabel('Background color', {exact: true});
  assert.equal(await background.inputValue(), '#f0b94f');
  const paperBackdrop = page.locator('#paper > svg .page-background');
  assert.equal(await paperBackdrop.getAttribute('fill'), '#f0b94f');
  await button('Undo').click();
  await paperBackdrop.waitFor({state: 'detached'});
  await button('Redo').click();
  await paperBackdrop.waitFor();
  const backgroundProject = JSON.parse((await saveProject()).toString());
  assert.equal(backgroundProject.pages[0].backgroundColor, '#f0b94f');
  assert.equal(backgroundProject.pages[1].backgroundColor, undefined);
  const proofResponse = await openProof();
  assert.deepEqual(JSON.parse(proofResponse.headers()['x-folio-print-boxes'])[0],
    [[30, 24, 642, 816], [18, 18, 666, 834], [0, 0, 684, 852]]);
  await rendered(1);
  assert.equal(await details.textContent(), 'Trim · 612 × 792 pt');
  assert.equal(await page.locator('#proof-preflight').textContent(), '1 export issue');
  const link = dialog.getByRole('link', {name: 'Go to Field observations', exact: true});
  const back = button('Back to link');
  async function checkLinkGeometry(expected) {
    await link.waitFor();
    const geometry = await link.evaluate(anchor => {
      const linkBox = anchor.getBoundingClientRect();
      const canvasBox = anchor.closest('.proof-page').querySelector('canvas').getBoundingClientRect();
      return [(linkBox.x - canvasBox.x) / canvasBox.width, (linkBox.y - canvasBox.y) / canvasBox.height,
        linkBox.width / canvasBox.width, linkBox.height / canvasBox.height];
    });
    geometry.forEach((value, index) => assert.ok(Math.abs(value - expected[index]) < .003,
      `Link coordinate ${index}: received ${value}, expected ${expected[index]}`));
  }
  await checkLinkGeometry([120 / 612, 210 / 792, 88 / 612, 22 / 792]);
  await page.setViewportSize({width: 1050, height: 760});
  await page.evaluate(() => new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve))));
  await checkLinkGeometry([120 / 612, 210 / 792, 88 / 612, 22 / 792]);
  await page.setViewportSize({width: 1440, height: 960});
  assert.equal(await back.isVisible(), false);

  await proofBox.selectOption({label: 'Bleed'});
  await rendered(1, 'Bleed');
  assert.equal(await details.textContent(), 'Bleed · 648 × 816 pt');
  await checkLinkGeometry([132 / 648, 228 / 816, 88 / 648, 22 / 816]);
  const guides = dialog.getByRole('button', {name: 'Print guides', exact: true});
  await guides.press('Space');
  const sheet = await rendered(1, 'Full sheet');
  assert.equal(await guides.getAttribute('aria-pressed'), 'true');
  const outlines = dialog.locator('.proof-guide-outline');
  async function checkGuideGeometry(view, expected) {
    assert.equal(await outlines.count(), expected.length);
    const result = await outlines.evaluateAll(rectangles => rectangles.map(rectangle => {
      const mark = rectangle.getBoundingClientRect();
      const canvas = rectangle.closest('.proof-page').querySelector('canvas').getBoundingClientRect();
      return {kind: rectangle.classList.contains('trim') ? 'trim' : 'bleed',
        position: [(mark.left - canvas.left) / canvas.width, (mark.top - canvas.top) / canvas.height,
          mark.width / canvas.width, mark.height / canvas.height]};
    }));
    for (const [index, {kind, position}] of result.entries()) {
      const [expectedKind, x, y, width, height] = expected[index];
      assert.equal(kind, expectedKind);
      const ratios = [x / view[0], y / view[1], width / view[0], height / view[1]];
      ratios.forEach((target, axis) => assert.ok(Math.abs(position[axis] - target) < .003,
        kind + ' guide is misaligned'));
    }
  }
  const fullSheetGuides = [['bleed', 18, 18, 648, 816], ['trim', 30, 36, 612, 792]];
  await checkGuideGeometry([684, 852], fullSheetGuides);
  await dialog.screenshot({path: join(output, 'folio-print-guides.png')});
  assert.equal(await outlines.first().evaluate(node => getComputedStyle(node).pointerEvents), 'none');
  const guidedDownload = page.waitForEvent('download');
  await button('Download PDF').click();
  assert.deepEqual(await readFile(await (await guidedDownload).path()), await proofResponse.body());
  assert.equal(await details.textContent(), 'Full sheet · 684 × 852 pt');
  assert.deepEqual(await sheet.evaluate(canvas => [canvas.width, canvas.height]), [912, 1136]);
  const ink = await sheet.evaluate(canvas => {
    const context = canvas.getContext('2d');
    const samples = [[22, 90], [100, 27], [654, 120], [100, 831], [10, 100]];
    return samples.map(([x, y]) => {
      const {data} = context.getImageData(Math.round(x * canvas.width / 684),
        Math.round(y * canvas.height / 852), 1, 1);
      return Array.from(data.slice(0, 3));
    });
  });
  assert.deepEqual(ink, [[240, 185, 79], [240, 185, 79], [240, 185, 79], [240, 185, 79], [255, 255, 255]]);
  await checkLinkGeometry([150 / 684, 246 / 852, 88 / 684, 22 / 852]);
  assert.ok(await sheet.evaluate(canvas => {
    const {data} = canvas.getContext('2d').getImageData(8, 45, 12, 7);
    return data.some((value, index) => index % 4 === 0 && value < 200);
  }), 'Full sheet includes the marks outside the bleed box');

  await proofZoom.selectOption('150');
  await page.waitForFunction(() => document.querySelector('#proof-page canvas')?.width === 1368);
  await checkLinkGeometry([150 / 684, 246 / 852, 88 / 684, 22 / 852]);
  await page.setViewportSize({width: 1200, height: 840});
  await checkLinkGeometry([150 / 684, 246 / 852, 88 / 684, 22 / 852]);
  await checkGuideGeometry([684, 852], fullSheetGuides);
  const viewport = page.locator('#proof-viewport');
  await viewport.evaluate(element => { element.scrollTop = 160; });
  await link.focus();
  const scroll = await viewport.evaluate(element => element.scrollTop);
  assert.ok(scroll > 0);
  await link.press('Enter');
  const destination = await rendered(2, 'Full sheet');
  await dialog.getByText('Trim and bleed', {exact: true}).waitFor();
  await checkGuideGeometry([612, 792], [['trim', 0, 0, 612, 792]]);
  assert.equal(await destination.evaluate(element => document.activeElement === element), true);
  assert.equal(await dialog.getByRole('link', {name: 'Go to Field observations', exact: true}).count(), 0);
  await proofBox.selectOption({label: 'Trim'});
  await proofZoom.selectOption('fit');
  await rendered(2, 'Trim');
  await back.click();
  await rendered(1, 'Full sheet');
  assert.equal(await proofZoom.inputValue(), '150');
  assert.equal(await link.evaluate(element => document.activeElement === element), true);
  assert.equal(await viewport.evaluate(element => element.scrollTop), scroll);
  assert.equal(await back.isVisible(), false);

  await page.keyboard.press('Control+f');
  const search = dialog.getByRole('searchbox', {name: 'Find PDF text', exact: true});
  const count = dialog.locator('#proof-find-count');
  await search.fill('  PROOF   marker  ');
  await count.getByText('1 of 2', {exact: true}).waitFor();
  const marks = dialog.locator('.proof-match');
  await marks.first().waitFor();
  assert.equal(await marks.count(), 2, 'The match spans two font runs');
  await search.press('Enter');
  await rendered(3, 'Full sheet');
  await count.getByText('2 of 2', {exact: true}).waitFor();
  await marks.first().waitFor();
  await search.press('Shift+Enter');
  await rendered(1, 'Full sheet');
  await marks.first().waitFor();
  await proofBox.selectOption({label: 'Trim'});
  await proofZoom.selectOption('fit');
  await rendered(1);
  await marks.first().waitFor();
  await checkGuideGeometry([612, 792], [['bleed', -12, -18, 648, 816], ['trim', 0, 0, 612, 792]]);
  await guides.click();
  await dialog.getByRole('button', {name: 'Print guides', exact: true, pressed: false}).waitFor();
  assert.equal(await outlines.count(), 0);
  const markerPosition = await marks.first().evaluate(mark => {
    const bounds = mark.getBoundingClientRect();
    const proof = mark.closest('.proof-overlays').getBoundingClientRect();
    return {x: (bounds.left - proof.left) / proof.width, y: (bounds.top - proof.top) / proof.height};
  });
  assert.ok(Math.abs(markerPosition.x - 80 / 612) < .005);
  assert.ok(markerPosition.y > .21 && markerPosition.y < .25);
  const copiedText = await dialog.locator('.proof-text').getByText('marker', {exact: true}).evaluate(node => {
    const range = document.createRange();
    const offset = node.textContent.indexOf('marker');
    range.setStart(node.firstChild, offset);
    range.setEnd(node.firstChild, offset + 'marker'.length);
    const selection = document.getSelection();
    selection.removeAllRanges();
    selection.addRange(range);
    const clipboardData = new DataTransfer();
    node.dispatchEvent(new ClipboardEvent('copy', {bubbles: true, cancelable: true, clipboardData}));
    selection.removeAllRanges();
    return {text: clipboardData.getData('text/plain'), formats: clipboardData.types,
      selectable: getComputedStyle(node).userSelect === 'text'};
  });
  assert.deepEqual(copiedText, {text: 'marker', formats: ['text/plain'], selectable: true});
  await search.fill('an absent proof phrase');
  await count.getByText('No matches', {exact: true}).waitFor();
  assert.equal(await marks.count(), 0);
  await search.press('Escape');
  await search.waitFor({state: 'hidden'});
  assert.equal(await dialog.isVisible(), true);

  await button('Review export issues').click();
  const review = page.getByRole('dialog', {name: 'Review export'});
  await review.getByRole('button', {name: /Missing destination.*Choose a link destination/}).click();
  assert.equal(await page.getByLabel('Layer name').inputValue(), 'Missing destination');
  assert.deepEqual(errors, []);

  console.log('PDF proof verified for all six sample pages, exact downloads, keyboard links, selectable text, and cross-page search.');
} finally {
  await browser.close();
}
