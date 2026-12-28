// Run from the repository root after DocumentComparison/run-package.sh.
import assert from 'node:assert/strict';
import fs from 'node:fs';
import { chromium } from 'playwright';
import { readExperiments } from './report-experiments.mjs';

const [option, sourcePath, ...extra] = process.argv.slice(2);
assert(!option || (option === '--experiments' && sourcePath && !extra.length),
  'Usage: node package-report.mjs [--experiments path/to/combined/results.md]');
const experiments = option ? readExperiments(sourcePath) : undefined;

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
const packageName = 'OpenNetPDF ' + version + ' · ' + runtime;
const subtitle = packageName + ' · Linux x64';
const rule = 'Rows follow median time from lowest to highest. Equal values share rank within each column.';
const limitations = 'Readers defer different amounts of validation. OpenNetPDF uses full open. Managed allocation excludes native heaps, including PDFium’s native work. These small documents do not predict performance on large reports.';
const methods = 'Each adapter runs in its own process on one logical CPU. Compact opens and creation use 5 warmups and 31 timed calls. Image opens use 2 warmups and 7 timed calls. The shared host can affect small differences.';
const env = read('environment.txt');
const markdown = [];
const groupResults = new Map();
const pageHeader = category => '<header>OPENNETPDF &nbsp; / &nbsp; ' + category + ' <b>{{page}}</b></header>';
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
  groupResults.set(key, {rank: rows.findIndex(row => row.name === 'OpenNetPDF') + 1, total: rows.length});
  markdown.push('## '+title, description, result, table.join('\n'), note);
  pages.push('<section class="ranked">'+pageHeader('PACKAGE COMPARISON')+
    '<h1>'+title+'</h1><p>'+description+'</p><h2>'+escape(result)+'</h2>'+
    '<p><strong>#1 &nbsp; Lowest</strong> '+rule+'</p><div><table><thead><tr>'+
    header.map(s=>'<th scope="col">'+s+'</th>').join('')+'</tr></thead><tbody>'+body.join('')+
    '</tbody></table></div><aside>'+note+'</aside><p>'+methods+'</p><p>'+escape(env)+'</p><footer>'+escape(packageName)+'</footer></section>');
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
pages.push('<section class="modes">' + pageHeader('PACKAGE COMPARISON') +
  '<h1>' + modeTitle + '</h1><p>' + explanation + '</p><div>' + modeTable + '</div><aside>' + guidance +
  '</aside><p>' + methods + '</p><p>' + escape(env) + '</p><footer>' + escape(packageName) + '</footer></section>');
markdown.push('## ' + modeTitle, explanation, [headers, ['---','---','---:','---:'], ...modes]
  .map(row => '| ' + row.join(' | ') + ' |').join('\n'), guidance);
const findMode = (input, mode) => modes.find(row => row[0] === input && row[1] === mode)[2];
const rankText = key => {
  const {rank, total} = groupResults.get(key);
  assert(rank > 0);
  return rank + ' of ' + total;
};
const packageSummary = [
  'Provisional page geometry took ' + findMode('Vector', 'Preview') + ' ms for the vector PDF and ' +
    findMode('Image', 'Preview') + ' ms for the image PDF. Content validation is deferred.',
  'Full open took ' + findMode('Vector', 'Full open') + ' ms (vector) and ' + findMode('Image', 'Full open') +
    ' ms (image). OpenNetPDF ranked ' + rankText('compact') + ' on vector opens and ' + rankText('illustrated') +
    ' on image opens. Vector creation ranked ' + rankText('create') + '.'
];
const stageNote = 'These archived runs cover complete applications with different parsers, font choices and hosts. The specialized streaming writer and Native AOT host are outside the release packages.';
const parsePair = value => value.split(' / ').map(metric => Number(metric.replaceAll(',', '')));
const winsBoth = (group, row) => parsePair(row[1]).every((value, mode) =>
  group.rows.every(peer => parsePair(peer[1])[mode] >= value));
const clickFinding = (group, row, workload) => workload + ' Native AOT streaming ' +
  (winsBoth(group, row) ? 'led both scenarios at ' : 'recorded ') + row[1] + ' ms from click to save.';
const allocationReduction = experiments
  ? 100 * (1 - Number(experiments.direct[2].replaceAll(',', '')) / Number(experiments.framework[2].replaceAll(',', '')))
  : undefined;
const experimentSummary = experiments ? [
  clickFinding(experiments.groups[0], experiments.smallAot, 'Two-page'),
  clickFinding(experiments.groups[1], experiments.largeAot, 'At 1,000 pages,') +
    ' The managed writer produced ' + experiments.largeManaged[5] + ' B PDFs.',
  'For an existing 500 MB PDF, direct SQLite delivery reduced managed allocation from ' +
    experiments.framework[2] + ' B to ' + experiments.direct[2] + ' B (' +
    allocationReduction.toFixed(0) + '% lower) with similar save time.'
] : [];
const summaryList = lines => lines.map(line => '<p>' + escape(line) + '</p>').join('');
const pairing = 'Paired values show one HTML field first and ordered rows second.';
const title = 'OpenNetPDF performance';
pages.unshift('<section class="summary">' + pageHeader('SUMMARY') + '<h1>' + title +
  '</h1><p>' + escape(subtitle) + '</p><div class="summary-grid"><article><h2>Shipped NuGet package</h2>' +
  summaryList(packageSummary) + '</article>' + (experiments
    ? '<article class="research"><h2>Streaming experiments</h2>' + summaryList(experimentSummary) +
      '<p>' + pairing + '</p></article>'
    : '') + '</div><aside>Readers defer different amounts of work. Compare package rankings by workload.' +
    (experiments ? ' ' + stageNote : '') + '</aside><footer>' + escape(env) + '</footer></section>');
markdown.unshift('# ' + title, subtitle, '## Summary', '### Shipped NuGet package', ...packageSummary,
  ...(experiments ? ['### Streaming experiments', ...experimentSummary, pairing, stageNote] : []),
  rule, limitations, methods, env);

if (experiments) {
  const deliveryNote = 'The download test measures HTTP transport. It does not run a PDF writer.';
  const dbNote = 'Three verified saves per scenario. Managed bytes measure the handler. RSS growth is the increase in server resident memory. Fonts, trial marks and compression affect output sizes.';
  for (const {title, subtitle, header, rows, note} of experiments.groups) {
    const database = header.length === 6;
    const labels = database
      ? ['Implementation', 'Click to save · ms', 'Launch to save · ms', 'Managed · B', 'RSS gain · MiB', 'PDF · B']
      : header;
    const lead = subtitle + '. ' + note;
    const caveat = database ? pairing + ' Highlighted click times are lowest in both scenarios. ' + dbNote : deliveryNote;
    const ordered = database ? rows.toSorted((a, b) => parsePair(a[1])[0] - parsePair(b[1])[0]) : rows;
    const body = ordered.map(row => '<tr><th scope="row">' + escape(row[0]) + '</th>' +
      row.slice(1).map((value, index) => '<td' + (database && index === 0 && winsBoth({rows}, row)
        ? ' class="rank1"' : '') + '>' + escape(value) + '</td>').join('') + '</tr>').join('');
    pages.push('<section class="experiment">' + pageHeader('ARCHIVED EXPERIMENT') +
      '<h1>' + title + '</h1><p>' + lead + '</p><div><table><thead><tr>' +
      labels.map(label => '<th scope="col">' + escape(label) + '</th>').join('') +
      '</tr></thead><tbody>' + body + '</tbody></table></div><aside>' + caveat +
      '</aside><p>' + (database ? stageNote : 'This transport implementation is part of the SQLite browser sample.') +
      '</p><footer>Combined experiment · .NET 10 Release</footer></section>');
    markdown.push('## Archived experiment · ' + title, lead,
      [labels, labels.map(() => '---'), ...ordered].map(row => '| ' + row.join(' | ') + ' |').join('\n'),
      caveat, database ? stageNote : 'SQLite browser sample transport.');
  }
  markdown.push('Archived source SHA-256: `' + experiments.hash + '` (`combined/results.md`).');
}
const numberedPages = pages.map((section, index) => section.replace('{{page}}',
  String(index + 1).padStart(2, '0') + ' &nbsp; / &nbsp; ' + String(pages.length).padStart(2, '0')));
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
.summary-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,300px),1fr));gap:20px;margin-top:25px}
.summary-grid article{background:#edf4f8;border-top:4px solid #30748f;padding:6px 22px 14px}
.summary-grid article.research{background:#faf1e2;border-color:#8c622a}
.summary-grid h2{margin:16px 0}
.experiment table{font-size:13px;table-layout:fixed}
.experiment th,.experiment td{padding:5px 7px;text-align:right;overflow-wrap:anywhere}
.experiment th:first-child{text-align:left;width:24%}
.experiment th,.experiment td{white-space:normal}
@media print{section{margin:0;width:1100px;height:1030px;padding:42px 50px}body{background:white}div{overflow:visible}}`;
const html = '<!doctype html><html lang="en"><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"><title>OpenNetPDF performance</title><style>'+style+'</style><main>'+numberedPages.join('')+'</main></html>';
const browser = await chromium.launch();
try {
  const page = await browser.newPage({viewport:{width:1100,height:1030}});
  await page.emulateMedia({media:'print'});
  await page.setContent(html);
  await page.evaluate(() => {
    for (const section of document.querySelectorAll('section')) {
      const table = section.querySelector('table');
      if (section.scrollHeight > section.clientHeight || (table && table.offsetWidth > table.parentElement.clientWidth))
        throw Error('Overflow on '+section.querySelector('h1').innerText+' ('+section.scrollHeight+'/'+section.clientHeight+', '+table?.offsetWidth+'/'+table?.parentElement.clientWidth+')');
      if (!section.classList.contains('ranked')) continue;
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
