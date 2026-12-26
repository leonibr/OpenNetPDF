import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(25000);
  const button = name => page.getByRole('button', {name, exact: true});
  const mock = await page.evaluate(() => {
    const canvas = document.createElement('canvas');
    canvas.width = 2640;
    canvas.height = 4694;
    const context = canvas.getContext('2d');
    const gradient = context.createLinearGradient(0, 0, canvas.width, canvas.height);
    gradient.addColorStop(0, '#1a4873');
    gradient.addColorStop(1, '#94975a');
    context.fillStyle = gradient;
    context.fillRect(0, 0, canvas.width, canvas.height);
    return canvas.toDataURL('image/jpeg').split(',')[1];
  });
  const fileName = 'Wind turbines print source.jpg';
  const witness = process.env.STUDIO_PRINT_PHOTO;
  const file = {name: fileName, mimeType: 'image/jpeg',
    buffer: witness ? await readFile(witness) : Buffer.from(mock, 'base64')};
  const expect = witness ? [2250, 4000, 264] : [2640, 4694, 310];

  await page.goto(url);
  await page.locator('#paper').getByText('The Grid', {exact: true}).waitFor();
  await button('Place image').click();
  await button('Details for Wind turbines').click();
  await page.getByRole('combobox', {name: 'Import quality'}).selectOption('print');
  await button('Replace source…').click();
  await page.locator('#image-file').setInputFiles(file);
  await page.locator('#image-status').filter({hasText: /Image source replaced/}).waitFor();
  await page.locator('#image-information').filter({hasText: expect[0] + ' × ' + expect[1] + ' px'}).waitFor();
  await button('Close image library').click();

  await button('Print proof').click();
  await button('Photo resolution').click();
  const check = page.getByRole('dialog', {name: 'Photo resolution'});
  await check.getByRole('row').filter({has: page.getByRole('button', {name: 'Locate ' + fileName + ' on page 1'})})
    .getByText(expect[2] + ' ppi', {exact: true}).waitFor();
  await page.locator('#proof-viewport[data-page="1"] canvas').waitFor({state: 'attached'});
  if (witness) {
    await mkdir(output, {recursive: true});
    await page.screenshot({path: join(output, 'the-grid-at-dusk-print-source.png')});
  }
  await button('Close photo resolution').click();
  const pending = page.waitForEvent('download');
  await button('Download PDF').click();
  const pdf = await pending;
  const bytes = await readFile(await pdf.path());
  assert.ok(new RegExp('/Width ' + expect[0] + ' /Height ' + expect[1] + '\\b').test(bytes.toString('latin1')),
    'Native OpenNetPDF PDF retains the print source pixels');
  if (witness) await pdf.saveAs(join(output, 'the-grid-at-dusk-print-source.pdf'));

  const budget = await page.evaluate(async () => {
    const {availablePhotoCharacters, readPhoto} = await import('/photo-assets.js');
    const image = document.createElement('canvas');
    image.width = 1000; image.height = 800;
    const context = image.getContext('2d');
    const pixels = context.createImageData(1000, 800);
    let sample = 36969;
    for (let index = 0; index < pixels.data.length; index += 4) {
      sample = (Math.imul(1664525, sample) + 1013904223) | 0;
      pixels.data[index] = sample >>> 16;
      pixels.data[index + 1] = sample >>> 8;
      pixels.data[index + 2] = sample;
      pixels.data[index + 3] = 255;
    }
    context.putImageData(pixels, 0, 0);
    const file = new File([await new Promise(resolve => image.toBlob(resolve, 'image/png'))], 'detail.png');
    const photo = await readPhoto(file, {print: true, budget: 80_000});
    const standard = await readPhoto(file);
    const limit = Object.fromEntries(Array.from({length: 12}, (_, index) => ['photo' + index, 'data']));
    return {size: photo.data.length, width: photo.width, standard: standard.width,
      full: availablePhotoCharacters(limit), replacement: availablePhotoCharacters(limit, 'photo0')};
  });
  assert.ok(budget.size <= 80_000 && budget.width < budget.standard);
  assert.equal(budget.full, 0);
  assert.equal(budget.replacement, 2_000_000);
  console.log('Print detail verified: full-resolution relink inside the existing cover frame, effective PPI, native image size, and adaptive encoding within the byte budget.');
} finally {
  await browser.close();
}
