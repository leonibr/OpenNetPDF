import type {ChartBinding} from './chart-model.js';
import type {Point} from './scene-model.js';

export type SampleFigureKind = 'dispatch' | 'canopy' | 'leaf-results';
export type SampleFigure = {
  type: SampleFigureKind; labels: string[]; columns: string[]; data: number[][];
  dispatchId?: string; leafResultsId?: string; leafTrialId?: string | null; linked?: boolean;
};
export type ReserveTerms = {calmEvenings: number; shortfallCharge: number; reviewThreshold: number; days: number; starts: string};
export type ReserveOption = {power: number; energy: number; lease: number};
export type ReserveBinding = ChartBinding & {unit: 'MW' | 'MWh'};
export type ReserveStudy = {
  id?: string; dispatchSource?: string; tableBinding?: ReserveBinding;
  labels: string[]; shortfalls: number[]; options: ReserveOption[]; trialIndex: number;
  terms?: ReserveTerms | null; presentation?: {legend: boolean; assumptions: boolean};
};
export type SpecimenBinding = {tableId: string; labelColumn: string; lengthColumn: string; scorchColumn: string; rowLabel: string};
export type LeafSpecimen = {
  bay: number; lengthCm: number; scorches: number; origin?: Point | null; label?: string | null; color?: string | null;
  resultsSource?: string; scorchLinked?: boolean; tableBinding?: SpecimenBinding;
};
export type SpecimenResultKey = 'bay' | 'temperature' | 'water' | 'harvest' | 'efficiency' | 'scorch';
export type SpecimenResults = {binding: {tableId: string; columns: Record<SpecimenResultKey, string>} | null};
