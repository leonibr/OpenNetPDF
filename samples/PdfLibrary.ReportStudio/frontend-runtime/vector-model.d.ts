import type {Point, Shadow} from './scene-model.js';

export type VectorAnchor = Point & {incoming?: Point | null; outgoing?: Point | null};
export type VectorGradient = {angle: number; stops: {offset: number; color: string; opacity?: number}[]};
export type VectorFade = {angle: number; extent: number; layers: number; opacity: number; darkest: 'start' | 'end'};
export type StrokeCap = 'butt' | 'round' | 'square';
export type StrokeJoin = 'miter' | 'round' | 'bevel';
export type StrokePattern = 'solid' | 'dashed' | 'dotted';
export type VectorStroke = {
  color: string; width: number; endWidth?: number | null; opacity: number;
  cap: StrokeCap; join: StrokeJoin; pattern: StrokePattern;
};
export type VectorShape = {
  points: VectorAnchor[]; closed: boolean; color: string; noFill?: boolean; opacity?: number;
  gradient?: VectorGradient; fade?: VectorFade; stroke?: VectorStroke;
};
export type ShapeFill = {
  color: string; opacity: number; noFill: boolean; gradient: VectorGradient | null; fade?: VectorFade;
};
export type ShapeAppearance = {closed: boolean; fill: ShapeFill | null; stroke: VectorStroke | null; shadow: Shadow | null};
export type ShapeStyle = {id: string; name: string; appearance: ShapeAppearance};
