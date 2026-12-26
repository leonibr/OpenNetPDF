import {specimenBays} from '../../wwwroot/leaf-specimen.js';

export const leafFinding = 'The 50% bay ran cooler and used less water a day, but yielded 9 kg less than the 30% bay. The 30% bay also needed the least water for each kilogram cut.';

export async function linkLeafPlateHeading(page, controls, applyTable) {
  const {button, dataField, createHiddenLookup, bindLookupColumn} = controls;
  const layers = page.locator('#nav-scroll');
  const layer = (name, exact = true) => layers.getByRole('button', {name, exact});
  const sheet = page.getByRole('dialog', {name: 'Edit table data'});
  const header = index => sheet.getByRole('textbox', {name: 'Header ' + index, exact: true});
  await createHiddenLookup('Treatment wording', [['Bay', 'Phrase'],
    ...specimenBays.map(({name, treatment}) => [name, treatment])], applyTable);

  await layer('Open bay specimen').click();
  await button('Edit specimen source data').click();
  await header(1).waitFor();
  const count = await sheet.getByRole('textbox', {name: /^Header \d+$/}).count();
  await header(count).click();
  await button('Add column').click();
  await header(count + 1).fill('Treatment phrase');
  await bindLookupColumn(count + 1, 'Treatment wording', 'Phrase', 'Bay');
  await applyTable();

  await layer(/^The largest leaves grew/, false).click();
  await dataField('under light shade', {table: 'Specimen measurements', column: 'Treatment phrase', kind: 'extreme',
    extreme: {column: 'Length cm', direction: 'maximum', tieText: 'in more than one bay'}});
}

export async function linkLeafFinding({dataField}) {
  const source = {table: 'Greenhouse trial results', label: 'Bay', row: '50% shade', other: '30% shade', kind: 'comparison'};
  for (const [phrase, column, less, equal, greater] of [
    ['ran cooler', 'Median °C', 'ran cooler', 'ran at the same midday temperature', 'ran warmer'],
    ['used less water a day', 'Water L/day', 'used less water a day', 'used the same amount of water a day', 'used more water a day'],
    ['yielded 9 kg less than the 30% bay', 'Harvest kg', 'yielded {gap} kg less than the 30% bay',
      'matched the 30% bay’s harvest', 'yielded {gap} kg more than the 30% bay']
  ]) await dataField(phrase, {...source, column, comparison: {less, equal, greater}});
  await dataField('needed the least water for each kilogram cut', {...source, row: '30% shade', column: 'Water L/kg',
    comparison: {against: 'minimum', less: 'needed the least water for each kilogram cut',
      equal: 'tied for the least water per kilogram cut', greater: 'used more water per kilogram than the most efficient bay'}});
}

export async function authorLeafPlate(page, controls) {
  const {button, combo, paper, properties, caption, set, drawRectangle, watermark} = controls;
  const forest = '#1f3a2c';
  const snap = button('Snap');
  const restoreSnap = await snap.getAttribute('aria-pressed') === 'true';
  if (restoreSnap) await snap.click();
  await button('Layers').click();
  const layer = name => page.locator('#nav-scroll').getByRole('button', {name, exact: true});
  const decorations = ['GREENHOUSE TRIAL', 'How a leaf learns summer',
    'Print at 100% to see the leaves at their measured length.', 'Each spot represents one scorched leaf per 100.'];
  for (const [index, name] of decorations.entries())
    await layer(name).click({modifiers: index ? ['Shift'] : []});
  await properties.getByRole('button', {name: 'Delete', exact: true}).click();
  await layer('Rectangle').click();
  await set('Path fill', '#f7f1e2');
  await set('Height (pt)', '792');
  await set('Y (pt)', '0');

  for (const {name, center, color} of [
    {name: 'Open bay specimen', center: 205, color: '#a9a548'},
    {name: '30% shade specimen', center: 353, color: '#4f8138'},
    {name: '50% shade specimen', center: 501, color: '#2f5e48'}
  ]) {
    await layer(name).click();
    for (const [axis, coordinate] of [['X', center], ['Y', 488]]) {
      const at = await paper.locator('path[fill="' + color + '"]').evaluateAll(paths => {
          const path = paths.reduce((largest, candidate) =>
            !largest || candidate.getBBox().height > largest.getBBox().height ? candidate : largest, null);
          const root = path.closest('#paper').querySelector('svg');
          const matrix = root.getScreenCTM().inverse().multiply(path.getScreenCTM());
          const {x, y} = path.getPointAtLength(0).matrixTransform(matrix);
          return {X: x, Y: y};
        });
      const field = axis + ' (pt)';
      const origin = Number(await properties.getByLabel(field, {exact: true}).inputValue());
      await set(field, String(origin + coordinate - at[axis]));
    }
  }

  await drawRectangle('#e3e8c6', 282, 511, 424, 685);
  await set('Layer name', 'Light-shade results highlight');
  await layer('30% shade specimen').click();
  await button('Bring to front').click();
  await caption('How a leaf learns summer', 36, 44, 250, 2, 11, 15, '#596a53');
  await caption('2', 536, 44, 40, 2, 12, 15, forest);
  await combo('Alignment').selectOption('right');
  await caption('The largest leaves grew\nunder light shade', 34, 82, 542, 2, 36, 37, forest);
  await caption('The average leaf from each bay on 16 August, life size when printed at 100%. Each spot marks one scorched leaf in every hundred.',
    36, 143, 540, 2, 13, 17, forest);
  await watermark('FICTIONAL TRIAL', 134, 239, 21, 22, -15, forest);

  const unit = 72 / 2.54, top = 488 - 10 * unit;
  await drawRectangle(forest, 118, top, 122, 488);
  await set('Layer name', 'Centimeter scale');
  await button('Top left').click();
  await set('Width (pt)', '.8');
  await set('Height (pt)', String(10 * unit));
  await set('Y (pt)', String(top));
  await button('Automatic pivot').click();
  for (let half = 0; half <= 20; half++) {
    const y = 488 - half * unit / 2;
    const tick = half % 2 === 0 ? 9 : 5;
    await drawRectangle(forest, 118 - tick, y - .3, 118, y + 2);
    await set('Height (pt)', '.6');
    await set('Y (pt)', String(y - .3));
    if (half % 4 === 0) {
      await caption(half === 20 ? '10 cm' : String(half / 2), 62, y + 3, 42, 3, 10, 13, forest);
      await combo('Alignment').selectOption('right');
    }
  }
  if (restoreSnap) await snap.click();
}
