import type {ColumnCalculation} from './table-calculations.js';
import type {TableAlignment} from './data-values.js';
import type {FieldFormat} from './field-format.js';
import type {HighlightRule} from './table-highlights.js';
import type {TablePrintView} from './table-print-view.js';

export type TableColumn = {
  id: string; label: string; weight: number; align: TableAlignment;
  calculation?: ColumnCalculation | null; format?: FieldFormat;
};
export type Table = {
  name: string; columns: TableColumn[]; rows: string[][];
  fontSize: number; padding: number; rowHeight: number; stripe?: boolean;
  headerFill: string; headerText: string; printView?: TablePrintView; highlights?: HighlightRule[];
};
