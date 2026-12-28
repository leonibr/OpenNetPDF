// Browser proof of overlap and cleanup, separate from all timing runs.
import { chromium } from 'playwright';
import { spawn } from 'node:child_process';
import { createInterface } from 'node:readline';
import { once } from 'node:events';
import { fileURLToPath } from 'node:url';
import { readdirSync, readlinkSync } from 'node:fs';
import assert from 'node:assert/strict';

process.chdir(fileURLToPath(new URL('../../../',import.meta.url)));
const browser = await chromium.launch();
try {
  for (const mode of ['single','rows']) for (const cancel of [false,true]) {
    const worker = process.env.COLD_HOST ? [process.env.COLD_HOST] :
      ['dotnet','tests/integration/DatabaseReports/bin/Release/net10.0/DatabaseReports.dll'];
    const child = spawn(worker[0],[...worker.slice(1),process.argv[2] ?? 'stream',mode],
      {env:{...process.env,REPORT_PROBE:'1'},stdio:['ignore','pipe','inherit']});
    const exit = once(child,'exit');
    const lines = createInterface({input:child.stdout});
    const address = once(lines,'line');
    const page = await browser.newPage();
    try {
      const [url] = await address;
      const log = [];
      const done = new Promise(resolve => lines.on('line',line => {
        log.push(line);
        if (/^(ERROR|RESULT)/.test(line)) resolve(line);
      }));
      await page.goto(url);
      const body = await page.evaluate(async cancel => {
        const controller = new AbortController();
        const response = await fetch('/report',{signal:controller.signal});
        const stream = response.body.getReader();
        const decode = new TextDecoder('latin1');
        let prefix = '', bytes = 0;
        while (bytes < 131072) {
          const read = await stream.read();
          if (read.done) throw Error('Unexpected EOF before first page');
          prefix += decode.decode(read.value);
          bytes += read.value.length;
          const page = prefix.search(/\/Type *\/Page(?=\s|\/)/);
          if (page<0 || prefix.indexOf('endstream\nendobj',page)<0) continue;
          if (!prefix.startsWith('%PDF-1.7')) throw Error('Bad header');
          const first = bytes;
          if (cancel) controller.abort();
          else {
            if (!(await fetch('/ack',{method:'POST'})).ok) throw Error('Missing acknowledgement');
            while (true) {
              const part = await stream.read();
              if (part.done) break;
              bytes += part.value.length;
            }
          }
          return {first,bytes};
        }
        throw Error('Missing first page');
      },cancel);
      const result = await Promise.race([done,new Promise((_,reject)=>
        setTimeout(()=>reject(Error('Server did not finish')),10000).unref())]);
      assert.match(log[0],/^FIRST 1 /);
      const [,,read,written] = log[0].split(' ').map(Number);
      assert.equal(body.first,written);
      assert.ok(read<3240000);
      if (cancel) assert.match(result,/CanceledException/);
      else {
        assert.match(result,/^RESULT /);
        assert.equal(body.bytes,Number(result.split(' ').at(-1)));
      }
      const fds = '/proc/'+child.pid+'/fd/';
      for (const fd of readdirSync(fds)) {
        let target;
        try {target = readlinkSync(fds+fd);} catch {continue;}
        assert.ok(!target.endsWith('/reports.db'),target);
      }
      console.log({mode,cancel,read,...body});
    } finally {
      child.kill('SIGKILL');
      await exit;
      await page.close();
    }
  }
} finally {await browser.close();}
