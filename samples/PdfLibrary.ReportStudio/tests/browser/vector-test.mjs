import assert from 'node:assert/strict';
import { mkdir } from 'node:fs/promises';
import { join } from 'node:path';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const baseUrl = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
await mkdir(output,{recursive:true});
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath:process.env.CHROMIUM_BINARY} : {});
try {
  const page = await browser.newPage({viewport:{width:1440,height:960}});
  const errors = [];
  page.on('pageerror',error => errors.push(error.message));
  await page.goto(baseUrl);
  await page.locator('#paper text').filter({hasText:/^The Grid$/}).waitFor();
  await page.getByRole('button',{name:'New',exact:true}).click();
  await page.getByRole('textbox',{name:'Report title'}).fill('Vector proof');
  await page.getByRole('button',{name:'Create report'}).click();
  await page.getByRole('button',{name:'Place image',exact:true}).click();
  await page.getByRole('button',{name:'Greenhouse crops',exact:true}).click();
  await page.locator('#paper image').waitFor();

  const paper = await page.locator('#paper').boundingBox();
  const point = (x,y) => [paper.x + x * paper.width / 612, paper.y + y * paper.height / 792];
  const click = async (x,y) => page.mouse.click(...point(x,y));
  async function pull(x,y,toX,toY) {
    await page.mouse.move(...point(x,y));
    await page.mouse.down();
    await page.mouse.move(...point(toX,toY),{steps:6});
    await page.mouse.up();
  }

  await page.getByRole('button',{name:'Pen tool',exact:true}).click();
  await click(66,115);
  await pull(142,79,173,77);
  await pull(217,129,216,153);
  await click(129,186);
  await click(66,115);
  const nativePath = page.locator('#paper [data-item] path[fill="#2457d6"]');
  const original = await nativePath.getAttribute('d');
  assert.match(original,/C/);
  await page.getByRole('button',{name:'Node tool',exact:true}).click();
  const second = page.locator('#paper [data-node="1"][data-part="anchor"]');
  const bounds = await second.boundingBox();
  await page.mouse.move(bounds.x + bounds.width / 2,bounds.y + bounds.height / 2);
  await page.mouse.down();
  await page.mouse.move(bounds.x + bounds.width / 2 + 21,bounds.y + bounds.height / 2 - 7,{steps:6});
  await page.mouse.up();
  assert.notEqual(await nativePath.getAttribute('d'),original);

  await page.getByRole('button',{name:'Select',exact:true}).click();
  await page.getByRole('button',{name:'Layers',exact:true}).click();
  await page.getByRole('button',{name:'Vector shape',exact:true}).click();
  await page.getByRole('button',{name:'Greenhouse crops',exact:true}).click({modifiers:['Shift']});
  await page.getByRole('button',{name:'Use path as photo mask',exact:true}).click();
  const maskPath = page.locator('#paper clipPath path');
  const drawnMask = await maskPath.getAttribute('d');
  assert.match(drawnMask,/C/);
  assert.equal(await nativePath.count(),0);
  const photo = page.locator('#paper image[href="/photos/crops"]');
  const bitmap = () => photo.evaluate(node => ['transform', 'width', 'height'].map(name => node.getAttribute(name)));
  const placement = await bitmap();
  const canceledMaskNode = await page.evaluate(async () => {
    const {startNodeDrag, dragPathNode} = await import('/canvas-geometry.js');
    const points = [{x: 30, y: 40, outgoing: {x: 50, y: 42}}, {x: 65, y: 70}];
    const entry = {x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0};
    const gesture = startNodeDrag(entry, points, 0, 'anchor', new DOMPoint(30, 40));
    let proposed;
    const applied = dragPathNode(gesture, new DOMPoint(35, 45), false, 792, draft => {
      proposed = {...draft[0]};
      return false;
    });
    return {applied, proposed, original: points[0]};
  });
  assert.deepEqual(canceledMaskNode, {applied: false,
    proposed: {x: 35, y: 45, outgoing: {x: 55, y: 47}},
    original: {x: 30, y: 40, outgoing: {x: 50, y: 42}}});
  await page.getByRole('button', {name: 'Edit mask nodes', exact: true}).press('Enter');
  await page.getByRole('combobox', {name: 'Path point', exact: true}).selectOption({label: 'Point 1'});
  const maskX = page.getByRole('spinbutton', {name: 'Point X (pt)', exact: true});
  await maskX.fill(String(Number(await maskX.inputValue()) + 5));
  await maskX.press('Tab');
  assert.notEqual(await maskPath.getAttribute('d'), drawnMask);
  assert.deepEqual(await bitmap(), placement);
  await page.getByRole('button', {name: 'Undo', exact: true}).click();
  assert.equal(await maskPath.getAttribute('d'), drawnMask);
  await page.getByRole('button', {name: 'Finish editing mask', exact: true}).click();
  await page.getByText('Mask path data', {exact: true}).click();
  const outline = page.getByLabel('Mask path data (SVG)', {exact: true});
  const applyOutline = page.getByRole('button', {name: 'Apply mask path', exact: true});
  await outline.fill('m 70 110 l 130 0 l -65 70 z');
  await applyOutline.click();
  await page.getByRole('status').filter({hasText: 'Use one closed mask path'}).waitFor();
  assert.equal(await maskPath.getAttribute('d'), drawnMask);
  await outline.fill('M 70 110 C 99 85 174 83 200 110 L 135 180 Z');
  await applyOutline.click();
  assert.notEqual(await maskPath.getAttribute('d'), drawnMask);
  assert.deepEqual(await bitmap(), placement);
  await page.getByRole('button', {name: 'Undo', exact: true}).click();
  assert.equal(await maskPath.getAttribute('d'), drawnMask);

  await page.getByRole('button',{name:'Pen tool',exact:true}).click();
  await click(79,231);
  await pull(152,258,178,259);
  await click(238,240);
  await page.keyboard.press('Enter');
  const openPath = page.locator('#paper [data-item] path[stroke="#2457d6"]');
  await openPath.waitFor();
  assert.match(await openPath.getAttribute('d'),/C/);
  await page.screenshot({path:join(output,'studio-vector-mask.png')});

  const pdf = page.waitForEvent('download');
  await page.getByRole('button',{name:/Export PDF/}).click();
  await (await pdf).saveAs(join(output,'studio-vector-proof.pdf'));
  const project = page.waitForEvent('download');
  await page.getByRole('button',{name:'Save project'}).click();
  const projectPath = join(output,'studio-vector-proof.folio.json');
  await (await project).saveAs(projectPath);
  await page.locator('#open-file').setInputFiles(projectPath);
  await openPath.waitFor();
  assert.match(await page.locator('#paper clipPath path').getAttribute('d'),/C/);
  assert.deepEqual(errors,[]);
  console.log('Vector authoring verified: curved pen paths, node editing, custom photo masks, open curves, PDF, and editable project.');
} finally {
  await browser.close();
}
