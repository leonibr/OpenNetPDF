import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import {draftTemplate} from '../../template-design.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const width = 432, height = 360;
const draft = (title, layers = []) => draftTemplate({title,pages:[{name:'Cover',width,height,layers}]});
const rectangle = (name,x,y,width,height,color) => ({kind:'rectangle',name,x,y,width,height,color});

try {
  const page = await browser.newPage({viewport:{width:1440,height:960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name=>page.getByRole('button',{name,exact:true});
  const source = draft('Vector source', [
    rectangle('Blue panel',20,35,180,100,'#16586f'),
    {kind:'path',name:'Curve',closed:false,points:[
      {x:30,y:220,outgoing:{x:75,y:170}},
      {x:198,y:220,incoming:{x:153,y:270}}
    ],stroke:{color:'#c45632',width:4,opacity:.75,pattern:'dashed',cap:'round',join:'bevel'}},
    {kind:'rectangle',name:'Gradient',x:260,y:120,width:145,height:34,
      fill:{kind:'linear',stops:[{offset:0,color:'#000000'},{offset:1,color:'#ffffff'}]}}
  ]);

  async function pdfFor(scene) {
    const reply = await page.request.post(url+'/api/export',{data:scene});
    if (!reply.ok()) assert.fail(await reply.text());
    return reply.body();
  }
  const original = await pdfFor(source);
  const blank = await pdfFor(draft('No vectors'));
  const target = draft('Recovered shapes',[
    rectangle('Existing artwork',85,80,40,28,'#ee5522')
  ]);
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state:'attached'});
  const input = page.locator('#open-file');
  await input.setInputFiles({name:'target.folio.json',mimeType:'application/json',buffer:Buffer.from(JSON.stringify(target))});
  await page.getByRole('status').filter({hasText:/^Project opened$/}).waitFor();
  const viewer = page.getByRole('dialog',{name:'PDF viewer'});
  await input.setInputFiles({name:'empty.pdf',mimeType:'application/pdf',buffer:blank});
  await viewer.getByRole('button',{name:'Import page shapes'}).click();
  await viewer.getByRole('status').filter({hasText:'This page has no vector shapes to import.'}).waitFor();
  await viewer.getByRole('button',{name:'Close PDF viewer'}).click();
  await viewer.waitFor({state:'hidden'});
  await input.setInputFiles({name:'vector-source.pdf',mimeType:'application/pdf',buffer:original});
  await viewer.getByRole('button',{name:'Import page shapes'}).click();
  await viewer.waitFor({state:'hidden'});
  await page.getByRole('status').filter({hasText:/Imported 2 shapes.*1 unsupported/}).waitFor();
  const paper = page.locator('#paper');
  await paper.locator('path[fill="#16586f"]').waitFor();
  assert.equal(await paper.locator('path[stroke="#c45632"]').getAttribute('stroke-dasharray'),'16 10');
  await button('Undo').click();
  await paper.locator('path[fill="#16586f"]').waitFor({state:'detached'});
  await button('Redo').click();
  await button('Edit group').click();
  await button('PDF shape 1').click();
  const fill = page.getByLabel('Path fill',{exact:true});
  await fill.fill('#343c9b');
  await fill.press('Tab');
  await paper.locator('path[fill="#343c9b"]').waitFor();
  const saved = page.waitForEvent('download');
  await button('Save project').click();
  const recovered = JSON.parse(await readFile(await (await saved).path(),'utf8'));
  const [group, art] = recovered.pages[0].items;
  assert.equal(art.name,'Existing artwork');
  const [panel, stroke] = group.children;
  assert.deepEqual(panel.vector.points.map(({x,y})=>[x,y]), [[20,35],[200,35],[200,135],[20,135]]);
  assert.deepEqual(stroke.vector.points.map(({x,y})=>[x,y]), [[30,220],[198,220]]);
  assert.deepEqual(stroke.vector.points[0].outgoing,{x:75,y:170});
  assert.equal(stroke.vector.stroke.opacity,.75);
  assert.equal(stroke.vector.stroke.cap,'round');
  assert.equal((await pdfFor(recovered)).subarray(0,5).toString(),'%PDF-');
  assert.deepEqual(errors,[]);
  console.log('Recovered editable vector fills and a dashed Bézier stroke, skipped a gradient, and exported through OpenNetPdf.');
} finally {
  await browser.close();
}
