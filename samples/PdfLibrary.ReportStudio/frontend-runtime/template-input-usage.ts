import {layerHidden} from './layer-visibility.js';
import {tableSourceClosure} from './table-calculations.js';
import {tableBindings} from './table-links.js';
import type {DataField} from './data-text.js';
import type {SceneLayer, ScenePage} from './scene-model.js';

type InputUsageReport = {
  pages: ScenePage[]; masters: ScenePage[]; graphics: ScenePage[];
  tables: Parameters<typeof tableSourceClosure>[1] & NonNullable<Parameters<typeof layerHidden>[1]>;
  storyFields?: Readonly<Record<string, DataField[]>>;
};
type LayerTarget = {owner: ScenePage; entry: SceneLayer; trail: string[]};
type Target = LayerTarget | {owner: ScenePage; entry?: never};
type Roles = Map<string, Set<string>>;
export type InputUse = {id: number; label: string; location: string; roles: string[]};

function usageKind(entry: SceneLayer) {
  if (entry.tableFrame || entry.specimenResults) return 'Table';
  if (entry.chart || entry.reserveStudy) return 'Chart';
  if (entry.textBlock) return 'Text';
  if (entry.graphicText) return 'Graphic text';
  return 'Data';
}

export function templateInputUsage(report: InputUsageReport) {
  const byTable = new Map<string, InputUse[]>();
  const targets = new Map<number, Target>();
  const sources = new Map<string, Set<string>>();
  function dependencies(id: string) {
    let found = sources.get(id);
    if (!found) {
      found = tableSourceClosure([id], report.tables);
      sources.set(id, found);
    }
    return found;
  }

  function add(ids: readonly string[], kind: string, roles: Roles) {
    const direct = new Set(ids);
    for (const id of direct) for (const source of dependencies(id)) {
      if (!report.tables[source]) continue;
      const kinds = roles.get(source) ?? new Set<string>();
      kinds.add(direct.has(source) ? kind : 'Calculated ' + kind.toLowerCase());
      roles.set(source, kinds);
    }
  }

  function record(entry: {name: string}, target: Target, location: string, roles: Roles) {
    if (!roles.size) return;
    const id = targets.size + 1;
    targets.set(id, target);
    for (const [tableId, kinds] of roles) {
      const entries = byTable.get(tableId) ?? [];
      entries.push({id, label: entry.name || location, location, roles: [...kinds]});
      byTable.set(tableId, entries);
    }
  }

  function visit(owner: ScenePage, items: SceneLayer[], location: string, trail: string[] = [], blocked: LayerTarget | null = null) {
    for (const entry of items) {
      const ownTarget = {owner, entry, trail};
      const target = blocked ?? ownTarget;
      const bindings = tableBindings(entry, report.storyFields)
        .filter(binding => binding !== entry.visibilityRule).map(binding => binding.tableId);
      if (entry.tableFrame) bindings.push(entry.tableFrame.tableId);
      const roles: Roles = new Map();
      add(bindings, usageKind(entry), roles);
      if (entry.visibilityRule) add([entry.visibilityRule.tableId], 'Visibility', roles);
      record(entry, target, location, roles);
      if (entry.children?.length) {
        const blockedBy = blocked ?? (entry.locked || layerHidden(entry, report.tables) ? ownTarget : null);
        visit(owner, entry.children, location, [...trail, entry.id], blockedBy);
      }
    }
  }

  for (const [index, owner] of report.pages.entries()) {
    const location = (index + 1) + ' · ' + owner.name;
    if (owner.visibilityRule || owner.repeatFor) {
      const roles: Roles = new Map();
      if (owner.visibilityRule) add([owner.visibilityRule.tableId], 'Page visibility', roles);
      if (owner.repeatFor) add([owner.repeatFor.tableId], 'Repeating page', roles);
      record(owner, {owner}, location, roles);
    }
    visit(owner, owner.items, location);
  }
  for (const owner of report.masters) visit(owner, owner.items, 'Master · ' + owner.name);
  for (const owner of report.graphics) visit(owner, owner.items, 'Graphic · ' + owner.name);
  return {byTable, targets};
}
