import {newTable, tableLimits, tableText} from './data-values.js';
import {readCsvFile} from './csv.js';
import {validPageId} from './navigation.js';
import {paintColor, validPaintColor} from './paint-colors.js';
import {templateKeyPattern, validTemplateColorInputs} from './template-keys.js';
export {maxTemplateColorInputs, validTemplateColorInputs} from './template-keys.js';
import type {ColorOverrides} from './scene-model.js';
import type {ImageKeys, ImageValues, TemplatePhotoView} from './template-images.js';
import {imageInputSchema, photoSlotKeys, validatePhotoInput} from './template-images.js';
export {readTemplatePhoto, templatePhotoFrames} from './template-images.js';
export const maxTemplateJsonBytes = 20_000_000;

export type TemplateMode = 'dataset' | 'values';
export type TemplateInput = {tableId: string; key: string; mode: TemplateMode; paginate?: boolean; columns: {id: string; key: string}[]};
export type TemplateTable = {name: string; columns: {id: string; label: string; calculation?: unknown}[]; rows: string[][]};
export type TemplateReport = TemplatePhotoView & {
  title: string; tables: Record<string, TemplateTable>; templateInputs?: TemplateInput[];
  templateColorInputs?: Readonly<Record<string, string>>; colorOverrides?: ColorOverrides;
};
export type NamedValue = {label: string; sample: string};
export type TemplateUpdates = Record<string, string[][]>;
export type TemplateColorValues = Readonly<Record<string, string | null>>;
export type TemplateDataInput = {
  datasets?: Readonly<Record<string, Record<string, string | number | null>[]>>;
  values?: Readonly<Record<string, Record<string, string | number | null>>>;
  images?: ImageValues; colors?: TemplateColorValues;
};
type TemplateField = {key: string; index: number; label: string};
type InputGroup = TemplateInput & {table: TemplateTable; fields: TemplateField[]};

const object = (value: unknown): value is Record<string, unknown> =>
  !!value && typeof value === 'object' && !Array.isArray(value);
const unique = (values: readonly unknown[]) => new Set(values).size === values.length;

export function dataKey(label: string, fallback: string) {
  const words = label.match(/[A-Za-z0-9]+/g);
  if (!words) return fallback;
  const key = words.map((word, index) => index ? word[0].toUpperCase() + word.slice(1) : word[0].toLowerCase() + word.slice(1)).join('');
  return (/^[A-Za-z]/.test(key) ? key : fallback + key).slice(0, 64);
}

export const maxNamedValues = tableLimits.columns - 1;

export async function readDatasetSource(file: File) {
  const name = file.name.replace(/\.csv$/i, '').trim().normalize('NFC');
  if (!name || !tableText(name)) throw Error('Give the CSV file a valid dataset name.');
  const [headers, ...rows] = await readCsvFile(file);
  const labels = headers.map(header => header.trim());
  if (labels.some(label => !label) || !unique(labels.map(label => label.toLowerCase())))
    throw Error('Give each CSV column a unique, nonempty header.');
  const table = newTable(name, headers.length, 0);
  table.columns.forEach((column, index) => {column.label = labels[index];});
  table.rows = rows;
  return table;
}

export function createNamedSource(name: string, values: readonly NamedValue[]) {
  const title = name.trim().normalize('NFC');
  if (!title || !tableText(title)) throw Error('Enter a valid name for the group.');
  if (!values.length || values.length > maxNamedValues) throw Error('Add between 1 and ' + maxNamedValues + ' named values.');
  const fields = values.map(({label, sample}) => ({label: label.trim().normalize('NFC'), sample: sample.trim().normalize('NFC')}));
  if (fields.some(field => !field.label || !field.sample || !tableText(field.label) || !tableText(field.sample)))
    throw Error('Enter a name and sample text for each value.');
  if (!unique(fields.map(field => field.label.toLowerCase()))) throw Error('Give each value a different name.');
  const table = newTable(title, fields.length + 1, 1);
  table.columns[0].label = 'Row key';
  table.rows[0] = ['Report', ...fields.map(field => field.sample)];
  fields.forEach((field, index) => {table.columns[index + 1].label = field.label;});
  return table;
}

export function namedTextField(tableId: string, table: TemplateTable, columnId: string) {
  if (table.rows.length !== 1 || !inputColumns(table, 'values').some(column => column.id === columnId))
    throw Error('Choose a named value from a one-row source.');
  return {id: 1, kind: 'cell', tableId, labelColumn: table.columns[0].id,
    valueColumn: columnId, rowLabel: table.rows[0][0].trim()} as const;
}

export function inputColumns(table: TemplateTable, mode: TemplateMode) {
  return table.columns.filter((column, index) => !column.calculation && (mode !== 'values' || index !== 0));
}

export function validInputDefinitions(inputs: unknown): inputs is TemplateInput[] | undefined {
  if (inputs === undefined) return true;
  return Array.isArray(inputs) && inputs.every(input => object(input)
    && validPageId(input.tableId) && typeof input.key === 'string' && templateKeyPattern.test(input.key)
    && (input.mode === 'dataset' || input.mode === 'values') && (input.paginate === undefined || (input.mode === 'dataset' && typeof input.paginate === 'boolean'))
    && Array.isArray(input.columns) && input.columns.length > 0
    && input.columns.every(column => object(column) && validPageId(column.id)
      && typeof column.key === 'string' && templateKeyPattern.test(column.key))
    && unique(input.columns.map(column => column.id)) && unique(input.columns.map(column => column.key)))
    && unique(inputs.map(input => input.tableId)) && unique(inputs.map(input => input.key));
}

function templateColors(report: TemplateReport) {
  const inputs = report.templateColorInputs;
  if (!validTemplateColorInputs(inputs)) throw Error('Use unique template color keys beginning with a letter.');
  return Object.entries(inputs ?? {});
}

export function applyTemplateColors(report: TemplateReport, values?: TemplateColorValues) {
  if (values === undefined) return;
  const overrides = {...report.colorOverrides};
  for (const [source, key] of templateColors(report)) {
    const replacement = values[key]?.toLowerCase();
    if (replacement && replacement !== source) overrides[source] = replacement;
    else delete overrides[source];
  }
  if (Object.keys(overrides).length) report.colorOverrides = overrides;
  else delete report.colorOverrides;
}

export function inspectTemplateData(report: TemplateReport, definitions = report.templateInputs ?? []) {
  if (!validInputDefinitions(definitions)) throw Error('Use unique input and column keys that begin with a letter and contain only letters, numbers, or underscores.');
  const groups: {datasets: InputGroup[]; values: InputGroup[]} = {datasets: [], values: []};
  for (const input of definitions) {
    const table = Object.hasOwn(report.tables, input.tableId) && report.tables[input.tableId];
    if (!table) throw Error('The source table for ' + input.key + ' is missing.');
    if (input.mode === 'values' && (!table.rows.length || table.rows.length !== 1 || !table.rows[0][0].trim() || table.columns[0].calculation))
      throw Error('“' + table.name + '” needs one row with a fixed label in its first column to provide named values.');
    const columns = inputColumns(table, input.mode);
    const mappings = new Map(input.columns.map(column => [column.id, column.key]));
    if (columns.length !== mappings.size || columns.some(column => !mappings.has(column.id)))
      throw Error('The columns in “' + table.name + '” changed. Update its template input keys.');
    const fields = columns.map(column => ({key: mappings.get(column.id)!,
      index: table.columns.indexOf(column), label: column.label}));
    groups[input.mode === 'dataset' ? 'datasets' : 'values'].push({...input, table, fields});
  }
  return groups;
}

function record(fields: TemplateField[]) {
  return {type: 'object', additionalProperties: false, required: fields.map(field => field.key),
    properties: Object.fromEntries(fields.map(({key, label}) => [key, {title: label,
      anyOf: [{type: 'string', maxLength: tableLimits.cell}, {type: 'number'}, {type: 'null'}]}]))};
}

export function describeTemplateData(report: TemplateReport, definitions?: TemplateInput[], imageKeys?: ImageKeys) {
  const {datasets, values} = inspectTemplateData(report, definitions);
  const sampleRow = (fields: TemplateField[], row: string[]) => Object.fromEntries(fields.map(({key, index}) => [key, row[index]]));
  const schema = {$schema: 'https://json-schema.org/draft/2020-12/schema', title: report.title,
    type: 'object', additionalProperties: false, required: [] as string[], properties: {} as Record<string, object>};
  const sample: TemplateDataInput = {};
  if (datasets.length) {
    schema.required.push('datasets');
    schema.properties.datasets = {type: 'object', additionalProperties: false, required: datasets.map(({key}) => key),
      properties: Object.fromEntries(datasets.map(({key, fields}) => [key, {type: 'array', maxItems: tableLimits.rows, items: record(fields)}]))};
    sample.datasets = Object.fromEntries(datasets.map(({key, fields, table}) => [key, table.rows.map(row => sampleRow(fields, row))]));
  }
  if (values.length) {
    schema.required.push('values');
    schema.properties.values = {type: 'object', additionalProperties: false, required: values.map(({key}) => key),
      properties: Object.fromEntries(values.map(({key, fields}) => [key, record(fields)]))};
    sample.values = Object.fromEntries(values.map(({key, fields, table}) => [key, sampleRow(fields, table.rows[0])]));
  }
  const images = photoSlotKeys(report, imageKeys);
  if (images.length) {
    schema.required.push('images');
    schema.properties.images = {type: 'object', additionalProperties: false, required: images,
      properties: Object.fromEntries(images.map(key => [key, imageInputSchema()]))};
    sample.images = Object.fromEntries(images.map(key => [key, null]));
  }
  const colors = templateColors(report);
  if (colors.length) {
    schema.required.push('colors');
    schema.properties.colors = {type: 'object', additionalProperties: false, required: colors.map(([, key]) => key),
      properties: Object.fromEntries(colors.map(([source, key]) => [key, {title: key,
        description: 'Replacement for ' + source + '. Use null for the authored color.',
        anyOf: [{type: 'string', pattern: '^#[0-9a-fA-F]{6}$'}, {type: 'null'}]}]))};
    sample.colors = Object.fromEntries(colors.map(([source, key]) => {
      const current = paintColor(report.colorOverrides, source);
      return [key, current === source ? null : current];
    }));
  }
  return {schema, sample};
}

function checkKeys(value: unknown, keys: readonly string[], label: string): asserts value is Record<string, unknown> {
  if (!object(value)) throw Error(label + ' must be an object.');
  const missing = keys.find(key => !Object.hasOwn(value, key));
  if (missing !== undefined) throw Error(label + ' is missing “' + missing + '”.');
  const unknown = Object.keys(value).find(key => !keys.includes(key));
  if (unknown !== undefined) throw Error(label + ' has an unknown key “' + unknown + '”.');
}

function fillRow(target: string[], row: unknown, fields: TemplateField[], label: string) {
  checkKeys(row, fields.map(field => field.key), label);
  for (const {key, index} of fields) {
    const value = row[key];
    if (value !== null && typeof value !== 'string' && !(typeof value === 'number' && Number.isFinite(value)))
      throw Error(label + ' “' + key + '” must be text, a number, or null.');
    const cell = value === null ? '' : String(value);
    if (!tableText(cell)) throw Error(label + ' “' + key + '” exceeds the cell length limit or uses unsupported characters.');
    target[index] = cell;
  }
  return target;
}

export function readTemplateInput(report: TemplateReport, input: unknown, definitions?: TemplateInput[], imageKeys?: ImageKeys) {
  const {datasets, values} = inspectTemplateData(report, definitions);
  const images = photoSlotKeys(report, imageKeys);
  const colors = templateColors(report);
  const sections = [datasets.length && 'datasets', values.length && 'values', images.length && 'images',
    colors.length && 'colors'].filter(section => typeof section === 'string');
  checkKeys(input, sections, 'Template data');
  const colorValues: Record<string, string | null> | undefined = colors.length ? {} : undefined;
  let imageValues: ImageValues | undefined;
  if (colorValues) {
    checkKeys(input.colors, colors.map(([, key]) => key), 'Colors');
    for (const [, key] of colors) {
      const value = input.colors[key];
      if (value !== null && (typeof value !== 'string' || !validPaintColor(value.toLowerCase())))
        throw Error('Color “' + key + '” must be a six-digit hex color such as #2457d6 or null.');
      colorValues[key] = value;
    }
  }
  if (images.length) {
    checkKeys(input.images, images, 'Images');
    validatePhotoInput(report, input.images);
    imageValues = input.images;
  }
  const updates: TemplateUpdates = {};
  if (datasets.length) {
    checkKeys(input.datasets, datasets.map(entry => entry.key), 'Datasets');
    for (const {key, tableId, table, fields} of datasets) {
      const rows = input.datasets[key];
      if (!Array.isArray(rows) || rows.length > tableLimits.rows)
        throw Error('Dataset “' + key + '” must be an array of at most ' + tableLimits.rows + ' rows.');
      updates[tableId] = rows.map((row, index) => fillRow(Array<string>(table.columns.length).fill(''), row, fields,
        'Dataset “' + key + '”, row ' + (index + 1)));
    }
  }
  if (values.length) {
    checkKeys(input.values, values.map(entry => entry.key), 'Values');
    for (const {key, tableId, table, fields} of values)
      updates[tableId] = [fillRow(table.rows[0].slice(), input.values[key], fields, 'Values “' + key + '”')];
  }
  return {updates, imageValues, colorValues};
}

export function bindTemplateData(report: TemplateReport, input: unknown, definitions?: TemplateInput[], imageKeys?: ImageKeys) {
  return readTemplateInput(report, input, definitions, imageKeys).updates;
}
