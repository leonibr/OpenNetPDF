import {validLink} from './navigation.js';
import type {Rect, SceneLayer, ScenePage, Shadow, TextWrap} from './scene-model.js';
import {canShadow, defaultShadow, shadowBlurLimit, shadowOffsetLimit, validShadow} from './shadows.js';
import {canWrapText} from './text-wrap.js';

export const wrapModes = [['none', 'None'], ['bounds', 'Around frame'], ['contour', 'Around outline']] as const;
export const shadowFields = [
  {key: 'opacity', label: 'Shadow opacity (%)'},
  {key: 'blur', label: 'Shadow blur (pt)'},
  {key: 'x', label: 'Shadow X offset (pt)'},
  {key: 'y', label: 'Shadow Y offset (pt)'}
] as const;
export type ShadowNumber = typeof shadowFields[number]['key'];
export type LayerPropertyEdit =
  | {type: 'wrap-mode'; mode: TextWrap['mode'] | 'none'}
  | {type: 'wrap-gap'; value: number}
  | {type: 'enable-shadow' | 'remove-shadow' | 'add-link' | 'fit-link' | 'remove-link'}
  | {type: 'shadow-color'; value: string}
  | {type: 'shadow-number'; key: ShadowNumber; value: number}
  | {type: 'link-target'; id: string};

const round = (value: number) => Number(value.toFixed(6));
const clamp = (value: number, min: number, max: number) => Math.max(min, Math.min(max, value));

export function layerPropertyState(layer: SceneLayer, pages: readonly ScenePage[]) {
  const wrap = canWrapText(layer) ? {settings: layer.textWrap} : null;
  const shadow = canShadow(layer) ? {settings: layer.shadow} : null;
  const link = layer.contents ? null : {
    active: !!layer.link,
    target: layer.link?.target ?? '',
    fixedFrame: layer.kind === 'link',
    destinations: layer.link ? pages.flatMap(({id, name}, index) =>
      id ? [{id, name: (index + 1) + ' · ' + name}] : []) : []
  };
  if (link?.target && !link.destinations.some(page => page.id === link.target))
    link.destinations.unshift({id: link.target, name: 'Missing page'});
  return {id: layer.id, wrap, shadow, link};
}

export type LayerPropertyState = ReturnType<typeof layerPropertyState>;

function reviseShadow(shadow: Shadow, key: ShadowNumber, value: number): Shadow {
  if (key === 'opacity') return {...shadow, opacity: clamp(value, 0, 100) / 100};
  const limit = key === 'blur' ? shadowBlurLimit : shadowOffsetLimit;
  return {...shadow, [key]: round(clamp(value, key === 'blur' ? 0 : -limit, limit))};
}

type Change = {apply: () => void; message?: string};
type Rejection = {error: string};

export function planLayerPropertyEdit(layer: SceneLayer, pages: readonly ScenePage[], edit: LayerPropertyEdit,
  visibleBounds: () => Rect | undefined): Change | Rejection | undefined {
  if ('value' in edit && typeof edit.value === 'number' && !Number.isFinite(edit.value)) return;
  switch (edit.type) {
    case 'wrap-mode':
      if (!canWrapText(layer) || !wrapModes.some(([mode]) => mode === edit.mode)) return;
      return {message: 'Text wrap updated', apply() {
        if (edit.mode === 'none') delete layer.textWrap;
        else layer.textWrap = {mode: edit.mode, gap: layer.textWrap?.gap ?? 12};
      }};
    case 'wrap-gap': {
      const settings = layer.textWrap;
      if (!canWrapText(layer) || !settings) return;
      const gap = round(clamp(edit.value, 0, 72));
      return {message: 'Text wrap updated', apply() { layer.textWrap = {...settings, gap}; }};
    }
    case 'enable-shadow':
      if (canShadow(layer) && !layer.shadow)
        return {message: 'Drop shadow enabled', apply() { layer.shadow = {...defaultShadow}; }};
      return;
    case 'remove-shadow':
      if (canShadow(layer) && layer.shadow)
        return {message: 'Drop shadow removed', apply() { delete layer.shadow; }};
      return;
    case 'shadow-color':
    case 'shadow-number': {
      if (!canShadow(layer) || !layer.shadow) return;
      const shadow = edit.type === 'shadow-color' ? {...layer.shadow, color: edit.value}
        : reviseShadow(layer.shadow, edit.key, edit.value);
      if (validShadow(shadow)) return {apply() { layer.shadow = shadow; }};
      return;
    }
    case 'add-link':
    case 'fit-link': {
      const fitting = edit.type === 'fit-link';
      if (layer.contents || (fitting ? !layer.link || layer.kind === 'link' : !!layer.link)) return;
      const bounds = visibleBounds();
      const link = bounds && {x: round(bounds.x), y: round(bounds.y), width: round(bounds.width),
        height: round(bounds.height), target: layer.link?.target ?? null};
      if (!link || !validLink(link))
        return fitting ? undefined : {error: 'Select an object with visible bounds to add a link.'};
      return {message: fitting ? 'Link fitted to object' : 'Select a destination page', apply() { layer.link = link; }};
    }
    case 'link-target': {
      const link = layer.link;
      if (layer.contents || !link || (edit.id && !pages.some(page => page.id === edit.id) && edit.id !== link.target)) return;
      return {message: edit.id ? 'Link destination updated' : 'Link destination cleared',
        apply() { layer.link = {...link, target: edit.id || null}; }};
    }
    case 'remove-link':
      if (!layer.contents && layer.link && layer.kind !== 'link')
        return {message: 'Page link removed', apply() { delete layer.link; }};
      return;
  }
}
