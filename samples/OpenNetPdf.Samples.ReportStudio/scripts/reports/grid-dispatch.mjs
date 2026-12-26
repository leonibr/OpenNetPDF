export async function authorDispatchPlot({button, combo, set, placeTextBaseline, properties, glyph}) {
  // Keep room for the full height of the tallest stack and its annotation.
  await set('Chart height (pt)', '396');
  await set('Left plot inset (pt)', '67.75');
  await set('Right plot inset (pt)', '3.25');
  await combo('Value guides').selectOption('ticks');
  await properties.getByRole('checkbox', {name: 'Keep mark spacing fixed'}).check();
  await set('Label color', '#c3cfdd');
  await set('Peak label size (pt)', '15');
  const heading = properties.getByLabel('Table heading', {exact: true});
  if (!await heading.isVisible()) await properties.getByText('Table typography and rules', {exact: true}).click();
  await set('Table heading', 'MW, from');
  await set('Category label size (pt)', '9.6');
  await set('Table value size (pt)', '11.5');
  await set('Table rule weight (pt)', '.65');
  await set('Gap above closing rule (pt)', '6');
  await set('Table rule color', '#33445c');
  await set('Table header and peak color', '#ffffff');
  await properties.getByRole('checkbox', {name: 'Bold row 3 label', exact: true}).check();
  const snap = button('Snap');
  const restoreSnap = await snap.getAttribute('aria-pressed') === 'true';
  if (restoreSnap) await snap.click();
  await glyph('36 MW short').waitFor();
  await placeTextBaseline('15:00', 'Y', 538);
  if (restoreSnap) await snap.click();
}

export const dispatchTotalCaption = 'missing from an average calm evening,';
export const dispatchChartCaption = 'Average power in each half hour, across 28 calm and 64 windy evenings';

export async function styleDispatchTotal({set, placeTextBaseline, glyph}) {
  await set('Chart title', dispatchTotalCaption);
  await set('Chart height (pt)', '80');
  await set('Total number size (pt)', '44');
  await set('Total caption baseline gap (pt)', '19');
  await set('Label color', '#ffffff');
  await glyph('85 MWh').waitFor();
  await placeTextBaseline('85 MWh', 'X', 34);
  await placeTextBaseline('85 MWh', 'Y', 238);
}

export const dispatchRamp = 'Between 15:00 and 18:00 the delivery schedule climbs 36 MW. On the 28 calm evenings of the quarter, average output at 18:00 was the same 112 MW it had been at 15:00.';

export async function linkDispatchRamp({dataField}) {
  const source = {table: 'Dispatch readings', label: 'Time', row: '18:00'};
  await dataField('36', {...source, column: 'Schedule', kind: 'difference', other: '15:00'});
  await dataField('112', {...source, column: 'Calm output'});
}
