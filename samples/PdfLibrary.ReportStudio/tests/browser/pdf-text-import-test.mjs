import assert from 'node:assert/strict';
import {readFile} from 'node:fs/promises';
import {draftTemplate} from '../../template-design.mjs';
import {cmd,newItem} from '../../wwwroot/scene.js';

const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
const url = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
const width = 432, height = 360;
const blank = title => draftTemplate({title,pages:[{name:'Cover',width,height,layers:[]}]});
const line = (text,x,y,angle) => ({
  ...newItem('text',text,[cmd('rgb',[.1,.2,.3]),cmd('text',[0,0,height,22,120],text)]), x,y,rotation:angle
});

try {
  const page = await browser.newPage({viewport:{width:1440,height:960}});
  const errors = [];
  page.on('pageerror', error => errors.push(error.message));
  const button = name => page.getByRole('button',{name,exact:true});
  const source = blank('Original PDF');
  source.pages[0].items.push(line('North Channel',45,70,0),line('Survey results',45,97,0),line('Field notes',320,105,90));
  async function pdfFor(scene) {
    const result = await page.request.post(url + '/api/export',{data:scene});
    if (!result.ok()) assert.fail(await result.text());
    return result.body();
  }
  const original = await pdfFor(source);
  const blankPdf = await pdfFor(blank('No text'));
  await page.goto(url);
  await page.locator('html[data-folio-ready="true"]').waitFor({state:'attached'});
  const input = page.locator('#open-file');
  await input.setInputFiles({name:'layout.folio.json',mimeType:'application/json',buffer:Buffer.from(JSON.stringify(blank('Layout recovery')))});
  await page.getByRole('status').filter({hasText:/^Project opened$/}).waitFor();
  const viewer = page.getByRole('dialog',{name:'PDF viewer',exact:true});
  await input.setInputFiles({name:'blank.pdf',mimeType:'application/pdf',buffer:blankPdf});
  await viewer.getByRole('button',{name:'Import page text',exact:true}).click();
  await viewer.getByRole('status').filter({hasText:'This page has no selectable text to import.'}).waitFor();
  await viewer.getByRole('button',{name:'Close PDF viewer',exact:true}).click();
  await viewer.waitFor({state:'hidden'});

  await input.setInputFiles({name:'field-notes.pdf',mimeType:'application/pdf',buffer:original});
  await viewer.getByRole('button',{name:'Import page text',exact:true}).click();
  await viewer.waitFor({state:'hidden'});
  await page.getByRole('status').filter({hasText:'Imported 3 text runs'}).waitFor();
  const paper = page.locator('#paper');
  await paper.getByText('North Channel',{exact:true}).waitFor();
  await paper.getByText('Field notes',{exact:true}).waitFor();
  assert.equal(await paper.locator('.pdf-reference-overlay').count(),0);
  await button('Undo').click();
  await paper.getByText('North Channel',{exact:true}).waitFor({state:'detached'});
  await button('Redo').click();
  await paper.getByText('North Channel',{exact:true}).waitFor();

  await button('Edit group').click();
  await button('North Channel').click();
  const editor = page.getByRole('textbox',{name:'Text',exact:true});
  await editor.fill('South Channel');
  await editor.press('Tab');
  await paper.getByText('South Channel',{exact:true}).waitFor();
  const saved = page.waitForEvent('download');
  await button('Save project').click();
  const loaded = JSON.parse(await readFile(await (await saved).path(),'utf8'));
  const [group] = loaded.pages[0].items;
  assert.equal(group.children.length,3);
  const [first, , second] = group.children;
  assert.deepEqual([first.x,first.y,first.rotation,second.x,second.y,second.rotation],[45,70,0,320,105,90]);
  assert.equal(first.commands.find(command=>command.op==='text').text,'South Channel');
  await button('Field notes').click({modifiers:['Shift']});
  await button('Combine text lines').click();
  await page.getByRole('status').filter({hasText:'Choose consecutive text layers'}).waitFor();
  await button('Survey results').click();
  const fill = page.getByLabel('Fill', {exact: true});
  await fill.fill('#0a6659');
  await fill.press('Tab');
  await button('South Channel').click();
  await button('Survey results').click({modifiers:['Shift']});
  await button('Combine text lines').click();
  await page.getByRole('status').filter({hasText:'Text lines combined into one frame'}).waitFor();
  assert.equal(await editor.inputValue(),'South Channel\nSurvey results');
  assert.equal(await page.getByLabel('Leading (pt)').inputValue(), '27');
  await button('Undo').click();
  assert.equal(await page.locator('#nav-scroll').getByRole('button', {name:'Survey results',exact:true}).count(),1);
  await button('Redo').click();
  await editor.fill('South Channel\nField survey');
  await editor.press('Tab');
  await paper.getByText('Field survey',{exact:true}).waitFor();
  const pendingFrame = page.waitForEvent('download');
  await button('Save project').click();
  const merged = JSON.parse(await readFile(await (await pendingFrame).path(),'utf8'));
  const [frame, caption] = merged.pages[0].items[0].children;
  assert.equal(frame.kind, 'paragraph');
  assert.deepEqual(frame.textBlock.styles, [{start:14,end:26,font:0,color:0x0a6659}]);
  assert.deepEqual([frame.x + frame.textBlock.x, frame.y + frame.textBlock.baseline, frame.textBlock.leading], [45, 70, 27]);
  assert.equal(caption.rotation, 90);

  const exported = await pdfFor(merged);
  await input.setInputFiles({name:'rebuilt.pdf',mimeType:'application/pdf',buffer:exported});
  await viewer.getByText('Field survey',{exact:true}).waitFor();
  await viewer.getByText('Field notes',{exact:true}).waitFor();
  assert.deepEqual(errors,[]);
  console.log('Imported rotated PDF text, combined aligned lines into a native editable frame, and verified undo, editing, and PDF export.');
} finally {
  await browser.close();
}
