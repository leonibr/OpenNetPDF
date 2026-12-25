import assert from 'node:assert/strict';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const baseUrl = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const close = (actual, expected, tolerance = .6) => {
  assert.ok(Math.abs(actual - expected) < tolerance, `Expected ${actual} within ${tolerance} of ${expected}`);
};
const midpoint = ([x, y], [right, bottom]) => [(x + right) / 2, (y + bottom) / 2];
const advanceAlong = (from, toward, pixels) => {
  const dx = toward[0] - from[0], dy = toward[1] - from[1], length = Math.hypot(dx, dy);
  return [from[0] + dx * pixels / length, from[1] + dy * pixels / length];
};
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  page.setDefaultTimeout(12000);
  const faults = [];
  page.on('pageerror', error => faults.push(error.message));
  const button = name => page.getByRole('button', {name, exact: true});
  const input = name => page.getByRole('spinbutton', {name, exact: true});
  const number = async name => Number(await input(name).inputValue());
  const setNumber = async (name, value) => {
    await input(name).fill(String(value));
    await input(name).press('Tab');
  };
  const grip = name => page.locator('[data-grip="' + name + '"]');
  const centerOf = async locator => {
    const {x, y, width, height} = await locator.boundingBox();
    return [x + width / 2, y + height / 2];
  };
  const center = async () => midpoint(await centerOf(grip('nw')), await centerOf(grip('se')));
  const dragStart = async from => {
    await page.mouse.move(...from);
    await page.mouse.down();
  };
  const expectPoint = (actual, expected) => actual.forEach((value, axis) => close(value, expected[axis]));
  const canvasText = pattern => page.locator('#paper text').filter({hasText: pattern});

  await page.goto(baseUrl);
  await canvasText(/^The Grid$/).waitFor();
  await button('New').click();
  await page.getByRole('textbox', {name: 'Report title'}).fill('Transform proof');
  await button('Create report').click();
  const paper = page.locator('#paper');
  const {x, y} = await paper.boundingBox();
  await button('Rectangle').click();
  await dragStart([x + 170, y + 9]);
  await page.mouse.move(x + 320, y + 104, {steps: 7});
  await page.mouse.up();
  assert.equal(await page.locator('[data-grip]').count(), 8);

  const axis = await center();
  const knob = await centerOf(page.locator('[data-rotate]'));
  assert.ok(knob[1] < y, 'The rotation grip extends beyond the page trim');
  assert.equal(await page.evaluate(([x, y]) => document.elementFromPoint(x, y)?.matches('[data-rotate]'), knob), true);
  const dx = knob[0] - axis[0], dy = knob[1] - axis[1], rotation = 32 * Math.PI / 180;
  await dragStart(knob);
  await page.keyboard.down('Shift');
  await page.mouse.move(axis[0] + dx * Math.cos(rotation) - dy * Math.sin(rotation),
    axis[1] + dx * Math.sin(rotation) + dy * Math.cos(rotation), {steps: 10});
  await page.mouse.up();
  await page.keyboard.up('Shift');
  assert.equal(await number('Rotation (°)'), 30);
  expectPoint(await center(), axis);

  const west = await centerOf(grip('w')), east = await centerOf(grip('e'));
  await dragStart(east);
  await page.mouse.move(...advanceAlong(east, west, -37), {steps: 8});
  await page.mouse.up();
  expectPoint(await centerOf(grip('w')), west);
  assert.ok(await number('Scale X (%)') > 115);
  assert.equal(await number('Scale Y (%)'), 100);

  const screenSpan = async (from, to) => {
    const a = await centerOf(grip(from)), b = await centerOf(grip(to));
    return Math.hypot(b[0] - a[0], b[1] - a[1]);
  };
  const scaleX = await number('Scale X (%)'), resizedCenter = await center();
  const aspect = await screenSpan('w', 'e') / await screenSpan('n', 's');
  const corner = await centerOf(grip('se'));
  await page.keyboard.down('Alt');
  await page.keyboard.down('Shift');
  await dragStart(corner);
  await page.mouse.move(...advanceAlong(corner, resizedCenter, -22), {steps: 7});
  expectPoint(await center(), resizedCenter);
  close(await screenSpan('w', 'e') / await screenSpan('n', 's'), aspect, .01);
  assert.ok(Math.hypot(...(await centerOf(grip('se'))).map((value, index) => value - corner[index])) > 10);
  await page.keyboard.press('Escape');
  await page.mouse.up();
  await page.keyboard.up('Shift');
  await page.keyboard.up('Alt');
  assert.equal(await number('Scale X (%)'), scaleX);
  expectPoint(await centerOf(grip('se')), corner);

  // Undo while a resize owns pointer capture. Releasing the pointer must not apply that resize.
  await page.getByRole('region', {name: 'Report canvas'}).focus();
  const pendingEast = await centerOf(grip('e'));
  const pendingWest = await centerOf(grip('w'));
  await dragStart(pendingEast);
  await page.mouse.move(...advanceAlong(pendingEast, pendingWest, -48), {steps: 6});
  await page.keyboard.press('Control+z');
  await page.mouse.up();
  assert.equal(await number('Scale X (%)'), 100);
  await page.keyboard.press('Control+Shift+z');
  assert.equal(await number('Scale X (%)'), scaleX);

  await button('Text').click();
  await dragStart([x + 95, y + 330]);
  await page.mouse.move(x + 400, y + 510, {steps: 7});
  await page.mouse.up();
  const content = page.getByRole('textbox', {name: 'Text', exact: true});
  const story = 'Trial results improve';
  await content.fill(story);
  await content.press('Tab');
  await canvasText(/^Trial results improve$/).waitFor();
  const width = await number('Wrap width (pt)');
  await input('Rotation (°)').fill('15');
  await input('Rotation (°)').press('Tab');
  const textWest = await centerOf(grip('w')), textEast = await centerOf(grip('e'));
  const fontSize = await canvasText(/^Trial results improve$/).getAttribute('font-size');
  await dragStart(textEast);
  await page.mouse.move(...advanceAlong(textEast, textWest, 180), {steps: 8});
  const firstLine = canvasText(/^Trial(?: results)?$/);
  await firstLine.waitFor();
  assert.equal(await firstLine.getAttribute('font-size'), fontSize);
  expectPoint(await centerOf(grip('w')), textWest);
  await page.mouse.up();
  await page.waitForFunction(width => [...document.querySelectorAll('folio-paragraph-inspector label')]
    .some(label => label.querySelector('span')?.textContent === 'Wrap width (pt)'
      && label.querySelector('input').valueAsNumber < width - 75), width);
  assert.ok(await number('Wrap width (pt)') < width - 75);
  assert.equal(await number('Scale X (%)'), 100);
  await button('Undo').click();
  await canvasText(/^Trial results improve$/).waitFor();

  await button('Layers').click();
  const layers = page.locator('#nav-scroll').getByRole('button', {name: 'Rectangle', exact: true});
  await layers.click({modifiers: ['Shift']});
  await button('Group').click();
  await input('Scale X (%)').fill('128');
  await input('Scale X (%)').press('Tab');
  await input('Rotation (°)').fill('11');
  await input('Rotation (°)').press('Tab');
  await button('Ungroup').click();
  await button(story).click();
  const affineWest = await centerOf(grip('w')), affineEast = await centerOf(grip('e'));
  await dragStart(affineEast);
  await page.mouse.move(...advanceAlong(affineEast, affineWest, 195), {steps: 8});
  await firstLine.waitFor();
  expectPoint(await centerOf(grip('w')), affineWest);
  await page.mouse.up();
  assert.equal(await number('Scale X (%)'), 100);
  await button('Bottom right').click();
  const textPivot = await centerOf(grip('se'));
  const affineWidth = await number('Width (pt)');
  const affineHeight = await number('Height (pt)');
  const keepProportions = page.getByRole('checkbox', {name: 'Keep proportions', exact: true});
  await keepProportions.check();
  const targetWidth = Math.round(affineWidth * .75 * 100) / 100;
  await setNumber('Width (pt)', targetWidth);
  close(await number('Width (pt)'), targetWidth, .02);
  close(await number('Height (pt)'), affineHeight * targetWidth / affineWidth, .03);
  assert.equal(await number('Scale X (%)'), 100);
  assert.equal(await firstLine.getAttribute('font-size'), fontSize);
  expectPoint(await centerOf(grip('se')), textPivot);
  await button('Undo').click();
  assert.equal(await number('Width (pt)'), affineWidth);
  assert.equal(await number('Height (pt)'), affineHeight);
  await keepProportions.uncheck();
  const exportResponse = page.waitForResponse(response =>
    response.url().endsWith('/api/export') && response.request().method() === 'POST');
  await button('Export PDF').click();
  assert.equal((await exportResponse).ok(), true);

  await button('New').click();
  await page.getByRole('textbox', {name: 'Report title'}).fill('Table transform proof');
  await button('Create report').click();
  await button('Insert table').click();
  await page.getByRole('dialog', {name: 'Insert table'}).getByRole('spinbutton', {name: 'Rows'}).fill('8');
  await button('Create table').click();
  await page.getByText('Rows 1–8 of 8', {exact: true}).waitFor();
  const north = await centerOf(grip('n')), south = await centerOf(grip('s'));
  await dragStart(south);
  await page.mouse.move(...advanceAlong(south, north, 100), {steps: 8});
  await page.locator('#paper .overflow-port').waitFor();
  expectPoint(await centerOf(grip('n')), north);
  await page.mouse.up();
  assert.equal(await number('Scale Y (%)'), 100);
  await button('Undo').click();
  await page.getByText('Rows 1–8 of 8', {exact: true}).waitFor();
  await button('Top left').click();
  const tablePivot = await centerOf(grip('nw'));
  const tableHeight = await number('Height (pt)');
  await setNumber('Height (pt)', 40);
  assert.equal(await number('Height (pt)'), 40);
  assert.equal(await number('Scale Y (%)'), 100);
  await page.locator('#paper .overflow-port').waitFor();
  expectPoint(await centerOf(grip('nw')), tablePivot);
  await button('Undo').click();
  assert.equal(await number('Height (pt)'), tableHeight);
  await page.getByText('Rows 1–8 of 8', {exact: true}).waitFor();
  assert.deepEqual(faults, []);
  console.log('Canvas handles verified: anchored resize, centered and proportional preview, snapped rotation, Escape, live rotated text and table reflow, exact frame sizes, and Undo.');
} finally {
  await browser.close();
}
