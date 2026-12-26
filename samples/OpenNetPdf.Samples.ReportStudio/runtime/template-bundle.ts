import {strFromU8, strToU8, unzip, zip} from 'fflate';
import {maxTemplateJsonBytes} from './template-data.js';

export type TemplateBundle = {project: object; schema: object; sample: object};

const projectFile = 'template.folio.json';
const schemaFile = 'data.schema.json';
const sampleFile = 'sample.data.json';
const entries = new Set([projectFile, schemaFile, sampleFile]);
export const maxTemplateBundleBytes = entries.size * maxTemplateJsonBytes + 65_536;

export function packTemplateBundle({project, schema, sample}: TemplateBundle) {
  const files = {
    [projectFile]: strToU8(JSON.stringify(project)),
    [schemaFile]: strToU8(JSON.stringify(schema, null, 2)),
    [sampleFile]: strToU8(JSON.stringify(sample, null, 2))
  };
  for (const [name, bytes] of Object.entries(files)) {
    if (bytes.length > maxTemplateJsonBytes) throw Error(name + ' exceeds the 20 MB Folio file limit.');
  }
  return new Promise<Uint8Array<ArrayBuffer>>((resolve, reject) => {
    zip(files, {level: 3, mtime: new Date(2000, 0, 1)}, (error, bytes) => {
      if (error) reject(error);
      else resolve(bytes);
    });
  });
}

export async function projectFromBundle(bytes: Uint8Array): Promise<unknown> {
  const found = new Set<string>();
  const invalid = () => Error('Expected a Folio bundle with template.folio.json, data.schema.json, and sample.data.json.');
  if (!bytes.length || bytes.length > maxTemplateBundleBytes) throw invalid();
  const files = await new Promise<Record<string, Uint8Array>>((resolve, reject) => {
    unzip(bytes, {filter: ({name, size, originalSize, compression}) => {
      if (!entries.has(name) || found.has(name) || originalSize <= 0 || originalSize > maxTemplateJsonBytes
          || (compression === 0 && size !== originalSize)) throw invalid();
      found.add(name);
      return name === projectFile;
    }}, (error, files) => {
      if (error) reject(invalid());
      else resolve(files);
    });
  });
  const project = files[projectFile];
  if (found.size !== entries.size || !project?.length || project.length > maxTemplateJsonBytes) throw invalid();
  return JSON.parse(strFromU8(project));
}
