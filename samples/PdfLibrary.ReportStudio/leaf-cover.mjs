import {refineLeafIllustration} from './leaf-illustration.mjs';

// The sample's ovate blade proportions, with its base raised into the cover trim.
const turn = 27 * Math.PI / 180;
function blade(position, side) {
  const half = position <= 0 || position >= 1 ? 0
    : 202.5 * Math.sin(Math.PI * position ** .7) ** .9;
  const across = side * half + 14 * Math.sin(Math.PI * position);
  const along = position * 765;
  return {x: 222 + along * Math.sin(turn) + across * Math.cos(turn),
    y: 776 - (along * Math.cos(turn) - across * Math.sin(turn)) * .962};
}

// The Pen tool makes mirrored handles. Estimate each outgoing tangent from
// adjacent samples and use shorter handles where the anchor spacing changes.
function smoothPoints(trace, positions) {
  return positions.map((position, index) => {
    const point = trace(position);
    if (!index || index === positions.length - 1) return point;
    const before = trace(position - .0001), after = trace(position + .0001);
    const left = position - positions[index - 1], right = positions[index + 1] - position;
    const carry = Math.sign(right) * Math.min(Math.abs(left), Math.abs(right)) / .0006;
    return {...point, outgoing: {
      x: point.x + (after.x - before.x) * carry,
      y: point.y + (after.y - before.y) * carry
    }};
  });
}

const leftSide = [0, .06, .15, .28, .43, .59, .74, .88, 1];
const rightSide = [1, .86, .71, .56, .42, .29, .17, .07, 0];

export const photoPlacementFields = ['Photo left (pt)', 'Photo top (pt)', 'Photo width (pt)', 'Photo height (pt)'];

export async function placeLeafPhoto({properties, set}, image, bounds) {
  const positions = await image.evaluate((node, [x, y, width, height]) => {
    const svg = node.closest('#paper').querySelector('svg');
    const outer = node.closest('[data-item]');
    const inverse = outer.getScreenCTM().inverse().multiply(svg.getScreenCTM());
    const start = new DOMPoint(x, y).matrixTransform(inverse);
    const end = new DOMPoint(x + width, y + height).matrixTransform(inverse);
    return [start.x, start.y, end.x - start.x, end.y - start.y];
  }, bounds);
  const mode = properties.getByRole('checkbox', {name: 'Position photo independently of mask'});
  await mode.check();
  for (const [index, field] of photoPlacementFields.entries()) await set(field, positions[index].toFixed(6));
}

export async function placeLeafMask({properties, button}, image, source, height) {
  const path = await image.evaluate((node, {source, height}) => {
    const svg = node.closest('#paper').querySelector('svg');
    const layer = node.closest('[data-item]');
    const inverse = layer.getScreenCTM().inverse().multiply(svg.getScreenCTM());
    const commands = {move: 'M', line: 'L', curve: 'C', close: 'Z'};
    const clip = source.findIndex(command => command.op === 'clip');
    return source.slice(0, clip).filter(command => commands[command.op]).map(command => {
      const points = [];
      for (let index = 0; index < command.values.length; index += 2) {
        const point = new DOMPoint(command.values[index], height - command.values[index + 1]).matrixTransform(inverse);
        points.push(point.x.toFixed(6), point.y.toFixed(6));
      }
      return commands[command.op] + points.join(' ');
    }).join(' ');
  }, {source, height});
  const outline = properties.getByLabel('Mask path data (SVG)', {exact: true});
  if (!await outline.isVisible()) await properties.getByText('Mask path data', {exact: true}).click();
  await outline.fill(path);
  await button('Apply mask path').click();
}

export async function authorLeafCover(page, controls, sourceCover) {
  const {button, combo, drawRectangle, penPath, caption, watermark, set} = controls;
  const forest = '#1f3a2c', cream = '#f7f1e2';
  await drawRectangle('#f0b94f', 2, 2, 610, 790);
  const snap = button('Snap');
  if (await snap.getAttribute('aria-pressed') === 'true') await snap.click();
  const outline = [
    ...smoothPoints(position => blade(position, -1), leftSide),
    ...smoothPoints(position => blade(position, 1), rightSide).slice(1, -1)
  ];

  await button('Place image').click();
  await button('Greenhouse crops').click();
  await page.locator('#image-dialog').waitFor({state: 'hidden'});
  await penPath(outline, true);
  await button('Layers').click();
  const layer = name => page.locator('#nav-scroll').getByRole('button', {name, exact: true});
  await layer('Greenhouse crops').click({modifiers: ['Shift']});
  await button('Use path as photo mask').click();
  await set('Layer name', 'Leaf photograph');
  await set('X focus (%)', '55');

  const tint = [
    ...smoothPoints(position => blade(position, 0), [0, .25, .5, .75, 1]),
    ...smoothPoints(position => blade(position, .97), rightSide).slice(1, -1)
  ];
  await penPath(tint, true);
  await set('Layer name', 'Leaf half tint');
  await set('Path fill', forest);
  await set('Fill opacity (%)', '24');

  const names = [];
  for (let pair = 0; pair < 9; pair++) {
    const root = .055 + .8 * pair / 9;
    for (const side of [-1, 1]) {
      const name = 'Leaf vein ' + (names.length + 1);
      await penPath(smoothPoints(reach => blade(root + .14 * reach ** 1.4, side * .9 * reach),
        [0, .22, .45, .68, .86, 1]));
      await set('Layer name', name);
      names.push(name);
      if (names.length === 1) {
        await set('Line color', cream);
        await set('Stroke width (pt)', '1.25');
        await set('Stroke opacity (%)', '80');
        await combo('Line ends').selectOption('round');
        await button('Save as shape style').click();
        await page.getByText('Manage shape style', {exact: true}).click();
        await set('Shape style name', 'Cream leaf veins');
      }
    }
  }
  for (const [index, name] of names.entries())
    await layer(name).click({modifiers: index ? ['Shift'] : []});
  await combo('Shape style').selectOption({label: 'Cream leaf veins'});
  await button('Group').click();
  await set('Layer name', 'Leaf veins');

  await penPath(smoothPoints(position => blade(position, 0), [.016, .25, .5, .75, .983]));
  await set('Layer name', 'Leaf midrib');
  await set('Line color', cream);
  await set('Stroke width (pt)', '2.6');
  await set('Stroke opacity (%)', '87');
  await combo('Line ends').selectOption('round');

  // Return the blade to its original proportions and let it bleed past trim.
  // Drawing in the page first keeps every anchor accessible at Fit Page zoom.
  for (const [index, name] of ['Leaf photograph', 'Leaf half tint', 'Leaf veins', 'Leaf midrib'].entries())
    await layer(name).click({modifiers: index ? ['Shift'] : []});
  await button('Group').click();
  await set('Layer name', 'Leaf cover artwork');
  await button('Top left').click();
  const height = controls.properties.getByLabel('Height (pt)', {exact: true});
  await set('Height (pt)', String(Number(await height.inputValue()) / .962));
  await button('Automatic pivot').click();

  await button('Edit group').click();
  const photoLayer = layer('Leaf photograph');
  await photoLayer.click();
  const photoId = await photoLayer.evaluate(node => node.closest('[data-layer-id]').dataset.layerId);
  const leafPhoto = controls.paper.locator('[data-item=' + JSON.stringify(photoId) + '] image');
  const originalPhoto = sourceCover.items.find(item => item.name === 'crops');
  const [photoX, photoY, photoWidth, photoHeight] = originalPhoto.commands.find(command => command.op === 'image').values;
  await placeLeafPhoto(controls, leafPhoto, [photoX, sourceCover.height - photoY - photoHeight, photoWidth, photoHeight]);
  await placeLeafMask(controls, leafPhoto, originalPhoto.commands, sourceCover.height);
  await refineLeafIllustration(page, controls, sourceCover);
  await layer('Leaf midrib').press('Escape');

  await watermark('FICTIONAL TRIAL', 74, 656, 28, 22, -70, forest);
  await caption('How a leaf\nlearns\nsummer', 33, 118, 399, 2, 80, 75, forest);
  await caption('Three bays of spinach, two weights of shade cloth and one hot spell.', 36, 308, 176, 2, 16, 21, forest);
  await caption('Field notebook\nGlasshouse No. 7', 36, 698, 180, 2, 13, 17, forest);
  await caption('6 July to\n16 August 2026', 36, 744, 160, 2, 12, 16, forest);
  await caption('Photo: Mark Stebnicki, Pexels', 431, 760, 145, 0, 9, 13, forest);
  await combo('Alignment').selectOption('right');
  if (await snap.getAttribute('aria-pressed') === 'false') await snap.click();
}
