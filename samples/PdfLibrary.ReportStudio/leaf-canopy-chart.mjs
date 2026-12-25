export async function refineCanopyChart({combo, set, properties}) {
  await set('Chart width (pt)', '539.6');
  await set('Series line width (pt)', '2');
  await combo('Point markers').selectOption('circle');
  await set('Marker size (pt)', '6');
  await set('Grid line color', '#cfc8b0');
  await combo('Range edges').selectOption('points');
  await set('Range side padding (pt)', '9');
  await set('Extend range above plot (pt)', '18');
  await combo('Range caption placement').selectOption('inside');
  const axisFont = combo('Axis label font');
  if (!await axisFont.isVisible()) await properties.getByText('Line chart label typography', {exact: true}).click();
  await axisFont.selectOption('mono');
  await set('Axis label size (pt)', '10');
  await set('Value label gap from plot (pt)', '16');
  await combo('End label font').selectOption('serif');
  await set('End label size (pt)', '13');
  await set('End label gap from plot (pt)', '14.4');
  await set('End label baseline offset (pt)', '4');
  await set('Highlighted reading size (pt)', '11.5');
  if (!await combo('Open bay label position').isVisible())
    await properties.getByText('Highlighted reading placement', {exact: true}).click();
  for (const [name, placement, distance, color] of [
    ['Open bay', 'above', 11], ['30% shade', 'above', 9, '#1f3a2c'], ['50% shade', 'below', 25, '#1f3a2c']
  ]) {
    await combo(name + ' label position').selectOption(placement);
    await set(name + ' baseline distance (pt)', String(distance));
    if (color) await set(name + ' label color', color);
  }
}

export const canopyHeat = 'On 30 July the open bay reached 35.6°C and the 30% bay 30.4°C. That 5.2°C gap compares with 3.5°C between their medians for the whole trial.';

export async function linkCanopyHeat({dataField}) {
  const readings = {table: 'Canopy readings', label: 'Date', row: '2026-07-30'};
  await dataField('35.6', {...readings, column: 'Open bay'});
  await dataField('30.4', {...readings, column: '30% shade'});
  await dataField('5.2', {...readings, column: 'Open bay', subtract: '30% shade', kind: 'row-difference'});
  await dataField('3.5', {table: 'Greenhouse trial results', label: 'Bay', column: 'Median °C',
    row: 'Open bay', other: '30% shade', kind: 'gap'});
}
