import {Component, computed, input} from '@angular/core';

@Component({
  selector: 'folio-icon',
  host: {'aria-hidden': 'true'},
  template: '<svg class="ui-icon" viewBox="0 0 24 24" focusable="false"><use [attr.href]="source()"/></svg>'
})
export class FolioIcon {
  readonly name = input.required<string>();
  readonly source = computed(() => '/icons/folio.svg#' + this.name());
}
