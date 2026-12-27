// Run from the repository root after DocumentComparison/run-package.sh.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import { chromium } from 'playwright';

const root = 'artifacts/preview-benchmark/';
const read = file => fs.readFileSync(root + file, 'utf8').trim();
const version = JSON.parse(read('packages.lock.json')).dependencies['net10.0'].OpenNetPdf.resolved;
const engines = ['npdf', 'pdfium', 'pdfpig', 'pdfsharp', 'itext', 'aspose', 'gembox', 'spire'];
const groups = [
  ['compact', 'Open a vector PDF', 'Open the two-page output from OpenNetPDF and read its page count.', 31],
  ['illustrated', 'Open an image PDF', 'Read the page count of a two-page image fixture. No page rendering is timed.', 7],
  ['create', 'Create a vector PDF', 'Write two US Letter pages to memory. Each contains 100 outlined rectangles.', 31]
];
const escape = s => s.replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('>', '&gt;');
const runtime = JSON.parse(read('npdf-create.json')).Runtime;
const subtitle = 'OpenNetPDF ' + version + ' · ' + runtime + ' · Linux x64';
const rule = 'Rows follow median time from lowest to highest. Equal values share rank within each column.';
const limitations = 'Readers defer different amounts of validation. OpenNetPDF uses full open. Managed allocation excludes native heaps, including PDFium’s native work. These small documents do not predict performance on large reports.';
const methods = 'Each adapter runs in its own process on one logical CPU. Compact opens and creation use 5 warmups and 31 timed calls. Image opens use 2 warmups and 7 timed calls. The shared host can affect small differences.';
const env = read('environment.txt');
let markdown = ['# Two-page PDF benchmarks', subtitle, rule, limitations, methods, env];
const pages = [];
function median(item, metric) {
  const values = item.Samples.map(s => s[metric]).sort((a,b) => a-b);
  assert(values.every(n => Number.isFinite(n) && n >= 0));
  return values[Math.floor(values.length/2)];
}
for (const [key, title, description, count] of groups) {
  const paths = engines.filter(id => key !== 'create' || id !== 'pdfium');
  const rows = paths.map(id => {
    const item = JSON.parse(read(id + '-' + key + '.json'));
    assert.equal(item.Runtime, runtime);
    assert.equal(item.Error, null, item.Name + ' failed: ' + item.Error);
    assert.equal(item.Samples.length, count);
    assert.equal(item.Workload, {compact:'open-compact', illustrated:'open-report', create:'create'}[key]);
    const metrics = [Number(median(item, 'Ms').toFixed(3)), median(item, 'AllocatedBytes')];
    if (key === 'create') metrics.push(item.Bytes);
    return {name:item.Name, version:id === 'npdf' ? version : item.Version, metrics};
  }).sort((a,b) => a.metrics[0] - b.metrics[0]);
  const columns = ['Median · ms', 'Managed · B'];
  if (key === 'create') columns.push('PDF · B');
  const header = ['Library', 'Version', ...columns];
  const table = ['| ' + header.join(' | ') + ' |', '|---|---|' + '---:|'.repeat(columns.length)];
  const body = rows.map(row => {
    const values = row.metrics.map((value,i) => value.toLocaleString('en-US', {minimumFractionDigits:i ? 0 : 3}));
    table.push('| ' + [row.name, row.version, ...values].join(' | ') + ' |');
    const cells = values.map((value,i) => {
      const rank = 1 + rows.filter(r => r.metrics[i] < row.metrics[i]).length;
      return '<td class="rank'+rank+'"><span>#'+rank+'</span>'+value+'</td>';
    });
    return '<tr><th scope="row">'+escape(row.name)+'</th><td>'+escape(row.version)+'</td>'+cells.join('')+'</tr>';
  });
  const note = key === 'create'
    ? 'PdfPig independently checks two pages and 100 subpaths per page on a warmup output. Writer defaults, metadata and evaluation marks affect size. PDFium participated only in reading.'
    : limitations;
  const result = 'Fastest median time: '+rows[0].name+' at '+rows[0].metrics[0].toFixed(3)+' ms.';
  markdown.push('## '+title, description, result, table.join('\n'), note);
  pages.push('<section><header>OPENNETPDF &nbsp; / &nbsp; BENCHMARKS <b>0'+(pages.length+1)+' &nbsp; / &nbsp; 04</b></header>'+
    '<h1>'+title+'</h1><p>'+description+'</p><h2>'+escape(result)+'</h2>'+
    '<p><strong>#1 &nbsp; Lowest</strong> '+rule+'</p><div><table><thead><tr>'+
    header.map(s=>'<th scope="col">'+s+'</th>').join('')+'</tr></thead><tbody>'+body.join('')+
    '</tbody></table></div><aside>'+note+'</aside><p>'+methods+'</p><p>'+escape(env)+'</p><footer>'+escape(subtitle)+'</footer></section>');
}
// The three workflows perform different amounts of work. Keep these timings unranked.
const modeTitle = 'OpenNetPDF · Deferred validation';
const explanation = 'Preview reads the page tree and geometry. Content errors can surface later. Preview + validate includes the initial preview and a full second pass on the same stream.';
const guidance = 'Use preview for page counts and layout. Open directly when you already need a full document. Each row is an independent measurement.';
const headers = ['Input', 'Workflow', 'Median · ms', 'Managed · B'];
const modes = [];
for (const [key, , , count] of groups.slice(0, 2)) {
  const direct = JSON.parse(read('npdf-' + key + '.json'));
  for (const [id, label] of [['npdf', 'Full open'], ['preview', 'Preview'], ['promote', 'Preview + validate']]) {
    const item = JSON.parse(read(id + '-' + key + '.json'));
    for (const field of ['Runtime', 'Version', 'Fixture', 'Bytes', 'Workload'])
      assert.equal(item[field], direct[field]);
    assert.equal(item.Error, null);
    assert.equal(item.Samples.length, count);
    modes.push([key === 'compact' ? 'Vector' : 'Image', label,
      median(item, 'Ms').toFixed(3), median(item, 'AllocatedBytes').toLocaleString('en-US')]);
  }
}
const modeTable = '<table><thead><tr>' + headers.map(h => '<th scope="col">' + h + '</th>').join('') +
  '</tr></thead><tbody>' + modes.map(row => '<tr><th scope="row">' + row[0] + '</th>' +
    row.slice(1).map(cell => '<td>' + cell + '</td>').join('') + '</tr>').join('') + '</tbody></table>';
pages.push('<section class="modes"><header>OPENNETPDF &nbsp; / &nbsp; BENCHMARKS <b>04 &nbsp; / &nbsp; 04</b></header>' +
  '<h1>' + modeTitle + '</h1><p>' + explanation + '</p><div>' + modeTable + '</div><aside>' + guidance +
  '</aside><p>' + methods + '</p><p>' + escape(env) + '</p><footer>' + escape(subtitle) + '</footer></section>');
markdown.push('## ' + modeTitle, explanation, [headers, ['---','---','---:','---:'], ...modes]
  .map(row => '| ' + row.join(' | ') + ' |').join('\n'), guidance);
markdown.push('## SHA-256', '~~~\n'+read('package.sha256')+'  OpenNetPdf.'+version+'.nupkg\n'+read('fixtures.sha256')+'\n~~~');
const style = `@page{size:1100px 1030px;margin:0}
*{box-sizing:border-box}body{font:17px/1.45 system-ui,sans-serif;margin:0;color:#15344a;background:#eef3f7}
section{margin:1rem auto;background:white;max-width:1100px;padding:4%;break-after:page}
header,footer{font-size:14px;letter-spacing:1px;font-weight:bold;border-top:4px solid #174159;padding:14px 0}
header b{float:right}h1{font: bold clamp(28px,5vw,47px) Georgia,serif;margin:22px 0 0}
h2{font-size:22px;margin:24px 0}p{margin:12px 0;color:#38576b}
div{overflow:auto}table{border-collapse:collapse;width:100%;font-size:16px;font-variant-numeric:tabular-nums}
th,td{text-align:right;padding:9px 13px;white-space:nowrap;border:1px solid white}
tr>*:first-child,tr>*:nth-child(2){text-align:left}tr:nth-child(even){background:#edf4f8}
thead{background:#16364a;color:white}strong,.rank1{background:#006553;color:white;font-weight:bold}
strong{margin-right:8px;padding:4px 10px;font-size:15px}span{float:left;font-size:14px;margin-right:16px}
aside{margin:25px 0 14px;border-left:4px solid #30748f;padding-left:16px}
footer{margin-top:24px;border-top:1px solid #7593a4}
@media print{section{margin:0;width:1100px;height:1030px;padding:42px 50px}body{background:white}div{overflow:visible}}`;
const html = '<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>Two-page PDF benchmarks</title><style>'+style+'</style><main>'+pages.join('')+'</main></html>';
const browser = await chromium.launch();
try {
  const page = await browser.newPage({viewport:{width:1100,height:1030}});
  await page.emulateMedia({media:'print'});
  await page.setContent(html);
  await page.evaluate(() => {
    for (const section of document.querySelectorAll('section')) {
      if (section.scrollHeight > section.clientHeight || section.querySelector('table').offsetWidth > section.querySelector('div').clientWidth)
        throw Error('Overflow on '+section.querySelector('h1').innerText);
      if (section.classList.contains('modes')) continue;
      const rows = [...section.querySelectorAll('tbody tr')];
      for (let i=2; i<rows[0].cells.length; i++) {
        const cells = rows.map(row=>row.cells[i]);
        const values = cells.map(cell=>Number(cell.lastChild.textContent.replaceAll(',','')));
        const sorted = [...values].sort((a,b)=>a-b);
        cells.forEach((cell,j)=>{
          const rank = sorted.indexOf(values[j])+1;
          if (cell.firstChild.textContent !== '#'+rank || cell.classList.contains('rank1') !== (rank===1))
            throw Error('Incorrect rank');
        });
      }
    }
  });
  await page.pdf({path:root+'comparison.pdf', printBackground:true, preferCSSPageSize:true, tagged:true});
  fs.writeFileSync(root+'index.html',html);
  fs.writeFileSync(root+'results.md',markdown.join('\n\n')+'\n');
} finally { await browser.close(); }
