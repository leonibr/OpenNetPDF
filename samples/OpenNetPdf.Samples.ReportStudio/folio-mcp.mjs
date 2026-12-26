import {realpath} from 'node:fs/promises';
import {McpServer} from '@modelcontextprotocol/server';
import {serveStdio} from '@modelcontextprotocol/server/stdio';
import {z} from 'zod';
import {describeTemplateData} from './wwwroot/template-data.js';
import {authorTemplate, inspectDesign, makeTemplate, preflightFiles, preflightReport, readJson, readTemplate, renderFiles, renderPdf, workspacePath, writeProject} from './template-automation.mjs';

import {templateDesignSchema} from './template-design.mjs';

if (!process.env.FOLIO_WORKSPACE) throw Error('Set FOLIO_WORKSPACE to the folder containing your Folio designs and output files.');
const root = await realpath(process.env.FOLIO_WORKSPACE);
const inputFile = z.string().min(1).describe('Path relative to FOLIO_WORKSPACE');
const templateFile = inputFile.describe('Folio project or template bundle path relative to FOLIO_WORKSPACE');
const outputFile = z.string().min(1).describe('New output path relative to FOLIO_WORKSPACE');
const preflightResult = z.strictObject({
  ready: z.boolean(),
  pageCount: z.number().int().nonnegative(),
  issues: z.array(z.strictObject({
    kind: z.enum(['layout', 'data', 'links', 'report']),
    detail: z.string(),
    warning: z.literal(true).optional().describe('Advisory issue that does not block rendering'),
    omittedText: z.string().optional().describe("Text that does not fit in the frame or story"),
    location: z.string(),
    page: z.strictObject({number: z.number().int().positive(), folio: z.number().int().positive(), name: z.string()}).optional(),
    layer: z.string().optional(),
    target: z.strictObject({scope: z.enum(['page', 'master', 'graphic']), ownerId: z.string(),
      layerId: z.string().optional(), groupPath: z.array(z.string()).optional()}).optional()
  }))
});
const result = value => ({structuredContent: value, content: [{type: 'text', text: JSON.stringify(value)}]});
const readDesign = async path => readTemplate(await workspacePath(root, path));
const readData = async path => readJson(await workspacePath(root, path));

serveStdio(() => {
  const server = new McpServer({name: 'folio-report-studio', version: '0.1.0'});
  server.registerTool('folio_inspect_design', {
    description: 'Inspect a saved Folio design for page and layer IDs, chart settings and bindings, masters, reusable graphics, shape styles, linked stories, table IDs, column order, image keys, and existing data inputs.',
    inputSchema: z.object({design: inputFile}),
    annotations: {readOnlyHint: true}
  }, async ({design}) => {
    const project = await readDesign(design);
    return result({...inspectDesign(project), inputs: project.templateInputs ?? []});
  });

  server.registerTool('folio_create_template', {
    description: 'Create a reusable template from a visual Folio design. Wire existing tables to named datasets or named values.',
    inputSchema: z.object({
      design: inputFile,
      output: outputFile,
      sources: z.array(z.object({
        id: z.string().describe('Source table ID from folio_inspect_design'),
        key: z.string().describe('Public JSON input key'),
        mode: z.enum(['dataset', 'values']).describe('Dataset replaces rows. Named values update a single row while keeping its first cell fixed.'),
        paginate: z.boolean().optional().describe('Add repeating-header pages for overflowing dataset tables.'),
        columns: z.array(z.string()).describe('Public keys in source column order. Omit calculated columns and the first column for named values.')
      })).min(1)
    }),
    annotations: {destructiveHint: false, openWorldHint: false}
  }, async ({design, output, sources}) => {
    const {template, schema, sample} = makeTemplate(await readDesign(design), sources);
    await writeProject(await workspacePath(root, output, false), template);
    return result({template: output, schema, sample});
  });

  server.registerTool('folio_author_template', {
    description: 'Author an editable Folio template with bookmarked pages, shared masters, baseline grids, running page fields, a table of contents, styled rectangles and Bézier paths, reusable graphics with data-linked placement text, live formatted text, linked narratives, grouped tables, calendar line charts with highlights and comparison fill, stacked mark charts with linked data tables, battery lease comparisons with linked narratives, and image slots.',
    inputSchema: z.object({design: templateDesignSchema, output: outputFile}),
    annotations: {destructiveHint: false, openWorldHint: false}
  }, async ({design, output}) => {
    const path = await workspacePath(root, output, false);
    const {template, schema, sample} = await authorTemplate(design);
    await writeProject(path, template);
    return result({template: output, schema, sample});
  });

  server.registerTool('folio_template_schema', {
    description: 'Read a Folio template’s data contract and sample JSON.',
    inputSchema: z.object({template: templateFile}),
    annotations: {readOnlyHint: true}
  }, async ({template}) => result(describeTemplateData(await readDesign(template))));

  server.registerTool('folio_preflight_report', {
    description: 'Try replacement data against a Folio template and return structured data, layout, and link issues with printed page numbers and editable targets. Checks pagination without generating a PDF or writing files.',
    inputSchema: z.object({template: templateFile, data: inputFile}),
    outputSchema: preflightResult,
    annotations: {readOnlyHint: true, openWorldHint: false}
  }, async ({template, data}) => {
    const [project, values] = await Promise.all([readDesign(template), readData(data)]);
    return result(await preflightReport(project, values));
  });

  server.registerTool('folio_preflight_batch', {
    description: 'Check several replacement JSON files against one template, in input order, without generating PDFs. Returns a preflight result for valid JSON and a per-file error for unreadable files.',
    inputSchema: z.object({template: templateFile, files: z.array(inputFile).min(1)}),
    outputSchema: z.strictObject({checks: z.array(z.union([
      z.strictObject({data: z.string(), result: preflightResult}),
      z.strictObject({data: z.string(), error: z.string()})
    ]))}),
    annotations: {readOnlyHint: true, openWorldHint: false}
  }, async ({template, files}) => result(await preflightFiles(await readDesign(template), files, readData)));

  server.registerTool('folio_render_report', {
    description: 'Bind JSON data, reflow the Folio template, and write a new native OpenNetPDF report. Returns preflight errors if the data do not fit.',
    inputSchema: z.object({template: templateFile, data: inputFile, output: outputFile}),
    annotations: {destructiveHint: false, openWorldHint: false}
  }, async ({template, data, output}) => {
    const [project, values] = await Promise.all([readDesign(template), readData(data)]);
    await renderPdf(project, values, await workspacePath(root, output, false));
    return result({pdf: output});
  });
  server.registerTool('folio_render_batch', {
    description: 'Render an ordered list of replacement JSON files against one Folio template. Each successful input writes a new PDF at its own output path. Files that fail preflight or have an existing output return an error and the batch continues.',
    inputSchema: z.object({template: templateFile, files: z.array(z.object({data: inputFile, output: outputFile})).min(1)}),
    outputSchema: z.strictObject({reports: z.array(z.union([
      z.strictObject({data: z.string(), pdf: z.string()}),
      z.strictObject({data: z.string(), output: z.string(), error: z.string()})
    ]))}),
    annotations: {destructiveHint: false, openWorldHint: false}
  }, async ({template, files}) => result(await renderFiles(await readDesign(template), files, readData,
    output => workspacePath(root, output, false))));
  return server;
});
