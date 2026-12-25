import {layoutFrame, measureRun} from './text-layout.js';
import { cmd, rectCommands, parseColor } from './scene.js';
import {cellReading} from './reading-order.js';

import type {PhotoCommand} from './photo-model.js';
import type {TableReadingCell} from './scene-model.js';
import type {SampleFigure} from './sample-report-model.js';

export type FigurePoint = [x: number, y: number];

const round = (n: number) => Number(n.toFixed(6));
const fixed = (n: number) => n.toFixed(1);

export function figureError(figure: Pick<SampleFigure, 'type'>, data: number[][]) {
  if (figure.type === 'dispatch') {
    for (const [schedule, solar, calm, windy] of data) {
      if (![schedule, solar, calm, windy].every(n => Number.isSafeInteger(n) && n >= 0 && n <= 160)
          || schedule > 150 || solar > calm || calm > schedule || schedule % 2 || solar % 2 || calm % 2)
        return 'Dispatch requires even scheduled, solar and calm values, with solar ≤ calm ≤ schedule ≤ 150 MW.';
    }
  } else if (figure.type === 'leaf-results') {
    if (data[2].some(value => value <= 0) || data.some((row, index) => row.some(value => !Number.isFinite(value) ||
      value < (index === 0 ? -40 : 0) || value > (index === 0 ? 70 : index === 4 ? 100 : 9999)
      || Math.abs(value * 10 - Math.round(value * 10)) > .00001)))
      return 'Use one decimal place at most, temperatures from -40 to 70 °C, and positive harvest weights.';
    if (data[1].some((daily,index) => daily * 42 / data[2][index] > 9999))
      return 'Water use per kilogram exceeds the display range of 9,999 liters.';
  } else if (data.some(row => row.some(n => n < 24 || n > 37 || Math.abs(n * 10 - Math.round(n * 10)) > 0.00001))) {
    return 'Canopy temperatures must be 24–37 °C, with at most one decimal place.';
  }
  return null;
}

export function figureCommands(figure: SampleFigure, height: number, tableReading?: TableReadingCell[][]) {
  const drawing = new Drawing(height);
  if (figure.type === 'dispatch') dispatch(drawing, figure);
  else if (figure.type === "leaf-results") leafResults(drawing, figure, tableReading);
  else canopy(drawing, figure);
  return drawing.result;
}

function dispatch(d: Drawing, figure: SampleFigure) {
  const left = 106, pitch = 33.5, floor = 520, step = 3.6;
  const white = '#ffffff', mist = '#c3cfdd', ember = '#ff7a45', wind = '#5e93c9', sun = '#f7cf5b';
  for (const level of [0, 50, 100]) {
    const y = floor - level / 2 * step;
    d.text(level === 0 ? '0 MW' : String(level), 95, y + 3, 9, mist, 3, 'right');
    d.rect(98,y,5,.7,mist);
  }
  figure.data.forEach(([plan, solar, calm], i) => {
    const x = left + pitch * i;
    const bands: [number, number, string][] = [[0,solar / 2,sun],[solar / 2,(calm - solar) / 2,wind],
      [calm / 2,(plan - calm) / 2,ember]];
    for (const [start, count, color] of bands) {
      d.marks(x, floor, 29, start, count, step, 2.6, color);
    }
  });
  const shortfalls = figure.data.map(([plan, , calm]) => plan - calm);
  const peak = Math.max(...shortfalls);
  if (peak > 0) d.text(peak + ' MW short', left + pitch * shortfalls.indexOf(peak) + 14.5, 246, 15, white, 1, 'center');
  d.text('MW, from',36,538,10.5,white,1);
  figure.labels.forEach((label, i) => d.text(label, left + pitch * i + 14.5, 538, 9.6, white, 3, 'center'));
  const rows: [string, string, number][] = [['Schedule',white,0], ['Calm output','#9cc4ee',2], ['Calm shortfall',ember,-1], ['Windy output',mist,3]];
  rows.forEach(([label,color,index], row) => {
    const y = 563 + 21 * row;
    d.rect(36,y - 15,540,.65,'#33445c');
    d.text(label,36,y,10.5,color,index === -1 ? 1 : 0);
    figure.data.forEach((data,i) => d.text(String(index < 0 ? data[0] - data[2] : data[index]),
      left + pitch * i + 14.5, y, 11.5, color, 3, 'center'));
  });
  d.rect(36,632,540,.65,'#33445c');
}

function canopy(d: Drawing, figure: SampleFigure) {
  const day = (i: number) => 70 + 11.2 * i;
  const degreeY = (value: number) => 540 - (value - 24) * 14;
  const ink = '#1f3a2c', colors = ['#9a4a1c','#4f8138','#2f5e48'];
  d.rect(day(21) - 9,354,day(24) - day(21) + 18,186,'#f6d695');
  for (const degree of [24,28,32,36]) {
    const y = degreeY(degree);
    d.rect(62,y,438,.65,'#cfc8b0');
    d.text(String(degree),54,y + 3,10,ink,3,'right');
  }
  const points = colors.map((color,index) =>
    figure.data.map((row, i): FigurePoint => [day(Math.floor(i / 2) * 7 + i % 2 * 3), degreeY(row[index])]));
  d.polygon([...points[0], ...points[1].slice().reverse()], '#f0b94f', .34);
  points.forEach((line,index) => {
    const color = colors[index];
    for (let i = 1; i < line.length; i++) d.line(line[i - 1], line[i], color);
    for (const [x,y] of line) d.dot(x, y, color);
    d.text(figure.columns[index],510,line[line.length - 1][1] + 4,13,color,2);
    d.text(fixed(figure.data[7][index]),line[7][0] - 11,line[7][1] + [-11,-9,25][index],11.5,index === 0 ? color : ink,1);
  });
  d.text('Hot spell', (day(21) + day(24)) / 2 - 17, 533, 11, ink, 2);
  ['6 Jul','13 Jul','20 Jul','27 Jul','3 Aug','10 Aug'].forEach((label,index) =>
    d.text(label,day(7 * index),556,10,ink,3,'center'));
}

function leafResults(d: Drawing, figure: SampleFigure, tableReading?: TableReadingCell[][]) {
  const forest = '#1f3a2c', thread = '#cfc8b0';
  const colors = ['#a9a548','#4f8138','#2f5e48'];
  const x = [155,303,451];
  function degreeText(text: string, left: number, baseline: number) {
    d.result.push(...layoutFrame({x:left,baseline,width:200,size:11.5,leading:14,font:0,color:0x1f3a2c,text},
      d.height,text).commands);
  }
  figure.data.forEach((row,index) => {
    const y = 554 + 29 * index;
    d.rect(36,y - 18,540,.65,thread);
    const first = d.result.length;
    degreeText(figure.labels[index],36,y);
    const reading = tableReading && [cellReading(d.result, first, {scope: 'Row'})];
    const peak = Math.max(...row);
    row.forEach((value,col) => {
      const first = d.result.length;
      d.text(String(value),x[col],y,17,forest,1);
      if (index && peak > 0 && value > 0)
        d.rect(x[col],y + 4,100 * value / peak,4,colors[col]);
      if (!index && col > 0) {
        const difference = row[0] - value;
        const note = difference === 0 ? 'Same' : fixed(Math.abs(difference)) + (difference > 0 ? '° cooler' : '° warmer');
        degreeText(note,x[col] + 44,y);
      }
      if (reading) reading.push(cellReading(d.result, first));
    });
    if (reading) tableReading?.push(reading);
  });
}

export class Drawing {
  readonly result: PhotoCommand[] = [];

  constructor(readonly height: number) {}
  color(hex: string) { this.result.push(cmd('rgb', parseColor(hex))); }
  rect(x: number, y: number, w: number, h: number, color: string) {
    this.color(color);
    this.result.push(...rectCommands(x,this.height-y-h,w,h).map(c => cmd(c.op, c.values.map(round))),cmd('fill'));
  }
  marks(x: number, floor: number, width: number, skip: number, count: number, pitch: number, thickness: number, color: string) {
    if (!count) return;
    this.color(color);
    for (let index = skip; index < skip + count; index++)
      this.result.push(...rectCommands(x, this.height - floor + index * pitch, width, thickness)
        .map(command => cmd(command.op, command.values.map(round))));
    this.result.push(cmd('fill'));
  }
  text(text: string, x: number, y: number, size: number, color: string, font: number, align?: 'center' | 'right') {
    this.color(color);
    const advance = measureRun(font, text, size);
    if (align) x -= advance / (align === 'center' ? 2 : 1);
    this.result.push(cmd('text',[font,round(x),round(this.height-y),size,advance],text));
  }
  polygon(points: readonly FigurePoint[], color: string, alpha = 1) {
    if (alpha < 1) this.result.push(cmd('push'),cmd('alpha',[alpha]));
    this.color(color);
    this.result.push(...points.map(([x,y],i) => cmd(i ? 'line' : 'move',[round(x),round(this.height-y)])),
      cmd('close'),cmd('fill'));
    if (alpha < 1) this.result.push(cmd('pop'));
  }
  line([x1,y1]: FigurePoint, [x2,y2]: FigurePoint, color: string) {
    const dx=x2-x1,dy=y2-y1,n=Math.hypot(dx,dy) || 1;
    const x=-dy/n,y=dx/n;
    this.polygon([[x1+x,y1+y],[x2+x,y2+y],[x2-x,y2-y],[x1-x,y1-y]],color);
  }
  dot(x: number, y: number, color: string) {
    this.polygon(Array.from({length:12},(_,i) => [x+3*Math.cos(i*Math.PI/6),y+3*Math.sin(i*Math.PI/6)]),color);
  }
}
