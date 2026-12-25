import type {CellCondition, TablePrintView} from '../frontend-runtime/table-print-view';

export type FilterOperator = CellCondition['operator'];
export type RowSort = NonNullable<TablePrintView['sort']>;
export type SortKind = RowSort['kind'];
export type SortDirection = RowSort['direction'];

export const tableConditions: {id: FilterOperator; label: string}[] = [
  {id: 'equals', label: 'Equals'}, {id: 'contains', label: 'Contains'},
  {id: 'blank', label: 'Is blank'}, {id: 'filled', label: 'Has a value'},
  {id: 'at-least', label: 'At least'}, {id: 'at-most', label: 'At most'}
];

export function needsComparison(operator: FilterOperator) {
  return operator !== 'blank' && operator !== 'filled';
}

export function tableCondition(columnId: string, operator: FilterOperator, value: string): CellCondition {
  return needsComparison(operator) ? {columnId, operator, value: value.trim()} : {columnId, operator};
}
