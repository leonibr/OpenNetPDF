import {validGuidePosition} from './alignment-guides.js';
import {pointsPerUnit} from './page-layout.js';
import type {AlignmentGuide, ScenePage} from './scene-model.js';

type GuideAxis = AlignmentGuide['axis'];
type Unit = keyof typeof pointsPerUnit;
export type GuideInspectorCommand =
  | {type: 'add'; axis: GuideAxis}
  | {type: 'select'; id: string}
  | {type: 'position'; value: number}
  | {type: 'remove'};

type GuideActions = {
  current: () => ScenePage | null;
  active: () => AlignmentGuide | undefined;
  add: (axis: GuideAxis, position: number) => void;
  select: (id: string) => void;
  update: (guide: AlignmentGuide, position: number) => void;
  remove: (guide: AlignmentGuide) => void;
};

function guideName(axis: GuideAxis) {
  return axis === 'x' ? 'Vertical' : 'Horizontal';
}

export function guideInspector(unit: Unit, actions: GuideActions) {
  const owner = actions.current();
  if (!owner) return null;
  const selected = actions.active();
  const points = pointsPerUnit[unit];
  return {
    ownerId: owner.id,
    unit,
    guide: selected ? {id: selected.id, name: guideName(selected.axis) + ' guide',
      value: Number((selected.position / points).toFixed(6))} : null,
    guides: selected ? [] : (owner.guides ?? []).map(({id, axis, position}) => ({
      id, label: guideName(axis) + ' · ' + Number((position / points).toFixed(2)) + ' ' + unit
    })),
    edit(command: GuideInspectorCommand): string | undefined {
      if (actions.current() !== owner || actions.active() !== selected) return;
      switch (command.type) {
        case 'add':
          if (!selected) actions.add(command.axis, (command.axis === 'x' ? owner.width : owner.height) / 2);
          break;
        case 'select':
          if (!selected && owner.guides?.some(guide => guide.id === command.id)) actions.select(command.id);
          break;
        case 'position': {
          if (!selected) break;
          const position = Number((command.value * points).toFixed(6));
          if (!validGuidePosition(position, selected.axis, owner))
            return 'Place the guide within the page or 72 points of its edge.';
          actions.update(selected, position);
          break;
        }
        case 'remove':
          if (selected) actions.remove(selected);
          break;
      }
    }
  };
}

export type GuideInspectorState = NonNullable<ReturnType<typeof guideInspector>>;
