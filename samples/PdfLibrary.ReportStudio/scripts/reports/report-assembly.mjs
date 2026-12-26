import assert from 'node:assert/strict';
import {join} from 'node:path';

export function assemblyControls(page, output) {
  const paper = page.locator('#paper');
  const properties = page.locator('#properties');
  const button = name => page.getByRole('button', {name, exact: true});
  const combo = name => page.getByRole('combobox', {name, exact: true});
  const glyph = value => paper.getByText(value, {exact: true});

  async function set(name, value) {
    const input = properties.getByLabel(name, {exact: true});
    await input.fill(value);
    await input.press('Tab');
  }
  async function placeTextBaseline(text, axis, coordinate) {
    const match = text instanceof RegExp ? paper.getByText(text).first() : glyph(text);
    const point = await match.evaluate(node => {
      const svg = node.closest('#paper').querySelector('svg');
      const matrix = svg.getScreenCTM().inverse().multiply(node.getScreenCTM());
      const {x, y} = new DOMPoint().matrixTransform(matrix);
      return {X: x, Y: y};
    });
    const label = axis + ' (pt)';
    const position = Number(await properties.getByLabel(label, {exact: true}).inputValue());
    await set(label, String(position + coordinate - point[axis]));
  }
  async function point(x, y) {
    return paper.locator('svg').first().evaluate((svg, position) => {
      const screen = new DOMPoint(...position).matrixTransform(svg.getScreenCTM());
      return {x: screen.x, y: screen.y};
    }, [x, y]);
  }
  async function drawRectangle(color, x, y, right, bottom) {
    await page.locator('[data-tool=shape]').click();
    const start = await point(x, y);
    const end = await point(right, bottom);
    await page.mouse.move(start.x, start.y);
    await page.mouse.down();
    await page.mouse.move(end.x, end.y, {steps: 9});
    await page.mouse.up();
    await set('Path fill', color);
  }
  async function penPath(anchors, closed = false) {
    await button('Pen tool').click();
    for (const {x, y, outgoing} of anchors) {
      const at = await point(x, y);
      if (!outgoing) {
        await page.mouse.click(at.x, at.y);
        continue;
      }
      const handle = await point(outgoing.x, outgoing.y);
      await page.mouse.move(at.x, at.y);
      await page.mouse.down();
      await page.mouse.move(handle.x, handle.y);
      await page.mouse.up();
    }
    if (closed) {
      const first = await point(anchors[0].x, anchors[0].y);
      await page.mouse.click(first.x, first.y);
    } else await page.keyboard.press('Enter');
    await properties.getByLabel('Layer name', {exact: true}).waitFor();
  }
  async function caption(value, x, y, width, font, size, leading, ink) {
    await button('Text').click();
    const at = await point(x, y);
    await page.mouse.click(at.x, at.y);
    await button('Top left').click();
    await set('Width (pt)', String(width));
    await set('Height (pt)', String(leading * 4));
    await button('Automatic pivot').click();
    await set('Text', value);
    await combo('Font').selectOption(String(font));
    await set('Size (pt)', String(size));
    await set('Leading (pt)', String(leading));
    await set('Fill', ink);
  }
  async function importPages(file, keep) {
    await page.locator('#import-pages-file').setInputFiles(file);
    const dialog = page.getByRole('dialog', {name: 'Import report pages'});
    await dialog.getByRole('checkbox', {name: keep[0], exact: true}).waitFor();
    for (const check of await dialog.getByRole('checkbox').all())
      if (!keep.includes(await check.evaluate(node => node.parentElement.textContent))) await check.uncheck();
    await dialog.getByRole('button', {name: 'Import selected pages'}).click();
    await page.getByText(keep.length === 1 ? 'Page imported' : keep.length + ' pages imported', {exact: true}).waitFor();
  }
  async function image(name, x, y, width, height, mask) {
    await button('Place image').click();
    await button(name).click();
    await button('Crop photo').click();
    await combo('Mask').selectOption(mask);
    await set('Crop width (pt)', String(width));
    await set('Crop height (pt)', String(height));
    await set('X (pt)', String(x));
    await set('Y (pt)', String(y));
  }
  async function watermark(text, x, y, size, opacity, angle, color) {
    await button('Add watermark').click();
    const dialog = page.getByRole('dialog', {name: 'Add watermark'});
    await dialog.getByLabel('Watermark text', {exact: true}).fill(text);
    await dialog.getByLabel('Position', {exact: true}).selectOption('baseline');
    for (const [label, value] of [
      ['Size (pt)', size], ['Opacity (%)', opacity], ['Angle (°)', angle], ['Color', color],
      ['Baseline X from left (pt)', x], ['Baseline Y from top (pt)', y]
    ]) await dialog.getByLabel(label, {exact: true}).fill(String(value));
    await dialog.getByRole('button', {name: 'Add watermark', exact: true}).click();
    await dialog.waitFor({state: 'hidden'});
    await glyph(text).waitFor();
  }
  async function dataField(needle, {table, label, column, row, kind = 'cell', other = '', last = false,
    subtract, firstRow, rowLimit, factor, floorAtZero, format, decimals, comparison, extreme}) {
    const text = properties.getByRole('textbox', {name: 'Text', exact: true});
    await page.waitForFunction(value =>
      Array.from(document.querySelectorAll('#properties folio-paragraph-inspector textarea, #properties folio-line-typography textarea'))
        .some(input => input.checkVisibility() && input.value.includes(value)), needle);
    await text.evaluate((input, {needle, last}) => {
      const start = last ? input.value.lastIndexOf(needle) : input.value.indexOf(needle);
      if (start < 0) throw Error('Cannot find the report value ' + needle);
      input.focus();
      input.setSelectionRange(start, start + needle.length);
    }, {needle, last});
    await button('Insert data field').click();
    const dialog = page.getByRole('dialog', {name: 'Insert data field'});
    const select = name => dialog.getByRole('combobox', {name, exact: true});
    await select('Source table').selectOption({label: table});
    await select('Calculation').selectOption(kind);
    await select(kind === 'extreme' ? 'Return column' : 'Value column').selectOption({label: column});
    if (kind === 'extreme') {
      await select('Rank by column').selectOption({label: extreme.column});
      await select('Choose row with').selectOption(extreme.direction);
      if (extreme.also) {
        await dialog.getByRole('checkbox', {name: 'Require one row to lead in both columns'}).check();
        await select('Second ranking column').selectOption({label: extreme.also.column});
        await select('Second ranking direction').selectOption(extreme.also.direction);
        await dialog.getByRole('textbox', {name: 'Text if no single row leads both'}).fill(extreme.also.otherwiseText);
      } else if (extreme.tieText) {
        await dialog.getByRole('textbox', {name: 'Text if tied (optional)'}).fill(extreme.tieText);
      }
    } else if (kind === 'sum') {
      if (subtract) await select('Subtract column').selectOption({label: subtract});
      for (const [name, value] of [['First source row', firstRow], ['Rows to include', rowLimit], ['Multiply total by', factor]])
        if (value !== undefined) await dialog.getByRole('spinbutton', {name, exact: true}).fill(String(value));
      if (floorAtZero) await dialog.getByRole('checkbox', {name: 'Count positive values only'}).check();
    } else {
      await select('Row label column').selectOption({label});
      await select('Source row').selectOption(row);
      if (kind === 'row-difference') await select('Subtract column').selectOption({label: subtract});
      if (kind === 'comparison') {
        const {against = 'row', less, equal, greater} = comparison;
        await select('Compare with').selectOption(against);
        for (const [name, value] of [['Text if lower', less], ['Text if equal', equal], ['Text if higher', greater]])
          await dialog.getByRole('textbox', {name, exact: true}).fill(value);
      }
      if (['gap', 'difference'].includes(kind) || (kind === 'comparison' && comparison.against !== 'minimum'))
        await select('Comparison row').selectOption(other);
    }
    if (format) {
      await select('Display format').selectOption(format);
      await dialog.getByRole('spinbutton', {name: 'Decimal places'}).fill(String(decimals));
    }
    await dialog.getByRole('button', {name: 'Insert field', exact: true}).click();
    await page.getByText('Data field inserted', {exact: true}).waitFor();
  }

  async function createHiddenLookup(name, rows, applyTable) {
    await button('Insert table').click();
    await page.getByLabel('Table name').fill(name);
    await button('Create table').click();
    await button('Edit cells').click();
    const csv = rows.map(row => row.map(value => '"' + value.replaceAll('"', '""') + '"').join(',')).join('\n');
    await page.locator('#table-csv-file').setInputFiles({name: 'lookup.csv', mimeType: 'text/csv', buffer: Buffer.from(csv)});
    const sheet = page.getByRole('dialog', {name: 'Edit table data'});
    await sheet.getByRole('status').filter({hasText: `${rows.length - 1} CSV rows loaded`}).waitFor();
    await applyTable();
    await button('Layers').click();
    await page.locator('#nav-scroll .layer').filter({has: button(name)}).getByRole('button', {name: 'Hide layer'}).click();
  }

  async function bindLookupColumn(index, table, column, label) {
    const sheet = page.getByRole('dialog', {name: 'Edit table data'});
    const choice = name => sheet.getByRole('combobox', {name, exact: true});
    await sheet.getByRole('textbox', {name: 'Header ' + index, exact: true}).click();
    await choice('Calculation').selectOption('lookup');
    await choice('Calculation source table').selectOption({label: table});
    await choice('Lookup key column').selectOption({label});
    await choice('Lookup value column').selectOption({label: column});
    await choice('Row label column').selectOption({label});
  }

  async function download(action, file) {
    const pending = page.waitForEvent('download');
    pending.catch(() => {});
    const response = action === 'Export PDF' ? page.waitForResponse(candidate =>
      candidate.url().endsWith('/api/export') && candidate.request().method() === 'POST') : null;
    await button(action).click();
    if (response) {
      const result = await response;
      if (!result.ok()) assert.fail(await result.text());
    }
    const path = join(output, file);
    await (await pending).saveAs(path);
    return path;
  }

  return {paper, properties, button, combo, glyph, set, placeTextBaseline, drawRectangle, penPath, caption,
    importPages, image, watermark, dataField, createHiddenLookup, bindLookupColumn, download};
}
