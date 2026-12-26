const night = '#0e1a2c';
export const gridWash = [
  {name: 'Cover base tint', top: 0, bottom: 792, opacity: 15},
  {name: 'Cover sky fade', top: 0, bottom: 330, layers: 30, distance: 100, opacity: 2.2, darkest: 'start'},
  {name: 'Cover ground fade', top: 500, bottom: 792, layers: 40, distance: 150 / 292 * 100, opacity: 5.5, darkest: 'end'}
];

export async function authorGridWash({button, combo, set, drawRectangle}) {
  const snap = button('Snap');
  const restoreSnap = await snap.getAttribute('aria-pressed') === 'true';
  if (restoreSnap) await snap.click();
  for (const tint of gridWash) {
    // Place the pointer inside the sheet, then set the print edges in points.
    await drawRectangle(night, 2, tint.top + 2, 610, tint.bottom - 2);
    await set('Layer name', tint.name);
    await button('Top left').click();
    await set('Width (pt)', '612');
    await set('Height (pt)', String(tint.bottom - tint.top));
    await set('X (pt)', '0');
    await set('Y (pt)', String(tint.top));
    await button('Automatic pivot').click();
    if (tint.layers) {
      await combo('Fill type').selectOption('fade');
      await set('Fade distance (%)', String(tint.distance));
      await set('Tint layers', String(tint.layers));
      await set('Opacity per layer (%)', String(tint.opacity));
      await combo('Darkest end').selectOption(tint.darkest);
    } else await set('Fill opacity (%)', String(tint.opacity));
  }
  if (restoreSnap) await snap.click();
}

export async function authorGridCover(controls, coverDeck, shortfall) {
  const {button, combo, glyph, set, placeTextBaseline, caption, image, watermark} = controls;
  const white = '#ffffff', mist = '#c3cfdd';
  await image('Wind turbines', 0, 0, 612, 792, 'rectangle');
  await set('Layer name', 'Full-page wind photograph');
  await set('Y focus (%)', '0');
  await authorGridWash(controls);

  const snap = button('Snap');
  const restoreSnap = await snap.getAttribute('aria-pressed') === 'true';
  if (restoreSnap) await snap.click();
  await watermark('FICTIONAL REPORT', 48, 500, 34, 17, -17, night);
  await caption('Lumen Coast Energy', 36, 48, 250, 1, 13, 18, white);
  await caption('Operating review, Q4 2026', 316, 48, 260, 0, 12, 17, white);
  await combo('Alignment').selectOption('right');
  await caption('The Grid\nat Dusk', 30, 158, 540, 1, 112, 105, white);
  await caption(coverDeck, 36, 592, 260, 0, 16, 21, white);

  await shortfall('marks', 'Cover shortfall', 36, 639, 540, 118);
  await set('Mark spacing (pt)', '4.4');
  await set('Mark thickness (pt)', '3.1');
  await set('Column gap (pt)', '6');
  await set('Label color', white);
  await combo('Caption position').selectOption('true');
  await set('Caption note', 'average calm evening,');
  // Position the printed caption baseline, since the Transform fields start
  // at the visible bounds of the chart rather than at its logical origin.
  await placeTextBaseline('85 MWh short', 'X', 451);
  await placeTextBaseline('85 MWh short', 'Y', 658);
  for (const tick of ['16:00', '18:00', '20:00']) await glyph(tick).waitFor();
  await caption('Photo: Ali Akdemir, Pexels', 36, 777, 240, 0, 8.5, 12, mist);
  await caption('Fictional company and data', 316, 777, 260, 0, 8.5, 12, mist);
  await combo('Alignment').selectOption('right');
  if (restoreSnap) await snap.click();
}
