import {Component, input, output} from '@angular/core';

@Component({
  selector: 'folio-color-input',
  template: `
    <label class="field"><span>Template color key</span>
      <input #field maxlength="64" placeholder="e.g. accent" autocomplete="off" spellcheck="false"
        [value]="key()" [attr.aria-invalid]="error() ? 'true' : null"
        aria-describedby="color-input-help" (input)="keyChanged.emit(field.value)">
    </label>
    <small id="color-input-help" aria-live="polite">{{ error() || 'Optional. Let each edition replace this swatch.' }}</small>
  `
})
export class FolioColorInput {
  readonly key = input.required<string>();
  readonly error = input('');
  readonly keyChanged = output<string>();
}
