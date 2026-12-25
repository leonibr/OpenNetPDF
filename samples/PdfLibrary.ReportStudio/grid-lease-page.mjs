export async function authorGridLeasePage(controls, layer, due) {
  const {button, combo, glyph, set, placeTextBaseline, drawRectangle, caption, image, watermark} = controls;
  const snap = button('Snap');
  const restoreSnap = await snap.getAttribute('aria-pressed') === 'true';
  if (restoreSnap) await snap.click();
  const night = '#0e1a2c', slate = '#4a586b';
  const align = async (text, x, y) => {
    await placeTextBaseline(text, 'X', x);
    await placeTextBaseline(text, 'Y', y);
  };
  await layer('Rectangle');
  await set('Path fill', '#f1f3f2');
  await layer('FICTIONAL DISPATCH STUDY');
  await set('Text', 'The Grid at Dusk');
  await combo('Font').selectOption('0');
  await set('Size (pt)', '10');
  await align('The Grid at Dusk', 36, 44);
  await caption('3', 336, 44, 40, 1, 10, 13, night);
  await combo('Alignment').selectOption('right');

  await layer('Trial 30 MW.');
  await set('Size (pt)', '42');
  await set('Wrap width (pt)', '350');
  await align('Trial 30 MW.', 34, 96);
  await layer('Battery lease scenarios');
  await button('Insert linked alternatives').click();
  await glyph('Not 20, not 40.').waitFor();
  await set('Wrap width (pt)', '350');
  await align('Not 20, not 40.', 34, 140);
  await layer('Approve $240,000 to lease a battery for 45 days from 18 January 2027. It would cover 81 of the 85 MWh missing from an average calm evening.');
  await set('Wrap width (pt)', '338');
  await set('Leading (pt)', '18');
  await align(/^Approve \$240,000/, 36, 168);

  await image('Solar farm', 396, 0, 216, 196, 'rectangle');
  await set('Y focus (%)', '80');
  await watermark('FICTIONAL REPORT', 414, 146, 18, 62, -17, '#ffffff');
  await caption('Photo: Anonim Zero, Pexels', 414, 209, 162, 0, 8.5, 12, slate);
  await combo('Alignment').selectOption('right');

  await layer('Battery lease scenarios');
  await controls.properties.getByRole('checkbox', {name: 'Show comparison legend'}).uncheck();
  await controls.properties.getByRole('checkbox', {name: 'Show assumptions line'}).uncheck();
  await align('The last 10 MW costs far more than the shortfall it removes', 36, 534);
  await button('Insert linked methodology').click();
  await set('Wrap width (pt)', '540');
  await set('Fill', slate);
  await align(/^Fictional data, modeled/, 36, 749);
  await caption(due, 36, 775, 540, 0, 10, 13, slate);

  await caption('What each reserve would cover', 36, 250, 450, 1, 18, 23, night);
  for (const [x, label, color] of [[36, 'Covered by reserve', '#2a9d8f'], [184, 'Still short', '#ff7a45']]) {
    await drawRectangle(color, x, 263.2, x + 15, 267);
    await drawRectangle(color, x, 268.2, x + 15, 272);
    await caption(label, x + 21, 272, 125, 0, 11.5, 15, night);
  }
  await caption('One bar is 1 MWh', 430, 272, 146, 0, 11.5, 15, night);
  await combo('Alignment').selectOption('right');
  if (restoreSnap) await snap.click();
}
