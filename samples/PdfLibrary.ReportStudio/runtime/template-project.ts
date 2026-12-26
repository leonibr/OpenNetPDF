import {activateFonts, nativeMetrics, prepareFonts, type FontAsset} from './fonts.js';
import {drawingHeight} from './graphics.js';
import {baselineGridForText, safeArea} from './page-layout.js';
import {photoDimensions, photoUrl, replacePhotoUses} from './photo-assets.js';
import type {PhotoSize} from './photo-model.js';
import {initializeProject, type EditableProject} from './project-state.js';
import {validScene, type PortableProject} from './project-validation.js';
import {assessOutput, reflowReport, requestPdf, requireCleanOutput, summarizePreflight} from './report-output.js';
import type {SceneLayer, ScenePage} from './scene-model.js';
import {newItem} from './scene.js';
import type {Table} from './table-model.js';
import {applyTemplateColors, describeTemplateData, namedTextField, readTemplateInput} from './template-data.js';
import type {TemplateColorValues, TemplateInput, TemplateUpdates} from './template-data.js';
import {applyTemplateImages, setPhotoSlots, type ImageKeys, type ImageValues} from './template-images.js';
import {paintParagraph} from './text-layout.js';

export type TemplatePlacement = {tableId: string; columnId: string};
export type TemplateEdit = {
  definitions: TemplateInput[]; tables: Record<string, Table>; updates?: TemplateUpdates;
  imageKeys: ImageKeys; imageValues?: ImageValues; colorValues?: TemplateColorValues; placement?: TemplatePlacement;
};

const changedReport = 'The report changed. Reopen Template data.';

export function configureTemplate(report: EditableProject, {definitions, tables, updates, imageKeys, colorValues}: TemplateEdit) {
  applyTemplateColors(report, colorValues);
  setPhotoSlots(report, imageKeys);
  Object.assign(report.tables, structuredClone(tables));
  if (definitions.length) report.templateInputs = structuredClone(definitions);
  else delete report.templateInputs;
  for (const [id, rows] of Object.entries(updates ?? {})) report.tables[id].rows = rows;
}

export async function templateImageDraft(owner: EditableProject, edit: TemplateEdit, isCurrent: () => boolean) {
  if (!isCurrent()) throw Error(changedReport);
  const draft = structuredClone(owner);
  configureTemplate(draft, edit);
  await applyTemplateImages(draft, edit.imageValues);
  if (!isCurrent()) throw Error(changedReport);
  return draft;
}

export async function assessTrialData(owner: EditableProject, edit: TemplateEdit, isCurrent: () => boolean) {
  const trial = await templateImageDraft(owner, edit, isCurrent);
  reflowReport(trial);
  return assessOutput(trial);
}

export function templateTextFrame(owner: ScenePage, {tableId, columnId}: TemplatePlacement, table: Table): SceneLayer {
  const field = namedTextField(tableId, table, columnId);
  const area = safeArea(owner, Math.min(36, Math.floor(Math.min(owner.width, owner.height) / 8)));
  const width = Math.min(area.width, 320), height = Math.min(area.height, 80);
  const size = Math.min(20, Math.max(6, height / 3));
  const block = {text: '', x: area.x + (area.width - width) / 2, baseline: area.y + (area.height - height) / 2 + size,
    width, height, size, leading: size * 1.25, font: 0, color: 0x192940,
    dataText: {source: '{{1}}', fields: [field]}};
  const label = table.columns.find(column => column.id === columnId)?.label;
  return {...newItem('paragraph', label || 'Live text', []), textBlock: block};
}

export function inspectTemplate(project: unknown) {
  if (!validScene(project)) throw Error('This is not a valid Folio project.');
  return describeTemplateData({...project, tables: project.tables ?? {}});
}

type TemplateResult = ReturnType<typeof assessOutput<EditableProject>>;

export function templateAutomation(editorFonts: () => FontAsset[] | undefined) {
  // The browser font registry has one active font-index mapping. Serialize template runs
  // within this studio page so each report uses its own mapping through PDF preparation.
  let pending = Promise.resolve();
  function enqueue<Result>(operation: () => Promise<Result>) {
    const result = pending.then(operation);
    pending = result.then(() => undefined, () => undefined);
    return result;
  }

  async function withFonts<Result>(report: EditableProject, operation: () => Result | Promise<Result>) {
    await prepareFonts(report.fonts);
    activateFonts(report.fonts);
    try { return await operation(); }
    finally { activateFonts(editorFonts()); }
  }

  function withData<Result>(project: unknown, input: unknown, useResult: (result: TemplateResult, project: PortableProject) => Result | Promise<Result>) {
    return enqueue(async () => {
      if (!validScene(project)) throw Error('This is not a valid Folio project.');
      const report = initializeProject(structuredClone(project));
      try {
        const {updates, colorValues, imageValues} = readTemplateInput(report, input);
        applyTemplateColors(report, colorValues);
        await applyTemplateImages(report, imageValues);
        for (const [id, rows] of Object.entries(updates)) report.tables[id].rows = rows;
      } catch (error) {
        const detail = error instanceof Error ? error.message : 'Template data could not be applied.';
        return useResult({output: null, issues: [{kind: 'data', location: 'Template data', detail}]}, project);
      }
      return withFonts(report, () => {
        reflowReport(report);
        return useResult(assessOutput(report), project);
      });
    });
  }

  return {
    prepareAuthoredTemplate(project: unknown) {
      return enqueue(async () => {
        if (!validScene(project)) throw Error('This is not a valid Folio project.');
        const report = initializeProject(project);
        const sizes = new Map<string, PhotoSize>();
        const masters = new Map(report.masters.map(owner => [owner.id, owner]));
        const owners = [...report.pages, ...report.masters, ...report.graphics];
        for (const owner of owners) {
          for (const entry of owner.items) {
            const command = entry.kind === 'image' && entry.commands.find(command => command.op === 'image');
            if (!command || !command.text) continue;
            const key = command.text;
            let size = sizes.get(key);
            if (!size) {
              size = await photoDimensions(photoUrl(report.images, key));
              sizes.set(key, size);
            }
            replacePhotoUses([{entry, command}], key, size.width, size.height);
          }
        }
        return withFonts(report, () => {
          for (const owner of owners) {
            const master = owner.masterId ? masters.get(owner.masterId) : undefined;
            for (const entry of owner.items) {
              const block = entry.textBlock;
              if (!block) continue;
              block.baseline += nativeMetrics(block.font).ascent * block.size / 1000;
              if (!block.thread && !block.dataText)
                paintParagraph(entry, drawingHeight(entry, owner), null, baselineGridForText(entry, owner, master));
            }
          }
          reflowReport(report);
          requireCleanOutput(assessOutput(report));
          return report;
        });
      });
    },
    preflightTemplate(project: unknown, input: unknown) {
      return withData(project, input, (result, authored) => summarizePreflight(authored, result));
    },
    renderTemplate(project: unknown, input: unknown) {
      return withData(project, input, async result => (await requestPdf(requireCleanOutput(result))).blob());
    }
  };
}
