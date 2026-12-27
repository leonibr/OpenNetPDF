// Render the full matched run from DocumentComparison/summary.py.
import { chromium } from 'playwright';
import fs from 'node:fs';
import assert from 'node:assert/strict';

const root = 'artifacts/combined/';
function tables(path) {
  return fs.readFileSync(path, 'utf8').match(/(?:^\|.*\n)+/gm).map(block =>
    block.trim().split('\n').slice(2).map(line => line.split('|').slice(1,-1).map(x => x.trim())));
}
const [times, bytes, two, four, twenty, thousand, delivery] = tables(root+'results.md');
assert(delivery && times.every(row => row.length === 7), 'Include both excerpt and SQLite transport runs.');
const escape = text => text.replaceAll('&','&amp;').replaceAll('<','&lt;').replaceAll('>','&gt;');
function number(value) {
  if (['Rejected','—'].includes(value)) return Infinity;
  assert(/^[\d,]+(\.\d+)?$/.test(value), value);
  return Number(value.replaceAll(',',''));
}
function table(title, labels, rows) {
  const ordered = rows.toSorted((a,b) => number(a[1])-number(b[1]));
  const body = ordered.map(([name,...values]) => {
    assert.equal(values.length, labels.length);
    const cells = values.map((value,i) => {
      const current = number(value);
      if (!Number.isFinite(current)) return '<td class="missing">'+value+'</td>';
      const rank = 1 + rows.filter(row => number(row[i+1]) < current).length;
      return '<td class="r'+rank+'"><span>#'+rank+'</span>'+value+'</td>';
    });
    return '<tr><th>'+escape(name)+'</th>'+cells.join('')+'</tr>';
  });
  return '<h2>'+title+'</h2><table><thead><tr><th>Implementation</th>'+
    labels.map(x => '<th>'+x+'</th>').join('')+'</tr></thead><tbody>'+body.join('')+'</tbody></table>';
}
function database(source, pages, mode) {
  const name = mode ? (pages === 1000 ? '500 ordered rows' : pages+' ordered rows') : 'One HTML field';
  return table(pages.toLocaleString('en-US')+' pages &nbsp; / &nbsp; '+name,
    ['Click to save · ms','Launch to save · ms','Managed · B','RSS gain · MiB','PDF · B'],
    source.map(([label,runs,...values]) => {
      assert.equal(runs, '3 / 3');
      return [label,...values.map(pair => pair.split(' / ')[mode])];
    }));
}
const pages = [];
function page(category, title, lead, content, note) {
  pages.push('<section><header>OPENNETPDF &nbsp; / &nbsp; PERFORMANCE REVIEW <b>'+category+'</b></header>'+
    '<h1>'+title+'</h1><p>'+lead+'</p><div class="key"><strong>#1 &nbsp; Lowest value</strong>'+
    'Ranks apply to each column independently. Ties share rank. Rows follow the first metric, lowest to highest.</div>'+
    content+'<aside>'+note+'</aside><footer>LINUX x64 &nbsp; / &nbsp; .NET 10 RELEASE &nbsp; / &nbsp; MEDIANS'+
    '<b>0'+(pages.length+1)+'</b></footer></section>');
}
const dbNote = 'Three verified browser saves per cell. Managed bytes cover the handler. RSS gain is the increase in server resident memory sampled every 10 ms. Short peaks may be missed. Fonts, trial marks and compression affect file size.';
page('SQLITE TO BROWSER','Generating 1,000 pages',
  'The same 40,000 records arrive in one HTML field or in 500 rows. Each row fills two pages with a header and a numbered footer.',
  database(thousand,1000,0)+database(thousand,1000,1),
  'The streaming paths use a limited ASCII parser, a prepared font and direct writes. The AOT host is smaller. Other paths share AngleSharp and temporary files. These rankings compare complete pipelines. '+dbNote);
page('MATCHED EDITIONS','Two pages across all writers',
  'Two pages fit the free GemBox edition. Each implementation prints 80 records. The browser checks the filename, content type, size, page count and record order.',
  database(two,2,0)+database(two,2,1), dbNote);
for (const mode of [0,1]) {
  page('MATCHED EDITIONS', mode ? 'One database row per page' : 'One HTML field per report',
    'Aspose completed the four-page trial and Spire completed the twenty-page trial. Each group ranks only the implementations tested at that page count.',
    database(four,4,mode)+database(twenty,20,mode), dbNote);
}
const fixtures = ['Compact · 2 pp','Images · 2 pp','Excerpt · 2 pp','Report · 3 pp','500 MB'];
page('DOCUMENT ACCESS','Opening existing PDFs',
  'Open and page count only. Preview returns geometry with validation pending. Strict validates immediately. Readers vary in how much work they defer.',
  table('Warm time · milliseconds', fixtures, times.map(row => row.slice(0,6)))+
  table('Managed allocation · bytes', fixtures, bytes.map(row => row.slice(0,6))),
  'The strict PDFsharp excerpt was retested after the metadata fix. Other cells retain the original run. Rejected files receive no rank. Native heap allocations are excluded, including PDFium’s native work. Sample counts are 31 compact, 7 image or report and 5 large opens.');
page('CREATE &amp; DELIVER','Creation and download',
  'The first test builds a two-page vector PDF. The second sends an existing 500 MB PDF from SQLite to the browser. Each table ranks a separate operation.',
  table('Two Letter pages · 100 rectangles per page', ['Create · ms','Managed · B','PDF · B'],
    times.filter(row => row[6] !== '—').map(row => [row[0],row[6],...bytes.find(x=>x[0]===row[0]).slice(6)]))+
  table('500 MB SQLite download · identical bytes', ['Save · ms','Managed · B','RSS gain · MiB'],delivery),
  'Creation uses 31 warm samples. File sizes include writer defaults and metadata. The transport test uses three downloads per path with matching hashes. Small timing differences on this shared machine may reflect scheduling.');
if (process.argv[2]) {
  const [data] = tables(process.argv[2]);
  const groups = [...new Set(data.map(row => row[0]))];
  page('NATIVE PACKAGE LAB','A native engine inside a JIT app',
    'An ordinary .NET process loads a Linux x64 shared library from NuGet. The other hosts run the same code as managed JIT or as a fully native application.',
    groups.map(group => table(escape(group),['Launch to result · ms','First call · ms','Warm · ms','Managed · B','RSS · MiB'],
      data.filter(row => row[0] === group).map(r => [r[1],r[2],r[3],r[4],r[7],r[8]]))).join(''),
    'Five fresh launches and 25 warm calls per implementation and task. Managed allocation includes both runtimes. RSS is the warm resident snapshot. Opens include first-page details and metadata. Creation writes to disk. Timings are separate from the document access tests.');
}

const style = `@page{size:1200px 1180px;margin:0}
*{box-sizing:border-box}body{margin:0;color:#152c42;font:16px Arial,sans-serif}
section{position:relative;width:1200px;height:1180px;padding:42px 54px;break-after:page}
header,footer{display:flex;justify-content:space-between;font:bold 13px Arial;letter-spacing:2px;color:#34526f}
header{border-top:5px solid #163958;padding-top:14px}footer{position:absolute;bottom:30px;left:54px;right:54px;border-top:1px solid #abc;padding-top:12px}
h1{font: bold 44px Georgia,serif;letter-spacing:-1px;margin:22px 0 8px}p,aside{line-height:1.45;color:#41566a;margin:0}
.key{display:flex;align-items:center;gap:16px;margin:17px 0;font-size:15px}strong,.r1{background:#006654;color:white;font-weight:bold}strong{padding:6px 12px;border-radius:4px}
h2{font-size:20px;margin:22px 0 9px}table{border-collapse:collapse;width:100%;font-size:14px;font-variant-numeric:tabular-nums;white-space:nowrap}
th,td{text-align:right;padding:5px 10px;border-bottom:1px solid #dce5ea;border-right:2px solid white}th:first-child{text-align:left;width:24%}
thead{background:#183851;color:white}tbody tr:nth-child(even){background:#f2f6fa}
td span{float:left;font-size:12px;color:#536b7d;margin-right:9px}.r1 span{color:white}.missing{color:#627384}
aside{margin-top:22px;border-left:4px solid #89a3bf;padding-left:14px;font-size:15px}`;
const browser = await chromium.launch();
try {
  const doc = await browser.newPage({ viewport: { width:1200, height:1180 } });
  await doc.setContent('<style>'+style+'</style>'+pages.join(''));
  await doc.evaluate(() => {
    for (const section of document.querySelectorAll('section')) {
      const footer = section.querySelector('footer').getBoundingClientRect();
      if (section.querySelector('aside').getBoundingClientRect().bottom > footer.top-6)
        throw Error(section.querySelector('h1').textContent+' overflows');
      for (const table of section.querySelectorAll('table')) {
        if (table.getBoundingClientRect().right > footer.right+1) throw Error('Wide table');
        const rows = [...table.tBodies[0].rows];
        for (let i=1; i<rows[0].cells.length; i++) {
          const cells = rows.map(row => row.cells[i]);
          const values = cells.map(cell => Number(cell.lastChild.textContent.replaceAll(',','')));
          const sorted = values.filter(Number.isFinite).sort((a,b) => a-b);
          cells.forEach((cell,j) => {
            const rank = sorted.indexOf(values[j])+1;
            if (cell.classList.contains('r1') !== (rank===1) ||
                (rank && cell.firstChild.textContent !== '#'+rank)) throw Error('Rank mismatch');
          });
        }
      }
    }
  });
  await doc.pdf({path:root+'comparison.pdf', printBackground:true, preferCSSPageSize:true, tagged:true});
  console.log(pages.length, 'pages checked');
} finally {
  await browser.close();
}
