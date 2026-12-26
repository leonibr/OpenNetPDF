import {describe, expect, it} from 'vitest';
import {applyShapeStyle, shapeAppearance} from './shape-styles.js';
import type {SceneLayer} from './scene-model.js';
import type {ShapeStyle, VectorShape} from './vector-model.js';
import {readSvgPath, rectangleVector, svgPath, validGradient, vectorCommands} from './vectors.js';

describe('Vector drawing', () => {
  it('round-trips a closed Bézier contour and preserves the starting anchor handle', () => {
    const path = 'M10 10 L70 10 L60 50 C38 58 10 38 10 10 Z';
    const points = readSvgPath(path, 3, true);
    expect(points).toHaveLength(3);
    expect(points?.[0].incoming).toEqual({x: 10, y: 38});
    expect(points?.[2].outgoing).toEqual({x: 38, y: 58});
    expect(readSvgPath(svgPath(points ?? [], true), 3, true)).toEqual(points);
    expect(readSvgPath('M10 10 h60 L60 50 Z', 3, true)).toBeNull();
  });

  it('emits alpha-gradient and tapered stroke commands and rejects nonmonotonic stops', () => {
    const gradient = {angle: 25, stops: [{offset: 0, color: '#112233'}, {offset: 1, color: '#445566', opacity: .4}]};
    expect(validGradient(gradient)).toBe(true);
    expect(validGradient({...gradient, stops: [gradient.stops[0], {...gradient.stops[0]}, gradient.stops[1]]})).toBe(false);
    const rectangle = rectangleVector({x: 30, y: 30, width: 150, height: 70});
    const fill = vectorCommands({...rectangle, gradient}, 200).find(command => command.op === 'gradient-alpha-fill');
    expect(fill?.values.slice(8).filter((_, index) => index % 5 === 4)).toEqual([1, .4]);
    const line: VectorShape = {
      points: [{x: 10, y: 20}, {x: 80, y: 20}], closed: false, color: '#112233',
      stroke: {color: '#112233', width: 12, endWidth: 2, opacity: .8, cap: 'butt', join: 'miter', pattern: 'solid'}
    };
    expect(vectorCommands(line, 100).map(command => command.op))
      .toEqual(['push', 'alpha', 'rgb', 'move', 'line', 'line', 'line', 'line', 'close', 'fill', 'pop']);
  });

  it('repaints the shared fill while retaining a local shadow override', () => {
    const vector = rectangleVector({x: 30, y: 30, width: 150, height: 70}, '#112233');
    const shadow = {x: 0, y: 4, blur: 6, opacity: .4, color: '#222222'};
    const entry: SceneLayer & {vector: VectorShape} = {
      id: 'shape', name: 'Card', kind: 'vector', x: 0, y: 0, scaleX: 1, scaleY: 1, rotation: 0,
      vector, shadow, commands: []
    };
    const owner = {name: 'Cover', width: 612, height: 792, items: [entry]};
    const before = shapeAppearance(entry);
    entry.shadow = {...shadow, blur: 9};
    if (!before.fill) throw Error('Expected a filled rectangle.');
    const style: ShapeStyle = {id: 'card', name: 'Card', appearance: {...before, fill: {...before.fill, color: '#abcdef'}}};
    applyShapeStyle(entry, owner, style, before);
    expect(entry.vector.color).toBe('#abcdef');
    expect(entry.shadow.blur).toBe(9);
    expect(entry.shapeStyleId).toBe('card');
    expect(entry.commands.some(({op}) => op === 'fill')).toBe(true);
  });
});
