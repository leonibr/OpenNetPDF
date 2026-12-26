import {tableLimits, tableText} from './data-values.js';

export async function readCsvFile(file: File) {
  if (file.size > 1_500_000) throw Error('Choose a CSV file under 1.5 MB.');
  return parseCsv(await file.text());
}

export function parseCsv(input: string) {
  const text = input.replace(/^\ufeff/, '').replace(/\r\n?/g, '\n');
  const rows: string[][] = [];
  let row: string[] = [];
  let field = '', quoted = false, closed = false;
  function finishField() {
    const value = field.normalize('NFC');
    if (row.length >= tableLimits.columns || !tableText(value))
      throw Error('CSV supports up to 12 columns and 300 characters per cell.');
    row.push(value);
    field = '';
    closed = false;
  }
  function finishRow() {
    finishField();
    if (rows.length >= tableLimits.rows + 1) throw Error('CSV supports up to 300 data rows.');
    rows.push(row);
    row = [];
  }
  for (let index = 0; index < text.length; index++) {
    const char = text[index];
    if (quoted) {
      if (char !== '"') field += char;
      else if (text[index + 1] === '"') {field += '"'; index++;}
      else {quoted = false; closed = true;}
    } else if (char === ',') finishField();
    else if (char === '\n') finishRow();
    else if (char === '"' && !field && !closed) quoted = true;
    else if (closed || char === '"') throw Error('CSV contains a misplaced quotation mark.');
    else field += char;
    if (field.length > tableLimits.cell * 2) throw Error('A CSV cell exceeds the character limit.');
  }
  if (quoted) throw Error('CSV ends inside a quoted cell.');
  if (field || closed || row.length || !text.endsWith('\n')) finishRow();
  if (!rows[0]?.some(Boolean)) throw Error('The first CSV row must contain column headers.');
  if (rows.slice(1).some(row => row.length !== rows[0].length))
    throw Error('Each CSV row must have the same number of columns as the header.');
  return rows;
}
