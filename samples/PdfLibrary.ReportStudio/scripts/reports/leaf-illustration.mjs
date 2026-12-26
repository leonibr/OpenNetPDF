import assert from 'node:assert/strict';

export async function refineLeafIllustration(page, controls, sourceCover) {
  const {button, properties, paper, set} = controls;
  const layers = page.locator('#nav-scroll');
  const layer = name => layers.getByRole('button', {name, exact: true});
  const tint = sourceCover.items.find(item => item.name === 'Tint');
  const ribbons = sourceCover.items.filter(item => item.name === 'Vector shape');
  assert.equal(ribbons.length, 19);

  async function applyPath(selected, commands) {
    const id = await selected.evaluate(node => node.closest('[data-layer-id]').dataset.layerId);
    const element = paper.locator('[data-item=' + JSON.stringify(id) + ']');
    const value = await element.evaluate((node, {commands, height}) => {
      const root = node.closest('#paper').querySelector('svg');
      const inverse = node.getScreenCTM().inverse().multiply(root.getScreenCTM());
      const letters = {move: 'M', line: 'L', curve: 'C', close: 'Z'};
      return commands.map(({op, values}) => {
        const points = [];
        for (let index = 0; index < values.length; index += 2) {
          const point = new DOMPoint(values[index], height - values[index + 1]).matrixTransform(inverse);
          points.push(point.x.toFixed(6), point.y.toFixed(6));
        }
        return letters[op] + points.join(' ');
      }).join(' ');
    }, {commands, height: sourceCover.height});
    const field = properties.getByLabel('Path data (SVG)', {exact: true});
    if (!await field.isVisible()) await properties.getByText('SVG path data', {exact: true}).click();
    await field.fill(value);
    await button('Apply path data').click();
  }

  function ribbonGeometry(item) {
    const rim = item.commands.filter(command => command.op === 'move' || command.op === 'line').map(command => command.values);
    assert.ok(rim.length >= 4 && rim.length % 2 === 0);
    const path = rim.slice(0, rim.length / 2).map(([x, y], index) => {
      const [otherX, otherY] = rim.at(-1 - index);
      return {op: index ? 'line' : 'move', values: [(x + otherX) / 2, (y + otherY) / 2]};
    });
    const width = index => Math.hypot(rim[index][0] - rim.at(-1 - index)[0], rim[index][1] - rim.at(-1 - index)[1]);
    return {path, start: width(0).toFixed(3), end: width(path.length - 1).toFixed(3)};
  }

  async function setProfile(ribbon) {
    await set('Stroke width (pt)', ribbon.start);
    await set('Stroke opacity (%)', '100');
    await properties.getByRole('checkbox', {name: 'Tapered stroke'}).check();
    await set('Stroke end width (pt)', ribbon.end);
  }

  await layer('Leaf half tint').click();
  await applyPath(layer('Leaf half tint'), tint.commands.filter(command =>
    ['move', 'line', 'curve', 'close'].includes(command.op)));
  await layer('Leaf veins').click();
  await button('Edit group').click();
  for (const [index, native] of ribbons.slice(0, -1).entries()) {
    const vein = layer('Leaf vein ' + (index + 1));
    await vein.click();
    const ribbon = ribbonGeometry(native);
    await applyPath(vein, ribbon.path);
    if (index === 0) {
      await setProfile(ribbon);
      await button('Update style from selection').click();
    }
  }
  await layer('Leaf vein 18').press('Escape');
  const midrib = layer('Leaf midrib');
  await midrib.click();
  const ribbon = ribbonGeometry(ribbons.at(-1));
  await applyPath(midrib, ribbon.path);
  await setProfile(ribbon);
}
