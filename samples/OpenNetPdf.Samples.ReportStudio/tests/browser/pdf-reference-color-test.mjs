import assert from 'node:assert/strict';
import {mkdir, readFile} from 'node:fs/promises';
import {join} from 'node:path';
import {draftTemplate} from '../../template-design.mjs';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const output = process.env.STUDIO_TEST_OUTPUT || 'artifacts/report-studio';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const rectangle = (name, x, y, width, height, color) => ({kind: 'rectangle',name,x,y,width,height,color});
const draft = (title, layers) => draftTemplate({title,pages:[{name:'Cover',width:432,height:360,layers}]});

try {
  const page = await browser.newPage({viewport:{width:1440,height:960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button',{name,exact:true});
  const source = draft('Original palette', [
    rectangle('Deep teal',0,0,216,360,'#16586F'), rectangle('Terracotta',216,0,216,360,'#C35236')
  ]);
  const result = await page.request.post(url + '/api/export', {data:source});
  if (!result.ok()) assert.fail(await result.text());
  const target = draft('Palette study', [
    rectangle('Editable plate',50,55,180,80,'#557799'),
    {kind:'text',name:'Editable heading',x:50,y:160,width:320,height:50,size:25,parts:['Palette study'],color:'#334455'}
  ]);
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state:'attached'});
  const input = page.locator('#open-file');
  await input.setInputFiles({name:'palette-study.folio.json',mimeType:'application/json',buffer:Buffer.from(JSON.stringify(target))});
  await page.getByRole('status').filter({hasText:/^Project opened$/}).waitFor();
  await input.setInputFiles({name:'original-palette.pdf',mimeType:'application/pdf',buffer:await result.body()});
  await button('Use as canvas reference').click();
  const bar = page.getByRole('region',{name:'PDF tracing reference',exact:true});
  await bar.getByText('original-palette.pdf · Page 1',{exact:true}).waitFor();
  await button('Layers').click();
  await button('Editable plate').click();
  await bar.getByRole('button',{name:'Pick color',exact:true}).click();
  const sampler = page.getByRole('dialog',{name:'Pick reference color',exact:true});
  const hex = sampler.getByRole('textbox',{name:'Hex color',exact:true});
  await hex.waitFor();
  const preview = sampler.getByRole('img',{name:'PDF reference preview',exact:true});
  const box = await preview.boundingBox();
  assert.ok(box);
  const awaitHex = expected => page.waitForFunction(color =>
    document.querySelector('#pdf-color-sampler input[readonly]')?.value === color, expected);
  await preview.click({position: {x: box.width * .25, y: box.height * .25}});
  await awaitHex('#16586F');
  await mkdir(output, {recursive:true});
  await page.screenshot({path:join(output,'pdf-reference-color.png')});
  await sampler.getByRole('button',{name:'Apply to selection',exact:true}).click();
  await sampler.waitFor({state:'hidden'});
  const fill = page.getByLabel('Path fill',{exact:true});
  assert.equal(await fill.inputValue(),'#16586f');
  const awaitFill = expected => page.waitForFunction(color => {
    const labels = [...document.querySelectorAll('folio-path-appearance label')];
    const label = labels.find(node => node.textContent.trim() === 'Path fill');
    return label?.querySelector('input')?.value === color;
  }, expected);
  await button('Undo').click();
  await awaitFill('#557799');
  await button('Redo').click();
  await awaitFill('#16586f');
  await bar.getByRole('button',{name:'Pick color',exact:true}).click();
  await hex.waitFor();
  await page.keyboard.press('Escape');
  await sampler.waitFor({state:'hidden'});
  assert.equal(await fill.inputValue(),'#16586f');

  await button('Editable heading').click();
  await bar.getByRole('button',{name:'Pick color',exact:true}).click();
  const x = sampler.getByRole('spinbutton',{name:'Image X (px)',exact:true});
  await x.waitFor();
  await x.fill(String(Number(await x.getAttribute('max')) - 15));
  await sampler.getByRole('spinbutton',{name:'Image Y (px)',exact:true}).fill('40');
  await awaitHex('#C35236');
  await sampler.getByRole('button',{name:'Apply to selection',exact:true}).click();
  await sampler.waitFor({state:'hidden'});

  const saved = page.waitForEvent('download');
  await button('Save project').click();
  const project = JSON.parse(await readFile(await (await saved).path(),'utf8'));
  const heading = project.pages[0].items.find(item=>item.name==='Editable heading');
  assert.equal(heading.textBlock.color,0xc35236);
  assert.equal(project.pages[0].items.find(item=>item.name==='Editable plate').vector.color,'#16586f');
  const exported = await page.request.post(url + '/api/export',{data:project});
  assert.ok(exported.ok());
  assert.equal((await exported.body()).subarray(0,5).toString(),'%PDF-');
  assert.deepEqual(errors,[]);
  console.log('Sampled unblended PDF colors with pointer and keyboard controls, applied them to editable artwork, and exported through OpenNetPdf.');
} finally {
  await browser.close();
}
