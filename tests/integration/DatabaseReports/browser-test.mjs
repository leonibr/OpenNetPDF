import { createHash } from 'node:crypto';
import { chromium } from 'playwright';
import { spawn, spawnSync } from 'node:child_process';
import { mkdirSync, readFileSync, appendFileSync, statSync } from 'node:fs';
import { createInterface } from 'node:readline';
import { once } from 'node:events';
import { fileURLToPath } from 'node:url';
import assert from 'node:assert/strict';

process.chdir(fileURLToPath(new URL('../../../', import.meta.url)));
const dll = 'tests/integration/DatabaseReports/bin/Release/net10.0/DatabaseReports.dll';
const confirmation = process.env.REPORT_OUTPUT === 'confirmation';
const pages = Number(process.env.MATCH_PAGES ?? 1000);
assert.ok([1,2,4,10,20,1000].includes(pages));
const matched = !!process.env.MATCH_PAGES;
const folder = matched ? 'artifacts/combined/'+pages+(process.env.MATCH_SUFFIX ?? '') : confirmation ? 'artifacts/database/latency/confirmation' :
  process.env.REPORT_OUTPUT === 'ten' ? 'artifacts/database/ten' : 'artifacts/database';
mkdirSync(folder,{recursive:true});
const browser = await chromium.launch();
const verified = new Set();
const engines = process.argv.slice(2);
try {
  for (const engine of engines.length ? engines : ['opennetpdf','itext','pdfsharp','pdfpig','aspose','gembox','spire']) {
    for (const mode of ['single','rows']) {
      const startup = {};
      // Optional previous Linux worker runs out of process against this worktree's database.
      const control = engine === 'stream-before';
      const worker = control ? 'artifacts/database/latency/before/DatabaseReports.dll' :
        engine === 'stream-native' ? process.env.NATIVE_CONTROL_DLL : dll;
      assert.ok(worker, 'Set NATIVE_CONTROL_DLL to run the previous Linux benchmark');
      const variant = control ? 'stream-managed' : engine === 'stream-native' ? 'stream-s8' : engine;
      const aot = engine === 'stream-aot';
      const page = await browser.newPage();
      const env = {...process.env};
      if (pages !== 1000) env.REPORT_DATABASE = 'Data Source=artifacts/combined/'+pages+'.db;Pooling=False';
      const boot = performance.now();
      const child = spawn(aot ? 'artifacts/combined/aot/DatabaseReports' : 'dotnet',aot ? ['direct',mode] : [worker,variant,mode], {env,stdio:['ignore','pipe','pipe']});
      createInterface({input:child.stderr}).on('line', line => {
        const match = /Report preparation ([0-9.]+) ms, (\d+) managed bytes/.exec(line);
        if (match) Object.assign(startup,{setup:Number(match[1]),setupAllocated:Number(match[2])});
        else console.error(line);
      });
      const lines = createInterface({input:child.stdout});
      const exit = once(child,'exit');
      const address = Promise.race([once(lines,'line'),exit.then(()=>[])]);
      address.then(()=>{startup.boot = performance.now()-boot;});
      try {
        const [url] = await address;
        assert.ok(url,'Worker exited before binding');
        await page.goto(url);
        const rss = () => Number(readFileSync('/proc/'+child.pid+'/status','utf8').match(/VmRSS:\s+(\d+)/)[1])*1024;
        for (let request = 1; request <= (confirmation ? 4 : 1); request++) {
          const out = {engine,mode,...startup,request};
          let poll, rejectRequest, finish;
          const result = new Promise(resolve => { finish = resolve; });
          const onResponse = r => {
            if (r.url().endsWith('/report')) out.type = r.headers()['content-type'];
          };
          const onLine = line => {
            if (line.startsWith('FIRST')) {
              const [,firstRows,firstBytes,firstOutput] = line.split(' ').map(Number);
              Object.assign(out,{firstRows,firstBytes,firstOutput});
            }
            if (line.startsWith('ERROR')) rejectRequest?.(new Error(line));
            if (line.startsWith('RESULT')) {
              const [,rows,pages,input,layout,ready,total,allocated,bytes] = line.split(' ').map(Number);
              Object.assign(out,{rows,pages,input,layout,ready,total,allocated,bytes});
              finish();
            }
          };
          lines.on('line', onLine);
          try {
            const start = rss();
            out.idleRss = start;
            let peak = start;
            poll = setInterval(()=>{try {peak=Math.max(peak,rss());} catch {}},10);
            page.on('response',onResponse);
            const startTime = performance.now();
            const failed = new Promise((_,reject) => { rejectRequest = reject; });
            const [download] = await Promise.all([Promise.race([failed,page.waitForEvent('download',{timeout:180000})]),page.locator('a').click({noWaitAfter:true})]);
            out.downloadStart = performance.now()-startTime;
            assert.equal(out.type, 'application/pdf');
            assert.equal(download.suggestedFilename(),'inventory.pdf');
            const path = folder+'/'+engine+'-'+mode+'.pdf';
            await download.saveAs(path);
            out.elapsed = performance.now()-startTime;
            out.cold = performance.now()-boot;
            out.rssGrowth = Math.max(peak,rss())-start;
            clearInterval(poll);
            // The server may log RESULT after the browser saves the file.
            await Promise.race([result, failed, new Promise((_,reject) =>
              setTimeout(()=>reject(Error('Missing RESULT')),5000).unref())]);
            assert.equal(statSync(path).size,out.bytes);
            if (engine.startsWith('stream')) {
              out.firstPage = out.ready;
              delete out.ready;
              assert.equal(out.rows, mode === 'single' ? 1 : pages === 1000 ? 500 : pages);
              assert.equal(out.pages, pages);
              assert.equal(out.input, pages*3240);
              assert.equal(out.firstRows, 1);
              assert.ok(pages <= 2 ? out.firstBytes <= out.input : out.firstBytes < out.input);
              assert.ok(out.firstOutput < out.bytes);
            }
            // Repeated byte-identical benchmark downloads share one independent verification.
            out.sha256 = createHash('sha256').update(readFileSync(path)).digest('hex');
            if (!verified.has(out.sha256)) {
              const check = spawnSync('dotnet',[dll,'verify',path,String(pages)],{timeout:120000,encoding:'utf8'});
              if (check.status===0) verified.add(out.sha256);
              else out.failure = check.stderr?.slice(0,240) || check.error?.message || check.signal;
            }
            out.verified = verified.has(out.sha256);
          } catch(e) {
            out.failure ??= e.message.slice(0,240);
          } finally {
            clearInterval(poll);
            page.off('response', onResponse);
            lines.off('line', onLine);
            appendFileSync(folder+(matched ? '/matched.jsonl' : engine.startsWith('stream') ? '/stream.jsonl' : '/results.jsonl'),JSON.stringify(out)+'\n');
            console.log(out);
          }
          if (out.failure) break;
        }
      } finally {
        child.kill('SIGKILL');
        await exit;
        await page.close();
      }
    }
  }
} finally {await browser.close();}
