import assert from 'node:assert/strict';
import {randomUUID} from 'node:crypto';
import {readFile} from 'node:fs/promises';
import {draftTemplate} from '../../template-design.mjs';
import {photoUrl} from '../../wwwroot/image-source.js';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const width = 432, height = 360;
const draft = (title, layers = []) => draftTemplate({title,pages:[{name:'Cover',width,height,layers}]});

try {
  const page = await browser.newPage({viewport:{width:1440,height:960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button',{name,exact:true});
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state:'attached'});
  const photoBytes = await page.evaluate(() => {
    const canvas = document.createElement('canvas');
    canvas.width = 180;
    canvas.height = 120;
    const context = canvas.getContext('2d');
    context.fillStyle = '#BD5837';
    context.fillRect(0,0,180,120);
    return canvas.toDataURL('image/png').split(',')[1];
  });
  const source = draft('Photo source', [
    {kind:'image',name:'Cropped panorama',x:20,y:35,width:180,height:90,asset:'solar'},
    {kind:'image',name:'Inset photo',x:286,y:180,width:110,height:76,asset:'crops'},
    {kind:'rectangle',name:'Artwork over photo',x:80,y:55,width:58,height:42,color:'#0074d9'}
  ]);
  const key = 'upload-' + randomUUID();
  source.images[key] = photoBytes;
  source.pages[0].items[0].commands.find(command=>command.op==='image').text = key;

  async function pdfFor(scene) {
    const reply = await page.request.post(url+'/api/export',{data:scene});
    if (!reply.ok()) assert.fail(await reply.text());
    return reply.body();
  }
  const bytes = await pdfFor(source);
  const input = page.locator('#open-file');
  await input.setInputFiles({name:'target.folio.json',mimeType:'application/json',
    buffer:Buffer.from(JSON.stringify(draft('Recovered photos')))});
  await page.getByRole('status').filter({hasText:/^Project opened$/}).waitFor();
  const viewer = page.getByRole('dialog',{name:'PDF viewer',exact:true});
  await input.setInputFiles({name:'photo-layout.pdf',mimeType:'application/pdf',buffer:bytes});
  await viewer.getByRole('button',{name:'Import page photos',exact:true}).click();
  await viewer.waitFor({state:'hidden'});
  await page.getByRole('status').filter({hasText:/^Imported 2 photos$/}).waitFor();
  const paper = page.locator('#paper');
  assert.equal(await paper.locator('image').count(),2);
  await button('Undo').click();
  assert.equal(await paper.locator('image').count(),0);
  await button('Redo').click();
  const saved = page.waitForEvent('download');
  await button('Save project').click();
  const recovered = JSON.parse(await readFile(await (await saved).path(),'utf8'));
  const photos = recovered.pages[0].items[0].children;
  assert.deepEqual(photos.map(item=>item.commands[0].values),[[20,235,180,90],[286,104,110,76]]);
  assert.equal(Object.keys(recovered.images).length,2);
  const asset = photoUrl(recovered.images, photos[0].commands[0].text);
  const color = await page.evaluate(async url => {
    const image = new Image();
    image.src = url;
    await image.decode();
    const canvas = document.createElement('canvas');
    canvas.width = image.naturalWidth;
    canvas.height = image.naturalHeight;
    const context = canvas.getContext('2d');
    context.drawImage(image,0,0);
    return Array.from(context.getImageData(Math.floor(canvas.width / 2), Math.floor(canvas.height / 2),1,1).data);
  },asset);
  assert.ok(color[0] > 175 && color[1] < 105 && color[2] < 75, JSON.stringify(color));
  assert.equal((await pdfFor(recovered)).subarray(0,5).toString(),'%PDF-');
  await input.setInputFiles({name:'photos.folio.json',mimeType:'application/json',buffer:Buffer.from(JSON.stringify(recovered))});
  await page.getByRole('status').filter({hasText:/^Project opened$/}).waitFor();
  assert.equal(await paper.locator('image').count(),2);
  assert.deepEqual(errors,[]);
  console.log('Recovered two individually editable PDF photos with their clips and positions, excluding overlaid artwork.');
} finally {
  await browser.close();
}
