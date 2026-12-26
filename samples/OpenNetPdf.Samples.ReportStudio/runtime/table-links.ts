import type {DataField} from './data-text.js';
import type {SceneLayer, ScenePage, TableFrame} from './scene-model.js';

type TableBinding = {tableId: string};
export type TableFrameEntry = {owner: ScenePage; item: SceneLayer; frame: TableFrame; visible: boolean};

export function tableFrames(scene: {pages: ScenePage[]}, id?: string): TableFrameEntry[] {
  const frames: TableFrameEntry[] = [];
  function visit(owner: ScenePage, item: SceneLayer, parentVisible: boolean) {
    const visible = parentVisible && !item.hidden;
    const frame = item.tableFrame;
    if (frame && (id === undefined || frame.tableId === id)) frames.push({owner, item, frame, visible});
    for (const child of item.children ?? []) visit(owner, child, visible);
  }
  for (const owner of scene.pages) for (const item of owner.items) visit(owner, item, true);
  return frames;
}

function nestedBinding(value: unknown, field: 'binding' | 'tableBinding'): TableBinding | undefined {
  if (!value || typeof value !== 'object') return undefined;
  const binding = (value as Partial<Record<typeof field, unknown>>)[field];
  if (binding && typeof binding === 'object' && 'tableId' in binding && typeof binding.tableId === 'string')
    return binding as TableBinding;
  return undefined;
}

export function tableBindings(item: SceneLayer, storyFields?: Readonly<Record<string, DataField[]>>): TableBinding[] {
  const thread = item.textBlock?.thread;
  return [nestedBinding(item.chart, 'binding'), nestedBinding(item.leafSpecimen, 'tableBinding'),
    nestedBinding(item.specimenResults, 'binding'), nestedBinding(item.reserveStudy, 'tableBinding'), item.visibilityRule,
    ...(item.textBlock?.dataText?.fields ?? []),
    ...Object.values(item.graphicText ?? {}).flatMap(value => typeof value === 'object' ? value?.fields ?? [] : []),
    item.recordPhoto,
    ...(thread && storyFields && Object.hasOwn(storyFields, thread) ? storyFields[thread] : [])
  ].filter(binding => binding !== undefined);
}
