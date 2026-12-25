import type {PDFDocumentLoadingTask, PDFDocumentProxy, PDFPageProxy} from 'pdfjs-dist';
import type {Point, Rect, RepeatRecord, Size} from './scene-model.js';
import type {ProofNote, NoteEdit} from './proof-notes.js';
import type {PdfSourceText} from './pdf-text-placement.js';
import type {PdfSourceVectors} from './pdf-page-vectors.js';
import type {ProofText} from './proof-text.js';
import type {LocatedIssue, OutputReport} from './report-output.js';
import type {ReadingEntry} from './proof-reading.js';

export type PdfJs = typeof import('pdfjs-dist');
export type PageBox = '0' | '1' | '2';
export type ProofZoom = 'fit' | '100' | '150';
export type Box = [left: number, bottom: number, right: number, top: number];
export type ProofPage = {name: string; id?: string; width?: number; height?: number; repeatRecord?: RepeatRecord; proofNotes?: ProofNote[]};
export type ProofScene = {title: string; pages: ProofPage[]};
export type ProofIssue = Omit<LocatedIssue, 'entry'> & {entry: {name: string}};
export type ProofAction = 'close' | 'review' | 'resolution' | 'compare' | 'download' | 'use-reference'
  | 'add-tracing-page' | 'import-text' | 'import-photos' | 'import-vectors' | 'back' | 'notes' | 'reading';
export type ProofCommand = {action: ProofAction} | {action: 'box'; value: PageBox} | {action: 'zoom'; value: ProofZoom};
export type ProofPresentation = {
  title: string;
  local: boolean;
  comparing: 'Compare PDF' | 'Compare editions' | 'Compare with project data';
  issueCount: number;
  trialIssues: {text: string; omittedText?: string}[];
  review: boolean;
  placeReference: boolean;
  placeText: boolean;
  placePhotos: boolean;
  placeVectors: boolean;
};
export type ProofView = ProofPresentation & {
  ready: boolean; download: boolean; pageReady: boolean; back: boolean; notes: boolean; reading: boolean;
  box: PageBox; zoom: ProofZoom; message: string; details: string;
};
export type ProofFocus = 'notes-toggle' | 'reading-toggle' | 'reading';
export type ProofPlacements = {
  placeReference?: (source: Size & {blob: Blob; index: number; addPage: boolean}) => void;
  placeText?: (source: PdfSourceText, page: number) => void;
  placePhotos?: (pdfjs: PdfJs, source: PDFPageProxy, page: number, work: {signal: AbortSignal; isCurrent: () => boolean}) => Promise<void>;
  placeVectors?: (source: PdfSourceVectors, page: number) => void;
};
export type ProofBaseline = {id: string; label: string; output: () => Promise<OutputReport>};
export type ProofOptions = ProofPlacements & {
  preview?: boolean; pageIds?: ReadonlySet<string>; updateNotes?: (id: string, action: NoteEdit) => ProofNote[];
  trialName?: string; baselines?: ProofBaseline[];
};
export type InternalLink = {index: number; rect: Box};
export type LinkLocation = Point & {link?: string};
type NavigationEntry = {name: string; label: string};
export type ProofSession = ProofOptions & {
  scene: ProofScene; report?: OutputReport; file?: File; issues: ProofIssue[]; baselines: ProofBaseline[];
  request: AbortController; links: Map<number, Promise<InternalLink[]>>;
  text: Map<number, Promise<ProofText>>; reading: Map<number, Promise<ReadingEntry[]>>;
  history: (LinkLocation & {index: number; box: PageBox; zoom: ProofZoom})[];
  navigation: NavigationEntry[];
  presentation: ProofPresentation;
  placementPending?: boolean; guides?: boolean;
  document?: PDFDocumentProxy; loader?: PDFDocumentLoadingTask;
  pdfjs?: PdfJs; bytes?: Blob; boxes?: [Box, Box, Box][];
};
export type ProofOverlay = {
  index: number; canvas: HTMLCanvasElement; clip: Rect;
  root: HTMLDivElement; marks: HTMLDivElement; readingMarks: HTMLDivElement;
  noteLayer: HTMLDivElement; pickLayer: HTMLDivElement;
  pageViewport: import('pdfjs-dist').PageViewport; baseViewport: import('pdfjs-dist').PageViewport;
  textLayer?: InstanceType<PdfJs['TextLayer']>; text?: ProofText;
};
export type ProofServices = {
  generate: (scene: OutputReport, signal: AbortSignal) => Promise<{bytes: Blob; boxes: [Box, Box, Box][]; artwork?: OutputReport}>;
  download: (bytes: Blob, extension: string, title: string, fileName?: string) => void;
  review: (issues: ProofIssue[], scene: OutputReport) => void;
  checkPhotos: (scene: OutputReport, preview?: boolean) => void;
};
