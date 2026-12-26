import type {Rect} from './scene-model.js';

export type ChartStyle = 'column' | 'bar' | 'stacked-column' | 'stacked-bar' | 'line' | 'marks' | 'stacked-marks' | 'total';
export type ChartLegendPlacement = 'above' | 'below' | 'hidden';
export type ChartAxis = {minimum: number; maximum: number; intervals: number};
export type ChartReferenceLine = {value: number; color: string; label: string};
export type ChartValue = number | null;
export type ChartSeries = {name: string; color: string; values: ChartValue[]};
export type ChartSnapshot = {labels: string[]; series: ChartSeries[]; tableRows?: ChartSeries[]; markPeakSeries?: number};
export type ChartDataset = ChartSnapshot & {issue: string; invalid: number; total: number; complete?: boolean[]};
export type SeriesBinding = {column: string; color: string; subtractColumn?: string | null; label?: string | null;
  multiplier?: number | null; floorAtZero?: boolean | null};
export type ChartBinding = {tableId: string; category: string; series: SeriesBinding[]; first: number; limit: number};

export type MarkPlot = {fixedSpacing: boolean; guides: 'grid' | 'ticks' | 'none'; leftInset?: number; rightInset?: number};
export type TotalPrint = {numberSize?: number | null; captionSize?: number | null; captionGap?: number | null};
export type MarkTableRow = {column: string; label: string; subtractColumn?: string | null; bold?: boolean | null; color: string};
export type MarkTablePrint = {
  columnHeading?: string | null; ruleColor?: string | null; ink?: string | null;
  categorySize?: number | null; labelSize?: number | null; valueSize?: number | null;
  rowLeading?: number | null; ruleWidth?: number | null; footerGap?: number | null;
};
export type MarkTable = {heading: boolean; rows: MarkTableRow[]; print?: MarkTablePrint | null;
  peak?: {column: string; suffix: string; size?: number | null} | null};
export type ChartMarks = {
  pitch: number; thickness: number; gap: number; ink: string; aside: boolean; note: string; totalSuffix?: string | null;
  valuePerMark?: number; plot?: MarkPlot; totalPrint?: TotalPrint | null;
  background?: string;
};
export type LineFont = 'sans' | 'bold' | 'serif' | 'mono';
export type LineHighlight = {
  from: string; to: string; label: string; color: string; opacity: number; values: boolean;
  edges?: 'categories' | 'points' | null; captionPosition?: 'below' | 'inside' | null;
  padding?: number | null; extendTop?: number | null;
  readings?: {series: string; position: 'above' | 'below'; color?: string | null; distance?: number | null}[] | null;
};
export type LineBand = {first: string; second: string; color: string; opacity: number};
export type LineStyle = {
  background?: string | null; ink?: string | null; gridColor?: string | null; lineWidth?: number | null;
  markerSize?: number | null; marker?: 'square' | 'circle' | 'none' | null; endLabels?: boolean | null;
  showHeading?: boolean | null; dateTickDays?: number | null; gridIntervals?: number | null;
  highlight?: LineHighlight | null; band?: LineBand | null;
  labels?: {
    axisFont?: LineFont | null; endFont?: LineFont | null; axisSize?: number | null; endSize?: number | null;
    readingSize?: number | null; valueGap?: number | null; endGap?: number | null; endBaseline?: number | null;
  } | null;
};

export type Chart = Rect & {
  title: string; style: ChartStyle; accent: string; rows: {label: string; value: ChartValue}[];
  binding?: ChartBinding | null; snapshot?: ChartSnapshot | null; markTable?: MarkTable | null; marks?: ChartMarks | null;
  axis?: 'zero' | 'fit'; valueAxis?: ChartAxis; referenceLine?: ChartReferenceLine; lineStyle?: LineStyle | null;
  legendPlacement?: ChartLegendPlacement; unit?: string; dispatchSource?: string;
};
