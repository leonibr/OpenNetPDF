import {constants} from 'node:fs';
import {copyFile, link, mkdtemp, open, realpath, rm, writeFile} from 'node:fs/promises';
import {basename, dirname, isAbsolute, join, relative, resolve, sep} from 'node:path';
import {describeTemplateData, inputColumns, maxTemplateJsonBytes} from './wwwroot/template-data.js';
import {ensureColumnIds, validTables} from './wwwroot/tables.js';
import {photoCatalog} from './wwwroot/photo-assets.js';
import {draftTemplate} from './template-design.mjs';
import {maxTemplateBundleBytes, projectFromBundle} from './wwwroot/template-bundle.js';

export async function readJson(path) {
  const file = await open(path);
  try {
    const stats = await file.stat();
    if (!stats.isFile() || stats.size > maxTemplateJsonBytes) throw Error('Expected a JSON file under 20 MB.');
    return JSON.parse(await file.readFile({encoding: 'utf8'}));
  } finally { await file.close(); }
}

export async function readTemplate(path) {
  if (!/\.zip$/i.test(path)) return readJson(path);
  const file = await open(path);
  try {
    const stats = await file.stat();
    if (!stats.isFile() || stats.size > maxTemplateBundleBytes) throw Error('The Folio bundle is too large.');
    return projectFromBundle(await file.readFile());
  } finally { await file.close(); }
}

export function inspectDesign(project) {
  if (!project || !Array.isArray(project.pages) || !validTables(project.tables)) throw Error('This is not a valid Folio project.');
  const layer = (item, height) => {
    const block = item.textBlock;
    const chart = item.chart;
    height = item.sourceHeight ?? height;
    const placement = item.crop?.placement;
    const photoPlacement = placement ? {
      x: placement[0], y: Number((height - placement[1] - placement[3]).toFixed(6)),
      width: placement[2], height: placement[3]
    } : undefined;
    return {id: item.id, name: item.name, kind: item.kind, x: item.x, y: item.y,
      scaleX: item.scaleX, scaleY: item.scaleY, rotation: item.rotation, sourceHeight: item.sourceHeight,
      pageField: item.pageField, masterLayer: item.masterLayer, shapeStyleId: item.shapeStyleId, reading: item.reading,
      vector: item.vector, shadow: item.shadow, graphicId: item.graphicId,
      textSlotId: item.textSlotId, textSlotKey: item.textSlotKey, graphicText: item.graphicText,
      tableId: item.tableFrame?.tableId ?? chart?.binding?.tableId ?? item.reserveStudy?.tableBinding?.tableId,
      reserveStudy: item.reserveStudy,
      contents: item.contents, fields: block?.dataText?.fields ?? (block?.thread ? project.storyFields?.[block.thread] : undefined),
      fitMinSize: block?.fitMinSize, imageKey: item.templateImage, recordPhoto: item.recordPhoto, photoPlacement,
      textFrame: block ? {x: block.x, baseline: block.baseline, width: block.width, height: block.height,
        size: block.size, leading: block.leading, spaceAfter: block.spaceAfter, alignment: block.alignment,
        characterWidth: block.characterWidth, firstLineIndent: block.firstLineIndent, hangingIndent: block.hangingIndent,
        fixedLeading: block.fixedLeading, reserveSource: block.reserveSource, binding: block.binding,
        glyphFallback: block.glyphFallback,
        columns: block.columns, keepParagraphLines: block.keepParagraphLines,
        alignToBaselineGrid: block.alignToBaselineGrid, overflow: block.overflow, story: block.thread ? {id: block.thread, order: block.order} : undefined} : undefined,
      visibilityRule: item.visibilityRule, valueAxis: chart?.valueAxis, referenceLine: chart?.referenceLine,
      chart: chart ? {title: chart.title, style: chart.style, x: chart.x, y: chart.y, width: chart.width, height: chart.height,
        unit: chart.unit, axis: chart.axis, legendPlacement: chart.legendPlacement, binding: chart.binding, lineStyle: chart.lineStyle, marks: chart.marks, markTable: chart.markTable} : undefined,
      children: item.children?.map(child => layer(child, height))};
  };
  const layers = owner => owner.items.map(item => layer(item, owner.height));
  return {title: project.title, firstPageNumber: project.firstPageNumber ?? 1, readingLanguage: project.readingLanguage,
    colorInputs: Object.entries(project.templateColorInputs ?? {}).map(([source, key]) => ({source, key})),
    shapeStyles: project.shapeStyles ?? [],
    images: photoCatalog({...project, images: project.images ?? {}}).map(({key, name}) => ({key, name})),
    masters: (project.masters ?? []).map(master => ({
      id: master.id, name: master.name, width: master.width, height: master.height, baselineGrid: master.baselineGrid, layers: layers(master)
    })),
    graphics: (project.graphics ?? []).map(graphic => ({
      id: graphic.id, name: graphic.name, width: graphic.width, height: graphic.height, layers: layers(graphic)
    })),
    pages: project.pages.map(page => ({id: page.id, name: page.name, width: page.width, height: page.height,
      bookmark: page.bookmark, masterId: page.masterId, baselineGrid: page.baselineGrid, visibilityRule: page.visibilityRule, repeatFor: page.repeatFor,
      layout: page.layout, backgroundColor: page.backgroundColor,
      layers: layers(page)})),
    tables: Object.entries(project.tables).map(([id, table]) => ({id, name: table.name, rows: table.rows.length, printView: table.printView, highlights: table.highlights,
      columns: table.columns.map(column => ({id: column.id, label: column.label, calculated: Boolean(column.calculation), format: column.format}))}))};
}

export function makeTemplate(project, sources) {
  const design = inspectDesign(project);
  const template = structuredClone(project);
  template.templateInputs = sources.map(source => {
    const {id, key, mode, columns, paginate} = source;
    const table = Object.hasOwn(template.tables, id) && template.tables[id];
    if (!table) throw Error('Unknown source table ID. Inspect the Folio design for its tables.');
    ensureColumnIds(table);
    const fields = inputColumns(table, mode);
    if (columns.length !== fields.length) throw Error('Supply one input key for each ' + table.name + ' field, in table order.');
    return {tableId: id, mode, key, ...(paginate === undefined ? {} : {paginate}), columns: fields.map((column, index) => ({id: column.id, key: columns[index]}))};
  });
  return {template, ...describeTemplateData(template), title: design.title};
}

export async function authorTemplate(design) {
  const template = draftTemplate(design);
  const project = await withStudioPage(page => page.evaluate(async template => {
    const {prepareAuthoredTemplate} = await import('/studio.js');
    return prepareAuthoredTemplate(template);
  }, template));
  return {template: project, ...describeTemplateData(project)};
}

async function withStudioPage(action) {
  const {chromium} = await import(process.env.PLAYWRIGHT_MODULE || 'playwright');
  const browser = await chromium.launch(process.env.CHROMIUM_BINARY ? {executablePath: process.env.CHROMIUM_BINARY} : {});
  try {
    const page = await browser.newPage();
    const base = process.env.STUDIO_URL || 'http://127.0.0.1:5187';
    const response = await page.goto(base);
    if (!response?.ok()) throw Error('Folio Studio did not load from ' + base + '.');
    await page.locator('html[data-folio-ready="true"]').waitFor({state: 'attached', timeout: 30_000});
    return await action(page);
  } finally { await browser.close(); }
}

export function preflightReport(template, data) {
  return withStudioPage(page => page.evaluate(async ({template, data}) => {
    const {preflightTemplate} = await import('/studio.js');
    return preflightTemplate(template, data);
  }, {template, data}));
}

export function preflightFiles(template, files, read) {
  return withStudioPage(async page => {
    const project = await page.evaluateHandle(value => value, template);
    const checks = [];
    for (const data of files) {
      let values;
      try { values = await read(data); }
      catch (error) {
        checks.push({data, error: error instanceof Error ? error.message : String(error)});
        continue;
      }
      const result = await page.evaluate(async ({project, values}) => {
        const {preflightTemplate} = await import('/studio.js');
        return preflightTemplate(project, values);
      }, {project, values});
      checks.push({data, result});
    }
    return {checks};
  });
}

async function renderToFile(page, template, data, output) {
  const source = await page.evaluate(async ({template, data}) => {
    const {renderTemplate} = await import('/studio.js');
    return URL.createObjectURL(await renderTemplate(template, data));
  }, {template, data});
  let download, folder;
  try {
    [download] = await Promise.all([
      page.waitForEvent('download', {timeout: 90_000}),
      page.evaluate(source => {
        const anchor = document.createElement('a');
        anchor.href = source;
        anchor.download = 'report.pdf';
        anchor.click();
      }, source)
    ]);
    folder = await mkdtemp(join(dirname(output), '.folio-'));
    const staged = join(folder, 'report.pdf');
    await copyFile(await download.path(), staged, constants.COPYFILE_EXCL);
    await link(staged, output);
  } finally {
    if (folder) await rm(folder, {recursive: true, force: true});
    await download?.delete().catch(() => {});
    await page.evaluate(source => URL.revokeObjectURL(source), source).catch(() => {});
  }
}

export function renderPdf(template, data, output) {
  return withStudioPage(page => renderToFile(page, template, data, output));
}

export function renderFiles(template, files, read, pathFor) {
  return withStudioPage(async page => {
    const project = await page.evaluateHandle(value => value, template);
    const reports = [];
    for (const {data, output} of files) {
      try {
        await renderToFile(page, project, await read(data), await pathFor(output));
        reports.push({data, pdf: output});
      } catch (error) {
        reports.push({data, output, error: error instanceof Error ? error.message : String(error)});
      }
    }
    return {reports};
  });
}

export async function writeProject(path, project) {
  const json = JSON.stringify(project);
  if (Buffer.byteLength(json) > maxTemplateJsonBytes) throw Error('The project exceeds the 20 MB Folio file limit.');
  const temporary = await mkdtemp(join(dirname(path), '.folio-'));
  try {
    const staged = join(temporary, 'project.json');
    await writeFile(staged, json, {flag: 'wx'});
    await link(staged, path);
  } finally { await rm(temporary, {recursive: true, force: true}); }
}

export async function workspacePath(root, path, existing = true) {
  if (!path || isAbsolute(path)) throw Error('Use a relative path in the Folio workspace.');
  const candidate = resolve(root, path);
  requireInside(candidate);
  if (existing) return requireInside(await realpath(candidate));
  const parent = await realpath(dirname(candidate));
  if (parent !== root) requireInside(parent);
  return join(parent, basename(candidate));

  function requireInside(candidate) {
    const fromRoot = relative(root, candidate);
    if (!fromRoot || fromRoot === '..' || fromRoot.startsWith('..' + sep) || isAbsolute(fromRoot))
      throw Error('The path is outside the Folio workspace.');
    return candidate;
  }
}
