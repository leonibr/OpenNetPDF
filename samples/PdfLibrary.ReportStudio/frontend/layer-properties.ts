import {Component, ElementRef, inject, signal} from '@angular/core';
import {shadowFields, wrapModes} from '../frontend-runtime/layer-properties';
import type {LayerPropertyEdit, LayerPropertyState, ShadowNumber} from '../frontend-runtime/layer-properties';
import type {Shadow} from '../frontend-runtime/scene-model';

@Component({
  selector: 'folio-layer-properties',
  templateUrl: './layer-properties.html',
  host: {'(folio-layer-properties-state)': 'present($event)'}
})
export class FolioLayerProperties {
  private readonly element = inject(ElementRef<HTMLElement>).nativeElement;
  protected readonly state = signal<LayerPropertyState | null>(null);
  protected readonly modes = wrapModes;
  protected readonly fields = shadowFields;

  protected present(event: Event) {
    this.state.set((event as CustomEvent<LayerPropertyState | null>).detail);
  }

  protected edit(command: LayerPropertyEdit) {
    const layer = this.state();
    if (layer) this.element.dispatchEvent(new CustomEvent('folio-layer-properties-edit', {detail: {id: layer.id, command}}));
  }

  protected wrapMode(value: string) {
    const mode = wrapModes.find(([key]) => key === value);
    if (mode) this.edit({type: 'wrap-mode', mode: mode[0]});
  }

  protected wrapGap(input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'wrap-gap', value: input.valueAsNumber});
    const wrap = this.state()?.wrap?.settings;
    if (wrap && input.isConnected) input.value = String(wrap.gap);
  }

  protected shadowNumber(shadow: Shadow, key: ShadowNumber) {
    return key === 'opacity' ? Number((shadow.opacity * 100).toFixed(6)) : shadow[key];
  }

  protected setShadowNumber(key: ShadowNumber, input: HTMLInputElement) {
    if (Number.isFinite(input.valueAsNumber)) this.edit({type: 'shadow-number', key, value: input.valueAsNumber});
    const shadow = this.state()?.shadow?.settings;
    if (shadow && input.isConnected) input.value = String(this.shadowNumber(shadow, key));
  }
}
