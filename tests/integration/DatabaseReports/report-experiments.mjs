import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { readFileSync } from 'node:fs';

export function readExperiments(path) {
  const source = readFileSync(path, 'utf8');
  const groups = [
    ['### 2 pages', 'SQLite to browser · Two pages', 'One HTML field / ordered rows', 7,
      'Two pages put all participating writers on the same report size, including free-mode GemBox.'],
    ['### 1,000 pages', 'SQLite to browser · 1,000 pages', 'One HTML field / 500 ordered rows', 7,
      'The large report contains 40,000 records. Only implementations that completed this workload appear here.'],
    ['## Existing 500 MB PDF from SQLite', 'Deliver an existing 500 MB PDF', 'Same SQLite BLOB and SHA-256', 4,
      'This transport test uses three downloads per path. The server reads an existing PDF and sends it to Chromium.']
  ].map(([heading, title, subtitle, width, note]) => {
    const section = source.split('\n' + heading + '\n')[1]?.split(/^#/m)[0];
    const table = section?.split('\n').filter(line => line.startsWith('|')).map(line =>
      line.split('|').slice(1, -1).map(cell => cell.trim()));
    assert(table?.length > 3, 'Missing experiment table under ' + heading);
    const [header, , ...rows] = table;
    assert([header, ...rows].every(row => row.length === width), heading);
    assert.equal(new Set(rows.map(row => row[0])).size, rows.length);
    for (const row of rows) {
      if (width === 7) {
        assert.equal(row[1], '3 / 3', row[0]);
        row.splice(1, 1);
      }
      assert(row.slice(1).every(cell =>
        (width === 7 ? /^[\d,.]+ \/ [\d,.]+$/ : /^[\d,.]+$/).test(cell)), row[0]);
    }
    if (width === 7) header.splice(1, 1);
    return {title, subtitle, header, rows, note};
  });
  const find = (group, name) => {
    const row = groups[group].rows.find(row => row[0] === name);
    assert(row, 'Missing experiment row ' + name);
    return row;
  };
  return {
    groups,
    hash: createHash('sha256').update(source).digest('hex'),
    smallAot: find(0, 'OpenNetPDF streaming AOT'),
    largeAot: find(1, 'OpenNetPDF streaming AOT'),
    largeManaged: find(1, 'OpenNetPDF managed writer'),
    framework: find(2, 'framework'),
    direct: find(2, 'direct'),
  };
}
