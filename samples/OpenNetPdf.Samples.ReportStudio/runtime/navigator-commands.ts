import type {layerGestures} from './layer-gestures.js';
import {movableLayer} from './layer-order.js';
import type {NavigatorCommand, NavigatorTab} from './navigator.js';
import type {SceneLayer} from './scene-model.js';

type Options = {
  available: () => boolean;
  tab: (tab: NavigatorTab) => void;
  page: (index: number) => void;
  master: (id: string) => void;
  layer: (id: string) => SceneLayer | undefined;
  editGroup: (entry: SceneLayer) => void;
  choose: (entry: SceneLayer, extend: boolean) => void;
  change: (apply: () => void) => void;
  gesture: ReturnType<typeof layerGestures>;
};

export function navigatorCommands(options: Options) {
  const {gesture} = options;
  return (detail: NavigatorCommand) => {
    if (!options.available()) return;
    switch (detail.command) {
      case 'tab': gesture.clear(); options.tab(detail.id); return;
      case 'page': options.page(detail.id); return;
      case 'master': options.master(detail.id); return;
      case 'dragover': gesture.over(detail.event); return;
      case 'dragleave': gesture.leave(detail.event); return;
      case 'drop': gesture.drop(detail.event); return;
      case 'dragend': gesture.clear(); return;
    }
    if (!('id' in detail)) return;
    const layer = options.layer(detail.id);
    if (!layer) return;
    switch (detail.command) {
      case 'select': options.choose(layer, detail.event.shiftKey); break;
      case 'key': {
        const {event} = detail;
        if (layer.children && !layer.locked && !layer.hidden && event.key === 'Enter' && event.ctrlKey) {
          event.preventDefault();
          event.stopPropagation();
          options.editGroup(layer);
        } else if (movableLayer(layer)) gesture.key(event, layer);
        break;
      }
      case 'visibility': options.change(() => {layer.hidden = !layer.hidden;}); break;
      case 'lock': options.change(() => {layer.locked = !layer.locked;}); break;
      case 'dragstart': if (movableLayer(layer)) gesture.begin(detail.event, layer); break;
    }
  };
}
