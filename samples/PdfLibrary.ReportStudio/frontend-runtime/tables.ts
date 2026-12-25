import {tableLimits, tableText} from './data-values.js';
import {tableBindings, tableFrames} from './table-links.js';
import {drawingHeight, walkItems} from './graphics.js';
import {cmd, rectCommands} from './scene.js';
import {createFieldFormatter, validFieldFormat} from './field-format.js';
import {printTableRows, tableGroupColumn, tableGroupKey, tableGroupSubtotals, validTablePrintView} from './table-print-view.js';
import {tableHighlightMatcher, validTableHighlights} from './table-highlights.js';
import {layoutFrame} from './text-layout.js';
import {evaluateTableCalculations, tableSourceClosure, validTableCalculation} from './table-calculations.js';
import {cellReading} from './reading-order.js';

import type {DataField} from './data-text.js';
import type {PhotoCommand} from './photo-model.js';
import type {Rect, SceneLayer, ScenePage, TableReadingCell, TextAlignment} from './scene-model.js';
import type {Table} from './table-model.js';
import type {TemplateInput} from './template-data.js';
import type {TableFrameEntry} from './table-links.js';

type TableReport = {
  pages: ScenePage[]; masters?: ScenePage[]; graphics?: ScenePage[]; tables: Record<string, Table>;
  templateInputs?: TemplateInput[]; storyFields?: Readonly<Record<string, DataField[]>>;
};
type Formatter = ReturnType<typeof createFieldFormatter>;
type ComposedRow = {
  cells: ReturnType<typeof layoutFrame>[];
  styles?: ReturnType<NonNullable<ReturnType<typeof tableHighlightMatcher>>> | null;
  height: number;
};
type CellSlot = {left: number; width: number; index?: number};
type TableLayout = {commands: PhotoCommand[]; next: number; tableReading?: TableReadingCell[][]};

export {newColumn, newTable, parseTsv, tableText} from './data-values.js';

const q = (number: number) => Number(number.toFixed(6));
const rgb = (hex: string) => (hex.slice(1).match(/.{2}/g) ?? []).map(channel => q(parseInt(channel,16) / 255));
const memo = new WeakMap<Table, {signature: string; items: SceneLayer[]}>();
export {tableLimits, tableBindings, tableFrames};

export function ensureColumnIds(table: {columns: {id?: string | null}[]}) {
  for (const column of table.columns) column.id ??= crypto.randomUUID();
}

export function reflowTables(scene: TableReport, visibleOnly?: ReadonlySet<string>) {
  const byTable = new Map<string, TableFrameEntry[]>();
  for (const entry of tableFrames(scene)) {
    const {tableId} = entry.frame;
    if (!entry.visible && visibleOnly?.has(tableId)) continue;
    const frames = byTable.get(tableId) ?? [];
    frames.push(entry);
    byTable.set(tableId, frames);
  }
  const linkedTables = new Set<string>();
  for (const input of scene.templateInputs ?? []) linkedTables.add(input.tableId);
  for (const page of scene.pages) {
    if (page.visibilityRule) linkedTables.add(page.visibilityRule.tableId);
  }
  for (const owner of [...scene.pages, ...(scene.masters ?? []), ...(scene.graphics ?? [])])
    for (const item of walkItems(owner.items))
      for (const binding of tableBindings(item, scene.storyFields)) linkedTables.add(binding.tableId);
  const retained = tableSourceClosure([...byTable.keys(), ...linkedTables], scene.tables);
  for (const id of Object.keys(scene.tables))
    if (!retained.has(id)) delete scene.tables[id];
  for (const [id, {rows}] of evaluateTableCalculations(scene.tables)) scene.tables[id].rows = rows;
  for (const [id, table] of Object.entries(scene.tables)) {
    const frames = byTable.get(id);
    if (!frames?.length) continue;
    const ordered = frames.sort((a,b) => a.frame.order - b.frame.order);
    const signature = JSON.stringify([table, ordered.map(({owner,item,frame}) =>
      [drawingHeight(item, owner),frame.x,frame.y,frame.width,frame.height,item.reading?.role === 'Table'])]);
    const stored = memo.get(table);
    if (stored?.signature === signature && stored.items.every((item,i) => item === ordered[i]?.item)) continue;
    const rows = printTableRows(table);
    const printed = rows === table.rows ? table : {...table, rows};
    let at = 0;
    ordered.forEach(({owner,item,frame}, i) => {
      const rendered = layoutTable(printed, frame, drawingHeight(item, owner), at, i === 0, item.reading?.role === 'Table');
      item.commands = rendered.commands;
      if (rendered.tableReading?.length) item.tableReading = rendered.tableReading;
      else delete item.tableReading;
      frame.first = at;
      at = rendered.next;
      frame.end = at;
      frame.order = i;
      frame.overflow = i === ordered.length - 1 ? rows.length - at : 0;
    });
    memo.set(table, {signature, items: ordered.map(entry => entry.item)});
  }
}

function formatPrintedCell(value: string, formatter?: Formatter | null) {
  if (!formatter) return {text: value};
  const source = value.trim();
  if (!source) return {text: ''};
  const result = formatter(source);
  return {text: result.text ?? value, issue: result.issue};
}

export function tableFormatIssue(table: Table) {
  const formatted = table.columns.flatMap((column, index) => column.format
    ? [{column, index, formatter: createFieldFormatter(column.format)}] : []);
  const hasSubtotals = table.printView?.group?.subtotals?.length;
  if (!formatted.length && !hasSubtotals) return null;
  const rows = printTableRows(table);
  if (hasSubtotals) {
    const {invalid, values} = tableGroupSubtotals(table, rows);
    if (invalid.length) {
      const {row, index} = invalid[0];
      return 'Source row ' + (table.rows.indexOf(row) + 1) + ', “' + table.columns[index].label +
        '”. Use a decimal number or leave the subtotal cell blank.';
    }
    for (const totals of values.values()) {
      for (const {column, index, formatter} of formatted) {
        const value = totals.get(index);
        if (value != null && formatter(value).issue)
          return 'A group subtotal exceeds the format supported by “' + column.label + '”.';
      }
    }
  }
  for (const row of rows) {
    for (const {column, index, formatter} of formatted) {
      const {issue} = formatPrintedCell(row[index], formatter);
      if (issue) return 'Source row ' + (table.rows.indexOf(row) + 1) + ', “' + column.label + '”. ' + issue;
    }
  }
  return null;
}

export function tableColumnLayout(table: Table, {x, width}: Pick<Rect, 'x' | 'width'>, groupIndex = tableGroupColumn(table)) {
  const hideGroup = groupIndex >= 0 && table.printView?.group?.hideColumn && table.columns.length > 1;
  const visible = table.columns.flatMap((column, index) => hideGroup && index === groupIndex ? [] : [{column, index}]);
  const total = visible.reduce((sum, {column}) => sum + column.weight, 0);
  let cellX = x;
  const cells = visible.map(({column, index}) => {
    const cellWidth = width * column.weight / total;
    const result = {left: q(cellX), width: q(cellWidth), column, index};
    cellX += cellWidth;
    return result;
  });
  return {cells, pointsPerWeight: width / total};
}

export function layoutTable(table: Table, frame: Rect, pageHeight: number, first: number, showEmptyHeader = true, tagged = false): TableLayout {
  const commands: PhotoCommand[] = [];
  const tableReading: TableReadingCell[][] | undefined = tagged ? [] : undefined;
  const {x,y,width,height} = frame;
  const {fontSize,padding,rowHeight,columns,rows} = table;
  const groupIndex = tableGroupColumn(table);
  const group = table.printView?.group;
  const formatters = columns.map(column => column.format ? createFieldFormatter(column.format) : null);
  const {cells: geometry} = tableColumnLayout(table, frame, groupIndex);
  const rect = (left: number, top: number, w: number, h: number, color: string) => {
    commands.push(cmd('rgb', rgb(color)),
      ...rectCommands(left,pageHeight-top-h,w,h).map(c => cmd(c.op,c.values.map(q))), cmd('fill'));
  };
  const lineHeight = q(fontSize * 1.26);
  const highlights = tableHighlightMatcher(table);
  const rowExtent = (lines: number) => Math.max(rowHeight, q(lines * lineHeight + 2 * padding));
  function composeCell(text: string, left: number, width: number, color: string, font: number, alignment: TextAlignment) {
    const block = {text, x:q(left + padding),baseline:fontSize,width:Math.max(1,q(width-2*padding)),size:fontSize,
      leading:lineHeight,font,color:parseInt(color.slice(1),16),alignment};
    return layoutFrame(block, pageHeight, text);
  }
  function composeRow(values: string[], header: boolean): ComposedRow {
    const styles = header ? null : highlights?.(values);
    const cells = geometry.map(({left,width,column,index}) => {
      const color = header ? table.headerText : styles?.[index]?.ink ?? '#19263b';
      const raw = values[index] || '';
      const formatter = formatters[index];
      const text = header || !formatter ? raw : formatPrintedCell(raw, formatter).text;
      return composeCell(text, left, width, color, header ? 1 : 0, header ? 'left' : column.align);
    });
    const lines = Math.max(1,...cells.map(cell => cell.lines));
    return {cells, styles, height:rowExtent(lines)};
  }
  function writeRow(row: ComposedRow, top: number, fill: string, slots: CellSlot[] = geometry,
    cellAttributes?: Omit<TableReadingCell, 'commands'>) {
    const reading: TableReadingCell[] | undefined = tableReading && [];
    rect(x,top,width,row.height,fill);
    row.cells.forEach((cell,index) => {
      const {left,width,index: columnIndex} = slots[index];
      const cellFill = columnIndex === undefined ? undefined : row.styles?.[columnIndex]?.fill;
      if (cellFill) rect(left, top, width, row.height, cellFill);
      const first = commands.length;
      commands.push(cmd('push'), ...rectCommands(left,pageHeight-top-row.height,width,row.height)
        .map(c => cmd(c.op,c.values.map(q))),cmd('clip'),cmd('end'),
        cmd('matrix',[1,0,0,1,0,q(-top-padding)]),...cell.commands,cmd('pop'));
      if (reading) reading.push(cellReading(commands, first, cellAttributes));
    });
    if (reading) tableReading?.push(reading);
    rect(x,top+row.height-.5,width,.5,'#dbe2ee');
  }
  const groupSlot = [{left:x,width}];
  function sectionLabel(label: string): ComposedRow {
    const cell = composeCell(label, x, width, '#19263b', 1, 'left');
    return {cells:[cell], height:rowExtent(Math.max(1, cell.lines))};
  }
  if (first >= rows.length && !showEmptyHeader) return {commands,next:first};
  const header = composeRow(columns.map(column => column.label), true);
  if (header.height > height) return {commands,next:first};
  writeRow(header,y,table.headerFill,geometry,{scope: 'Column'});
  let cursor = y + header.height;
  let next = first;
  const groupFill = groupIndex < 0 ? '' : '#' + rgb(table.headerFill)
    .map(channel => Math.round((.86 + .14 * channel) * 255).toString(16).padStart(2, '0')).join('');
  const subtotals = group?.subtotals?.length ? tableGroupSubtotals(table, rows) : null;
  const labelIndex = subtotals ? geometry.find(slot => !subtotals.indices.includes(slot.index))?.index : undefined;
  function sectionSubtotal(key: string, subtotals: ReturnType<typeof tableGroupSubtotals>): ComposedRow {
    const totals = subtotals.values.get(key);
    const cells = geometry.map(({left,width,column,index}) => {
      const amount = totals?.get(index);
      let text = index === labelIndex ? 'Subtotal' : '';
      if (subtotals.indices.includes(index)) text = amount == null ? '—' : formatPrintedCell(amount, formatters[index]).text;
      return composeCell(text, left, width, '#19263b', 1, index === labelIndex ? 'left' : column.align);
    });
    return {cells, height:rowExtent(Math.max(1,...cells.map(cell => cell.lines)))};
  }
  while (next < rows.length) {
    const row = composeRow(rows[next],false);
    const key = groupIndex >= 0 ? tableGroupKey(rows[next][groupIndex]) : null;
    const previous = groupIndex >= 0 && next > 0 ? tableGroupKey(rows[next - 1][groupIndex]) : null;
    const groupStarts = groupIndex >= 0 && (next === first || key !== previous);
    let heading;
    if (groupStarts) {
      const label = formatPrintedCell(key ?? '', formatters[groupIndex]).text || 'Unspecified';
      heading = sectionLabel(label + (key === previous ? ' (continued)' : ''));
    }
    const groupEnds = subtotals?.indices.length && groupIndex >= 0
      && (next + 1 === rows.length || tableGroupKey(rows[next + 1][groupIndex]) !== key);
    const subtotal = groupEnds && subtotals && key !== null ? sectionSubtotal(key, subtotals) : null;
    const subtotalLabel = subtotal && labelIndex === undefined ? sectionLabel('Subtotal') : null;
    const needed = (heading?.height ?? 0) + row.height + (subtotal?.height ?? 0) + (subtotalLabel?.height ?? 0);
    if (cursor + needed > y + height + .000001) break;
    if (heading) {
      writeRow(heading,cursor,groupFill,groupSlot,{span: geometry.length});
      cursor += heading.height;
    }
    writeRow(row,cursor,table.stripe && next % 2 ? '#f3f6fc' : '#ffffff');
    cursor += row.height;
    if (subtotalLabel) {
      writeRow(subtotalLabel,cursor,groupFill,groupSlot,{span: geometry.length});
      cursor += subtotalLabel.height;
    }
    if (subtotal) {
      writeRow(subtotal,cursor,groupFill);
      cursor += subtotal.height;
    }
    next++;
  }
  return {commands,next,tableReading};
}

const object = (value: unknown): value is Record<string, unknown> =>
  !!value && typeof value === 'object' && !Array.isArray(value);

function within(value: unknown, min: number, max: number) {
  return typeof value === 'number' && Number.isFinite(value) && value >= min && value <= max;
}

function validColumn(column: unknown): column is {id?: string | null} {
  if (!object(column)) return false;
  const {id, align, calculation} = column;
  return tableText(column.label) && within(column.weight, .1, 100)
    && (id == null || (typeof id === 'string' && /^[0-9a-f-]{36}$/i.test(id)))
    && (align === 'left' || align === 'center' || align === 'right')
    && (calculation == null || validTableCalculation(calculation))
    && validFieldFormat(column.format);
}

function validTable(table: unknown) {
  if (!object(table) || typeof table.name !== 'string' || !validTablePrintView(table.printView) || !validTableHighlights(table.highlights))
    return false;
  const {columns, rows, fontSize, padding, rowHeight, headerFill, headerText} = table;
  if (!Array.isArray(columns) || !within(columns.length, 1, tableLimits.columns) || !columns.every(validColumn)) return false;
  const ids = columns.flatMap(column => column.id == null ? [] : [column.id]);
  return new Set(ids).size === ids.length
    && Array.isArray(rows) && within(rows.length, 0, tableLimits.rows)
    && rows.every((row: unknown) => Array.isArray(row) && row.length === columns.length && row.every(tableText))
    && within(fontSize, 5, 36) && within(padding, 1, 24) && within(rowHeight, 8, 400)
    && [headerFill, headerText].every(color => typeof color === 'string' && /^#[0-9a-f]{6}$/i.test(color));
}

export function validTables(tables: unknown) {
  return object(tables) && Object.values(tables).every(validTable);
}
