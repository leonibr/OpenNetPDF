import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { createHash } from 'node:crypto';
import { once } from 'node:events';
import { appendFileSync, readFileSync, writeFileSync } from 'node:fs';
import { createInterface } from 'node:readline';
import { fileURLToPath } from 'node:url';
import { chromium } from 'playwright';

process.chdir(fileURLToPath(new URL('../../../', import.meta.url)));
const next = process.env.AOT_ROUNDS === 'final';
const dir = 'artifacts/database/cold'+(next ? '/next' : '');
const control = 'tests/integration/DatabaseReports/bin/Release/net10.0/DatabaseReports';
const config = JSON.parse(readFileSync(control+'.runtimeconfig.json'));
config.runtimeOptions.rollForward = 'Disable';
for (const framework of config.runtimeOptions.frameworks) framework.version = '10.0.14';
const runtime = dir+'/pinned.runtimeconfig.json';
writeFileSync(runtime, JSON.stringify(config));
const cases = next ? [
  [29,'../aot','direct'], [37,'final','direct']
] : [
  [0,'control','stream-managed'], [21,'jit','slim'], [22,'jit','empty'],
  [23,'jit','direct'], [24,'jit','direct'], [25,'r2r','slim'], [26,'r2r','direct'],
  [27,'aot','slim'], [28,'aot','empty'], [29,'aot','direct'], [30,'size','direct']
];
const selected = process.argv.slice(2).map(Number);
const variants = cases.filter(([id]) => !selected.length || selected.includes(id));
assert.ok(variants.length);
const output = next ? dir+'/final.jsonl' : dir+(selected.length ? '/confirm.jsonl' : '/screen.jsonl');
writeFileSync(output,'');
const browser = await chromium.launch();
async function run([id,build,host], mode, block) {
  const page = await browser.newPage();
  const out = {id, build, host, mode, block};
  page.on('response', r => {
    if (r.url().endsWith('/report')) out.type = r.headers()['content-type'];
  });
  const app = id === 0 ? control : dir+'/'+build+'/DatabaseReports';
  const [exe,...args] = id >= 27 ? [app] : ['dotnet','exec','--runtimeconfig',runtime,app+'.dll'];
  const env = {...process.env, REPORT_PROBE:'0', DOTNET_TieredPGO:id === 24 ? '0' : '1'};
  const start = performance.now();
  const child = spawn(exe,[...args,host,mode],{env,stdio:['ignore','pipe','pipe']});
  const exit = once(child,'exit');
  const lines = createInterface({input:child.stdout});
  createInterface({input:child.stderr}).on('line', line => {
    const match = /Report preparation ([0-9.]+) ms, (\d+) managed bytes/.exec(line);
    if (match) Object.assign(out,{setup:+match[1],setupAllocated:+match[2]});
    else console.error(line);
  });
  let timer;
  try {
    const [url] = await Promise.race([once(lines,'line'),exit.then(()=>[])]);
    out.boot = performance.now()-start;
    assert.ok(url,'worker failed to bind');
    lines.on('line', line => {
      const [, ...values] = line.split(' ').map(Number);
      if (line.startsWith('FIRST ')) [out.firstRows,out.firstBytes,out.firstOutput] = values;
      if (line.startsWith('RESULT ')) {
        [out.rows,out.pages,out.input,out.layout,out.firstPage,out.total,out.allocated,out.bytes] = values;
      }
    });
    await page.goto(url);
    out.navigation = performance.now()-start;
    const rss = () => +readFileSync('/proc/'+child.pid+'/status','utf8').match(/VmRSS:\s+(\d+)/)[1]*1024;
    let peak = out.idleRss = rss();
    timer = setInterval(()=>{ if (child.exitCode === null) peak = Math.max(peak,rss()); },5);
    const click = performance.now();
    const [download] = await Promise.all([page.waitForEvent('download'),page.locator('a').click({noWaitAfter:true})]);
    out.downloadStart = performance.now()-click;
    const path = dir+'/'+id+'-'+mode+'.pdf';
    await download.saveAs(path);
    const saved = performance.now();
    out.elapsed = saved-click;
    out.cold = saved-start;
    clearInterval(timer);
    out.rssGrowth = Math.max(peak,rss())-out.idleRss;
    assert.equal(out.type,'application/pdf');
    assert.equal(download.suggestedFilename(),'inventory.pdf');
    assert.equal(out.rows,mode === 'single' ? 1 : 500);
    assert.equal(out.pages,1000);
    assert.equal(out.input,3240000);
    assert.equal(out.firstRows,1);
    assert.ok(out.firstBytes < out.input && out.firstOutput < out.bytes);
    const pdf = readFileSync(path);
    assert.equal(pdf.length,out.bytes);
    out.sha256 = createHash('sha256').update(pdf).digest('hex');
    assert.equal(out.sha256,'3e884aa1472694321e59daa0fc1c8732196a1f190974c82949f13b61e31d6aab');
    appendFileSync(output,JSON.stringify(out)+'\n');
    console.log(block,id,mode,...[out.boot,out.elapsed,out.cold].map(Math.round));
  } finally {
    clearInterval(timer);
    child.kill();
    await Promise.all([exit,page.close()]);
  }
}
try {
  for (let block=0; block<(next ? 15 : selected.length ? 7 : 3); block++) {
    const shift = Math.floor(block/2)*5 % variants.length;
    const order = variants.slice(shift).concat(variants.slice(0,shift));
    if (block%2) order.reverse();
    for (const variant of order)
      for (const mode of block%2 ? ['rows','single'] : ['single','rows'])
        await run(variant,mode,block);
  }
} finally { await browser.close(); }
