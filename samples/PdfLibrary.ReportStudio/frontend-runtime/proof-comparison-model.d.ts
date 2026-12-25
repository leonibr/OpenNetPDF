import type {Size} from './scene-model.js';
import type {TextComparison} from './proof-text-diff.js';
import type {ProofZoom} from './proof-model.js';

export type ReviewEntry = {page: number; reference: number; kind: 'changed' | 'appearance' | 'size' | 'current-only' | 'reference-only' | 'unavailable'};
export type ReviewMode = 'text' | 'appearance';
export type PageReview = {mode: ReviewMode; threshold: number; total: number; done: number; empty: number; running: boolean; entries: ReviewEntry[]};
export type ComparisonMode = 'pair' | 'difference' | 'text';
export type Comparison = {
  title: string; local: boolean; trial: boolean; trialName?: string; file: string; label: string;
  choices: {id: string; label: string}[]; choice: string; page: number; pages: number; reference: number; referencePages: number;
  currentSize?: Size | null; referenceSize?: Size | null; mode: ComparisonMode; zoom: ProofZoom;
  textResult?: TextComparison | null;
  reviewMode: ReviewMode;
  pageReview?: PageReview | null;
  threshold: number; difference: string; status: string; ready: boolean; matchSize: boolean; loading: boolean;
};
export type Command = {type: 'file'; file: File} | {type: 'remove' | 'scan' | 'stop-scan'}
  | {type: 'review-page'; page: number; reference: number} | {type: 'page' | 'reference' | 'threshold'; value: number}
  | {type: 'mode' | 'zoom' | 'data' | 'scan-mode'; value: string};
