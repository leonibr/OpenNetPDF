import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
await mkdir(output, {recursive: true});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport: {width: 1440, height: 960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const paper = page.locator('#paper');
  const button = name => page.getByRole('button', {name, exact: true});
  const spin = name => page.getByRole('spinbutton', {name, exact: true});
  const toggle = button('Layout guides');
  async function set(label, value) {
    const input = spin(label);
    await input.fill(value);
    await input.press('Tab');
  }
  async function expectInset(label, value) {
    await page.waitForFunction(([label, value]) => [...document.querySelectorAll('folio-page-layout label')]
      .some(field => field.querySelector('span')?.textContent.trim() === label
        && field.querySelector('input')?.value === value), [label, value], {timeout: 5000});
  }
  async function point(x, y) {
    return paper.locator(':scope > svg').evaluate((root, [x,y]) => {
      const at = new DOMPoint(x, y).matrixTransform(root.getScreenCTM());
      return [at.x, at.y];
    }, [x,y]);
  }
  async function download(name, filename) {
    const pending = page.waitForEvent('download', {timeout: 12000});
    await button(name).click();
    const target = join(output, filename);
    await (await pending).saveAs(target);
    return target;
  }

  await page.goto(url);
  await paper.getByText('The Grid', {exact: true}).waitFor();
  await button('New').click();
  await page.getByLabel('Report title').fill('Print layout proof');
  await button('Create report').click();
  await button('+ Add page').click();
  await button('1 · Page 1').click();
  await page.locator('summary').getByText('Page layout', {exact: true}).click();
  const layout = page.locator('folio-page-layout');
  async function expectEdges(label, unit, value) {
    await Promise.all(['top', 'right', 'bottom', 'left'].map(side => expectInset(label + ' ' + side + ' (' + unit + ')', value)));
  }

  await set('Margin all sides (in)', '1');
  await expectEdges('Margin', 'in', '1');
  assert.equal(await paper.locator('.margin-guide').getAttribute('width'), '468');
  await set('Page width (pt)', '120');
  await page.locator('folio-page-properties').getByRole('alert').filter({hasText: 'Bring margins and guides'}).waitFor();
  assert.equal(await spin('Page width (pt)').inputValue(), '612');
  assert.equal(await paper.locator('.margin-guide').getAttribute('width'), '468');
  await button('Undo').click();
  await expectEdges('Margin', 'in', '0.5');
  await set('Margin all sides (in)', '6');
  await layout.getByRole('alert').filter({hasText: 'Leave enough space'}).waitFor();
  await expectEdges('Margin', 'in', '0.5');

  await set('Bleed all sides (in)', '0.125');
  await expectEdges('Bleed', 'in', '0.125');
  assert.equal(await paper.locator('.bleed-guide').getAttribute('width'), '630');
  await page.getByLabel('Ruler unit').selectOption('mm');
  await expectInset('Bleed all sides (mm)', '3.175');
  await button('Undo').click();
  await expectEdges('Bleed', 'mm', '0');
  await button('Redo').click();
  await expectInset('Bleed all sides (mm)', '3.175');
  await button('Undo').click();
  await page.getByLabel('Ruler unit').selectOption('in');
  await set('Margin left (in)', '1');
  await set('Margin top (in)', '0.75');
  await set('Margin right (in)', '20');
  await expectInset('Margin right (in)', '0.5');
  await expectInset('Margin all sides (in)', '');
  assert.equal(await paper.locator('.margin-guide').getAttribute('x'), '72');
  assert.equal(await paper.locator('.margin-guide').getAttribute('y'), '54');
  async function checkRulerAlignment(tickStep) {
    const errors = await paper.evaluate((mount, tickStep) => {
      const canvas = mount.querySelector(':scope > svg');
      const margin = canvas.querySelector('.margin-guide').getBBox();
      const measure = (svg, x, y) => new DOMPoint(x, y).matrixTransform(svg.getScreenCTM());
      return ['top', 'bottom', 'left', 'right'].flatMap(side => {
        const horizontal = side === 'top' || side === 'bottom';
        const axis = horizontal ? 'x' : 'y';
        const ruler = document.querySelector('#ruler-' + side + ' > svg');
        const positions = selector => [...ruler.querySelector(selector).getAttribute('d')
          .matchAll(/M([\d.e+-]+) ([\d.e+-]+)/gi)]
          .map(([, x, y]) => measure(ruler, Number(x), Number(y))[axis]);
        const origin = measure(canvas, 0, 0)[axis];
        const one = measure(canvas, horizontal ? tickStep : 0, horizontal ? 0 : tickStep)[axis];
        const first = measure(canvas, margin.x, margin.y)[axis];
        const last = measure(canvas, margin.x + margin.width, margin.y + margin.height)[axis];
        const ticks = positions('path');
        const [firstMark, lastMark] = positions('.ruler-margin-ticks');
        return [
          {side, mark: 'zero', pixels: Math.min(...ticks.map(position => Math.abs(position - origin)))},
          {side, mark: 'major tick', pixels: Math.min(...ticks.map(position => Math.abs(position - one)))},
          {side, mark: 'leading margin', pixels: Math.abs(firstMark - first)},
          {side, mark: 'trailing margin', pixels: Math.abs(lastMark - last)}
        ];
      });
    }, tickStep);
    for (const error of errors)
      assert.ok(error.pixels < .1, JSON.stringify(error));
  }
  await checkRulerAlignment(72);

  await page.getByRole('combobox', {name: 'Ruler unit'}).selectOption('mm');
  await set('Bleed top (mm)', '3');
  await set('Bleed left (mm)', '2');
  await set('Bleed right (mm)', '4');
  await set('Bleed bottom (mm)', '5');
  await page.getByRole('checkbox', {name: 'Print crop marks'}).check();
  assert.equal(await toggle.getAttribute('aria-pressed'), 'true');
  assert.equal(await paper.locator('.bleed-guide').getAttribute('y'), '-8.503937');
  assert.equal(await paper.locator('.trim-guide').getAttribute('width'), '612');
  await checkRulerAlignment(72 / 2.54);
  await page.getByLabel('Ruler unit').selectOption('in');
  await checkRulerAlignment(72);
  async function moveMargin(ruler, side, delta, duringDrag) {
    const tick = page.locator('#ruler-' + ruler + ' [data-margin-side="' + side + '"]');
    const start = await tick.evaluate(node => {
      const middle = node.getPointAtLength(node.getTotalLength() / 2);
      const {x, y} = new DOMPoint(middle.x, middle.y).matrixTransform(node.getScreenCTM());
      return [x, y];
    });
    const origin = await point(0, 0);
    const guide = await point(ruler === 'top' || ruler === 'bottom' ? delta : 0,
      ruler === 'left' || ruler === 'right' ? delta : 0);
    await page.keyboard.down('Shift');
    await page.mouse.move(...start);
    await page.mouse.down();
    await page.mouse.move(start[0] + guide[0] - origin[0], start[1] + guide[1] - origin[1], {steps: 6});
    if (duringDrag) await duringDrag();
    await page.mouse.up();
    await page.keyboard.up('Shift');
  }

  await moveMargin('top', 'left', 18);
  await expectInset('Margin left (in)', '1.25');
  await checkRulerAlignment(72);
  await button('Undo').click();
  await expectInset('Margin left (in)', '1');
  await button('Redo').click();
  await expectInset('Margin left (in)', '1.25');
  await button('Undo').click();

  await moveMargin('bottom', 'right', -18);
  await expectInset('Margin right (in)', '0.75');
  await button('Undo').click();
  await moveMargin('left', 'top', 18);
  await expectInset('Margin top (in)', '1');
  await button('Undo').click();
  await moveMargin('right', 'bottom', -18, () => page.keyboard.press('Escape'));
  await expectInset('Margin bottom (in)', '0.5');
  await checkRulerAlignment(72);
  await moveMargin('right', 'bottom', -18);
  await expectInset('Margin bottom (in)', '0.75');
  await button('Undo').click();

  await moveMargin('top', 'left', 18, () => set('Margin right (in)', '1.25'));
  await expectInset('Margin left (in)', '1');
  await expectInset('Margin right (in)', '1.25');
  await checkRulerAlignment(72);
  await button('Undo').click();
  await expectInset('Margin right (in)', '0.5');

  await moveMargin('top', 'left', 580);
  assert.equal(await paper.locator('.margin-guide').getAttribute('width'), '24');
  await button('Undo').click();
  assert.equal(await paper.locator('.margin-guide').getAttribute('x'), '72');
  await button('Zoom in').click();
  await checkRulerAlignment(72);
  await page.locator('#zoom-label').click();
  await page.getByLabel('Ruler unit').selectOption('mm');
  await button('Apply layout to all pages').click();
  await button('2 · Untitled page').click();
  await expectInset('Bleed bottom (mm)', '5');
  await button('1 · Page 1').click();

  await button('Snap').click();
  await button('Rectangle').click();
  await page.mouse.move(...await point(-5, -7));
  await page.mouse.down();
  await page.mouse.move(...await point(220, 112), {steps: 8});
  await page.mouse.up();
  const painted = paper.locator('path[fill="#2457d6"]');
  assert.ok(Number((await painted.getAttribute('d')).match(/^M(-?[\d.]+)/)[1]) < 0);
  await page.screenshot({path: join(output, 'studio-print-layout.png')});
  await toggle.click();
  assert.equal(await paper.locator(':scope > svg').getAttribute('viewBox'), '0 0 612 792');
  assert.equal(await paper.locator('.layout-guides').count(), 0);
  assert.equal(await page.locator('.ruler-margin-ticks').count(), 0);

  await button('Text').click();
  await page.mouse.click(...await point(76, 175));
  const body = page.getByRole('textbox', {name: 'Text', exact: true});
  await body.fill('Press proof\nContinued here');
  await body.press('Tab');
  await set('Frame height (pt)', '31');
  await button('Continue on next page').click();
  const continuation = paper.getByText('Continued here', {exact: true});
  await continuation.waitFor();
  assert.match(await continuation.getAttribute('transform'), /^translate\(72 /);
  await button('1 · Page 1').click();

  const projectPath = await download('Save project', 'studio-print-layout.folio.json');
  const model = JSON.parse(await readFile(projectPath, 'utf8'));
  assert.deepEqual(model.pages[0].layout, model.pages[1].layout);
  assert.equal(model.pages[0].layout.margins.left, 72);
  assert.equal(model.pages[0].layout.bleed.top, 8.503937);
  await page.locator('#open-file').setInputFiles(projectPath);
  await painted.waitFor();
  await toggle.click();
  await paper.locator('.bleed-guide').waitFor();
  await download('Export PDF', 'studio-print-layout.pdf');
  assert.deepEqual(errors, []);
  console.log('Page layout verified: draggable ruler margins, stale drag cancellation, alignment, zoom, undo, units and bounds, inherited margins, asymmetric bleed, crop marks, preview, editable project, and native PDF.');
} finally {
  await browser.close();
}
