import {validText} from './report-text.js';

export const tableLimits = {columns: 12, rows: 300, cell: 300};
export const maxChartValue = 1_000_000;

export function chartNumber(cell: unknown) {
  const text = String(cell ?? '').trim().replace(/^−/, '-');
  if (!text) return null;
  if (!/^[+-]?(?:(?:[0-9]+|[0-9]{1,3}(?:,[0-9]{3})+)(?:\.[0-9]+)?|\.[0-9]+)$/.test(text))
    return NaN;
  const value = Number(text.replaceAll(',', ''));
  return Number.isFinite(value) && Math.abs(value) <= maxChartValue ? value : NaN;
}

export function parseTsv(text: string) {
  const normalized = text.replace(/\r\n?/g,'\n').replace(/\n$/,'');
  return normalized.split('\n').map(line => line.split('\t'));
}

export function tableText(value: unknown): value is string {
  return typeof value === 'string' && validText(value, tableLimits.cell, true);
}

export type TableAlignment = 'left' | 'center' | 'right';

export function newColumn(index: number, label = 'Column ' + (index + 1)) {
  return {id: crypto.randomUUID(), label, weight: 1, align: 'left'} satisfies {
    id: string; label: string; weight: number; align: TableAlignment;
  };
}

const defaultTheme = {headerFill: '#192b55', headerText: '#ffffff'};

export function newTable(name: string, columns: number, rows: number, theme = defaultTheme) {
  return {
    name,
    columns: Array.from({length: columns}, (_,i) => newColumn(i)),
    rows: Array.from({length: rows}, () => Array<string>(columns).fill('')),
    fontSize: 10, padding: 7, rowHeight: 24, stripe: true,
    headerFill: theme.headerFill, headerText: theme.headerText
  };
}
