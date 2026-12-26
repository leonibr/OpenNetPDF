import {describe, expect, it} from 'vitest';
import {createGraphicPlan, detachGraphicInstance, graphicPlacement, setGraphicSlotExposure} from './graphic-authoring.js';
import {initializeProject} from './project-state.js';
import type {SceneLayer} from './scene-model.js';
import {newItem} from './scene.js';

describe('reusable graphic authoring', () => {
  it('uses the active group drawing height when collecting artwork into a reusable graphic', () => {
    const art = {...newItem('shape', 'Cover rule', []), x: 40, y: 60};
    const group: SceneLayer = {...newItem('group', 'Imported group', []), sourceHeight: 500, children: [art]};
    const project = initializeProject({title: 'Report', pages: [{name: 'Cover', width: 612, height: 792, items: [group]}]});
    const owner = project.pages[0];
    const plan = createGraphicPlan(project, {owner, items: [art], trail: [group.id], master: false}, [art],
      () => ({x: 40, y: 60, width: 130, height: 20}), 500);

    expect(plan.graphic.height).toBe(500);
    expect(plan.graphic.items[0]).toMatchObject({x: 12, y: 12});
    expect(plan.instance).toMatchObject({x: 28, y: 48, graphicId: plan.graphic.id});
    expect(group.children).toEqual([art]);
    expect(project.graphics).toEqual([]);
  });

  it('drops slot metadata on detached artwork and removes retired overrides only from matching instances', () => {
    const slot: SceneLayer = {...newItem('text', 'Caption', []), textSlotId: 'text-slot', textSlotKey: 'caption'};
    const graphic = {id: 'definition', name: 'Block', width: 200, height: 180, items: [slot]};
    const project = initializeProject({title: 'Report', graphics: [graphic],
      pages: [{name: 'Cover', width: 612, height: 792, items: []}]});
    const owner = project.pages[0];
    const placement = graphicPlacement(project, {owner, items: owner.items, trail: [], master: false}, graphic);
    placement.graphicText = {'text-slot': 'Custom'};
    const detached = structuredClone(placement);
    detachGraphicInstance(detached, graphic, project);
    expect(detached).toMatchObject({kind: 'group', sourceHeight: graphic.height});
    expect(detached.graphicId).toBeUndefined();
    expect(detached.children?.[0].textSlotId).toBeUndefined();
    expect(slot.textSlotId).toBe('text-slot');

    const other = {...placement, graphicId: 'other', graphicText: {...placement.graphicText}};
    owner.items.push(placement, other);
    setGraphicSlotExposure(slot, graphic, project, false);
    expect(placement.graphicText).toBeUndefined();
    expect(other.graphicText).toEqual({'text-slot': 'Custom'});
  });
});
